using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Tafs.Core.Kiff;

namespace Tafs.App;

/// <summary>
/// The approval window this PC's passkey opened, kept while the person uses tafs: KIFF ends it after 5 minutes with no use, so a
/// tap, a key or a scroll in the window renews it (at most once in 30 s, <see cref="WindowKeeper"/>), and the screen locking
/// or the PC going to sleep closes it. Each is a <c>POST</c> this session's TPM key signs, with an empty body.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>This session's kept window: none until a window is read or opened, and gone with the session.</summary>
    WindowKeeper? windowKeeper;

    /// <summary>Once, from the constructor: use in the window renews, a lock or sleep closes.</summary>
    void KeepWindowWhileUsed()
    {
        // Handled events too: a button's click or a text box's typing is use as much as a tap on the page.
        Root.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => WindowUsed()), true);
        Root.AddHandler(UIElement.PointerWheelChangedEvent, new PointerEventHandler((_, _) => WindowUsed()), true);
        Root.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler((_, _) => WindowUsed()), true);
        Microsoft.Win32.SystemEvents.SessionSwitch += OnWindowSessionSwitch;
        Microsoft.Win32.SystemEvents.PowerModeChanged += OnWindowPowerModeChanged;
        Closed += (_, _) =>
        {
            Microsoft.Win32.SystemEvents.SessionSwitch -= OnWindowSessionSwitch;
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnWindowPowerModeChanged;
        };
    }

    void WindowUsed()
    {
        if (windowKeeper is { } keeper) _ = keeper.UsedAsync(DateTimeOffset.UtcNow);
    }

    // Windows tells both on a thread of its own; the keeper takes them there.
    void OnWindowSessionSwitch(object? sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        if (Tafs.Core.Voice.CallLock.Ends((Tafs.Core.Voice.SessionChange)(int)e.Reason) && windowKeeper is { } keeper) _ = keeper.LockedAsync();
    }

    void OnWindowPowerModeChanged(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (Tafs.Core.Voice.CallLock.Ends((Tafs.Core.Voice.PowerChange)(int)e.Mode) && windowKeeper is { } keeper) _ = keeper.LockedAsync();
    }

    /// <summary>
    /// A window read or opened for this session, kept. The keeper signs with this session's TPM key, and sends nothing once the
    /// session is gone; a call that doesn't reach KIFF answers 0, and the window is tried again at the next use.
    /// </summary>
    OpenWindow? KeepWindow(KeptSession session, int reading, OpenWindow? window)
    {
        if (reading != sessions) return window;
        if (windowKeeper is null)
        {
            var w = App.Words;
            var bearer = session.AccessToken;
            var kiff = Tafs.Core.SignIn.DeviceSignIn.Api;
            windowKeeper = new WindowKeeper(async path =>
            {
                if (reading != sessions) return (0, "");
                try
                {
                    using var key = TpmKey.Open(session.KeyName);
                    var header = await ApprovalWindow.SignedAsync(key, session.Tenant, path, SigningTime.Next(DateTimeOffset.UtcNow));
                    return await KiffHttp.PostAsync(new Uri(kiff, path), [], bearer, w.Language, signature: ("KIFF-Device-Signature", header));
                }
                catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException
                    or System.Security.Cryptography.CryptographicException or InvalidOperationException or UnauthorizedAccessException or IOException)
                {
                    return (0, "");
                }
            });
        }
        windowKeeper.Known(window);
        return window;
    }
}
