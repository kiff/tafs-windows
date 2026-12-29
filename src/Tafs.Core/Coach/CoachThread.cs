using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Coach;

/// <summary>
/// Who wrote a message. A call's turns (<c>spoken: true</c>, only in a taf's own chat, which asks for them) are the person's
/// words said in the call (<see cref="OwnerSpoken"/>) and the voice's (<see cref="Voice"/>): never typed here and never the
/// taf's answer, so nothing that reads the owner's messages or the taf's answer counts one. They start no run and answer no
/// card (docs/voice.md, "A call's turns in the chat").
/// </summary>
public enum ChatFrom { Owner, Taf, OwnerSpoken, Voice }

public static class ChatFromExtensions
{
    /// <summary>Said in a call: drawn as a call's turn, and read by nothing else.</summary>
    public static bool Spoken(this ChatFrom from) => from is ChatFrom.OwnerSpoken or ChatFrom.Voice;
}

/// <summary>One step a run took, as tafs cloud records it: its tool, and whether it failed or was refused back unmade.</summary>
public sealed record WorkStep(string Tool, bool Error = false, bool NotMade = false);

/// <summary>What a run did before it wrote its answer (the iPad's <c>TafsCloud.Work</c>): how long, and its steps.</summary>
public sealed record ChatWork(int Ms, IReadOnlyList<WorkStep> Steps);

/// <summary>
/// Where a message came from through one of a taf's doors, as the iPad's <c>TafsCloud.DoorMark</c>: its app ("email"), who
/// wrote it and about what; on the taf's answer, how it went back (<c>sent</c>, <c>not_sent</c> with why, or <c>pending</c>).
/// </summary>
public sealed record ChatDoor(string App, string? From = null, string? Subject = null, string? Reply = null, string? Why = null)
{
    /// <summary>The app's name as the doors say it, as the iPad's <c>DoorNames.label</c>: "email", "WhatsApp", else capitalised.</summary>
    public static string Label(string app) => app switch
    {
        "email" => "email",
        "whatsapp" => "WhatsApp",
        _ => app.Length == 0 ? app : char.ToUpperInvariant(app[0]) + app[1..],
    };

    /// <summary>
    /// Its stamp, as the iPad's <c>DoorStamp</c>: over the message, "BY EMAIL · who"; under the taf's answer, "↩ SENT BACK BY
    /// EMAIL · SAME THREAD", "NOT SENT BACK · why", or "GOES BACK BY EMAIL WHEN DONE".
    /// </summary>
    public string Stamp(WordBook w, bool fromOwner)
    {
        var app = Label(App).ToUpperInvariant();
        if (fromOwner) return w.Get("door.stamp.by", ("app", app)) + (From is { } from ? " · " + from : "");
        return Reply switch
        {
            "sent" => w.Get("door.stamp.sent_back", ("app", app)),
            "not_sent" => Why is { } why ? w.Get("door.stamp.not_sent_back") + " · " + why : w.Get("door.stamp.not_sent_back"),
            _ => w.Get("door.stamp.goes_back", ("app", app)),
        };
    }

    /// <summary>The stamp is in the failure colour when it wasn't sent back, else blue.</summary>
    public bool NotSent => Reply == "not_sent";
}

/// <summary>A file the person attached to a message, as the thread names it (the iPad's <c>AttachmentRef</c>): never its bytes.</summary>
public sealed record ChatFile(string Id, string Kind, string MediaType, string Name, int Size);

/// <summary>
/// One message of a chat, as the iPad's <c>TafsCloud.ChatMessage</c>: who wrote it, when, in which session, and tafs cloud's
/// lines around a taf's words (where a run's result went, what it did, a connection it was refused); where it came from
/// through a door, and the files sent with it.
/// </summary>
public sealed record ChatMessage(DateTimeOffset At, ChatFrom From, bool Kickoff, string Text, string Session, ChatWork? Work = null,
    string? ServerId = null, string? Answers = null, string? Delivered = null, string? Counted = null, IReadOnlyList<string>? Refused = null,
    ChatDoor? Door = null, IReadOnlyList<ChatFile>? Files = null)
{
    /// <summary>
    /// tafs cloud's lines around a taf's words, as the chat draws them (the iPad's <c>runLines</c>): where the run's result went
    /// above, what it did under. A person's message and a run's start have none.
    /// </summary>
    public (string? Above, string? Under) RunLines => From == ChatFrom.Taf && !Kickoff ? (Delivered, Counted) : (null, null);

    /// <summary>
    /// A taf's answer from a turn that read a page in Chrome (tafs cloud's <c>page_turn</c>, only ever <c>true</c>): its links came
    /// from that page, so each asks before it opens (<see cref="PageLinks"/>). Never on a person's message.
    /// </summary>
    public bool PageTurn { get; init; }

    /// <summary>A refused connection's lines under a taf's words (the iPad's <c>refusedLines</c>): none on a person's message or a run's start.</summary>
    public IReadOnlyList<string>? RefusedLines => From == ChatFrom.Taf && !Kickoff ? Refused : null;

    /// <summary>
    /// The same message while its text grows: a taf's by its session and time; an owner's by tafs cloud's id, else by its
    /// words, as the iPad's <c>id</c>.
    /// </summary>
    public string Id => From switch
    {
        ChatFrom.Taf => $"{Session}|{At.ToUnixTimeMilliseconds()}|taf|{(Kickoff ? "kickoff" : "message")}",
        // A call's turn: never the same as a typed message with the same words.
        ChatFrom.OwnerSpoken or ChatFrom.Voice => ServerId is { } said ? $"{Session}|said|{SaidBy}|{said}"
            : $"{Session}|{At.ToUnixTimeMilliseconds()}|said|{SaidBy}|{Text}",
        _ => ServerId is { } id ? $"{Session}|owner|{id}" : $"{Session}|{At.ToUnixTimeMilliseconds()}|owner|{Text}",
    };

    string SaidBy => From == ChatFrom.Voice ? "voice" : "owner";
}

/// <summary>How a task Coach handed a taf went (the iPad's <c>CoachLine</c>); <paramref name="Away"/> when kept while the person was away.</summary>
public sealed record CoachLine(DateTimeOffset At, string Taf, string Said, bool Away);

/// <summary>
/// A taf's card handing a setting to Coach (its thread's <c>ask_coach</c> component, the iPad's <c>AskCoachCard</c>): the
/// owner's request in the taf's words, which Ask Coach writes into Coach's box on that taf. The only card of a taf's own
/// thread the app draws.
/// </summary>
public sealed record AskCoachCard(string Id, DateTimeOffset At, string Session, string Text);

/// <summary>One answer of a loop card, in tafs cloud's words, with the value that's sent.</summary>
public sealed record LoopOption(string Label, string Value);

/// <summary>
/// A taf's loop card ("Still reading": Read on, Stop here), as Android's and the iPad's (docs/chat.md): kiff/agents'
/// <c>confirm</c> with id <c>tafs-loop-N</c> and <c>loop</c>, shown in the taf's own chat when a run read page after page of one
/// list, and the run waits on it. Its title, line and answers are tafs cloud's words; <see cref="Answered"/> is how it was
/// answered, once it was, none while it waits.
/// </summary>
public sealed record LoopCard(string Id, DateTimeOffset At, string Session, string Title, string Text, IReadOnlyList<LoopOption> Options,
    string? Answered)
{
    /// <summary>
    /// The answer, as Android's <c>answerTafCard</c>: the option's value to the taf's own route
    /// (<c>POST /v1/tafs/{id}/components/{card}/answer</c>) with the card's chat. None for a value the card doesn't offer.
    /// </summary>
    public (string Path, byte[] Body)? Answer(string taf, string value)
    {
        if (Answered is not null || !Options.Any(o => o.Value == value)) return null;
        var body = new JsonObject { ["answer"] = value };
        if (Session.Length > 0) body["session"] = Session;
        return ($"/v1/tafs/{CloudRead.PathPart(taf)}/components/{CloudRead.PathPart(Id)}/answer",
            System.Text.Encoding.UTF8.GetBytes(body.ToJsonString()));
    }
}

/// <summary>One item of the thread, in order: a message, or a card where it's placed.</summary>
public sealed record ThreadItem(ChatMessage? Message, ShownCard? Card)
{
    public DateTimeOffset At => Message?.At ?? Card!.FirstAt;
    public string Id => Message is { } m ? "m|" + m.Id : "c|" + Card!.Ref;
}

/// <summary>Coach's thread, as tafs cloud answers <c>…/conversation</c>: its messages, its cards, its lines, and the session at work.</summary>
/// <param name="WorkingRun">The run at work (<c>working.run</c>): a message written now goes to it (<see cref="Taf.TafSteer"/>).</param>
/// <param name="Steering">What the thread says of messages written while it works.</param>
/// <param name="Failed">The last run, when it ended without an answer: tafs cloud's words, and whether Try again is safe (<see cref="RunFailed"/>).</param>
/// <param name="Ended">The last run, when it ended done with no answer while a call wasn't sent or its outcome isn't known: tafs cloud's words (<see cref="RunEnded"/>).</param>
/// <param name="Handling">What the taf is handling, and the chat's one line for it (<see cref="Taf.HandlingCount"/>); none with nothing open.</param>
public sealed record CoachThread(IReadOnlyList<ChatMessage> Messages, IReadOnlyList<CoachLine> Lines, string? Working,
    IReadOnlyList<ShownCard>? Cards = null, string? WorkingRun = null, Taf.Steering? Steering = null,
    IReadOnlyList<AskCoachCard>? AskCoachCards = null, IReadOnlyList<LoopCard>? LoopCardList = null, RunFailed? Failed = null,
    IReadOnlyList<Taf.RunResult>? ResultList = null, RunEnded? Ended = null, Taf.HandlingCount? Handling = null)
{
    /// <summary>Each run's result card no person's chat started (<c>results</c>), oldest first, one per run; none from a thread without them.</summary>
    public IReadOnlyList<Taf.RunResult> Results => ResultList ?? [];

    /// <summary>The loop cards a run waits on in this chat, in the thread's order; none from a thread without them.</summary>
    public IReadOnlyList<LoopCard> LoopCards => LoopCardList ?? [];

    public IReadOnlyList<ShownCard> Shown => Cards ?? [];

    /// <summary>A taf's cards for Coach, in the thread's order; none from a thread without them.</summary>
    public IReadOnlyList<AskCoachCard> AskCoach => AskCoachCards ?? [];

    /// <summary>The plan, shown pinned above the thread rather than in it, as the iPad's <c>SetupThread.plan</c>.</summary>
    public ShownCard? Plan => Shown.LastOrDefault(c => c.Card.Kind == "steps");

    /// <summary>
    /// The thread from tafs cloud's answer, as the iPad's <c>setupThread(decoding:)</c>: a message without its time, sender,
    /// text or session fails the whole read, as the iPad's decoder does; a line it can't read is left out. A message from a
    /// sender this build doesn't know (<see cref="Known"/>) is left out too, never the thread with it, so a newer tafs cloud
    /// can't empty an older app's chat (docs/voice.md, "A call's turns in the chat"). Only a taf's own chat asks for a call's
    /// turns (<paramref name="spoken"/>): there they're read as said in the call; anywhere else, Coach's included, a turn
    /// marked spoken and the voice's are left out, never read as typed or as the taf's.
    /// </summary>
    public static CoachThread? Read(JsonElement answer, bool spoken = false)
    {
        var messages = new List<ChatMessage>();
        foreach (var m in Lenient.Array(answer, "messages"))
        {
            if (Lenient.Text(m, "from") is { } sender && !Known(sender, spoken)) continue;
            if (!spoken && Lenient.Field(m, "spoken") is { ValueKind: JsonValueKind.True }) continue;
            if (Message(m) is not { } message) return null;
            messages.Add(message);
        }
        if (Lenient.Field(answer, "messages") is not { ValueKind: JsonValueKind.Array }) return null;
        var lines = Lenient.Array(answer, "coach_lines")
            .Select(l => Lenient.At(l, "at") is { } at && Lenient.Text(l, "taf") is { } taf && Lenient.Text(l, "said") is { } said
                ? new CoachLine(at, taf, said, Lenient.Bool(l, "away")) : null)
            .OfType<CoachLine>().ToList();
        // A card the app can't read is left out, never the thread with it.
        var cards = ShownCard.Fold(Lenient.Array(answer, "components").Select(ShownCard.Read).OfType<ShownCard>());
        return new(messages, lines, Lenient.Text(Lenient.Field(answer, "working") ?? default, "session"), cards,
            Taf.TafSteer.WorkingRun(answer), Taf.TafSteer.Read(answer), AskCoachRead(answer), LoopRead(answer), RunFailed.Read(answer),
            Taf.TafResults.ReadAll(answer), RunEnded.Read(answer), Taf.HandlingCount.Read(answer));
    }

    /// <summary>
    /// The thread's <c>ask_coach</c> cards, as the iPad's <c>AskCoachCard.Lenient</c>: each with its id, time and words; one
    /// without them is left out, never the thread with it.
    /// </summary>
    static IReadOnlyList<AskCoachCard> AskCoachRead(JsonElement answer) =>
        Lenient.Array(answer, "components").Select(s =>
        {
            var c = Lenient.Field(s, "component") ?? default;
            return Lenient.Text(c, "type") == "ask_coach" && Lenient.Text(c, "id") is { } id && Lenient.At(s, "at") is { } at
                && Lenient.Text(c, "text")?.Trim() is { Length: > 0 } text
                ? new AskCoachCard(id, at, Lenient.Text(s, "session") ?? "", text) : null;
        }).OfType<AskCoachCard>().ToList();

    /// <summary>
    /// The thread's loop cards, as the iPad's <c>LoopCard.Lenient</c>: a <c>confirm</c> that carries <c>loop</c>, with an id
    /// starting <c>tafs-loop-</c>, its time, and at least one answer with a label and a value. One that doesn't read is left
    /// out, never the thread with it; any other confirm isn't a loop card.
    /// </summary>
    static IReadOnlyList<LoopCard> LoopRead(JsonElement answer) =>
        Lenient.Array(answer, "components").Select(s =>
        {
            var c = Lenient.Field(s, "component") ?? default;
            if (Lenient.Text(c, "type") != "confirm" || Lenient.Field(c, "loop") is not { ValueKind: JsonValueKind.Object }
                || Lenient.Text(c, "id") is not { } id || !id.StartsWith("tafs-loop-", StringComparison.Ordinal) || Lenient.At(s, "at") is not { } at)
                return null;
            // A label that draws nothing is none (table B, B2g/B2h): no button with nothing on it.
            var options = Lenient.Array(c, "options").Select(o => Lenient.Text(o, "label") is { } label && ServedWords.Shows(label)
                && Lenient.Text(o, "value") is { Length: > 0 } value ? new LoopOption(label.Trim(), value) : null).OfType<LoopOption>().ToList();
            if (options.Count == 0) return null;
            var answered = Lenient.Field(s, "answer") is { ValueKind: JsonValueKind.Object } a ? (Lenient.Text(a, "words") ?? "").Trim() : null;
            return new LoopCard(id, at, Lenient.Text(s, "session") ?? "", Lenient.Text(c, "title") ?? "", Lenient.Text(c, "text") ?? "", options, answered);
        }).OfType<LoopCard>().ToList();

    /// <summary>The senders this build draws: the person and the taf, and in a chat that asks for a call's turns, the voice.</summary>
    public static bool Known(string from, bool spoken = false) => from is "owner" or "taf" || (spoken && from == "voice");

    static ChatMessage? Message(JsonElement m)
    {
        if (Lenient.At(m, "at") is not { } at || Lenient.Text(m, "text") is not { } text || Lenient.Text(m, "session") is not { } session) return null;
        var said = Lenient.Field(m, "spoken") is { ValueKind: JsonValueKind.True };
        ChatFrom? from = Lenient.Text(m, "from") switch
        {
            "owner" => said ? ChatFrom.OwnerSpoken : ChatFrom.Owner,
            "taf" => ChatFrom.Taf,
            // The voice's words are only ever said in a call, marked or not.
            "voice" => ChatFrom.Voice,
            _ => null,
        };
        if (from is null) return null;
        var refused = Lenient.Field(m, "refused") ?? default;
        // A call's turn is never a run's start, whatever it says.
        return new ChatMessage(at, from.Value, Lenient.Text(m, "kind") == "kickoff" && !from.Value.Spoken(), text, session, Work(Lenient.Field(m, "work")),
            Lenient.Text(m, "id"), Lenient.Text(m, "answers"), Line(Lenient.Text(m, "delivered")), Line(Lenient.Text(m, "counted")),
            new[] { Lenient.Text(refused, "words"), Lenient.Text(refused, "why"), Lenient.Text(refused, "next") }.Select(Line).OfType<string>().ToList() is { Count: > 0 } r ? r : null,
            Door(Lenient.Field(m, "door")), Files(Lenient.Field(m, "attachments")))
        {
            PageTurn = from == ChatFrom.Taf && Lenient.Field(m, "page_turn") is { ValueKind: JsonValueKind.True },
        };
    }

    /// <summary>
    /// A door's mark, as the iPad's <c>try? DoorMark</c>: its app a string, each other field a string or absent; one it can't
    /// read leaves the message a plain one.
    /// </summary>
    static ChatDoor? Door(JsonElement? d)
    {
        if (d is not { ValueKind: JsonValueKind.Object } o || Lenient.Field(o, "app") is not { ValueKind: JsonValueKind.String } app) return null;
        var keys = new[] { "from", "subject", "reply", "why" };
        var fields = new string?[keys.Length];
        for (var i = 0; i < keys.Length; i++)
        {
            if (Lenient.Field(o, keys[i]) is not { } v || v.ValueKind == JsonValueKind.Null) continue;
            if (v.ValueKind != JsonValueKind.String) return null;
            fields[i] = v.GetString();
        }
        return new ChatDoor(app.GetString()!, fields[0], fields[1], fields[2], fields[3]);
    }

    /// <summary>
    /// The files sent with it, as the iPad's <c>try? [AttachmentRef]</c>: each with its id, kind, media type, name and whole
    /// size; one that can't be read leaves the message with none.
    /// </summary>
    static IReadOnlyList<ChatFile>? Files(JsonElement? a)
    {
        if (a is not { ValueKind: JsonValueKind.Array } list) return null;
        var files = new List<ChatFile>();
        foreach (var f in list.EnumerateArray())
        {
            string? Text(string key) => Lenient.Field(f, key) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;
            if (Text("id") is not { } id || Text("kind") is not { } kind || Text("media_type") is not { } type || Text("name") is not { } name
                || Lenient.Field(f, "size") is not { ValueKind: JsonValueKind.Number } size || !size.TryGetInt32(out var bytes)) return null;
            files.Add(new ChatFile(id, kind, type, name, bytes));
        }
        return files.Count > 0 ? files : null;
    }

    /// <summary>A run's work; one the app can't read leaves the message without it, as the iPad's <c>try?</c>.</summary>
    static ChatWork? Work(JsonElement? w)
    {
        if (w is not { ValueKind: JsonValueKind.Object } o || Lenient.Int(o, "ms") is not { } ms) return null;
        var steps = new List<WorkStep>();
        foreach (var s in Lenient.Array(o, "steps"))
        {
            if (Lenient.Text(s, "tool") is not { } tool) return null;
            steps.Add(new WorkStep(tool, Lenient.Bool(s, "error"), Lenient.Bool(s, "not_made")));
        }
        return Lenient.Field(o, "steps") is { ValueKind: JsonValueKind.Array } ? new ChatWork(ms, steps) : null;
    }

    /// <summary>One of tafs cloud's lines as drawn: trimmed, none when blank.</summary>
    public static string? Line(string? words) => string.IsNullOrWhiteSpace(words) ? null : words.Trim();

    /// <summary>
    /// The thread in order, as the iPad's <c>SetupThread.items</c>: messages and cards as they happened, the plan left out,
    /// each once; a message before a card placed at its time. A card its run waits on comes after what Coach wrote with it.
    /// </summary>
    public IReadOnlyList<ThreadItem> Items =>
        Messages.Select(m => (Item: new ThreadItem(m, null), At: m.At))
            .Concat(Shown.Where(c => c.Card.Kind != "steps").Select(c => (Item: new ThreadItem(null, c), At: PlacedAt(c))))
            .Select((x, i) => (x.Item, x.At, i)).OrderBy(x => x.At).ThenBy(x => x.i).Select(x => x.Item)
            .DistinctBy(x => x.Id).ToList();

    /// <summary>
    /// Where a card goes, as the iPad's <c>placedAt</c>: a card its run waits on, after Coach's words with it in its
    /// conversation, up to the person's next message, or once answered up to its answer; any other card at its own time.
    /// </summary>
    DateTimeOffset PlacedAt(ShownCard c)
    {
        if (string.IsNullOrEmpty(c.Card.Waits)) return c.FirstAt;
        if (c.Answer is { At: null }) return c.FirstAt;
        var nextOwner = Messages.FirstOrDefault(m => m.From == ChatFrom.Owner && m.At > c.FirstAt)?.At ?? DateTimeOffset.MaxValue;
        var end = c.Answer?.At is { } answered && answered < nextOwner ? answered : nextOwner;
        return Messages.LastOrDefault(m => m.From == ChatFrom.Taf && m.Session == c.Session && m.At >= c.FirstAt && m.At < end)?.At ?? c.FirstAt;
    }

    /// <summary>
    /// The thread as drawn, as the iPad's <c>textBeforeCards</c> with nothing streaming, with the kinds of card this app draws
    /// so far: an answer to a card it draws reads once, folded into its card, so no bubble repeats it; one that didn't go
    /// through keeps its bubble, which says so. A card of another kind is left out, and its answer keeps its bubble; one of a
    /// kind this app doesn't know is kept while it waits, so the thread says it's there (<see cref="OtherDeviceCard"/>).
    /// </summary>
    public IReadOnlyList<ThreadItem> Drawn(params string[] kinds) =>
        Items.Where(x => x.Card is { } card ? kinds.Contains(card.Card.Kind) || OtherDeviceCard.Waits(this, card) : x.Message is not { From: ChatFrom.Owner } m
            || CardReply.Parse(m.Text) is not { Failed: false } a || !Shown.Any(c => c.Card.Id == a.Id && kinds.Contains(c.Card.Kind))).ToList();

    /// <summary>
    /// The card an answer for <paramref name="id"/> is for, as the iPad's <c>cardRef</c>: the one waiting under that id, since
    /// Coach can use an id again, else the latest. Its ref keys what's answered here; its conversation goes with the answer.
    /// </summary>
    public ShownCard? CardFor(string id) =>
        Shown.LastOrDefault(c => c.Card.Id == id && c.Answer is null) ?? Shown.LastOrDefault(c => c.Card.Id == id);

    /// <summary>The ref an answer for <paramref name="id"/> is kept under, as the iPad's <c>cardRef</c>.</summary>
    public string CardRef(string id) => CardFor(id)?.Ref ?? "#" + id;

    /// <summary>
    /// Where a new taf's hand-over stands, as the iPad's <c>handOver(_:listed:)</c>, by the card's ref: set up (tafs cloud
    /// answered its taf, or it's on the list already), why it wasn't (Coach hands it over again), or still setting up.
    /// </summary>
    public (HandOverState State, string? Why) HandOver(string cardRef, bool listed)
    {
        var outcome = Shown.FirstOrDefault(c => c.Ref == cardRef)?.Answer?.Outcome;
        if (outcome?.Failed is { } why) return (HandOverState.Failed, why);
        return (outcome?.TafId is not null || listed ? HandOverState.SetUp : HandOverState.SettingUp, null);
    }

    /// <summary>
    /// Whether Home's list should be read again for a card, as the iPad's "the list is being read again for it": one that names a taf that
    /// isn't listed, made since on another device, whose name and buttons come from the list; or a result tafs cloud set up (its taf's id
    /// answered) whose taf isn't listed yet. Once per card: its ref goes into <paramref name="asked"/>, so a list that still lacks it isn't
    /// read again and again.
    /// </summary>
    public bool ReadHomeFor(IEnumerable<(string Id, string? Agent)> listed, ISet<string> asked)
    {
        var tafs = listed.ToList();
        var wanting = Shown.Where(c => c.Card.TafId is { } id && tafs.All(t => t.Id != id)
            || c.Card is { Kind: "result", Taf: { Improves: null } made } && tafs.All(t => t.Agent != made.Agent) && HandOver(c.Ref, listed: false).State == HandOverState.SetUp)
            .Select(c => c.Ref).Where(asked.Add).ToList();
        return wanting.Count > 0;
    }

    /// <summary>tafs cloud's words when the taf was made with no plan, so no run started, as the iPad's <c>planNeeded</c>.</summary>
    public string? PlanNeeded(string cardRef) => Shown.FirstOrDefault(c => c.Ref == cardRef)?.Answer?.Outcome?.PlanNeeded;

    /// <summary>
    /// A result tafs cloud hasn't settled yet, shown in the last 10 minutes: a new taf still being set up, or a new version still
    /// preparing. The thread is read again until it is. tafs cloud settles it seconds or minutes after Coach shows it, often after the
    /// run has ended, and nothing else tells the page: "Setting up…" stayed on a taf that was made.
    /// </summary>
    public bool AwaitsResult(DateTimeOffset now) =>
        Shown.Any(c => c.Card is { Kind: "result", Taf: { } taf } && c.FirstAt > now.AddMinutes(-10)
            && (taf.Improves is not null ? Improvement(c.Ref).State == ImprovementState.Preparing : HandOver(c.Ref, listed: false).State == HandOverState.SettingUp));

    /// <summary>What became of an improvement, as the iPad's <c>improvement</c>: the version made, why none was, or still preparing.</summary>
    public (ImprovementState State, int Version, string? Why) Improvement(string cardRef)
    {
        var outcome = Shown.FirstOrDefault(c => c.Ref == cardRef)?.Answer?.Outcome;
        if (outcome?.Failed is { } why) return (ImprovementState.Failed, 0, why);
        return outcome?.Version is { } n ? (ImprovementState.Made, n, null) : (ImprovementState.Preparing, 0, null);
    }

    /// <summary>
    /// The person's latest answer to a card, as the iPad's <c>answer(to:)</c>: the one kiff/agents recorded on it, else one
    /// sent as a message since the card first appeared.
    /// </summary>
    public CardReply? AnswerTo(string id)
    {
        var shown = Shown.LastOrDefault(c => c.Card.Id == id);
        if (shown is { Answer: { } recorded } && CardReply.Of(recorded, shown.Card) is { } a) return a;
        var since = shown?.FirstAt ?? DateTimeOffset.MinValue;
        return Messages.AsEnumerable().Reverse().Where(m => m.From == ChatFrom.Owner && m.At >= since)
            .Select(m => CardReply.Parse(m.Text)).FirstOrDefault(r => r?.Id == id);
    }
}

public enum HandOverState { SetUp, Failed, SettingUp }

public enum ImprovementState { Made, Failed, Preparing }

/// <summary>What the panel read: the thread, else why not; Coach's id; and the conversation's session, when known.</summary>
public sealed record CoachLoad(CoachThread? Thread, string? Error, string? Coach, string? Session);

/// <summary>Coach's thread read and drawn, as the iPad's <c>loadSetupThread</c>, <c>SetupChatView.thread</c> and <c>WorkLog</c>.</summary>
public static class CoachChat
{
    /// <summary>
    /// The thread of Coach's newest conversation, as the iPad's <c>loadSetupThread</c> at launch: Coach's id from
    /// <c>GET /v1/setup</c>, its conversations from <c>…/chats</c>, the newest by when it was updated, then that one's
    /// <c>…/conversation/{session}</c>, or the whole thread without a list. With no Coach, none
    /// and no error; a list it can't read, or an empty one, is no list. A <c>/v1/setup</c> or a conversation that can't be read, or that
    /// doesn't decode, says "The conversation couldn't be loaded:" and why, as the iPad's <c>setupError</c>. Coach's id, to answer its cards.
    /// </summary>
    /// <summary>
    /// Coach's conversation, the newest or one by its session: <c>GET /v1/tafs/{coach}/conversation[/{session}]?can=no_app_cards,change_card</c>.
    /// <c>can</c> tells tafs cloud that this PC draws KIFF's lines for the Card a taf with no app holds, and approves nothing without
    /// them (<see cref="CoachCard.NoAppRefusal"/>). An app that doesn't say so gets that card with nothing to sign.
    /// And that a change of any kind has its yes on its card here (<c>change_card</c>): an app that doesn't say so gets a way to Versions.
    /// </summary>
    public static string ConversationPath(string coach, string? session) =>
        $"/v1/tafs/{CloudRead.PathPart(coach)}/conversation" + (session is null ? "" : "/" + CloudRead.PathPart(session)) + "?can=no_app_cards,change_card";

    /// <summary>
    /// Whether a read is Coach's conversation, which carries this PC's planque proof, as the iPad's thread read and the Mac's:
    /// only with it does tafs cloud mark its approval and sign-in cards with <c>wider</c> (kiff/tafs <c>markSigns</c>,
    /// <c>markWider</c>). The proof reads only, so it's signed with no prompt. Its chats list and anything else go without it.
    /// </summary>
    public static bool SignsRead(string path)
    {
        var bare = path.Split('?', 2)[0].Split('/');
        // "", "v1", "tafs", {coach}, "conversation"[, {session}]
        return bare.Length is 5 or 6 && bare[1] == "v1" && bare[2] == "tafs" && bare[3].Length > 0 && bare[4] == "conversation"
            && (bare.Length == 5 || bare[5].Length > 0);
    }

    public static async Task<(CoachThread? Thread, string? Error, string? Coach)> LoadAsync(WordBook w, Func<string, Task<CloudRead>> read)
    {
        var loaded = await LoadAsync(w, read, CoachConversation.Newest);
        return (loaded.Thread, loaded.Error, loaded.Coach);
    }

    /// <summary>
    /// The conversation shown, as the iPad's <c>loadSetupThread</c>: the newest when none is chosen (above), the one the
    /// person reopened by its session, with no list read, or, for a new one, nothing read past Coach's id, since it has
    /// nothing until its first message. Also the session it is, for the next message, when the list or the choice names it.
    /// </summary>
    public static async Task<CoachLoad> LoadAsync(WordBook w, Func<string, Task<CloudRead>> read, CoachConversation shown)
    {
        var setup = await read(CoachStart.SetupPath);
        // Not read isn't "no Coach": it says why, so nobody is shown a first start in place of the Coach they have.
        if (setup.Answer is null) return new(null, w.Get("coach.conversation_not_loaded", ("why", setup.Why ?? w.Get("error.offline"))), null, null);
        if (CoachConversation.CoachIn(setup) is not { } coach) return new(null, null, null, null);
        if (shown.Fresh) return new(null, null, coach, null);
        var session = shown.Session;
        if (session is null)
        {
            var chats = await read(CoachChats.ListPath(coach));
            session = chats.Answer is { } c && CoachChats.Read(c) is { Count: > 0 } list ? list[0].Session : null;
        }
        var thread = await read(ConversationPath(coach, session));
        // A thread that doesn't decode: the iPad says the system's words for it; this app has its own.
        var decoded = thread.Answer is { } t ? CoachThread.Read(t) : null;
        var why = thread.Answer is null ? thread.Why : decoded is null ? w.Get("error.ours") : null;
        return why is null ? new(decoded, null, coach, session) : new(null, w.Get("coach.conversation_not_loaded", ("why", why)), coach, session);
    }

    /// <summary>
    /// The thread in the order already drawn, as Android's <c>Chat.steady</c>: what's shown stays where it
    /// is, something new goes after it in the order read, and anything gone from the thread goes. With nothing drawn yet
    /// (the first read, or another conversation), the thread as read, so a reopened conversation shows a card after Coach's
    /// words. A card read again while Coach answers, or Coach's words joining at the end of a turn, then move nothing.
    /// </summary>
    public static IReadOnlyList<ThreadItem> Steady(IReadOnlyList<string>? drawn, IReadOnlyList<ThreadItem> read)
    {
        if (drawn is null || drawn.Count == 0) return read;
        var byId = read.GroupBy(i => i.Id).ToDictionary(g => g.Key, g => g.First());
        var kept = drawn.Distinct().Where(byId.ContainsKey).Select(id => byId[id]).ToList();
        var shown = kept.Select(i => i.Id).ToHashSet();
        return [.. kept, .. read.Where(i => shown.Add(i.Id))];
    }

    /// <summary>
    /// An owner's message in their own words, as the iPad's <c>ownerWords</c>: an answer to a card ("[approval a1] declined")
    /// reads as what they chose; a confirm's as its option's label, a questions card's as its answers, from the card.
    /// </summary>
    public static string OwnerWords(WordBook w, string text, IReadOnlyList<ShownCard>? cards = null)
    {
        if (CardReply.Parse(text) is not { } a) return text;
        var card = cards?.FirstOrDefault(c => c.Card.Id == a.Id)?.Card;
        return a.Kind switch
        {
            "confirm" => card?.Options?.FirstOrDefault(o => o.Value == a.Text)?.Label ?? a.Text,
            "approval" => a.Failed ? w.Get("coach.answer.approve_failed") : a.Text == "declined" ? w.Get("coach.answer.decline")
                : a.Text.StartsWith("approved", StringComparison.Ordinal) || a.Text.StartsWith("already approved", StringComparison.Ordinal) ? w.Get("approval.approve") : a.Text,
            "sign_in" => a.Failed ? w.Get("coach.answer.sign_in_failed") : a.Text == "not now" ? w.Get("common.not_now") : a.Text == "signed in" ? w.Get("coach.answer.signed_in") : a.Text,
            "drive" => a.Text == "declined" ? w.Get("common.not_now") : a.Text == "approved" ? w.Get("approval.approve") : a.Text,
            "questions" => QuestionAnswers.Words(w, a.Text, card?.Questions ?? []) ?? a.Text,
            _ => a.Text,
        };
    }

    /// <summary>
    /// What tafs cloud's answer to a card's answer comes to, in the iPad's order: sent only when it reads as the iPad's
    /// <c>CardAnswered</c> (its session, run and status), a 409 before the consent's code, anything else not reached.
    /// </summary>
    public static CardSent Sent(CloudRead r) =>
        r.Answer is { } a ? (Shape.Required(a, "session", Shape.Text) && Shape.Required(a, "run", Shape.Text) && Shape.Required(a, "status", Shape.Text)
            ? CardSent.Sent : CardSent.NotReached)
        : r.Status == 409 ? CardSent.ReadAgain
        : r.Code == "ai_consent_required" ? CardSent.Consent : CardSent.NotReached;

    /// <summary>
    /// What the card says of an answer that wasn't taken: tafs cloud's own words when it gave some, whatever the refusal ("Start it
    /// on your phone."), else that it didn't reach Setup. Nothing for one that was taken, for the consent, whose screen says it, or
    /// for a card that only stopped waiting.
    /// </summary>
    public static string? NotTaken(WordBook w, CloudRead r) => Sent(r) switch
    {
        CardSent.Sent or CardSent.Consent => null,
        var sent => r.Words?.Trim() is { Length: > 0 } said ? said
            : sent == CardSent.NotReached ? w.Get("coach.answer_did_not_reach_setup") : null,
    };

    /// <summary>
    /// A card's answer as tafs cloud takes it (<c>POST /v1/tafs/{id}/components/{card}/answer</c>), as the iPad's
    /// <c>answerCard</c> with <c>answerValue</c>: <c>{"answer": …, "session": …}</c>. For a questions card, its answers as
    /// chosen; for an approval or an app event, its outcome; none for an answer the card doesn't take. A confirm's Agree over a
    /// notice served with KIFF's rows carries the digest of the rows drawn (<paramref name="rowsDigest"/>, <c>rows_digest</c>), as
    /// Android's <c>answerCard</c>: tafs cloud takes it only over those rows. No other answer carries one.
    /// </summary>
    public static (string Path, byte[] Body)? AnswerRequest(string coach, ShownCard card, string text, string? rowsDigest = null)
    {
        JsonNode? value = card.Card.Kind switch
        {
            "questions" => QuestionAnswers.Decode(text) is not null ? JsonNode.Parse(text) : null,
            // A confirm's answer is its option's value, as answerValue's .text; an empty one isn't an answer.
            "confirm" => text.Length > 0 ? JsonValue.Create(text) : null,
            "approval" => ApprovalValue(text) is { } approval ? JsonValue.Create(approval) : null,
            // A sign-in's: signed in, not now, or why it failed.
            "sign_in" => text is "signed in" or "not now" || text.StartsWith("failed:", StringComparison.Ordinal) ? JsonValue.Create(text) : null,
            // An app event's: approved once the dial's approval went through, or declined (Not now).
            "app_event" => text is AppEventCard.Approved or AppEventCard.Declined ? JsonValue.Create(text) : null,
            _ => null,
        };
        if (value is null) return null;
        var body = new JsonObject { ["answer"] = value, ["session"] = card.Session };
        if (card.Card.Kind == "confirm" && text == CoachCard.Agree && !string.IsNullOrWhiteSpace(rowsDigest)) body["rows_digest"] = rowsDigest;
        return ($"/v1/tafs/{CloudRead.PathPart(coach)}/components/{CloudRead.PathPart(card.Card.Id)}/answer",
            System.Text.Encoding.UTF8.GetBytes(body.ToJsonString()));
    }

    /// <summary>
    /// An approval's answer, as the iPad's <c>answerValue</c>: "approved" (whatever follows "approved,"), "declined", one
    /// signed earlier ("already approved: …") or "failed: why" as written; none for anything else.
    /// </summary>
    static string? ApprovalValue(string text) =>
        text == "approved" || text.StartsWith("approved,", StringComparison.Ordinal) ? "approved"
        : text == "declined" ? "declined"
        : text.StartsWith("already approved:", StringComparison.Ordinal) || text.StartsWith("failed:", StringComparison.Ordinal) ? text
        : null;

    /// <summary>"Refunds wasn't set up: why.", as the iPad's <c>notSetUp</c>: the why without its end's dots and spaces.</summary>
    public static string NotSetUp(WordBook w, string name, string why) => w.Get("coach.not_set_up", ("name", name), ("why", why.Trim('.', ' ')));

    /// <summary>"Refunds' new version wasn't made: why.", as the iPad's <c>SetupThread.notImproved</c>.</summary>
    public static string NotImproved(WordBook w, string name, string why) => w.Get("coach.not_improved", ("owner", name), ("why", why.Trim('.', ' ')));

    /// <summary>
    /// A tool's name in words, as the iPad's <c>KIFFMapping.toolWords</c>: the part after its server and dots, without a
    /// generated prefix ("k3f9a2_"), its underscores and dashes as spaces: "list_requests_k3f9" reads "list requests k3f9".
    /// </summary>
    public static string ToolWords(string tool)
    {
        // As Swift's split, empty parts are dropped; with none left, the tool's own name.
        var name = tool.Split("__")[^1].Split('.', StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } parts ? parts[^1] : tool;
        if (System.Text.RegularExpressions.Regex.Match(name, "^(?=[a-z]*[0-9])[a-z0-9]{6,}_") is { Success: true } m && m.Length < name.Length)
            name = name[m.Length..];
        // planque's browser tools carry their grant's four-character mark ("browse_open_wyyq"): an id, never words. Their
        // names are planque's own and known, so the mark goes with certainty; any other last word of four ("get_data") stays.
        if (System.Text.RegularExpressions.Regex.IsMatch(name, "^browse_(open|read|act|checkout|pay|hand|hand_result)_[a-z0-9]{4}$"))
            name = name[..^5];
        var words = string.Join(' ', name.Split(['_', '-'], StringSplitOptions.RemoveEmptyEntries));
        return words.Length == 0 ? tool : words;
    }

    /// <summary>What Coach is doing, in the person's words, from the tool it calls, as the iPad's <c>activityWords</c>; none for "show".</summary>
    public static string? ActivityWords(WordBook w, string tool) => tool.Split("__")[^1] switch
    {
        "planque" => w.Get("coach.activity.connection"),
        "kiff_draft" => w.Get("coach.activity.card"),
        "kiff_card" or "kiff_pending" => w.Get("coach.activity.kiff"),
        "tafs_state" => w.Get("coach.activity.tafs"),
        "taf_run" => w.Get("coach.activity.run"),
        "taf_task" => w.Get("coach.activity.task"),
        "run_stop" => w.Get("coach.activity.stop"),
        "taf_pause" => w.Get("coach.activity.pause"),
        "version_try" => w.Get("coach.activity.try_version"),
        "version_install" => w.Get("coach.activity.install_version"),
        "memory" => w.Get("taf.activity.reading_notes"),
        "show" => null,
        _ => w.Get("chat.working"),
    };
}

public enum StepStatus { Running, Done, Error, Held, NotMade }

/// <summary>One row of steps: a step, or the tries of the same step one after another, with the last try's outcome.</summary>
public sealed record WorkRow(string Words, StepStatus Status, int Tries);

/// <summary>What a run did, folded under its answer as "Worked for 12 s", as the iPad's <c>WorkLog</c> and <c>WorkSummary</c>.</summary>
public static class WorkLog
{
    /// <summary>
    /// The steps as rows, as the iPad's <c>WorkLog.rows</c>: tries of the same step after a failed or unmade one are one row,
    /// with the last try's outcome. A failed row is left out once something worked, or while it's still at work; when
    /// nothing worked, the failures say why.
    /// </summary>
    public static IReadOnlyList<WorkRow> Rows(IReadOnlyList<(string Words, StepStatus Status)> steps, bool running)
    {
        var groups = new List<List<(string Words, StepStatus Status)>>();
        foreach (var s in steps)
        {
            if (groups.Count > 0 && groups[^1][0].Words == s.Words && groups[^1][^1].Status is StepStatus.Error or StepStatus.NotMade)
                groups[^1].Add(s);
            else groups.Add([s]);
        }
        var rows = groups.Select(g => new WorkRow(g[0].Words, g[^1].Status, g.Count)).ToList();
        return running || rows.Any(r => r.Status == StepStatus.Done) ? rows.Where(r => r.Status != StepStatus.Error).ToList() : rows;
    }

    /// <summary>"12 s", "1 min 5 s", as the iPad's <c>duration</c>: at least a second.</summary>
    public static string Duration(WordBook w, int ms)
    {
        var s = Math.Max(1, (int)Math.Round(ms / 1000.0, MidpointRounding.AwayFromZero));
        return s < 60 ? w.Get("work.duration.seconds", ("seconds", s.ToString(CultureInfo.InvariantCulture)))
            : w.Get("work.duration.minutes", ("minutes", (s / 60).ToString(CultureInfo.InvariantCulture)), ("seconds", (s % 60).ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// Coach's finished work, as its <c>WorkSummary(coach: true)</c>: its steps in Coach's words, those it showed left out
    /// (never "Asking KIFF to run planque").
    /// </summary>
    public static IReadOnlyList<WorkRow> CoachRows(WordBook w, ChatWork work) =>
        Rows(work.Steps.Where(s => CoachChat.ActivityWords(w, s.Tool) is not null)
            .Select(s => (CoachChat.ActivityWords(w, s.Tool)!, s.NotMade ? StepStatus.NotMade : s.Error ? StepStatus.Error : StepStatus.Done)).ToList(), running: false);

    /// <summary>A step's words without the trailing "…" they have while it runs.</summary>
    public static string Past(string words) => words.EndsWith('…') ? words[..^1] : words;
}
