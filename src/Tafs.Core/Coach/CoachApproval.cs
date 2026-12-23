using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Approvals;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Coach;

/// <summary>
/// The one message tafs cloud asks this device to sign, and the call it goes into, as the iPad's
/// <c>TafsCloud.ApprovalDecision.Ask</c>: its step (<c>connect</c> or <c>cards</c>), the exact message, the prompt's words,
/// planque's approve or KIFF's draft, and which key the call takes (<c>window</c> or <c>critical</c>, a hint).
/// </summary>
public sealed record ApprovalAsk(string Id, string Step, string Message, string Reason, ApprovalPlanque? Planque, ApprovalKiff? Kiff, string? Key)
{
    /// <summary>What's signed, where tafs cloud says (<c>kiff.request.v1</c> for <c>built_cards</c>); none where it doesn't.</summary>
    public string? Scheme { get; init; }

    /// <summary>The <c>built_cards</c> step's one request: KIFF's draft route and the body tafs cloud built, read whole.</summary>
    public ApprovalRequest? Request { get; init; }
}

/// <summary>
/// The one request a <c>built_cards</c> step signs, as tafs cloud sends it: exactly its id, method, path and body (a JSON object),
/// the body's bytes as they came. This PC signs and sends the body's canonical bytes, never these.
/// </summary>
public sealed record ApprovalRequest(string Id, string Method, string Path, byte[] Body);

/// <summary>planque's approve, its body as tafs cloud built it and sent as it is; <paramref name="Digest"/> is the body's own.</summary>
public sealed record ApprovalPlanque(string Grant, string Digest, JsonElement Body);

/// <summary>KIFF's draft to confirm, at exactly this version.</summary>
public sealed record ApprovalKiff(string Draft, string Version);

/// <summary>
/// tafs cloud's decision on an approval card, as the iPad's <c>TafsCloud.ApprovalDecision</c>: <c>answered</c> (Coach heard
/// <paramref name="Answer"/>; <paramref name="Note"/> is the card's line), <c>read_again</c>, or <c>sign</c> with its ask.
/// </summary>
public sealed record ApprovalDecision(string Outcome, string? Answer, string? Note, ApprovalAsk? Ask, string? Session, string? Run);

/// <summary>
/// Approve on Coach's approval card, as the iPad's <c>AppModel.approve</c>: what's asked of tafs cloud, what this device
/// may sign, and the signed report of what came of the call. tafs cloud answers Coach; this device never builds the answer.
/// </summary>
public static class CoachApproval
{
    /// <summary>tafs cloud's code when a sign-in planque holds isn't confirmed yet, as the iPad's <c>signInNotConfirmed</c>.</summary>
    public const string SignInNotConfirmed = "sign_in_not_confirmed";

    static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Approve tapped, as the iPad's <c>TafsCloud.approval</c>: <c>POST /v1/tafs/{coach}/components/{component}/approval</c>.</summary>
    public static string Path(string coach, string component) =>
        $"/v1/tafs/{CloudRead.PathPart(coach)}/components/{CloudRead.PathPart(component)}/approval";

    /// <summary>
    /// What the card showed, as the iPad's <c>ApprovalAskBody</c>: the grant, the digest shown, the draft and the version shown,
    /// and the conversation. A field with no value is left out, as Swift's encoder leaves out a nil.
    /// </summary>
    /// <param name="words">KIFF's words for the grant's profile as the card showed them: their two digests go as <c>words</c>, with
    /// their language as <c>words_lang</c> when KIFF's answer had one, so tafs cloud builds planque's approve body with them (and
    /// <see cref="ApproveBodyShown"/> expects that language back in <c>kiff_profile</c>).</param>
    /// <param name="grant">The grant the card named; none for a no-app taf's Cards alone, so no <c>grant</c> key goes.</param>
    /// <param name="can">The steps this PC says it signs beyond the ones every app does (<c>built_cards</c>), as the phones' <c>can</c>; none, no key.</param>
    public static byte[] AskBody(string? grant, string? shownDigest, string? draft, string? shownDraft, string? session, Tafs.Core.Kiff.ProfileWords? words = null,
        IReadOnlyList<string>? can = null)
    {
        var o = JsonNode.Parse(Encode(("grant", grant), ("shown_digest", shownDigest), ("draft", draft), ("shown_draft", shownDraft)))!.AsObject();
        if (words is not null)
        {
            var w = new JsonObject { ["profile_sha256"] = words.ProfileSha256, ["words_sha256"] = words.WordsSha256 };
            // The words' language, so tafs cloud can put it in kiff_profile as this PC signs it; English words send none.
            if (words.Lang is not null) w["words_lang"] = words.Lang;
            o["words"] = w;
        }
        if (session is not null) o["session"] = session;
        if (can is { Count: > 0 }) o["can"] = new JsonArray([.. can.Select(c => (JsonNode)JsonValue.Create(c)!)]);
        return Encoding.UTF8.GetBytes(o.ToJsonString(Plain));
    }

    /// <summary>
    /// What came of the call, as the iPad's <c>ApprovalReportBody</c>: never an answer, only what happened; for <c>built_cards</c>,
    /// the draft KIFF made from the signed request (<paramref name="draft"/>).
    /// </summary>
    public static byte[] ReportBody(string result, string? status, string? why, string? session, string? draft = null) =>
        Encode(("result", result), ("status", status), ("why", why), ("draft", draft), ("session", session));

    /// <summary>The step a PC that signs tafs cloud's built set says it signs (<c>can</c>), as the phones do.</summary>
    public const string BuiltCards = "built_cards";

    /// <summary>
    /// Whether this PC offers to sign tafs cloud's built set (<see cref="BuiltCards"/>) for a card's grant: only from a grant
    /// it read, whose browser is none or KIFF's hosted one with no driver (never the owner's own Chrome, nor a browser this PC
    /// can't read), whose request this PC rebuilt to planque's digest (<see cref="PlanqueGrant.DigestMatches"/>), with no
    /// <c>setup_reads_ask</c> of any shape (<see cref="PlanqueGrant.Reasked"/>), and with that same digest the one the card
    /// showed. Anything else offers nothing, and the Card step is approved as before.
    /// </summary>
    public static bool OffersBuilt(PlanqueGrant? grant, string? shownDigest) =>
        grant is { Browser: GrantBrowser.None or GrantBrowser.Hosted, DigestMatches: true, Reasked: false, Digest: { Length: > 0 } digest }
        && shownDigest == digest;

    static byte[] Encode(params (string Name, string? Value)[] fields)
    {
        var o = new JsonObject();
        foreach (var (name, value) in fields)
            if (value is not null) o[name] = value;
        return Encoding.UTF8.GetBytes(o.ToJsonString(Plain));
    }

    /// <summary>The report's path, as the iPad's <c>approvalReport</c>: <c>…/approval/{ask}</c>.</summary>
    public static string ReportPath(string coach, string component, string ask) => Path(coach, component) + "/" + CloudRead.PathPart(ask);

    /// <summary>
    /// planque's approve body as this PC rebuilds it from what the card showed (the iPad's <c>approveBody</c>): the digest shown,
    /// and KIFF's words' two digests (and their language, when KIFF gave one) when they were shown. None when tafs cloud's body isn't exactly that JSON: another profile,
    /// other words, words missing, or a field more.
    /// </summary>
    public static byte[]? ApproveBodyShown(ApprovalPlanque p, string? shownDigest, Tafs.Core.Kiff.ProfileWords? shownWords)
    {
        if (shownDigest is null) return null;
        var mine = ApprovalWindow.ApproveBody(shownDigest, shownWords?.ProfileSha256, shownWords?.WordsSha256, shownWords?.Lang);
        return JsonNode.DeepEquals(JsonNode.Parse(mine), JsonNode.Parse(p.Body.GetRawText())) ? mine : null;
    }

    /// <summary>The report signed as a setup call, as the iPad's <c>approvalReport</c>: <c>kiff.request.v1</c> over exactly the body sent.</summary>
    public static byte[] ReportMessage(string tenant, string path, byte[] body, string signedAt) =>
        KiffSigning.RequestV1(tenant, "POST", path, body, signedAt);

    /// <summary>The report's <c>KIFF-Device-Signature</c>: <c>t={signedAt},v1={base64 DER}</c>.</summary>
    public static string ReportSignature(string signedAt, byte[] derSignature) => KiffSigning.SignatureHeaderV1(signedAt, derSignature);

    /// <summary>
    /// tafs cloud's decision, read as strictly as the iPad's decoder: <c>outcome</c> is required, and an ask its id, step,
    /// message and reason, planque's grant and body (with its digest), KIFF's draft and version. A field of another shape
    /// fails it, except <c>key</c>, a hint read leniently: another shape is none.
    /// </summary>
    public static ApprovalDecision? Read(JsonElement d)
    {
        if (!Shape.Required(d, "outcome", Shape.Text) || !((string[])["answer", "note", "session", "run"]).All(n => Shape.Optional(d, n, Shape.Text))
            || !Shape.Optional(d, "ask", IsAsk)) return null;
        return new ApprovalDecision(Lenient.Text(d, "outcome")!, Lenient.Text(d, "answer"), Lenient.Text(d, "note"),
            Lenient.Field(d, "ask") is { ValueKind: JsonValueKind.Object } ask ? Ask(ask) : null, Lenient.Text(d, "session"), Lenient.Text(d, "run"));
    }

    static bool IsAsk(JsonElement a) =>
        ((string[])["id", "step", "message", "reason"]).All(n => Shape.Required(a, n, Shape.Text))
        && Shape.Optional(a, "planque", p => Shape.Required(p, "grant", Shape.Text) && Shape.Required(p, "body", IsApproveBody))
        && Shape.Optional(a, "kiff", k => Shape.Required(k, "draft", Shape.Text) && Shape.Required(k, "version", Shape.Text))
        && Shape.Optional(a, "scheme", Shape.Text) && Shape.Optional(a, "request", IsRequest)
        && (Lenient.Text(a, "step") != BuiltCards || HasOnly(a, BuiltAskKeys));

    /// <summary>
    /// A <c>built_cards</c> ask's own keys, as the iPhone's strict read: one with any other, or with one written twice, isn't
    /// read, so nothing tafs cloud adds beside the request is ever taken as part of what's signed.
    /// </summary>
    static readonly string[] BuiltAskKeys = ["id", "step", "scheme", "message", "request", "preview", "reason", "key"];

    static bool HasOnly(JsonElement o, string[] keys)
    {
        var names = o.EnumerateObject().Select(p => p.Name).ToList();
        return names.All(n => keys.Contains(n, StringComparer.Ordinal)) && names.Distinct(StringComparer.Ordinal).Count() == names.Count;
    }

    /// <summary>
    /// The <c>built_cards</c> request, read whole: exactly <c>id</c>, <c>method</c> and <c>path</c> as text and <c>body</c> as an
    /// object, each once. Anything else and the answer isn't read. tafs cloud's relayed <c>preview</c> is never read at all.
    /// </summary>
    static bool IsRequest(JsonElement r)
    {
        if (r.ValueKind != JsonValueKind.Object) return false;
        var names = r.EnumerateObject().Select(p => p.Name).ToList();
        return names.Count == 4 && names.Distinct(StringComparer.Ordinal).Count() == 4
            && ((string[])["id", "method", "path"]).All(n => Shape.Required(r, n, Shape.Text))
            && r.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.Object;
    }

    /// <summary>
    /// planque's approve body as the iPad's <c>PlanqueClient.ApproveBody</c>: its digest, and KIFF's profile with both its hashes
    /// and, for words not in English, their language.
    /// </summary>
    static bool IsApproveBody(JsonElement b) =>
        Shape.Required(b, "digest", Shape.Text)
        && Shape.Optional(b, "kiff_profile", p => Shape.Required(p, "profile_sha256", Shape.Text) && Shape.Required(p, "words_sha256", Shape.Text)
            && Shape.Optional(p, "words_lang", Shape.Text));

    static ApprovalAsk Ask(JsonElement a)
    {
        string T(JsonElement o, string n) => Lenient.Text(o, n)!;
        var planque = Lenient.Field(a, "planque") is { ValueKind: JsonValueKind.Object } p
            ? new ApprovalPlanque(T(p, "grant"), T(p.GetProperty("body"), "digest"), p.GetProperty("body").Clone()) : null;
        var kiff = Lenient.Field(a, "kiff") is { ValueKind: JsonValueKind.Object } k ? new ApprovalKiff(T(k, "draft"), T(k, "version")) : null;
        var request = Lenient.Field(a, "request") is { ValueKind: JsonValueKind.Object } r
            ? new ApprovalRequest(T(r, "id"), T(r, "method"), T(r, "path"), Encoding.UTF8.GetBytes(r.GetProperty("body").GetRawText())) : null;
        return new ApprovalAsk(T(a, "id"), T(a, "step"), T(a, "message"), T(a, "reason"), planque, kiff, Lenient.Text(a, "key"))
            { Scheme = Lenient.Text(a, "scheme"), Request = request };
    }

    /// <summary>
    /// Whether the step asked signs the Card as the card's mark said, as the iPad's <c>stepMatchesMark</c>: <c>card: true</c>
    /// for <c>cards</c>, <c>key_and_cards</c>, <c>tools_and_cards</c> or <c>built_cards</c>, <c>card: false</c> for any other. No mark: any.
    /// </summary>
    public static bool StepMatchesMark(CardSigns? signs, string step) =>
        signs?.Card is not { } card || card == (step is "cards" or "key_and_cards" or "tools_and_cards" or BuiltCards);

    /// <summary>
    /// The message this card's approval may sign, rebuilt from what this device holds, as the iPad's
    /// <c>expectedApprovalMessage</c>: <c>tafs.connect.v1|{tenant}|{grant}|{digest shown}</c> or
    /// <c>tafs.cards.v1|{tenant}|{draft}|{version shown}</c>. None for an ask that names another grant, draft, digest or
    /// version, a step this app doesn't know, or when nothing was shown.
    /// </summary>
    public static string? ExpectedMessage(ApprovalAsk ask, string? grant, string? draft, string tenant, string? shownDigest, string? shownDraft) =>
        ask.Step switch
        {
            // The digest is the one shown, never the ask's: terms never read are never signed.
            "connect" when ask.Planque is { } p && grant is not null && p.Grant == grant && shownDigest is not null && p.Digest == shownDigest
                => $"tafs.connect.v1|{tenant}|{grant}|{shownDigest}",
            "cards" when ask.Kiff is { } k && draft is not null && k.Draft == draft && shownDraft is not null && k.Version == shownDraft
                => $"tafs.cards.v1|{tenant}|{draft}|{shownDraft}",
            _ => null,
        };

    /// <summary>
    /// KIFF's confirm of the draft the ask names, at its version, as the iPad's <c>KIFFClient.confirmDraft(id:version:)</c>; with the
    /// person's kinds (<see cref="ToolKinds.ToConfirm"/>), <c>kinds</c> by tool and <c>kinds_said</c> by Card beside the version, in
    /// sorted keys, as <c>confirmDraft(id:version:kinds:kindsSaid:)</c>. None for half a pair: one never goes without the other.
    /// </summary>
    public static (string Path, byte[] Body)? ConfirmRequest(ApprovalKiff kiff, KindsPicked? kinds = null)
    {
        var body = new JsonObject();
        if (kinds is not null)
        {
            if (kinds.Kinds.Count == 0 || kinds.Said.Count == 0) return null;
            body["kinds"] = Sorted(kinds.Kinds);
            body["kinds_said"] = Sorted(kinds.Said);
        }
        body["version"] = kiff.Version;
        return (KiffDrafts.Path(kiff.Draft) + "/confirm", Encoding.UTF8.GetBytes(body.ToJsonString()));
    }

    static JsonObject Sorted(IReadOnlyDictionary<string, string> m)
    {
        var o = new JsonObject();
        foreach (var (k, v) in m.OrderBy(p => p.Key, StringComparer.Ordinal)) o[k] = v;
        return o;
    }

    /// <summary>
    /// Approve on a Coach card, as the iPad's <c>approve</c>: tafs cloud decides. This PC sends that Approve was tapped, with
    /// what the card showed (the grant, the digest and the draft's version), and planque's read proof. With nothing to sign,
    /// tafs cloud answers Coach itself and the card shows its note. Asked to sign the Card (<c>cards</c>), this PC rebuilds
    /// the message from what it holds and refuses any other; one Windows Hello, this PC's passkey asserting KIFF's confirm
    /// itself, signs and sends it; then it reports what came of it, signed by its device key with a fresh read proof, and
    /// shows tafs cloud's note. The steps this PC doesn't sign (a key or an app's tools with the Card) say to approve on
    /// another device signed in to the account.
    /// Windows Hello closed sends nothing and says nothing.
    /// A no-app taf's card (Cards alone, no grant) is approved here only as the phones do (<see cref="CoachCard.NoAppApprovable"/>):
    /// tafs cloud's words for it, KIFF's draft it names unsigned at the words' version, and the phones' item-Card check passed on
    /// that draft. It sends no grant and the words' version as the one shown, and signs only the Card.
    /// </summary>
    /// <param name="noAppDraft">KIFF's draft as this PC read it, for a no-app card; ignored for a card that names a grant.</param>
    /// <param name="kinds">The person's kinds on the Card step, from KIFF's preview read for exactly those picks (<see cref="ToolKinds.ToConfirm"/>): none, the confirm as before.</param>
    /// <param name="grantReasked">Whether the card's grant carries planque's re-ask of Setup's reads (<see cref="Tafs.Core.Kiff.PlanqueGrant.Reasked"/>).
    /// Its approve takes the approval key, which this PC doesn't hold, and a tap in KIFF's window never counts for it: the
    /// re-ask's own card sends nothing, and no card on that grant connects through the window.</param>
    public static async Task<ApproveResult> ApproveAsync(WordBook w, string coach, CoachCard card, string tenant, string? session,
        string? shownDigest, string? shownDraft, ApproveCalls calls, Tafs.Core.Kiff.ProfileWords? shownWords = null,
        Tafs.Core.Approvals.AgentDraft? noAppDraft = null, KindsPicked? kinds = null, bool grantReasked = false, bool offerBuilt = false)
    {
        var grant = card.Grant;
        // The re-ask's own card (no taf's Card) isn't approved here: nothing is asked, signed or sent from here, and it sends no
        // one to another device, since none people have approves it yet (ApprovalCard.GateLine).
        if (grant is not null && grantReasked && card.Draft is null) return new(w.Get(ApprovalCard.ReaskCantApproveHere));
        if (grant is null)
        {
            if (card.NoAppApprovable(noAppDraft) is not { } words) return new(null);
            // What the card showed is the words' version, and nothing about an app: no digest, no profile words.
            shownDraft = words.DraftVersion;
            shownDigest = null;
            shownWords = null;
        }
        var proof = await calls.Proof();
        if (!calls.Current()) return ApproveResult.Stopped;
        // tafs cloud's built set is offered only for an app's Card this PC can sign it for: never a grant in the owner's own
        // Chrome (offerBuilt false), whose sites take a phone's approval key.
        IReadOnlyList<string>? can = offerBuilt && grant is not null && card.Draft is not null && calls.Built is not null ? [BuiltCards] : null;
        var asked = await calls.Ask(Path(coach, card.Id), AskBody(grant, shownDigest, card.Draft, shownDraft, session, shownWords, can), proof);
        if (!calls.Current()) return ApproveResult.Stopped;
        if (Decided(w, asked) is not { } decision) return NotReached(w, asked);
        switch (decision.Outcome)
        {
            case "answered":
                return new(decision.Note, ReadAgain: true);
            case "read_again":
                return new(decision.Note ?? w.Get("version.out_of_date_card"), ReadAgain: true);
            case "sign":
                break;
            default:
                return new(w.Get("coach.unknown_answer"));
        }
        if (decision.Ask is not { } ask) return new(null);
        // Connecting a grant planque has asked again for Setup's reads, or a connect that takes the approval key (tafs cloud's
        // "critical", as a re-ask's approve is sent), is never this PC's: nothing is tapped or sent. The Card step keeps its
        // key, "critical" included: this PC signs it with its passkey, as the approval flow's cases say. On a re-asked grant it
        // names no other device, since none people have approves a re-ask yet; a "critical" connect on a plain grant is a
        // phone's, so it says to approve on another device.
        if (ask.Step == "connect" && grantReasked) return new(w.Get(ApprovalCard.ReaskCantApproveHere));
        if (ask.Step == "connect" && ask.Key == "critical") return new(w.Get("approval.device_can_not_approve_approve"));
        // What the card said this signs must be what it signs now: else it's out of date, and read again.
        if (!StepMatchesMark(card.Signs, ask.Step)) return new(w.Get("version.out_of_date_card"), ReadAgain: true);
        // A no-app card signs the Card and nothing else.
        if (grant is null && ask.Step != "cards") return new(w.Get("coach.ask_not_this_cards"));
        // tafs cloud's built set, only where this PC said it signs it: KIFF's words for exactly its bytes, then the passkey.
        if (ask.Step == BuiltCards)
            return can is not null && calls.Built is { } built ? await BuiltCardsAsync(w, coach, card, tenant, session, shownDraft, ask, calls, built)
                : new(w.Get("coach.ask_not_this_cards"));
        // The last check, not a signing service: only the message this card implies, rebuilt from what this PC holds.
        if (ask.Step is "cards" or "connect" && ask.Message != ExpectedMessage(ask, grant, card.Draft, tenant, shownDigest, shownDraft))
            return new(w.Get("coach.ask_not_this_cards"));
        if (ask.Step == "connect" && ask.Planque is { } planque && calls.Connect is { } connect)
        {
            // Connecting the app (P9): only the approve body this PC rebuilds from what the card showed (the digest, and KIFF's
            // words for its profile), and only when tafs cloud's is the same JSON; else nothing is sent.
            if (ApproveBodyShown(planque, shownDigest, shownWords) is not { } approveBody) return new(w.Get("coach.ask_not_this_cards"));
            // One Windows Hello opens KIFF's approval window, planque's approve goes as a tap, then the vendor's sign-in and
            // planque's confirm; reported as it came, never as an answer.
            ConnectCame came;
            try { came = await connect(planque, approveBody); }
            catch (OperationCanceledException)
            {
                return calls.Current() ? new(w.Get("approval.cancelled_nothing_approved_request_kept")) : ApproveResult.Stopped;
            }
            if (!calls.Current()) return ApproveResult.Stopped;
            return await ReportAsync(w, coach, card, tenant, session, ask, came.Result, came.Status, came.Why, calls);
        }
        // A step this PC doesn't sign (the key or the tools with the Card, or connecting with no window to do it in) is
        // another device's: the card says so, as Linux's does, and nothing is signed. It's not an answer this app can't read,
        // and no update changes it.
        if (ask.Step != "cards" || ask.Kiff is not { } kiff) return new(w.Get("approval.device_can_not_approve_approve"));

        // The person's kinds go on this one confirm, held to KIFF's preview before anything was asked.
        if (ConfirmRequest(kiff, kinds) is not var (path, body)) return new(w.Get("version.out_of_date_card"), ReadAgain: true);
        if (calls.Phone is { } phone) return await OnPhoneAsync(w, coach, card, calls, phone, path, body, kinds is not null,
            AskBody(grant, shownDigest, card.Draft, shownDraft, session, shownWords, can));
        (string Header, string Value) signature;
        try { signature = await calls.SignConfirm(path, body); }
        // Windows Hello closed: nothing approved, and the card says the request is kept, as Refuse and Your step do.
        catch (OperationCanceledException)
        {
            return calls.Current() ? new(w.Get("approval.cancelled_nothing_approved_request_kept")) : ApproveResult.Stopped;
        }
        catch (Exception e) when (e is PasskeyRefusedException or InvalidDataException or System.Runtime.InteropServices.COMException
            or System.Security.Cryptography.CryptographicException or InvalidOperationException or UnauthorizedAccessException)
        {
            return calls.Current() ? new(e is PasskeyRefusedException ? e.Message : calls.Why(e)) : ApproveResult.Stopped;
        }
        if (!calls.Current()) return ApproveResult.Stopped;
        // What came of it, as the report says it: never an answer, only what happened.
        string result = "confirmed";
        string? why = null;
        try
        {
            var (status, answer) = await calls.Confirm(path, body, signature);
            if (status is < 200 or > 299) (result, why) = ("failed", CoachStart.KiffRefused(w, status, answer));
        }
        catch (System.Net.Http.HttpRequestException) { (result, why) = ("failed", w.Get("error.offline")); }
        if (!calls.Current()) return ApproveResult.Stopped;
        return await ReportAsync(w, coach, card, tenant, session, ask, result, null, why, calls);
    }

    /// <summary>
    /// The Cards tafs cloud built from the agreed rules, in place of Coach's (<c>built_cards</c>), as the phones sign them: the ask
    /// read whole (<c>kiff.request.v1</c>, no message, KIFF's draft route); the card's own draft's agent, read from KIFF; the body
    /// as its canonical bytes, previewed by KIFF for this PC's session and held to that preview (<see cref="SignCheck.Draft"/>),
    /// a <c>replaces</c> naming the card's own draft at the version shown;
    /// KIFF's title and lines alone, on their own screen; on its Approve one Windows Hello, this PC's passkey asserting the
    /// request over exactly those bytes; then the bytes to KIFF, and the draft KIFF made reported. Cancel sends and reports nothing.
    /// </summary>
    static async Task<ApproveResult> BuiltCardsAsync(WordBook w, string coach, CoachCard card, string tenant, string? session, string? shownDraft, ApprovalAsk ask,
        ApproveCalls calls, BuiltCardsCalls built)
    {
        var notThis = new ApproveResult(w.Get("coach.ask_not_this_cards"));
        if (ask.Scheme != "kiff.request.v1" || ask.Message.Length != 0 || card.Draft is not { } draftId
            || ask.Request is not { Id: "draft", Method: "POST", Path: CoachStart.DraftPath } request) return notThis;
        // Whose Cards these are: the card's own draft's agent, from KIFF, never from tafs cloud's request.
        var read = await built.Draft(draftId);
        if (!calls.Current()) return ApproveResult.Stopped;
        if (read.Answer is not { } held) return new(w.Get("connect.approve_not_read", ("why", read.Why ?? "")));
        if (Lenient.Text(held, "agent_id") is not { } agent || agent.Trim().Length == 0) return notThis;
        if (SignCheck.Canonical(request.Body) is not { } bytes) return notThis;
        var previewed = await built.Preview(bytes);
        if (!calls.Current()) return ApproveResult.Stopped;
        if (previewed.Answer is not { } preview) return new(w.Get("connect.approve_not_read", ("why", previewed.Why ?? "")));
        // KIFF's own title heads them: with none, the screen would be headed in tafs cloud's words, so nothing is shown.
        // A replace names the card's own draft at the version this PC showed (shownDraft), or nothing is signed.
        if (SignCheck.Draft(bytes, preview, agent, draftId, shownDraft) is not { } shown || shown.CardTitle is not { } title || title.Trim().Length == 0) return notThis;
        bool approved;
        try { approved = await built.Show(title, shown.Cards); }
        catch (OperationCanceledException) { approved = false; }
        if (!calls.Current()) return ApproveResult.Stopped;
        if (!approved) return new(w.Get("common.not_done_unconfirmed"));
        (string Header, string Value) signature;
        try { signature = await built.Sign(request.Path, bytes); }
        catch (OperationCanceledException)
        {
            return calls.Current() ? new(w.Get("approval.cancelled_nothing_approved_request_kept")) : ApproveResult.Stopped;
        }
        catch (Exception e) when (e is PasskeyRefusedException or InvalidDataException or System.Runtime.InteropServices.COMException
            or System.Security.Cryptography.CryptographicException or InvalidOperationException or UnauthorizedAccessException)
        {
            return calls.Current() ? new(e is PasskeyRefusedException ? e.Message : calls.Why(e)) : ApproveResult.Stopped;
        }
        if (!calls.Current()) return ApproveResult.Stopped;
        string result = "confirmed";
        string? why = null, made = null;
        try
        {
            var (status, answer) = await built.Send(request.Path, bytes, signature);
            if (status is < 200 or > 299) (result, why) = ("failed", CoachStart.KiffRefused(w, status, answer));
            else
            {
                try { made = JsonDocument.Parse(answer).RootElement is { ValueKind: JsonValueKind.Object } o ? Lenient.Text(o, "id") : null; }
                catch (JsonException) { made = null; }
                // tafs cloud approves it only on KIFF's record of the draft KIFF named: none named, nothing to approve.
                if (made is not { Length: > 0 }) (result, why, made) = ("failed", w.Get("coach.no_draft_named"), null);
            }
        }
        catch (System.Net.Http.HttpRequestException) { (result, why) = ("failed", w.Get("error.offline")); }
        if (!calls.Current()) return ApproveResult.Stopped;
        return await ReportAsync(w, coach, card, tenant, session, ask, result, null, why, calls, made);
    }

    /// <summary>What came of the call, reported signed by the device key with a fresh read proof, and tafs cloud's note shown.</summary>
    static async Task<ApproveResult> ReportAsync(WordBook w, string coach, CoachCard card, string tenant, string? session, ApprovalAsk ask,
        string result, string? status, string? why, ApproveCalls calls, string? draft = null)
    {
        // A fresh read proof: planque takes each signed request once.
        var reportProof = await calls.Proof();
        if (!calls.Current()) return ApproveResult.Stopped;
        var reportPath = ReportPath(coach, card.Id, ask.Id);
        var report = ReportBody(result, status, why, session, draft);
        var signedAt = calls.SignedAt();
        string reportSignature;
        try { reportSignature = ReportSignature(signedAt, await calls.SignReport(ReportMessage(tenant, reportPath, report, signedAt))); }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or InvalidOperationException)
        {
            return calls.Current() ? new(w.Get("coach.answer_not_reached", ("why", calls.Why(e))), ReadAgain: true) : ApproveResult.Stopped;
        }
        if (!calls.Current()) return ApproveResult.Stopped;
        var reported = await calls.Report(reportPath, report, reportSignature, reportProof);
        if (!calls.Current()) return ApproveResult.Stopped;
        return Decided(w, reported) is { } outcome ? new(outcome.Note, ReadAgain: true) : NotReached(w, reported);
    }

    /// <summary>
    /// The Card signed on the phone, where this PC can't sign: KIFF's confirm of the draft, at the version shown, asked of it
    /// (KIFF's asks take it; the phone reads the draft itself and signs that version or nothing). Signed there, tafs cloud is
    /// told Approve was tapped again: it reads the Card in KIFF and answers Coach, so this PC never says it's approved. The
    /// phone confirms a draft as it stands, so a Card with the person's own kinds isn't asked.
    /// </summary>
    static async Task<ApproveResult> OnPhoneAsync(WordBook w, string coach, CoachCard card, ApproveCalls calls,
        Func<string, byte[], Task<PhoneAskEnd>> phone, string path, byte[] body, bool kinds, byte[] tapped)
    {
        if (kinds || Tafs.Core.Kiff.Ask.Of("POST", path, body) is null) return new(w.Get("approval.device_can_not_approve_approve"));
        var end = await phone(path, body);
        if (!calls.Current() || end == PhoneAskEnd.SignedOut) return ApproveResult.Stopped;
        // Declined, cancelled, refused or no answer: the ask's own line says which.
        if (end != PhoneAskEnd.Approved) return new(null);
        var proof = await calls.Proof();
        if (!calls.Current()) return ApproveResult.Stopped;
        var again = await calls.Ask(Path(coach, card.Id), tapped, proof);
        if (!calls.Current()) return ApproveResult.Stopped;
        return Decided(w, again) is { } decision ? new(decision.Note, ReadAgain: true) : NotReached(w, again);
    }

    static ApprovalDecision? Decided(WordBook w, CloudRead r) => r.Answer is { } json ? Read(json) : null;

    /// <summary>
    /// tafs cloud's answer didn't come, or can't be read: its refusal, else that the answer didn't reach Setup, and the thread
    /// is read again. A sign-in planque holds that isn't confirmed yet (<see cref="SignInNotConfirmed"/>) says tafs cloud's
    /// own line, as it is.
    /// </summary>
    static ApproveResult NotReached(WordBook w, CloudRead r) =>
        r.Code == SignInNotConfirmed && r.Why is { } line ? new(line, ReadAgain: true)
        : new(w.Get("coach.answer_not_reached", ("why", r.Answer is null ? r.Why ?? "" : w.Get("kiff.kiff_did_not_answer_expected"))), ReadAgain: true);
}

/// <summary>
/// What Approve sends, given by the app and faked in tests: planque's read proof (none when it can't be made), tafs cloud's
/// ask (path, body, proof), the passkey's header for KIFF's confirm (it throws <see cref="OperationCanceledException"/>
/// when Windows Hello is closed), the confirm (it throws <see cref="System.Net.Http.HttpRequestException"/> when not
/// reached), the device key's DER signature over the report's message, the report (path, body, its
/// <c>KIFF-Device-Signature</c>, proof), <see cref="SigningTime.Next"/>'s time, whether the session Approve began in is still
/// signed in, and an error's code in words.
/// </summary>
public sealed record ApproveCalls(
    Func<Task<string?>> Proof,
    Func<string, byte[], string?, Task<CloudRead>> Ask,
    Func<string, byte[], Task<(string Header, string Value)>> SignConfirm,
    Func<string, byte[], (string Header, string Value), Task<(int Status, string Body)>> Confirm,
    Func<byte[], Task<byte[]>> SignReport,
    Func<string, byte[], string, string?, Task<CloudRead>> Report,
    Func<string> SignedAt,
    Func<bool> Current,
    Func<Exception, string> Why,
    Func<ApprovalPlanque, byte[], Task<ConnectCame>>? Connect = null,
    BuiltCardsCalls? Built = null)
{
    /// <summary>The Card's confirm asked of the phone in place of this PC's signature: none where this PC signs.</summary>
    public Func<string, byte[], Task<PhoneAskEnd>>? Phone { get; init; }

    /// <summary>Approve on a PC that can't sign: it asks tafs cloud, then the phone, and has nothing here to sign or confirm with.</summary>
    public static ApproveCalls OnPhone(Func<Task<string?>> proof, Func<string, byte[], string?, Task<CloudRead>> ask, Func<bool> current,
        Func<Exception, string> why, Func<string, byte[], Task<PhoneAskEnd>> phone)
    {
        static InvalidOperationException Never() => new("this PC signs nothing here");
        return new(proof, ask, (_, _) => throw Never(), (_, _, _) => throw Never(), _ => throw Never(), (_, _, _, _) => throw Never(),
            () => throw Never(), current, why) { Phone = phone };
    }
}

/// <summary>
/// What the <c>built_cards</c> step sends, given by the app and faked in tests: KIFF's read of the card's own draft by its id, KIFF's
/// preview of the canonical bytes as this session, the screen with KIFF's title and Cards (true for its Approve; it may throw
/// <see cref="OperationCanceledException"/> when closed), the passkey's header over the request (it throws
/// <see cref="OperationCanceledException"/> when Windows Hello is closed), and the request to KIFF (it throws
/// <see cref="System.Net.Http.HttpRequestException"/> when not reached).
/// </summary>
public sealed record BuiltCardsCalls(
    Func<string, Task<CloudRead>> Draft,
    Func<byte[], Task<CloudRead>> Preview,
    Func<string, IReadOnlyList<CardWords>, Task<bool>> Show,
    Func<string, byte[], Task<(string Header, string Value)>> Sign,
    Func<string, byte[], (string Header, string Value), Task<(int Status, string Body)>> Send);

/// <summary>What came of connecting, as the report says it: <c>connected</c>, <c>listed</c>, <c>not_connected</c> with planque's
/// status, <c>sign_in_closed</c>, or <c>failed</c> with why.</summary>
public sealed record ConnectCame(string Result, string? Status = null, string? Why = null);

/// <summary>What Approve came to: the card's note (none to say nothing), and whether the thread is read again.</summary>
public sealed record ApproveResult(string? Note, bool ReadAgain = false, bool Stop = false)
{
    /// <summary>Another session began meanwhile: nothing more was sent, and nothing is shown.</summary>
    public static readonly ApproveResult Stopped = new(null, Stop: true);
}
