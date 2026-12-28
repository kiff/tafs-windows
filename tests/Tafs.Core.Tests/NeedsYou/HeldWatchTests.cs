using Tafs.Core.Home;
using Tafs.Core.NeedsYou;
using Tafs.Core.Tests.Ci;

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

    /// <summary>A PC started while the server was down: once its quick tries are over, the minute's read asks for Home, and only until it was read.</summary>
    [Theory]
    [InlineData(true, true, false)] // the quick tries go on
    [InlineData(true, false, true)] // they're over, and it still isn't read
    [InlineData(false, false, false)] // read: the minute's read leaves Home alone
    public void AfterTheQuickTriesTheMinutesReadAsksForHomeUntilItWasRead(bool wasntRead, bool retrying, bool asks) =>
        Assert.Equal(asks, HeldWatch.ReadsHomeAgain(wasntRead, retrying));

    /// <summary>The window asks it whether or not a Home was ever read; one that comes back to the front does too.</summary>
    [Fact]
    public void AWindowWithNoHomeYetAsksForItToo()
    {
        string Window(string file) => File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file)).ReplaceLineEndings("\n");
        var tick = Window("MainWindow.xaml.cs");
        tick = tick[tick.IndexOf("heldClock.Tick +=", StringComparison.Ordinal)..];
        tick = tick[..tick.IndexOf("};", StringComparison.Ordinal)];
        var asks = tick.IndexOf("if (HeldWatch.ReadsHomeAgain(unreachable is not null, retryingRefresh)) ReadHomeWhereItWasnt();", StringComparison.Ordinal);
        Assert.InRange(asks, 0, tick.IndexOf("if (home is { } listed", StringComparison.Ordinal));
        Assert.Contains("if (unreachable is not null && (cloudRead ?? homeAskedBy) is { } read) _ = ReadHomeAsync(read);", Window("MainWindow.Waiting.cs"));
        Assert.Contains("if ((cloudRead ?? homeAskedBy) is { } read && HeldWatch.ReadsHome(homeAskedAt, DateTimeOffset.UtcNow)) _ = ReadHomeAsync(read);", Window("MainWindow.Changed.cs"));
        Assert.Contains("        LookAgain();\n", Window("MainWindow.Order.cs"));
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

    /// <summary>
    /// A taf asks while the window stands open: its call shows with the minute's read, and its row went on saying when it runs next, since
    /// Home was read only once a call was over.
    /// </summary>
    [Fact]
    public void ACallThatCameReadsHomeAgain()
    {
        Assert.True(HeldWatch.Came([], ["ce_1"]));
        Assert.True(HeldWatch.Came(["ce_1"], ["ce_1", "ce_2"]));
        // One went as another came.
        Assert.True(HeldWatch.Came(["ce_1"], ["ce_2"]));
        // The same ones each minute, in another order too, one that's over, and one with no id of KIFF's.
        Assert.False(HeldWatch.Came(["ce_1", "ce_2"], ["ce_2", "ce_1"]));
        Assert.False(HeldWatch.Came(["ce_1"], []));
        Assert.False(HeldWatch.Came([], [null]));
        // Drawn by the app, which no test here opens: compared before the new ones take the old ones' place.
        var window = File.ReadAllText(Path.Combine(Tafs.Core.Tests.Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs"));
        var came = window.IndexOf("var came = HeldWatch.Came(held.Select(h => h.KiffId), calls.Select(h => h.KiffId));", StringComparison.Ordinal);
        Assert.True(came > 0 && came < window.IndexOf("var over = ShowHeld(calls);", StringComparison.Ordinal));
        Assert.Contains("var homeIsOlder = withHome ? came && HeldWatch.HomeMissed(holds.Select(h => h.Subject), listed.Tafs) : over || came;", window);
        Assert.Contains("if (homeIsOlder && !again && cloudRead is { } goesOn) _ = ReadHomeAsync(goesOn);", window);
    }

    /// <summary>A call that's held between Home's answer and the held calls' own, read right behind it: Home had its taf as not waiting.</summary>
    [Fact]
    public void ACallThatCameBehindHomesAnswerIsOneThatHomeMissed()
    {
        static HomeTaf Taf(string agent, string state, int waiting = 0) => new("taf_" + agent, "A taf", 0, state, "", null, [], waiting, null, null, Agent: agent);
        Assert.True(HeldWatch.HomeMissed(["a_1"], [Taf("a_1", "working"), Taf("a_2", "waiting")]));
        // Home says so already, by its state or by its count: at the start of a session nothing is read twice.
        Assert.False(HeldWatch.HomeMissed(["a_1"], [Taf("a_1", "waiting")]));
        Assert.False(HeldWatch.HomeMissed(["a_1"], [Taf("a_1", "working", waiting: 1)]));
        // Another taf's row, and a call of an agent that Home hasn't: that one has its own read.
        Assert.False(HeldWatch.HomeMissed(["a_3"], [Taf("a_1", "working")]));
        Assert.False(HeldWatch.HomeMissed([], [Taf("a_1", "working")]));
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
