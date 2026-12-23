using Tafs.Core.Files;

namespace Tafs.Core.Tests.Files;

[Part("record")]
public sealed class SavedFileTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("tafs-saved").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public async Task A_save_puts_the_new_bytes_in_place_and_leaves_nothing_beside_them()
    {
        var path = Path.Combine(folder, "receipt.jpg");
        await SavedFile.WriteAsync(path, [1, 2, 3]);
        await SavedFile.WriteAsync(path, [4]);
        Assert.Equal([4], await File.ReadAllBytesAsync(path));
        Assert.Equal([path], Directory.GetFiles(folder));
    }

    [Fact]
    public async Task A_name_as_long_as_the_disk_takes_is_saved()
    {
        var path = Path.Combine(folder, new string('a', 246) + ".jpg");
        await SavedFile.WriteAsync(path, [1]);
        Assert.Equal([path], Directory.GetFiles(folder));
    }

    /// <summary>The file picked is open in another app, which lets nobody replace it: the save says so, and the file is as it was.</summary>
    [Fact]
    public async Task A_save_that_fails_leaves_the_file_that_was_there()
    {
        if (!OperatingSystem.IsWindows()) return;
        var path = Path.Combine(folder, "receipt.jpg");
        await File.WriteAllBytesAsync(path, [1, 2, 3]);
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            Assert.NotNull(await Xunit.Record.ExceptionAsync(() => SavedFile.WriteAsync(path, [4])));
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(path));
        Assert.Equal([path], Directory.GetFiles(folder));
    }
}
