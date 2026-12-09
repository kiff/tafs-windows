using Microsoft.UI.Xaml;
using Tafs.Core.Kiff;

namespace Tafs.App;

/// <summary>
/// Watch the run on a hosted browser connection (a saved sign-in in Connect apps), as the Mac's and the iPhone's: a view-only
/// link asked for as this device, then planque's unsigned polls of its covered picture, over the whole window. While it shows,
/// the window is kept out of screenshots, recordings and screen sharing, and behind another app the picture is covered and
/// nothing is fetched.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The watch shown now; one at a time.</summary>
    RunWatchSheet? runWatch;

    /// <summary>A watch's polls: no redirect, no cookie, no session and no signature (<see cref="RunWatch.NewClient"/>).</summary>
    static readonly System.Net.Http.HttpClient WatchClient = RunWatch.NewClient("tafs-windows");

    /// <summary>Opens the watch of <paramref name="grant"/>'s runs; a second one replaces the first.</summary>
    void OpenRunWatch(string grant)
    {
        if (sample || App.Sessions.Kept() is null) return;
        ForgetRunWatch();
        var sheet = new RunWatchSheet(App.Words, ChatViews.Themed, _ => StartRunWatchAsync(grant),
            (link, cancel) => RunWatch.FrameAsync(WatchClient, link, cancel));
        // Only the sheet showing now closes itself: never a newer one.
        sheet.Closed += () => { if (runWatch == sheet) ForgetRunWatch(); };
        runWatch = sheet;
        Root.Children.Add(sheet);
        CaptureGuard.Exclude(true);
        Activated += OnRunWatchActivated;
        sheet.Start();
    }

    /// <summary>Behind another app, the watch covers its picture and asks for nothing; back in front, it goes on.</summary>
    void OnRunWatchActivated(object sender, WindowActivatedEventArgs args)
    {
        if (runWatch is { } sheet) sheet.InFront = args.WindowActivationState != WindowActivationState.Deactivated;
    }

    /// <summary>The watch goes: its polls stop, and the window may be captured again.</summary>
    void ForgetRunWatch()
    {
        if (runWatch is not { } open) return;
        runWatch = null;
        Activated -= OnRunWatchActivated;
        open.Shut();
        Root.Children.Remove(open);
        CaptureGuard.Exclude(false);
    }

    /// <summary>
    /// planque's watch link for <paramref name="grant"/>, asked for as this device (<see cref="RunWatch.Path"/>), or why there's
    /// none in the person's words; neither when Windows Hello was closed (nothing was sent, and nothing is said).
    /// </summary>
    async Task<(Uri? Link, string? Why)> StartRunWatchAsync(string grant)
    {
        var w = App.Words;
        if (App.Sessions.Kept() is not { } session) return (null, w.Get("error.youre_signed_out"));
        // planque doesn't know this PC yet: it can't ask, and says how to set it up.
        if (!planqueReady) return (null, w.Get("connect.start_connected_tools_first", ("device", w.Get("device.windows"))));
        try
        {
            var answer = await PlanqueDevicePostAsync(session, RunWatch.Path(session.Tenant, grant), RunWatch.Body);
            if (answer is not { } said) return (null, w.Get("error.no_device_name"));
            return RunWatch.Read(w, said.Status, said.Body);
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            return (null, w.Get("error.offline"));
        }
        catch (OperationCanceledException) { return (null, null); }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or System.Runtime.InteropServices.COMException
            or InvalidOperationException)
        {
            return (null, w.Get("error.needs_confirmation_first"));
        }
    }
}
