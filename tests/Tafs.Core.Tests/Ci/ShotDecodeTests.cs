namespace Tafs.Core.Tests.Ci;

/// <summary>
/// A step's picture is decoded on this PC only at a page's size: the receipt reads its width and height from the header
/// (<c>BitmapDecoder</c>, which decodes no pixels) and draws nothing wider or taller than <c>ChromeShots.Fits</c> allows, before
/// <c>BitmapImage</c> decodes it. The app builds only on Windows, so its source is read here.
/// </summary>
[Part("ci")]
public class ShotDecodeTests
{
    /// <summary>The receipt's step picture and the run watch's frame each read the picture's size, check it, rewind and only then
    /// decode, so a small file that claims a huge size is never decoded.</summary>
    [Theory]
    [InlineData("src/Tafs.App/ReceiptSheet.cs", "static async Task<bool> Drawn(Image image, byte[] bytes)", "return false;")]
    [InlineData("src/Tafs.App/RunWatchSheet.cs", "async Task PictureAsync(byte[] jpeg)", "return;")]
    public void A_step_picture_is_sized_before_it_is_decoded(string file, string signature, string refuse)
    {
        var code = RepoFiles.Read(file).Replace("\r\n", "\n");
        var at = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(at >= 0, signature);
        var body = code[at..code.IndexOf("\n    }\n", at, StringComparison.Ordinal)];
        var header = body.IndexOf("var header = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);", StringComparison.Ordinal);
        var fits = body.IndexOf($"if (!Tafs.Core.Kiff.ChromeShots.Fits(header.PixelWidth, header.PixelHeight)) {refuse}", StringComparison.Ordinal);
        var rewind = body.IndexOf("stream.Seek(0);", fits < 0 ? 0 : fits, StringComparison.Ordinal);
        var decode = body.IndexOf("await bitmap.SetSourceAsync(stream);", StringComparison.Ordinal);
        Assert.True(header >= 0 && header < fits && fits < rewind && rewind < decode, "size read, checked, stream rewound, then decoded");
        // Nothing else in the body decodes: the one decode is the one after the check.
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(body, @"SetSourceAsync\("));
    }

    /// <summary>A delivered picture, a file's or a taf card's, reads its size from its header, rewinds, and is decoded no wider than
    /// <c>PictureSize.DecodeWidth</c> says, set before the one decode.</summary>
    [Theory]
    [InlineData("src/Tafs.App/FilesPage.xaml.cs", "static async Task Draw(Image image, byte[] bytes)", "BoxWidth, Tafs.Core.Files.PictureSize.BoxHeight", "{ image.Visibility = Visibility.Collapsed; return; }")]
    [InlineData("src/Tafs.App/TafPage.Items.cs", "static async Task DrawThumbAsync(", "ThumbSide, Tafs.Core.Files.PictureSize.ThumbSide", "return;")]
    [InlineData("src/Tafs.App/TafPage.Items.cs", "static async Task DrawPictureAsync(", "BoxWidth, Tafs.Core.Files.PictureSize.BoxHeight", "return;")]
    public void A_delivered_picture_is_decoded_at_its_shown_size(string file, string signature, string box, string refuse)
    {
        var code = RepoFiles.Read(file).Replace("\r\n", "\n");
        var at = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(at >= 0, signature);
        var body = System.Text.RegularExpressions.Regex.Replace(code[at..code.IndexOf("\n    }\n", at, StringComparison.Ordinal)], @"\s+", " ");
        var header = body.IndexOf("var header = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);", StringComparison.Ordinal);
        var fits = body.IndexOf($"if (!Tafs.Core.Files.PictureSize.Fits(header.PixelWidth, header.PixelHeight)) {refuse}", StringComparison.Ordinal);
        var size = body.IndexOf($"var decode = Tafs.Core.Files.PictureSize.DecodeWidth(header.OrientedPixelWidth, header.OrientedPixelHeight, Tafs.Core.Files.PictureSize.{box});", StringComparison.Ordinal);
        var rewind = body.IndexOf("stream.Seek(0);", size < 0 ? 0 : size, StringComparison.Ordinal);
        var cap = body.IndexOf("if (decode > 0) bitmap.DecodePixelWidth = decode;", StringComparison.Ordinal);
        var decode = body.IndexOf("await bitmap.SetSourceAsync(stream);", StringComparison.Ordinal);
        Assert.True(header >= 0 && header < fits && fits < size && size < rewind && rewind < cap && cap < decode, "size read and checked, decode width set, then decoded");
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(body, @"SetSourceAsync\("));
    }
}
