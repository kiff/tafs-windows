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
public sealed record ToolKindRow(string Action, string Title, ToolKind Kind, ToolKind ToolClass, Sureness Sureness, IReadOnlyList<ToolKind> Choices,
    bool KindFromPerson = false)
{
    /// <summary>
    /// KIFF doesn't know the tool and its app marks it read-only (<c>kind_floor: read</c> above a read class, with KIFF's
    /// <c>kind_unknown</c> mark): the one row the person may say only reads, as on Android and the iPhone.
    /// </summary>
    public bool SaysReads => Sureness == Sureness.Unknown && Choices is [ToolKind.Read, ..] && ToolClass > ToolKind.Read;

    /// <summary>
    /// The person has already signed that this tool KIFF doesn't know only reads: on a row that <see cref="SaysReads"/>, the
    /// grant's <c>kind: read</c> with <c>kind_from: person</c>, the only read KIFF issues below a class. KIFF runs it as a read
    /// within the Card's limits (<c>you_say_reads</c>' promise).
    /// </summary>
    public bool SignedReads => SaysReads && Kind == ToolKind.Read && KindFromPerson;
}

/// <summary>The section as it's drawn under the drafted Card: "What this taf may do", how many tools KIFF doesn't know, the groups.</summary>
public sealed record KindLines(string Heading, string? UnknownCount, IReadOnlyList<KindGroup> Groups)
{
    /// <summary>Why the person's picks were dropped: KIFF's preview for them was refused, or the Card changed.</summary>
    public string? Refused { get; init; }
}

/// <summary>One kind's tools: "Reads · always allowed", then each.</summary>
public sealed record KindGroup(ToolKind Kind, string Heading, IReadOnlyList<KindRowLine> Rows);

/// <summary>One tool: its title, how sure KIFF is ("✓ known", "? guessed", "not known"), and why, said when the mark is pressed.</summary>
public sealed record KindRowLine(string Action, string Title, Sureness Sureness, string? Mark, string? Why)
{
    /// <summary>The person said it only reads (<c>you_said_reads</c>): it stays under its class, marked so.</summary>
    public bool Picked { get; init; }

    /// <summary>"It only reads", offered on a row that <see cref="ToolKindRow.SaysReads"/> and isn't picked, and the words said before OK keeps it (<c>you_say_reads</c>).</summary>
    public (string Say, string Said)? SayReads { get; init; }

    /// <summary>On a picked row, the drafted kind's name: picking it takes the pick back, as on Android.</summary>
    public string? TakeBack { get; init; }
}

/// <summary>What a setup confirm carries for the person's picks: each kind by tool, and each Card's <c>kinds_said</c> by its id.</summary>
public sealed record KindsPicked(IReadOnlyDictionary<string, string> Kinds, IReadOnlyDictionary<string, string> Said);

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
            rows.Add(new ToolKindRow(g.Action, title, kind, cls, sureness, Choices(floor, cls), g.KindFromPerson));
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
    public static KindLines? Lines(WordBook w, IReadOnlyList<ToolKindRow> rows, string app, IReadOnlyDictionary<string, ToolKind>? picks = null) =>
        LinesIn(w, rows, app, picks, here: true);

    /// <summary>
    /// The section for a Card this PC can't sign a pick on: Setup's read Card on a connection's re-ask, whose "It only reads"
    /// only the phone's approval key signs. No row offers it here, and every unknown row just asks each time
    /// (<c>unknown_why_write</c>). The line that sends the person to their phone or iPad (<c>unknown_why_phone</c>) comes back
    /// only once an Android build and an iPhone/iPad build that approve a re-ask are both in customers' hands: until then it
    /// would point to an approval no phone people have can give.
    /// </summary>
    public static KindLines? LinesOnPhone(WordBook w, IReadOnlyList<ToolKindRow> rows, string app) => LinesIn(w, rows, app, null, here: false);

    static KindLines? LinesIn(WordBook w, IReadOnlyList<ToolKindRow> rows, string app, IReadOnlyDictionary<string, ToolKind>? picks, bool here)
    {
        if (rows.Count == 0) return null;
        var unknown = rows.Count(r => r.Sureness == Sureness.Unknown);
        bool Said(ToolKindRow r) => here && r.SaysReads && picks is not null && picks.TryGetValue(r.Action, out var k) && k == ToolKind.Read;
        KindRowLine Line(ToolKindRow r) => Said(r)
            ? new KindRowLine(r.Action, r.Title, r.Sureness, w.Get("may_do.kind.you_said_reads"), null) { Picked = true, TakeBack = Name(w, r.Kind) }
            // Already signed "only reads" (a kind below KIFF's class on a tool KIFF doesn't know): KIFF runs it as a read within
            // the Card's limits, so it never says it asks each time, and there's nothing left to offer or take back here.
            : r.SignedReads ? new KindRowLine(r.Action, r.Title, r.Sureness, w.Get("may_do.kind.you_said_reads"), null)
            : Marked(r) with { SayReads = here && r.SaysReads ? (w.Get("may_do.kind.say_reads"), w.Get("may_do.kind.you_say_reads", ("tool", r.Title))) : null };
        KindRowLine Marked(ToolKindRow r) => r.Sureness switch
            {
                Sureness.Known => new KindRowLine(r.Action, r.Title, r.Sureness, "✓ " + w.Get("may_do.kind.known"), w.Get("may_do.kind.known_why", ("app", app))),
                // "{app} marks it as read-only: you can say so" only on a row this PC offers it on (SaysReads, the phones'
                // mayBeSaidToRead, and here): else it just asks each time, a re-ask's card included (see LinesOnPhone).
                Sureness.Unknown => new KindRowLine(r.Action, r.Title, r.Sureness, w.Get("may_do.kind.unknown"), here && r.SaysReads
                    ? w.Get("may_do.kind.unknown_why", ("app", app))
                    : w.Get("may_do.kind.unknown_why_write")),
                Sureness.Guessed => new KindRowLine(r.Action, r.Title, r.Sureness, "? " + w.Get("may_do.kind.guessed"), w.Get("may_do.kind.guessed_why")),
                _ => new KindRowLine(r.Action, r.Title, r.Sureness, null, null),
            };
        var groups = Groups(rows).Select(g => new KindGroup(g.Kind, $"{Name(w, g.Kind)} · {Rule(w, g.Kind)}",
            g.Rows.Select(Line).ToList())).ToList();
        return new KindLines(w.Get("may_do.heading"), unknown > 0 ? w.Count("may_do.kind.unknown_count", unknown) : null, groups);
    }

    /// <summary>
    /// The person's pick on the approval: "It only reads", and only on a row that <see cref="ToolKindRow.SaysReads"/>. None for any
    /// other row: nothing changes, and nothing is ever picked that KIFF wouldn't take.
    /// </summary>
    public static IReadOnlyDictionary<string, ToolKind>? SayReads(IReadOnlyList<ToolKindRow> rows, IReadOnlyDictionary<string, ToolKind> picks, string action) =>
        rows.FirstOrDefault(r => r.Action == action) is { SaysReads: true } ? Pick(rows, picks, action, ToolKind.Read) : null;

    /// <summary>The key a draft's picks are kept by: its id and version, so a changed Card asks again.</summary>
    public static string PickKey(AgentDraft d) => $"{d.Id}@{d.Version}";

    /// <summary>
    /// What a setup confirm of <paramref name="draft"/> carries (<c>kindsToConfirm</c>): <c>(true, null)</c> with no picks, the confirm
    /// as before; <c>(true, picked)</c> with a preview read for exactly these picks, at this draft's id and version, whose Cards carry
    /// <c>kinds_said</c>; <c>(false, null)</c> otherwise: picks with no such preview are never signed unshown, and the Card is read again.
    /// </summary>
    public static (bool Ok, KindsPicked? Picked) ToConfirm(AgentDraft draft, IReadOnlyDictionary<string, ToolKind>? picks,
        (IReadOnlyDictionary<string, ToolKind> ReadFor, AgentDraft Shown)? preview)
    {
        if (picks is not { Count: > 0 }) return (true, null);
        if (preview is not { } p || !SamePicks(p.ReadFor, picks) || PickKey(p.Shown) != PickKey(draft)) return (false, null);
        var said = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var c in p.Shown.Cards ?? [])
            if (c.Id is { } id && c.KindsSaid is { } k) said[id] = k;
        if (said.Count == 0) return (false, null);
        var kinds = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (a, k) in picks) kinds[a] = Wire(k);
        return (true, new KindsPicked(kinds, said));
    }

    /// <summary>The same picks: each tool, each kind.</summary>
    public static bool SamePicks(IReadOnlyDictionary<string, ToolKind> a, IReadOnlyDictionary<string, ToolKind> b) =>
        a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var k) && k == p.Value);
}
