using System.Text.Json;
using System.Text.RegularExpressions;
using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Contracts;

/// <summary>
/// The shared flow files at the pin (<c>shared/contracts/flows</c>): cases every app runs from its own tests, so two apps
/// that lay out a line differently fail CI instead of waiting for someone to read both. A case the file adds fails here
/// until this app does as it says, or until it's listed in <see cref="RtlGaps"/> with why.
/// </summary>
[Part("contracts")]
public class FlowsTests
{
    /// <summary>
    /// The <c>rtl-lines.json</c> cases this app doesn't lay out as the file says yet, each with why. Each must still fail
    /// here, so the change that closes one also takes it off this list.
    /// </summary>
    static readonly Dictionary<string, string> RtlGaps = new()
    {
        ["latin-paragraph-then-arabic-paragraph"] =
            "a line takes one reading order for all its paragraphs (App.ReadingOrder), so the Latin paragraph reads right to left too",
        ["arabic-paragraph-then-latin-paragraph"] =
            "a line takes one reading order for all its paragraphs (App.ReadingOrder), so the Latin paragraph reads right to left too",
    };

    /// <summary>A paragraph separator, bidi class B: U+000A, U+000D, U+001C–U+001E, U+0085 and U+2029.</summary>
    static readonly Regex EndsParagraph = new("[\n\r\u001C-\u001E\u0085\u2029]", RegexOptions.CultureInvariant);

    /// <summary>
    /// Whether each paragraph of the line reads right to left as this app lays it out. The app sets one reading order per
    /// line (<c>App.ReadingOrder</c>): the layout's direction when <see cref="Locale.TakesLayoutDirection"/> holds for the
    /// whole line, its own otherwise. So every paragraph of a line gets the line's answer, which is a paragraph's "mark".
    /// </summary>
    static List<bool> Marks(string line, string lang)
    {
        var whole = Locale.TakesLayoutDirection(line, Locale.RightToLeft(lang));
        return EndsParagraph.Split(line).Select(_ => whole).ToList();
    }

    [Fact]
    public void Right_to_left_lines_read_per_paragraph_as_the_file_says()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract("flows/rtl-lines.json")));
        var root = file.RootElement;
        Assert.Equal("rtl-lines", root.GetProperty("flow").GetString());
        var cases = root.GetProperty("cases").EnumerateArray().ToList();
        var ids = cases.Concat(root.GetProperty("open").EnumerateArray()).Select(c => c.GetProperty("id").GetString()!).ToList();
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        foreach (var gap in RtlGaps.Keys) Assert.True(ids.Contains(gap), $"{gap} is listed as a gap but the file has no such case");

        var failed = new List<string>();
        foreach (var c in cases)
        {
            var id = c.GetProperty("id").GetString()!;
            var line = c.GetProperty("line").GetString()!;
            var want = c.GetProperty("marks").EnumerateArray().Select(m => m.GetBoolean()).ToList();
            var drawn = Marks(line, c.GetProperty("lang").GetString()!);
            var meets = drawn.SequenceEqual(want);
            var gap = RtlGaps.ContainsKey(id);
            if (meets == gap)
                failed.Add(gap
                    ? $"{id}: this gap is closed, take it off RtlGaps"
                    : $"{id}: laid out as [{string.Join(", ", drawn)}], the file says [{string.Join(", ", want)}]");
        }
        Assert.True(failed.Count == 0, string.Join("\n", failed));
    }

    [Fact]
    public void The_open_right_to_left_cases_each_name_their_question()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract("flows/rtl-lines.json")));
        foreach (var c in file.RootElement.GetProperty("open").EnumerateArray())
            Assert.False(string.IsNullOrWhiteSpace(c.TryGetProperty("question", out var q) ? q.GetString() : null),
                c.GetProperty("id").GetString());
    }

    /// <summary>
    /// KIFF's answer to a sign-out as this app reads it: a status as it is, and <c>offline</c> (KIFF wasn't reached) as
    /// <c>0</c>, as <c>SessionStore.SignOutAsync</c> reads a request that didn't reach KIFF.
    /// </summary>
    static int Status(JsonElement kiff) => kiff.ValueKind switch
    {
        JsonValueKind.Number => kiff.GetInt32(),
        JsonValueKind.String when kiff.GetString() == "offline" => 0,
        _ => throw new InvalidDataException($"KIFF's answer is a status or \"offline\": {kiff}"),
    };

    /// <summary>
    /// Windows registers no alerts with tafs cloud, so it runs the <c>sign-out.json</c> cases with <c>alerts: none</c>: KIFF
    /// is asked, and its answer alone says whether this PC is signed out (<see cref="KeptSessions.Forgets"/>). One that
    /// isn't says why, never in English alone and never KIFF's own words.
    /// </summary>
    [Fact]
    public void Sign_out_follows_the_file_where_there_are_no_alerts_to_take_back()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract("flows/sign-out.json")));
        Assert.Equal("sign-out", file.RootElement.GetProperty("flow").GetString());
        var en = WordBook.Load(SharedFiles.Strings, "en");
        var ran = 0;
        foreach (var c in file.RootElement.GetProperty("cases").EnumerateArray())
        {
            if (c.GetProperty("given").GetProperty("alerts").GetString() != "none") continue;
            var id = c.GetProperty("id").GetString()!;
            var expect = c.GetProperty("expect");
            Assert.True(expect.GetProperty("kiff_asked").GetBoolean(), id);
            var status = Status(c.GetProperty("kiff"));
            Assert.True(expect.GetProperty("signed_out").GetBoolean() == KeptSessions.Forgets(SessionEnd.SignedOut, status), $"{id}: KIFF answered {status}");
            // A session KIFF refused, or an account deleted, is forgotten here whatever KIFF answers to the sign-out.
            Assert.True(KeptSessions.Forgets(SessionEnd.Refused, status), $"{id}: a refused session kept after KIFF answered {status}");
            Assert.True(KeptSessions.Forgets(SessionEnd.AccountDeleted, status), $"{id}: a deleted account's session kept after KIFF answered {status}");
            if (expect.TryGetProperty("says_why", out var why) && why.GetBoolean())
            {
                var line = KeptSessions.NotSignedOut(en, status);
                Assert.StartsWith(en.Get("common.didnt_go_through", ("what", en.Get("settings.sign_out")), ("why", "")).TrimEnd(), line);
                Assert.EndsWith(KiffErrors.Words(en, status), line);
            }
            ran++;
        }
        Assert.True(ran >= 5, $"the file's cases without alerts: {ran}");
    }

    /// <summary>
    /// Why a sign-out didn't end the session reads in each shipped language, with KIFF's answer in the app's own line for it:
    /// not reached, not allowed, or down.
    /// </summary>
    [Theory]
    [MemberData(nameof(Shipped))]
    public void A_sign_out_that_didnt_end_the_session_says_why_in_every_language(string language)
    {
        var w = WordBook.Load(SharedFiles.Strings, language);
        foreach (var status in new[] { 0, 403, 503 })
        {
            var line = KeptSessions.NotSignedOut(w, status);
            Assert.Contains(w.Get("settings.sign_out"), line, StringComparison.Ordinal);
            Assert.Contains(KiffErrors.Words(w, status), line, StringComparison.Ordinal);
            Assert.DoesNotContain("{", line, StringComparison.Ordinal);
        }
    }

    public static IEnumerable<object[]> Shipped() => WordBook.Shipped(SharedFiles.Strings).Select(l => new object[] { l });
}
