using System.Globalization;
using System.Text;
using System.Text.Json;
using Tafs.Core.Coach;
using Tafs.Core.Record;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Approvals;

/// <summary>One cap on each call of a grant: the quantity it caps (<c>sum(amount)</c>, or a count), its most, and its unit and scale.</summary>
public sealed record DraftCap(string Quantity, long Max, string? Unit = null, int? Scale = null);

/// <summary>What a grant may act on, as the iPad's <c>DraftCard.Grant.Resources</c>: only these values of one parameter.</summary>
public sealed record DraftResources(string Parameter, IReadOnlyList<string>? Values = null);

/// <summary>
/// One action a draft's Card grants: its action, its title for people, and its caps on each call; and, read so a draft can be
/// compared with the Card in force (the iPad's <c>HoldAllow</c>), its scope, the states it applies in, and its next steps.
/// </summary>
public sealed record DraftGrant(string Action, string? Title = null, IReadOnlyList<DraftCap>? PerActionMax = null,
    DraftResources? Resources = null, IReadOnlyList<string>? EntityStates = null, IReadOnlyList<string>? NextSteps = null,
    IReadOnlyList<DraftOpening>? Opens = null,
    string? ToolClass = null, string? Kind = null, string? KindFloor = null, bool KindKnown = false, bool KindUnknown = false)
{
    /// <summary>
    /// What KIFF does with the grant's calls on this Card (kiff/cloud <c>handlers/card_gate.go</c>): <c>none</c>, <c>closed</c>,
    /// <c>asks</c>, <c>limits</c>, <c>open</c> or <c>unknown</c>. Served, never worked out here from the class or the openings.
    /// </summary>
    public string? Gate { get; init; }
    /// <summary>KIFF's own words for the values an opening holds for (<c>gate_when</c>), drawn as served.</summary>
    public string? GateWhen { get; init; }
    /// <summary><c>access</c> when only the calls that may hand out access get <see cref="Gate"/> (<c>gate_why</c>).</summary>
    public string? GateWhy { get; init; }
    /// <summary>What the tool's other calls get with an access gate (<c>gate_else</c>).</summary>
    public string? GateElse { get; init; }
    /// <summary><c>guard</c> when the only count a <c>limits</c> gate rests on is KIFF's daily safety limit (<c>gate_limit</c>).</summary>
    public string? GateLimit { get; init; }
    /// <summary>
    /// <c>person_read</c> when the person's own signed "it only reads" is why a <c>limits</c> gate runs the calls within the Card's
    /// count (<c>gate_from</c>, kiff/cloud <c>gateFrom</c>): served beside <c>gate: limits</c> alone, never worked out here.
    /// </summary>
    public string? GateFrom { get; init; }
    /// <summary>
    /// The kinds KIFF lets the person sign the grant as (<c>kind_choices</c>, kiff/cloud <c>handlers/kind_choices.go</c>), in KIFF's
    /// order: served beside the class and the floor, one rule with what KIFF issues, never worked out here from them. None when KIFF
    /// serves none, or a list of another shape: then nothing is offered.
    /// </summary>
    public IReadOnlyList<string>? KindChoices { get; init; }
    /// <summary>
    /// What KIFF's own line about the tool says that it does on this Card (<c>does</c>): one of the lines' categories. It's shown and decides
    /// nothing: <see cref="ToolClass"/> is what KIFF holds the tool to, and may be stricter.
    /// </summary>
    public string? Does { get; init; }

    // ToolClass, Kind, KindFloor, KindKnown and KindUnknown: KIFF's kind for the tool, the kind the grant signs when it isn't the
    // class, the least strict kind the person may pick, whether review covers the tool, and whether KIFF doesn't know it at all
    // (ToolKinds). Read leniently and never checked by IsGrant: a field of another shape is none, and never stops the draft from
    // showing.
}

/// <summary>
/// What a grant opens (KIFF's K4 openings): a class (<c>money</c>, <c>delete</c>…), or a category, only for an argument's value.
/// Read so "Allow this from now on" compares it as a term (kiff/tafs#2509).
/// </summary>
public sealed record DraftOpening(string Class, string? Argument = null, string? Value = null);

/// <summary>
/// A total over a window: the quantity, its limit, KIFF's window, and its unit and scale; what it counts (attempts or effects,
/// KIFF's default when left out), and the parameter it's kept for each value of, when it's per item.
/// </summary>
public sealed record DraftTotal(string Quantity, long Limit, string Window, string? Unit = null, int? Scale = null,
    string? Measure = null, string? Per = null);

/// <summary>
/// A Card's terms as the person reads them before confirming, as the iPad's <c>DraftCard</c>: each action and its caps, the
/// totals, what KIFF does past a limit (<c>owner</c> asks, <c>refuse</c> refuses), and KIFF's own lines when it sends them.
/// Its other terms, as KIFF writes them, are read so a draft can be compared with the Card in force (the iPad's
/// <c>HoldAllow</c>): who holds it, where it applies, when it starts and ends, and a draft's own <c>hold_expiry</c> and
/// <c>revoked_at</c>.
/// </summary>
public sealed record DraftCard(IReadOnlyList<DraftGrant>? Grants, IReadOnlyList<DraftTotal>? Totals, string? OnExceed = null,
    IReadOnlyList<string>? KiffLines = null, string? Revises = null, DraftCard? Current = null, bool? Unchanged = null,
    string? Subject = null, IReadOnlyList<string>? Subjects = null, string? Domain = null, string? Environment = null,
    string? Location = null, string? ValidFrom = null, string? ValidUntil = null, string? HoldExpiry = null, string? RevokedAt = null,
    string? Id = null)
{
    /// <summary>
    /// KIFF's digest of the lines the person read for their kinds (<c>kinds_said</c>), on a draft read with their picks written in
    /// (<see cref="KiffDrafts.PickedPath"/>): what a confirm with those picks carries, by the Card's <see cref="Id"/>. Read
    /// leniently, never failing the draft, and never on a revision's <c>current</c>.
    /// </summary>
    public string? KindsSaid { get; init; }

    public bool AsksPastLimits => OnExceed == "owner";
    public bool IsUnchanged => Unchanged == true && Current is not null;

    /// <summary>
    /// The lines the person approves: KIFF's own, in the reader's language (cloud's <c>cardwords</c>). This PC words none of a
    /// Card's terms itself; a Card with terms KIFF sent no lines for is refused before it's drawn (<see cref="AgentDraft.Unworded"/>).
    /// </summary>
    public IReadOnlyList<string> Lines => KiffLines ?? [];

    /// <summary>Whether it has terms to read: an action or a total.</summary>
    public bool HasTerms => Grants is { Count: > 0 } || Totals is { Count: > 0 };
}

/// <summary>A connection a draft names: the one yes on the draft connects this app too, at the digest KIFF read.</summary>
public sealed record DraftConnection(string Grant, string Digest);

/// <summary>
/// A draft of a taf's Cards in KIFF, as the iPad's <c>AgentDraft</c>: its status (<c>draft</c>, <c>confirming</c>,
/// <c>confirmed</c>, <c>claimed</c>…), the version a confirmation signs, the Cards it would issue, and the name it was
/// submitted with. A claim secret is never kept here.
/// </summary>
public sealed record AgentDraft(string Id, string AgentId, string Status, string Version, IReadOnlyList<DraftCard>? Cards = null,
    string? Label = null, string? Reason = null, IReadOnlyList<string>? CardIds = null, bool? NoTools = null,
    IReadOnlyList<(string Id, DraftCard? Current)>? Retires = null, string? FromHold = null)
{
    /// <summary>
    /// Its Cards exactly as KIFF sent them, every key, as the iPad's <c>AgentDraft.rawCards</c>: the typed <see cref="Cards"/>
    /// drop one this PC can't read, so a no-app taf's Cards are counted on these too (<see cref="Coach.CoachCard.NoAppRefusal"/>). None when KIFF sent no <c>cards</c>.
    /// </summary>
    public IReadOnlyList<System.Text.Json.JsonElement>? RawCards { get; init; }

    /// <summary>
    /// What its owner reads, by category (KIFF's draft-level <c>lines</c>, design/card-lines.md), read whole or not at all
    /// (<see cref="MayDo.Read"/>): the approval draws these in place of its Cards' lines when it has them.
    /// </summary>
    public IReadOnlyList<MayDoLine> MayDoLines { get; init; } = [];

    /// <summary>KIFF's word (<c>says_in_sight</c>) that its lines carry the marks of what stays in sight: with it, a new taf's approval
    /// is its face and "What it may do"; without it nobody said, and the whole card is drawn.</summary>
    public bool SaysInSight { get; init; }

    /// <summary>The apps the draft's one yes connects too (KIFF's <c>connections</c>): none for a draft of Cards alone.</summary>
    public IReadOnlyList<DraftConnection> Connections { get; init; } = [];

    /// <summary>
    /// Coach's own tools, that this job's yes can give too (<see cref="CoachWithJob"/>): only where it was asked for
    /// (<see cref="KiffDrafts.WithCoachPath"/>) and KIFF offers it. A yes gives them only by naming the list that was drawn.
    /// </summary>
    public CoachWithJob? Coach { get; init; }

    /// <summary>One yes for the whole job, its Cards and its apps. Only a phone's key gives it, whatever this PC can sign.</summary>
    public bool WholeJob => Connections.Count > 0;

    /// <summary>
    /// Whether that yes connects <paramref name="grant"/> as planque asks for it now: by the digest of its request alone, since
    /// the draft is one for every reader and the listed digest covers the words in this reader's language too.
    /// </summary>
    public bool Connects(Kiff.PlanqueGrant grant) =>
        grant.RequestDigest is { } asked && Connections.Any(c => c.Grant == grant.Id && c.Digest == asked);

    /// <summary>
    /// Whether the lines drawn name every app that yes connects: KIFF writes one <c>connection</c> line for each, or no lines at
    /// all, and then the Cards' own lines are drawn, which name none.
    /// </summary>
    public bool NamesItsApps => MayDoLines.Count(l => l.Category == "connection") == Connections.Count;

    public bool Confirmed => Status == "confirmed";
    /// <summary>KIFF took the signature for it: confirmed, or confirmed and its key claimed since.</summary>
    public bool Signed => Status is "confirmed" or "claimed";

    /// <summary>Whether its yes was given and KIFF is issuing its Cards: nothing discards it now, and it isn't signed yet, since that can fail.</summary>
    public bool Confirming => Status == "confirming";

    /// <summary>
    /// A Card with terms (an action or a total) that comes without KIFF's own lines: a new Card's terms, the terms in force it
    /// revises, or a Card it retires, one that came with no terms at all among them: what goes is said before it's signed. This PC words no Card's terms itself, so <see cref="KiffDrafts.Read(WordBook, CloudRead)"/>
    /// refuses such a draft before anything is drawn or signed ("KIFF's words for this Card are missing"). KIFF leaves a Card's
    /// <c>lines</c> out when it can't word it, so this happens. Lines that are blank, or only direction marks, controls and
    /// characters that draw nothing (<see cref="ServedWords.Shows"/>), are no words, as on the iPhone and Android.
    /// </summary>
    public bool Unworded
    {
        get
        {
            static bool Bare(DraftCard? c) => c is { HasTerms: true } && !(c.KiffLines ?? []).Any(ServedWords.Shows);
            // A job is signed with the draft: one that can't be shown is a Card with words missing.
            if (Job is not null && !JobShown) return true;
            return (Cards ?? []).Any(c => Bare(c) || Bare(c.Current)) || (Retires ?? []).Any(r => r.Current is null || Bare(r.Current));
        }
    }

    /// <summary>
    /// A draft that takes a Card away, with none of KIFF's lines by category that this app reads (<see cref="MayDo.Read"/> keeps them whole
    /// or not at all, so one kind of line newer than this app leaves none): what goes is said nowhere, so it takes no yes here.
    /// </summary>
    public bool GoesUnsaid => Retires is { Count: > 0 } && MayDoLines.Count == 0;

    /// <summary>Its Cards were read, and not one line of it would be drawn: a sheet of it would be blank.</summary>
    public bool Blank => Cards is not null && MayDoLines.Count == 0 && !Shown().Any(s => s.Lines.Concat(s.Now).Any(ServedWords.Shows));

    /// <summary>
    /// Whether it has anything to show: a Card, a line by category, or a Card it retires. One with none draws no box, since an
    /// empty "…'s Card" would say there is one. A Card with no line of its own still shows: only no Card at all is nothing.
    /// </summary>
    public bool Says => Cards is { Count: > 0 } || MayDoLines.Count > 0 || Retires is { Count: > 0 };

    /// <summary>Each Card's lines, KIFF's own (<see cref="DraftCard.Lines"/>).</summary>
    public IReadOnlyList<IReadOnlyList<string>> CardLines => (Cards ?? []).Select(c => c.Lines).ToList();

    /// <summary>
    /// How its Cards show before Windows Hello, as the iPad's <c>DraftCardsView.shown</c>: its new Cards as one, "A new Card"
    /// (KIFF's draft has one per tool, and five panels read as five Cards to approve), each new Card's lines whole, in the
    /// draft's order, where the first of them is; a Card it revises as it is now and as it will be; one re-issued as it is,
    /// "Unchanged", its terms once. The others keep their place.
    /// Only a whole new Card that reads exactly as one already shown is left out, never a line: a Card's totals can be bare
    /// ("20 calls a day"), and the owner never sees less than they sign.
    /// </summary>
    public IReadOnlyList<DraftShown> Shown()
    {
        var cards = Cards ?? [];
        var lines = CardLines;
        var fresh = Enumerable.Range(0, cards.Count).Where(i => cards[i].Current is null).ToList();
        var shown = new List<DraftShown>();
        for (var i = 0; i < cards.Count; i++)
        {
            if (cards[i].Current is { } current)
            {
                shown.Add(cards[i].IsUnchanged ? new DraftShown(DraftShownKind.Unchanged, lines[i], [])
                    : new DraftShown(DraftShownKind.Changes, lines[i], current.Lines));
                continue;
            }
            if (i != fresh[0]) continue;
            var cardsShown = new List<IReadOnlyList<string>>();
            foreach (var f in fresh)
                if (!cardsShown.Any(c => c.SequenceEqual(lines[f]))) cardsShown.Add(lines[f]);
            shown.Add(new DraftShown(DraftShownKind.New, cardsShown.SelectMany(c => c).ToList(), []));
        }
        return shown;
    }

    /// <summary>
    /// KIFF's lines on the sheet where a version is tried or installed, by the draft's own words alone: what a change takes away has
    /// a line there, and no Card's own lines say it. None: KIFF gave no lines, and each Card is drawn by its own.
    /// </summary>
    public MayDoShown? OnSheet(WordBook w) => MayDo.Shown(w, MayDoLines) is { } shown ? shown with { OneApproval = null } : null;

    /// <summary>
    /// "Refunds assistant's Card", as KIFF heads it (<c>card_title</c>): with the name it keeps for that taf, and only what a name may hold.
    /// With a job, KIFF's title quotes it after the name, so the name alone is made here, as it is where KIFF sent no title that can be drawn as it
    /// stands. Never the agent's id; without a name, "The taf's Card".
    /// </summary>
    public string CardTitle(WordBook w) =>
        Job is null && ServedTitle is { } title && ServedWords.Shows(title) && Tafs.Core.NeedsYou.KiffHeld.Visible(title) == title ? title.Trim()
        : Label?.Trim() is { Length: > 0 } name ? w.Get("coach.card_of", ("owner", name)) : w.Get("card.the_tafs_card");

    /// <summary>What the taf is for (<c>job</c>), which the draft's version holds, so whoever signs it signs these words too. None on most drafts.</summary>
    public string? Job { get; init; }
    /// <summary>KIFF's own title for the draft (<c>card_title</c>), with the job quoted after the name where it has one.</summary>
    public string? ServedTitle { get; init; }

    /// <summary>What stands over its lines where they're signed: a job in KIFF's title, as KIFF quotes it and never in capitals; else the name.</summary>
    public (string Text, bool Quoted) Heading(WordBook w) => Job is not null && JobShown ? (ServedTitle!, true) : (CardTitle(w), false);

    /// <summary>Whether a job is on the screen whole when KIFF's title is: a title without it, or one that turns the direction or breaks the line, shows something else than what's signed.</summary>
    bool JobShown => Job is { } job && ServedTitle is { } title && ServedWords.Shows(job) && title.Contains(job, StringComparison.Ordinal)
        && Tafs.Core.NeedsYou.KiffHeld.Visible(title) == title;
}

/// <summary>What a shown group of a draft's Cards is: its new Cards together, a Card it changes, or one it re-issues as it is.</summary>
public enum DraftShownKind { New, Changes, Unchanged }

/// <summary>One group of a draft's Cards as shown: its lines (after the change), and for a Card it changes, its lines now.</summary>
public sealed record DraftShown(DraftShownKind Kind, IReadOnlyList<string> Lines, IReadOnlyList<string> Now);

/// <summary>KIFF's drafts, as the iPad's <c>KIFFClient.draft</c>: <c>GET /v1/me/agent-drafts/{id}</c> as the session.</summary>
public static class KiffDrafts
{
    public static string Path(string id) => "/v1/me/agent-drafts/" + CloudRead.PathPart(id);

    /// <summary>The draft with KIFF's offer of Coach's own tools beside it: asked for only by a PC that draws it and signs the job itself.</summary>
    public static string WithCoachPath(string id) => Path(id) + "?coach=1";

    /// <summary>
    /// The draft with the person's kinds written in, as the session (<c>draftPicked</c>): <c>GET …/agent-drafts/{id}?kind=&lt;action&gt;:&lt;kind&gt;</c>,
    /// once for each pick, in the actions' order, form-encoded. Its Cards' "You said…" lines and each Card's <c>kinds_said</c> are
    /// what a confirm with these picks is held to. None with no picks: that's the plain read.
    /// </summary>
    public static string? PickedPath(string id, IReadOnlyDictionary<string, ToolKind> picks) =>
        picks.Count == 0 ? null
            : Path(id) + "?" + string.Join("&", picks.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => "kind=" + QueryPart($"{p.Key}:{ToolKinds.Wire(p.Value)}")));

    /// <summary>
    /// KIFF's preview of Setup's read Card for a connection's re-ask (cloud's <c>previewSetupReads</c>): the unsigned
    /// <c>GET /v1/me/setup-reads/preview?grant=&lt;grant&gt;&amp;tool=&lt;name&gt;…</c>, every tool the re-ask names, form-encoded. It
    /// issues nothing. No <c>kind</c>: this PC signs no pick, so it reads the Card as the approve without picks would issue it.
    /// None with no tools or more than KIFF takes (10).
    /// </summary>
    public static string? SetupReadsPreviewPath(string grant, IReadOnlyList<string> tools) =>
        grant.Length == 0 || tools.Count is 0 or > 10 ? null
            : "/v1/me/setup-reads/preview?" + string.Join("&", tools.Select(t => "tool=" + QueryPart(t)).Prepend("grant=" + QueryPart(grant)));

    /// <summary>
    /// Setup's read Card for <paramref name="grant"/> (<c>setup-reads-&lt;grant&gt;</c>) as KIFF's preview answers it: the Card itself,
    /// or the Card of that id in its <c>cards</c>. None when it isn't one, is in another shape, or is another Card.
    /// </summary>
    public static DraftCard? SetupReadsCard(JsonElement body, string grant)
    {
        var id = "setup-reads-" + grant;
        JsonElement card;
        if (Lenient.Field(body, "cards") is { } cards)
        {
            if (cards.ValueKind != JsonValueKind.Array) return null;
            var found = cards.EnumerateArray().Where(c => Lenient.Text(c, "id") == id).ToList();
            if (found.Count == 0) return null;
            card = found[0];
        }
        else card = body;
        return IsTerms(card, card: true) && Card(card) is { } read && read.Id == id ? read : null;
    }

    /// <summary>A query value as a form encodes it: unreserved characters as they are, a space as <c>+</c>, every other byte as <c>%XX</c>.</summary>
    static string QueryPart(string s)
    {
        var b = new StringBuilder();
        foreach (var x in Encoding.UTF8.GetBytes(s))
        {
            if (x is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z' or >= (byte)'0' and <= (byte)'9' or (byte)'-' or (byte)'.' or (byte)'_' or (byte)'*')
                b.Append((char)x);
            else if (x == (byte)' ') b.Append('+');
            else b.Append('%').Append(x.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
        }
        return b.ToString();
    }

    /// <summary>
    /// A draft as KIFF answered it, or why it couldn't be read, as the iPad's <c>readCardDraft</c> keeps its
    /// <c>setupDraftErrors</c>: KIFF's own reason when it refused or wasn't reached, "KIFF didn't answer as expected" for an
    /// answer it can't read.
    /// </summary>
    /// A draft with a Card KIFF sent no words for is refused with "KIFF's words for this Card are missing", unless it's signed
    /// already (<see cref="AgentDraft.Unworded"/>); one that doesn't say what goes, with where it can be answered (<see cref="AgentDraft.GoesUnsaid"/>).
    public static (AgentDraft? Draft, string? Why) Read(WordBook w, CloudRead read) =>
        read.Answer is { } d && Read(d) is { } draft
            ? (draft.Signed ? (draft, null)
                : draft.Unworded ? (null, w.Get("approval.card_words_missing"))
                : draft.GoesUnsaid ? (null, w.Get("coach.card_other_device")) : (draft, null))
            : (null, read.Answer is null && read.Why is { } why ? why : w.Get("kiff.kiff_did_not_answer_expected"));

    /// <summary>
    /// The draft a version's sheet is drawn from, where it's tried or installed: as <see cref="Read(WordBook, CloudRead)"/>, and never one whose
    /// sheet would be blank (<see cref="AgentDraft.Blank"/>), since a yes there would be to nothing its person has read.
    /// </summary>
    public static (AgentDraft? Draft, string? Why) ReadVersions(WordBook w, CloudRead read)
    {
        var (draft, why) = Read(w, read);
        return draft is { Signed: false, Blank: true } ? (null, w.Get("coach.card_other_device")) : (draft, why);
    }

    /// <summary>A quantity that adds an amount up (<c>sum(amount_cents)</c>), not a count.</summary>
    public static bool IsSum(string quantity) => quantity.StartsWith("sum(", StringComparison.OrdinalIgnoreCase);

    /// <summary>An amount in KIFF's unit and scale, or bare with none, as the iPad's <c>KIFFMapping.money</c>.</summary>
    public static KiffAmount Money(long minor, string? unit, int? scale) =>
        string.IsNullOrEmpty(unit) ? new KiffAmount(minor, null, 0) : new KiffAmount(minor, unit, scale ?? 0);

    /// <summary>
    /// A draft, read as strictly as the iPad's decoder: its id, agent, status and version are required; each Card, grant, cap
    /// and total in its shape, and one it can't read fails the draft; so does a scale past <see cref="KiffAmount.MaxScale"/>.
    /// Fields KIFF adds later are no matter.
    /// </summary>
    public static AgentDraft? Read(JsonElement d)
    {
        string[] required = ["id", "agent_id", "status", "version"];
        string[] optional = ["claim_secret", "reason", "label", "from_hold", "job", "card_title"];
        if (!required.All(n => Shape.Required(d, n, Shape.Text)) || !optional.All(n => Shape.Optional(d, n, Shape.Text))
            || !Shape.Optional(d, "card_ids", v => Shape.List(v, Shape.Text)) || !Shape.Optional(d, "no_tools", Shape.Bool)
            || !Shape.Optional(d, "cards", v => Shape.List(v, c => IsTerms(c, card: true)))
            || !Shape.Optional(d, "retires", v => Shape.List(v, r => Shape.Required(r, "id", Shape.Text) && Shape.Optional(r, "current", c => IsTerms(c, card: false))))
            || !Shape.Optional(d, "connections", v => Shape.List(v, c => Shape.Required(c, "grant", Shape.Text) && Shape.Required(c, "digest", Shape.Text))))
            return null;
        string? T(string n) => Lenient.Text(d, n);
        return new AgentDraft(T("id")!, T("agent_id")!, T("status")!, T("version")!,
            Lenient.Field(d, "cards") is { ValueKind: JsonValueKind.Array } cards ? cards.EnumerateArray().Select(Card).ToList() : null,
            T("label"), T("reason"),
            Lenient.Field(d, "card_ids") is { ValueKind: JsonValueKind.Array } ids ? ids.EnumerateArray().Select(i => i.GetString()!).ToList() : null,
            Lenient.Field(d, "no_tools") is { ValueKind: JsonValueKind.True or JsonValueKind.False } nt ? nt.GetBoolean() : null,
            Lenient.Field(d, "retires") is { ValueKind: JsonValueKind.Array } r
                ? r.EnumerateArray().Select(x => (Lenient.Text(x, "id")!, Lenient.Field(x, "current") is { ValueKind: JsonValueKind.Object } c ? Card(c) : null)).ToList()
                : null,
            T("from_hold"))
        {
            RawCards = Lenient.Field(d, "cards") is { ValueKind: JsonValueKind.Array } raw ? raw.EnumerateArray().Select(c => c.Clone()).ToList() : null,
            MayDoLines = MayDo.Read(d),
            SaysInSight = Lenient.Field(d, "says_in_sight") is { ValueKind: JsonValueKind.True },
            Coach = CoachWithJob.Read(d),
            Job = T("job") is { Length: > 0 } job ? job : null, ServedTitle = T("card_title"),
            Connections = Lenient.Field(d, "connections") is { ValueKind: JsonValueKind.Array } named
                ? named.EnumerateArray().Select(c => new DraftConnection(Lenient.Text(c, "grant")!, Lenient.Text(c, "digest")!)).ToList() : [],
        };
    }

    static readonly string[] TermWords = ["id", "on_exceed", "subject", "domain", "environment", "location", "valid_from", "valid_until"];

    /// <summary>A Card's terms in their shape, as the iPad's <c>DraftCard</c> (with <paramref name="card"/>) or <c>Terms</c>.</summary>
    static bool IsTerms(JsonElement c, bool card) =>
        c.ValueKind == JsonValueKind.Object && TermWords.All(n => Shape.Optional(c, n, Shape.Text))
        && Shape.Optional(c, "lines", v => Shape.List(v, Shape.Text)) && Shape.Optional(c, "subjects", v => Shape.List(v, Shape.Text))
        && Shape.Optional(c, "grants", v => Shape.List(v, IsGrant)) && Shape.Optional(c, "aggregates", v => Shape.List(v, IsTotal))
        && (!card || (new[] { "revises", "hold_expiry", "revoked_at" }.All(n => Shape.Optional(c, n, Shape.Text))
            && Shape.Optional(c, "unchanged", Shape.Bool) && Shape.Optional(c, "current", t => IsTerms(t, card: false))));

    static bool IsGrant(JsonElement g) =>
        Shape.Required(g, "action", Shape.Text) && Shape.Optional(g, "title", Shape.Text)
        && Shape.Optional(g, "per_action_max", v => Shape.List(v, c => Shape.Required(c, "quantity", Shape.Text) && Shape.Required(c, "max", Shape.Int)
            && Shape.Optional(c, "unit", Shape.Text) && Shape.Optional(c, "scale", IsScale)))
        && Shape.Optional(g, "resources", r => Shape.Required(r, "parameter", Shape.Text) && Shape.Optional(r, "values", v => Shape.List(v, Shape.Text)))
        && Shape.Optional(g, "entity_states", v => Shape.List(v, Shape.Text)) && Shape.Optional(g, "next_steps", v => Shape.List(v, Shape.Text))
        && Shape.Optional(g, "opens", v => Shape.List(v, o => Shape.Required(o, "class", Shape.Text)
            && Shape.Optional(o, "argument", Shape.Text) && Shape.Optional(o, "value", Shape.Text)));

    static bool IsTotal(JsonElement a) =>
        Shape.Required(a, "quantity", Shape.Text) && Shape.Required(a, "limit", Shape.Int) && Shape.Required(a, "window", Shape.Text)
        && Shape.Optional(a, "unit", Shape.Text) && Shape.Optional(a, "scale", IsScale)
        && Shape.Optional(a, "measure", Shape.Text) && Shape.Optional(a, "per", Shape.Text);

    /// <summary>
    /// A scale an amount can be written with (<see cref="KiffAmount.MaxScale"/>): a draft with one past it isn't shown, so a
    /// Card is never confirmed with an amount the person couldn't read.
    /// </summary>
    static bool IsScale(JsonElement s) => Shape.Int(s) && s.GetDouble() <= KiffAmount.MaxScale;

    /// <summary>A kind field's text, trimmed, or none when it's missing, blank or of another shape.</summary>
    static string? Kinded(JsonElement g, string name) => Lenient.Text(g, name)?.Trim() is { Length: > 0 } t ? t : null;

    /// <summary>A list of kind names, read leniently: none when it's missing, not a list, or holds anything but text.</summary>
    static IReadOnlyList<string>? KindList(JsonElement g, string name) =>
        Lenient.Field(g, name) is { ValueKind: JsonValueKind.Array } a && a.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String)
            ? a.EnumerateArray().Select(x => x.GetString()!.Trim()).ToList()
            : null;

    static DraftCard Card(JsonElement c)
    {
        static IReadOnlyList<T>? List<T>(JsonElement o, string n, Func<JsonElement, T> each) =>
            Lenient.Field(o, n) is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray().Select(each).ToList() : null;
        static IReadOnlyList<string>? Texts(JsonElement o, string n) => List(o, n, t => t.GetString()!);
        string? T(string n) => Lenient.Text(c, n);
        return new DraftCard(
            List(c, "grants", g => new DraftGrant(Lenient.Text(g, "action")!, Lenient.Text(g, "title"),
                List(g, "per_action_max", x => new DraftCap(Lenient.Text(x, "quantity")!, Lenient.Long(x, "max") ?? (long)x.GetProperty("max").GetDouble(),
                    Lenient.Text(x, "unit"), Lenient.Int(x, "scale"))),
                Lenient.Field(g, "resources") is { ValueKind: JsonValueKind.Object } r ? new DraftResources(Lenient.Text(r, "parameter")!, Texts(r, "values")) : null,
                Texts(g, "entity_states"), Texts(g, "next_steps"),
                List(g, "opens", o => new DraftOpening(Lenient.Text(o, "class")!, Lenient.Text(o, "argument"), Lenient.Text(o, "value"))),
                Kinded(g, "tool_class"), Kinded(g, "kind"), Kinded(g, "kind_floor"), Lenient.Bool(g, "kind_known"), Lenient.Bool(g, "kind_unknown"))
                {
                    // The gate KIFF serves on the grant, read leniently as the kind fields are: another shape is none.
                    Gate = Kinded(g, "gate"), GateWhen = Kinded(g, "gate_when"), GateWhy = Kinded(g, "gate_why"),
                    GateElse = Kinded(g, "gate_else"), GateLimit = Kinded(g, "gate_limit"), GateFrom = Kinded(g, "gate_from"),
                    KindChoices = KindList(g, "kind_choices"), Does = Kinded(g, "does"),
                }),
            List(c, "aggregates", a => new DraftTotal(Lenient.Text(a, "quantity")!, Lenient.Long(a, "limit") ?? (long)a.GetProperty("limit").GetDouble(),
                Lenient.Text(a, "window")!, Lenient.Text(a, "unit"), Lenient.Int(a, "scale"), Lenient.Text(a, "measure"), Lenient.Text(a, "per"))),
            T("on_exceed"), Texts(c, "lines"), T("revises"),
            Lenient.Field(c, "current") is { ValueKind: JsonValueKind.Object } cur ? Card(cur) : null,
            Lenient.Field(c, "unchanged") is { ValueKind: JsonValueKind.True or JsonValueKind.False } u ? u.GetBoolean() : null,
            T("subject"), Texts(c, "subjects"), T("domain"), T("environment"), T("location"), T("valid_from"), T("valid_until"),
            T("hold_expiry"), T("revoked_at"), T("id"))
        { KindsSaid = Kinded(c, "kinds_said") };
    }
}
