namespace Tafs.Core.Files;

/// <summary>
/// The size a delivered picture is decoded at on this PC: no larger than the box it is shown in, at twice that for a sharp
/// picture on a high-density screen, and never larger than the picture itself. Its size is read from its header first, which
/// decodes no pixels, so a large picture shown small never takes its full size in memory.
/// </summary>
public static class PictureSize
{
    /// <summary>A delivered picture's box: at most 560 wide, as a file's PDF pages and a taf's cards are, and 320 tall.</summary>
    public const double BoxWidth = 560, BoxHeight = 320;

    /// <summary>A product's thumbnail on a taf's card: 64 by 64.</summary>
    public const double ThumbSide = 64;

    /// <summary>Pixels per shown point the picture keeps, as <see cref="DeliveredFiles.PdfPageWidth"/> is twice its 560.</summary>
    public const double Density = 2;

    /// <summary>
    /// The most pixels a delivered picture may have, as its header says: 64 Mi, 256 MB at four bytes each, past any phone's
    /// camera (50 MP is about 8160 × 6120). Its bytes are capped, but a few MB can still claim any size.
    /// </summary>
    public const ulong MaxPixels = 64UL * 1024 * 1024;

    /// <summary>Whether a picture of this size, read from its header before anything is decoded, is one to draw: it has a size,
    /// and no more than <see cref="MaxPixels"/>.</summary>
    public static bool Fits(uint width, uint height) => width > 0 && height > 0 && (ulong)width * height <= MaxPixels;

    /// <summary>
    /// The width to decode a picture of <paramref name="width"/> by <paramref name="height"/> pixels at, shown whole
    /// (uniformly scaled) in a box of <paramref name="boxWidth"/> by <paramref name="boxHeight"/>: the width it is shown at,
    /// times <see cref="Density"/>, rounded up, at least 1. 0 when that is the picture's own width or more, or when either size
    /// is 0 or the box isn't a size: then it is decoded as it is, never larger.
    /// </summary>
    public static int DecodeWidth(uint width, uint height, double boxWidth, double boxHeight)
    {
        if (width == 0 || height == 0 || !(boxWidth > 0) || !(boxHeight > 0) || !double.IsFinite(boxWidth) || !double.IsFinite(boxHeight)) return 0;
        var shown = Math.Min(Math.Min(boxWidth / width, boxHeight / height), 1);
        var decode = Math.Max(1, Math.Ceiling(width * shown * Density));
        return decode >= width ? 0 : (int)decode;
    }
}
