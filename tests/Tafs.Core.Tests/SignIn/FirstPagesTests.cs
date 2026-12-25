using System.Text.Json;
using Tafs.Core.SignIn;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.SignIn;

/// <summary>The first screens, as the shared flow has them (contracts/flows/welcome.json).</summary>
[Part("pairing")]
public class FirstPagesTests
{
    static JsonElement Flow()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract("flows/welcome.json")));
        return file.RootElement.Clone();
    }

    public static IEnumerable<object[]> Shipped() => WordBook.Shipped(SharedFiles.Strings).Select(l => new object[] { l });

    [Fact]
    public void Two_pages_after_a_sign_in_then_Coach()
    {
        var first = FirstPages.At(FirstPages.When.SignedIn);
        Assert.Equal(["taf", "coach_page"], first.Select(p => p.Id));
        // Each leads to the next, and the last, like Skip on either, to Coach's box.
        Assert.Equal("coach_page", first[0].Go.To);
        Assert.Equal(FirstPages.Coach, first[1].Go.To);
        Assert.All(first, p => Assert.Equal(FirstPages.Coach, p.Leave.To));
        Assert.Equal("taf", first[1].Back);
        Assert.Equal(["person", "coach", "person"], first[1].Chat!.Select(c => c.From));
        Assert.Equal(["card"], FirstPages.At(FirstPages.When.FirstCard).Select(p => p.Id));
        Assert.Equal(["yes"], FirstPages.At(FirstPages.When.FirstYes).Select(p => p.Id));
    }

    /// <summary>The pages this library carries are the file's at the pin, none left out.</summary>
    [Fact]
    public void Every_page_of_the_file_is_carried_in_its_order() =>
        Assert.Equal(Flow().GetProperty("pages").GetProperty("order").EnumerateArray().Select(p => p.GetProperty("id").GetString()), FirstPages.All.Select(p => p.Id));

    [Fact]
    public void Every_button_leads_somewhere_that_is_there()
    {
        string[] ends = [FirstPages.Coach, FirstPages.Approve, FirstPages.Back];
        foreach (var p in FirstPages.All)
        {
            foreach (var to in p.Buttons.SelectMany(b => new[] { b.To, b.Read ?? b.To }))
                Assert.True(ends.Contains(to) || FirstPages.Of(to) is not null, $"{p.Id} leads to {to}");
            Assert.True(p.Back is null || FirstPages.Of(p.Back) is not null, p.Id);
        }
        Assert.All(ends, e => Assert.Null(FirstPages.Of(e)));
    }

    /// <summary>
    /// Attack: somebody new is asked for a fingerprint before they've been told what it is. No page but the one about the yes
    /// goes on to an approval, unless that one is read already.
    /// </summary>
    [Fact]
    public void Only_the_page_about_the_yes_goes_on_to_approve() =>
        Assert.All(FirstPages.All, p => Assert.Equal(p.When == FirstPages.When.FirstYes, p.Buttons.Any(b => b.Leads(yesRead: false) == FirstPages.Approve)));

    [Theory, MemberData(nameof(Shipped))]
    public void Every_page_reads_in_every_shipped_language(string language)
    {
        var w = WordBook.Load(SharedFiles.Strings, language);
        foreach (var p in FirstPages.All)
            foreach (var signer in Enum.GetValues<FirstPages.Signer>())
            {
                var words = p.Words(signer);
                Assert.NotEmpty(words.Body);
                var keys = new List<string?> { words.Title, words.Note?.Title, words.Note?.Body };
                keys.AddRange(words.Body);
                keys.AddRange(p.Chat?.Select(c => c.Words) ?? []);
                keys.AddRange(p.Buttons.Select(b => b.Words));
                Assert.All(keys.OfType<string>(), k => Assert.NotEmpty(w.Get(k)));
            }
    }

    [Fact]
    public void A_first_tafs_Card_has_its_page_as_the_file_says()
    {
        var cases = Flow().GetProperty("first_card").EnumerateArray().ToList();
        Assert.True(cases.Count >= 4);
        foreach (var c in cases)
        {
            var (given, expect) = (c.GetProperty("given"), c.GetProperty("expect"));
            var goes = FirstPages.CardGoes(given.GetProperty("tafs_approved").GetInt32(), given.GetProperty("yes_read").GetBoolean());
            Assert.Equal(expect.GetProperty("shows").GetBoolean(), goes is not null);
            Assert.Equal(expect.TryGetProperty("goes_to", out var to) ? to.GetString() : null, goes);
        }
    }

    /// <summary>
    /// The page about the yes shows unless tafs cloud says, whole, that it's read; its button alone says so, never Not now or
    /// a look at it by "Why?".
    /// </summary>
    [Fact]
    public void The_page_about_the_yes_shows_unless_tafs_cloud_says_its_read()
    {
        var w = WordBook.Load(SharedFiles.Strings, "en");
        var (reads, taps) = (0, 0);
        foreach (var c in Flow().GetProperty("yes").EnumerateArray())
        {
            var (id, given, expect) = (c.GetProperty("id").GetString(), c.GetProperty("given"), c.GetProperty("expect"));
            if (given.TryGetProperty("tapped", out var tapped))
            {
                taps++;
                if (tapped.GetString() != "go") { Assert.True(expect.GetProperty("sends").ValueKind == JsonValueKind.Null, id); continue; }
                Assert.Equal(Welcome.Path, expect.GetProperty("sends").GetProperty("path").GetString());
                using var body = JsonDocument.Parse(Welcome.YesSeenBody);
                Assert.Equal(JsonSerializer.Serialize(expect.GetProperty("sends").GetProperty("body")), JsonSerializer.Serialize(body.RootElement));
                continue;
            }
            reads++;
            var answer = given.GetProperty("answer");
            var read = answer.ValueKind == JsonValueKind.String ? CloudRead.Unreached(w)
                : CloudRead.Answered(w, answer.GetProperty("status").GetInt32(), answer.GetProperty("body").GetRawText());
            Assert.True(expect.GetProperty("shows").GetBoolean() == Welcome.YesShows(read), id);
        }
        Assert.True(reads >= 6 && taps >= 3, $"{reads} reads, {taps} taps");
        // No read at all is no answer, and an answer that isn't one reads as none.
        Assert.True(Welcome.YesShows(null));
        Assert.True(Welcome.YesShows(CloudRead.Answered(w, 200, """{"yes":false}""")));
    }
}
