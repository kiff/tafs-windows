using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Words;

namespace Tafs.Core.Taf;

/// <summary>A case as Activity lists it: who wrote, the subject, and where it stands (tafs cloud's status).</summary>
public sealed record CaseRow(string Id, string Door, string App, string From, string? Name, string? Subject, string Status)
{
    /// <summary>The writer as shown: their name, else their address.</summary>
    public string Who => DoorCases.WhoOf(Name, From);
    /// <summary>Drawn with the amber edge every "needs you" has.</summary>
    public bool WaitsOnYou => Status == "waiting_on_you";

    /// <summary>Its handle ("Case 12"): a number tafs cloud keeps per taf, never given twice; none from a server before handles.</summary>
    public string? Handle { get; init; }
}

/// <summary>
/// One message on a thread: in from the writer, or out (the taf's reply, or the owner's own). Its text, plain, as kept; how many
/// attachments it had (never opened), and their names when tafs cloud kept them.
/// </summary>
public sealed record CaseMessage(string Dir, string From, string? Name, string? Text, IReadOnlyList<string> AttachmentNames, int Attachments = 0)
{
    public bool Incoming => Dir == "in";
    public string Who => DoorCases.WhoOf(Name, From);

    /// <summary>Its id, kept across reads of the thread; none from a server before paging.</summary>
    public string? Id { get; init; }
}

/// <summary>The taf's own one-line reason, labelled as its words ("Note from Refunds"): shown as the taf's, never deciding anything.</summary>
public sealed record CaseReason(string By, string Label, string Text);

/// <summary>The taf's held reply: to the thread's sender only, with the hash of its exact text, which Send names.</summary>
public sealed record CaseDraft(string To, string? Name, string Subject, string Text, string TextSha256);

/// <summary>The taf's proposal: a held draft (<c>draft</c>), what it needs from the owner (<c>needs_you</c>), or nothing to answer (<c>archive</c>).</summary>
/// <param name="Concerns">Why tafs cloud held the reply, in the person's language, one line each (kiff/tafs
/// <c>contracts/door-case-concerns.json</c>): none when it was held only because the door holds every reply.</param>
/// <param name="ConcernsUnread">tafs cloud gave reasons this app couldn't read (not a list of lines, or an entry that isn't one).</param>
public sealed record CaseProposal(string Kind, CaseReason? Reason, CaseDraft? Draft, IReadOnlyList<string>? Concerns = null, bool ConcernsUnread = false);

/// <summary>
/// A button tafs cloud offers now: its id and its label in the person's language. <paramref name="Signed"/> marks one the route takes a
/// device signature or a passkey for (Send, Reply myself); <paramref name="Prompt"/> is the words Windows Hello shows for it.
/// </summary>
public sealed record CaseAction(string Id, string Label, bool Signed = false, string? Prompt = null)
{
    /// <summary>Signed when tafs cloud marks it so, or when it's one this build always signs: never sent unsigned by a missing flag.</summary>
    public bool Signs => Signed || DoorCases.SignedActions.Contains(Id);
}

/// <summary>One case's thread: its messages, the taf's proposal, and the actions allowed now.</summary>
public sealed record CaseView(string Id, string Door, string App, string From, string? Name, string? Subject, string Status,
    IReadOnlyList<CaseMessage> Messages, CaseProposal? Proposal, IReadOnlyList<CaseAction> Actions)
{
    public string Who => DoorCases.WhoOf(Name, From);

    /// <summary>Its handle ("Case 12"), as the case list's.</summary>
    public string? Handle { get; init; }

    /// <summary>Where the 20 messages before these are (<c>?older=</c>); none: the thread is whole.</summary>
    public string? Older { get; init; }

    /// <summary>
    /// This read with the one before it (read with <see cref="Older"/>) above it: its messages first, oldest first, each once (by
    /// id), and that read's <c>older</c>, so the thread is whole once a read names none. Everything else is this read's, the newest.
    /// </summary>
    public CaseView WithEarlier(CaseView earlier)
    {
        var shown = Messages.Select(m => m.Id).OfType<string>().ToHashSet();
        return this with
        {
            Messages = [.. earlier.Messages.Where(m => m.Id is null || !shown.Contains(m.Id)), .. Messages],
            Older = earlier.Older is { Length: > 0 } o ? o : null,
        };
    }
}

/// <summary>What a thread draws below its draft: the buttons, in tafs cloud's order, and whether an action only a PC that signs can take was offered.</summary>
public sealed record CaseButtons(IReadOnlyList<CaseAction> Buttons, bool SignsElsewhere);

/// <summary>
/// A door's mail threads, one case each, as tafs cloud serves them (docs/doors.md, "Cases": <c>GET /v1/tafs/{id}/cases</c>,
/// <c>GET …/cases/{case}</c>, <c>POST …/cases/{case}/actions</c>). Everything here is tafs cloud's: the status, the taf's proposal and its
/// reason, and the actions. The app draws them and decides nothing: its buttons come only from a case's <c>actions</c>, never from its
/// status or the taf's reason. Send and Reply myself are signed with this PC's passkey behind Windows Hello, under tafs cloud's prompt
/// words, over the exact bytes sent; a PC that can't sign shows that they're approved on another device instead.
/// </summary>
public static class DoorCases
{
    /// <summary>The actions this build can take. Anything else tafs cloud offers later isn't drawn, never guessed at.</summary>
    public static readonly IReadOnlySet<string> Known = new HashSet<string>(["send", "edit", "reply_myself", "close", "archive", "keep", "undo", "pair", "do_it", "connect_app"]);

    /// <summary>
    /// The actions that stay in the app and are never posted: Edit opens the draft's editor (the edit goes with Send), and
    /// Connect an app (<c>connect_app</c>, for a writer the taf couldn't answer with no app) opens Connect apps. tafs cloud answers
    /// either with 400.
    /// </summary>
    public static readonly IReadOnlySet<string> AppOnly = new HashSet<string>(["edit", "connect_app"]);

    /// <summary>The actions signed and bound to the text's hash: an outside mail goes.</summary>
    public static readonly IReadOnlySet<string> SignedActions = new HashSet<string>(["send", "reply_myself"]);

    static string Taf(string taf) => "/v1/tafs/" + CloudRead.PathPart(taf) + "/cases";
    public static string ListPath(string taf) => Taf(taf);
    public static string CasePath(string taf, string id) => Taf(taf) + "/" + CloudRead.PathPart(id);
    /// <summary>Where an action goes; for a signed one, what its signature covers, with its body.</summary>
    /// <summary>A case's newest messages, or with <paramref name="older"/> (a cursor a read gave) the 20 before.</summary>
    public static string CasePagePath(string taf, string id, string? older) =>
        CasePath(taf, id) + (older is { Length: > 0 } o ? "?older=" + CloudRead.QueryPart(o) : "");

    public static string ActionPath(string taf, string id) => CasePath(taf, id) + "/actions";

    internal static string WhoOf(string? name, string from) => name?.Trim() is { Length: > 0 } n ? n : from;

    /// <summary>
    /// The list, as served (<c>{cases: [...]}</c>), read whole: none when any case in it doesn't read, so the last list stays and
    /// says it wasn't read, rather than a case waiting on the owner gone with no sign (its mail shows nowhere else). None too for
    /// an answer that isn't an object.
    /// </summary>
    public static IReadOnlyList<CaseRow>? ReadList(JsonElement a)
    {
        if (a.ValueKind != JsonValueKind.Object) return null;
        var rows = Lenient.Array(a, "cases").Select(Row).ToList();
        return rows.Any(r => r is null) ? null : rows.OfType<CaseRow>().ToList();
    }

    static CaseRow? Row(JsonElement c)
    {
        if (c.ValueKind != JsonValueKind.Object || Lenient.Text(c, "id") is not { } id || Lenient.Text(c, "door") is not { } door
            || Lenient.Text(c, "from") is not { } from || Lenient.Text(c, "status") is not { } status) return null;
        return new(id, door, Lenient.Text(c, "app") ?? "", from, Lenient.Text(c, "name"), Lenient.Text(c, "subject"), status)
        {
            Handle = Lenient.Text(c, "handle")?.Trim() is { Length: > 0 } handle ? handle : null,
        };
    }

    /// <summary>One case, bare or under <c>case</c>; none it can't read.</summary>
    public static CaseView? ReadCase(JsonElement a)
    {
        if (a.ValueKind != JsonValueKind.Object) return null;
        var c = Lenient.Field(a, "case") is { ValueKind: JsonValueKind.Object } inner ? inner : a;
        if (Row(c) is not { } row) return null;
        var messages = Lenient.Array(c, "messages").Where(m => m.ValueKind == JsonValueKind.Object && Lenient.Text(m, "dir") is not null)
            .Select(m => new CaseMessage(Lenient.Text(m, "dir")!, Lenient.Text(m, "from") ?? "", Lenient.Text(m, "name"), Lenient.Text(m, "text"),
                Lenient.Array(m, "attachment_names").Where(n => n.ValueKind == JsonValueKind.String).Select(n => n.GetString()!).ToList(),
                Math.Max(0, Lenient.Int(m, "attachments") ?? 0)) { Id = Lenient.Text(m, "id") is { Length: > 0 } mid ? mid : null })
            .ToList();
        var actions = Lenient.Array(c, "actions").Where(x => x.ValueKind == JsonValueKind.Object && Lenient.Text(x, "id") is not null && Lenient.Text(x, "label") is not null)
            .Select(x => new CaseAction(Lenient.Text(x, "id")!, Lenient.Text(x, "label")!, Lenient.Bool(x, "signed"), Lenient.Text(x, "prompt")))
            .ToList();
        return new(row.Id, row.Door, row.App, row.From, row.Name, row.Subject, row.Status, messages, Proposal(c), actions)
        {
            Handle = row.Handle,
            Older = Lenient.Text(c, "older") is { Length: > 0 } older ? older : null,
        };
    }

    static CaseProposal? Proposal(JsonElement c)
    {
        if (Lenient.Field(c, "proposal") is not { ValueKind: JsonValueKind.Object } p || Lenient.Text(p, "kind") is not { } kind) return null;
        var reason = Lenient.Field(p, "reason") is { ValueKind: JsonValueKind.Object } r
            ? new CaseReason(Lenient.Text(r, "by") ?? "", Lenient.Text(r, "label") ?? "", Lenient.Text(r, "text") ?? "")
            : null;
        var draft = Lenient.Field(p, "draft") is { ValueKind: JsonValueKind.Object } d && Lenient.Text(d, "to") is { } to
            && Lenient.Text(d, "text") is { } text && Lenient.Text(d, "text_sha256") is { } sha
            ? new CaseDraft(to, Lenient.Text(d, "name"), Lenient.Text(d, "subject") ?? "", text, sha)
            : null;
        var (concerns, unread) = Concerns(p);
        return new(kind, reason, draft, concerns, unread);
    }

    /// <summary>
    /// A held reply's reasons, read leniently as the iPad's <c>ConcernList</c>: each line with no direction mark or line break, blank
    /// ones left out; anything but a list of lines, or an entry that isn't a line with words, marks them unread. None given is none.
    /// </summary>
    static (IReadOnlyList<string> Lines, bool Unread) Concerns(JsonElement p)
    {
        if (Lenient.Field(p, "concerns") is not { } c || c.ValueKind == JsonValueKind.Null) return ([], false);
        if (c.ValueKind != JsonValueKind.Array) return ([], true);
        var raw = c.EnumerateArray().ToList();
        var lines = raw.Where(e => e.ValueKind == JsonValueKind.String)
            .Select(e => Tafs.Core.NeedsYou.KiffHeld.Visible(e.GetString()!).Trim()).Where(l => l.Length > 0).ToList();
        return (lines, lines.Count < raw.Count);
    }

    /// <summary>
    /// What a thread draws above its draft and Send: why tafs cloud held the reply, its lines as served, and, when some couldn't be
    /// read, that it was held for a reason this app couldn't read. So Send is never drawn without them.
    /// </summary>
    public static IReadOnlyList<string> ConcernsShown(WordBook w, CaseProposal? p) =>
        p is null ? [] : [.. p.Concerns ?? [], .. p.ConcernsUnread ? [w.Get("door.held_reason_unread")] : Array.Empty<string>()];

    /// <summary>
    /// The buttons one case draws: tafs cloud's, in its order, each this build can take and with a label; a signed one only on a PC that
    /// signs and with tafs cloud's prompt words (nothing is signed under words of the app's own); and Edit only beside Send, since Edit
    /// only leads to Send. Approving on another device is said only on a PC that can't sign: on one that can, a signed action with no
    /// prompt is tafs cloud's to fix, and another device wouldn't sign it either. Connect an app only where this page can open Connect
    /// apps (<paramref name="opensConnectApps"/>: for whoever manages the taf's Cards, as the other apps).
    /// </summary>
    public static CaseButtons Drawn(IReadOnlyList<CaseAction> actions, bool canSign, bool opensConnectApps = false)
    {
        var known = actions.Where(a => Known.Contains(a.Id) && ServedWords.Shows(a.Label) && (a.Id != "connect_app" || opensConnectApps)).ToList();
        // Words that draw nothing are none (table B, B2g/B2h): no label, no prompt, so nothing is signed under them.
        bool Signable(CaseAction a) => canSign && a.Prompt is { } prompt && ServedWords.Shows(prompt);
        var shown = known.Where(a => !a.Signs || Signable(a)).ToList();
        var hasSend = shown.Any(a => a.Id == "send");
        return new(shown.Where(a => a.Id != "edit" || hasSend).ToList(), !canSign && known.Any(a => a.Signs));
    }

    /// <summary>The reason to show: only one tafs cloud marks as the taf's, with both its label and its text.</summary>
    public static CaseReason? ReasonShown(CaseProposal? p) =>
        p?.Reason is { By: "taf" } r && !string.IsNullOrWhiteSpace(r.Label) && !string.IsNullOrWhiteSpace(r.Text) ? r : null;

    /// <summary>The hash Send and Reply myself name: SHA-256 of the exact UTF-8 bytes of the text, lower-case hex, as tafs cloud's <c>textSHA256</c>.</summary>
    public static string TextSha256(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    /// <summary>Whether the draft this PC drew is the one tafs cloud hashed: if not, nothing is signed, and the case is read again.</summary>
    public static bool DrawnAsServed(CaseDraft d) => string.Equals(TextSha256(d.Text), d.TextSha256.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The owner's words as typed in a Windows text box, whose line breaks are a bare CR: with LF breaks, as tafs cloud's drafts
    /// and mail carry them, so a draft opened in Edit and left alone is the draft, and its hash tafs cloud's.
    /// </summary>
    public static string Typed(string box) => box.Replace("\r\n", "\n").Replace('\r', '\n');

    /// <summary>
    /// An action's body, the exact bytes sent (and, for a signed one, signed): <c>{action}</c>, with <c>text</c> and its <c>text_sha256</c>
    /// for Send of an edited draft or Reply myself, <c>text_sha256</c> alone for Send of the draft as drawn, and <c>say</c> for Do it.
    /// </summary>
    public static byte[] Body(string action, string? text = null, string? textSha256 = null, string? say = null)
    {
        var o = new JsonObject { ["action"] = action };
        if (text is not null) o["text"] = text;
        if (textSha256 is not null) o["text_sha256"] = textSha256;
        if (say?.Trim() is { Length: > 0 } s) o["say"] = s;
        return Encoding.UTF8.GetBytes(o.ToJsonString());
    }

    /// <summary>
    /// Send's body: the draft as drawn (only the hash this PC made of the text it showed), or the owner's edit of it (the text and its
    /// hash). None when this PC's hash of the draft isn't tafs cloud's: nothing is signed, and the case is read again.
    /// </summary>
    public static byte[]? SendBody(CaseDraft draft, string? edited)
    {
        if (!DrawnAsServed(draft)) return null;
        return edited is null || edited == draft.Text ? Body("send", textSha256: TextSha256(draft.Text)) : Body("send", edited, TextSha256(edited));
    }

    /// <summary>Reply myself's body: the owner's own words and their hash. None for words that are only blank.</summary>
    public static byte[]? ReplyMyselfBody(string own) =>
        string.IsNullOrWhiteSpace(own) ? null : Body("reply_myself", own, TextSha256(own));
}
