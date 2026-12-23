namespace Tafs.Core.Files;

/// <summary>A file saved where the person picked, over the one that's there or as a new one.</summary>
public static class SavedFile
{
    /// <summary>
    /// The bytes written whole beside <paramref name="path"/> first, then put in its place in one step: a save that fails
    /// (a full disk, a file open elsewhere) throws, and leaves what was there as it was.
    /// </summary>
    public static async Task WriteAsync(string path, byte[] bytes)
    {
        var part = $"{path}.{Guid.NewGuid():N}.part";
        try
        {
            await File.WriteAllBytesAsync(part, bytes);
            File.Move(part, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(part); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }
}
