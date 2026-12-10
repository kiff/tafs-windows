using System.Text;
using System.Text.Json;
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
}
