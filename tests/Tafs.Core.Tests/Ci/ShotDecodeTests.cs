namespace Tafs.Core.Tests.Ci;

/// <summary>
/// A step's picture is decoded on this PC only at a page's size: the receipt reads its width and height from the header
/// (<c>BitmapDecoder</c>, which decodes no pixels) and draws nothing wider or taller than <c>ChromeShots.Fits</c> allows, before
/// <c>BitmapImage</c> decodes it. The app builds only on Windows, so its source is read here.
/// </summary>
[Part("ci")]
public class ShotDecodeTests
{
    [Fact]
    public void The_receipt_reads_a_pictures_size_before_it_decodes_it()
    {
        var code = RepoFiles.Read("src/Tafs.App/ReceiptSheet.cs").Replace("\r\n", "\n");
        var at = code.IndexOf("static async Task<bool> Drawn(Image image, byte[] bytes)", StringComparison.Ordinal);
        Assert.True(at >= 0, "Drawn");
        var body = code[at..code.IndexOf("\n    }\n", at, StringComparison.Ordinal)];
        var header = body.IndexOf("var header = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);", StringComparison.Ordinal);
        var fits = body.IndexOf("if (!Tafs.Core.Kiff.ChromeShots.Fits(header.PixelWidth, header.PixelHeight)) return false;", StringComparison.Ordinal);
        var rewind = body.IndexOf("stream.Seek(0);", fits < 0 ? 0 : fits, StringComparison.Ordinal);
        var decode = body.IndexOf("await bitmap.SetSourceAsync(stream);", StringComparison.Ordinal);
        Assert.True(header >= 0 && header < fits && fits < rewind && rewind < decode, "size read, checked, stream rewound, then decoded");
    }
}
