namespace Tafs.Core.Voice;

/// <summary>How this Windows session changed, in Windows' own numbers (<c>SessionSwitchReason</c>, <c>WTS_SESSION_*</c>).</summary>
public enum SessionChange
{
    ConsoleConnect = 1,
    ConsoleDisconnect = 2,
    RemoteConnect = 3,
    RemoteDisconnect = 4,
    SessionLogon = 5,
    SessionLogoff = 6,
    SessionLock = 7,
    SessionUnlock = 8,
    SessionRemoteControl = 9,
}

/// <summary>How the computer's power changed, in Windows' own numbers (<c>PowerModes</c>).</summary>
public enum PowerChange
{
    Resume = 1,
    StatusChange = 2,
    Suspend = 3,
}

/// <summary>
/// A call ends when the screen locks, as on the Mac, when this session leaves the screen (another person's session takes it,
/// a remote session drops, or it logs off), when the computer goes to sleep, or when the window goes out of view (minimised
/// or hidden, as on the Mac): a person away from the computer can't hear the voice or reach End call. Behind another app the
/// window is still in view, and the call goes on. Coming back starts nothing: a new call is a new tap on Talk.
/// </summary>
public static class CallLock
{
    /// <summary>The window is out of view: minimised, or not shown at all.</summary>
    public static bool OutOfView(bool minimised, bool visible) => minimised || !visible;

    public static bool Ends(SessionChange change) => change is SessionChange.SessionLock or SessionChange.ConsoleDisconnect
        or SessionChange.RemoteDisconnect or SessionChange.SessionLogoff;

    public static bool Ends(PowerChange change) => change is PowerChange.Suspend;
}

/// <summary>
/// A lock, sleep or the window out of view, heard while Talk is starting a call (the microphone asked for, then tafs cloud): kept, so the start's
/// answer, when it comes, opens nothing. Windows tells it on a thread of its own, hence the interlocked flag. Coming back
/// clears nothing.
/// </summary>
public sealed class StartLock
{
    int locked;

    public bool Locked => Volatile.Read(ref locked) == 1;

    public void Heard(SessionChange change)
    {
        if (CallLock.Ends(change)) Interlocked.Exchange(ref locked, 1);
    }

    public void Heard(PowerChange change)
    {
        if (CallLock.Ends(change)) Interlocked.Exchange(ref locked, 1);
    }

    /// <summary>The window went out of view (minimised or hidden) while starting.</summary>
    public void HeardOutOfView() => Interlocked.Exchange(ref locked, 1);
}
