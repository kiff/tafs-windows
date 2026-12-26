using System.Text;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// Needs you's replies that wait to be sent (a door's light on Home), as the iPad's: a row for each taf with one, which opens it at that
/// case, where the reply is read whole and sent; and Set aside, which sends nothing and keeps it in the taf's doors.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The runs being set aside: their buttons rest.</summary>
    readonly HashSet<string> replySettingAside = [];

    /// <summary>Why the last Set aside didn't go through, by run.</summary>
    readonly Dictionary<string, string> replyProblem = [];

    void ShowHeldReplies()
    {
        if (Pages.Content is NeedsYouPage page)
            page.ShowHeldReplies(HeldReply.Waiting(home?.Tafs ?? []), replyProblem, replySettingAside, canSetAside: cloudSend is not null,
                open: (taf, reply) => OpenBeside(typeof(TafPage), OpenTaf(App.Words, taf, TafTab.Activity) with { CaseOn = reply.Case }),
                aside: (taf, reply) => _ = SetReplyAsideAsync(taf, reply));
    }

    /// <summary>Set aside: the row goes as Home is read again; a refusal keeps it and says why.</summary>
    async Task SetReplyAsideAsync(string taf, HeldReply reply)
    {
        if (cloudSend is not { } send || reply.Run is not { } run || !replySettingAside.Add(run)) return;
        var reading = sessions;
        replyProblem.Remove(run);
        ShowHeldReplies();
        var answer = await send(HeldReply.SetAsidePath(taf, run), Encoding.UTF8.GetBytes(HeldReply.SetAsideBody));
        if (reading != sessions) return;
        if (answer.Answer is null) replyProblem[run] = answer.Why ?? App.Words.Get("error.ours");
        else if (cloudRead is { } read) await ReadHomeAsync(read);
        if (reading != sessions) return;
        replySettingAside.Remove(run);
        ShowHeldReplies();
    }

    /// <summary>Signed out, or another account: nothing of these is kept for the next one.</summary>
    void ForgetHeldReplies()
    {
        replySettingAside.Clear();
        replyProblem.Clear();
    }
}
