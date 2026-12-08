using System.Text.Json;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Strings;

/// <summary>
/// The right-to-left table every app reads (tafs's <c>contracts/unicode/bidi-r-al.json</c>), run through
/// <see cref="Locale.HoldsRightToLeft"/> at every range's ends and just outside them, so an off-by-one in the search, or a
/// library built with an older table than the shared one, fails here.
/// </summary>
[Part("strings")]
public class BidiTableTests
{
    static (int First, int Last)[] Ranges()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract(Path.Combine("unicode", "bidi-r-al.json"))));
        return json.RootElement.GetProperty("ranges").EnumerateArray().Select(r => (r[0].GetInt32(), r[1].GetInt32())).ToArray();
    }

    /// <summary>The direction marks are class R (U+200F) and AL (U+061C), but never decide a line.</summary>
    static bool Decides(int c) => c is not (0x200E or 0x200F or 0x061C);

    /// <summary>A code point a string can hold on its own: not a surrogate, and inside Unicode.</summary>
    static bool Scalar(int c) => c is >= 0 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF);

    [Fact]
    public void The_table_is_sorted_and_no_two_ranges_touch()
    {
        var ranges = Ranges();
        Assert.NotEmpty(ranges);
        Assert.All(ranges, r => Assert.True(r.First <= r.Last, $"{r.First:X}–{r.Last:X} runs backwards"));
        for (var i = 1; i < ranges.Length; i++)
            Assert.True(ranges[i].First > ranges[i - 1].Last + 1,
                $"{ranges[i - 1].First:X}–{ranges[i - 1].Last:X} and {ranges[i].First:X}–{ranges[i].Last:X} overlap or touch");
    }

    [Fact]
    public void Each_range_holds_right_to_left_at_both_ends_and_not_just_outside()
    {
        var checkedPoints = 0;
        foreach (var (first, last) in Ranges())
        {
            foreach (var inside in new[] { first, last }.Where(c => Decides(c) && Scalar(c)))
            {
                Assert.True(Locale.HoldsRightToLeft(char.ConvertFromUtf32(inside)), $"U+{inside:X4} is R or AL in the table");
                checkedPoints++;
            }
            foreach (var outside in new[] { first - 1, last + 1 }.Where(c => Decides(c) && Scalar(c)))
            {
                Assert.False(Locale.HoldsRightToLeft(char.ConvertFromUtf32(outside)), $"U+{outside:X4} is outside every range");
                checkedPoints++;
            }
        }
        Assert.True(checkedPoints > 200, $"only {checkedPoints} points checked");
    }
}
