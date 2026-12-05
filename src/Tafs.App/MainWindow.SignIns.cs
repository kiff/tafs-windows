using System.Text.Json;
using Tafs.Core.NeedsYou;

namespace Tafs.App;

/// <summary>
/// Needs you's sign-in needs (Home's <c>needs_you</c> items <c>sign_in_soon</c> and <c>sign_in_stopped</c>), as the iPad's
/// SignInNeedCard: a saved sign-in a taf needs the person for. Later (soon) and Skip this run (stopped) are tafs cloud's
/// "not now", sent as the session: nothing is signed or approved.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>Home's sign-in needs, as tafs cloud last listed them.</summary>
    IReadOnlyList<SignInNeed> signInNeeds = [];

    /// <summary>Why the last Sign in, Later or Skip this run didn't go through, by need.</summary>
    readonly Dictionary<string, string> signInNeedProblem = [];

    /// <summary>The needs being put off now: their cards stay away until tafs cloud answers.</summary>
    readonly HashSet<string> puttingOff = [];

    /// <summary>Home's sign-in needs read again, with each Home read.</summary>
    void ReadSignInNeeds(JsonElement home)
    {
        signInNeeds = SignInNeeds.Read(home);
        ShowSignInNeeds();
    }

    /// <summary>Drawn on Needs you when it shows.</summary>
    void ShowSignInNeeds()
    {
        // One being put off stays away while tafs cloud answers, even when Home lists it again meanwhile.
        if (Pages.Content is NeedsYouPage page)
            page.ShowSignInNeeds(signInNeeds.Where(n => !puttingOff.Contains(n.Id)).ToList(), signInNeedProblem, puttingOff,
                canSignIn: !sample && planqueReady);
    }

    /// <summary>
    /// Later or Skip this run, as the iPad's <c>putOff</c>: the card goes at once; Home is read again once tafs cloud says
    /// so. A refusal brings the card back and says why, in tafs cloud's words.
    /// </summary>
    async Task PutOffAsync(SignInNeed need)
    {
        if (cloudSend is not { } send || !puttingOff.Add(need.Id)) return;
        var reading = sessions;
        signInNeedProblem.Remove(need.Id);
        var at = signInNeeds.ToList().FindIndex(n => n.Id == need.Id);
        ShowSignInNeeds();
        var answer = await send(SignInNeeds.PutOffPath(need), "{}"u8.ToArray());
        if (reading != sessions) return;
        puttingOff.Remove(need.Id);
        if (answer.Answer is null)
        {
            // Only this card comes back, where it was, into the list as Home last read it: never an older list.
            if (!signInNeeds.Any(n => n.Id == need.Id))
            {
                var list = signInNeeds.ToList();
                list.Insert(Math.Clamp(at, 0, list.Count), need);
                signInNeeds = list;
            }
            signInNeedProblem[need.Id] = answer.Words ?? answer.Why ?? App.Words.Get("error.ours");
            ShowSignInNeeds();
            return;
        }
        signInNeeds = signInNeeds.Where(n => n.Id != need.Id).ToList();
        ShowSignInNeeds();
        CountAnswered("sign_in:" + need.Id);
        if (cloudRead is { } read) await ReadHomeAsync(read);
    }

    /// <summary>Signed out: no need, problem or put-off is kept for the next account.</summary>
    void ForgetSignInNeeds()
    {
        signInNeeds = [];
        signInNeedProblem.Clear();
        puttingOff.Clear();
    }
}
