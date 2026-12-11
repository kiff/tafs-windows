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
