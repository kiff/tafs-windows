using Tafs.Core.Words;

namespace Tafs.Core.Approvals;

/// <summary>A tool's kind as KIFF ranks them (kiff/cloud <c>mandate/kind.go</c>), least strict first.</summary>
public enum ToolKind { Read, Write, Irreversible, Delete, Money }

/// <summary>How sure KIFF is of a tool's kind.</summary>
public enum Sureness
{
    /// <summary>KIFF says review covers the tool (<c>kind_known</c>).</summary>
    Known,
    /// <summary>No rule knows the tool: KIFF marks it <c>kind_unknown</c>, never worked out here from the floor.</summary>
    Unknown,
    /// <summary>KIFF's floor is below its class: it guessed from the name and lets the person lower it.</summary>
    Guessed,
    /// <summary>A floor at the class alone doesn't say anything was reviewed.</summary>
    Unmarked,
}

/// <summary>One tool of a drafted Card, by the kind it signs: the grant's own kind, else the tool's class.</summary>
public sealed record ToolKindRow(string Action, string Title, ToolKind Kind, ToolKind ToolClass, Sureness Sureness, IReadOnlyList<ToolKind> Choices);

/// <summary>The section as it's drawn under the drafted Card: "What this taf may do", how many tools KIFF doesn't know, the groups.</summary>
public sealed record KindLines(string Heading, string? UnknownCount, IReadOnlyList<KindGroup> Groups);

/// <summary>One kind's tools: "Reads · always allowed", then each.</summary>
public sealed record KindGroup(ToolKind Kind, string Heading, IReadOnlyList<KindRowLine> Rows);

/// <summary>One tool: its title, how sure KIFF is ("✓ known", "? guessed", "not known"), and why, said when the mark is pressed.</summary>
public sealed record KindRowLine(string Action, string Title, Sureness Sureness, string? Mark, string? Why);

/// <summary>
/// What a taf may do, by kind (design <c>coach-tool-kinds</c>, §2), under Coach's drafted Card, as Android's and the iPhone's
/// <c>ToolKinds</c>: each tool of KIFF's drafted grants by the kind it signs, how sure KIFF is of it, and the kinds the person may
/// pick, from KIFF's <c>kind_floor</c> up. Never worked out from a tool's name here: KIFF serves the class and the floor, and checks
/// them again at issue and on every call. Nothing here changes the Card: a kind is changed only on the sheet that signs it.
/// </summary>
public static class ToolKinds
{
    static readonly ToolKind[] All = [ToolKind.Read, ToolKind.Write, ToolKind.Irreversible, ToolKind.Delete, ToolKind.Money];

    /// <summary>KIFF's name for a kind, or none for any other text.</summary>
    public static ToolKind? Of(string? wire) => wire switch
    {
        "read" => ToolKind.Read,
        "write" => ToolKind.Write,
        "irreversible" => ToolKind.Irreversible,
        "delete" => ToolKind.Delete,
        "money" => ToolKind.Money,
        _ => null,
    };

    /// <summary>KIFF's name for a kind.</summary>
    public static string Wire(ToolKind kind) => kind.ToString().ToLowerInvariant();

    /// <summary>
    /// Every grant KIFF shows a class for, in the drafted Cards' order, each action once. A grant with no class, or a class KIFF
    /// doesn't name, isn't drawn.
    /// </summary>
    public static IReadOnlyList<ToolKindRow> Rows(IEnumerable<DraftCard>? cards)
    {
        var seen = new HashSet<string>();
        var rows = new List<ToolKindRow>();
        foreach (var g in (cards ?? []).SelectMany(c => c.Grants ?? []))
        {
            if (Of(g.ToolClass) is not { } cls || !seen.Add(g.Action)) continue;
            var floor = Of(g.KindFloor) ?? cls;
            // A signed kind below KIFF's floor is one KIFF refuses: drawn at the class instead.
            var kind = Of(g.Kind) is { } k && k >= floor ? k : cls;
            var sureness = g.KindKnown ? Sureness.Known
                : g.KindUnknown ? Sureness.Unknown
                : floor < cls ? Sureness.Guessed
                : Sureness.Unmarked;
            var title = g.Title?.Trim() is { Length: > 0 } t ? t : g.Action;
            rows.Add(new ToolKindRow(g.Action, title, kind, cls, sureness, Choices(floor, cls)));
        }
        return rows;
    }

    /// <summary>
    /// From the floor up to delete; money stays money. A read floor (a tool KIFF doesn't know that its app marks read-only) offers
    /// "it only reads" or the tool's own class and stricter, never a change in between: KIFF refuses <c>write</c> there
    /// (<c>kindBelowFloor</c>).
    /// </summary>
    public static IReadOnlyList<ToolKind> Choices(ToolKind floor, ToolKind toolClass)
    {
        if (toolClass == ToolKind.Money || floor == ToolKind.Money) return [ToolKind.Money];
        IEnumerable<ToolKind> UpToDelete(ToolKind from) => All.Where(k => k >= from && k <= ToolKind.Delete);
        return floor == ToolKind.Read && toolClass > ToolKind.Read
            ? [ToolKind.Read, .. UpToDelete(toolClass)]
            : UpToDelete(floor).ToList();
    }

    /// <summary>
    /// The person's picks after picking <paramref name="kind"/> for <paramref name="action"/>: only a kind the row offers; picking
    /// the drafted kind again takes the pick back. None when the row doesn't offer it, or there's no such row: nothing changes, and
    /// nothing is ever picked for a tool KIFF didn't class.
    /// </summary>
    public static IReadOnlyDictionary<string, ToolKind>? Pick(IReadOnlyList<ToolKindRow> rows, IReadOnlyDictionary<string, ToolKind> picks,
        string action, ToolKind kind)
    {
        if (rows.FirstOrDefault(r => r.Action == action) is not { } row || !row.Choices.Contains(kind)) return null;
        var next = new SortedDictionary<string, ToolKind>(picks.ToDictionary(p => p.Key, p => p.Value), StringComparer.Ordinal);
        if (kind == row.Kind) next.Remove(action);
        else next[action] = kind;
        return next;
    }

    /// <summary>The rows as the person sees them now: each picked kind in place of the drafted one.</summary>
    public static IReadOnlyList<ToolKindRow> WithPicks(IReadOnlyList<ToolKindRow> rows, IReadOnlyDictionary<string, ToolKind> picks) =>
        rows.Select(r => picks.TryGetValue(r.Action, out var k) && r.Choices.Contains(k) ? r with { Kind = k } : r).ToList();

    /// <summary>
    /// The picks that lower a kind below what Coach drafted: each is said before the fingerprint, and goes to KIFF signed as the
    /// person's (<c>kind_from: person</c>). A stricter pick lowers nothing.
    /// </summary>
    public static IReadOnlyList<(ToolKindRow Row, ToolKind Kind)> Lowered(IReadOnlyList<ToolKindRow> rows, IReadOnlyDictionary<string, ToolKind> picks) =>
        rows.Where(r => picks.TryGetValue(r.Action, out var k) && r.Choices.Contains(k) && k < r.Kind)
            .Select(r => (r, picks[r.Action])).ToList();

    /// <summary>The rows by kind, reads first and money last, each kind once, only those with rows.</summary>
    public static IReadOnlyList<(ToolKind Kind, IReadOnlyList<ToolKindRow> Rows)> Groups(IReadOnlyList<ToolKindRow> rows) =>
        All.Select(k => (k, (IReadOnlyList<ToolKindRow>)rows.Where(r => r.Kind == k).ToList())).Where(g => g.Item2.Count > 0).ToList();

    /// <summary>A kind's name on the screen.</summary>
    public static string Name(WordBook w, ToolKind kind) => w.Get(kind switch
    {
        ToolKind.Read => "may_do.kind.read",
        ToolKind.Write => "may_do.kind.change",
        ToolKind.Irreversible => "may_do.kind.irreversible",
        ToolKind.Delete => "may_do.kind.delete",
        _ => "may_do.category.money",
    });

    /// <summary>How a kind runs, as the Card's rules have it.</summary>
    public static string Rule(WordBook w, ToolKind kind) => w.Get(kind switch
    {
        ToolKind.Read => "may_do.kind.read_rule",
        ToolKind.Write => "may_do.kind.change_rule",
        ToolKind.Irreversible => "may_do.kind.asks_each",
        ToolKind.Delete => "may_do.kind.closed",
        _ => "may_do.kind.asks_always",
    });

    /// <summary>
    /// The section's words for these rows, <paramref name="app"/> naming the vendor. None when there are no rows: nothing is drawn
    /// for a Card whose grants KIFF sent no class for.
    /// </summary>
    public static KindLines? Lines(WordBook w, IReadOnlyList<ToolKindRow> rows, string app)
    {
        if (rows.Count == 0) return null;
        var unknown = rows.Count(r => r.Sureness == Sureness.Unknown);
        var groups = Groups(rows).Select(g => new KindGroup(g.Kind, $"{Name(w, g.Kind)} · {Rule(w, g.Kind)}",
            g.Rows.Select(r => r.Sureness switch
            {
                Sureness.Known => new KindRowLine(r.Action, r.Title, r.Sureness, "✓ " + w.Get("may_do.kind.known"), w.Get("may_do.kind.known_why", ("app", app))),
                // "{app} marks it as read-only" only where KIFF's floor is a read: else it just asks each time.
                Sureness.Unknown => new KindRowLine(r.Action, r.Title, r.Sureness, w.Get("may_do.kind.unknown"), r.Choices is [ToolKind.Read, ..]
                    ? w.Get("may_do.kind.unknown_why", ("app", app)) : w.Get("may_do.kind.unknown_why_write")),
                Sureness.Guessed => new KindRowLine(r.Action, r.Title, r.Sureness, "? " + w.Get("may_do.kind.guessed"), w.Get("may_do.kind.guessed_why")),
                _ => new KindRowLine(r.Action, r.Title, r.Sureness, null, null),
            }).ToList())).ToList();
        return new KindLines(w.Get("may_do.heading"), unknown > 0 ? w.Count("may_do.kind.unknown_count", unknown) : null, groups);
    }
}
