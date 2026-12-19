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

    /// <summary>
    /// An ampersand that isn't an entity is text, as in tafs's reference: an entity is a name that starts with a letter, or
    /// a number, then a semicolon.
    /// </summary>
    [Theory]
    [InlineData("Hi {name} &1;")]
    [InlineData("Hi {name}, a&_b;")]
    [InlineData("Hi {name} & co")]
    public void An_ampersand_that_isnt_an_entity_is_text(string line)
    {
        var (b, said) = Serve(JsonSerializer.Serialize(new Dictionary<string, string> { ["home.hello"] = line }));
        Assert.Equal(Taken, said["home.hello"]);
        Assert.Equal(line.Replace("{name}", "Rae"), b.Get("home.hello", ("name", "Rae")));
    }

    [Theory]
    [InlineData("home.hello", "\"Hi {who}\"", nameof(WrongPlaceholders))]
    [InlineData("home.hello", "\"Hi\"", nameof(WrongPlaceholders))]
    [InlineData("home.hello", "\"Hi {name} {name}\"", nameof(WrongPlaceholders))]
    [InlineData("home.hello", "\"Hi {name|possessive}\"", nameof(WrongPlaceholders))]
    [InlineData("home.hello", "\"Hi {name} {first name}\"", nameof(WrongPlaceholders))]
    [InlineData("home.hello", "\"Hi { name }\"", nameof(WrongPlaceholders))]
    [InlineData("home.whose", "\"{name} tafs\"", nameof(WrongPlaceholders))]
    [InlineData("home.hello", "\"Hi \\u200f{name}\"", nameof(NewControl))]
    [InlineData("home.hello", "\"Hi\\n{name}\"", nameof(NewControl))]
    [InlineData("home.hello", "\"Hi \\udb40\\udc41{name}\"", nameof(NewControl))]
    [InlineData("home.hello", "\"Hi <b>{name}</b>\"", nameof(NewMarkup))]
    [InlineData("home.hello", "\"Hi [{name}](https://x.example)\"", nameof(NewMarkup))]
    [InlineData("home.hello", "\"Hi {name} &lt;3\"", nameof(NewMarkup))]
    [InlineData("home.hello", "\"Hi {name} &#x3c;3\"", nameof(NewMarkup))]
    [InlineData("home.hello", "\"Hi <b {name}\"", nameof(NewMarkup))]
    [InlineData("home.hello", "\"Hi {name} <!-- x -->\"", nameof(NewMarkup))]
    [InlineData("home.hello", "\"Hi {name}, see https://x.example\"", nameof(NewAddress))]
    [InlineData("home.hello", "\"Hi {name}, see x-example.com\"", nameof(NewAddress))]
    [InlineData("home.hello", "\"Hi {name}, write to a@x.example\"", nameof(NewAddress))]
    [InlineData("home.hello", "\"Hi {name}, call +372 555 0100\"", nameof(NewAddress))]
    [InlineData("home.hello", "\"\"", nameof(Empty))]
    [InlineData("home.hello", "\" \\u200f \"", nameof(Empty))]
    [InlineData("home.hello", "\" \\u3164 \\u2800 \"", nameof(Empty))] // only B2i's blank characters (a Hangul filler, the blank braille cell)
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
        var (b, said) = Serve("""{ "home.help": "Read [the guide](https://tafs.bot/help)", "home.mail": "Mail help@tafs.bot" }""");
        Assert.Equal(Taken, said["home.help"]);
        Assert.Equal(Taken, said["home.mail"]);
        Assert.Equal("Mail help@tafs.bot", b.Get("home.mail"));
    }

    /// <summary>An e-mail address is compared as written, as tafs's reference does: another case is another address.</summary>
    [Fact]
    public void An_address_in_another_case_is_another_address()
    {
        var (b, said) = Serve("""{ "home.mail": "Mail HELP@Tafs.bot" }""");
        Assert.Equal(NewAddress, said["home.mail"]);
        Assert.Equal("Write to help@tafs.bot", b.Get("home.mail"));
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
    public void No_held_list_holds_everything()
    {
        File.Delete(Path.Combine(root, "held.json"));
        var (b, said) = Serve("""{ "approval.sign": "Approve the Card", "home.hello": "Hi {name}" }""");
        Assert.Equal(Held, said["approval.sign"]);
        Assert.Equal(Held, said["home.hello"]);
        Assert.Equal("Hello Rae", b.Get("home.hello", ("name", "Rae")));
    }

    [Fact]
    public void A_pack_that_isnt_an_object_changes_nothing()
    {
        var (b, said) = Serve("""["home.hello"]""");
        Assert.Empty(said);
        Assert.Equal("Hello Rae", b.Get("home.hello", ("name", "Rae")));
    }

    /// <summary>
    /// Every case of tafs's <c>vectors/served-words.json</c>, the same in every app: a served line is shown exactly where the
    /// vector's <c>use</c> says, the build's own line (a plain line, a count's forms, or none), the served line and whether the
    /// key is held as each case gives them.
    /// </summary>
    [Fact]
    public void Every_case_of_the_shared_vector_is_shown_or_kept_as_it_says()
    {
        var v = JsonDocument.Parse(File.ReadAllText(Path.Combine(Tafs.Core.Tests.Ci.RepoFiles.Root, "shared", "vectors", "served-words.json"))).RootElement;
        var cases = v.GetProperty("cases").EnumerateArray().ToList();
        Assert.NotEmpty(cases);
        foreach (var c in cases)
        {
            var key = c.GetProperty("key").GetString()!;
            var built = c.GetProperty("built") switch
            {
                { ValueKind: JsonValueKind.String } t => new WordBook.Shape(t.GetString(), null),
                { ValueKind: JsonValueKind.Object } o => new WordBook.Shape(null,
                    o.EnumerateObject().ToDictionary(f => f.Name, f => f.Value.GetString()!)),
                _ => null,
            };
            var held = c.TryGetProperty("held", out var h) && h.ValueKind == JsonValueKind.True
                ? new ServedWords.HeldList(new HashSet<string>(), [], new HashSet<string> { key })
                : ServedWords.HeldList.None;
            var verdict = ServedWords.Check(key, c.GetProperty("served"), built, held);
            Assert.True(c.GetProperty("use").GetBoolean() == (verdict == Taken), $"{c.GetProperty("name").GetString()}: {verdict}");
        }
    }
    /// <summary>
    /// What's compared is what a person could follow, not how it's written: placeholders in another order, the build's
    /// domain in another case, and its phone number spaced another way are the build's own. Another number or domain isn't.
    /// </summary>
    [Theory]
    [InlineData("{a} sent {b}", "{b} was sent by {a}", true)]
    [InlineData("Visit tafs.bot", "Go to TAFS.Bot", true)]
    [InlineData("Call +33 1 23 45 67 89", "Ring +33 (1) 23-45-67-89", true)]
    [InlineData("Call +33 1 23 45 67 89", "Ring +33 1 23 45 67 80", false)]
    [InlineData("Visit tafs.bot", "Visit tafs.biz", false)]
    public void The_builds_own_placeholders_domain_and_phone_written_another_way_are_taken(string built, string served, bool taken)
    {
        var verdict = ServedWords.Check("home.x", JsonDocument.Parse(JsonSerializer.Serialize(served)).RootElement,
            new WordBook.Shape(built, null), ServedWords.HeldList.None);
        Assert.Equal(taken ? Taken : NewAddress, verdict);
    }
}
