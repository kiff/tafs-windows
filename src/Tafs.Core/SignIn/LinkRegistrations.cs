namespace Tafs.Core.SignIn;

/// <summary>
/// The link registrations an earlier install left behind. Windows App SDK registers tafs' schemes (<c>tafs</c>,
/// <c>dev.kiff.tafs</c>) for an unpackaged app by the exe's path, one <c>App.&lt;hash&gt;.Protocol</c> class per path. The
/// installer puts each version in its own folder and removes the old one, so every update left a class whose exe is gone.
/// With more than one, Windows asks which app opens KIFF's way back after its sign-in, and a gone one opens nothing.
/// </summary>
public static class LinkRegistrations
{
    /// <summary>The exe a class's open command runs: its quoted path, or the path up to <c>.exe</c>; null when it names none.</summary>
    public static string? ExeOf(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        var c = command.Trim();
        if (c.StartsWith('"'))
        {
            var end = c.IndexOf('"', 1);
            return end > 1 ? c[1..end] : null;
        }
        var exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? c[..(exe + 4)] : null;
    }

    /// <summary>
    /// A Windows path's last part, split at <c>\</c> or <c>/</c> whatever the machine reading it: <c>Path.GetFileName</c>
    /// splits only at the running system's own separators, so on Linux it gave back the whole Windows path.
    /// </summary>
    public static string FileName(string path) => path[(path.LastIndexOfAny(['\\', '/']) + 1)..];

    /// <summary>One registration as this user's classes hold it: its class's application name, and its open command.</summary>
    public sealed record Registration(string? ApplicationName, string? Command);

    /// <summary>
    /// The exes of the tafs registrations to take back: each class Windows App SDK wrote for tafs (its application name
    /// <c>tafs</c> and its exe <c>Tafs.App.exe</c>, never another app's), not the one running (<paramref name="current"/>),
    /// and no longer on disk. Another tafs that still exists (a second copy, a build being tried) is left as it is.
    /// </summary>
    public static IReadOnlyList<string> Gone(IEnumerable<Registration> registrations, string? current, Func<string, bool> exists)
    {
        var gone = new List<string>();
        foreach (var (name, command) in registrations)
        {
            if (!string.Equals(name, "tafs", StringComparison.Ordinal)) continue;
            var exe = ExeOf(command);
            if (exe is null || !string.Equals(FileName(exe), "Tafs.App.exe", StringComparison.OrdinalIgnoreCase)) continue;
            if (current is not null && string.Equals(exe, current, StringComparison.OrdinalIgnoreCase)) continue;
            if (exists(exe) || gone.Contains(exe, StringComparer.OrdinalIgnoreCase)) continue;
            gone.Add(exe);
        }
        return gone;
    }
}
