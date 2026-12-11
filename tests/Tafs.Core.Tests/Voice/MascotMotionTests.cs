using Tafs.Core.Taf;
using Tafs.Core.Voice;
using static Tafs.Core.Voice.MascotState;

namespace Tafs.Core.Tests.Voice;

[Part("record")]
public class MascotMotionTests
{
    static bool Close(double a, double b) => Math.Abs(a - b) < 1e-6;

    /// <summary>Talk's button shows the Calling mascot, the call's own, whatever the taf's state.</summary>
    [Fact]
    public void TalksButtonIsTheCallingMascot() => Assert.Equal(Calling, MascotMotion.TalkButtonFace);

    /// <summary>A taf's row shows its state as tafs cloud names it.</summary>
    [Fact]
    public void ARowsFaceIsTheTafsStateAsTafsCloudNamesIt()
    {
        Assert.Equal(Working, MascotMotion.TalkFace("working"));
        Assert.Equal(MascotState.NeedsYou, MascotMotion.TalkFace("waiting"));
        Assert.Equal(Idle, MascotMotion.TalkFace("paused"));
        Assert.Equal(Idle, MascotMotion.TalkFace(null));
        // The key, never the chip's words: a page's head carries both.
        var head = Tafs.Core.Taf.TafScreen.Head(Tafs.Core.Words.WordBook.Load(Tafs.Core.Tests.Strings.SharedFiles.Strings, "fr"),
            "Rae", 1, "working");
        Assert.Equal(Working, MascotMotion.TalkFace(head.StateKey));
        Assert.NotEqual("working", head.State);
    }

    static RunResult Run(ResultState state, string? answer = "Three new mails.") =>
        new("result.r1", DateTimeOffset.Parse("2026-12-08T05:00:00Z"), "s1", "r1", "By hand", state, false, null, answer, false);

    [Fact]
    public void SuccessIsAResultArrivingInTheChatNeverOneAlreadyThere()
    {
        var working = new Dictionary<string, ResultState> { ["result.r1"] = ResultState.Working };
        Assert.True(MascotMotion.ResultArrived(working, [Run(ResultState.Done)]), "working, then done with an answer");
        Assert.True(MascotMotion.ResultArrived(new Dictionary<string, ResultState> { ["result.r1"] = ResultState.Waiting },
            [Run(ResultState.Done)]), "waiting, then done");
        Assert.False(MascotMotion.ResultArrived(new Dictionary<string, ResultState>(), [Run(ResultState.Done)]),
            "first seen already done: nothing says it arrived now");
        Assert.False(MascotMotion.ResultArrived(new Dictionary<string, ResultState> { ["result.r1"] = ResultState.Done },
            [Run(ResultState.Done)]), "done, read again");
        Assert.False(MascotMotion.ResultArrived(working, [Run(ResultState.Stopped)]), "stopped isn't a result");
        Assert.False(MascotMotion.ResultArrived(working, [Run(ResultState.Done, answer: null)]), "done with nothing to show");
        Assert.False(MascotMotion.ResultArrived(working, [Run(ResultState.Working)]), "still working");
        Assert.False(MascotMotion.ResultArrived(working, [Run(ResultState.Done, answer: "")]), "an empty answer is nothing to show");
        Assert.False(MascotMotion.ResultArrived(working, [Run(ResultState.Done, answer: "  \n")]), "nor is a blank one");
        Assert.True(MascotMotion.ResultArrived(working,
            [Run(ResultState.Done, answer: null) with { Result = new TafResult("Mail", "Three new mails.", null, null) }]),
            "done with a result card and no answer");
    }

    [Fact]
    public void TheNumbersAreTheSharedFiles()
    {
        var v = MascotMotion.Vector;
        var t = MascotMotion.Timing;
        Assert.Equal(v.GetProperty("all").GetProperty("float").GetProperty("period_ms").GetDouble(), t.FloatPeriodMs);
        Assert.Equal(v.GetProperty("all").GetProperty("breathe").GetProperty("scale").GetDouble(), t.BreatheScale);
        Assert.Equal(2, t.Rings);
        Assert.Equal(6, t.Dots);
        Assert.Equal("#41e0ff", t.RingColor);
        Assert.Equal("#45d98c", t.DotColor);
        Assert.Equal("#ffb347", t.GlowColor);
        Assert.Equal((56.0, 46.0), (t.ButtonPt, t.ButtonFacePt));
        Assert.Equal((220.0, 200.0), (t.CallFramePt, t.CallDrawnPt));
        // The face the button draws is the file's chat_button face, not 44 or 48.
        Assert.Equal(v.GetProperty("chat_button").GetProperty("face_pt").GetDouble(), t.ButtonFacePt);
        // Every state the file names is one this app draws, with its still.
        var states = v.GetProperty("states").EnumerateObject().Select(p => p.Name).ToList();
        foreach (var s in MascotMotion.All)
        {
            Assert.Contains(s.Key(), states);
            Assert.Equal($"docs/brand/mascot/{s.Still()}", v.GetProperty("stills").GetProperty(s.Key()).GetString());
        }
        Assert.Equal(MascotMotion.All.Length, states.Count);
    }

    [Fact]
    public void TheFloatFollowsThePxRule()
    {
        var t = MascotMotion.Timing;
        Assert.True(Close(t.FloatPx(46), 3));
        Assert.True(Close(t.FloatPx(200), 8));
        Assert.True(Math.Abs(t.FloatPx(44) - 2.87) < 0.01);
        Assert.True(Close(t.FloatPx(120), 3 + 74.0 * 5 / 154));
        Assert.True(Close(t.FloatPx(400), 16));
        Assert.True(Close(t.BouncePx(200), 14));
        Assert.True(Close(t.DotPx(200), 6));
        Assert.True(Close(t.DotPx(10), 2));
        Assert.True(Close(t.RingStroke(46), 1));
        Assert.True(Close(t.RingStroke(200), 200.0 / 60));
    }

    [Fact]
    public void MotionReadsAsServedAndStillsWhenAnimationsAreOff()
    {
        Assert.Equal(Motion.Simple, MascotMotion.Of(null));
        Assert.Equal(Motion.Still, MascotMotion.Of("still"));
        Assert.Equal(Motion.Rich, MascotMotion.Of(" Rich "));
        Assert.Equal(Motion.Simple, MascotMotion.Of("sparkly"));
        Assert.Equal(Motion.Still, Motion.Simple.Shown(false));
        Assert.Equal(Motion.Simple, Motion.Rich.Shown(true));
        Assert.Equal(Motion.Still, Motion.Still.Shown(true));
        foreach (var s in MascotMotion.All)
            Assert.Same(MascotFrame.Rest, MascotMotion.Frame(s, Motion.Still, 46, 1234, 1600));
    }

    /// <summary>
    /// Under a screenshot's frozen clock a mascot that moves is drawn as simple, so every shot is the same, and one asked to
    /// stay still (a taf's row) stays still: a shot never draws a Needs-you glow the row doesn't have.
    /// </summary>
    [Fact]
    public void A_frozen_clock_keeps_a_still_mascot_still()
    {
        Assert.Equal(Motion.Still, Motion.Still.ShownFrozen());
        Assert.Equal(Motion.Simple, Motion.Simple.ShownFrozen());
        Assert.Equal(Motion.Simple, Motion.Rich.ShownFrozen());
        // Still's frame has no glow, rings or dots, where a frozen simple Needs you has its glow.
        var t = MascotMotion.Timing;
        var still = MascotMotion.Frame(MascotState.NeedsYou, Motion.Still.ShownFrozen(), 34, 0, t.RingPeriodMs);
        Assert.Null(still.Glow);
        Assert.NotNull(MascotMotion.Frame(MascotState.NeedsYou, Motion.Simple.ShownFrozen(), 34, 0, t.RingPeriodMs).Glow);
    }

    [Fact]
    public void IdleFloatsThreeLoopsThenRests()
    {
        var p = MascotMotion.Timing.FloatPeriodMs;
        var top = MascotMotion.Frame(Idle, Motion.Simple, 46, p / 2, 1600);
        Assert.True(Close(top.Dy, -3));
        Assert.True(Close(top.Scale, 1.03));
        Assert.False(top.Settled);
        var start = MascotMotion.Frame(Idle, Motion.Simple, 46, 0, 1600);
        Assert.True(Close(start.Dy, 0) && Close(start.Scale, 1));
        Assert.False(MascotMotion.Frame(Idle, Motion.Simple, 46, 3 * p - 1, 1600).Settled);
        Assert.True(MascotMotion.Frame(Idle, Motion.Simple, 46, 3 * p, 1600).Settled);
        Assert.True(MascotMotion.Frame(Idle, Motion.Simple, 46, MascotMotion.RestedAt(Idle), 1600).Settled);
    }

    [Fact]
    public void CallingPulsesTwoStaggeredRingsAndNeverSettles()
    {
        var f = MascotMotion.Frame(Calling, Motion.Simple, 200, 0, 1600);
        Assert.Single(f.Rings);
        Assert.True(Close(f.Rings[0].Scale, 0.9) && Close(f.Rings[0].Opacity, 0.55));
        f = MascotMotion.Frame(Calling, Motion.Simple, 200, 1200, 1600);
        Assert.Equal(2, f.Rings.Count);
        Assert.True(Close(f.Rings[0].Scale, 0.9 + 0.35 * 0.75));
        Assert.True(Close(f.Rings[1].Scale, 0.9 + 0.35 * 0.25));
        Assert.False(MascotMotion.Frame(Calling, Motion.Simple, 200, 60_000, 1600).Settled);
        var t = MascotMotion.Timing;
        Assert.Equal(1600, t.RingPeriodFor(0));
        Assert.Equal(1250, t.RingPeriodFor(0.5));
        Assert.Equal(900, t.RingPeriodFor(1));
    }

    [Fact]
    public void WorkingTurnsOnceInItsPeriod()
    {
        Assert.True(Close(MascotMotion.Frame(Working, Motion.Simple, 46, 600, 1600).DotsTurn!.Value, Math.PI / 2));
        Assert.True(Close(MascotMotion.Frame(Working, Motion.Simple, 46, 2400, 1600).DotsTurn!.Value, 0));
    }

    [Fact]
    public void NeedsYouGlowsBetweenItsTwoOpacities()
    {
        var lo = MascotMotion.Frame(MascotState.NeedsYou, Motion.Simple, 46, 0, 1600).Glow!.Value;
        var hi = MascotMotion.Frame(MascotState.NeedsYou, Motion.Simple, 46, 1500, 1600).Glow!.Value;
        Assert.True(Close(lo, 0.25) && Close(hi, 0.5));
    }

    [Fact]
    public void SuccessBouncesOnceWithAnOvershootThenRests()
    {
        var t = MascotMotion.Timing;
        var mid = MascotMotion.Frame(Success, Motion.Simple, 200, t.BounceMs / 2, 1600);
        Assert.True(Close(mid.Dy, -14));
        Assert.True(mid.Rings.Count == 0 && mid.Glow is null && mid.DotsTurn is null);
        // The rise overshoots its top before it settles there.
        var peak = Enumerable.Range(1, 349).Max(ms => -MascotMotion.Frame(Success, Motion.Simple, 200, ms, 1600).Dy);
        Assert.True(peak > 14);
        Assert.True(MascotMotion.Frame(Success, Motion.Simple, 200, t.BounceMs, 1600).Settled);
        Assert.Equal(Idle, MascotMotion.WhenSeenAgain(Success));
        Assert.Equal(Working, MascotMotion.WhenSeenAgain(Working));
    }

    [Fact]
    public void CubicBezierIsCss()
    {
        Assert.True(Close(MascotMotion.CubicBezier(0.42, 0, 1, 1, 0), 0));
        Assert.True(Close(MascotMotion.CubicBezier(0.42, 0, 1, 1, 1), 1));
        // Linear when the handles sit on the diagonal.
        Assert.True(Math.Abs(MascotMotion.CubicBezier(1.0 / 3, 1.0 / 3, 2.0 / 3, 2.0 / 3, 0.3) - 0.3) < 1e-6);
    }
}
