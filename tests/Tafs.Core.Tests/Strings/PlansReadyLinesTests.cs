using System.Text.RegularExpressions;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Strings;

/// <summary>
/// The lines Choose a plan and Get tafs ready read (app 1.2's <c>plans.*</c> and <c>ready.*</c>) are the word book's at the
/// pin, in every language the app ships, with the values English fills: nothing of the app's own English is left.
/// </summary>
[Part("strings")]
public partial class PlansReadyLinesTests
{
    /// <summary>Every 1.2 key a screen reads. The batch's <c>plans.buy_web</c> isn't one: each Buy is <c>billing.tier_on_web</c>.</summary>
    static readonly string[] Read =
    [
        "plans.per_thousand", "plans.what_you_get", "plans.choose_price", "plans.compare", "plans.current",
        "ready.title", "ready.progress", "ready.plan_why", "ready.alerts_why", "ready.app", "ready.app_why", "ready.job",
        "ready.job_why", "ready.card", "ready.card_why", "ready.review", "ready.optional", "ready.leaves", "ready.alerts_desktop",
        "ready.computer", "ready.watch",
    ];

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Value();

    static string[] Values(string line) => Value().Matches(line).Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal).ToArray();

    /// <summary>A language's raw lines for the 1.2 keys, as its <c>plans.json</c> and <c>ready.json</c> at the pin have them.</summary>
    static Dictionary<string, string> Raw(string lang)
    {
        // A regional variant ("pt-BR") holds only the lines that read differently there, over its base's (languages.json).
        var variants = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(SharedFiles.Strings, "languages.json")))
            .RootElement.TryGetProperty("variants", out var v) ? v : default;
        var all = variants.ValueKind == System.Text.Json.JsonValueKind.Object && variants.TryGetProperty(lang, out var b)
            ? Raw(b.GetString()!) : new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in new[] { "plans.json", "ready.json" })
        {
            var path = Path.Combine(SharedFiles.Strings, lang, file);
            if (!File.Exists(path)) continue;
            foreach (var line in System.Text.Json.JsonDocument.Parse(File.ReadAllText(path)).RootElement.EnumerateObject())
                all[line.Name] = line.Value.GetString()!;
        }
        return all;
    }

    [Fact]
    public void Every_line_read_is_in_every_shipped_language_with_english_s_values()
    {
        var en = Raw("en");
        var shipped = WordBook.Shipped(SharedFiles.Strings);
        Assert.True(shipped.Count >= 40, $"{shipped.Count} languages");
        foreach (var lang in shipped)
        {
            var raw = Raw(lang);
            var w = WordBook.Load(SharedFiles.Strings, lang);
            foreach (var key in Read)
            {
                Assert.True(w.Has(key), $"{lang}: {key}");
                Assert.True(raw.TryGetValue(key, out var line), $"{lang}: {key} isn't in its plans.json or ready.json");
                Assert.Equal(Values(en[key]), Values(line!));
            }
        }
    }

    [Fact]
    public void English_fills_by_name_as_the_screens_ask()
    {
        var en = WordBook.Load(SharedFiles.Strings, "en");
        Assert.Equal("Choose Solo Plus · €49 a month", en.Get("plans.choose_price", ("plan", "Solo Plus"), ("price", "€49")));
        Assert.Equal("€16.33 per 1,000 credits", en.Get("plans.per_thousand", ("price", "€16.33"), ("thousand", "1,000")));
        Assert.Equal("3 of 5 done", en.Get("ready.progress", ("done", "3"), ("total", "5")));
        Assert.Equal("Get tafs ready", en.Get("ready.title"));
        Assert.Equal("Current plan", en.Get("plans.current"));
    }

    [Fact]
    public void A_line_the_word_book_had_already_is_still_read_from_it()
    {
        var en = WordBook.Load(SharedFiles.Strings, "en");
        foreach (var key in new[] { "usage.choose_plan", "needs_you.turn_alerts", "chrome.pair", "common.choose", "connect.apps.connect",
                     "coach.start", "setup.open", "record.show", "record.hide", "billing.tier_on_web" })
            Assert.True(en.Has(key), key);
    }
}
