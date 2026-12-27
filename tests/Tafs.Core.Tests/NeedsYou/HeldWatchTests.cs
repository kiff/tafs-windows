using Tafs.Core.NeedsYou;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>The timed read of held calls, jittered and reading the capabilities only now and then (docs/scale.md, finding 6).</summary>
[Part("approvals")]
public class HeldWatchTests
{
    static readonly DateTimeOffset Now = new(2026, 11, 23, 3, 0, 0, TimeSpan.Zero);

    [Fact]
    public void EachWaitIsAMinuteJitteredWithinTwentyPercent()
    {
        Assert.Equal(TimeSpan.FromSeconds(48), HeldWatch.Wait(0));
        Assert.Equal(TimeSpan.FromSeconds(60), HeldWatch.Wait(0.5));
        Assert.Equal(TimeSpan.FromSeconds(72), HeldWatch.Wait(1));
        Assert.Equal(TimeSpan.FromSeconds(72), HeldWatch.Wait(7));
    }

    [Fact]
    public void AWindowThatComesBackReadsHomeAgainUnlessItJustDid()
    {
        Assert.True(HeldWatch.ReadsHome(null, Now));
        Assert.False(HeldWatch.ReadsHome(Now, Now.AddSeconds(59)));
        Assert.True(HeldWatch.ReadsHome(Now, Now.AddMinutes(1)));
    }

    /// <summary>At once for a taf the list hasn't, and never each minute for something that's no taf.</summary>
    [Fact]
    public void HomeIsReadForATafItHasntOnceAndThenNowAndThen()
    {
        var answered = new Dictionary<string, DateTimeOffset>();
        Assert.Empty(HeldWatch.ReadsHomeFor([], answered, Now));
        Assert.Equal(["new-1"], HeldWatch.ReadsHomeFor(["new-1"], answered, Now));
        answered["new-1"] = Now;
        Assert.Empty(HeldWatch.ReadsHomeFor(["new-1"], answered, Now.AddMinutes(1)));
        Assert.Equal(["new-2"], HeldWatch.ReadsHomeFor(["new-1", "new-2"], answered, Now.AddMinutes(1)));
        Assert.Empty(HeldWatch.ReadsHomeFor(["new-1"], answered, Now.AddMinutes(14.9)));
        Assert.Equal(["new-1"], HeldWatch.ReadsHomeFor(["new-1"], answered, Now.AddMinutes(15)));
    }

    /// <summary>
    /// tafs cloud is out while a new taf asks: KIFF's list has its call, and Home, read for its name, doesn't come. The name is asked for again
    /// with the next minute's read, and not a quarter of an hour later with the call standing there and no Approve.
    /// </summary>
    [Fact]
    public void AReadThatFailedUsesUpNoName()
    {
        var answered = new Dictionary<string, DateTimeOffset>();
        Assert.Equal(["new-1"], HeldWatch.ReadsHomeFor(["new-1"], answered, Now));
        Assert.Equal(["new-1"], HeldWatch.ReadsHomeFor(["new-1"], answered, Now.AddMinutes(1)));
        // Drawn by the app, which no test here opens: that a mark is made by an answer alone is held by its code.
        var window = File.ReadAllText(Path.Combine(Tafs.Core.Tests.Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs"));
        Assert.True(window.IndexOf("if (homeRead.Answer is not { } answer)", StringComparison.Ordinal)
            < window.IndexOf("foreach (var agent in names) namesAnswered[agent] = DateTimeOffset.UtcNow;", StringComparison.Ordinal));
        Assert.Contains("if (setup is not null) coachAgentReadAt = DateTimeOffset.UtcNow;", window);
    }

    [Fact]
    public void AReadSomeoneAskedForAlwaysReadsTheCapabilities()
    {
        Assert.True(HeldWatch.ReadsMe(timed: false, Now, Now));
        Assert.True(HeldWatch.ReadsMe(timed: false, null, Now));
    }

    [Fact]
    public void ATimedReadReadsThemOnlyWhenNoneWereReadOrFifteenMinutesPassed()
    {
        Assert.True(HeldWatch.ReadsMe(timed: true, null, Now));
        Assert.False(HeldWatch.ReadsMe(timed: true, Now, Now.AddMinutes(1)));
        Assert.False(HeldWatch.ReadsMe(timed: true, Now, Now.AddMinutes(14.9)));
        Assert.True(HeldWatch.ReadsMe(timed: true, Now, Now.AddMinutes(15)));
    }
}
