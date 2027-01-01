using System.Text.Json;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Connections;

/// <summary>
/// The calls connecting an app makes, given by the app: planque's grants read as this device; KIFF's approval window read, and
/// opened by this PC's passkey (one Windows Hello; closed, it throws <see cref="OperationCanceledException"/>); a tap inside it
/// to planque (a path and body, signed <c>v2</c> with the window's id); the vendor's sign-in opened in the browser, waiting for
/// planque's <c>tafs:</c> return with its one-use code (none when it didn't come); and whether the session is still the one.
/// </summary>
/// <param name="TapKey">A tap carrying a vendor key in planque's own header (<see cref="KeySheet.KeyHeader"/>), never in what's signed.</param>
public sealed record ConnectCalls(Func<Task<IReadOnlyList<PlanqueGrant>?>> Grants, Func<Task<OpenWindow?>> ReadWindow,
    Func<Task<(OpenWindow? Window, string? Why)>> OpenWindow, Func<string, string, byte[], Task<(int Status, string Body)>> Tap,
    Func<Uri, string, Task<string?>> SignIn, Func<bool> Current, Func<Exception, string> Why,
    Func<string, string, byte[], string, Task<(int Status, string Body)>>? TapKey = null)
{
    /// <summary>
    /// For an app that reaches only the files the owner picks: a Windows Hello whose prompt is these words, naming exactly the
    /// files signed (<c>connect.picked.sign</c>). True once it's passed; closed, or none given, nothing is signed or sent.
    /// </summary>
    public Func<string, Task<bool>>? SignPicked { get; init; }

    /// <summary>
    /// A <c>DELETE</c> inside the window (a window id and a path, no body), signed <c>v2</c> with the window's id as <see cref="Tap"/>
    /// is: the account erase, a routine call once planque requires a window of computers. None given, no windowed delete is made.
    /// </summary>
    public Func<string, string, Task<(int Status, string Body)>>? TapDelete { get; init; }

    /// <summary>
    /// A path and body to planque with the person's own session and nothing else: the two steps of a sign-in that gives nothing by
    /// itself (<see cref="PlanqueGrant.SignInTap"/>). None given, it's signed as any other.
    /// </summary>
    public Func<string, byte[], Task<(int Status, string Body)>>? SessionTap { get; init; }

    /// <summary>
    /// One grant read alone (<c>GET …/grants/{id}</c>) with the person's own session, its digest checked as the list's are: what a
    /// new sign-in brings back (<see cref="PlanqueGrant.FreshMoves"/>) is served only there. Null when it can't be read.
    /// </summary>
    public Func<string, Task<PlanqueGrant?>>? GrantAlone { get; init; }

    /// <summary>
    /// The person reads what a new sign-in brings back (<see cref="FreshSignIn"/>) before anything is signed: true to sign in again
    /// over exactly that list, false for Not now.
    /// </summary>
    public Func<IReadOnlyList<FreshMove>, Task<bool>>? AskFresh { get; init; }
    /// <summary>
    /// The person reads the account a new sign-in landed on, its mode and what goes back to work on it (<see cref="FreshLanded"/>),
    /// once planque holds that sign-in for their yes, with the app's name: true to give it. None, or false, and nothing moves.
    /// </summary>
    public Func<FreshLanded, string, Task<bool>>? AskLanded { get; init; }

    /// <summary>
    /// This PC set up with planque, before its key signs anything there: none once it is, else why not. A sign-in by the person's
    /// session needs none, so it's asked only where one is signed after all.
    /// </summary>
    public Func<Task<string?>>? Ready { get; init; }
}

/// <summary>
/// What approving a connection came to: connected (or planque holding the sign-in, <c>listed</c>), the grant that changed since
/// it was shown (to read again, nothing approved), or why not; <paramref name="NotApprovable"/> for a grant in a state no
/// approval moves. All empty: Windows Hello closed, or the sign-in left, nothing said.
/// </summary>
/// <param name="Untried">Nothing was approved or asked of the vendor yet: what stopped it is this PC's to say, and the person may try again.</param>
public sealed record ConnectResult(bool Connected, PlanqueGrant? Changed = null, string? Why = null, bool NotApprovable = false, bool Untried = false);

/// <summary>
/// Approving a connection on this PC (P9), as the iPad's <c>connect(grantID:shown:)</c> for a grant not yet connected: the grant
/// read as it is now and approved only as shown (its digest, and KIFF's words for exactly its profile); one Windows Hello opens
/// KIFF's approval window with this PC's passkey; inside it, planque's <c>approve</c> as a tap; then the vendor's own sign-in
/// in the browser, and planque's <c>confirm</c> with the code it brought back, as a tap again. Connected only once planque says
/// so. A window that ended meanwhile is opened once more. Sign in again on a connection is the same approval (<c>again</c>),
/// for a grant its vendor signed out or a connected one, and planque's <c>connect-fresh</c> where it asks for a new sign-in.
/// Where planque says that signing in gives nothing yet (<see cref="PlanqueGrant.SignInTap"/>), the same two steps go with the
/// person's session: no window and no Windows Hello, on a PC that signs and on one that can't. The tools still wait for their yes.
/// </summary>
public static class ConnectFlow
{
    /// <summary>The states an approval moves: a grant planque failed or disconnected isn't approved again.</summary>
    public static bool Approvable(PlanqueGrant g) => g.Status is "pending" or "approved" or "signed_in" or "needs_reconnect";

    public static async Task<ConnectResult> ApproveAsync(WordBook w, string tenant, string grantId, string? shownDigest, ProfileWords? shownWords,
        ConnectCalls calls, bool again = false, bool fresh = false)
    {
        var none = new ConnectResult(false);
        var grants = await calls.Grants();
        if (!calls.Current()) return none;
        if (grants is null) return new(false, Why: w.Get("connect.approve_not_read", ("why", w.Get("kiff.kiff_did_not_answer_expected"))), Untried: true);
        if (grants.FirstOrDefault(g => g.Id == grantId) is not { } grant) return new(false, Why: w.Get("connect.no_such_connection"), Untried: true);
        string Vendor() => grant.VendorName ?? grant.Request.Server;
        // Sign in again (again) also takes a connected grant, signed in again in place: planque keeps the sign-in in use until
        // this PC confirms the new one, as the iPad's connect(again:).
        if (!Approvable(grant) && !(again && grant.Connected))
        {
            var status = grant.Status.Replace('_', ' ');
            return new(false, Why: grant.Said ?? w.Get("connect.connection_is", ("status", status)), NotApprovable: true);
        }
        if (!grant.DigestMatches) return new(false, Why: w.Get("error.request_mismatch"));
        // What the person read is what's approved: changed since, it's shown again.
        if (grant.Digest != shownDigest) return new(false, Changed: grant);
        // A connection with a profile is approved only with KIFF's words for exactly it shown.
        if (grant.Profile is { } profile && shownWords?.For(profile) != true) return new(false, Why: w.Get("connect.profile_words_unread"), Untried: true);

        var body = ApprovalWindow.ApproveBody(grant.Digest, shownWords?.ProfileSha256, shownWords?.WordsSha256, shownWords?.Lang);
        // Signing in gives nothing by itself here, and planque says so: the person's own session opens it, with no window and no
        // Windows Hello. planque asking for the signature after all changed nothing there, and it's signed below.
        if (grant.SignInTap && calls.SessionTap is { } session
            && await StepsAsync(session, ApprovalWindow.SignInOpenPath(tenant, grant.Id), ApprovalWindow.SignInConfirmPath(tenant, grant.Id), tap: true) is { } byTap)
            return byTap;
        if (!calls.Current()) return none;
        var notReady = calls.Ready is { } ready ? await ready() : null;
        if (!calls.Current()) return none;
        if (notReady is not null) return new(false, Why: notReady, Untried: true);

        // A connection planque can't sign in again on its old account starts a new sign-in instead (connect-fresh), as the iPad's;
        // so does a taf's own Connect again that tafs cloud says is fresh (fresh || grant.reconnectsFresh).
        var freshly = grant.ReconnectsFresh || (again && fresh);
        var approveBody = body;
        if (freshly)
        {
            // What it brings back, read alone and read by the person before anything is signed, as Android's freshYes, on every way
            // in, since each comes here: a list never read, or that can't be read, stops it, nothing sent; read with none served (a
            // planque from before the list) goes on with no hash.
            if (calls.GrantAlone is not { } alone)
                return new(false, Why: w.Get("connect.approve_not_read", ("why", w.Get("kiff.kiff_did_not_answer_expected"))), Untried: true);
            PlanqueGrant? read;
            try { read = await alone(grant.Id); }
            catch (HttpRequestException) { read = null; }
            if (!calls.Current()) return none;
            // A list served is read whole and holds one at least: its smallest holds the connection signed out itself. One that
            // can't be read whole, or an empty one, is stopped as an unread grant is; only a list not served at all goes on as before.
            if (read is not { DigestMatches: true } || read.Id != grant.Id || read.FreshMovesServed && read.FreshMoves is not { Count: > 0 })
                return new(false, Why: w.Get("connect.approve_not_read", ("why", w.Get("kiff.kiff_did_not_answer_expected"))), Untried: true);
            if (read.FreshMoves is { Count: > 0 } moves)
            {
                if (calls.AskFresh is not { } ask || !await ask(moves) || !calls.Current()) return none;
                approveBody = ApprovalWindow.ApproveBody(grant.Digest, shownWords?.ProfileSha256, shownWords?.WordsSha256, shownWords?.Lang, FreshSignIn.Sha256(moves));
            }
        }
        OpenWindow? window;
        try { window = await WindowAsync(calls, fresh: false); }
        catch (OperationCanceledException) { return none; }
        catch (WindowRefused refused) { return calls.Current() ? new(false, Why: refused.Message, Untried: true) : none; }
        if (!calls.Current() || window is null) return none;
        var approvePath = freshly ? ApprovalWindow.ConnectFreshPath(tenant, grant.Id) : ApprovalWindow.ApprovePath(tenant, grant.Id);
        return await StepsAsync(async (path, sent) =>
        {
            var (status, answer, opened) = await TapAsync(calls, window, path, sent);
            window = opened ?? window;
            return (status, answer);
        }, approvePath, ApprovalWindow.ConfirmPath(tenant, grant.Id), tap: false, approveBody) ?? none;

        // The two steps and the vendor's page between them, the same whoever sends them. None: planque asks a tap for a signature.
        // The first step's body is the approval's (opened), a new sign-in's with the hash of the list its person read.
        async Task<ConnectResult?> StepsAsync(Func<string, byte[], Task<(int Status, string Body)>> send, string openPath, string confirmPath, bool tap, byte[]? opened = null)
        {
            try
            {
                var approved = await send(openPath, opened ?? body);
                if (!calls.Current()) return none;
                if (tap && NeedsSignature(approved)) return null;
                if (approved.Status is < 200 or > 299) return Failed(w, Vendor(), Refusal(w, approved.Status, approved.Body));
                if (Read(approved.Body) is not { } answer) return Failed(w, Vendor(), w.Get("kiff.kiff_did_not_answer_expected"));

                // planque already holds the sign-in: approving connected it, with no second sign-in.
                if (answer.SignIn is null && answer.Status is "connected" or "listed") return new(true);
                // The vendor's own page, in the browser; planque sends it back to tafs with a one-use code. Or planque holds a fresh
                // sign-in already and gave the code itself.
                string? code = answer.SignIn is { } page ? await calls.SignIn(page, grant.Id) : answer.Status == "signed_in" ? answer.ConfirmCode : null;
                if (!calls.Current()) return none;
                if (code is null) return answer.SignIn is not null ? none : new(false, Why: w.Get("coach.not_connected", ("vendor", Vendor())));
                // A sign-in that came back through planque's picker page signs exactly the files picked for it, named.
                var (go, picked) = await PickedForConfirmAsync(w, grant.Id, calls);
                if (!calls.Current() || !go) return none;

                var confirmed = await send(confirmPath, ApprovalWindow.ConfirmBody(code, picked));
                if (!calls.Current()) return none;
                if (tap && NeedsSignature(confirmed)) return null;
                // A new sign-in whose account the app didn't name moves nothing at its confirm: said in its own words.
                if (confirmed.Status is < 200 or > 299)
                    return LandedWords(w, Vendor(), confirmed.Body) is { } unnamed ? new(false, Why: unnamed) : Failed(w, Vendor(), Refusal(w, confirmed.Status, confirmed.Body));

                // A new sign-in that planque holds after the vendor's page, for its person's yes over the account it landed on
                // (FreshLanded): read alone, drawn, and its yes signed in the same window over the hash this PC works out from what it
                // drew. Nothing moves without it, and a hold that names no account, or whose hash isn't the one drawn, moves nothing.
                // Only a new sign-in, signed in KIFF's window (a session's tap is never one).
                if (!tap && (grant.ReconnectsFresh || (again && fresh)) && await LandedAsync() is { } landedCame) return landedCame;
            }
            catch (OperationCanceledException) { return none; }
            catch (WindowRefused refused) { return calls.Current() ? new(false, Why: refused.Message) : none; }
            catch (HttpRequestException) { return calls.Current() ? Failed(w, Vendor(), w.Get("error.offline")) : none; }

            // Connected only once planque says so.
            var after = await calls.Grants();
            if (!calls.Current()) return none;
            return after?.FirstOrDefault(g => g.Id == grant.Id) is { Connected: true } or { Listed: true }
                ? new(true) : new(false, Why: w.Get("coach.not_connected", ("vendor", Vendor())));

            // planque's hold over the account a new sign-in landed on: none where it holds none (a planque from before it, or its
            // switch off), so the confirm's answer stands as before; else what came of the person's yes over it.
            async Task<ConnectResult?> LandedAsync()
            {
                if (calls.GrantAlone is not { } alone) return null;
                PlanqueGrant? held;
                try { held = await alone(grant.Id); }
                catch (HttpRequestException) { held = null; }
                if (!calls.Current()) return none;
                if (held is not { FreshLandedServed: true } || held.Id != grant.Id) return null;
                // An account the app didn't name can't be bound by a yes; one whose hash isn't the one drawn here, or a grant read
                // that doesn't match, is read again before any yes.
                if (held.FreshLanded is { VendorAccount: null or "" }) return new(false, Why: w.Get("connect.landed_unnamed", ("app", Vendor())));
                if (!held.DigestMatches || held.FreshLanded is not { CanBeGiven: true } landed) return new(false, Why: w.Get("connect.landed_changed"));
                if (calls.AskLanded is not { } ask || !await ask(landed, Vendor()) || !calls.Current()) return none;
                var yes = await send(ApprovalWindow.ConnectLandedPath(tenant, grant.Id),
                    ApprovalWindow.ApproveBody(grant.Digest, shownWords?.ProfileSha256, shownWords?.WordsSha256, shownWords?.Lang, landedSha256: landed.DrawnSha256));
                if (!calls.Current()) return none;
                if (yes.Status is >= 200 and <= 299) return null;
                return new(false, Why: LandedWords(w, Vendor(), yes.Body) ?? w.Get("connect.could_not_connected", ("vendor", Vendor()), ("why", Refusal(w, yes.Status, yes.Body))));
            }
        }
    }

    static bool NeedsSignature((int Status, string Body) answer) => answer.Status == 409 && Code(answer.Body) == ApprovalWindow.NeedsSignature;

    /// <summary>
    /// The connect step tafs cloud asked for on Coach's approval card, as the iPad's <c>makeAskedCall</c> and <c>connectedAfter</c>:
    /// planque's approve with the body tafs cloud built, sent as it is, as a tap in KIFF's window (opened with Windows Hello when
    /// none is); then the vendor's sign-in and planque's confirm, or the code planque gave. What came of it, as the report says it.
    /// Windows Hello closed throws <see cref="OperationCanceledException"/>: nothing approved.
    /// </summary>
    /// <param name="body">The approve body this PC rebuilt from what the card showed (<see cref="Tafs.Core.Coach.CoachApproval.ApproveBodyShown"/>).</param>
    public static async Task<Tafs.Core.Coach.ConnectCame> AskedAsync(WordBook w, string tenant, Tafs.Core.Coach.ApprovalPlanque p, byte[] body, ConnectCalls calls)
    {
        OpenWindow? window;
        try { window = await WindowAsync(calls, fresh: false); }
        catch (WindowRefused refused) { return new("failed", Why: refused.Message); }
        if (window is null) throw new OperationCanceledException();
        return (await AskedStepsAsync(w, p, body, calls, async (path, sent) =>
        {
            var (status, answer, opened) = await TapAsync(calls, window, path, sent);
            window = opened ?? window;
            return (status, answer);
        }, ApprovalWindow.ApprovePath(tenant, p.Grant), ApprovalWindow.ConfirmPath(tenant, p.Grant), tap: false))!;
    }

    /// <summary>
    /// The same step where tafs cloud and planque both say that it's a sign-in that gives nothing by itself: the person's own session
    /// sends the two steps (<see cref="ConnectCalls.SessionTap"/>), with no window and no Windows Hello. None where planque asks for
    /// a signature after all, or this session can't: nothing changed there, and the card goes on as for any other connection.
    /// </summary>
    public static Task<Tafs.Core.Coach.ConnectCame?> AskedByTapAsync(WordBook w, string tenant, Tafs.Core.Coach.ApprovalPlanque p, byte[] body, ConnectCalls calls) =>
        calls.SessionTap is { } session
            ? AskedStepsAsync(w, p, body, calls, session, ApprovalWindow.SignInOpenPath(tenant, p.Grant), ApprovalWindow.SignInConfirmPath(tenant, p.Grant), tap: true)
            : Task.FromResult<Tafs.Core.Coach.ConnectCame?>(null);

    /// <summary>planque's two steps for Coach's approval card and the vendor's page between them, the same whoever sends them.</summary>
    static async Task<Tafs.Core.Coach.ConnectCame?> AskedStepsAsync(WordBook w, Tafs.Core.Coach.ApprovalPlanque p, byte[] body, ConnectCalls calls,
        Func<string, byte[], Task<(int Status, string Body)>> send, string openPath, string confirmPath, bool tap)
    {
        try
        {
            var approved = await send(openPath, body);
            if (tap && NeedsSignature(approved)) return null;
            if (approved.Status is < 200 or > 299) return new("failed", Why: Refusal(w, approved.Status, approved.Body));
            if (Read(approved.Body) is not { } answer) return new("failed", Why: w.Get("kiff.kiff_did_not_answer_expected"));
            string? code;
            if (answer.SignIn is { } page)
            {
                code = await calls.SignIn(page, p.Grant);
                if (code is null) return new("sign_in_closed");
            }
            else if (answer.Status == "signed_in" && answer.ConfirmCode is { } given) code = given;
            // planque already holds the sign-in: approving connected it, with no second sign-in.
            else return answer.Status is "connected" or "listed" ? new(answer.Status) : new("not_connected", answer.Status);
            // The files picked for this sign-in, named and signed; refused, nothing is confirmed, as Windows Hello closed.
            var (go, picked) = await PickedForConfirmAsync(w, p.Grant, calls);
            if (!go) throw new OperationCanceledException();
            var confirmed = await send(confirmPath, ApprovalWindow.ConfirmBody(code, picked));
            if (tap && NeedsSignature(confirmed)) return null;
            if (confirmed.Status is < 200 or > 299) return new("failed", Why: Refusal(w, confirmed.Status, confirmed.Body));
            var status = Status(confirmed.Body);
            return status is "connected" or "listed" ? new(answer.SignIn is null && status == "listed" ? "listed" : "connected")
                : answer.SignIn is null ? new("not_connected", status)
                : new("failed", Why: w.Get("connect.sign_came_back_connection", ("status", status ?? "")));
        }
        catch (WindowRefused refused) { return new("failed", Why: refused.Message); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return new("failed", Why: w.Get("error.offline")); }
    }

    /// <summary>
    /// Before a confirm, as the iPhone's <c>confirmSignIn</c>: the grant read again, and the files picked for this sign-in
    /// (<see cref="PlanqueGrant.PickedForSignIn"/>), if any, signed under a Windows Hello whose prompt names them; then their ids
    /// go with the confirm, exactly those. For any other app there are none, and the confirm is as it always was. Refused, or
    /// no Windows Hello to ask, it doesn't go.
    /// </summary>
    static async Task<(bool Go, IReadOnlyList<string>? Picked)> PickedForConfirmAsync(WordBook w, string grantId, ConnectCalls calls)
    {
        var grants = await calls.Grants();
        if (grants?.FirstOrDefault(g => g.Id == grantId) is not { PickedForSignIn: { } files } grant) return (true, null);
        if (calls.SignPicked is not { } sign) return (false, null);
        var words = w.Get("connect.picked.sign", ("app", grant.Vendor), ("files", PlanqueGrant.ShownTitles(files)));
        return await sign(words) ? (true, files.Select(f => f.Id).ToList()) : (false, null);
    }

    /// <summary>
    /// Changes which files a connection that reaches only picked files can act on, as the iPhone's <c>changePicked</c>: KIFF's
    /// window opened with Windows Hello; planque's <c>picking</c> as a tap, which answers its picker page; the page opened only
    /// if it's planque's own (<see cref="ApprovalWindow.PickLink"/>), never logged; once the owner says they're done there
    /// (<paramref name="pick"/> true), the grant read again, and the files picked signed under a Windows Hello that names them,
    /// then sent (<c>picked</c>), which replace the grant's. Until then the old files stay. What didn't go through, or none:
    /// done, or left with nothing said (a Windows Hello closed, the page left).
    /// </summary>
    public static async Task<string?> ChangePickedAsync(WordBook w, string tenant, string grantId, ConnectCalls calls, Func<Uri, Task<bool>> pick)
    {
        var grants = await calls.Grants();
        if (!calls.Current() || grants?.FirstOrDefault(g => g.Id == grantId) is not { PicksFiles: true, Connected: true }) return null;
        var ask = w.Get("connect.picked.change");
        string DidntGo(string why) => w.Get("common.didnt_go_through", ("what", ask), ("why", why));
        OpenWindow? window;
        try { window = await WindowAsync(calls, fresh: false); }
        catch (OperationCanceledException) { return null; }
        catch (WindowRefused refused) { return calls.Current() ? DidntGo(refused.Message) : null; }
        if (!calls.Current() || window is null) return null;

        (int Status, string Body, OpenWindow? Window) asked;
        try { asked = await TapAsync(calls, window, ApprovalWindow.PickingPath(tenant, grantId), ApprovalWindow.PickingBody); }
        catch (OperationCanceledException) { return null; }
        catch (WindowRefused refused) { return calls.Current() ? DidntGo(refused.Message) : null; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return calls.Current() ? DidntGo(w.Get("error.offline")) : null; }
        if (!calls.Current()) return null;
        if (asked.Status is < 200 or > 299) return DidntGo(Refusal(w, asked.Status, asked.Body));
        Uri? link;
        try
        {
            using var doc = JsonDocument.Parse(asked.Body);
            link = ApprovalWindow.PickLink(doc.RootElement);
        }
        catch (JsonException) { link = null; }
        if (link is null) return w.Get("connect.picked.not_opened");
        if (!await pick(link) || !calls.Current()) return null;

        var after = await calls.Grants();
        if (!calls.Current()) return null;
        if (after?.FirstOrDefault(g => g.Id == grantId) is not { PickedForChange: { } files } grant) return w.Get("connect.picked.nothing_picked");
        var words = w.Get("connect.picked.sign", ("app", grant.Vendor), ("files", PlanqueGrant.ShownTitles(files)));
        if (calls.SignPicked is not { } sign || !await sign(words) || !calls.Current()) return null;
        (int Status, string Body, OpenWindow? Window) set;
        try { set = await TapAsync(calls, asked.Window ?? window, ApprovalWindow.PickedPath(tenant, grantId), ApprovalWindow.PickedBody(files.Select(f => f.Id).ToList())); }
        catch (OperationCanceledException) { return null; }
        catch (WindowRefused refused) { return calls.Current() ? DidntGo(refused.Message) : null; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return calls.Current() ? DidntGo(w.Get("error.offline")) : null; }
        if (!calls.Current()) return null;
        return set.Status is < 200 or > 299 ? w.Get("common.didnt_go_through", ("what", words), ("why", Refusal(w, set.Status, set.Body))) : null;
    }

    static string? Status(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? Lenient.Text(doc.RootElement, "status") : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// Gives a key-based grant its key (P9), as the iPad's <c>giveKey(grantID:shown:key:)</c>: the grant read again and given its
    /// key only as shown (its digest, KIFF's words for exactly its profile), in KIFF's window opened with Windows Hello; planque's
    /// <c>…/key</c> as a tap over <see cref="KeySheet.KeyBody"/> (the key's SHA-256, never the key), the key itself only in
    /// planque's header. Connected only once planque says so. Windows Hello closed, nothing said.
    /// </summary>
    public static async Task<ConnectResult> GiveKeyAsync(WordBook w, string tenant, string grantId, string? shownDigest, ProfileWords? shownWords,
        string key, ConnectCalls calls)
    {
        var none = new ConnectResult(false);
        if (KeySheet.Taken(key) is not { } given || calls.TapKey is not { } tapKey) return none;
        var grants = await calls.Grants();
        if (!calls.Current()) return none;
        if (grants?.FirstOrDefault(g => g.Id == grantId) is not { } grant)
            return new(false, Why: grants is null ? w.Get("connect.approve_not_read", ("why", w.Get("kiff.kiff_did_not_answer_expected"))) : w.Get("connect.no_such_connection"));
        if (!grant.DigestMatches) return new(false, Why: w.Get("error.request_mismatch"));
        if (grant.Digest != shownDigest) return new(false, Changed: grant);
        if (grant.Profile is { } profile && shownWords?.For(profile) != true) return new(false, Why: w.Get("connect.profile_words_unread"));

        OpenWindow? window;
        try { window = await WindowAsync(calls, fresh: false); }
        catch (OperationCanceledException) { return none; }
        catch (WindowRefused refused) { return calls.Current() ? new(false, Why: refused.Message) : none; }
        if (!calls.Current() || window is null) return none;
        var body = KeySheet.KeyBody(grant.Digest, given, shownWords?.ProfileSha256, shownWords?.WordsSha256, shownWords?.Lang);
        var path = KeySheet.KeyPath(tenant, grant.Id);
        (int Status, string Body) answer;
        try
        {
            answer = await tapKey(window.Id, path, body, given);
            // The window ended meanwhile: opened again with Windows Hello, once.
            if (answer.Status == 403 && Code(answer.Body) == ApprovalWindow.Ended && calls.Current())
            {
                if (await WindowAsync(calls, fresh: true) is not { } again) return none;
                answer = await tapKey(again.Id, path, body, given);
            }
        }
        catch (OperationCanceledException) { return none; }
        catch (WindowRefused refused) { return calls.Current() ? new(false, Why: refused.Message) : none; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return calls.Current() ? new(false, Why: w.Get("connect.key_not_given", ("why", w.Get("error.offline")))) : none;
        }
        if (!calls.Current()) return none;
        if (answer.Status is < 200 or > 299) return new(false, Why: w.Get("connect.key_not_given", ("why", Refusal(w, answer.Status, answer.Body))));
        var after = await calls.Grants();
        if (!calls.Current()) return none;
        return after?.FirstOrDefault(g => g.Id == grant.Id) is { Connected: true } or { Listed: true }
            ? new(true) : new(false, Why: w.Get("coach.not_connected", ("vendor", grant.Vendor)));
    }

    static ConnectResult Failed(WordBook w, string vendor, string why) => new(false, Why: w.Get("connect.could_not_connected", ("vendor", vendor), ("why", why)));

    /// <summary>KIFF or planque refused opening a window: its words, said in place of a connection.</summary>
    internal sealed class WindowRefused(string why) : Exception(why);

    /// <summary>The window open now, else one opened with Windows Hello; <paramref name="fresh"/> opens a new one whatever is read.</summary>
    internal static async Task<OpenWindow?> WindowAsync(ConnectCalls calls, bool fresh)
    {
        if (!fresh && await calls.ReadWindow() is { } open && ApprovalWindow.Usable(open, DateTimeOffset.UtcNow)) return open;
        if (!calls.Current()) return null;
        var (window, why) = await calls.OpenWindow();
        if (window is null && why is not null) throw new WindowRefused(why);
        return window;
    }

    /// <summary>
    /// A routine planque call this PC makes on its own (enrolment, a site's sign-in), signed inside KIFF's approval window as a
    /// computer's must be once planque requires a window of computers: the open window used, else one opened with Windows
    /// Hello; one that ended meanwhile is opened again, once. Hello closed, or the session gone, throws
    /// <see cref="OperationCanceledException"/>: nothing was sent. KIFF refusing to open the window answers 403 with its words
    /// (<c>{"words": …}</c>, as <see cref="CloudRead.Refused"/> reads them), and nothing was sent to planque.
    /// </summary>
    public static async Task<(int Status, string Body)> WindowedAsync(ConnectCalls calls, string path, byte[] body)
    {
        try
        {
            var window = await WindowAsync(calls, fresh: false) ?? throw new OperationCanceledException();
            var (status, answer, _) = await TapAsync(calls, window, path, body);
            return (status, answer);
        }
        catch (WindowRefused refused) { return (403, JsonSerializer.Serialize(new { words = refused.Message })); }
    }

    /// <summary>A tap inside the window; one that ended meanwhile (<c>window_required</c>) is opened again with Windows Hello, once.</summary>
    internal static Task<(int Status, string Body, OpenWindow? Window)> TapAsync(ConnectCalls calls, OpenWindow window, string path, byte[] body) =>
        TapWithAsync(calls, window, id => calls.Tap(id, path, body));

    /// <summary>
    /// The account erase's <c>DELETE</c> on planque, signed inside KIFF's approval window as a computer's must be once planque
    /// requires a window of computers: the open window used, else one opened with Windows Hello; one that ended meanwhile is
    /// opened again, once. Hello closed, the session gone, or no windowed delete to make throws
    /// <see cref="OperationCanceledException"/>: nothing was sent. KIFF refusing to open the window answers 403 with its words.
    /// </summary>
    public static async Task<(int Status, string Body)> WindowedDeleteAsync(ConnectCalls calls, string path)
    {
        var (send, refused) = await OpenDeleteAsync(calls, path);
        if (send is null) return (403, JsonSerializer.Serialize(new { words = refused }));
        var (status, body, again) = await send();
        return again is null ? (status, body) : (403, JsonSerializer.Serialize(new { words = again }));
    }

    /// <summary>
    /// The window planque's erase is signed in, opened before anything is erased anywhere: the open one, else one Windows Hello.
    /// <c>Send</c> then makes the erase in it, opened again once if it ended meanwhile; KIFF refusing to open it again answers
    /// 403 with its words as <c>Refused</c>, and nothing was sent. Hello closed, the session gone, or no windowed delete to make
    /// throws <see cref="OperationCanceledException"/>: nothing was sent. KIFF refusing to open the window answers its words,
    /// with no <c>Send</c>.
    /// </summary>
    public static async Task<(Func<Task<(int Status, string Body, string? Refused)>>? Send, string? Refused)> OpenDeleteAsync(ConnectCalls calls, string path)
    {
        if (calls.TapDelete is not { } delete) throw new OperationCanceledException();
        OpenWindow window;
        try { window = await WindowAsync(calls, fresh: false) ?? throw new OperationCanceledException(); }
        catch (WindowRefused refused) { return (null, refused.Message); }
        return (async () =>
        {
            try
            {
                var (status, answer, _) = await TapWithAsync(calls, window, id => delete(id, path));
                return (status, answer, (string?)null);
            }
            catch (WindowRefused refused) { return (403, "", refused.Message); }
        }, null);
    }

    static async Task<(int Status, string Body, OpenWindow? Window)> TapWithAsync(ConnectCalls calls, OpenWindow window,
        Func<string, Task<(int Status, string Body)>> tap)
    {
        var (status, answer) = await tap(window.Id);
        if (status != 403 || Code(answer) != ApprovalWindow.Ended || !calls.Current()) return (status, answer, null);
        var again = await WindowAsync(calls, fresh: true);
        if (again is null) throw new OperationCanceledException();
        var (status2, answer2) = await tap(again.Id);
        return (status2, answer2, again);
    }

    static PlanqueApproved? Read(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return ApprovalWindow.Approved(doc.RootElement);
        }
        catch (JsonException) { return null; }
    }

    static string? Code(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? Lenient.Text(doc.RootElement, "code") ?? Lenient.Text(doc.RootElement, "error") : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>planque's refusal for the person: its words, else a plain line (<see cref="KiffErrors"/>).</summary>
    static string Refusal(WordBook w, int status, string body) => KiffErrors.Words(w, status, body);

    /// <summary>
    /// planque's answer that a held new sign-in moved nothing (<see cref="FreshLanded"/>), in the shared words for each way: an
    /// account the app didn't name, one that changed since it was read, a hold that ran out. None for any other answer.
    /// </summary>
    static string? LandedWords(WordBook w, string vendor, string body) => Code(body) switch
    {
        "fresh_landed_unnamed" => w.Get("connect.landed_unnamed", ("app", vendor)),
        "fresh_landed_changed" => w.Get("connect.landed_changed"),
        "fresh_landed_expired" => w.Get("connect.landed_expired"),
        _ => null,
    };
}
