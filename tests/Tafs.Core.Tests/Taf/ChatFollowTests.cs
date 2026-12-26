using Tafs.Core.Coach;
using Tafs.Core.Taf;

namespace Tafs.Core.Tests.Taf;

/// <summary>A thread read again while it moves, backing off and stopping when it doesn't (docs/scale.md, finding 4).</summary>
[Part("record")]
public class ChatFollowTests
{
    static readonly DateTimeOffset Now = new(2026, 11, 23, 2, 0, 0, TimeSpan.Zero);

    static CoachThread Thread(params string[] texts) =>
        new(texts.Select((t, i) => new ChatMessage(Now.AddSeconds(i), ChatFrom.Taf, false, t, "s1")).ToList(), [], "s1");

    [Fact]
    public void FastForAMinuteThenSlowThenSlowestThenStops()
    {
        var follow = new ChatFollow();
        Assert.Equal(ChatFollow.Fast, follow.Next("a", Now, 0.5));
        Assert.Equal(ChatFollow.Fast, follow.Next("a", Now.AddSeconds(59), 0.5));
        Assert.Equal(ChatFollow.Slow, follow.Next("a", Now.AddMinutes(1), 0.5));
        Assert.Equal(ChatFollow.Slow, follow.Next("a", Now.AddMinutes(9), 0.5));
        Assert.Equal(ChatFollow.Slowest, follow.Next("a", Now.AddMinutes(10), 0.5));
        Assert.Equal(ChatFollow.Slowest, follow.Next("a", Now.AddMinutes(29), 0.5));
        Assert.Null(follow.Next("a", Now.AddMinutes(30), 0.5));
    }

    /// <summary>
    /// A message that landed before its run said it's at work: read once at that moment, the chat stood still, and Coach's answer
    /// showed only when the chat was opened again.
    /// </summary>
    [Fact]
    public void A_message_with_no_answer_yet_is_followed_though_no_run_says_it_works()
    {
        var asked = Thread("Hello", "Three a day") with { Working = null };
        asked = asked with { Messages = [asked.Messages[0], asked.Messages[1] with { From = ChatFrom.Owner }] };
        var at = asked.Messages[1].At;
        Assert.True(ChatFollow.Unanswered(asked, at.AddSeconds(1)));
        Assert.True(ChatFollow.Follows(asked, at.AddSeconds(1)));
        // A turn said in a call lands after it, the voice's or theirs, and it's still waited for.
        foreach (var said in new[] { ChatFrom.Voice, ChatFrom.OwnerSpoken })
            Assert.True(ChatFollow.Unanswered(asked with { Messages = [.. asked.Messages, asked.Messages[1] with { From = said, At = at.AddSeconds(1) }] }, at.AddSeconds(2)));
        // Five minutes at most, and not once it's answered or its run failed.
        Assert.False(ChatFollow.Unanswered(asked, at + ChatFollow.GoesOnFor));
        Assert.False(ChatFollow.Unanswered(Thread("Hello") with { Working = null }, at));
        Assert.False(ChatFollow.Unanswered(asked with { Failed = new RunFailed("r1", "", null, false, null) }, at.AddSeconds(1)));
        Assert.False(ChatFollow.Unanswered(null, at));
        Assert.Contains("ChatFollow.Unanswered(chat, ", File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.xaml.cs")));
    }

    /// <summary>A card that waits is read less and less, and never not at all: its yes can come from the phone hours later.</summary>
    [Fact]
    public void A_card_that_waits_is_read_as_long_as_it_waits()
    {
        var (follow, plain, t0) = (new ChatFollow(), new ChatFollow(), new DateTimeOffset(2026, 12, 26, 6, 0, 0, TimeSpan.Zero));
        TimeSpan? At(double minutes, bool waits) => (waits ? follow : plain).Next("same", t0.AddMinutes(minutes), 0.5, waits);
        foreach (var minutes in new[] { 0, 5, 20 }) Assert.Equal(At(minutes, false), At(minutes, true));
        Assert.Null(At(31, false));
        Assert.Equal(ChatFollow.Waiting, At(31, true));
        Assert.Equal(ChatFollow.Waiting, At(20 * 60, true));
    }

    [Fact]
    public void AChangeStartsOverFast()
    {
        var follow = new ChatFollow();
        follow.Next("a", Now, 0.5);
        Assert.Equal(ChatFollow.Slow, follow.Next("a", Now.AddMinutes(5), 0.5));
        Assert.Equal(ChatFollow.Fast, follow.Next("b", Now.AddMinutes(5), 0.5));
        Assert.Equal(ChatFollow.Fast, follow.Next("b", Now.AddMinutes(5.5), 0.5));
    }

    [Fact]
    public void ResetStartsOverFastEvenWithTheSameThread()
    {
        var follow = new ChatFollow();
        follow.Next("a", Now, 0.5);
        Assert.Null(follow.Next("a", Now.AddMinutes(31), 0.5));
        follow.Reset();
        Assert.Equal(ChatFollow.Fast, follow.Next("a", Now.AddMinutes(31), 0.5));
    }

    [Fact]
    public void EveryWaitIsJitteredWithinTwentyPercent()
    {
        var follow = new ChatFollow();
        Assert.Equal(TimeSpan.FromSeconds(1.6), follow.Next("a", Now, 0));
        Assert.Equal(TimeSpan.FromSeconds(2.4), follow.Next("a", Now, 1));
        Assert.Equal(TimeSpan.FromSeconds(12), follow.Next("a", Now.AddMinutes(2), 0));
        Assert.Equal(TimeSpan.FromSeconds(18), follow.Next("a", Now.AddMinutes(2), 1));
        Assert.Equal(TimeSpan.FromSeconds(48), follow.Next("a", Now.AddMinutes(15), 0));
        Assert.Equal(TimeSpan.FromSeconds(72), follow.Next("a", Now.AddMinutes(15), 5));
    }

    /// <summary>
    /// Attack: a message goes to a run that waits, the thread says so, and nothing is read again: "reads this when it carries on" stays
    /// there after it carried on.
    /// </summary>
    [Fact]
    public void A_message_that_waits_with_its_run_is_followed_until_it_was_read()
    {
        var still = Thread("Hello") with { Working = null, WorkingRun = null };
        var late = still.Messages[^1].At.AddHours(1);
        Steering Of(string status, params SteerMessage[] unread) => new("r1", status, unread, null, []);
        var one = new SteerMessage("Make it 9:30", late);
        Assert.False(ChatFollow.Follows(still, late));
        Assert.True(ChatFollow.Follows(still with { Steering = Of("PAUSED", one) }, late));
        Assert.True(ChatFollow.Follows(still with { Steering = Of("RUNNING") with { Held = one } }, late));
        // Its run is over: nobody reads it any more.
        Assert.False(ChatFollow.Follows(still with { Steering = Of("CANCELLED", one) }, late));
        Assert.Equal(4, new[] { still, still with { Steering = Of("PAUSED", one) }, still with { Steering = Of("PAUSED", one, one) }, still with { Steering = Of("CANCELLED", one) } }
            .Select(t => ChatFollow.Signature(t, 0)).Distinct().Count());
    }

    [Fact]
    public void TheSignatureMovesWithNewWordsARunOrAWaitingMessage()
    {
        var one = ChatFollow.Signature(Thread("Hel"), 0);
        Assert.Equal(one, ChatFollow.Signature(Thread("Hel"), 0));
        Assert.NotEqual(one, ChatFollow.Signature(Thread("Hello"), 0));
        Assert.NotEqual(one, ChatFollow.Signature(Thread("Hel", "Next"), 0));
        Assert.NotEqual(one, ChatFollow.Signature(Thread("Hel"), 1));
        Assert.NotEqual(one, ChatFollow.Signature(Thread("Hel") with { WorkingRun = "r2" }, 0));
        Assert.Equal("none|1", ChatFollow.Signature(null, 1));
        // A run's result card that comes in, or fills in, moves it.
        var working = new Tafs.Core.Taf.RunResult("result.r1", DateTimeOffset.UnixEpoch, "s", "r1", "", Tafs.Core.Taf.ResultState.Working, false, null, null, false);
        var withCard = ChatFollow.Signature(Thread("Hel") with { ResultList = [working] }, 0);
        Assert.NotEqual(one, withCard);
        Assert.NotEqual(withCard, ChatFollow.Signature(Thread("Hel") with { ResultList = [working with { State = Tafs.Core.Taf.ResultState.Done, Answer = "Done." }] }, 0));
    }

    /// <summary>
    /// Attack: one read doesn't come, and the chat says "couldn't be loaded" until somebody opens it again, with the internet back or the
    /// taf still at work.
    /// </summary>
    [Fact]
    public void AReadThatDidntComeIsTriedAgainFiveTimesAtMostAndOnceTheInternetIsBack()
    {
        Assert.Equal([2, 4, 8, 16], Enumerable.Range(1, 4).Select(n => ChatFollow.AfterMissed(n, internet: true)!.Value.TotalSeconds));
        Assert.Null(ChatFollow.AfterMissed(0, internet: true));
        Assert.Null(ChatFollow.AfterMissed(5, internet: true));
        Assert.Null(ChatFollow.AfterMissed(1, internet: false));
        var page = string.Join(' ', File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.xaml.cs")).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("chatMissed = thread is null ? chatMissed + 1 : 0;", page);
        Assert.Contains("if (ChatFollow.AfterMissed(chatMissed, Internet.Here) is { } soon) { chatClock.Interval = soon; chatClock.Start(); } else if (", page);
        Assert.Contains("if (!missed.Again(Internet.Here)) return; chatMissed = 0;", page);
    }
}
