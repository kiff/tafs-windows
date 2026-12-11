using Tafs.Core.Taf;

namespace Tafs.Core.Tests.Voice;

/// <summary>
/// The call made small (docs/voice.md, "The call made small"): read from the app's own files, since the WinUI app builds only
/// on Windows. Each check is a line the bar can't work without.
/// </summary>
[Part("record")]
public class CallBarTests
{
    static string Talk() => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.Talk.cs")).Replace("\r\n", "\n");

    static string Body(string code, string signature)
    {
        var at = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(at >= 0, signature);
        return code[at..code.IndexOf("\n    }\n", at, StringComparison.Ordinal)];
    }

    [Fact]
    public void TheChatAtItsNewestTakesTalksRoomIn()
    {
        // Talk's room comes once the voice read is in, after the chat landed at its newest: a chat at its end goes back to it,
        // once laid out, and a pinned message keeps its place.
        var show = Body(Talk(), "    void ShowTalk()\n");
        Assert.Contains("if (ChatPane.Margin.Bottom != room)", show);
        Assert.Contains("var atEnd = PageScroll.VerticalOffset >= PageScroll.ScrollableHeight - 24;", show);
        Assert.True(show.IndexOf("var atEnd", StringComparison.Ordinal) < show.IndexOf("ChatPane.Margin = new Thickness(0, 0, 0, room);", StringComparison.Ordinal),
            "at the end is read before the room grows");
        Assert.Contains("if (drawn && atEnd && !Pinner.Holding)", show);
        Assert.Contains("PageScroll.ChangeView(null, PageScroll.ScrollableHeight, null, disableAnimation: true)", show);
    }

    /// <summary>
    /// The call bar's screenshots are of a connected call, as the mockup draws it: Listening… at 0:42 made small, and Muted at
    /// 0:58. No relay answers a screenshot, so without the state the bar reads Connecting… 0:00, and never Muted.
    /// </summary>
    [Fact]
    public void TheCallBarsScreenshotsAreOfAConnectedCall()
    {
        var start = Body(Talk(), "    async Task<bool> StartCallAsync(");
        var shot = start[start.IndexOf("if (talk.Shows is TalkScreen.CallSmall or TalkScreen.CallMuted)", StringComparison.Ordinal)..];
        Assert.Contains("call!.Take(new FromRelay.State(Doing.Listening));", shot);
        Assert.Contains("callSince = DateTime.UtcNow - TimeSpan.FromSeconds(talk.Shows == TalkScreen.CallMuted ? 58 : 42);", shot);
        Assert.True(shot.IndexOf("call!.Take(", StringComparison.Ordinal) < shot.IndexOf("MakeSmall();", StringComparison.Ordinal),
            "connected before the bar is drawn");
        // Connected, the status reads Muted while the microphone is off, and Listening… otherwise.
        var w = Tafs.Core.Words.WordBook.Load(Tafs.Core.Tests.Strings.SharedFiles.Strings, "en");
        var call = new Tafs.Core.Voice.Call();
        call.Take(new Tafs.Core.Voice.FromRelay.State(Tafs.Core.Voice.Doing.Listening));
        Assert.Equal(w.Get("voice.call.listening"), call.Status(w));
        call.Muted = true;
        Assert.Equal(w.Get("voice.call.muted"), call.Status(w));
    }

    /// <summary>The bar's status sits over the call's time, as the mockup draws it ("Listening…" over "0:42").</summary>
    [Fact]
    public void TheBarsTimeSitsUnderItsStatus()
    {
        var xaml = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.xaml")).Replace("\r\n", "\n");
        var at = xaml.IndexOf("<!-- The status over the call's time, as the mockup's bar. -->", StringComparison.Ordinal);
        Assert.True(at >= 0, "the status over the time");
        var stack = xaml[at..xaml.IndexOf("</StackPanel>", at, StringComparison.Ordinal)];
        Assert.Contains("<StackPanel Grid.Column=\"1\" VerticalAlignment=\"Center\">", stack);
        Assert.True(stack.IndexOf("x:Name=\"CallBarStatus\"", StringComparison.Ordinal) is >= 0 and var status
            && stack.IndexOf("x:Name=\"CallBarTime\"", StringComparison.Ordinal) > status, "the time under the status");
        Assert.DoesNotContain("Grid.Column", stack[stack.IndexOf("x:Name=\"CallBarStatus\"", StringComparison.Ordinal)..]);
    }

    /// <summary>
    /// Talk's face is the Calling still whatever the taf's state, with no rings and no bounce: the page never reads the taf's
    /// state or a result's arrival for it.
    /// </summary>
    [Fact]
    public void TalksFaceIsTheCallingStillWithNoRingsOrBounce()
    {
        var talk = Talk();
        var face = Body(talk, "    void ShowFace(bool drawn)\n");
        Assert.Contains("MascotMotion.TalkButtonFace)", face);
        Assert.Contains("Rings = false,", face);
        Assert.DoesNotContain("Show(", face);
        Assert.DoesNotContain("StateKey", talk);
        Assert.DoesNotContain("TalkFace(", talk);
        Assert.DoesNotContain("Success", talk);
        var view = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MascotView.cs"));
        Assert.Contains("if (Rings && i < f.Rings.Count)", view);
    }

    /// <summary>Talk is never drawn while a call is on, full screen or made small: the bar stands for the call.</summary>
    [Fact]
    public void TalkIsHiddenWhileACallIsOn() =>
        Assert.Contains("&& call is null", Body(Talk(), "    void ShowTalk()\n"));

    /// <summary>The chevron is drawn only once its name is in the app's words, so it's never a button with no name.</summary>
    [Fact]
    public void TheChevronIsDrawnOnlyWithItsName()
    {
        var open = Body(Talk(), "    void OpenCall(VoiceStart start)\n");
        Assert.Contains("""w.Has("voice.call.minimize")""", open);
        Assert.Contains("CallSmall.Visibility = string.IsNullOrWhiteSpace(small) ? Visibility.Collapsed : Visibility.Visible;", open);
    }

    /// <summary>Mute reaches the call's link (silence frames, the relay told), and the status says Muted.</summary>
    [Fact]
    public void MuteReachesTheMicrophoneAndTheStatus()
    {
        var talk = Talk();
        Assert.Contains("muted: () => micMuted", talk);
        var set = Body(talk, "    void SetMuted(bool muted)\n");
        Assert.Contains("micMuted = muted;", set);
        Assert.Contains("call.Muted = muted;", set);
        // A new call, or one ended, starts unmuted.
        Assert.Contains("micMuted = false;", Body(talk, "    void OpenCall(VoiceStart start)\n"));
        Assert.Contains("micMuted = false;", Body(talk, "    void CloseCall()\n"));
    }

    /// <summary>The call made small keeps the call and reads the chat at its newest; each turn's end reads it again.</summary>
    [Fact]
    public void TheCallMadeSmallKeepsTheCallAndReadsTheChat()
    {
        var talk = Talk();
        var small = Body(talk, "    void MakeSmall()\n");
        Assert.DoesNotContain("EndHere", small);
        Assert.DoesNotContain("callHangup", small);
        Assert.Contains("landing.CallMadeSmall();", small);
        Assert.Contains("_ = LoadChatAsync();", small);
        Assert.Contains("Call.TurnEnded(before, c.Doing)", Body(talk, "    void OnHeard(Call c, Heard heard)\n"));
        // Ended, the bar goes with the call.
        Assert.Contains("HideCallBar();", Body(talk, "    void CloseCall()\n"));
    }

    [Fact]
    public void TheChatUnderTheBarLandsAtItsNewest()
    {
        var landing = new CallLanding();
        landing.CallMadeSmall();
        Assert.True(landing.Take(atEnd: false));
        Assert.False(landing.Take(atEnd: false));
    }

    /// <summary>CI screenshots the bar, and the bar muted, beside the call.</summary>
    [Fact]
    public void CiScreenshotsTheBarAndTheBarMuted()
    {
        var ci = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, ".github", "workflows", "ci.yml"));
        Assert.Contains("taf-talk-call taf-talk-call-small taf-talk-call-muted", ci);
        Assert.Contains("taf-talk|taf-talk-consent|taf-talk-call|taf-talk-call-small|taf-talk-call-muted)", ci);
        // Talk over a chat longer than the window, opened at its newest, so a shot shows where its last message ends.
        Assert.Contains(" taf-talk-long ", ci);
        Assert.Contains("taf-talk-long) python ci/taf-talk.py \"$RUNNER_TEMP/talk-long\" --long;", ci);
    }
}
