using Tafs.Core.Voice;

namespace Tafs.Core.Tests.Voice;

/// <summary>
/// A call ends when the screen locks (DPIA 5 amendment 3, decision 1: the call ends on lock on Windows, as on the Mac), or when
/// this session leaves the screen: a person away from the computer can't hear the voice or reach End call. Read from the app's
/// own files where the WinUI app builds only on Windows.
/// </summary>
[Part("record")]
public class CallLockTests
{
    static string Talk() => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "TafPage.Talk.cs")).Replace("\r\n", "\n");

    static string Body(string code, string signature)
    {
        var at = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(at >= 0, signature);
        return code[at..code.IndexOf("\n    }\n", at, StringComparison.Ordinal)];
    }

    [Theory]
    [InlineData(SessionChange.SessionLock)]
    [InlineData(SessionChange.ConsoleDisconnect)]
    [InlineData(SessionChange.RemoteDisconnect)]
    [InlineData(SessionChange.SessionLogoff)]
    public void A_lock_or_the_session_leaving_the_screen_ends_the_call(SessionChange change) => Assert.True(CallLock.Ends(change));

    [Theory]
    [InlineData(SessionChange.SessionUnlock)]
    [InlineData(SessionChange.ConsoleConnect)]
    [InlineData(SessionChange.RemoteConnect)]
    [InlineData(SessionChange.SessionLogon)]
    [InlineData(SessionChange.SessionRemoteControl)]
    [InlineData((SessionChange)42)]
    public void Coming_back_or_anything_else_leaves_it(SessionChange change) => Assert.False(CallLock.Ends(change));

    /// <summary>Windows' own numbers (<c>SessionSwitchReason</c>, <c>WTS_SESSION_*</c>), so the app passes its reason as it comes.</summary>
    [Fact]
    public void Its_numbers_are_windows_own()
    {
        Assert.Equal(1, (int)SessionChange.ConsoleConnect);
        Assert.Equal(2, (int)SessionChange.ConsoleDisconnect);
        Assert.Equal(3, (int)SessionChange.RemoteConnect);
        Assert.Equal(4, (int)SessionChange.RemoteDisconnect);
        Assert.Equal(5, (int)SessionChange.SessionLogon);
        Assert.Equal(6, (int)SessionChange.SessionLogoff);
        Assert.Equal(7, (int)SessionChange.SessionLock);
        Assert.Equal(8, (int)SessionChange.SessionUnlock);
        Assert.Equal(9, (int)SessionChange.SessionRemoteControl);
    }

    /// <summary>
    /// The live call listens for the session only while it lasts: from its start to its end, whatever ends it, so a page left
    /// behind holds no listener.
    /// </summary>
    [Fact]
    public void The_live_call_listens_for_the_session_only_while_it_lasts()
    {
        var run = Body(Talk(), "async Task RunCallAsync(");
        var on = run.IndexOf("Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;", StringComparison.Ordinal);
        var dial = run.IndexOf("VoiceLink.ConnectAsync(", StringComparison.Ordinal);
        var off = run.IndexOf("Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;", StringComparison.Ordinal);
        var @finally = run.IndexOf("finally", StringComparison.Ordinal);
        Assert.True(on >= 0 && on < dial, "listening before the socket opens");
        Assert.True(off > @finally, "no longer listening in finally, whatever ended it");
    }

    /// <summary>A lock ends it as End call does: hangup sent, the socket, microphone and speaker closed, the screen gone.</summary>
    [Fact]
    public void A_lock_ends_it_as_End_call_does()
    {
        var talk = Talk();
        var handler = Body(talk, "void OnSessionSwitch(");
        Assert.Contains("if (!Tafs.Core.Voice.CallLock.Ends((Tafs.Core.Voice.SessionChange)(int)e.Reason)) return;", handler);
        // Windows raises it on a thread of its own: the call is ended on the page's.
        Assert.Contains("DispatcherQueue.TryEnqueue(", handler);
        Assert.Contains("c.EndHere(\"hangup\");", handler);
        Assert.Contains("callHangup?.Cancel();", handler);
        Assert.Contains("CloseCall();", handler);
        var project = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "Tafs.App.csproj"));
        Assert.Contains("<PackageReference Include=\"Microsoft.Win32.SystemEvents\"", project);
    }
}
