using System.Text;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Strings;

/// <summary>
/// Table B, B2i: words of only the other characters tafs cloud's own check counts as drawing nothing are no words, alone,
/// together or with spaces. Inside real words they're drawn as sent (B1h): an emoji keeps its variation selector.
/// </summary>
[Part("strings")]
public class B2iTests
{
    /// <summary>One of each B2i range's ends, as the row's reason sends them.</summary>
    [Theory]
    [InlineData(0x034F)]
    [InlineData(0x0600)]
    [InlineData(0x0605)]
    [InlineData(0x061C)]
    [InlineData(0x06DD)]
    [InlineData(0x070F)]
    [InlineData(0x0890)]
    [InlineData(0x0891)]
    [InlineData(0x08E2)]
    [InlineData(0x115F)]
    [InlineData(0x1160)]
    [InlineData(0x17B4)]
    [InlineData(0x17B5)]
    [InlineData(0x180B)]
    [InlineData(0x180D)]
    [InlineData(0x180F)]
    [InlineData(0x2800)]
    [InlineData(0x3164)]
    [InlineData(0xFE00)]
    [InlineData(0xFE0F)]
    [InlineData(0xFFA0)]
    [InlineData(0xFFF9)]
    [InlineData(0xFFFB)]
    [InlineData(0x110BD)]
    [InlineData(0x110CD)]
    [InlineData(0x13430)]
    [InlineData(0x1343F)]
    [InlineData(0x1BCA0)]
    [InlineData(0x1BCA3)]
    [InlineData(0x1D173)]
    [InlineData(0x1D17A)]
    public void WordsOfOnlyThisCharacterAreNoWords(int codePoint)
    {
        var c = new Rune(codePoint).ToString();
        Assert.False(ServedWords.Shows(c));
        Assert.False(ServedWords.Shows(" " + c + " "));
    }

    [Fact]
    public void WordsOfOnlyB2iCharactersTogetherAreNoWords() =>
        Assert.False(ServedWords.Shows("\u034F \u0600 \u115F\u1160\u17B4\u180B\u2800\u3164\uFE0F\uFFA0 \U000110BD\U0001D17A"));

    [Fact]
    public void InsideRealWordsTheyAreDrawnAsSent()
    {
        Assert.True(ServedWords.Shows("Ok\uFE0F \u3164"));
        Assert.True(ServedWords.Shows("\u2764\uFE0F"));
    }
}
