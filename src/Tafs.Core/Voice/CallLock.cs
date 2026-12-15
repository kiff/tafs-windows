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

/// <summary>
/// A call ends when the screen locks, as on the Mac (DPIA 5 amendment 3, decision 1), or when this session leaves the screen
/// (another person's session takes it, a remote session drops, or it logs off): a person away from the computer can't hear the
/// voice or reach End call. Coming back starts nothing: a new call is a new tap on Talk.
/// </summary>
public static class CallLock
{
    public static bool Ends(SessionChange change) => change is SessionChange.SessionLock or SessionChange.ConsoleDisconnect
        or SessionChange.RemoteDisconnect or SessionChange.SessionLogoff;
}
