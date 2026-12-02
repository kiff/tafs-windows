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
        if (sample || !planqueReady || App.Sessions.Kept() is not { } session) return null;
        var w = App.Words;
        signInNeedProblem.Remove(key);
        var reading = sessions;
        string? why;
        SiteSignInView? view = null;
        try
        {
            var path = SiteSignIn.Path(session.Tenant, grant);
            using var device = TpmKey.Open(session.KeyName);
            var signature = await PlanqueProof.SignAsync(session.Tenant, deviceId, async () =>
            {
                var devices = await ReadAsync(new Uri(DeviceSignIn.Api, PlanqueProof.DevicesPath), session.AccessToken);
                var id = devices.Answer is { } answer ? PlanqueProof.ThisDevice(answer) : null;
                if (reading == sessions) deviceId = id;
                return id;
            }, device, () => SigningTime.Next(DateTimeOffset.UtcNow), "POST", path, SiteSignIn.Body);
            if (signature is null) why = w.Get("error.no_device_name");
            else
            {
                var (status, body) = await KiffHttp.PlanquePostAsync(new Uri(PlanqueProof.Api, path), SiteSignIn.Body, signature, w.Language);
                (view, why) = SiteSignIn.Read(w, status, body);
            }
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            why = w.Get("error.offline");
        }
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
        await ShowSiteSignInAsync(view);
        return null;
    }

    async Task ShowSiteSignInAsync(SiteSignInView view)
    {
        // A second view while one shows replaces it.
        if (siteSignIn is { } open) { Root.Children.Remove(open); open.Shut(); }
        var sheet = new SiteSignInSheet(view, App.Words.Get("common.close"), ChatViews.Themed);
        sheet.Closed += () => _ = CloseSiteSignInAsync();
        siteSignIn = sheet;
        Root.Children.Add(sheet);
        if (!await sheet.OpenAsync() && siteSignIn == sheet)
        {
            Root.Children.Remove(sheet);
            sheet.Shut();
            siteSignIn = null;
            (Pages.Content as NeedsYouPage)?.ShowError(App.Words.Get("error.ours"));
        }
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
