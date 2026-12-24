using System.Net.Http;
using System.Security.Cryptography;
using Tafs.Core.Kiff;
using Tafs.Core.Pairing;
using Tafs.Core.SignIn;

namespace Tafs.App;

/// <summary>
/// Continue on the welcome (K5, the iPad's <c>AppModel.signInInApp</c>, tafs-linux's <c>app_sign_in</c>): KIFF's sign-in in
/// the person's browser, the way back at <c>dev.kiff.tafs:/oauth</c> (Windows hands it to the running tafs, App's protocol
/// activation), then the token with the terms version the tick agreed to, kept as the device sign-in keeps a session.
/// One attempt at a time: a new Continue replaces the last one, whose link back is then never used. A code KIFF gave
/// before saying the terms changed is kept for 50 of its 60 seconds, so the new tick sends it again without opening
/// KIFF's page twice; past that, nothing is kept.
/// </summary>
static class AppSignInFlow
{
    /// <summary>How Continue ended: signed in (the session, kept), or why not.</summary>
    public sealed record Ended(SignedInSession? Session, AppSignIn.Outcome Outcome, string? Words);

    sealed record Waiting(AppSignIn.Attempt Attempt, string Terms, Action<Ended> Done, CancellationTokenSource Stopping);

    static Waiting? waiting;
    /// <summary>The latest attempt's stop, still its own once its link is back and nothing waits.</summary>
    static CancellationTokenSource stop = new();
    static AppSignIn.Kept? kept;

    /// <summary>
    /// Continue: opens KIFF's page in the browser for a fresh attempt, or, when KIFF just said the terms changed and its
    /// code is still good, sends that code again with the new version. <paramref name="done"/> hears once, on the
    /// window's thread.
    /// </summary>
    public static async Task BeginAsync(string language, string terms, Action<Ended> done)
    {
        Stop();
        var mine = stop = new CancellationTokenSource();
        if (AppSignIn.StillGood(kept, DateTimeOffset.UtcNow) && kept is { } k)
        {
            kept = null;
            if (await RedeemAsync(k.Attempt, k.Code, terms, mine) is { } again) done(again);
            return;
        }
        kept = null;
        var attempt = AppSignIn.Attempt.New();
        waiting = new Waiting(attempt, terms, done, mine);
        if (!await Windows.System.Launcher.LaunchUriAsync(attempt.AuthorizeLink(language)))
        {
            waiting = null;
            if (!mine.IsCancellationRequested) done(new Ended(null, AppSignIn.Outcome.Failed, null));
        }
    }

    /// <summary>
    /// Open the browser again: the same attempt's page, when the first open went where the person can't see it (a browser
    /// that asks which profile first, behind tafs). False with no attempt waiting, or when Windows couldn't open it.
    /// </summary>
    public static async Task<bool> OpenAgainAsync(string language) =>
        waiting is { } w && await Windows.System.Launcher.LaunchUriAsync(w.Attempt.AuthorizeLink(language));

    /// <summary>
    /// The tick taken back: the attempt stops wherever it is. Its link back is never used, a code on its way isn't sent, and a
    /// session KIFF hands over meanwhile is ended, never kept. A code kept because the terms changed stays, for the new tick.
    /// </summary>
    public static void Stop()
    {
        stop.Cancel();
        waiting = null;
    }

    /// <summary>The welcome is gone, or the person started over: the attempt stops, and no code is kept.</summary>
    public static void Forget()
    {
        Stop();
        kept = null;
    }

    /// <summary>Whether <paramref name="link"/> is the waiting attempt's way back (the same check <see cref="Link"/> makes), read without taking it.</summary>
    public static bool Takes(string link) => waiting is { } w && w.Attempt.Answer(link) is not null;

    /// <summary>
    /// A link Windows handed tafs. Only this attempt's is taken, once; any other is dropped, not even read as a refusal.
    /// </summary>
    public static async void Link(string link)
    {
        if (waiting is not { } w || w.Attempt.Answer(link) is not { } back) return;
        waiting = null;
        switch (back)
        {
            case AppSignIn.Back.Refused r:
                w.Done(new Ended(null, AppSignIn.BackRefused(r.Error), null));
                break;
            case AppSignIn.Back.Code c:
                if (await RedeemAsync(w.Attempt, c.Value, w.Terms, w.Stopping) is not { } ended) break;
                if (ended.Outcome == AppSignIn.Outcome.TermsChanged && ended.Session is null)
                    kept = new AppSignIn.Kept(w.Attempt, c.Value, DateTimeOffset.UtcNow);
                w.Done(ended);
                break;
        }
    }

    /// <summary>The person signed in with KIFF in the browser: the window opens tafs.</summary>
    public static event Action<SignedInSession>? SignedIn;

    /// <summary>The signed-out window's Continue ended in a session, kept on this PC.</summary>
    public static void Announce(SignedInSession session) => SignedIn?.Invoke(session);

    /// <summary>The code, with this attempt's verifier and the ticked terms, for a session kept on this PC; null when the person stopped it.</summary>
    static async Task<Ended?> RedeemAsync(AppSignIn.Attempt attempt, string code, string terms, CancellationTokenSource stopping)
    {
        try
        {
            byte[] devicePub;
            using (var key = TpmKey.OpenOrCreate()) devicePub = key.PublicKeyDer;
            var device = DeviceSignIn.StartBody(devicePub, approvalPub: null, PairingScreen.DeviceName(App.Words, PairingScreen.ThisComputer()));
            var traded = await AppSignIn.TradeAsync(
                () => KiffHttp.PostAsync(AppSignIn.TokenPath, attempt.TokenBody(code, terms, device), CancellationToken.None),
                // Kept across launches; a session it replaces is signed out.
                s => App.Sessions.KeepAsync(KeptSession.Of(DeviceSignIn.Api, s.AccessToken, s.Tenant, s.Subject, null,
                    s.Mode, s.ExpiresIn, DateTimeOffset.UtcNow, TpmKey.DeviceKeyName)),
                s => EndAsync(s.AccessToken), () => stopping.IsCancellationRequested);
            return traded.Stopped ? null : new Ended(traded.Session, traded.Outcome, traded.Words);
        }
        catch (Exception e) when (e is HttpRequestException or CryptographicException or IOException or UnauthorizedAccessException)
        {
            return stopping.IsCancellationRequested ? null : new Ended(null, AppSignIn.Outcome.Failed, null);
        }
    }

    /// <summary>A session that landed after the person stopped: ended at KIFF, and forgotten here when it was already kept.</summary>
    public static async Task EndAsync(string accessToken)
    {
        if (App.Sessions.Kept()?.AccessToken == accessToken) { await App.Sessions.SignOutAsync(SessionEnd.Refused); return; }
        try { await KiffHttp.PostAsync(KeptSessions.LogoutPath, "{}"u8.ToArray(), bearer: accessToken); }
        catch (HttpRequestException) { } // offline: it ends with its 90 days, or from Devices on the phone
    }

    /// <summary>The terms version in force, read as the welcome shows its tick; null when KIFF couldn't be read.</summary>
    public static async Task<string?> TermsAsync()
    {
        try
        {
            var (status, body) = await KiffHttp.PublicGetAsync(AppSignIn.TermsPath);
            return AppSignIn.ReadTerms(status, body);
        }
        catch (HttpRequestException) { return null; }
    }
}
