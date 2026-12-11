using System.Text;
using System.Text.Json;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Strings;

[Part("strings")]
public sealed class ServedWordsCacheTests : IDisposable
{
    readonly string folder = Path.Combine(Path.GetTempPath(), "served-cache-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    static byte[] Body(string json) => Encoding.UTF8.GetBytes(json);

    const string FrV7 = """{"lang": "fr", "version": "v7", "lines": {"home.title": "Accueil"}}""";

    [Fact]
    public void A_pack_for_the_language_asked_is_kept_and_read_at_the_next_open()
    {
        Assert.Null(ServedWordsCache.Load(folder, "fr"));
        Assert.Equal(ServedWordsCache.Outcome.Kept, ServedWordsCache.Answered(folder, "fr", 200, Body(FrV7)));

        var kept = ServedWordsCache.Load(folder, "fr");
        Assert.NotNull(kept);
        Assert.Equal(("fr", "v7"), (kept.Lang, kept.Version));
        Assert.Equal("Accueil", kept.Lines.GetProperty("home.title").GetString());
        Assert.Equal("\"v7\"", ServedWordsCache.IfNoneMatch(kept));
        Assert.False(File.Exists(Path.Combine(folder, "words-fr.json.new")));
    }

    [Fact]
    public void A_304_and_a_refusal_leave_the_kept_pack_as_it_is()
    {
        ServedWordsCache.Answered(folder, "fr", 200, Body(FrV7));
        var before = File.ReadAllBytes(Path.Combine(folder, "words-fr.json"));

        Assert.Equal(ServedWordsCache.Outcome.Unchanged, ServedWordsCache.Answered(folder, "fr", 304, []));
        Assert.Equal(ServedWordsCache.Outcome.Refused, ServedWordsCache.Answered(folder, "fr", 503, Body("""{"error": "busy"}""")));
        // A pack for the language asked, but not a 200: never kept.
        foreach (var status in new[] { 201, 203, 206, 301, 404, 500 })
            Assert.Equal(ServedWordsCache.Outcome.Refused, ServedWordsCache.Answered(folder, "fr", status,
                Body("""{"lang": "fr", "version": "v9", "lines": {"home.title": "Maison"}}""")));
        Assert.Equal(ServedWordsCache.Outcome.Refused, ServedWordsCache.Answered(folder, "fr", 200,
            Body("""{"lang": "de", "version": "v8", "lines": {}}""")));

        Assert.Equal(before, File.ReadAllBytes(Path.Combine(folder, "words-fr.json")));
        Assert.Equal("v7", ServedWordsCache.Load(folder, "fr")?.Version);
    }

    [Theory]
    [InlineData("""[]""")]
    [InlineData("""{"version": "v1", "lines": {}}""")]
    [InlineData("""{"lang": "fr", "lines": {}}""")]
    [InlineData("""{"lang": "fr", "version": "", "lines": {}}""")]
    [InlineData("""{"lang": "fr", "version": 7, "lines": {}}""")]
    [InlineData("""{"lang": "fr", "version": "v\"1", "lines": {}}""")]
    [InlineData("""{"lang": "fr", "version": "v 1", "lines": {}}""")]
    [InlineData("""{"lang": "fr", "version": "v\\1", "lines": {}}""")]
    [InlineData("""{"lang": "fr", "version": "v1", "lines": []}""")]
    [InlineData("""{"lang": "fr", "version": "v1"}""")]
    [InlineData("""{"lang": "FR", "version": "v1", "lines": {}}""")]
    public void What_isn_t_a_pack_for_the_language_asked_is_none(string json)
    {
        Assert.Null(ServedWordsCache.Read(JsonDocument.Parse(json).RootElement, "fr"));
        Assert.Equal(ServedWordsCache.Outcome.Refused, ServedWordsCache.Answered(folder, "fr", 200, Body(json)));
        Assert.False(File.Exists(Path.Combine(folder, "words-fr.json")));
    }

    [Fact]
    public void A_version_too_long_for_a_header_is_none() =>
        Assert.Null(ServedWordsCache.Read(JsonDocument.Parse("{\"lang\": \"fr\", \"version\": \"" + new string('a', 129) + "\", \"lines\": {}}").RootElement, "fr"));

    [Fact]
    public void A_kept_file_that_can_t_be_read_or_weighs_too_much_reads_as_none()
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "words-fr.json");
        File.WriteAllText(path, "{not json");
        Assert.Null(ServedWordsCache.Load(folder, "fr"));

        File.WriteAllText(path, FrV7.Replace("Accueil", new string('x', ServedWordsCache.MostBytes)));
        Assert.Null(ServedWordsCache.Load(folder, "fr"));
        Assert.Equal(ServedWordsCache.Outcome.Refused,
            ServedWordsCache.Answered(folder, "fr", 200, Body(FrV7.Replace("Accueil", new string('x', ServedWordsCache.MostBytes)))));
    }

    [Fact]
    public void Each_language_keeps_its_own_file_and_its_path_is_escaped()
    {
        ServedWordsCache.Answered(folder, "fr", 200, Body(FrV7));
        Assert.Null(ServedWordsCache.Load(folder, "de"));
        Assert.Equal("/v1/app/words?lang=pt-BR", ServedWordsCache.RequestPath("pt-BR"));
        Assert.Equal("/v1/app/words?lang=a%26b%3Dc", ServedWordsCache.RequestPath("a&b=c"));
        Assert.Null(ServedWordsCache.IfNoneMatch(null));
    }

    [Fact]
    public void An_ask_is_due_at_the_first_activation_then_once_an_hour()
    {
        var at = new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);
        Assert.True(ServedWordsCache.Due(null, at));
        Assert.False(ServedWordsCache.Due(at, at));
        Assert.False(ServedWordsCache.Due(at, at.AddMinutes(59)));
        Assert.True(ServedWordsCache.Due(at, at.AddHours(1)));
        // A clock set back never stops the asking.
        Assert.True(ServedWordsCache.Due(at, at.AddMinutes(-5)));
    }

    [Fact]
    public void The_open_lays_the_kept_pack_over_the_build_and_never_a_held_key()
    {
        var strings = Path.Combine(folder, "strings");
        Directory.CreateDirectory(Path.Combine(strings, "fr"));
        File.WriteAllText(Path.Combine(strings, "fr", "home.json"), """{ "home.title": "Accueil", "home.plain": "Vos tafs" }""");
        File.WriteAllText(Path.Combine(strings, "fr", "approval.json"), """{ "approval.sign": "Approuver" }""");
        File.WriteAllText(Path.Combine(strings, "held.json"), """{ "files": ["approval"] }""");
        var built = WordBook.Load(strings, "fr");

        Assert.Same(built, ServedWordsCache.AtOpen(built, folder, strings));

        ServedWordsCache.Answered(folder, "fr", 200,
            Body("""{"lang": "fr", "version": "v8", "lines": {"home.title": "Page d'accueil", "approval.sign": "Signer"}}"""));
        var opened = ServedWordsCache.AtOpen(built, folder, strings);
        Assert.Equal("Page d'accueil", opened.Get("home.title"));
        Assert.Equal("Vos tafs", opened.Get("home.plain"));
        Assert.Equal("Approuver", opened.Get("approval.sign"));
        Assert.Equal("Accueil", built.Get("home.title"));
    }

    /// <summary>
    /// A kept pack whose strings aren't text (an escaped lone surrogate) never stops the app opening: a line, a form or a
    /// key that can't be read keeps the build's line for that key alone, and the rest of the pack is laid over.
    /// </summary>
    [Fact]
    public void A_kept_pack_with_a_line_that_isnt_text_opens_with_the_builds_line()
    {
        var strings = Path.Combine(folder, "strings");
        Directory.CreateDirectory(Path.Combine(strings, "fr"));
        File.WriteAllText(Path.Combine(strings, "fr", "home.json"),
            """{ "home.title": "Accueil", "home.plain": "Vos tafs", "home.count": { "one": "{count} taf", "other": "{count} tafs" } }""");
        File.WriteAllText(Path.Combine(strings, "held.json"), """{ "files": ["approval"] }""");
        var built = WordBook.Load(strings, "fr");

        const string pack = """
            {"lang": "fr", "version": "v9", "lines": {
              "home.title": "Ac\ud800cueil",
              "home.count": { "one": "{count} t\ud800af", "other": "{count} tafs" },
              "home.\ud800": "x",
              "home.plain": "Les tafs"}}
            """;
        Assert.Equal(ServedWordsCache.Outcome.Kept, ServedWordsCache.Answered(folder, "fr", 200, Body(pack)));
        var opened = ServedWordsCache.AtOpen(built, folder, strings);
        Assert.Equal("Accueil", opened.Get("home.title"));
        Assert.Equal("1 taf", opened.Count("home.count", 1));
        Assert.Equal("Les tafs", opened.Get("home.plain"));

        var kept = ServedWordsCache.Load(folder, "fr")!;
        built.WithServed(kept.Lines, ServedWords.HeldList.None, out var said);
        Assert.Equal(ServedWords.Verdict.WrongShape, said["home.title"]);
        Assert.Equal(ServedWords.Verdict.WrongShape, said["home.count"]);
        Assert.Equal(ServedWords.Verdict.Taken, said["home.plain"]);
        Assert.Equal(3, said.Count);
    }

    [Fact]
    public void Anything_unforeseen_at_the_open_opens_with_the_build()
    {
        var strings = Path.Combine(folder, "strings");
        Directory.CreateDirectory(Path.Combine(strings, "fr"));
        File.WriteAllText(Path.Combine(strings, "fr", "home.json"), """{ "home.title": "Accueil" }""");
        var built = WordBook.Load(strings, "fr");
        // A folder no file can be in: the read fails with what no guard of the pack's foresees.
        Assert.Same(built, ServedWordsCache.AtOpen(built, "kept\0words", strings));
    }

    [Fact]
    public void A_version_or_language_that_isnt_text_is_no_pack()
    {
        Assert.Equal(ServedWordsCache.Outcome.Refused, ServedWordsCache.Answered(folder, "fr", 200,
            Body("""{"lang": "fr", "version": "v\ud800", "lines": {}}""")));
        Assert.Equal(ServedWordsCache.Outcome.Refused, ServedWordsCache.Answered(folder, "fr", 200,
            Body("""{"lang": "f\ud800", "version": "v9", "lines": {}}""")));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "words-fr.json"), """{"lang": "fr", "version": "v\ud800", "lines": {}}""");
        Assert.Null(ServedWordsCache.Load(folder, "fr"));
    }

    [Fact]
    public void A_held_list_whose_words_arent_text_holds_everything()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "held.json"), """{ "keys": ["home.\ud800"] }""");
        Assert.Equal(ServedWords.HeldList.Everything, ServedWords.HeldList.Read(folder));
    }

    static string App(string file) => File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file));

    /// <summary>
    /// The app opens with the kept pack laid over its words before the window is made, and a screenshot draws the build's
    /// own; it asks again on each activation, at most once an hour, never for a screenshot.
    /// </summary>
    [Fact]
    public void The_app_lays_the_kept_pack_at_launch_and_asks_on_each_return()
    {
        var app = App("App.xaml.cs");
        var opened = app.IndexOf("if (Option(\"--screenshot\") is null) Words = ServedWordsCache.AtOpen(Words, ServedWordsAsk.Folder, strings);", StringComparison.Ordinal);
        Assert.True(opened > 0);
        Assert.True(opened < app.IndexOf("window = new MainWindow(", StringComparison.Ordinal));
        Assert.Contains("if (screenshot is null) ServedWordsAsk.AskIfDue(App.Words.Language);", App("MainWindow.Order.cs"));
    }

    /// <summary>The ask goes to tafs cloud alone, with no session, follows no redirect, and reads no answer past the cap.</summary>
    [Fact]
    public void The_ask_carries_no_session_and_reads_at_most_the_cap()
    {
        var ask = App("ServedWordsAsk.cs");
        Assert.Contains("new HttpClientHandler { AllowAutoRedirect = false }", ask);
        Assert.Contains("BaseAddress = KeptSessions.TafsCloud,", ask);
        Assert.Contains("MaxResponseContentBufferSize = ServedWordsCache.MostBytes,", ask);
        Assert.Contains("if (!ServedWordsCache.Due(lastAsked, now)) return;", ask);
        Assert.DoesNotContain("Authorization", ask);
        Assert.DoesNotContain("Bearer", ask);
    }
}
