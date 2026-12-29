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

/// <summary>
/// What KIFF does with a grant's calls on its Card, as KIFF serves it (<c>gate</c>, kiff/cloud <c>handlers/card_gate.go</c>):
/// none for a read or a change, closed where the Card doesn't open the call's class, asks, limits within a count of all the Card's
/// calls, open for an opened delete nothing counts, and unknown while KIFF can't yet say whether a call hands out access.
/// <see cref="Missing"/> is a grant KIFF served no gate for, or one this app doesn't know: drawn as not known, never a softer line.
/// </summary>
public enum Gate { None, Asks, Limits, Open, Closed, Unknown, Missing }

/// <summary>One tool of a drafted Card, by the kind it signs: the grant's own kind, else the tool's class.</summary>
public sealed record ToolKindRow(string Action, string Title, ToolKind Kind, ToolKind ToolClass, Sureness Sureness, IReadOnlyList<ToolKind> Choices)
{
    /// <summary>What KIFF serves for the grant's calls on its Card (<c>gate</c>); <see cref="Gate.Missing"/> when it serves none.</summary>
    public Gate Gate { get; init; } = Gate.Missing;

    /// <summary>KIFF's own words for the values an opening holds for (<c>gate_when</c>), as served; none when it holds for every call.</summary>
    public string? GateWhen { get; init; }

    /// <summary>Only the calls that may hand out access get <see cref="Gate"/> (<c>gate_why: access</c>).</summary>
    public bool Access { get; init; }

    /// <summary>What the tool's other calls get with an access gate (<c>gate_else</c>); none when every call can give someone access.</summary>
    public Gate? GateElse { get; init; }

    /// <summary>The only count a <see cref="Gate.Limits"/> rests on is KIFF's daily safety limit (<c>gate_limit: guard</c>).</summary>
    public bool GuardLimit { get; init; }

    /// <summary>
    /// KIFF runs the calls within the Card's limits because the person signed that the tool only reads: <c>gate_from:
    /// person_read</c> beside a <see cref="Gate.Limits"/> gate, as KIFF serves it. Drawn "you said it only reads", never "not known"
    /// or "asks you each time", with nothing to offer or take back. A mark beside any other gate, or one this app doesn't know, is
    /// no mark.
    /// </summary>
    public bool SaidReads { get; init; }

    /// <summary>
    /// KIFF's line about the tool says that it only looks on this Card (<c>does: read</c> or <c>search</c>), though KIFF may hold it to more
    /// for want of a review. It's headed as a look, and never "can't be undone" or "not known" under a line that says it changes nothing. No
    /// other word softens a heading: <c>change</c> speaks of a deletion too.
    /// </summary>
    public bool Looks { get; init; }

    /// <summary>KIFF served no gate, or can't say yet whether a call hands out access: the row is marked not known and says why.</summary>
    /// <remarks><c>none</c> on a kind stricter than a change also reads not known (<see cref="ToolKinds.RuleKey"/>): the row says so too.</remarks>
    public bool GateNotKnown => HeadGate is Gate.Unknown or Gate.Missing || (HeadGate == Gate.None && FiledUnder > ToolKind.Write);

    /// <summary>
    /// Whether <see cref="Gate"/> is only what the calls that let somebody in get, asking or closed, and KIFF serves what the others
    /// get. A gate it can't say yet stays the row's own: not known, never a softer line.
    /// </summary>
    bool OthersHead => Access && Gate is Gate.Asks or Gate.Closed && GateElse is not null;

    /// <summary>
    /// The gate the row's heading says: the ordinary calls', so that it never says a call asks when it runs. The ask, or the refusal,
    /// of the calls that let somebody in is the line under it (<see cref="ToolKinds.AccessLines"/>).
    /// </summary>
    public Gate HeadGate => OthersHead ? GateElse!.Value : Gate;

    /// <summary>
    /// KIFF doesn't know the tool and its app marks it read-only (<c>kind_floor: read</c> above a read class, with KIFF's
    /// <c>kind_unknown</c> mark): the one row the person may say only reads, as on Android and the iPhone. Never one whose
    /// Card already signs it a read: saying so again would change nothing.
    /// </summary>
    public bool SaysReads => Sureness == Sureness.Unknown && Choices is [ToolKind.Read, ..] && ToolClass > ToolKind.Read && Kind > ToolKind.Read;

    /// <summary>
    /// The kind whose heading the row goes under: its kind, except a read the person signed that KIFF marks (<see cref="SaidReads"/>),
    /// which goes under its class, as KIFF classes the tool: the heading's rule is still true there, and the mark names the person's word.
    /// A tool stricter than a change only for the calls that let somebody in is a change in the others (<c>gate_else: none</c>): a new
    /// sheet goes under Changes.
    /// </summary>
    public ToolKind FiledUnder => Looks ? ToolKind.Read : SaidReads ? ToolClass : OthersHead && GateElse == Gate.None && Kind > ToolKind.Write ? ToolKind.Write : Kind;
}

/// <summary>The section as it's drawn under the drafted Card: "What this taf may do", how many tools KIFF doesn't know, the groups.</summary>
public sealed record KindLines(string Heading, string? UnknownCount, IReadOnlyList<KindGroup> Groups)
{
    /// <summary>Why the person's picks were dropped: KIFF's preview for them was refused, or the Card changed.</summary>
    public string? Refused { get; init; }

    /// <summary>
    /// KIFF knows every tool in it, and there's nothing here to say or that was said: the lines above say what decides, so the section
    /// stands under Details. One tool KIFF doesn't know or guessed, or one pick, and it stays in sight, where its person answers it.
    /// </summary>
    public bool Folds => UnknownCount is null && Refused is null
        && Groups.All(g => g.Rows.All(r => r is { Sureness: Sureness.Known, Picked: false, SayReads: null, TakeBack: null }));
}

/// <summary>One kind's tools: "Reads · always allowed", then each.</summary>
public sealed record KindGroup(ToolKind Kind, string Heading, IReadOnlyList<KindRowLine> Rows)
{
    /// <summary>For an access gate, the lines under the heading: which calls ask or are closed, then what the others get.</summary>
    public IReadOnlyList<string> Lines { get; init; } = [];
}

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

    /// <summary>The gate KIFF serves, or <see cref="Gate.Missing"/> for none or a value this app doesn't know.</summary>
    public static Gate GateOf(string? wire) => wire switch
    {
        "none" => Gate.None,
        "asks" => Gate.Asks,
        "limits" => Gate.Limits,
        "open" => Gate.Open,
        "closed" => Gate.Closed,
        "unknown" => Gate.Unknown,
        _ => Gate.Missing,
    };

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
            // As the Record names it: a tool with no title is said in words, never by its name in KIFF.
            var title = Tafs.Core.Record.KiffActivity.Name(g.Action, g.Title);
            var access = g.GateWhy == "access";
            rows.Add(new ToolKindRow(g.Action, title, kind, cls, sureness, Served(g.KindChoices))
            {
                // A gate_why this app doesn't read says the gate covers only some calls, in a way not drawn here: not known.
                Gate = g.GateWhy is null || access ? GateOf(g.Gate) : Gate.Missing, GateWhen = g.GateWhen, Access = access,
                // No gate_else with an access gate: every call of the tool can give someone access (KIFF's HandsOutEvery).
                GateElse = access && g.GateElse is { } e ? GateOf(e) : null,
                GuardLimit = g.GateLimit == "guard",
                Looks = g.Does is "read" or "search",
                SaidReads = g.GateFrom == "person_read" && g.GateWhy is null && GateOf(g.Gate) == Gate.Limits,
            });
        }
        return rows;
    }

    /// <summary>
    /// The kinds KIFF serves for the grant (<c>kind_choices</c>), each once, in KIFF's order: a name this app doesn't know isn't
    /// offered, and none served offers nothing. Never worked out here from the floor and the class: KIFF's list is the one rule
    /// with what it issues (<c>kindBelowFloor</c>).
    /// </summary>
    public static IReadOnlyList<ToolKind> Served(IReadOnlyList<string>? served) =>
        (served ?? []).Select(Of).OfType<ToolKind>().Distinct().ToList();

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

    /// <summary>
    /// The rows by kind (a read the person signed, KIFF marking it, under its class: <see cref="ToolKindRow.FiledUnder"/>), reads first and money last, and within a kind by what KIFF serves for their calls (the gate its
    /// heading says, the values it holds for, and what the calls that let somebody in get), so one heading never holds two rules: a refund that asks and a
    /// lookup that's closed are two headings, and so are two asks that hold for different values.
    /// </summary>
    public static IReadOnlyList<(ToolKind Kind, IReadOnlyList<ToolKindRow> Rows)> Groups(IReadOnlyList<ToolKindRow> rows) =>
        All.SelectMany(k => Enum.GetValues<Gate>().SelectMany(gate => rows.Where(r => r.FiledUnder == k && r.HeadGate == gate)
                // The guard limit splits a group only where it changes a line: a limits gate, or other calls within limits.
                .GroupBy(r => (r.GateWhen, r.Access, r.Gate, r.GateElse, r.GuardLimit && (r.Gate == Gate.Limits || r.GateElse == Gate.Limits)))
                .Select(g => (k, (IReadOnlyList<ToolKindRow>)g.ToList()))))
            .ToList();

    /// <summary>A kind's name on the screen.</summary>
    public static string Name(WordBook w, ToolKind kind) => w.Get(kind switch
    {
        ToolKind.Read => "may_do.kind.read",
        ToolKind.Write => "may_do.kind.change",
        ToolKind.Irreversible => "may_do.kind.irreversible",
        ToolKind.Delete => "may_do.kind.delete",
        _ => "may_do.category.money",
    });

    /// <summary>
    /// How a row's ordinary calls run (<see cref="ToolKindRow.HeadGate"/>), from the gate KIFF serves for them, never from the kind alone: a money lookup its Card doesn't open is
    /// closed, never "asks you every time". With <c>gate_when</c>, the rule holds only for the values KIFF names in its own words,
    /// and every other call is closed. A gate KIFF didn't serve, or can't say yet, reads "not known", never a softer line.
    /// </summary>
    public static string Rule(WordBook w, ToolKindRow row)
    {
        var rule = w.Get(RuleKey(row.HeadGate, row.FiledUnder, row.GuardLimit));
        return row.GateWhen is { } when ? w.Get("may_do.kind.rule_when", ("rule", rule), ("when", when)) : rule;
    }

    /// <summary>One gate's rule key (vectors/card-gate.json), for the row's own gate or for what its tool's other calls get.</summary>
    public static string RuleKey(Gate gate, ToolKind kind, bool guardLimit) => gate switch
    {
        Gate.None => kind switch
        {
            ToolKind.Read => "may_do.kind.read_rule",
            ToolKind.Write => "may_do.kind.change_rule",
            _ => "may_do.kind.unknown",
        },
        Gate.Closed => "may_do.kind.closed",
        Gate.Asks => kind == ToolKind.Money ? "may_do.kind.asks_always" : "may_do.kind.asks_each",
        Gate.Limits => guardLimit ? "may_do.kind.opened_guard_limit" : "may_do.kind.opened_limits",
        Gate.Open => "may_do.kind.opened_no_limit",
        _ => "may_do.kind.unknown",
    };

    /// <summary>
    /// For an access gate, the line under the heading: the calls that can give someone access ask, or are closed, the heading saying
    /// what the others get; or, when every call of the tool can give someone access, that. Under a heading that's not known, what the
    /// other calls get. Empty otherwise.
    /// </summary>
    public static IReadOnlyList<string> AccessLines(WordBook w, ToolKindRow row)
    {
        if (!row.Access) return [];
        // The calls that can give someone access ask, or are closed, only where KIFF serves that: a gate it can't say yet, or
        // one this app doesn't know, says neither (the heading reads not known), never a softer line.
        var first = row.Gate switch { Gate.Asks => "may_do.kind.access_asks", Gate.Closed => "may_do.kind.access_closed", _ => null };
        if (row.GateElse is not { } other) return first is null ? [] : [w.Get("may_do.kind.access_every")];
        return [first is null ? w.Get("may_do.kind.access_else", ("rule", w.Get(RuleKey(other, row.Kind, row.GuardLimit)))) : w.Get(first)];
    }

    /// <summary>
    /// The why key under a not-known row, by the gate its heading says: asks says it asks each time (or, on a read floor this PC offers
    /// the pick on, that its app marks it read-only), closed that KIFF refuses it, unknown that KIFF can't yet say whether a call
    /// hands out access, and no gate served that it isn't known. A Card that signs it a read and counts it needs no why line.
    /// </summary>
    public static string? UnknownWhyKey(ToolKindRow row, bool offersReads) => row.HeadGate switch
    {
        Gate.Asks => offersReads ? "may_do.kind.unknown_why" : "may_do.kind.unknown_why_write",
        Gate.Closed => "may_do.kind.unknown_why_closed_write",
        Gate.Unknown => "may_do.kind.unknown_why_hands_out",
        Gate.Missing => "may_do.kind.unknown_why_gate_missing",
        Gate.None when row.FiledUnder > ToolKind.Write => "may_do.kind.unknown_why_gate_missing",
        _ => null,
    };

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
        var unknown = rows.Count(r => r.Sureness == Sureness.Unknown && !(r.Looks && !r.GateNotKnown));
        bool Said(ToolKindRow r) => here && r.SaysReads && picks is not null && picks.TryGetValue(r.Action, out var k) && k == ToolKind.Read;
        KindRowLine Line(ToolKindRow r) => Said(r)
            ? new KindRowLine(r.Action, r.Title, r.Sureness, w.Get("may_do.kind.you_said_reads"), null) { Picked = true, TakeBack = Name(w, r.Kind) }
            // Already signed: KIFF serves that the person's read is why its calls run within the Card's limits (gate_from), so the
            // row says so, on a re-ask's card too, and offers nothing to pick or take back.
            : r.SaidReads ? new KindRowLine(r.Action, r.Title, r.Sureness, w.Get("may_do.kind.you_said_reads"), null)
            : Marked(r) with { SayReads = here && r.SaysReads ? (w.Get("may_do.kind.say_reads"), w.Get("may_do.kind.you_say_reads", ("tool", r.Title))) : null };
        // What its Card says it does is known, whoever reviewed the tool: no "not known", unless KIFF can't say what becomes of its calls.
        KindRowLine Marked(ToolKindRow r) => r.Looks && r.Sureness == Sureness.Unknown && !r.GateNotKnown ? new KindRowLine(r.Action, r.Title, Sureness.Unmarked, null, null)
            : r.Sureness == Sureness.Unknown || r.GateNotKnown
            // A tool KIFF doesn't know, or one KIFF served no gate for or can't say yet: not known, and why by the gate KIFF serves.
            // "{app} marks it as read-only: you can say so" only on a row this PC offers it on (SaysReads, the phones'
            // mayBeSaidToRead, and here): else it just asks each time, a re-ask's card included (see LinesOnPhone).
            ? new KindRowLine(r.Action, r.Title, Sureness.Unknown, w.Get("may_do.kind.unknown"),
                UnknownWhyKey(r, here && r.SaysReads) is { } why ? w.Get(why, ("app", app)) : null)
            : r.Sureness switch
            {
                Sureness.Known => new KindRowLine(r.Action, r.Title, r.Sureness, "✓ " + w.Get("may_do.kind.known"), w.Get("may_do.kind.known_why", ("app", app))),
                Sureness.Guessed => new KindRowLine(r.Action, r.Title, r.Sureness, "? " + w.Get("may_do.kind.guessed"), w.Get("may_do.kind.guessed_why")),
                _ => new KindRowLine(r.Action, r.Title, r.Sureness, null, null),
            };
        // Each group's heading is the rule KIFF serves for its ordinary calls, and for an access gate the line under it.
        var groups = Groups(rows).Select(g => new KindGroup(g.Kind, $"{Name(w, g.Kind)} · {Rule(w, g.Rows[0])}",
            g.Rows.Select(Line).ToList()) { Lines = AccessLines(w, g.Rows[0]) }).ToList();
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
    /// <c>kinds_said</c>, and every pick still one KIFF serves on this draft's grant (<c>kind_choices</c>); <c>(false, null)</c>
    /// otherwise: picks with no such preview, or a pick the draft as read now doesn't offer, are never signed, and the Card is read
    /// again.
    /// </summary>
    public static (bool Ok, KindsPicked? Picked) ToConfirm(AgentDraft draft, IReadOnlyDictionary<string, ToolKind>? picks,
        (IReadOnlyDictionary<string, ToolKind> ReadFor, AgentDraft Shown)? preview)
    {
        if (picks is not { Count: > 0 }) return (true, null);
        if (preview is not { } p || !SamePicks(p.ReadFor, picks) || PickKey(p.Shown) != PickKey(draft)) return (false, null);
        // Each pick against the draft as read now: one its grant's kind_choices no longer lists is never signed (servedPicks).
        if (!ServedPicks(draft, picks)) return (false, null);
        var said = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var c in p.Shown.Cards ?? [])
            if (c.Id is { } id && c.KindsSaid is { } k) said[id] = k;
        if (said.Count == 0) return (false, null);
        var kinds = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (a, k) in picks) kinds[a] = Wire(k);
        return (true, new KindsPicked(kinds, said));
    }

    /// <summary>Whether every pick is one the draft's own grant serves (<c>kind_choices</c>), as read now.</summary>
    public static bool ServedPicks(AgentDraft draft, IReadOnlyDictionary<string, ToolKind> picks)
    {
        var rows = Rows(draft.Cards);
        return picks.All(p => rows.Any(r => r.Action == p.Key && r.Choices.Contains(p.Value)));
    }

    /// <summary>The same picks: each tool, each kind.</summary>
    public static bool SamePicks(IReadOnlyDictionary<string, ToolKind> a, IReadOnlyDictionary<string, ToolKind> b) =>
        a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var k) && k == p.Value);
}
