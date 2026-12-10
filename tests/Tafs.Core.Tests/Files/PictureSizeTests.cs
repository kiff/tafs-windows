using Tafs.Core.Files;

namespace Tafs.Core.Tests.Files;

/// <summary>A delivered picture is decoded at the size it's shown, twice over for a sharp screen, and never larger than itself.</summary>
[Part("record")]
public class PictureSizeTests
{
    [Theory]
    // A camera picture in a file's box: shown 320 tall, so about 427 wide, decoded at twice that.
    [InlineData(4000u, 3000u, PictureSize.BoxWidth, PictureSize.BoxHeight, 854)]
    // Three times larger, shown the same: decoded the same, so its size costs nothing more.
    [InlineData(12000u, 9000u, PictureSize.BoxWidth, PictureSize.BoxHeight, 854)]
    // A wide one is held by the box's width: 560, decoded at 1120.
    [InlineData(8000u, 1000u, PictureSize.BoxWidth, PictureSize.BoxHeight, 1120)]
    // A product's picture as a 64 thumbnail: 128.
    [InlineData(1000u, 1000u, PictureSize.ThumbSide, PictureSize.ThumbSide, 128)]
    [InlineData(100000u, 1u, PictureSize.ThumbSide, PictureSize.ThumbSide, 128)]
    // Smaller than twice its box, or than itself: decoded as it is, never larger.
    [InlineData(200u, 100u, PictureSize.BoxWidth, PictureSize.BoxHeight, 0)]
    [InlineData(600u, 300u, PictureSize.BoxWidth, PictureSize.BoxHeight, 0)]
    [InlineData(100u, 100u, PictureSize.ThumbSide, PictureSize.ThumbSide, 0)]
    [InlineData(1u, 100000u, PictureSize.ThumbSide, PictureSize.ThumbSide, 0)]
    // No size, or no box: as it is.
    [InlineData(0u, 3000u, PictureSize.BoxWidth, PictureSize.BoxHeight, 0)]
    [InlineData(4000u, 0u, PictureSize.BoxWidth, PictureSize.BoxHeight, 0)]
    [InlineData(4000u, 3000u, 0, PictureSize.BoxHeight, 0)]
    [InlineData(4000u, 3000u, double.NaN, PictureSize.BoxHeight, 0)]
    [InlineData(4000u, 3000u, PictureSize.BoxWidth, double.PositiveInfinity, 0)]
    public void A_picture_is_decoded_at_twice_its_shown_width_and_never_larger(uint width, uint height, double boxWidth, double boxHeight, int decode) =>
        Assert.Equal(decode, PictureSize.DecodeWidth(width, height, boxWidth, boxHeight));

    [Fact]
    public void The_decoded_width_never_passes_the_pictures_own()
    {
        foreach (var width in new uint[] { 1, 2, 63, 64, 127, 128, 129, 559, 560, 1119, 1120, 1121, 4000, 65535 })
            foreach (var height in new uint[] { 1, 2, 64, 320, 640, 641, 3000, 65535 })
            {
                var decode = PictureSize.DecodeWidth(width, height, PictureSize.BoxWidth, PictureSize.BoxHeight);
                Assert.InRange(decode, 0, (int)width - 1);
                Assert.True(decode == 0 || decode <= 2 * PictureSize.BoxWidth, $"{width}×{height} → {decode}");
            }
    }
}
