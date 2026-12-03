using System.Text.RegularExpressions;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Strings;

/// <summary>
/// The lines Choose a plan and Get tafs ready read before the word book has them: the word book's own once it does, and until
/// then English that fills the same values the word book's line does.
/// </summary>
[Part("strings")]
public partial class NewLinesTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    [GeneratedRegex(@"\{(\w+)")]
    private static partial Regex Value();

    [Fact]
    public void A_key_the_pin_has_reads_as_the_word_book_s_and_its_english_matches_it()
    {
        foreach (var (key, english) in NewLines.English)
        {
            Assert.Matches(@"^(plans|ready)\.[a-z_]+(\.[a-z_]+)?$", key);
            if (!En.Has(key)) continue;
            // Filled with each value's own name, the word book's English is this one.
            var values = Value().Matches(english).Select(m => (m.Groups[1].Value, "{" + m.Groups[1].Value + "}")).ToArray();
            Assert.Equal(english, En.Get(key, values));
            Assert.Equal(En.Get(key, values), NewLines.Get(En, key, values));
        }
    }

    [Fact]
    public void A_key_the_pin_lacks_reads_its_english_filled()
    {
        Assert.Equal("Choose Solo Plus · €49 a month", NewLines.Get(En, "plans.choose", ("plan", "Solo Plus"), ("price", "€49")));
        Assert.Equal("3 of 5 done", NewLines.Get(En, "ready.progress", ("done", "3"), ("total", "5")));
        Assert.All(NewLines.English.Values, e => Assert.DoesNotContain("|", e));
    }
}
