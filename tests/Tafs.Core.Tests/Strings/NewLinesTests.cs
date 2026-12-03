using System.Text.Json;
using System.Text.RegularExpressions;
using Tafs.Core.Tests.Ci;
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

    /// <summary>The 1.2 batch's English (kiff/tafs#2645), as copied into <c>Strings/Ahead</c>.</summary>
    static Dictionary<string, string> Batch()
    {
        var all = new Dictionary<string, string>();
        foreach (var name in new[] { "plans.json", "ready.json" })
        {
            var path = Path.Combine(RepoFiles.Root, "tests", "Tafs.Core.Tests", "Strings", "Ahead", name);
            foreach (var line in JsonDocument.Parse(File.ReadAllText(path)).RootElement.EnumerateObject())
                all.Add(line.Name, line.Value.GetString()!);
        }
        return all;
    }

    [Fact]
    public void Each_english_is_the_1_2_batch_s_and_the_batch_has_no_key_left_out()
    {
        var batch = Batch();
        Assert.Equal(22, batch.Count);
        foreach (var (key, english) in batch)
        {
            // The batch's Buy on kiff.dev isn't read: each Buy is the word book's billing.tier_on_web (OfferingTests).
            if (key == "plans.buy_web") continue;
            Assert.True(NewLines.English.TryGetValue(key, out var ours), $"{key} isn't read ahead of the word book");
            Assert.Equal(english, ours);
        }
        // Every line kept here is the batch's: none of its own, none the batch dropped.
        Assert.Empty(NewLines.English.Keys.Where(k => !batch.ContainsKey(k)));
        Assert.Equal("Current plan", NewLines.English["plans.current"]);
        Assert.False(NewLines.English.ContainsKey("plans.a_month_vat"));
        Assert.False(NewLines.English.ContainsKey("plans.buy_web"));
        Assert.Equal(21, NewLines.English.Count);
    }

    [Fact]
    public void A_line_the_word_book_has_already_is_not_kept_twice()
    {
        // Titles, buttons and Show/Hide the pinned word book already has are read from it, never kept here.
        foreach (var key in new[] { "usage.choose_plan", "needs_you.turn_alerts", "chrome.pair", "common.choose", "connect.apps.connect",
                     "coach.start", "setup.open", "record.show", "record.hide" })
            Assert.True(En.Has(key), key);
        Assert.DoesNotContain(NewLines.English.Keys, k => k.Count(c => c == '.') > 1);
        Assert.DoesNotContain(NewLines.English.Values, e => e is "Show" or "Hide" or "Choose" or "Connect" or "Start" or "Open" or "Choose a plan" or "Turn on alerts");
    }

    [Fact]
    public void A_key_the_pin_lacks_reads_its_english_filled()
    {
        Assert.Equal("Choose Solo Plus · €49 a month", NewLines.Get(En, "plans.choose_price", ("plan", "Solo Plus"), ("price", "€49")));
        Assert.Equal("€16.33 per 1,000 credits", NewLines.Get(En, "plans.per_thousand", ("price", "€16.33"), ("thousand", "1,000")));
        Assert.Equal("3 of 5 done", NewLines.Get(En, "ready.progress", ("done", "3"), ("total", "5")));
        Assert.All(NewLines.English.Values, e => Assert.DoesNotContain("|", e));
    }
}
