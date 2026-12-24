using Tafs.Core.Coach;
using Tafs.Core.Home;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>The internet is back: the files that didn't go up, then what was written meanwhile, go by themselves, in every chat.</summary>
public sealed partial class MainWindow
{
    async void OnInternet()
    {
        if (!Internet.Here) return;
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
        }, () => Internet.Here, w.Get("error.offline"));
    }
}
