using Tafs.Core.Home;
using Tafs.Core.Kiff;
using Tafs.Core.SignIn;

namespace Tafs.App;

/// <summary>
/// Sign in again on a cloud browser connection, as the iPad's <c>openSiteSignIn</c> and <c>closeSiteSignIn</c>: planque's live
/// view, asked for fresh as this device, over the whole window. Closing it reads Home and Connect apps again; nothing is sent
/// to planque.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The live view shown now; one at a time.</summary>
    SiteSignInSheet? siteSignIn;

    /// <summary>
    /// Asks planque for a view of the grant's sign-in and shows it. Why it couldn't, in the person's words, also kept for
    /// Needs you by <paramref name="key"/>; none when it opened, or when this PC can't ask (a sample, or planque not set up).
    /// </summary>
    async Task<string?> OpenSiteSignInAsync(string grant, string key)
    {
        if (sample || App.Sessions.Kept() is not { } session) return null;
        var w = App.Words;
        signInNeedProblem.Remove(key);
        // planque doesn't know this PC yet: it can't ask for the view, and says how to set it up.
        if (!planqueReady) return w.Get("connect.start_connected_tools_first", ("device", w.Get("device.windows")));
        var reading = sessions;
        string? why;
        SiteSignInView? view = null;
        try
        {
            var answer = await PlanqueDevicePostAsync(session, SiteSignIn.Path(session.Tenant, grant), SiteSignIn.Body);
            if (answer is not { } said) why = w.Get("error.no_device_name");
            else (view, why) = SiteSignIn.Read(w, said.Status, said.Body);
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            why = w.Get("error.offline");
        }
        // Windows Hello closed: nothing was sent, and nothing is said.
        catch (OperationCanceledException) { return null; }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or System.Runtime.InteropServices.COMException
            or InvalidOperationException)
        {
            why = w.Get("error.needs_confirmation_first");
        }
        if (reading != sessions) return null;
        // No WebView2 Runtime on this PC: the view can't show, and it says so rather than open nothing.
        if (view is not null && !SiteSignInSheet.CanShow()) (view, why) = (null, w.Get("error.ours"));
        if (view is null)
        {
            why ??= w.Get("error.ours");
            signInNeedProblem[key] = why;
            ShowSignInNeeds();
            return why;
        }
        if (await ShowSiteSignInAsync(view) || reading != sessions) return null;
        // The web view couldn't start: said where any other reason is.
        why = w.Get("error.ours");
        signInNeedProblem[key] = why;
        ShowSignInNeeds();
        return why;
    }

    /// <summary>
    /// A POST to one of planque's grant routes as this device (Sign in again, Watch the run): with a passkey, signed inside
    /// KIFF's approval window as a computer's must be (planque's PLANQUE_COMPUTER_WINDOW_REQUIRED), the open window, else one
    /// Windows Hello opens it; else signed by this PC's TPM key. planque's answer; none when planque has no name for this PC.
    /// </summary>
    /// <exception cref="OperationCanceledException">Windows Hello was closed: nothing was sent.</exception>
    async Task<(int Status, string Body)?> PlanqueDevicePostAsync(KeptSession session, string path, byte[] body)
    {
        if (session.PasskeyId is { } passkeyId)
            return await Tafs.Core.Connections.ConnectFlow.WindowedAsync(ConnectCallsFor(session, passkeyId), path, body);
        var reading = sessions;
        using var device = TpmKey.Open(session.KeyName);
        var signature = await PlanqueProof.SignAsync(session.Tenant, deviceId, async () =>
        {
            var devices = await ReadAsync(new Uri(DeviceSignIn.Api, PlanqueProof.DevicesPath), session.AccessToken);
            var id = devices.Answer is { } answer ? PlanqueProof.ThisDevice(answer) : null;
            if (reading == sessions) deviceId = id;
            return id;
        }, device, () => SigningTime.Next(DateTimeOffset.UtcNow), "POST", path, body);
        if (signature is null) return null;
        return await KiffHttp.PlanquePostAsync(new Uri(PlanqueProof.Api, path), body, signature, App.Words.Language);
    }

    /// <summary>Shows the view over the window. False when its web view couldn't start (and it's taken away again).</summary>
    async Task<bool> ShowSiteSignInAsync(SiteSignInView view)
    {
        // A second view while one shows replaces it.
        if (siteSignIn is { } open) { Root.Children.Remove(open); open.Shut(); }
        var sheet = new SiteSignInSheet(view, App.Words.Get("common.close"), ChatViews.Themed);
        // Only the sheet showing now closes itself: never a newer one.
        sheet.Closed += () => { if (siteSignIn == sheet) _ = CloseSiteSignInAsync(); };
        siteSignIn = sheet;
        Root.Children.Add(sheet);
        if (await sheet.OpenAsync() || siteSignIn != sheet) return true;
        Root.Children.Remove(sheet);
        sheet.Shut();
        siteSignIn = null;
        return false;
    }

    /// <summary>Close: the view goes, and Home and Connect apps are read again for the sign-in's health.</summary>
    async Task CloseSiteSignInAsync()
    {
        ForgetSiteSignIn();
        if (cloudRead is { } read) await ReadHomeAsync(read);
        if (Pages.Content is ConnectAppsPage connect) await connect.ReadAgainAsync();
    }

    /// <summary>
    /// tafs cloud's check that a taf's connection is still unused before it's ended, as the iPad's <c>disconnectCheck</c>:
    /// <c>POST /v1/tafs/{taf}/connections/{grant}/disconnect-check</c> with <c>{}</c>, as the session with this PC's grants
    /// proof (none when it can't be signed, as the iPad's <c>try?</c>). None on a sample or signed out.
    /// </summary>
    Func<string, Task<Tafs.Core.Taf.CloudRead>>? DisconnectCheckFor(HomeTaf taf)
    {
        if (sample || App.Sessions.Kept() is not { } session) return null;
        return async grant =>
        {
            var w = App.Words;
            string? proof;
            try { proof = await SetupProofAsync(session); }
            catch (Exception e) when (e is System.Net.Http.HttpRequestException or System.Security.Cryptography.CryptographicException
                or System.Runtime.InteropServices.COMException or InvalidOperationException or TaskCanceledException)
            {
                proof = null;
            }
            try
            {
                var (status, body) = await KiffHttp.PostAsync(new Uri(Tafs.Core.Home.HomeList.Api, Tafs.Core.Taf.UnusedConnection.CheckPath(taf.Id, grant)),
                    "{}"u8.ToArray(), session.AccessToken, w.Language, extra: proof is null ? null : ("Planque-Device-Signature", proof));
                return Answered(w, status, body);
            }
            catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException)
            {
                return Tafs.Core.Taf.CloudRead.Unreached(w);
            }
        };
    }

    /// <summary>The view taken away with nothing read again: on Close, and when signed out.</summary>
    void ForgetSiteSignIn()
    {
        if (siteSignIn is not { } sheet) return;
        siteSignIn = null;
        Root.Children.Remove(sheet);
        sheet.Shut();
    }
}
