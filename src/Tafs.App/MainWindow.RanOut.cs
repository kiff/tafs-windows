using System.Text.Json;
using Tafs.Core.NeedsYou;

namespace Tafs.App;

/// <summary>
/// Needs you's questions that ran out (Home's <c>ran_out</c>), as the iPad's RanOutCard: nothing was done, and two ways on. Neither
/// answers the old question, and neither is signed: Do it now is the person's own message to the taf, and KIFF decides each call anew.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>Home's questions that ran out, as tafs cloud last listed them.</summary>
    RanOuts ranOut = RanOuts.None;

    /// <summary>The ones whose press is on its way: their buttons rest.</summary>
    readonly HashSet<string> ranOutSending = [];

    /// <summary>Why the last press on one didn't go through, by question.</summary>
    readonly Dictionary<string, string> ranOutProblem = [];

    /// <summary>What tafs cloud said of one that was over already, in that taf's own chat till the next press, and the taf it's of.</summary>
    (string Taf, string Words)? ranOutNote;

    /// <param name="unread">Home names them among what it couldn't read.</param>
    void ReadRanOut(JsonElement home, bool unread)
    {
        ranOut = RanOuts.Read(home).Over(ranOut, unread);
        ShowRanOut();
    }

    void ShowRanOut()
    {
        // Drawn in the taf's own chat, for its week, and never in Needs you (design: a question that ran out, 29 December).
        if (Pages.Content is TafPage page) page.RanOutChanged();
    }

    /// <summary>Do it now or Leave it. The row goes only when the question is over; any other refusal is said on it, and it stays.</summary>
    async Task PressRanOutAsync(RanOut r, RanOutPress press)
    {
        if (cloudSend is not { } send || !ranOutSending.Add(r.Id)) return;
        var reading = sessions;
        ranOutNote = null;
        ranOutProblem.Remove(r.Id);
        ShowRanOut();
        var answer = await send(RanOuts.Path(r, press), "{}"u8.ToArray());
        if (reading != sessions) return;
        ranOutSending.Remove(r.Id);
        if (!RanOuts.Over(answer))
        {
            ranOutProblem[r.Id] = App.Words.Get("common.didnt_go_through", ("what", r.Title), ("why", answer.Why ?? App.Words.Get("error.ours")));
            ShowRanOut();
            return;
        }
        ranOut = ranOut with { Rows = ranOut.Rows.Where(had => had.Id != r.Id).ToList() };
        if (answer.Answer is null) ranOutNote = string.IsNullOrWhiteSpace(answer.Words) ? null : (r.Taf, answer.Words);
        ShowRanOut();
        // Its work began in a chat of the taf's: the person goes there, unless they've left its page meanwhile.
        if (press == RanOutPress.DoItNow && answer.Answer is not null && Pages.Content is TafPage && home?.Tafs.Any(t => t.Id == r.Taf) == true)
            Pages.Navigate(typeof(TafPage), OpenTaf(App.Words, r.Taf, Tafs.Core.Taf.TafTab.Chat));
        if (cloudRead is { } read) await ReadHomeAsync(read);
    }

    /// <summary>Signed out, or another account: nothing of these is kept for the next one.</summary>
    void ForgetRanOut()
    {
        (ranOut, ranOutNote) = (RanOuts.None, null);
        ranOutSending.Clear();
        ranOutProblem.Clear();
    }
}
