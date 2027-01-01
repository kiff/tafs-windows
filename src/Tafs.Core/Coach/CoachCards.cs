using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Coach;

/// <summary>One choice of a question, as Coach wrote it: what's sent back, what it says, and what it means.</summary>
public sealed record CardChoice(string Value, string Label, string? Description = null);

/// <summary>One of several questions Coach asks at once, as the iPad's <c>SetupComponent.Question</c>: every word is Coach's.</summary>
public sealed record CardQuestion(string Id, string Text, IReadOnlyList<CardChoice> Options, bool Multi = false, string? Note = null);

/// <summary>
/// One card Coach shows in its thread, as the iPad's <c>SetupComponent</c>: its kind (<c>notice</c>, <c>confirm</c>,
/// <c>questions</c>…), its id (what an answer is sent for), its words, a confirm's options, a questions card's questions,
/// and whether its run waits on it. A card grants nothing.
/// </summary>
public sealed record CoachCard(string Kind, string Id, string? Title = null, string? Text = null, string? Tone = null,
    IReadOnlyList<CardChoice>? Options = null, IReadOnlyList<CardQuestion>? Questions = null, string? Waits = null,
    IReadOnlyList<PlanStep>? Steps = null, CardTaf? Taf = null, string? Yes = null)
{
    public static readonly string[] Kinds = ["steps", "notice", "confirm", "questions", "approval", "sign_in", "result", "knob", "app_event", "drive", "door", "ask_taf"];

    /// <summary>
    /// Whether this app knows the card's kind. One it doesn't is kept, never left out, since it may wait on the person, and said
    /// while unanswered (<see cref="OtherDeviceCard"/>, Android's <c>UnknownCard</c>, tafs#3607).
    /// </summary>
    public bool Known => Kinds.Contains(Kind);

    /// <summary>When the card stops waiting, as tafs cloud sends it (<c>expires</c>), read leniently: a time it can't read is none.</summary>
    public DateTimeOffset? Expires { get; init; }

    /// <summary>An approval's planque grant id, KIFF's draft id (the taf's Cards), and the vendor's host.</summary>
    public string? Grant { get; init; }
    public string? Draft { get; init; }
    public string? Service { get; init; }
    /// <summary>tafs cloud's line for a connection already connected (<c>connection: {done, words}</c>), drawn in place of its words.</summary>
    public string? ConnectionDone { get; init; }
    /// <summary>tafs cloud's mark of what the approval signs (<c>signs</c>): none when it didn't say.</summary>
    public CardSigns? Signs { get; init; }
    /// <summary>
    /// tafs cloud's words for a sign-in wider than the job (<c>wider: {words}</c>), in the reader's language:
    /// planque couldn't narrow it (<c>usual_access</c>), so it asks for more access than the taf uses. None when it didn't say.
    /// </summary>
    public string? Wider { get; init; }

    /// <summary>
    /// That the card's request for a connection is over (<c>ended</c>): nobody answered it in time, it was turned down elsewhere, or a newer
    /// one took its place. Such a card waits on nobody, whatever its <c>waits</c> still says: nothing can be approved over it.
    /// </summary>
    public EndedAsk? Ended { get; init; }

    /// <summary>A card's taf (tafs cloud's id): a door card's, read with its draft (Coach's <c>taf_door_api</c>), or a dial card's (K4).</summary>
    public string? TafId { get; init; }
    /// <summary>A door card's draft, read from tafs cloud by it: the card carries no words of Coach's.</summary>
    public string? DraftId { get; init; }
    /// <summary>A dial card's version, the one Coach drafted for the taf (K4); an app-event card's, the live one it was shown for.</summary>
    public int? Version { get; init; }
    /// <summary>
    /// An app-event card's stop on the live dial (<c>trg_event_N</c>, as the dial's <c>waits_on_owner</c> names it): the card is
    /// drawn from that stop, read from the taf's dial, and carries no words of Coach's.
    /// </summary>
    public string? Trigger { get; init; }

    /// <summary>A confirm's notice (<c>agrees</c>): the id of the rules notice its Agree agrees to.</summary>
    public string? Agrees { get; init; }

    /// <summary>
    /// tafs cloud's word on a confirm that asks for an Agree (<c>agreeable</c>): whether the notice it agrees to was drawn whole
    /// above it, the check it runs at Agree. A word of another shape, or none, is no.
    /// </summary>
    public bool Agreeable { get; init; }

    /// <summary>The option by which the owner agrees to a rules notice, as tafs cloud sends it.</summary>
    public const string Agree = "agree";

    /// <summary>Whether a confirm offers <see cref="Agree"/>.</summary>
    public bool OffersAgree => Kind == "confirm" && (Options?.Any(o => o.Value == Agree) ?? false);

    /// <summary>A no-app approval's draft version, as tafs cloud read it with its words (<c>draft_version</c>).</summary>
    public string? DraftVersion { get; init; }

    /// <summary>
    /// An approval for a taf with no app (kiff/tafs docs/api.md): it names KIFF's draft and no grant, so nothing of planque's says
    /// what it approves. As the iPad's <c>isNoApp</c> and Android's <c>isNoAppCard</c>.
    /// </summary>
    public bool IsNoApp => Kind == "approval" && string.IsNullOrWhiteSpace(Grant) && !string.IsNullOrWhiteSpace(Draft);

    // Words that draw nothing are none (table B, B2g/B2h): no Approve under a blank title or text.
    static string? Line(string? s) => s is not null && ServedWords.Shows(s) ? Tafs.Core.NeedsYou.KiffHeld.Visible(s).Trim() : null;

    /// <summary>
    /// What a no-app approval says it approves, as tafs cloud checked it: its title ("Set up …") and its text when it has one, only on
    /// its mark that this approval signs the draft (<c>signs.card: true</c>), with the draft's version it read. None, and the card
    /// offers no Approve. As the iPad's <c>noAppWords</c>.
    /// </summary>
    public NoAppWords? NoAppWords =>
        IsNoApp && Signs?.Card == true && Line(Title) is { } title && Line(DraftVersion) is { } version
            ? new NoAppWords(title, Line(Text), version) : null;

    /// <summary>
    /// The words a no-app card may be approved under: tafs cloud's checked words, and this PC's own read of KIFF's draft agreeing
    /// with them: the card's draft, still a draft (`status` "draft", as tafs cloud takes it), at the very version the words were read
    /// at, connecting no app, with what it holds said (<see cref="NoAppRefusal"/>). Two sources, so what this PC approves with no app
    /// is never vouched for by tafs cloud alone. None, and no Approve. As the iPad's <c>noAppApprovable</c>.
    /// </summary>
    /// <param name="draft">The draft as drawn: with the person's kinds picked, KIFF's preview for them.</param>
    public NoAppWords? NoAppApprovable(Tafs.Core.Approvals.AgentDraft? draft) =>
        NoAppWords is { } words && draft is { WholeJob: false } && draft.Id == Draft && draft.Status == "draft" && draft.Version == words.DraftVersion
        && NoAppRefusal(words, draft) is null ? words : null;

    /// <summary>
    /// The words a tap on Approve goes under: those of <see cref="NoAppApprovable"/>, and the same check on a draft that's signed
    /// already while its card still waits. tafs cloud never heard of that signature: the tap tells it, and signs nothing more.
    /// </summary>
    public NoAppWords? NoAppTapped(Tafs.Core.Approvals.AgentDraft? draft) =>
        NoAppApprovable(draft is { Signed: true } ? draft with { Status = "draft" } : draft);

    /// <summary>
    /// Coach's own tools as this card draws them, and so all that its yes may name: only beside a job's Card that this PC approves by
    /// itself. KIFF offers them on a job with no Card too, where nothing is drawn of them, so nothing is given.
    /// </summary>
    public Tafs.Core.Approvals.CoachWithJob? CoachTools(Tafs.Core.Approvals.AgentDraft? draft) =>
        IsNoApp && draft is { Cards.Count: > 0, Coach: { } coach } && NoAppTapped(draft) is not null ? coach : null;

    /// <summary>
    /// Why a no-app draft isn't approved here, by name, or none. A draft whose Cards weren't read (no <c>cards</c> list) is never taken
    /// as holding none, and the raw and typed reads must hold as many. One that holds a Card needs KIFF's lines for it
    /// (<see cref="Tafs.Core.Approvals.AgentDraft.MayDoLines"/>, read whole or not at all): they're what the card draws, so a Card no
    /// one drew is never signed, and tafs cloud's text beside them, said of a draft with no Card, isn't so. One that holds none has only
    /// that text to say what it is.
    /// </summary>
    public static string? NoAppRefusal(NoAppWords words, Tafs.Core.Approvals.AgentDraft draft)
    {
        if (draft.Cards is not { } typed || draft.RawCards is not { } raw) return "cards_not_read";
        if (typed.Count != raw.Count) return "cards_read_differently";
        // KIFF's lines don't say whose Card it is, so a Card for anyone but the draft's own agent is refused here.
        if (typed.Count > 0 && string.IsNullOrWhiteSpace(draft.AgentId)) return "no_agent";
        if (typed.Any(c => c.Subject is { } one && one != draft.AgentId || c.Subjects?.Any(s => s != draft.AgentId) == true)) return "subject";
        if (typed.Count > 0) return words.Text is not null ? "text_and_cards" : draft.MayDoLines.Count > 0 ? null : "lines_missing";
        return words.Text is null ? "no_text" : null;
    }

    /// <summary>
    /// KIFF's preview for the person's kinds, as this no-app card takes it: one that couldn't be approved (<see cref="NoAppRefusal"/>)
    /// is no preview, with why, so what was picked is dropped and said, and the card never loses the Card it drew.
    /// </summary>
    public (Tafs.Core.Approvals.AgentDraft? Preview, string? Why) NoAppPreview(Tafs.Core.Approvals.AgentDraft? preview, string? why, Tafs.Core.Words.WordBook w) =>
        preview is null || NoAppWords is not { } words || NoAppRefusal(words, preview) is not { } refused ? (preview, why)
            : (null, w.Get(refused == "lines_missing" ? "approval.card_words_missing" : "version.out_of_date_card"));

    /// <summary>
    /// A no-app card tafs cloud marked as nothing this PC can sign: <c>signs</c> sent, <c>card</c> false, and no checked words. It
    /// says so at once (tafs cloud's words when it sends some), never "Reading…". As the iPad's <c>unsignableNoApp</c>.
    /// </summary>
    public bool UnsignableNoApp => IsNoApp && Signs?.Card == false && NoAppWords is null;

    /// <summary>What an <see cref="UnsignableNoApp"/> card says: tafs cloud's words for it when it sends some.</summary>
    public string? UnsignableWords => UnsignableNoApp ? Line(Signs?.Words) : null;

    /// <summary>A notice's rules (<c>rules</c>), counted: none when it carries no list (read leniently: a card of another kind may say otherwise).</summary>
    public int? Rules { get; init; }

    /// <summary>A notice's rules' headings (<c>rules[i].title</c>), in order, as drawn (<see cref="ServedWords.Drawn"/>); none where a rule has none.</summary>
    public IReadOnlyList<string?>? RuleTitles { get; init; }

    /// <summary>
    /// A rules notice's rows, where tafs cloud serves them (kiff/tafs docs/coach.md, "The notice's rows"): KIFF's preview of the
    /// Cards its rules build (<c>cards</c>), each with KIFF's lines and the rule it sits under. Its text is then only the lead-in.
    /// </summary>
    public IReadOnlyList<NoticeRowCard>? NoticeCards { get; init; }

    /// <summary>KIFF's title for the rows' Cards (<c>card_title</c>).</summary>
    public string? CardTitle { get; init; }

    /// <summary>KIFF's title as drawn (<see cref="ServedWords.Drawn"/>); none when it draws nothing.</summary>
    public string? CardTitleDrawn => ServedWords.Drawn(CardTitle);

    /// <summary>The digest of the rows (<c>rows_digest</c>): an Agree over them carries it, and tafs cloud refuses one over other rows.</summary>
    public string? RowsDigest { get; init; }

    /// <summary>Why a notice served with rows has none (<c>lines_error</c>): no rows, and no Agree under it.</summary>
    public string? LinesError { get; init; }

    /// <summary>Whether tafs cloud served this notice with KIFF's rows (or said why it has none), as Android reads it: then only those rows are agreed to.</summary>
    public bool ServedRows => NoticeCards is not null || LinesError is not null || RowsDigest is not null;

    /// <summary>
    /// A rules notice's rows as drawn and agreed to, as the iPhone's <c>agreeableRows</c> and Android's <c>servesRows</c> with
    /// <c>rowsByRule</c>: each rule's heading with KIFF's lines for the Cards under it, in the rules' order, then the Cards under no
    /// rule (or a rule the notice lacks), with no heading. Every Card served is drawn once. None, and no Agree, when KIFF sent no
    /// Cards, couldn't word them (<see cref="LinesError"/>), left a Card with no line that draws, or tafs cloud sent no digest.
    /// </summary>
    public IReadOnlyList<RuleRows>? AgreeableRows
    {
        get
        {
            if (Kind != "notice" || LinesError is not null || string.IsNullOrWhiteSpace(RowsDigest) || Rules is null
                || NoticeCards is not { Count: > 0 } cards || cards.Any(c => c.Drawn.Count == 0)) return null;
            var titles = RuleTitles ?? [];
            var groups = new List<RuleRows>();
            for (var i = 0; i < titles.Count; i++)
            {
                var under = cards.Where(c => c.Rule == i).Select(c => c.Drawn).ToList();
                if (under.Count > 0) groups.Add(new RuleRows(titles[i], under));
            }
            var loose = cards.Where(c => c.Rule is not { } r || r < 0 || r >= titles.Count).Select(c => c.Drawn).ToList();
            if (loose.Count > 0) groups.Add(new RuleRows(null, loose));
            return groups;
        }
    }

    /// <summary>
    /// Whether a notice's rules are drawn whole: served with KIFF's rows (or why there are none), only on those rows; served as
    /// before, it's a rules notice. Whether its text says each rule is tafs cloud's check, at Agree and at Approve.
    /// The one check an Agree and an Approve both stand on.
    /// </summary>
    public bool RulesDrawn => ServedRows ? AgreeableRows is not null : Kind == "notice" && Rules is not null;

    /// <summary>
    /// Whether a confirm may offer Agree, as tafs cloud checks at Agree and every app does: only when the notice it names is
    /// drawn in the same session at or before it, with its rules (<see cref="RulesDrawn"/>), so nothing is
    /// agreed to unseen. The notice is the newest card with that id there, the later one in the thread on a tie. A confirm that
    /// offers Agree and names no notice ties it to no rules, so Agree isn't offered; one that offers no Agree is offered as it comes.
    /// </summary>
    public static bool AgreedNoticeShown(ShownCard confirm, IEnumerable<ShownCard> thread)
    {
        if (confirm.Card.Agrees is null) return !confirm.Card.OffersAgree;
        return AgreedNotice(confirm, thread) is { } notice && notice.Card.RulesDrawn;
    }

    /// <summary>
    /// Whether an approval may offer Approve, as far as its rules go: one tap agrees to the rules notice it came with and signs
    /// its Card (kiff/tafs docs/coach.md, "One yes for a job"), so that notice is drawn whole here first
    /// (<see cref="RulesDrawn"/>). It's the newest rules notice in the same conversation at or before the approval, the later one
    /// in the thread on a tie. An approval of a connection alone signs no Card, and one with no rules notice before it has none to
    /// draw: tafs cloud answers for those, and for an approval that a newer notice has replaced.
    /// </summary>
    public static bool ApprovedNoticeShown(ShownCard approval, IEnumerable<ShownCard> thread) =>
        approval.Card.Draft is null
        || thread.Select((c, i) => (c, i))
            .Where(x => x.c.Session == approval.Session && x.c.Card is { Kind: "notice" } n && (n.Rules is not null || n.ServedRows)
                && x.c.FirstAt <= approval.FirstAt)
            .OrderBy(x => x.c.FirstAt).ThenBy(x => x.i).Select(x => x.c).LastOrDefault() is not { } notice
        || notice.Card.RulesDrawn;

    /// <summary>
    /// The notice a confirm agrees to: the newest card with its <c>agrees</c> id in the same conversation, at or before it, the
    /// later one in the thread on a tie. None when it names none.
    /// </summary>
    public static ShownCard? AgreedNotice(ShownCard confirm, IEnumerable<ShownCard> thread) =>
        confirm.Card.Agrees is not { } id ? null
        : thread.Select((c, i) => (c, i))
            .Where(x => x.c.Session == confirm.Session && x.c.Card.Id == id && x.c.FirstAt <= confirm.FirstAt)
            .OrderBy(x => x.c.FirstAt).ThenBy(x => x.i).Select(x => x.c).LastOrDefault();

    /// <summary>
    /// The digest an Agree on this confirm sends: its notice's rows' (<see cref="RowsDigest"/>), only when those rows are drawn
    /// (<see cref="AgreeableRows"/>); none for a notice served as before. Read when the confirm is drawn, so an Agree sends the
    /// rows the person saw, never rows read in after.
    /// </summary>
    public static string? DrawnDigest(ShownCard confirm, IEnumerable<ShownCard> thread) =>
        AgreedNotice(confirm, thread)?.Card is { AgreeableRows: not null } notice ? notice.RowsDigest : null;

    /// <summary>
    /// Whether a confirm may offer Agree, as the phones and the Mac do: its notice drawn here
    /// (<see cref="AgreedNoticeShown"/>), and tafs cloud's word that its text says each rule (<see cref="Agreeable"/>).
    /// A confirm that offers no Agree is offered as it comes; one tafs cloud said nothing on offers no Agree.
    /// </summary>
    public static bool MayAgree(ShownCard confirm, IEnumerable<ShownCard> thread) =>
        !confirm.Card.OffersAgree || (AgreedNoticeShown(confirm, thread) && confirm.Card.Agreeable);
}

/// <summary>
/// One of KIFF's preview Cards on a rules notice: KIFF's lines for it, and the index of the rule it sits under (none: under no
/// rule). <see cref="Drawn"/> is its lines as drawn, a line that draws nothing dropped.
/// </summary>
public sealed record NoticeRowCard(IReadOnlyList<string> Lines, int? Rule)
{
    public IReadOnlyList<string> Drawn { get; } = Lines.Select(ServedWords.Drawn).OfType<string>().ToList();
}

/// <summary>A rule's heading (none for the Cards under no rule) and KIFF's rows for each Card under it.</summary>
public sealed record RuleRows(string? Title, IReadOnlyList<IReadOnlyList<string>> Rows);

/// <summary>A no-app approval's words as tafs cloud checked them: its title, its text, and the draft version they were read at.</summary>
public sealed record NoAppWords(string Title, string? Text, string DraftVersion);

/// <summary>
/// What an approval's signature covers, as tafs cloud marks it (the iPad's <c>SetupComponent.Signs</c>): whether the taf's
/// Card is in it, the Card section's heading when it isn't ("Its Card: you approve it next"), and whether Approve is a tap
/// in an approval window or the person every time. Read leniently: a field of another shape is none.
/// </summary>
public sealed record CardSigns(bool? Card, string? Words, string? Takes)
{
    /// <summary>The Card isn't signed by this approval: it comes next.</summary>
    public bool CardNext => Card == false;

    /// <summary>The approve is for the connection alone, and it signs something: tafs cloud marks one that signs nothing <c>takes: none</c>.</summary>
    public bool ConnectionAlone => CardNext && Takes != "none";
}

/// <summary>
/// What sending a card's answer came to, as the iPad's <c>answer(_:_:)</c>: sent (the thread is read again); a card that
/// doesn't wait any more (409, read again); refused for want of the AI-data consent (the card stays as chosen); or not reached.
/// </summary>
public enum CardSent { Sent, ReadAgain, Consent, NotReached }

/// <summary>
/// The taf a result card hands over, as the iPad's <c>SetupComponent.Taf</c>: its KIFF agent and name; for an improvement,
/// the tafs cloud id of the taf it's the next version of (<paramref name="Improves"/>), and what changed.
/// </summary>
public sealed record CardTaf(string Agent, string Name, string? Improves = null, string? Note = null);

/// <summary>
/// What tafs cloud made of a result it answered itself, as the iPad's <c>CardAnswer.Outcome</c>, each part read on its own:
/// the taf it set up, the version it made, why it made neither, or its words when no plan lets the taf run.
/// </summary>
public sealed record CardOutcome(string? TafId, int? Version, string? Failed, string? PlanNeeded);

/// <summary>One step of Coach's plan, as the iPad's <c>SetupComponent.Step</c>: its words, and pending, active, done, failed or skipped.</summary>
public sealed record PlanStep(string Label, string Status)
{
    /// <summary>The step the plan is at, as the iPad's <c>SetupPlan.current</c>: the active one, else the first not yet done, else the last.</summary>
    public static PlanStep? Current(IReadOnlyList<PlanStep> steps) =>
        steps.FirstOrDefault(s => s.Status == "active") ?? steps.FirstOrDefault(s => s.Status is "pending" or "failed") ?? steps.LastOrDefault();
}

/// <summary>
/// A field's shape as Swift's decoder checks it: a required field is there and of its shape; an optional one is absent,
/// null, or of its shape. Words are strings; a yes-or-no is true or false; a number is whole.
/// </summary>
static class Shape
{
    public static bool Required(JsonElement o, string name, Func<JsonElement, bool> fits) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && fits(v);

    public static bool Optional(JsonElement o, string name, Func<JsonElement, bool> fits) =>
        o.ValueKind == JsonValueKind.Object && (!o.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null || fits(v));

    public static bool Text(JsonElement v) => v.ValueKind == JsonValueKind.String;

    public static bool Bool(JsonElement v) => v.ValueKind is JsonValueKind.True or JsonValueKind.False;

    public static bool Int(JsonElement v) => v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && d == Math.Floor(d) && Math.Abs(d) < 9e15;

    public static bool List(JsonElement v, Func<JsonElement, bool> each) => v.ValueKind == JsonValueKind.Array && v.EnumerateArray().All(each);
}

/// <summary>A card's answer as kiff/agents recorded it (the iPad's <c>CardAnswer</c>): its state, its words, and when.</summary>
/// <param name="Answer">tafs cloud's stored answer, free of any language (<c>approved</c>, <c>declined</c>, <c>failed: …</c>): what an
/// approval's outcome is read from. None from a tafs cloud before it.</param>
/// <param name="TakenBack">Coach took the card back (<c>taken_back</c>), on the person's own words: tafs cloud's mark beside <c>no_answer</c>.</param>
public sealed record CardAnswer(string State, string Words, DateTimeOffset? At, CardOutcome? Outcome = null, string? Answer = null, bool TakenBack = false);

/// <summary>
/// A card as the thread holds it (the iPad's <c>ShownComponent</c>): where it first appeared, its latest version, and its
/// answer once recorded. <see cref="Ref"/> is which card it is: tafs cloud's key, else its conversation and id.
/// </summary>
public sealed record ShownCard(DateTimeOffset FirstAt, string Session, string Run, CoachCard Card, CardAnswer? Answer = null, string? Key = null)
{
    public string Ref => Key ?? $"{Session}#{Card.Id}";

    /// <summary>
    /// A shown card from tafs cloud, as the iPad's <c>Shown</c>: one without its time, conversation, run or a card it can read
    /// is left out; an answer it can't read leaves the card unanswered.
    /// </summary>
    public static ShownCard? Read(JsonElement s)
    {
        if (Lenient.At(s, "at") is not { } at || Lenient.Text(s, "session") is not { } session || Lenient.Text(s, "run") is not { } run
            || Lenient.Field(s, "component") is not { } c || ReadCard(c) is not { } card) return null;
        return new(at, session, run, card, Recorded(Lenient.Field(s, "answer")), Lenient.Text(s, "key"));
    }

    /// <summary>
    /// A recorded answer, as the iPad's <c>CardAnswer</c> read with <c>try?</c>: its state, words and who answered are each
    /// absent, null or words, or the card is unanswered; a time it can't read is no time.
    /// </summary>
    static CardAnswer? Recorded(JsonElement? field)
    {
        if (field is not { ValueKind: JsonValueKind.Object } a || !Shape.Optional(a, "state", Shape.Text) || !Shape.Optional(a, "words", Shape.Text)
            || !Shape.Optional(a, "by", Shape.Text)) return null;
        return new CardAnswer(Lenient.Text(a, "state") ?? "answered", Lenient.Text(a, "words") ?? "", Lenient.At(a, "at"), Outcome(Lenient.Field(a, "outcome")),
            Lenient.Text(a, "answer"), a.TryGetProperty("taken_back", out var back) && back.ValueKind == JsonValueKind.True);
    }

    /// <summary>The outcome as the iPad reads it with <c>try?</c>, part by part: one part of another shape is none, never the rest.</summary>
    static CardOutcome? Outcome(JsonElement? field)
    {
        if (field is not { ValueKind: JsonValueKind.Object } o) return null;
        var planNeeded = Lenient.Field(o, "plan_needed") is { ValueKind: JsonValueKind.Object } p && Lenient.Text(p, "words")?.Trim() is { Length: > 0 } words
            ? words : null;
        return new CardOutcome(Lenient.Text(o, "taf_id"), Lenient.Field(o, "version") is { } v && Shape.Int(v) ? (int)v.GetDouble() : null,
            Lenient.Text(o, "failed"), planNeeded);
    }

    /// <summary>
    /// A card as the iPad's synthesized <c>SetupComponent</c> decoder reads it: its kind (any, said when this app doesn't know it) and id are
    /// required; every other field it declares is absent, null, or of its own shape, and one of another shape fails the card,
    /// whether this app keeps it yet or not.
    /// </summary>
    static CoachCard? ReadCard(JsonElement c)
    {
        // A kind this app doesn't know is read too (CoachCard.Known), so the thread says it's there; an empty type doesn't read.
        if (c.ValueKind != JsonValueKind.Object || !Shape.Required(c, "type", Shape.Text) || string.IsNullOrWhiteSpace(c.GetProperty("type").GetString())
            || !Shape.Required(c, "id", Shape.Text)) return null;
        foreach (var text in (string[])["title", "text", "tone", "grant", "draft", "service", "yes", "no", "note", "waits", "taf_id", "draft_id", "trigger", "agrees", "card_title", "lines_error", "rows_digest"])
            if (!Shape.Optional(c, text, Shape.Text)) return null;
        if (!Shape.Optional(c, "steps", v => Shape.List(v, Step)) || !Shape.Optional(c, "options", v => Shape.List(v, Option))
            || !Shape.Optional(c, "questions", v => Shape.List(v, Question)) || !Shape.Optional(c, "taf", Taf)
            || !Shape.Optional(c, "tools", v => Shape.List(v, Shape.Text)) || !Shape.Optional(c, "version", Shape.Int)
            || !Shape.Optional(c, "connection", Connection) || !Shape.Optional(c, "signs", v => v.ValueKind == JsonValueKind.Object)
            || !Shape.Optional(c, "cards", v => Shape.List(v, NoticeCard))) return null;
        var questions = Lenient.Field(c, "questions") is { ValueKind: JsonValueKind.Array } qs
            ? qs.EnumerateArray().Select(q => new CardQuestion(Lenient.Text(q, "id")!, Lenient.Text(q, "text")!, Lenient.Field(q, "options") is { ValueKind: JsonValueKind.Array } offered ? Choices(offered) : [],
                Lenient.Bool(q, "multi"), Lenient.Text(q, "note"))).ToList()
            : null;
        var options = Lenient.Field(c, "options") is { ValueKind: JsonValueKind.Array } os ? Choices(os) : null;
        var steps = Lenient.Field(c, "steps") is { ValueKind: JsonValueKind.Array } ss
            ? ss.EnumerateArray().Select(x => new PlanStep(Lenient.Text(x, "label")!, Lenient.Text(x, "status")!)).ToList()
            : null;
        var ended = EndedAsk.Read(c);
        return new CoachCard(c.GetProperty("type").GetString()!, c.GetProperty("id").GetString()!, Lenient.Text(c, "title"), Lenient.Text(c, "text"),
            Lenient.Text(c, "tone"), options, questions, ended is null ? Lenient.Text(c, "waits") : null, steps,
            Lenient.Field(c, "taf") is { ValueKind: JsonValueKind.Object } t
                ? new CardTaf(Lenient.Text(t, "agent")!, Lenient.Text(t, "name")!, Lenient.Text(t, "improves"), Tafs.Core.Taf.VersionNote.Shown(Lenient.Text(t, "note"))) : null,
            Lenient.Text(c, "yes"))
        {
            Ended = ended, Grant = Lenient.Text(c, "grant"), Draft = Lenient.Text(c, "draft"), Service = Lenient.Text(c, "service"),
            TafId = Lenient.Text(c, "taf_id"), DraftId = Lenient.Text(c, "draft_id"), Trigger = Lenient.Text(c, "trigger"),
            DraftVersion = Lenient.Text(c, "draft_version"),
            Agrees = Lenient.Text(c, "agrees"), Agreeable = Lenient.Bool(c, "agreeable"),
            Expires = Lenient.At(c, "expires"),
            Rules = Lenient.Field(c, "rules") is { ValueKind: JsonValueKind.Array } rules ? rules.GetArrayLength() : null,
            // Each rule read on its own, as the iPhone's: a rule whose heading doesn't read has none, never the list unread.
            RuleTitles = Lenient.Field(c, "rules") is { ValueKind: JsonValueKind.Array } ruleList
                ? ruleList.EnumerateArray().Select(r => ServedWords.Drawn(r.ValueKind == JsonValueKind.Object ? Lenient.Text(r, "title") : null)).ToList()
                : null,
            NoticeCards = Lenient.Field(c, "cards") is { ValueKind: JsonValueKind.Array } noticeCards
                ? noticeCards.EnumerateArray().Select(n => new NoticeRowCard(
                    Lenient.Field(n, "lines") is { ValueKind: JsonValueKind.Array } lines ? lines.EnumerateArray().Select(l => l.GetString()!).ToList() : [],
                    Lenient.Field(n, "rule") is { } rule && Shape.Int(rule) ? (int)rule.GetDouble() : null)).ToList()
                : null,
            CardTitle = Lenient.Text(c, "card_title"), RowsDigest = Lenient.Text(c, "rows_digest"), LinesError = Lenient.Text(c, "lines_error"),
            Version = Lenient.Field(c, "version") is { } version && Shape.Int(version) ? (int)version.GetDouble() : null,
            ConnectionDone = Lenient.Field(c, "connection") is { } done && Lenient.Bool(done, "done") && Lenient.Text(done, "words") is { } line
                && ServedWords.Shows(line) ? line : null,
            Signs = Lenient.Field(c, "signs") is { ValueKind: JsonValueKind.Object } s
                ? new CardSigns(Lenient.Field(s, "card") is { ValueKind: JsonValueKind.True or JsonValueKind.False } card ? card.GetBoolean() : null,
                    Lenient.Text(s, "words") is { } words && ServedWords.Shows(words) ? words : null, Lenient.Text(s, "takes"))
                : null,
            // Read leniently, as signs: another shape is no line, never the card.
            Wider = Lenient.Field(c, "wider") is { ValueKind: JsonValueKind.Object } wider && Lenient.Text(wider, "words") is { } said
                && ServedWords.Shows(said) ? said.Trim() : null,
        };
    }

    // The shapes inside a card, as the iPad declares them: Step, Option, Question with its Choice, Taf, Connection.
    static bool Step(JsonElement v) => Shape.Required(v, "label", Shape.Text) && Shape.Required(v, "status", Shape.Text);

    static bool Option(JsonElement v) => Shape.Required(v, "value", Shape.Text) && Shape.Required(v, "label", Shape.Text);

    static bool Choice(JsonElement v) => Option(v) && Shape.Optional(v, "description", Shape.Text);

    // Its choices empty, null or left out are each no choice: its person types the answer. Choices of another shape fail the card.
    static bool Question(JsonElement v) => Shape.Required(v, "id", Shape.Text) && Shape.Required(v, "text", Shape.Text)
        && Shape.Optional(v, "options", o => Shape.List(o, Choice)) && Shape.Optional(v, "multi", Shape.Bool) && Shape.Optional(v, "note", Shape.Text);

    static bool Taf(JsonElement v) => Shape.Required(v, "agent", Shape.Text) && Shape.Required(v, "name", Shape.Text)
        && ((string[])["job", "draft", "improves", "note", "try", "notes"]).All(f => Shape.Optional(v, f, Shape.Text)) && Shape.Optional(v, "unscheduled", Shape.Bool);

    // A notice's Card, as the iPhone's NoticeCard: its lines words, its rule a whole number; anything else of its is not read.
    static bool NoticeCard(JsonElement v) => v.ValueKind == JsonValueKind.Object && Shape.Optional(v, "lines", l => Shape.List(l, Shape.Text))
        && Shape.Optional(v, "rule", Shape.Int);

    static bool Connection(JsonElement v) => v.ValueKind == JsonValueKind.Object && Shape.Optional(v, "done", Shape.Bool) && Shape.Optional(v, "words", Shape.Text);

    static List<CardChoice> Choices(JsonElement a) =>
        a.EnumerateArray().Select(o => new CardChoice(Lenient.Text(o, "value")!, Lenient.Text(o, "label")!, Lenient.Text(o, "description"))).ToList();

    /// <summary>
    /// The cards in the order they first appeared, as the iPad's <c>SetupThread.fold</c>: a card shown again replaces its
    /// earlier version in place, its answer with it (a card shown again waits anew).
    /// </summary>
    public static IReadOnlyList<ShownCard> Fold(IEnumerable<ShownCard> shown)
    {
        var folded = new List<ShownCard>();
        foreach (var s in shown)
        {
            var i = folded.FindIndex(f => f.Ref == s.Ref);
            if (i >= 0) folded[i] = folded[i] with { Card = s.Card, Answer = s.Answer };
            else folded.Add(s);
        }
        return folded;
    }
}

/// <summary>
/// An answer to a card, as the person's message carries it ("[questions q1] {…}", the iPad's <c>SetupThread.Answer</c>): the
/// card's kind and id, the answer, and kiff/agents' words for it when it came as data.
/// </summary>
/// <param name="Line">Where a settled card has no words of tafs cloud's to say, the key of the line for how it was settled.</param>
public sealed record CardReply(string Kind, string Id, string Text, string? Words = null, string? Line = null)
{
    public bool Failed => Text.StartsWith("failed", StringComparison.Ordinal);

    /// <summary>
    /// A card that's settled with tafs cloud's words alone: it answered itself (Coach asks again for the app, "asked again", or shows
    /// the rules before any approval, "rules first"), its request ran out, or it ended in a way this app doesn't know. It says neither
    /// yes nor no, and offers nothing to press.
    /// </summary>
    public const string Noted = "noted";

    /// <summary>tafs cloud's word for a card whose request ran out before anybody answered it, on any kind of card.</summary>
    const string RanOut = "ran out";

    /// <summary>What a settled card says: tafs cloud's words, or where it sent none, that the setup moved on.</summary>
    public string NotedLine(WordBook w) => Words?.Trim() is { Length: > 0 } note ? note : w.Get(Line ?? "coach.setup_changed_request_see_below");

    public static CardReply? Parse(string message)
    {
        if (!message.StartsWith('[') || message.IndexOf(']') is var close && close < 0) return null;
        var head = message[1..close].Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (head.Length != 2 || !CoachCard.Kinds.Contains(head[0])) return null;
        return new CardReply(head[0], head[1], message[(close + 1)..].Trim(' ', '\t'));
    }

    /// <summary>
    /// A recorded answer in the form the cards read, as the iPad's <c>answer(_:to:)</c>: none unless answered; a confirm's
    /// option by its label; an approval's, sign-in's or drive's outcome; otherwise its words.
    /// <para>
    /// An approval's outcome comes from tafs cloud's stored <see cref="CardAnswer.Answer"/>, free of any language. Without it, it's
    /// approved only for exactly tafs cloud's English "Approved" or "Already approved…", and anything else is not approved: the words
    /// come in the person's language ("Refusé", "Rechazado"), and an answer that can't be read never reads as approved. One it
    /// stored and this app doesn't know is settled, with its words (<see cref="Noted"/>): never that somebody declined it.
    /// </para>
    /// </summary>
    public static CardReply? Of(CardAnswer recorded, CoachCard card)
    {
        // A question card settled another way, with nothing left to pick: answered in the person's own words ("wrote"), "You
        // answered in your own words." (its words are their answer, already in the thread above it); taken back by Coach
        // ("no_answer" with taken_back), for whatever reason it no longer fits, tafs cloud's own words for it ("Taken back by
        // Coach"), else that Coach changed the request, true whatever its reason, and never that nobody or the person answered;
        // let go with no answer ("no_answer" alone), that it stopped waiting.
        if (card.Kind == "questions" && recorded.State == "wrote") return new CardReply(card.Kind, card.Id, Noted, null, "coach.answer.wrote");
        if (card.Kind == "questions" && recorded.State == "no_answer")
            return recorded.TakenBack ? new CardReply(card.Kind, card.Id, Noted, recorded.Words)
                : new CardReply(card.Kind, card.Id, Noted, null, "coach.answer.no_answer");
        if (recorded.State != "answered") return null;
        var words = recorded.Words;
        var at = words.IndexOf(" · it didn't go through: ", StringComparison.Ordinal);
        var failed = at < 0 ? null : "failed: " + words[(at + " · it didn't go through: ".Length)..];
        // Nobody answered it: on a question too, where any other word stands for the person's own.
        if (recorded.Answer?.Trim() == RanOut) return new CardReply(card.Kind, card.Id, Noted, words);
        var stored = Stored(recorded.Answer, card.Kind);
        if (card.Kind == "sign_in" && stored == Noted && words == "Signed in") stored = null;
        var text = card.Kind switch
        {
            "confirm" => card.Options?.FirstOrDefault(o => o.Label == words)?.Value ?? words,
            "approval" => stored ?? failed ?? (words == "Approved" ? "approved"
                : words.StartsWith("Already approved", StringComparison.Ordinal) ? "already approved" : "declined"),
            "sign_in" => stored ?? failed ?? (words == "Signed in" ? "signed in" : "not now"),
            "drive" => stored ?? (words.ToLowerInvariant().StartsWith("approved", StringComparison.Ordinal) ? "approved" : "declined"),
            "app_event" => stored ?? words,
            _ => words,
        };
        return new CardReply(card.Kind, card.Id, text, words);
    }

    /// <summary>tafs cloud's stored answer when it's one this kind of card reads; none otherwise, and the words decide, closed.</summary>
    static string? Stored(string? answer, string kind)
    {
        if (answer?.Trim() is not { Length: > 0 } a) return null;
        if (a.StartsWith("failed", StringComparison.Ordinal)) return a;
        // tafs cloud's settled answer: connected, with its Card next, is done.
        if (kind == "approval" && a == "connected") return "approved";
        // The engine's own word for a drive that was let go on.
        if (kind == "drive" && a == "approved: the drive is on") return "approved";
        string[] known = kind switch
        {
            "approval" => ["approved", "declined", "already approved"],
            "sign_in" => ["signed in", "not now", "declined"],
            "drive" or "app_event" => ["approved", "declined"],
            _ => [],
        };
        if (known.Contains(a) || kind == "approval" && a.StartsWith("already approved", StringComparison.Ordinal)) return a;
        return kind is "approval" or "sign_in" or "drive" or "app_event" ? Noted : null;
    }
}

/// <summary>A questions card's answer to one question: one of Coach's choices, several, or the person's own words.</summary>
public abstract record QuestionAnswer
{
    public sealed record Choice(string Value) : QuestionAnswer;
    public sealed record Choices(IReadOnlyList<string> Values) : QuestionAnswer;
    public sealed record Own(string Text) : QuestionAnswer;
}

/// <summary>
/// A questions card's answers, as the iPad's <c>QuestionAnswers</c>: <c>{"&lt;question&gt;": {"value": …} | {"values": […]} |
/// {"own": "…"}}</c>, its keys sorted, so the same answers send the same words; and read back in the person's words.
/// </summary>
public static class QuestionAnswers
{
    static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Encode(IReadOnlyDictionary<string, QuestionAnswer> answers)
    {
        var o = new JsonObject();
        foreach (var (id, a) in answers.OrderBy(a => a.Key, StringComparer.Ordinal))
            o[id] = a switch
            {
                QuestionAnswer.Choice c => new JsonObject { ["value"] = c.Value },
                QuestionAnswer.Choices cs => new JsonObject { ["values"] = new JsonArray(cs.Values.Select(v => (JsonNode)JsonValue.Create(v)!).ToArray()) },
                QuestionAnswer.Own own => new JsonObject { ["own"] = own.Text },
                _ => new JsonObject(),
            };
        return o.ToJsonString(Plain);
    }

    public static Dictionary<string, QuestionAnswer>? Decode(string text)
    {
        JsonElement root;
        try { root = JsonDocument.Parse(text).RootElement; }
        catch (JsonException) { return null; }
        if (root.ValueKind != JsonValueKind.Object) return null;
        var answers = new Dictionary<string, QuestionAnswer>();
        foreach (var p in root.EnumerateObject())
        {
            if (p.Value.ValueKind != JsonValueKind.Object) return null;
            if (Lenient.Text(p.Value, "value") is { } v) answers[p.Name] = new QuestionAnswer.Choice(v);
            else if (Lenient.Field(p.Value, "values") is { ValueKind: JsonValueKind.Array } vs && vs.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String))
                answers[p.Name] = new QuestionAnswer.Choices(vs.EnumerateArray().Select(x => x.GetString()!).ToList());
            else if (Lenient.Text(p.Value, "own") is { } own) answers[p.Name] = new QuestionAnswer.Own(own);
        }
        return answers;
    }

    /// <summary>
    /// The answers in the person's words, in the card's order, then any others by id: "Test mode · Just one · In your words:
    /// “300 € on weekdays”". None when the text isn't answers.
    /// </summary>
    public static string? Words(WordBook w, string text, IReadOnlyList<CardQuestion> questions)
    {
        if (Decode(text) is not { } answers) return null;
        var order = questions.Select(q => q.Id).Concat(answers.Keys.Where(id => questions.All(q => q.Id != id)).Order(StringComparer.Ordinal));
        string Label(string id, string v) => questions.FirstOrDefault(q => q.Id == id)?.Options.FirstOrDefault(o => o.Value == v)?.Label ?? v;
        var parts = order.Where(answers.ContainsKey).Select(id => answers[id] switch
        {
            QuestionAnswer.Choice c => Label(id, c.Value),
            QuestionAnswer.Choices cs => string.Join(", ", cs.Values.Select(v => Label(id, v))),
            QuestionAnswer.Own own => w.Get("coach.answer.in_your_words", ("text", own.Text)),
            _ => "",
        }).ToList();
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }
}

/// <summary>
/// What's been picked on a questions card so far, as the iPad's <c>QuestionSelection</c>: a question's answer is one of its
/// choices (several, on a multi question) or the person's own words, never both. Opening "Something else…" clears the picks;
/// picking a choice closes the own field.
/// </summary>
public sealed class QuestionSelection
{
    readonly Dictionary<string, HashSet<string>> picked = [];
    readonly Dictionary<string, string> own = [];
    readonly HashSet<string> ownOpen = [];

    public bool IsPicked(CardQuestion q, string value) => picked.TryGetValue(q.Id, out var set) && set.Contains(value);
    /// <summary>Whether its box stands open: once "Something else…" was pressed, and always where Coach had no choice to offer (an address).</summary>
    public bool OwnOpen(CardQuestion q) => q.Options.Count == 0 || ownOpen.Contains(q.Id);
    public string OwnText(CardQuestion q) => own.GetValueOrDefault(q.Id, "");
    public void SetOwn(CardQuestion q, string text) => own[q.Id] = text;

    public void ToggleOwn(CardQuestion q)
    {
        if (!ownOpen.Remove(q.Id))
        {
            ownOpen.Add(q.Id);
            picked[q.Id] = [];
        }
    }

    public void Pick(CardQuestion q, string value)
    {
        if (q.Multi)
        {
            var set = picked.GetValueOrDefault(q.Id) ?? [];
            if (!set.Remove(value)) set.Add(value);
            picked[q.Id] = set;
        }
        else picked[q.Id] = [value];
        ownOpen.Remove(q.Id);
    }

    /// <summary>The question's answer, if it has one: its own words when that field is open and not blank, else its choices in Coach's order.</summary>
    public QuestionAnswer? Answer(CardQuestion q)
    {
        if (OwnOpen(q))
        {
            var words = OwnText(q).Trim();
            return words.Length == 0 ? null : new QuestionAnswer.Own(words);
        }
        var chosen = q.Options.Select(o => o.Value).Where(v => IsPicked(q, v)).ToList();
        if (chosen.Count == 0) return null;
        return q.Multi ? new QuestionAnswer.Choices(chosen) : new QuestionAnswer.Choice(chosen[0]);
    }
}

/// <summary>
/// A card's request that's over, in tafs cloud's words: the line, and where its person may still want it, the button and what it sends to the
/// same chat as their own words. The button connects nothing: Coach asks anew. A line that can't be drawn is no end, so the card stays as it was.
/// </summary>
public sealed record EndedAsk(string Words, string? Again, string? Ask)
{
    /// <summary>
    /// What <paramref name="card"/> says of its end, where that's what stands: an answer wins over it, and so does a connection that went
    /// through, which can be read after the chat was.
    /// </summary>
    public static EndedAsk? Of(CoachThread thread, CoachCard card, PlanqueGrant? grant) =>
        thread.AnswerTo(card.Id) is null && grant is not ({ Connected: true } or { Listed: true }) ? card.Ended : null;

    internal static EndedAsk? Read(System.Text.Json.JsonElement card)
    {
        if (Lenient.Field(card, "ended") is not { ValueKind: System.Text.Json.JsonValueKind.Object } e || Line(e, "words") is not { } words) return null;
        var again = Lenient.Field(e, "again") is { ValueKind: System.Text.Json.JsonValueKind.Object } a ? a : (System.Text.Json.JsonElement?)null;
        var button = again is { } b && Lenient.Field(b, "words") is { ValueKind: System.Text.Json.JsonValueKind.Object } said ? Line(said, "button") : null;
        var ask = again is { } g ? Line(g, "ask") : null;
        // The two or neither: a button with nothing to send does nothing.
        return button is not null && ask is not null ? new(words, button, ask) : new(words, null, null);
    }

    static string? Line(System.Text.Json.JsonElement of, string field) =>
        Lenient.Text(of, field) is { } words && ServedWords.Shows(words) ? words.Trim() : null;
}
