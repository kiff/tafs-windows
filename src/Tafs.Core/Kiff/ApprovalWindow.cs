using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Taf;

namespace Tafs.Core.Kiff;

/// <summary>
/// An approval window as KIFF keeps it (KIFF's desktop client contract, §3): its id, when it ends, whether it's open, the key
/// that signs inside it (<c>device</c>), and KIFF's line for the next tap.
/// </summary>
public sealed record OpenWindow(string Id, DateTimeOffset? Expires, bool Open, string? Key, string? Words);

/// <summary>What planque's approve answered: its status, the vendor's sign-in page, or the code that confirms a sign-in it holds.</summary>
public sealed record PlanqueApproved(string Status, Uri? SignIn, string? ConfirmCode);

/// <summary>
/// The approval window a computer's own passkey opens (KIFF's desktop client contract §2.6 and §3): one
/// Windows Hello opens it (<c>POST /v1/me/window</c>, approved by this PC's passkey's assertion over exactly that request);
/// inside it, for a few minutes, this session's TPM key signs planque's <c>approve</c> and <c>confirm</c> as taps
/// (<c>planque.request.v2</c>, with the window's id), with no prompt. KIFF's own approval routes never take a window's tap: a
/// Card's confirm still asks Windows Hello each time.
/// </summary>
public static class ApprovalWindow
{
    /// <summary><c>POST</c> opens one; <c>GET</c> reads the open one.</summary>
    public const string Path = "/v1/me/window";

    /// <summary><c>POST</c>, device-signed: closed, when the screen locks or on sign-out.</summary>
    public static string ClosePath(string id) => Path + "/" + CloudRead.PathPart(id) + "/close";

    /// <summary>
    /// <c>POST</c>, device-signed, empty body: the person is using tafs, so KIFF slides the window 5 minutes from now (it ends
    /// after 5 minutes with no use, with no other cap). An ended window, or another session's, answers 409 and stays ended.
    /// </summary>
    public static string RenewPath(string id) => Path + "/" + CloudRead.PathPart(id) + "/renew";

    /// <summary>How often, at most, a renewal is sent while the person uses tafs: KIFF writes a slide at most once in it.</summary>
    public static readonly TimeSpan RenewEvery = TimeSpan.FromSeconds(30);

    /// <summary>Whether a use at <paramref name="now"/> renews the window: it's usable, and the last renewal was at least <see cref="RenewEvery"/> ago.</summary>
    public static bool RenewDue(OpenWindow? w, DateTimeOffset? lastSent, DateTimeOffset now) =>
        w is { Open: true, Key: "device" } && (w.Expires is not { } end || end > now) && (lastSent is not { } last || now - last >= RenewEvery);

    /// <summary>
    /// <c>KIFF-Device-Signature</c> for a renewal or a close (<see cref="RenewPath"/>, <see cref="ClosePath"/>): this session's key
    /// over <c>kiff.request.v1</c> for <c>POST</c> on that path with an empty body.
    /// </summary>
    public static async Task<string> SignedAsync(IKiffSigner key, string tenant, string path, string signedAt, CancellationToken cancel = default) =>
        KiffSigning.SignatureHeaderV1(signedAt, await key.SignDerAsync(KiffSigning.RequestV1(tenant, "POST", path, [], signedAt), cancel));

    /// <summary>
    /// The opening's body: <c>{"message": "kiff.window.v1", "expires", "nonce"}</c>, ending at most 5 minutes from now (KIFF caps
    /// it there), with a fresh nonce of 32 base64url characters. Nothing more: unknown fields are refused.
    /// </summary>
    public static byte[] OpenBody(DateTimeOffset now, string? nonce = null) =>
        Encoding.UTF8.GetBytes(new JsonObject
        {
            ["message"] = "kiff.window.v1",
            ["expires"] = KiffSigning.Time(now + Length),
            ["nonce"] = nonce ?? KiffSigning.Base64Url(RandomNumberGenerator.GetBytes(24)),
        }.ToJsonString());

    /// <summary>How long a window this PC opens lasts: KIFF's cap, counted from when its body is made.</summary>
    public static readonly TimeSpan Length = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Whether a Windows Hello touch came too late for the body it signed. A passkey signs the exact body, so <c>expires</c> is
    /// set before Hello opens (the phones set it after the touch, which a passkey can't). A touch with less than a minute of that
    /// window left sends nothing: KIFF would refuse an <c>expires</c> already past, and a window that ends as the step starts
    /// is no window. The card stays, to approve again, with "That took too long. Try again." (<c>settings.devices.passkey_too_slow</c>).
    /// </summary>
    public static bool TouchTooLate(DateTimeOffset made, DateTimeOffset touched) => TouchTooLate(touched - made);

    /// <summary>
    /// The same check on the time Windows Hello took, as a <see cref="System.Diagnostics.Stopwatch"/> started when the body
    /// was made counts it: it holds even when the PC's clock is set back while Hello is up.
    /// </summary>
    public static bool TouchTooLate(TimeSpan waited) => waited >= Length - TimeSpan.FromMinutes(1);

    /// <summary>The words when <see cref="TouchTooLate(DateTimeOffset, DateTimeOffset)"/>: the card stays, to approve again.</summary>
    public const string TooLateKey = "settings.devices.passkey_too_slow";

    /// <summary>KIFF's <c>{"window": {…}}</c>: the window, or none (<c>null</c>, ended, or one it can't read).</summary>
    public static OpenWindow? Read(JsonElement a)
    {
        if (a.ValueKind != JsonValueKind.Object || Lenient.Field(a, "window") is not { ValueKind: JsonValueKind.Object } w) return null;
        if (Lenient.Text(w, "id") is not { } id || !IsId(id)) return null;
        return new(id, Lenient.At(w, "expires"), Lenient.Bool(w, "open"), Lenient.Text(w, "key"), Lenient.Text(w, "words"));
    }

    /// <summary>A window id: <c>win_</c> and 26 characters from <c>a-z2-7</c>.</summary>
    public static bool IsId(string id) =>
        id.Length == 30 && id.StartsWith("win_", StringComparison.Ordinal) && id[4..].All(c => c is >= 'a' and <= 'z' or >= '2' and <= '7');

    /// <summary>Whether a window read can be signed in now: open, a device key's, and not past its end (with 10 s to spare).</summary>
    public static bool Usable(OpenWindow? w, DateTimeOffset now) =>
        w is { Open: true, Key: "device" } && (w.Expires is not { } end || end > now.AddSeconds(10));

    /// <summary>KIFF's code when a tap's window has ended: open another, then the same call again.</summary>
    public const string Ended = "window_required";

    /// <summary>planque's <c>device.MessageWindow</c>: <see cref="PlanqueProof.Message"/>'s lines under <c>planque.request.v2</c>, the window's id last.</summary>
    public static byte[] PlanqueMessage(Uri api, string tenant, string method, string uri, byte[] body, string signedAt, string window) =>
        KiffSigning.Message("planque.request.v2", api.AbsoluteUri.TrimEnd('/'), tenant, method, uri, KiffSigning.Sha256Hex(body), signedAt, window);

    /// <summary>
    /// <c>Planque-Device-Signature</c> for a tap inside the window, as the iPad's <c>PlanqueClient.send</c> with its <c>window</c>:
    /// <c>t=…,v2=…,w=…,d=…</c>, the device key's signature over <see cref="PlanqueMessage"/> for exactly this request.
    /// </summary>
    public static async Task<string> PlanqueTapAsync(string tenant, string device, string window, IKiffSigner key, string signedAt,
        string method, string uri, byte[] body, CancellationToken cancel = default)
    {
        var signature = await key.SignDerAsync(PlanqueMessage(PlanqueProof.Api, tenant, method, uri, body, signedAt, window), cancel);
        return $"t={signedAt},v2={Convert.ToBase64String(signature)},w={window},d={device}";
    }

    /// <summary>planque's approve of a grant: <c>POST /v1/accounts/{tenant}/grants/{id}/approve</c>.</summary>
    public static string ApprovePath(string tenant, string grant) => PlanqueProof.GrantsPath(tenant) + "/" + CloudRead.PathPart(grant) + "/approve";

    /// <summary>
    /// Sign in again as a new sign-in, for a grant planque marks <c>reconnect: fresh</c> (the iPad's <c>connectFresh</c>):
    /// <c>…/grants/{id}/connect-fresh</c>, with the same body as approve.
    /// </summary>
    public static string ConnectFreshPath(string tenant, string grant) => PlanqueProof.GrantsPath(tenant) + "/" + CloudRead.PathPart(grant) + "/connect-fresh";

    /// <summary>
    /// The yes over the account a new sign-in landed on (<see cref="FreshLanded"/>), once planque holds that sign-in for it:
    /// <c>…/grants/{id}/connect-landed</c>, with an approve's body that carries <c>landed_sha256</c>.
    /// </summary>
    public static string ConnectLandedPath(string tenant, string grant) => PlanqueProof.GrantsPath(tenant) + "/" + CloudRead.PathPart(grant) + "/connect-landed";

    /// <summary>planque's confirm of a vendor sign-in with the code it handed back: <c>…/grants/{id}/confirm</c>.</summary>
    public static string ConfirmPath(string tenant, string grant) => PlanqueProof.GrantsPath(tenant) + "/" + CloudRead.PathPart(grant) + "/confirm";

    /// <summary>
    /// A sign-in that gives nothing by itself (<see cref="PlanqueGrant.SignInTap"/>), opened by the person's own session with no
    /// signature: <c>…/grants/{id}/sign-in/open</c>, with the same body and answer as approve.
    /// </summary>
    public static string SignInOpenPath(string tenant, string grant) => PlanqueProof.GrantsPath(tenant) + "/" + CloudRead.PathPart(grant) + "/sign-in/open";

    /// <summary>Its confirm, by the same session: <c>…/grants/{id}/sign-in/confirm</c>, with the same body and answer as confirm.</summary>
    public static string SignInConfirmPath(string tenant, string grant) => PlanqueProof.GrantsPath(tenant) + "/" + CloudRead.PathPart(grant) + "/sign-in/confirm";

    /// <summary>planque's code for a sign-in that a tap doesn't open: nothing changed there, and it's signed as before.</summary>
    public const string NeedsSignature = "signature_required";

    /// <summary>
    /// The approve body, as the iPad's <c>PlanqueClient.ApproveBody</c>: the grant's digest as shown, and, for a grant with a
    /// profile, the digests of that profile and of KIFF's words for it, and the words' language when KIFF's answer had one.
    /// Signed, so the signature covers them.
    /// </summary>
    public static byte[] ApproveBody(string digest, string? profileSha256 = null, string? wordsSha256 = null, string? wordsLang = null, string? withSha256 = null,
        string? landedSha256 = null)
    {
        var o = new JsonObject { ["digest"] = digest };
        // A new sign-in's yes, over the list of what it brings back that the person read (<see cref="FreshSignIn"/>): on connect-fresh
        // alone, since planque refuses it on any other approve.
        if (withSha256 is not null) o["with_sha256"] = withSha256;
        // The yes over the account it landed on, its mode and that list (<see cref="FreshLanded"/>): on connect-landed alone, since
        // KIFF takes each route's own hash and no other.
        if (landedSha256 is not null) o["landed_sha256"] = landedSha256;
        if (profileSha256 is not null && wordsSha256 is not null)
        {
            var kiff = new JsonObject { ["profile_sha256"] = profileSha256, ["words_sha256"] = wordsSha256 };
            // The words' language as KIFF's answer gave it; English words carry none, and none is signed.
            if (wordsLang is not null) kiff["words_lang"] = wordsLang;
            o["kiff_profile"] = kiff;
        }
        return Encoding.UTF8.GetBytes(o.ToJsonString());
    }

    /// <summary>
    /// The confirm body: <c>{"confirm": "&lt;code&gt;"}</c>, and, for a sign-in that came back through planque's picker page,
    /// <c>picked</c>: exactly the ids of the files picked for it (<see cref="PlanqueGrant.PickedForSignIn"/>), each once. planque
    /// connects only with exactly those; with none, the body is as it always was.
    /// </summary>
    public static byte[] ConfirmBody(string code, IReadOnlyList<string>? picked = null)
    {
        var o = new JsonObject { ["confirm"] = code };
        if (picked is { Count: > 0 }) o["picked"] = new JsonArray(picked.Select(id => (JsonNode?)JsonValue.Create(id)).ToArray());
        return Encoding.UTF8.GetBytes(o.ToJsonString());
    }

    /// <summary>Asks planque for its picker page, to change a connected grant's files: <c>…/grants/{id}/picking</c>, with <see cref="PickingBody"/>.</summary>
    public static string PickingPath(string tenant, string grant) => PlanqueProof.GrantsPath(tenant) + "/" + CloudRead.PathPart(grant) + "/picking";

    public static byte[] PickingBody => "{}"u8.ToArray();

    /// <summary>Signs exactly the files a change picked, which then replace the grant's: <c>…/grants/{id}/picked</c>.</summary>
    public static string PickedPath(string tenant, string grant) => PlanqueProof.GrantsPath(tenant) + "/" + CloudRead.PathPart(grant) + "/picked";

    public static byte[] PickedBody(IReadOnlyList<string> picked) =>
        Encoding.UTF8.GetBytes(new JsonObject { ["picked"] = new JsonArray(picked.Select(id => (JsonNode?)JsonValue.Create(id)).ToArray()) }.ToJsonString());

    /// <summary>
    /// The page planque's <c>picking</c> answer hands back (<c>pick_url</c>), opened only when it's planque's own picker: its
    /// scheme, host and port, the path <c>/oauth/pick</c>, no query and no user. Its one-use key is in the fragment, so it's never
    /// logged. None for any other link.
    /// </summary>
    public static Uri? PickLink(JsonElement answer)
    {
        if (Lenient.Text(answer, "pick_url") is not { } url || !Uri.TryCreate(url, UriKind.Absolute, out var link)) return null;
        var own = PlanqueProof.Api;
        return link.Scheme == own.Scheme && link.Host == own.Host && link.Port == own.Port && link.AbsolutePath == "/oauth/pick"
            && link.Query.Length == 0 && link.UserInfo.Length == 0 ? link : null;
    }

    /// <summary>
    /// planque's answer to an approve, as the iPad's <c>PlanqueClient.Approved</c>: its status (required), the vendor's sign-in
    /// page to open (https only), and, with <c>signed_in</c> and no page, the one-use code that confirms the sign-in planque
    /// already holds. None for an answer that isn't one.
    /// </summary>
    public static PlanqueApproved? Approved(JsonElement a)
    {
        if (a.ValueKind != JsonValueKind.Object || Lenient.Text(a, "status") is not { } status) return null;
        var signIn = Lenient.Text(a, "sign_in_url") is { } s && Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps ? u : null;
        return new(status, signIn, Lenient.Text(a, "confirm"));
    }
}
