using System.Text.Json;
using Tafs.Core.Words;
using static Tafs.Core.Words.ServedWords.Verdict;

namespace Tafs.Core.Tests.Strings;

/// <summary>
/// Served words laid over the built-in lines one key at a time (<see cref="WordBook.WithServed"/>): each refusal keeps the
/// build's line for that key alone, and the rest of the pack is still taken.
/// </summary>
[Part("strings")]
public class ServedWordsTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("served-words").FullName;
    readonly WordBook book;

    public ServedWordsTests()
    {
        Directory.CreateDirectory(Path.Combine(root, "en"));
        File.WriteAllText(Path.Combine(root, "en", "home.json"), """
            {
              "home.hello": "Hello {name}",
              "home.whose": "{name|possessive} tafs",
              "home.plain": "Your tafs",
              "home.secret_code": "Your code",
              "home.help": "See [the guide](https://tafs.bot/help)",
              "home.mail": "Write to help@tafs.bot",
              "home.count": { "one": "{count} taf", "other": "{count} tafs" }
            }
            """);
        File.WriteAllText(Path.Combine(root, "en", "approval.json"), """{ "approval.sign": "Approve this Card" }""");
        File.WriteAllText(Path.Combine(root, "held.json"), """{ "files": ["approval"], "prefixes": ["home.secret_"], "keys": ["home.plain"] }""");
        book = WordBook.Load(root, "en");
    }

    public void Dispose() => Directory.Delete(root, true);

    (WordBook Book, IReadOnlyDictionary<string, ServedWords.Verdict> Said) Serve(string lines)
    {
        using var doc = JsonDocument.Parse(lines);
        var served = book.WithServed(doc.RootElement.Clone(), ServedWords.HeldList.Read(root), out var said);
        return (served, said);
    }

    [Fact]
    public void A_line_with_the_same_shape_is_taken()
    {
        var (b, said) = Serve("""{ "home.hello": "Hi {name}", "home.count": { "one": "{count} task", "other": "{count} tasks" } }""");
        Assert.Equal("Hi Rae", b.Get("home.hello", ("name", "Rae")));
        Assert.Equal("2 tasks", b.Count("home.count", 2));
        Assert.All(said.Values, v => Assert.Equal(Taken, v));
    }

    [Theory]
    [InlineData("home.hello", "\"Hi {who}\"", nameof(WrongPlaceholders))]
    [InlineData("home.hello", "\"Hi\"", nameof(WrongPlaceholders))]
    [InlineData("home.hello", "\"Hi {name} {name}\"", nameof(WrongPlaceholders))]
    [InlineData("home.hello", "\"Hi {name|possessive}\"", nameof(WrongPlaceholders))]
    [InlineData("home.whose", "\"{name} tafs\"", nameof(WrongPlaceholders))]
    [InlineData("home.hello", "\"Hi \\u200f{name}\"", nameof(NewControl))]
    [InlineData("home.hello", "\"Hi\\n{name}\"", nameof(NewControl))]
    [InlineData("home.hello", "\"Hi <b>{name}</b>\"", nameof(NewMarkup))]
    [InlineData("home.hello", "\"Hi [{name}](https://x.example)\"", nameof(NewMarkup))]
    [InlineData("home.hello", "\"Hi {name} &lt;3\"", nameof(NewMarkup))]
    [InlineData("home.hello", "\"Hi {name}, see https://x.example\"", nameof(NewAddress))]
    [InlineData("home.hello", "\"Hi {name}, see x-example.com\"", nameof(NewAddress))]
    [InlineData("home.hello", "\"Hi {name}, write to a@x.example\"", nameof(NewAddress))]
    [InlineData("home.hello", "\"Hi {name}, call +372 555 0100\"", nameof(NewAddress))]
    [InlineData("home.hello", "\"\"", nameof(Empty))]
    [InlineData("home.hello", "\" \\u200f \"", nameof(Empty))]
    [InlineData("home.hello", "{ \"other\": \"Hi {name}\" }", nameof(WrongShape))]
    [InlineData("home.count", "\"{count} tafs\"", nameof(WrongShape))]
    [InlineData("home.count", "{ \"other\": \"{count} tafs\" }", nameof(WrongForms))]
    [InlineData("home.count", "{ \"one\": \"{count} taf\", \"few\": \"{count} tafs\", \"other\": \"{count} tafs\" }", nameof(WrongForms))]
    [InlineData("home.count", "{ \"one\": \"one taf\", \"other\": \"{count} tafs\" }", nameof(WrongPlaceholders))]
    [InlineData("home.plain", "\"Your jobs\"", nameof(Held))]
    [InlineData("approval.sign", "\"Approve\"", nameof(Held))]
    [InlineData("home.secret_code", "\"The code\"", nameof(Held))]
    [InlineData("home.new", "\"Brand new\"", nameof(NotInBuild))]
    public void A_line_that_isnt_the_builds_shape_keeps_the_builds_line(string key, string line, string verdict)
    {
        var builtShape = book.ShapeOf(key);
        var (b, said) = Serve($$"""{ "{{key}}": {{line}}, "home.plain2": "x" }""");
        Assert.Equal(Enum.Parse<ServedWords.Verdict>(verdict), said[key]);
        if (builtShape is null) Assert.False(b.Has(key));
        else Assert.Equal(builtShape, b.ShapeOf(key));
    }

    [Fact]
    public void One_refused_line_doesnt_stop_the_rest_of_the_pack()
    {
        var (b, said) = Serve("""{ "home.hello": "Hi {who}", "home.whose": "{name|possessive} jobs" }""");
        Assert.Equal(WrongPlaceholders, said["home.hello"]);
        Assert.Equal("Hello Rae", b.Get("home.hello", ("name", "Rae")));
        Assert.Equal("Rae's jobs", b.Get("home.whose", ("name", "Rae")));
    }

    [Fact]
    public void Markup_or_an_address_the_built_line_already_has_may_stay()
    {
        var (b, said) = Serve("""{ "home.help": "Read [the guide](https://tafs.bot/help)", "home.mail": "Mail HELP@Tafs.bot" }""");
        Assert.Equal(Taken, said["home.help"]);
        Assert.Equal(Taken, said["home.mail"]);
        Assert.Equal("Mail HELP@Tafs.bot", b.Get("home.mail"));
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("[]")]
    [InlineData("""{ "keys": "home.hello" }""")]
    [InlineData("""{ "files": [3] }""")]
    public void A_held_list_that_cant_be_read_holds_everything(string held)
    {
        File.WriteAllText(Path.Combine(root, "held.json"), held);
        var (b, said) = Serve("""{ "home.hello": "Hi {name}", "home.mail": "Write to help@tafs.bot" }""");
        Assert.Equal(Held, said["home.hello"]);
        Assert.Equal(Held, said["home.mail"]);
        Assert.Equal("Hello Rae", b.Get("home.hello", ("name", "Rae")));
    }

    [Fact]
    public void No_held_list_holds_nothing()
    {
        File.Delete(Path.Combine(root, "held.json"));
        var (_, said) = Serve("""{ "approval.sign": "Approve the Card" }""");
        Assert.Equal(Taken, said["approval.sign"]);
    }

    [Fact]
    public void A_pack_that_isnt_an_object_changes_nothing()
    {
        var (b, said) = Serve("""["home.hello"]""");
        Assert.Empty(said);
        Assert.Equal("Hello Rae", b.Get("home.hello", ("name", "Rae")));
    }
}
