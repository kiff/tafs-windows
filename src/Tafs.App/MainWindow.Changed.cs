using Microsoft.UI.Xaml;
using Tafs.Core.Home;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>What was done on another device shows here by itself: Home read again where tafs cloud's mark moved (<see cref="HomeMark"/>).</summary>
public sealed partial class MainWindow
{
    readonly HomeMark homeMark = new();
    /// <summary>Whether the window has the person's keyboard: only then does each minute ask for the mark.</summary>
    bool inFront;
    /// <summary>A mark or a Home on its way: neither is asked for twice at once.</summary>
    bool markAsked;
    int homesAsked;

    void OnFrontChanged(object sender, WindowActivatedEventArgs e) => inFront = e.WindowActivationState != WindowActivationState.Deactivated;

    /// <summary>The window came back: the mark first, so Home isn't read where nothing moved; where there's no mark, Home after a while, as before.</summary>
    void LookAgain()
    {
        if (homeMark.Asks) _ = ReadChangedAsync();
        else if ((cloudRead ?? homeAskedBy) is { } read && HeldWatch.ReadsHome(homeAskedAt, DateTimeOffset.UtcNow)) _ = ReadHomeAsync(read);
    }

    async Task ReadChangedAsync()
    {
        if (cloudRead is not { } read || markAsked || homesAsked > 0) return;
        var (reading, then) = (sessions, homeMark.Now);
        markAsked = true;
        CloudRead answer;
        try { answer = await read(HomeMark.Path); }
        finally { markAsked = false; }
        if (reading != sessions) return;
        if (answer.Status == 401)
        {
            await SessionRefusedAsync();
            return;
        }
        if (!homeMark.Moved(then, answer.Answer) || homesAsked > 0) return;
        _ = ReadHomeAsync(read);
        // A chat that stands open is read once too: what ended in it on the phone.
        if (Pages.Content is TafPage taf) taf.CameBack(changed: true);
        CoachMode.CameBack(changed: true);
    }
}
