using System.Text.Json;
using System.Text.RegularExpressions;
using Tafs.Core.Kiff;
using Tafs.Core.SignIn;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;
using static Tafs.Core.Tests.Contracts.FlowKeys;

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
    /// whole line. Otherwise the line reads from its own first strong character (<c>DetectFromContent</c>), in the text as
    /// drawn (<see cref="Locale.Drawn"/>, <c>App.Drawn</c>): a U+200F or U+061C before any letter or U+200E turns it right to
    /// left. So every paragraph of a line gets the line's answer, which is a paragraph's "mark".
    /// </summary>
    static List<bool> Marks(string line, string lang)
    {
        var layout = Locale.RightToLeft(lang);
        var whole = Locale.TakesLayoutDirection(line, layout) || OpensRightToLeft(Locale.Drawn(line, layout));
        return EndsParagraph.Split(line).Select(_ => whole).ToList();
    }

    /// <summary>Whether the text's first strong character, a letter or a direction mark, is U+200F or U+061C.</summary>
    static bool OpensRightToLeft(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value is 0x200F or 0x061C) return true;
            if (rune.Value == 0x200E || System.Text.Rune.IsLetter(rune)) return false;
        }
        return false;
    }

    [Fact]
    public void Right_to_left_lines_read_per_paragraph_as_the_file_says()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract("flows/rtl-lines.json")));
        var root = file.RootElement;
        Assert.Equal("rtl-lines", root.GetProperty("flow").GetString());
        ReadsOnly(root, ["flow", "about", "rule", "cases", "open", "align"], "rtl-lines.json");
        var cases = root.GetProperty("cases").EnumerateArray().ToList();
        var ids = cases.Concat(root.GetProperty("open").EnumerateArray()).Select(c => c.GetProperty("id").GetString()!).ToList();
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        foreach (var gap in RtlGaps.Keys) Assert.True(ids.Contains(gap), $"{gap} is listed as a gap but the file has no such case");

        var failed = new List<string>();
        foreach (var c in cases)
        {
            var id = c.GetProperty("id").GetString()!;
            // found is where the line was seen laid out wrong, and why says why the case reads as it does: both for the
            // person reading a failure.
            ReadsOnly(c, ["id", "lang", "line", "marks", "found", "why"], id);
            if (c.TryGetProperty("why", out var why)) Assert.False(string.IsNullOrWhiteSpace(why.GetString()), $"{id}: an empty why");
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
        {
            ReadsOnly(c, ["id", "lang", "line", "question"], "rtl-lines.json open");
            Assert.False(string.IsNullOrWhiteSpace(c.TryGetProperty("question", out var q) ? q.GetString() : null),
                c.GetProperty("id").GetString());
        }
    }

    /// <summary>
    /// Which side a line sits on (<c>align</c>): the screen's language alone decides it. The app lays every page out in
    /// <see cref="Locale.RightToLeft"/> of that language (<c>App.Direction</c>), so a line laid out at its start sits at the
    /// right in a right-to-left language whatever its own letters. The line is read only to be sure each case has one.
    /// </summary>
    [Fact]
    public void A_line_sits_on_the_side_the_screen_language_says()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract("flows/rtl-lines.json")));
        var align = file.RootElement.GetProperty("align");
        ReadsOnly(align, ["about", "rule", "cases"], "rtl-lines.json align");
        var (right, left) = (0, 0);
        foreach (var c in align.GetProperty("cases").EnumerateArray())
        {
            var id = c.GetProperty("id").GetString()!;
            ReadsOnly(c, ["id", "lang", "line", "side", "found"], id);
            Assert.False(string.IsNullOrEmpty(c.GetProperty("line").GetString()), id);
            var isRight = c.GetProperty("side").GetString() switch
            {
                "right" => true,
                "left" => false,
                var other => throw new InvalidDataException($"{id}: a side this runner doesn't know: {other}"),
            };
            if (isRight) right++; else left++;
            Assert.True(Locale.RightToLeft(c.GetProperty("lang").GetString()!) == isRight, $"{id}: the screen's language puts the line on the other side");
        }
        Assert.True(right > 0 && left > 0, $"the file puts lines on both sides: {right} right, {left} left");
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
        ReadsOnly(file.RootElement, ["flow", "about", "rule", "cases"], "sign-out.json");
        var en = WordBook.Load(SharedFiles.Strings, "en");
        var ran = 0;
        foreach (var c in file.RootElement.GetProperty("cases").EnumerateArray())
        {
            var id = c.GetProperty("id").GetString()!;
            ReadsAll(c, ["id", "given", "kiff", "expect"], ["alerts", "anyway"],
                ["signed_out", "kiff_asked", "says_why", "asks", "alerts_registered_again"]);
            var alerts = c.GetProperty("given").GetProperty("alerts").GetString();
            if (alerts is "taken_back" or "not_taken_back") continue;
            Assert.True(alerts == "none", $"{id}: alerts this runner doesn't know: {alerts}");
            // The cases that take alerts back first are read only to be sure that what they add belongs to a device with alerts.
            Assert.False(c.GetProperty("given").TryGetProperty("anyway", out _), $"{id}: anyway on a case with no alerts");
            var expect = c.GetProperty("expect");
            foreach (var alertsOnly in new[] { "asks", "alerts_registered_again" })
                Assert.False(expect.TryGetProperty(alertsOnly, out _), $"{id}: {alertsOnly} on a case with no alerts");
            Assert.True(expect.GetProperty("kiff_asked").GetBoolean(), id);
            var status = Status(c.GetProperty("kiff"));
            Assert.True(expect.GetProperty("signed_out").GetBoolean() == KeptSessions.Forgets(SessionEnd.SignedOut, status), $"{id}: KIFF answered {status}");
            // A session KIFF refused, or an account deleted, is forgotten here whatever KIFF answers to the sign-out.
            Assert.True(KeptSessions.Forgets(SessionEnd.Refused, status), $"{id}: a refused session kept after KIFF answered {status}");
            Assert.True(KeptSessions.Forgets(SessionEnd.AccountDeleted, status), $"{id}: a deleted account's session kept after KIFF answered {status}");
            var saysWhy = expect.TryGetProperty("says_why", out var why) && why.GetBoolean();
            Assert.True(saysWhy == !KeptSessions.Forgets(SessionEnd.SignedOut, status), $"{id}: says_why on a PC that {(saysWhy ? "is signed out" : "stays signed in")}");
            if (saysWhy)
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

    /// <summary>
    /// tafs cloud's answer to the welcome's read, as the app gets it: a status and body go through
    /// <see cref="CloudRead.Answered"/> (the app's own read), "offline" is <see cref="CloudRead.Unreached"/>, and "late" is no
    /// read at all, as <c>MainWindow.Celebrate</c> has it once <see cref="Welcome.Wait"/> has passed.
    /// </summary>
    static CloudRead? WelcomeRead(WordBook w, JsonElement answer) => answer.ValueKind switch
    {
        JsonValueKind.Object => CloudRead.Answered(w, answer.GetProperty("status").GetInt32(), answer.GetProperty("body").GetRawText()),
        JsonValueKind.String when answer.GetString() == "offline" => CloudRead.Unreached(w),
        JsonValueKind.String when answer.GetString() == "late" => null,
        _ => throw new InvalidDataException($"welcome.json: an answer this runner doesn't know: {answer.GetRawText()}"),
    };

    static Welcome.Next WelcomeNext(string next) => next switch
    {
        "celebrate" => Welcome.Next.Celebrate,
        "app" => Welcome.Next.App,
        "nothing" => Welcome.Next.Nothing,
        _ => throw new InvalidDataException($"welcome.json: a next this runner doesn't know: {next}"),
    };

    /// <summary>
    /// The parts of <c>welcome.json</c> this app doesn't draw yet, each with why: it still shows the first pages it had. The
    /// change that draws one takes it off this list, and a part the file drops fails here too.
    /// </summary>
    static readonly Dictionary<string, string> WelcomeGaps = new()
    {
        ["pages"] = "the first pages, the Card's page and the fingerprint's are drawn from the file in a later version",
        ["first_card"] = "the page of a first taf's Card comes with them",
        ["yes"] = "so does the page about the fingerprint",
    };

    /// <summary>
    /// The first-run welcome follows <c>welcome.json</c>: what <see cref="Welcome.Decide"/> does with each of tafs cloud's
    /// answers, what Let's go sends, and the read that starts before the account's own load. A part of the file this runner
    /// doesn't read fails here, so a new kind of case is never skipped without a word.
    /// </summary>
    [Fact]
    public void The_welcome_follows_the_file()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract("flows/welcome.json")));
        var root = file.RootElement;
        Assert.Equal("welcome", root.GetProperty("flow").GetString());
        ReadsOnly(root, ["flow", "about", "rule", "decided_within_ms", "reads", "lets_go", "starts", "open", .. WelcomeGaps.Keys], "welcome.json");
        foreach (var gap in WelcomeGaps.Keys) Assert.True(root.TryGetProperty(gap, out _), $"{gap} is listed as a gap but the file has no such part");
        Assert.True(Welcome.Wait <= TimeSpan.FromMilliseconds(root.GetProperty("decided_within_ms").GetInt32()), $"waits {Welcome.Wait}");
        var w = WordBook.Load(SharedFiles.Strings, "en");

        var reads = 0;
        foreach (var c in root.GetProperty("reads").EnumerateArray().Concat(root.GetProperty("starts").EnumerateArray()))
        {
            var id = c.GetProperty("id").GetString();
            var given = c.GetProperty("given");
            ReadsAll(c, ["id", "given", "expect"], ["answer", "same_session", "account_load"], ["next", "decided_before_account_load"]);
            // A start this app knows: the account's own load held while the read answers, and the welcome decided first.
            if (given.TryGetProperty("account_load", out var load)) Assert.True(load.GetString() == "held", $"{id}: account_load {load}");
            if (c.GetProperty("expect").TryGetProperty("decided_before_account_load", out var first)) Assert.True(first.GetBoolean(), id);
            var read = WelcomeRead(w, given.GetProperty("answer"));
            var next = Welcome.Decide(read, given.GetProperty("same_session").GetBoolean());
            Assert.True(WelcomeNext(c.GetProperty("expect").GetProperty("next").GetString()!) == next, $"{id}: {next}");
            // decided_before_account_load: MainWindow.Celebrate asks before UseSession starts the account's own load, and
            // decides from that read alone.
            reads++;
        }
        Assert.True(reads >= 11, $"the file's reads and starts: {reads}");

        var letsGo = 0;
        foreach (var c in root.GetProperty("lets_go").EnumerateArray())
        {
            var id = c.GetProperty("id").GetString();
            // given.answer is named but not read on purpose: the sheet closes whatever tafs cloud answers (below).
            ReadsAll(c, ["id", "given", "expect"], ["answer"], ["sends", "sheet_closes"]);
            ReadsOnly(c.GetProperty("expect").GetProperty("sends"), ["method", "path", "body"], $"{id} sends");
            var sends = c.GetProperty("expect").GetProperty("sends");
            Assert.True(sends.GetProperty("method").GetString() == "POST", id);
            Assert.True(sends.GetProperty("path").GetString() == Welcome.Path, id);
            using var body = JsonDocument.Parse(Welcome.SeenBody);
            Assert.True(JsonSerializer.Serialize(sends.GetProperty("body")) == JsonSerializer.Serialize(body.RootElement), id);
            // sheet_closes whatever tafs cloud answers: ConnectedPage.Done hides the sheet before it sends, and never reads
            // the answer.
            Assert.True(c.GetProperty("expect").GetProperty("sheet_closes").GetBoolean(), id);
            letsGo++;
        }
        Assert.True(letsGo >= 3, $"the file's Let's go cases: {letsGo}");

        foreach (var q in root.GetProperty("open").EnumerateArray())
        {
            ReadsOnly(q, ["id", "question"], "welcome.json open");
            Assert.False(string.IsNullOrWhiteSpace(q.GetProperty("question").GetString()), q.GetProperty("id").GetString());
        }
    }

    public static IEnumerable<object[]> Shipped() => WordBook.Shipped(SharedFiles.Strings).Select(l => new object[] { l });
}
