using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;
using static Tafs.Core.Taf.ItemPart;

namespace Tafs.Core.Tests.Taf;

/// <summary>
/// A taf's item cards laid out by the fields each item fills (the typed items mockup, <c>design/typed-items-mockup</c> frames 2
/// and 3; <see cref="TafItems.Layout"/>): the mockup's order on the card and opened, a card with each field missing, the outline
/// for an item that waits on the person, the steps' bar, and the picture's path. The items are the mockup's own, served as tafs
/// cloud serves an item (<c>tests/fixtures/taf-items-typed</c> and <c>taf-item-opened</c>).
/// </summary>
[Part("record")]
public class TafItemLayoutTests
{
    static JsonObject Typed(string name)
    {
        foreach (var dir in new[] { "taf-items-typed", "taf-item-opened" })
        {
            var f = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "tests", "fixtures", dir, "taf-items.json")))!;
            foreach (var s in f["scenarios"]!.AsArray())
                if (s?["name"]?.GetValue<string>() == name) return (JsonObject)s["served"]!.DeepClone();
        }
        throw new InvalidDataException($"no typed fixture {name}");
    }

    static ItemCard Card(JsonNode served) =>
        TafItems.Card(TafItems.Read(JsonDocument.Parse(served.ToJsonString()).RootElement) ?? throw new InvalidDataException("didn't read"));

    static ItemPart[] Parts(JsonNode served, bool opened) => [.. TafItems.Layout(Card(served), opened).Parts];

    /// <summary>One item that fills every field a card lays out: a note, a headline, a table, steps, facts and a link.</summary>
    static JsonObject Full()
    {
        var v = Typed("purchase");
        v["state"]!["note"] = new JsonObject { ["text"] = "Left at the door", ["by"] = "taf" };
        v["preview"] = Typed("weekly")["preview"]!.DeepClone();
        v["links"] = new JsonArray(new JsonObject { ["text"] = "Track it", ["host"] = "example.com", ["url"] = "https://example.com/t" });
        return v;
    }

    /// <summary>The card's layout follows the fields it fills (frame 2); opened (frame 3), every fact, then every step, then the
    /// links. A picture leads, right under the title and note, as a file's first page.</summary>
    [Fact]
    public void A_card_is_laid_out_by_the_fields_its_item_fills_in_the_mockups_order()
    {
        Assert.Equal([Head, Title, Note, Headline, Preview, Progress, Facts, Source], Parts(Full(), false));
        Assert.Equal([Head, Title, Note, Headline, Preview, Facts, Steps, Links, Source], Parts(Full(), true));
        Assert.Equal([Head, Title, Note, Preview, Headline, Facts, Steps, Links, Source], Parts(Typed("invoice"), true));
        Assert.Equal([Head, Title, Preview, Facts, Source], Parts(Typed("case"), false));
    }

    /// <summary>Each field taken off the full item takes off its part alone, and the item still reads.</summary>
    [Theory]
    [InlineData("headline", new[] { Headline })]
    [InlineData("preview", new[] { Preview })]
    [InlineData("steps", new[] { Progress, Steps })]
    [InlineData("facts", new[] { Facts })]
    [InlineData("links", new[] { Links })]
    [InlineData("note", new[] { Note })]
    public void A_card_with_each_field_missing_draws_without_that_part_alone(string field, ItemPart[] gone)
    {
        var v = Full();
        if (field == "note") ((JsonObject)v["state"]!).Remove("note");
        else v.Remove(field);
        foreach (var opened in new[] { false, true })
            Assert.Equal(Parts(Full(), opened).Where(p => !gone.Contains(p)), Parts(v, opened));
    }

    /// <summary>steps_line alone missing keeps the bar, with the current step's words alone.</summary>
    [Fact]
    public void A_bar_without_its_served_line_keeps_the_current_step()
    {
        var v = Full();
        v.Remove("steps_line");
        var bar = TafItems.Progress(Card(v))!;
        Assert.Null(bar.Line);
        Assert.Equal("Delivered", bar.Current?.Text);
    }

    /// <summary>An item that fills only a title and a state is today's card: its head, its title, its source.</summary>
    [Fact]
    public void An_item_with_only_a_title_and_a_state_is_todays_card()
    {
        var v = Full();
        foreach (var field in new[] { "headline", "preview", "steps", "steps_line", "facts", "links" }) v.Remove(field);
        ((JsonObject)v["state"]!).Remove("note");
        foreach (var opened in new[] { false, true }) Assert.Equal([Head, Title, Source], Parts(v, opened));
    }

    /// <summary>Only an item whose state's tone is <c>waiting_on_you</c> is outlined, here and across every fixture tafs cloud
    /// serves.</summary>
    [Fact]
    public void Only_an_item_that_waits_on_the_person_is_outlined()
    {
        static bool Outlined(JsonNode v) => TafItems.Layout(Card(v), false).Outlined;
        Assert.True(Outlined(Typed("case")));
        foreach (var name in new[] { "purchase", "weekly", "invoice" }) Assert.False(Outlined(Typed(name)), name);
        var f = JsonNode.Parse(File.ReadAllText(SharedFiles.Contract("items-fixtures.json")))!;
        foreach (var x in f["scenarios"]!.AsArray())
            Assert.Equal(x!["served"]!["state"]!["tone"]!.GetValue<string>() == "waiting_on_you", Outlined(x["served"]!));
    }

    /// <summary>The bar has a segment per step in its drawn tone, tafs cloud's <c>steps_line</c>, and the first step that isn't
    /// done; once every step is done, the line alone.</summary>
    [Fact]
    public void The_steps_fold_into_a_bar_with_the_served_line_and_the_current_step()
    {
        var bar = TafItems.Progress(Card(Typed("purchase")))!;
        Assert.Equal(["done", "done", "in_progress"], bar.Segments);
        Assert.Equal("2 of 3 done", bar.Line);
        Assert.Equal("Delivered", bar.Current?.Text);
        Assert.Null(TafItems.Progress(Card(Typed("invoice")))!.Current);
        var v = Typed("purchase");
        v["steps"]![2]!["state"]!["tone"] = "glowing";
        Assert.Equal("neutral", TafItems.Progress(Card(v))!.Segments[2]);
        Assert.Null(TafItems.Progress(Card(Typed("case"))));
    }

    /// <summary>A picture is read only from the path tafs cloud serves it at, its item's id read decoded as a URL parser reads it.</summary>
    [Theory]
    [InlineData("/v1/tafs/taf-aaaa0000000000000000/items/invoice%3AINV-2026-118/preview", true)]
    [InlineData("/v1/tafs/taf-f1c70000000000000000/items/run_result%3Aweekly-49/preview", true)]
    [InlineData("/v1/tafs/taf-a/items/a.b~c_d-e%20f/preview", true)]
    [InlineData("/v1/tafs/taf-a/items/x/preview/", false)]
    [InlineData("/v1/tafs/taf-a/items/../preview", false)]
    [InlineData("/v1/tafs/taf-a/items/x/thumb", false)]
    [InlineData("/v1/tafs/taf-a/../me/x/preview", false)]
    [InlineData("/v1/tafs//items/x/preview", false)]
    [InlineData("/v1/tafs/taf-a/items/x?y=1/preview", false)]
    [InlineData("https://shop.example/v1/tafs/taf-a/items/x/preview", false)]
    [InlineData("/v1/tafs/taf-a/items/x/preview#", false)]
    [InlineData("/v1/tafs/taf-a/items/%2e%2e/preview", false)]
    [InlineData("/v1/tafs/taf-a/items/%2E%2E/preview", false)]
    [InlineData("/v1/tafs/taf-a/items/.%2e/preview", false)]
    [InlineData("/v1/tafs/taf-a/items/%2e/preview", false)]
    [InlineData("/v1/tafs/taf-a/items/a%2Fb/preview", false)]
    [InlineData("/v1/tafs/taf-a/items/a%5Cb/preview", false)]
    [InlineData("/v1/tafs/taf-a/items/a%3Fb/preview", false)]
    [InlineData("/v1/tafs/taf-a/items/a%23b/preview", false)]
    [InlineData("/v1/tafs/taf-a/items/a%0Ab/preview", false)]
    [InlineData("/v1/tafs/taf-a/items/a%2/preview", false)]
    [InlineData("/v1/tafs/taf-a/items/a%zzb/preview", false)]
    [InlineData("/v1/tafs/taf-a/items/%ff/preview", false)]
    [InlineData("/v1/tafs/taf-a/items/a%+fb/preview", false)]
    public void A_picture_is_read_only_from_tafs_clouds_preview_path(string src, bool read) =>
        Assert.Equal(read, TafItems.PreviewPath(src));

    /// <summary>tafs cloud answers a preview with where its bytes are for a minute (<c>itemsRoute</c>): its url is read only when it's
    /// https with a host and no credentials, and an answer of bytes, a path or no url reads nothing.</summary>
    [Theory]
    [InlineData("""{"url":"https://s3.test/delivered/fil_1?signed","url_expires":"2026-11-19T08:00:00.000Z"}""", "https://s3.test/delivered/fil_1?signed")]
    [InlineData("""{"url":"http://s3.test/delivered/fil_1"}""", null)]
    [InlineData("""{"url":"https://user:pw@s3.test/fil_1"}""", null)]
    [InlineData("""{"url":"https://user@s3.test/fil_1"}""", null)]
    [InlineData("""{"url":"file:///etc/passwd"}""", null)]
    [InlineData("""{"url":"/v1/files/fil_1"}""", null)]
    [InlineData("""{"url":7}""", null)]
    [InlineData("""{"url_expires":"2026-11-19T08:00:00.000Z"}""", null)]
    [InlineData("\u0089PNG", null)]
    [InlineData("", null)]
    public void A_pictures_bytes_are_read_where_tafs_clouds_answer_says(string answer, string? url) =>
        Assert.Equal(url, TafItems.PreviewUrl(System.Text.Encoding.UTF8.GetBytes(answer))?.ToString());

    /// <summary>
    /// The picture preview as every app reads it (tafs's <c>vectors/item-preview.json</c>): each path is read or not as the vector
    /// says, each answer gives the vector's address or none, and a picture's own cap is the vector's <c>most_bytes</c>, never the
    /// file cap.
    /// </summary>
    [Fact]
    public void A_picture_preview_keeps_the_shared_vector()
    {
        var v = TafItems.PreviewVector;
        foreach (var path in v.GetProperty("paths").EnumerateArray())
            Assert.True(path.GetProperty("fetch").GetBoolean() == TafItems.PreviewPath(path.GetProperty("src").GetString()!),
                path.GetProperty("id").GetString());
        foreach (var answer in v.GetProperty("answers").EnumerateArray())
        {
            var url = answer.GetProperty("url") is { ValueKind: JsonValueKind.String } u ? u.GetString() : null;
            var body = System.Text.Encoding.UTF8.GetBytes(answer.GetProperty("body").GetString()!);
            Assert.True(url == TafItems.PreviewUrl(body)?.ToString(), answer.GetProperty("id").GetString());
        }
        Assert.Equal(v.GetProperty("most_bytes").GetInt64(), TafItems.PreviewMostBytes);
        Assert.NotEqual(Tafs.Core.Coach.Attachments.MostDownloaded, TafItems.PreviewMostBytes);
    }

    /// <summary>
    /// The card and the opened item are drawn from the layout alone, each with its own, and the app chooses no cut of the facts
    /// and never reorders the items, which come in tafs cloud's order. The picture is read only through the path check.
    /// </summary>
    [Fact]
    public void The_card_and_the_opened_item_are_drawn_from_the_layout_alone()
    {
        var code = string.Join('\n', File.ReadAllLines(Path.Combine(RepoFiles.Root, "src", "Tafs.App", "TafPage.Items.cs"))
            .Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
        Assert.Contains("var layout = TafItems.Layout(card, opened: false);", code);
        Assert.Contains("PartsInto(body, card, layout);", code);
        Assert.Contains("PartsInto(body, card, TafItems.Layout(card, opened: true));", code);
        Assert.Contains("layout.Outlined", code);
        Assert.Equal(3, code.Split("PartsInto(").Length - 1);
        Assert.Contains("if (TafItems.PreviewPath(p.Src) && PreviewBytes is { } read && PreviewFetch is { } fetch)", code);
        // The bearer goes once, to tafs cloud's preview path; the picture's bytes are read bare where its answer says.
        Assert.Contains("if (TafItems.PreviewUrl((await read(p.Src)).Raw) is not { } url) return;", code);
        Assert.Contains("if (await fetch(url) is not { Length: > 0 } bytes) return;", code);
        var draw = code[code.IndexOf("static async Task DrawPictureAsync(", StringComparison.Ordinal)..];
        draw = draw[..draw.IndexOf("\n    }\n", StringComparison.Ordinal)];
        Assert.Equal(1, draw.Split("await read(").Length - 1);
        Assert.Equal(1, draw.Split("await fetch(").Length - 1);
        var main = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs"));
        Assert.Contains("TafPage.PreviewFetch = FetchPictureAsync;", main);
        Assert.DoesNotContain("TafPage.PreviewFetch = FetchFileAsync;", main);
        static string Body(string main, string head)
        {
            var at = main[main.IndexOf(head, StringComparison.Ordinal)..];
            return at[..at.IndexOf("\n    }\n", StringComparison.Ordinal)];
        }
        var bare = Body(main, "static async Task<byte[]?> FetchFileAsync(Uri url)");
        var picture = Body(main, "static async Task<byte[]?> FetchPictureAsync(Uri url)");
        foreach (var never in new[] { "bearer", "Authorization", "Cookie", "KiffHttp", "ReadAsByteArrayAsync" })
        {
            Assert.DoesNotContain(never, bare);
            Assert.DoesNotContain(never, picture);
        }
        // Read through the one capped read: a file never more than a sent file may weigh (BareReadTests), a picture never more
        // than its own cap from the shared vector, never the file cap.
        Assert.Contains("DeliveredFiles.ReadBareAsync(FileFetch, url, Tafs.Core.Coach.Attachments.MostDownloaded)", bare);
        Assert.Contains("DeliveredFiles.ReadBareAsync(FileFetch, url, Tafs.Core.Taf.TafItems.PreviewMostBytes)", picture);
        Assert.DoesNotContain("MostDownloaded", picture);
        // No redirect followed; the build header goes only to tafs cloud (AppBuildTests), never to a file's host.
        Assert.Contains("static readonly HttpClient FileFetch = new(Tafs.Core.Account.AppBuild.Handler(new SocketsHttpHandler { AllowAutoRedirect = false }))", main);
        foreach (var never in new[] { "Facts.Take(", ".Take(4)", "OrderBy", ".Sort(", "Reverse(" })
            Assert.DoesNotContain(never, code);
    }
}
