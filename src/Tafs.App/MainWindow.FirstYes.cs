using Microsoft.UI.Xaml;
using Tafs.Core.SignIn;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// "Your fingerprint is your yes", before the first fingerprint, PIN or phone's yes this person is asked for, on any device
/// (<c>contracts/flows/welcome.json</c>, <c>yes</c>). Every ask of Windows Hello passes here by <see cref="NamedHello"/> and
/// <see cref="ConfirmStepAsync"/>, and every one of the phone by <see cref="AskCalls"/>.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The session tafs cloud has said has read the page: not asked again at its next yes.</summary>
    int? yesReadIn;

    /// <summary>The page is up, or being asked about: a second yes meanwhile asks for nothing.</summary>
    bool yesAsked;

    /// <summary>
    /// Whether to go on and ask for the yes: at once when this person has read the page, else after its button. Not now, or a
    /// sign-out meanwhile, is no: nothing is recorded, and nobody was asked for a fingerprint.
    /// </summary>
    Task<bool> YesFirstAsync(FirstPages.Signer signer)
    {
        if (DispatcherQueue.HasThreadAccess) return OnWindowAsync();
        var done = new TaskCompletionSource<bool>();
        if (!DispatcherQueue.TryEnqueue(async () =>
        {
            try { done.SetResult(await OnWindowAsync()); }
            catch (Exception e) { done.SetException(e); }
        })) done.SetResult(false);
        return done.Task;

        async Task<bool> OnWindowAsync() => (await BeforeYesAsync(signer, null)).Left == FirstPagesView.Left.Approve;
    }

    /// <summary>
    /// Approve pressed on a taf's Card in Coach: for the first taf they approve, its <paramref name="own"/> Card on a page of its
    /// own, whatever they've read, then the page about the yes. For a later one it goes straight on.
    /// </summary>
    async Task<FirstPagesView.Left> FirstCardAsync(FirstPages.Signer signer, Func<UIElement> own)
    {
        // The app's own list says how many they've approved; not read yet, nobody is told that this one is their first.
        var approved = home?.Tafs.Count(t => t.Issued && t.CardIds.Count > 0);
        return approved is { } n && FirstPages.CardGoes(n, yesRead: false) is not null
            ? (await BeforeYesAsync(signer, own)).Left : FirstPagesView.Left.Approve;
    }

    /// <returns>How it was left, and whether the page about the yes was read just now.</returns>
    async Task<(FirstPagesView.Left Left, bool JustRead)> BeforeYesAsync(FirstPages.Signer signer, Func<UIElement>? own)
    {
        if (sample || App.Sessions.Kept() is not { } kept || Content is not FrameworkElement { XamlRoot: { } root } frame) return (FirstPagesView.Left.Approve, false);
        if (own is null && yesReadIn == sessions) return (FirstPagesView.Left.Approve, false);
        if (yesAsked) return (FirstPagesView.Left.Back, false);
        var reading = sessions;
        yesAsked = true;
        try
        {
            var yesRead = yesReadIn == reading;
            if (!yesRead)
            {
                // At most Welcome.Wait: with no answer by then the page shows, since a second reading costs nothing.
                CloudRead? read = null;
                var asked = CloudReadAsync(kept.AccessToken, Welcome.Path);
                try { if (await Task.WhenAny(asked, Task.Delay(Welcome.Wait)) == asked) read = await asked; }
                catch (TaskCanceledException) { }
                if (reading != sessions) return (FirstPagesView.Left.Back, false);
                yesRead = !Welcome.YesShows(read);
                if (yesRead) yesReadIn = reading;
            }
            var left = await FirstPagesView.BeforeAsync(root, frame.ActualTheme, signer, own, yesRead);
            if (reading != sessions) return (FirstPagesView.Left.Back, false);
            if (left == FirstPagesView.Left.Approve && !yesRead)
            {
                yesReadIn = reading;
                _ = CloudSendAsync(kept.AccessToken, Welcome.Path, Welcome.YesSeenBody);
            }
            return (left, !yesRead);
        }
        finally { yesAsked = false; }
    }
}
