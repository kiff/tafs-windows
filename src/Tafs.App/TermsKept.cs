namespace Tafs.App;

/// <summary>
/// The terms version this PC last signed in agreeing to, so the welcome's box comes back ticked for the same terms
/// (<c>Onboarding.TickedBefore</c>) and asks only the first time, or when they change. It's only what this PC saw ticked:
/// KIFF still gets the version with every sign-in and refuses an outdated one.
/// </summary>
static class TermsKept
{
    static readonly string File = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "tafs", "terms-ticked");

    /// <summary>The version kept, or null when none is.</summary>
    public static string? Read()
    {
        try { return System.IO.File.Exists(File) ? System.IO.File.ReadAllText(File).Trim() : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Kept once a sign-in agreeing to <paramref name="version"/> went through.</summary>
    public static void Remember(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            System.IO.File.WriteAllText(File, version.Trim());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
