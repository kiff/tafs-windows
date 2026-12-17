using System.Text.Json;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// Needs you's waiting questions (Home's <c>replies_waiting</c>), as Android's <c>ReplyWaitingPanel</c>: a run of the person's own
/// paused on its taf's question. Open opens the taf on Chat, where the question is and a reply goes to it. The app decides
/// nothing about them: tafs cloud lists them, and every word is its.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>Home's waiting questions, as tafs cloud last listed them.</summary>
    IReadOnlyList<ReplyWaiting> repliesWaiting = [];

    /// <summary>Home's waiting questions read again, with each Home read.</summary>
    void ReadRepliesWaiting(JsonElement home)
    {
        repliesWaiting = RepliesWaiting.Read(home);
        ShowRepliesWaiting();
    }

    /// <summary>Drawn on Needs you when it shows; only a question whose taf this PC lists, since Open goes to its page.</summary>
    void ShowRepliesWaiting()
    {
        if (Pages.Content is NeedsYouPage page)
            page.ShowRepliesWaiting(sample ? [] : repliesWaiting.Where(r => home?.Tafs.Any(t => t.Id == r.TafId) == true).ToList());
    }

    /// <summary>Open, as Android's <c>openChat</c>: the taf on Chat, whatever tab its page was left on.</summary>
    void OpenReplyWaiting(ReplyWaiting reply)
    {
        if (home?.Tafs.Any(t => t.Id == reply.TafId) != true) return;
        Pages.Navigate(typeof(TafPage), OpenTaf(App.Words, reply.TafId, TafTab.Chat));
    }

    /// <summary>Signed out, or another account: no question is kept for the next one.</summary>
    void ForgetRepliesWaiting() => repliesWaiting = [];
}
