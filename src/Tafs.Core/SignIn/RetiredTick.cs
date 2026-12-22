namespace Tafs.Core.SignIn;

/// <summary>
/// The file in which tafs 1.2.3 to 1.2.28 kept the terms version last ticked on this PC, to show the welcome's box ticked
/// again. Only the person ticks it now, so nothing reads the file, and one left by those versions is removed at start.
/// </summary>
public static class RetiredTick
{
    public const string FileName = "terms-ticked";

    /// <summary>Removes the file from tafs's own <paramref name="folder"/>, and nothing else there.</summary>
    public static void Remove(string folder)
    {
        try { File.Delete(Path.Combine(folder, FileName)); }
        // No folder yet, or a file held by something else: nothing reads it, and the next start tries again.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
