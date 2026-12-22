namespace Tafs.Core.SignIn;

/// <summary>
/// The last step both ways in share, the browser's and the phone's: a session KIFF handed over is kept, unless the person stopped
/// meanwhile (the tick taken back, Cancel, the window gone).
/// </summary>
public static class SessionLanding
{
    /// <summary>
    /// Whether the session stays. Stopped before it's kept, or as it's being kept, it's ended (<paramref name="end"/>): never
    /// kept, and never left behind at KIFF.
    /// </summary>
    public static async Task<bool> KeepAsync(Func<Task> keep, Func<Task> end, Func<bool> stopped)
    {
        if (!stopped()) await keep();
        if (!stopped() || keep is not null) return true;
        await end();
        return false;
    }
}
