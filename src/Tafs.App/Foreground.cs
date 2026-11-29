using System.Runtime.InteropServices;

namespace Tafs.App;

/// <summary>
/// Bringing tafs's window to the front when the sign-in comes back to it (the browser opens dev.kiff.tafs:/oauth…, a new
/// tafs starts, hands the link to the running one and exits). Windows lets only the process the person last used take
/// the front, so the new one, which the browser just started, lets the running one have it first
/// (<see cref="AllowFor"/>), and the running one then restores and raises its window (<see cref="Bring"/>).
/// </summary>
static partial class Foreground
{
    /// <summary>Lets the running tafs (<paramref name="processId"/>) take the front, before this start hands it the link.</summary>
    public static void AllowFor(uint processId)
    {
        if (processId != 0) _ = AllowSetForegroundWindow(processId);
    }

    /// <summary>Restores the window if it's minimised, and raises it in front of the browser.</summary>
    public static void Bring(IntPtr window)
    {
        if (window == IntPtr.Zero) return;
        if (IsIconic(window)) _ = ShowWindow(window, SwRestore);
        _ = SetForegroundWindow(window);
    }

    const int SwRestore = 9;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(uint processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(IntPtr window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(IntPtr window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(IntPtr window, int command);
}
