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

    /// <summary>The session the page was read in, here on this PC: what follows doesn't say it again.</summary>
    int? yesShownIn;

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

        async Task<bool> OnWindowAsync() => await BeforeYesAsync(signer, null) == FirstPagesView.Left.Approve;
    }

    /// <summary>
    /// Approve pressed on a taf's Card in Coach: for the first taf they approve, its <paramref name="own"/> Card on a page of its
    /// own, whatever they've read, then the page about the yes. For a later one it goes straight on.
    /// </summary>
    async Task<FirstPagesView.Left> FirstCardAsync(FirstPages.Signer signer, Func<UIElement> own)
    {
        // A taf approved on this list says it isn't their first, and Approve goes on with nothing read. Where it lists none, or
        // isn't read yet, tafs cloud says, the same on every device (first_card): a taf approved elsewhere, or since deleted,
        // counts there. Where it doesn't say yet, the list does, and not read, nobody is told that this one is their first.
        var listed = home?.Tafs.Count(t => t.Issued && t.CardIds.Count > 0);
        if (listed > 0) return FirstPagesView.Left.Approve;
        var reading = sessions;
        var welcome = await WelcomeReadAsync();
        if (reading != sessions) return FirstPagesView.Left.Back;
        var approved = Welcome.FirstCardShows(welcome) is { } shows ? (shows ? 0 : 1) : listed;
        return approved is { } n && FirstPages.CardGoes(n, yesRead: false) is not null
            ? await BeforeYesAsync(signer, own, welcome) : FirstPagesView.Left.Approve;
    }

    /// <summary>tafs cloud's welcome, at most <see cref="Welcome.Wait"/>: none past it, signed out, or where it couldn't be read.</summary>
    async Task<CloudRead?> WelcomeReadAsync()
    {
        if (App.Sessions.Kept() is not { } kept) return null;
        var asked = CloudReadAsync(kept.AccessToken, Welcome.Path);
        try { return await Task.WhenAny(asked, Task.Delay(Welcome.Wait)) == asked ? await asked : null; }
        catch (TaskCanceledException) { return null; }
    }

    async Task<FirstPagesView.Left> BeforeYesAsync(FirstPages.Signer signer, Func<UIElement>? own, CloudRead? welcome = null)
    {
        if (sample || App.Sessions.Kept() is not { } kept || Content is not FrameworkElement { XamlRoot: { } root } frame) return FirstPagesView.Left.Approve;
        if (own is null && yesReadIn == sessions) return FirstPagesView.Left.Approve;
        if (yesAsked) return FirstPagesView.Left.Back;
        var reading = sessions;
        yesAsked = true;
        try
        {
            var yesRead = yesReadIn == reading;
            if (!yesRead)
            {
                // At most Welcome.Wait: with no answer by then the page shows, since a second reading costs nothing. A first
                // Card's page read it a moment ago, and that answer stands.
                var read = welcome ?? await WelcomeReadAsync();
                if (reading != sessions) return FirstPagesView.Left.Back;
                yesRead = !Welcome.YesShows(read);
                if (yesRead) yesReadIn = reading;
            }
            var left = await FirstPagesView.BeforeAsync(root, frame.ActualTheme, signer, own, yesRead);
            if (reading != sessions) return FirstPagesView.Left.Back;
            if (left == FirstPagesView.Left.Approve && !yesRead)
            {
                yesReadIn = yesShownIn = reading;
                _ = CloudSendAsync(kept.AccessToken, Welcome.Path, Welcome.YesSeenBody);
            }
            return left;
        }
        finally { yesAsked = false; }
    }
}
