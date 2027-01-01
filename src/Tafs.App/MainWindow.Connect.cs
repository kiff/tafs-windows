using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Approvals;
using Tafs.Core.Connections;
using Tafs.Core.Home;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// Connecting an app from Connect apps on this PC (P9): for whoever manages a taf, on a PC that approves with its own passkey.
/// tafs cloud starts the connection; planque's grant is read with KIFF's words for its profile; one Windows Hello opens KIFF's
/// approval window; inside it this session's TPM key signs planque's approve and confirm as taps; the vendor's
/// sign-in opens in the browser and comes back through <c>tafs:</c>.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>How long the vendor's sign-in may take in the browser before the sheet stops waiting: planque's own 15 minutes.</summary>
    static readonly TimeSpan SignInWait = TimeSpan.FromMinutes(15);

    /// <summary>
    /// None for anyone who can't connect here: no session, no passkey of this PC's, or no taf this person manages. Signing one in
    /// <paramref name="again"/> names its connection and no taf, so only a PC that can't approve has none.
    /// </summary>
    ConnectAppsConnecting? ConnectingFor(bool again = false)
    {
        if (App.Sessions.Kept() is not { } session || session.PasskeyId is not { } passkeyId || !HaltResume.MayResume(session)) return null;
        var tafs = (home?.Tafs ?? []).Where(t => !t.Revoked && t.Agent is { } agent && manage?.GetValueOrDefault(agent) == true).Select(t => (t.Id, t.Name)).ToList();
        if (tafs.Count == 0 && !again) return null;
        var w = App.Words;
        var bearer = session.AccessToken;
        var reading = sessions;
        var kiff = Tafs.Core.SignIn.DeviceSignIn.Api;
        bool Current() => reading == sessions;

        async Task<((string Grant, bool NeedsKey)?, string?)> Start(ConnectApp app, string taf, string? login)
        {
            // As the iPad's: planque set up by this session first.
            if (await PlanqueFirstAsync(session) is { } notReady) return (null, notReady);
            // A fresh signed grants read: planque takes each once. With it, tafs cloud decides the taf needs the app.
            string? proof;
            try { proof = await SetupProofAsync(session); }
            catch (System.Security.Cryptography.CryptographicException) { proof = null; }
            CloudRead answer;
            try
            {
                var (status, body) = await KiffHttp.PostAsync(new Uri(HomeList.Api, ConnectAppsScreen.StartPath(app.Entry)), ConnectAppsScreen.StartBody(taf, login),
                    bearer, w.Language, signature: proof is null ? null : ("Planque-Device-Signature", proof));
                answer = Answered(w, status, body);
            }
            catch (System.Net.Http.HttpRequestException) { answer = CloudRead.Unreached(w); }
            if (!Current()) return (null, null);
            if (answer.Answer is { } a && ConnectAppsScreen.Started(a) is { } started) return (started, null);
            // This taf doesn't use the app: tafs cloud's words, which send the person to Coach. Nothing started.
            if (answer.Code == "not_needed" && answer.Words is { } words) return (null, words);
            // A login it couldn't take, which has no words of its own: the app's line for it.
            if (answer.Code == "login_invalid") return (null, w.Get("connect.login_invalid"));
            return (null, w.Get("connect.could_not_connected", ("vendor", app.DisplayName), ("why", answer.Why ?? w.Get("kiff.kiff_did_not_answer_expected"))));
        }

        async Task<(PlanqueGrant?, ProfileWords?, string?)> Read(string grantId)
        {
            var grants = await GrantsAsync(session);
            if (grants?.FirstOrDefault(g => g.Id == grantId) is not { } grant)
                return (null, null, grants is null ? w.Get("connect.approve_not_read", ("why", w.Get("error.offline"))) : w.Get("connect.no_such_connection"));
            if (grant.Profile is null) return (grant, null, null);
            var (words, why) = await ProfileWordsAsync(session, grant);
            return (grant, words, why);
        }

        var calls = ConnectCallsFor(session, passkeyId);

        async Task<KeySheet?> Sheet(string grantId)
        {
            // tafs cloud's words for a key's sheet, read with this PC's signed grants read, as Connect apps is.
            string? proof;
            try { proof = await SetupProofAsync(session); }
            catch (System.Security.Cryptography.CryptographicException) { proof = null; }
            var read = await ReadAsync(new Uri(HomeList.Api, KeySheet.Path(grantId)), bearer, proof);
            return read.Answer is { } a ? KeySheet.Read(a) : null;
        }

        return new ConnectAppsConnecting(tafs, Start, Read,
            (grantId, digest, words, again, fresh) => ConnectFlow.ApproveAsync(w, session.Tenant, grantId, digest, words, calls, again, fresh),
            Sheet, (grantId, digest, words, key) => ConnectFlow.GiveKeyAsync(w, session.Tenant, grantId, digest, words, key, calls),
            (grantId, pick) => ConnectFlow.ChangePickedAsync(w, session.Tenant, grantId, calls, pick));
    }

    /// <summary>
    /// A sign-in card's button on this PC, as the iPad's <c>signInAgain</c>: planque set up by this session first, then the same
    /// approval as Connect apps' (<see cref="ConnectFlow.ApproveAsync"/>), over the grant and KIFF's words the card drew. A sign-in
    /// by a tap sets nothing up, and one that planque wants signed after all does, before it's signed (<see cref="ConnectCalls.Ready"/>).
    /// </summary>
    async Task<(string? Answer, string? Note)> SignInCardAsync(KeptSession session, Tafs.Core.Coach.CoachCard card, PlanqueGrant shown, ProfileWords? shownWords)
    {
        var w = App.Words;
        // Windows Hello names the act as the card does: "Sign in at Gmail".
        using var named = HelloAct.Naming(Tafs.Core.Coach.SignInCard.Title(w, card, shown));
        return Tafs.Core.Coach.SignInCard.Came(w,
            await ConnectFlow.ApproveAsync(w, session.Tenant, shown.Id, shown.Digest, shownWords, ConnectCallsFor(session, session.PasskeyId, page => CoachMode.SignInOpened(card.Id, page)) with
            {
                // Not set up, or its Windows Hello closed: nothing was tried at the vendor's, so the card says it and Coach isn't told.
                Ready = session.PasskeyId is null ? null : () => PlanqueFirstAsync(session),
            }));
    }

    /// <summary>
    /// "Sign in to Gmail" on Coach's approval card (<see cref="Tafs.Core.Coach.ApprovalCard.SignsInHere"/>), on any PC: tafs cloud's
    /// checks with planque's read proof, planque's two steps as this session, and the report, which nobody signs since nothing was.
    /// </summary>
    async Task<Tafs.Core.Coach.ApproveResult> SignInByTapAsync(KeptSession session, Tafs.Core.Coach.CoachCard card, string? conversation, PlanqueGrant shown)
    {
        if (CoachMode.CoachId is not { } coach) return new(null);
        var w = App.Words;
        var gen = sessions;
        var calls = Tafs.Core.Coach.ApproveCalls.OnTap(
            async () => { try { return await SetupProofAsync(session); } catch (System.Security.Cryptography.CryptographicException) { return null; } },
            (path, body, proof) => ApprovalTappedAsync(session.AccessToken, path, body, proof), () => gen == sessions, SessionStore.Why,
            (planque, body) => ConnectFlow.AskedByTapAsync(w, session.Tenant, planque, body,
                ConnectCallsFor(session, session.PasskeyId, page => CoachMode.SignInOpened(card.Id, page))));
        // For files picked on the way, whose Windows Hello names them.
        using var named = HelloAct.Naming(card.Title is { Length: > 0 } title ? title : w.Get("coach.approval.title"));
        return await Tafs.Core.Coach.CoachApproval.ApproveAsync(w, coach, card, session.Tenant, conversation, shown.Digest, null, calls);
    }

    /// <summary>KIFF's words for exactly a grant's profile, read with the session and checked before they're shown; or why not.</summary>
    static async Task<(ProfileWords? Words, string? Why)> ProfileWordsAsync(KeptSession session, PlanqueGrant grant)
    {
        var w = App.Words;
        if (grant.Profile is not { } profile) return (null, null);
        try
        {
            // Asked in the app's language when KIFF writes it; a 400 to that is asked again in English, drawn and signed as English.
            var lang = ProfileWords.AskedLang(w.Language);
            var (status, body) = await KiffHttp.PostAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, ProfileWords.PathFor(lang)), ProfileWords.Body(profile),
                session.AccessToken, w.Language);
            if (ProfileWords.AskAgainInEnglish(status, lang))
                (status, body) = await KiffHttp.PostAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, ProfileWords.PathFor(null)), ProfileWords.Body(profile),
                    session.AccessToken, w.Language);
            if (status is < 200 or > 299) return (null, w.Get("connect.kiff_words_connection_could_not"));
            return ProfileWords.Checked(w, System.Text.Encoding.UTF8.GetBytes(body), profile);
        }
        catch (System.Net.Http.HttpRequestException) { return (null, w.Get("connect.kiff_words_connection_could_not")); }
    }

    /// <summary>
    /// A new sign-in that brings back more than the connection tapped, before anything is signed, as Android's FreshSignInSheet:
    /// each connection planque would move with it, by its taf's name in planque's order, and that the account signed in to can't
    /// be compared with the one before. Sign in again goes on, over exactly this list; Not now ends it, nothing sent.
    /// </summary>
    async Task<bool> AskFreshAsync(IReadOnlyList<FreshMove> moves)
    {
        if (Content?.XamlRoot is not { } root) return false;
        var w = App.Words;
        var lines = new StackPanel { Spacing = 6 };
        lines.Children.Add(new TextBlock { Text = w.Get("connect.fresh_brings_back"), TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap });
        foreach (var m in moves)
            lines.Children.Add(new TextBlock
            {
                Text = "• " + (m.Taf.Length > 0 ? m.Taf : w.Get("connect.fresh_no_taf")),
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
            });
        lines.Children.Add(new TextBlock { Text = w.Get("connect.fresh_not_compared"), FontSize = 13, TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap });
        var ask = new ContentDialog
        {
            XamlRoot = root, Title = w.Get("connect.sign_in_again"), Content = lines,
            PrimaryButtonText = w.Get("connect.sign_in_again"), CloseButtonText = w.Get("common.not_now"),
            DefaultButton = ContentDialogButton.Close,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(ask, "connect.fresh");
        try { return await ask.ShowAsync() == ContentDialogResult.Primary; }
        catch (System.Runtime.InteropServices.COMException) { return false; }
    }

    /// <summary>
    /// The account a new sign-in landed on, once planque holds that sign-in for this yes (<see cref="FreshLanded"/>): the account
    /// signed in to, whether it's live, a test one, or couldn't be read (an app without modes says nothing), and each connection that
    /// goes back to work on it, by its taf's name. Yes, use this account signs the hash of exactly what's drawn; Not this account
    /// ends it, nothing moved.
    /// </summary>
    async Task<bool> AskLandedAsync(FreshLanded landed, string app)
    {
        if (Content?.XamlRoot is not { } root) return false;
        var w = App.Words;
        var lines = new StackPanel { Spacing = 6 };
        var account = landed.AccountName is { Length: > 0 } name ? name : landed.VendorAccount ?? "";
        lines.Children.Add(new TextBlock { Text = w.Get("connect.landed_signed_in_as", ("app", app), ("account", account)), TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap });
        if (landed.Mode is "live" or "test" or "unread")
        {
            var mode = new TextBlock { Text = w.Get("connect.landed_mode_" + landed.Mode), FontSize = 13, TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(mode, "connect.landed.mode");
            lines.Children.Add(mode);
        }
        if (landed.List.Count > 0)
        {
            lines.Children.Add(new TextBlock { Text = w.Get("connect.landed_brings_back"), TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap });
            foreach (var m in landed.List)
                lines.Children.Add(new TextBlock
                {
                    Text = "• " + (m.Taf.Length > 0 ? m.Taf : w.Get("connect.fresh_no_taf")),
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
                });
        }
        var ask = new ContentDialog
        {
            XamlRoot = root, Title = w.Get("connect.sign_in_again"), Content = lines,
            PrimaryButtonText = w.Get("connect.landed_yes"), CloseButtonText = w.Get("connect.landed_not_this"),
            DefaultButton = ContentDialogButton.Close,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(ask, "connect.landed");
        try { return await ask.ShowAsync() == ContentDialogResult.Primary; }
        catch (System.Runtime.InteropServices.COMException) { return false; }
    }

    /// <summary>
    /// The calls connecting an app makes as this session (<see cref="ConnectCalls"/>), for Connect apps and Coach's approval card
    /// alike: planque's grants, KIFF's window read and opened by this PC's passkey, planque's taps signed by the TPM key in it, and
    /// the vendor's sign-in in the browser, back through <c>tafs:</c>. A PC with no passkey opens no window, and says where it's
    /// approved instead; a sign-in by a tap needs none.
    /// </summary>
    /// <param name="opened">The vendor's page is open in the browser, for a card that can say so and end the wait.</param>
    ConnectCalls ConnectCallsFor(KeptSession session, string? passkeyId, Action<VendorSignIn>? opened = null)
    {
        var w = App.Words;
        var bearer = session.AccessToken;
        var reading = sessions;
        var kiff = Tafs.Core.SignIn.DeviceSignIn.Api;
        bool Current() => reading == sessions;

        async Task<string?> Device()
        {
            if (deviceId is { } known) return known;
            var devices = await KiffReadAsync(bearer, PlanqueProof.DevicesPath);
            var device = devices.Answer is { } answer ? PlanqueProof.ThisDevice(answer) : null;
            if (Current()) deviceId = device;
            return device;
        }

        return new ConnectCalls(
            () => GrantsAsync(session),
            async () => KeepWindow(session, reading, (await KiffReadAsync(bearer, ApprovalWindow.Path)).Answer is { } a ? ApprovalWindow.Read(a) : null),
            async () =>
            {
                if (passkeyId is null) return (null, w.Get("approval.device_can_not_approve_approve"));
                // One Windows Hello: this PC's own passkey approves opening the window, over exactly this request.
                var made = DateTimeOffset.UtcNow;
                // Hello's time, counted apart from the clock, which can be set back while it's up.
                var waited = System.Diagnostics.Stopwatch.StartNew();
                var body = ApprovalWindow.OpenBody(made);
                string header;
                try
                {
                    var passkey = new PasskeyApprover(new NamedHello(), KiffSigning.FromBase64Url(passkeyId), Features.WindowsPasskeyApprovals);
                    header = await passkey.ApproveAsync(session.Tenant, "POST", ApprovalWindow.Path, body, SigningTime.Next(made));
                }
                catch (Exception e) when (e is PasskeyRefusedException or InvalidDataException or FormatException or System.Runtime.InteropServices.COMException
                    or System.Security.Cryptography.CryptographicException or InvalidOperationException or UnauthorizedAccessException)
                {
                    return (null, e is PasskeyRefusedException ? e.Message : SessionStore.Why(e));
                }
                // A touch that came too late for the body it signed sends nothing, and the card stays to approve again.
                if (ApprovalWindow.TouchTooLate(waited.Elapsed) || ApprovalWindow.TouchTooLate(made, DateTimeOffset.UtcNow))
                    return (null, w.Get(ApprovalWindow.TooLateKey));
                try
                {
                    var (status, answer) = await KiffHttp.PostAsync(new Uri(kiff, ApprovalWindow.Path), body, bearer, w.Language, signature: (PasskeyApprover.HeaderName, header));
                    var read = CloudRead.KiffAnswered(w, status, answer);
                    return read.Answer is { } a && KeepWindow(session, reading, ApprovalWindow.Read(a)) is { } window ? (window, null)
                        : (null, read.Why ?? Tafs.Core.Kiff.KiffErrors.Words(w, status));
                }
                catch (System.Net.Http.HttpRequestException) { return (null, w.Get("error.offline")); }
            },
            async (window, path, body) =>
            {
                if (await Device() is not { } device) return (0, "{}");
                using var key = TpmKey.Open(session.KeyName);
                var header = await ApprovalWindow.PlanqueTapAsync(session.Tenant, device, window, key, SigningTime.Next(DateTimeOffset.UtcNow), "POST", path, body);
                return await KiffHttp.PlanquePostAsync(new Uri(PlanqueProof.Api, path), body, header, w.Language);
            },
            async (page, grant) =>
            {
                // The vendor's own page in the browser; planque sends it back to tafs with the one-use code for this grant.
                var waits = new VendorSignIn(page, grant);
                void Returned(PlanqueSignedIn signedIn)
                {
                    if (signedIn.Tenant == session.Tenant) waits.Came(signedIn.Grant, signedIn.Code);
                }
                App.SignedInReturned += Returned;
                try
                {
                    if (!await Windows.System.Launcher.LaunchUriAsync(page)) return null;
                    opened?.Invoke(waits);
                    return await waits.CodeAsync(SignInWait);
                }
                finally { App.SignedInReturned -= Returned; }
            },
            Current, SessionStore.Why,
            async (window, path, body, vendorKey) =>
            {
                if (await Device() is not { } device) return (0, "{}");
                using var key = TpmKey.Open(session.KeyName);
                var header = await ApprovalWindow.PlanqueTapAsync(session.Tenant, device, window, key, SigningTime.Next(DateTimeOffset.UtcNow), "POST", path, body);
                return await KiffHttp.PlanquePostAsync(new Uri(PlanqueProof.Api, path), body, header, w.Language, vendorKey: vendorKey);
            })
        {
            // An app that reaches only the files the owner picks: a Windows Hello whose prompt names exactly the files signed.
            SignPicked = async words => await ConfirmStepAsync(words) == Tafs.Core.NeedsYou.StepConfirmed.Yes,
            // A sign-in that gives nothing yet: the person's own session, to planque's two steps for it and nowhere else.
            SessionTap = (path, body) => KiffHttp.PlanqueSignInAsync(new Uri(PlanqueProof.Api, path), body, bearer, w.Language),
            // A new sign-in's grant read alone, as the list is read: what it brings back is served only there.
            GrantAlone = async grant =>
            {
                if (await SetupProofAsync(session) is not { } proof) return null;
                var (status, body) = await KiffHttp.PlanqueGetAsync(new Uri(PlanqueProof.Api, PlanqueGrants.AlonePath(session.Tenant, grant)), proof, w.Language);
                return status is >= 200 and <= 299 ? PlanqueGrants.ReadAlone(System.Text.Encoding.UTF8.GetBytes(body), grant) : null;
            },
            AskFresh = AskFreshAsync,
            AskLanded = AskLandedAsync,
            // The account erase, inside the window as every routine planque call of a computer's.
            TapDelete = async (window, path) =>
            {
                if (await Device() is not { } device) return (0, "{}");
                using var key = TpmKey.Open(session.KeyName);
                var header = await ApprovalWindow.PlanqueTapAsync(session.Tenant, device, window, key, SigningTime.Next(DateTimeOffset.UtcNow), "DELETE", path, []);
                return await KiffHttp.PlanqueDeleteAsync(new Uri(PlanqueProof.Api, path), header, w.Language);
            },
        };
    }
}
