namespace Tafs.Core.Ci;

/// <summary>
/// When a line that says itself as it changes is told to a screen reader: only once it's drawn, it and the panel showing it
/// are visible, a bar is open, and it has words. Kept apart from the app's WinUI types so each condition has its own test.
/// </summary>
public static class LiveLineRule
{
    /// <summary>Whether a change of the line is said now.</summary>
    /// <param name="loaded">The line is drawn in its page.</param>
    /// <param name="lineVisible">The line itself is visible.</param>
    /// <param name="panelVisible">The panel that shows it is visible; null where nothing but the line shows it.</param>
    /// <param name="closed">The line is a bar, and it's closed.</param>
    /// <param name="words">What it would say.</param>
    public static bool Heard(bool loaded, bool lineVisible, bool? panelVisible, bool closed, string? words) =>
        loaded && lineVisible && panelVisible != false && !closed && !string.IsNullOrWhiteSpace(words);
}
