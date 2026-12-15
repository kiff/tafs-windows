using Tafs.Core.Voice;

namespace Tafs.Core.Tests.Voice;

/// <summary>
/// A call ends when the screen locks, as on the Mac, or when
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

    /// <summary>Going to sleep ends it, as on the Mac; waking, or the power changing, doesn't. Windows' own numbers (<c>PowerModes</c>).</summary>
    [Fact]
    public void Going_to_sleep_ends_the_call_and_waking_doesnt()
    {
        Assert.True(CallLock.Ends(PowerChange.Suspend));
        Assert.False(CallLock.Ends(PowerChange.Resume));
        Assert.False(CallLock.Ends(PowerChange.StatusChange));
        Assert.False(CallLock.Ends((PowerChange)42));
        Assert.Equal(1, (int)PowerChange.Resume);
        Assert.Equal(2, (int)PowerChange.StatusChange);
        Assert.Equal(3, (int)PowerChange.Suspend);
    }

    /// <summary>
    /// While Talk is starting a call (the microphone asked for, then tafs cloud), a lock or sleep is kept: the start's answer,
    /// when it comes, opens nothing. Coming back clears nothing: a new call is a new tap.
    /// </summary>
    [Fact]
    public void A_lock_while_starting_is_kept_until_the_answer()
    {
        var start = new StartLock();
        Assert.False(start.Locked);
        start.Heard(SessionChange.SessionUnlock);
        start.Heard(PowerChange.Resume);
        Assert.False(start.Locked);
        start.Heard(SessionChange.SessionLock);
        Assert.True(start.Locked);
        start.Heard(SessionChange.SessionUnlock);
        Assert.True(start.Locked, "unlocking doesn't bring the start back");

        var sleeping = new StartLock();
        sleeping.Heard(PowerChange.Suspend);
        Assert.True(sleeping.Locked);
        var switched = new StartLock();
        switched.Heard(SessionChange.ConsoleDisconnect);
        Assert.True(switched.Locked);
        var hidden = new StartLock();
        hidden.HeardOutOfView();
        Assert.True(hidden.Locked, "minimised or hidden while starting");
    }

    /// <summary>
    /// The window out of view ends a call, as on the Mac: minimised, or hidden. Behind another app it's still in view, so the
    /// call goes on.
    /// </summary>
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    public void Minimised_or_hidden_is_out_of_view(bool minimised, bool visible, bool outOfView) =>
        Assert.Equal(outOfView, CallLock.OutOfView(minimised, visible));

    /// <summary>The window says when it goes out of view, and reads it from the presenter and whether it's shown.</summary>
    [Fact]
    public void The_window_says_when_it_goes_out_of_view()
    {
        var main = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs")).Replace("\r\n", "\n");
        Assert.Contains("internal static event Action? HiddenChanged;", main);
        Assert.Contains("var hidden = Tafs.Core.Voice.CallLock.OutOfView(minimised, window.IsVisible);", main);
        var was = main.IndexOf("var was = Hidden;", StringComparison.Ordinal);
        var set = main.IndexOf("Hidden = hidden;", StringComparison.Ordinal);
        var told = main.IndexOf("if (was != hidden) HiddenChanged?.Invoke();", StringComparison.Ordinal);
        Assert.True(was >= 0 && was < set && set < told, "told once it changed");
    }

    /// <summary>
    /// The live call listens for the session and for sleep only while it lasts: from before its socket opens to its end,
    /// whatever ends it, so a page left behind holds no listener.
    /// </summary>
    [Fact]
    public void The_live_call_listens_only_while_it_lasts()
    {
        var run = Body(Talk(), "async Task RunCallAsync(");
        var dial = run.IndexOf("VoiceLink.ConnectAsync(", StringComparison.Ordinal);
        var @finally = run.IndexOf("finally", StringComparison.Ordinal);
        foreach (var (on, off) in new[]
                 {
                     ("Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;", "Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;"),
                     ("Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;", "Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;"),
                     ("MainWindow.HiddenChanged += OnWindowHidden;", "MainWindow.HiddenChanged -= OnWindowHidden;"),
                 })
        {
            var added = run.IndexOf(on, StringComparison.Ordinal);
            var removed = run.IndexOf(off, StringComparison.Ordinal);
            Assert.True(added >= 0 && added < dial, $"{on} before the socket opens");
            Assert.True(removed > @finally, $"{off} in finally, whatever ended it");
        }
    }

    /// <summary>
    /// A lock, the session leaving the screen, or sleep ends it as End call does: hangup sent (and no frame after it, as
    /// VoiceLinkTests' NoAudioGoesOutAfterEndCall and FramesWaitingAtEndCallNeverGoOut pin for the hangup token), the socket,
    /// microphone and speaker closed, the screen gone.
    /// </summary>
    [Fact]
    public void A_lock_or_sleep_ends_it_as_End_call_does()
    {
        var talk = Talk();
        var session = Body(talk, "void OnSessionSwitch(");
        Assert.Contains("if (!Tafs.Core.Voice.CallLock.Ends((Tafs.Core.Voice.SessionChange)(int)e.Reason)) return;", session);
        Assert.Contains("DispatcherQueue.TryEnqueue(EndCallForLock);", session);
        var power = Body(talk, "void OnPowerModeChanged(");
        Assert.Contains("if (!Tafs.Core.Voice.CallLock.Ends((Tafs.Core.Voice.PowerChange)(int)e.Mode)) return;", power);
        Assert.Contains("DispatcherQueue.TryEnqueue(EndCallForLock);", power);
        var window = Body(talk, "void OnWindowHidden(");
        Assert.Contains("if (!MainWindow.Hidden) return;", window);
        Assert.Contains("DispatcherQueue.TryEnqueue(EndCallForLock);", window);
        var end = Body(talk, "void EndCallForLock(");
        Assert.Contains("if (call is not { } c || c.Ended is not null) return;", end);
        var ended = end.IndexOf("c.EndHere(\"hangup\");", StringComparison.Ordinal);
        var cancelled = end.IndexOf("callHangup?.Cancel();", StringComparison.Ordinal);
        var closed = end.IndexOf("CloseCall();", StringComparison.Ordinal);
        Assert.True(ended >= 0 && ended < cancelled && cancelled < closed, "as End call: ended, hung up, closed");
        var project = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "Tafs.App.csproj"));
        Assert.Contains("<PackageReference Include=\"Microsoft.Win32.SystemEvents\"", project);
    }

    /// <summary>
    /// A tap on Talk listens from its start: a lock or sleep while the microphone or tafs cloud is asked is kept, the start's
    /// answer then opens nothing (no call screen, no socket, and the microphone opened for it closed), and the listeners go
    /// when the tap is done, whatever its end.
    /// </summary>
    [Fact]
    public void A_start_that_answers_after_a_lock_opens_nothing()
    {
        var talk = Talk();
        var tap = Body(talk, "async void OnTalk(");
        var kept = tap.IndexOf("startLock = new Tafs.Core.Voice.StartLock();", StringComparison.Ordinal);
        var onSession = tap.IndexOf("Microsoft.Win32.SystemEvents.SessionSwitch += OnStartSessionSwitch;", StringComparison.Ordinal);
        var onPower = tap.IndexOf("Microsoft.Win32.SystemEvents.PowerModeChanged += OnStartPowerModeChanged;", StringComparison.Ordinal);
        var mic = tap.IndexOf("VoiceAudio.OpenAsync()", StringComparison.Ordinal);
        var onWindow = tap.IndexOf("MainWindow.HiddenChanged += OnStartWindowHidden;", StringComparison.Ordinal);
        Assert.True(kept >= 0 && kept < onSession && onSession < mic && onPower >= 0 && onPower < mic && onWindow >= 0 && onWindow < mic,
            "listening before the microphone is asked");
        var last = tap.LastIndexOf("finally", StringComparison.Ordinal);
        Assert.True(tap.IndexOf("Microsoft.Win32.SystemEvents.SessionSwitch -= OnStartSessionSwitch;", StringComparison.Ordinal) > last);
        Assert.True(tap.IndexOf("Microsoft.Win32.SystemEvents.PowerModeChanged -= OnStartPowerModeChanged;", StringComparison.Ordinal) > last);
        Assert.True(tap.IndexOf("MainWindow.HiddenChanged -= OnStartWindowHidden;", StringComparison.Ordinal) > last);
        Assert.True(tap.IndexOf("startLock = null;", StringComparison.Ordinal) > last);
        // A start that opens nothing keeps no call, so the microphone opened for it is closed here, before the start's
        // listeners go.
        var asks = tap.IndexOf("await StartCallAsync(talk, id, mine, audio)", StringComparison.Ordinal);
        var closes = tap.IndexOf("finally", asks, StringComparison.Ordinal);
        var closed = tap.IndexOf("if (audio is not null && callAudio != audio) audio.Dispose();", StringComparison.Ordinal);
        Assert.True(asks >= 0 && closes > asks && closed > closes && closed < last, "the microphone closed when no call keeps it");
        Assert.Contains("if (MainWindow.Hidden) startLock?.HeardOutOfView();", Body(talk, "void OnStartWindowHidden("));
        Assert.Contains("startLock?.Heard((Tafs.Core.Voice.SessionChange)(int)e.Reason);", Body(talk, "void OnStartSessionSwitch("));
        Assert.Contains("startLock?.Heard((Tafs.Core.Voice.PowerChange)(int)e.Mode);", Body(talk, "void OnStartPowerModeChanged("));
        var start = Body(talk, "async Task<bool> StartCallAsync(");
        var asked = start.IndexOf("VoiceStart.AskWithinAsync(", StringComparison.Ordinal);
        var before = start.IndexOf("if (startLock?.Locked == true) return true;", StringComparison.Ordinal);
        var after = start.IndexOf("if (startLock?.Locked == true) return true;", asked, StringComparison.Ordinal);
        Assert.True(before >= 0 && before < asked, "a lock before the start asks nothing");
        Assert.True(after > asked && after < start.IndexOf("OpenCall(start);", StringComparison.Ordinal), "a lock before the answer opens nothing");
        // Between that check and the call's own listeners (OpenCall's pass), a lock is still the start's: read once more
        // once RunCallAsync has subscribed (before its first await).
        var run = start.IndexOf("_ = RunCallAsync(talk, start, audio, call!);", StringComparison.Ordinal);
        var again = start.IndexOf("if (startLock?.Locked == true || MainWindow.Hidden) EndCallForLock();", StringComparison.Ordinal);
        Assert.True(run >= 0 && again > run, "read again once the call listens");
        var runCall = Body(talk, "async Task RunCallAsync(");
        Assert.True(runCall.IndexOf("MainWindow.HiddenChanged += OnWindowHidden;", StringComparison.Ordinal)
            < runCall.IndexOf("await ", StringComparison.Ordinal), "the call listens before its first await");
    }
}
