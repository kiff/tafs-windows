using Tafs.Core.Coach;
using Tafs.Core.Home;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>The internet is back: Coach is read where it couldn't be, and the files that didn't go up, then what was written meanwhile, go by themselves, in every chat.</summary>
public sealed partial class MainWindow
{
    /// <summary>What couldn't be read is read again, once the internet is back or a busy server's wait is over. Nothing is sent.</summary>
    void ReadWhatWasnt()
    {
        CoachMode.OnInternet();
        // Home's quick tries begin again now. Then the page on screen, where it reads for itself.
        retries = 0;
        ReadHomeWhereItWasnt();
        (Pages.Content as IReadsAgain)?.InternetBack();
        // A taf's page hears of the internet itself, and has read by now if that's what came back: it asks only for what it still misses.
        (Pages.Content as TafPage)?.ReadAgain();
    }

    /// <summary>Home once more, where the last read of it failed.</summary>
    void ReadHomeWhereItWasnt()
    {
        if (unreachable is not null && (cloudRead ?? homeAskedBy) is { } read) _ = ReadHomeAsync(read);
    }

    async void OnInternet()
    {
        if (!Internet.Here) return;
        ReadWhatWasnt();
        await App.Boxes.RetryFilesAsync();
        if (cloudSend is not { } send || cloudRead is not { } read) return;
        var w = App.Words;
        string? coach = null;
        if (App.Boxes.WaitsForCoach)
        {
            coach = CoachConversation.CoachIn(await read(CoachStart.SetupPath));
            // Signed out, or in as somebody else, while it was read.
            if (cloudSend != send) return;
        }
        await App.Boxes.GoAsync(App.MessageLimit ?? int.MaxValue, async (place, m) =>
        {
            if (place.Taf is { } taf)
                return (null, await TafChatSend.SendAsync(w, taf, m.Text, send, m.FileIds, place.Trial ? TafTrials.MessagesPath(taf) : null, place.Trial ? null : m.Id));
            if (place.Improves is { } improved) return await CoachSend.ImproveAsync(w, improved, m.Text, send, m.FileIds);
            return coach is null ? (null, new Refusal(w.Get("error.offline")))
                : await CoachSend.SendAsync(w, coach, m.Text, CoachConversation.At(place), send, m.FileIds, m.Id);
        }, () => Internet.Here, w.Get("error.offline"),
        // A chat that can't be read isn't waited for: the send itself says what's wrong. A new one has nothing to wait for.
        async place => place.Taf is { } taf
            ? (await TafChat.LoadAsync(w, taf, path => read(path), place.Trial ? TafTrials.ConversationPath(taf) : null)).Thread?.Working is not null
            : place.Improves is null && (place.Session is not null || place.Newest) && (await CoachChat.LoadAsync(w, path => read(path), CoachConversation.At(place))).Thread?.Working is not null,
        asked => Task.Delay(TimeSpan.FromSeconds(Math.Min(30, 5 * (asked + 1)))));
    }
}
