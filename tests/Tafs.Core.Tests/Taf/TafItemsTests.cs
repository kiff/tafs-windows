using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;

namespace Tafs.Core.Tests.Taf;

/// <summary>
/// A taf's items on Windows, against tafs cloud's own contract (<c>contracts/taf-item.json</c>) and its one fixture set
/// (<c>contracts/items-fixtures.json</c>, written by tafs cloud from a fixed seed): every served item reads and makes a generic
/// card; the same item with its kind and look renamed makes the same card; a newer tafs cloud's item falls back; and no
/// source reads an item's kind or look to choose a drawing.
/// </summary>
[Part("record")]
public class TafItemsTests
{
    static JsonNode File(string name) => JsonNode.Parse(System.IO.File.ReadAllText(SharedFiles.Contract(name)))!;

    /// <summary>Every item tafs cloud served in the fixtures, with its name and what it expects: the scenarios, the generated and
    /// hostile calls that were kept, the newer tafs cloud's items, and the right-to-left viewer's.</summary>
    static List<(string Name, JsonObject Served, string Expect)> Served()
    {
        var f = File("items-fixtures.json");
        var all = new List<(string, JsonObject, string)>();
        foreach (var group in new[] { "scenarios", "generated", "hostile", "served_only" })
            foreach (var x in f[group] as JsonArray ?? [])
                if (x?["served"] is JsonObject s)
                    all.Add(($"{group}: {x["name"]}", s, x["expect"]?.GetValue<string>() ?? "served"));
        foreach (var viewer in f["right_to_left"] as JsonArray ?? [])
            foreach (var x in viewer?["items"] as JsonArray ?? [])
                if (x?["served"] is JsonObject s)
                    all.Add(($"right_to_left: {x["name"]}", s, "served"));
        return all;
    }

    static TafItem Item(JsonNode served) =>
        TafItems.Read(JsonDocument.Parse(served.ToJsonString()).RootElement) ?? throw new InvalidDataException("didn't read");

    [Fact]
    public void Every_served_fixture_reads_and_makes_a_card_with_an_icon_and_a_tone_the_contract_names()
    {
        var all = Served();
        Assert.True(all.Count >= 15, $"the fixture set: {all.Count} served items");
        foreach (var (name, served, _) in all)
        {
            var card = TafItems.Card(Item(served));
            Assert.True(TafItems.Icons.Contains(card.Icon), $"{name}: icon {card.Icon}");
            Assert.True(TafItems.Tones.Contains(card.Tone), $"{name}: tone {card.Tone}");
            Assert.False(string.IsNullOrEmpty(card.Title.Text) || string.IsNullOrEmpty(card.Source), $"{name}: a title and a source line");
        }
    }

    [Fact]
    public void Each_scenario_draws_every_part_it_serves()
    {
        foreach (var (name, served, _) in Served().Where(s => s.Name.StartsWith("scenarios", StringComparison.Ordinal)))
        {
            var card = TafItems.Card(Item(served));
            Assert.Equal(served["headline"] is null, card.Headline is null);
            Assert.Equal((served["facts"] as JsonArray)?.Count ?? 0, card.Facts.Count);
            Assert.Equal((served["steps"] as JsonArray)?.Count ?? 0, card.Steps.Count);
            Assert.Equal((served["links"] as JsonArray)?.Count ?? 0, card.Links.Count);
            Assert.True(served["preview"] is null == card.Preview is null, $"{name}: preview");
            // Every display is the one tafs cloud served, character for character.
            var displays = (served["facts"] as JsonArray ?? []).Select(f => f!["display"]!.GetValue<string>()).ToList();
            Assert.Equal(displays, card.Facts.Select(f => f.Display).ToList());
        }
    }

    [Fact]
    public void The_same_item_with_its_kind_and_look_renamed_makes_the_same_card()
    {
        foreach (var (name, served, _) in Served())
        {
            var renamed = (JsonObject)served.DeepClone();
            var random = "k" + Guid.NewGuid().ToString("N")[..12];
            renamed["kind"] = random;
            if (served["look"] is not null) renamed["look"] = "l" + random;
            Assert.True(TafItems.Card(Item(renamed)) == TafItems.Card(Item(served)), name);
            // A look set on every item, of any length, or taken off every one, changes nothing: a read keyed on whether a
            // look is there would show here, not only in the source scan.
            var card = TafItems.Card(Item(served));
            foreach (var look in new[] { "x", "look-" + new string('z', 40) })
            {
                var with = (JsonObject)served.DeepClone();
                with["look"] = look;
                Assert.True(TafItems.Card(Item(with)) == card, $"{name}: with a look");
            }
            var without = (JsonObject)served.DeepClone();
            without.Remove("look");
            Assert.True(TafItems.Card(Item(without)) == card, $"{name}: with no look");
        }
    }

    [Fact]
    public void A_newer_tafs_clouds_item_draws_as_the_generic_cards_fallback()
    {
        var newer = Served().Where(s => s.Expect == "generic").ToList();
        Assert.NotEmpty(newer);
        foreach (var (name, served, _) in newer)
        {
            var item = Item(served);
            var card = TafItems.Card(item);
            if (!TafItems.Icons.Contains(item.Icon)) Assert.Equal("item", card.Icon);
            if (!TafItems.Tones.Contains(item.State.Tone)) Assert.Equal("neutral", card.Tone);
            Assert.True(TafItems.Icons.Contains(card.Icon) && TafItems.Tones.Contains(card.Tone), name);
        }
    }

    [Fact]
    public void The_icons_and_tones_Windows_knows_are_exactly_the_contracts_lists()
    {
        var c = File("taf-item.json");
        Assert.Equal(c["icons"]!.AsArray().Select(i => i!.GetValue<string>()).Order(), TafItems.Icons.Order());
        Assert.Equal(c["tones"]!.AsArray().Select(i => i!.GetValue<string>()).Order(), TafItems.Tones.Order());
    }

    [Fact]
    public void An_action_id_this_app_doesnt_know_draws_no_button()
    {
        foreach (var (name, served, _) in Served())
            Assert.True(TafItems.Card(Item(served)).Actions.All(a => TafItems.KnownActions.Contains(a.Id)), name);
        var with = (JsonObject)Served()[0].Served.DeepClone();
        with["actions"] = new JsonArray(new JsonObject { ["id"] = "refund_everything", ["label"] = "Refund everything" });
        Assert.Single(Item(with).Actions);
        Assert.Empty(TafItems.Card(Item(with)).Actions);
    }

    [Fact]
    public void A_value_the_taf_quoted_stays_marked_as_quoted()
    {
        var quoted = Served().SelectMany(s => Item(s.Served).Facts.Where(f => f.By == "them")).ToList();
        Assert.NotEmpty(quoted);
        Assert.All(quoted, f => Assert.True(f.Quoted));
    }

    /// <summary>Someone else's words the taf quoted stay marked wherever the card draws them: the title, the note, a step and a
    /// text preview, as served.</summary>
    [Fact]
    public void Words_the_taf_quoted_stay_marked_in_every_part_the_card_draws()
    {
        static bool Them(JsonNode? n) => n?["by"]?.GetValue<string>() == "them";
        var titles = 0;
        foreach (var (name, served, _) in Served())
        {
            var card = TafItems.Card(Item(served));
            Assert.True(card.Title.Quoted == Them(served["title"]), $"{name}: title");
            if (card.Title.Quoted) titles++;
            if (card.Note is { } note) Assert.True(note.Quoted == Them(served["state"]?["note"]), $"{name}: note");
            foreach (var (s, step) in (served["steps"] as JsonArray ?? []).Zip(card.Steps))
                Assert.True((step.By == "them") == Them(s), $"{name}: step");
            if (card.Preview is ItemPreview.Text t) Assert.True(t.Line.Quoted == Them(served["preview"]), $"{name}: preview");
        }
        Assert.True(titles > 0, "a scenario whose title the taf quoted");
    }

    [Fact]
    public void A_right_to_left_viewers_displays_keep_their_marks_as_served()
    {
        var checkedOnes = 0;
        foreach (var viewer in File("items-fixtures.json")["right_to_left"]!.AsArray())
            foreach (var x in viewer!["items"]!.AsArray())
            {
                var served = x!["served"]!;
                var item = Item(served);
                var want = (served["facts"] as JsonArray ?? []).Select(f => f!["display"]!.GetValue<string>()).ToList();
                Assert.Equal(want, item.Facts.Select(f => f.Display).ToList());
                if (served["headline"]?["display"] is { } h) Assert.Equal(h.GetValue<string>(), item.Headline!.Display);
                checkedOnes += want.Count;
            }
        Assert.True(checkedOnes > 0, "the right-to-left fixtures' displays");
    }

    [Fact]
    public void A_preview_of_a_type_this_app_doesnt_know_is_drawn_as_nothing_and_the_item_still_reads()
    {
        var served = (JsonObject)Served()[0].Served.DeepClone();
        served["preview"] = new JsonObject { ["type"] = "hologram", ["src"] = "x" };
        var item = Item(served);
        Assert.IsType<ItemPreview.Unknown>(item.Preview);
        Assert.Null(TafItems.Card(item).Preview);
    }

    [Fact]
    public void A_link_opens_only_over_https_to_the_host_the_item_names()
    {
        Assert.True(TafItems.Opens(new ItemLink("Open", "admin.shopify.com", "https://admin.shopify.com/store/x/orders/1")));
        // The host is compared as a host, whatever its case on either side.
        Assert.True(TafItems.Opens(new ItemLink("Open", "Booking.example.com", "https://booking.example.com/x")));
        Assert.True(TafItems.Opens(new ItemLink("Open", "admin.shopify.com", "https://ADMIN.Shopify.com/x")));
        Assert.False(TafItems.Opens(new ItemLink("Open", "admin.shopify.com", "http://admin.shopify.com/store")));
        Assert.False(TafItems.Opens(new ItemLink("Open", "admin.shopify.com", "https://evil.example/admin.shopify.com")));
        Assert.False(TafItems.Opens(new ItemLink("Open", "admin.shopify.com", "https://user@admin.shopify.com/")));
        Assert.False(TafItems.Opens(new ItemLink("Open", "admin.shopify.com", "https://admin.shopify.com:8443/")));
        Assert.False(TafItems.Opens(new ItemLink("Open", "admin.shopify.com", "not a url")));
        foreach (var (name, served, _) in Served())
            foreach (var l in Item(served).Links)
                Assert.True(TafItems.Opens(l), $"{name}: {l.Url}");
    }

    [Fact]
    public void Items_are_read_by_the_tafs_id_a_page_at_a_time_and_a_404_is_no_items()
    {
        Assert.Equal("/v1/tafs/taf%201/items", TafItems.Path("taf 1"));
        Assert.Equal("/v1/tafs/taf_2/items?cursor=trip%3Ax", TafItems.Path("taf_2", "trip:x"));
        var one = new JsonObject { ["items"] = new JsonArray(Served()[0].Served.DeepClone()), ["next"] = "trip:x" };
        var page = TafItems.Page(CloudRead.Of(JsonDocument.Parse(one.ToJsonString()).RootElement))!;
        Assert.Single(page.Items);
        Assert.Equal("trip:x", page.Next);
        Assert.Same(TafItemPage.None, TafItems.Page(new CloudRead(null, "not found", Status: 404)));
        Assert.Null(TafItems.Page(new CloudRead(null, "offline")));
    }

    [Fact]
    public void More_leaves_out_an_item_already_drawn()
    {
        var all = Served();
        var first = new[] { Item(all[0].Served), Item(all[1].Served) };
        var changed = (JsonObject)all[0].Served.DeepClone();
        changed["title"]!["text"] = "changed since";
        var second = new TafItemPage([Item(changed), Item(all[2].Served)], null);
        var drawn = TafItems.After(first, second);
        Assert.Equal([first[0].Id, first[1].Id, second.Items[1].Id], drawn.Select(i => i.Id));
        Assert.Same(first[0], drawn[0]);
        Assert.Equal(first.Select(i => i.Id), TafItems.After([], new TafItemPage(first, "x")).Select(i => i.Id));
    }

    [Fact]
    public void An_item_missing_what_every_card_needs_is_left_out_never_the_page()
    {
        var good = Served()[0].Served.DeepClone();
        var noTitle = (JsonObject)good.DeepClone();
        noTitle.Remove("title");
        var page = TafItems.Page(JsonDocument.Parse(new JsonObject { ["items"] = new JsonArray(good, noTitle, "not an item") }
            .ToJsonString()).RootElement);
        Assert.Single(page.Items);
        Assert.Null(page.Next);
    }

    /// <summary>
    /// No source reads an item's kind or look: the card is drawn from what was served, the same for every kind. Only the items'
    /// own files are read; a door's or a run's kind elsewhere is another thing. The reader's own <c>"kind"</c> and <c>"look"</c>
    /// keys are not a read of them.
    /// </summary>
    [Fact]
    public void No_source_reads_an_items_kind_or_look()
    {
        var reads = new Regex(@"\.(Kind|Look)\b", RegexOptions.CultureInvariant);
        var found = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoFiles.Root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (!Path.GetFileName(file).Contains("TafItem", StringComparison.Ordinal) && !file.EndsWith("TafPage.Items.cs", StringComparison.Ordinal)) continue;
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)) continue;
            var lines = System.IO.File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
                if (reads.IsMatch(lines[i]) && !lines[i].TrimStart().StartsWith("///", StringComparison.Ordinal))
                    found.Add($"{Path.GetFileName(file)}:{i + 1}");
        }
        Assert.Empty(found);
    }

    /// <summary>tafs cloud's products example (<c>contracts/items-products.json</c>), as served.</summary>
    static JsonObject ProductsServed() => (JsonObject)File("items-products.json")["served"]!.DeepClone();

    static ItemPreview.Products ProductsOf(JsonNode served) =>
        TafItems.Card(Item(served)).Preview as ItemPreview.Products ?? throw new InvalidDataException("not drawn as products");

    /// <summary>The English catalog's line at the pin, its <c>{price}</c> filled.</summary>
    static string? English(string key, string price) =>
        JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(SharedFiles.Strings, "en", "commerce.json")))?[key]?.GetValue<string>()
            .Replace("{price}", price, StringComparison.Ordinal);

    [Fact]
    public void Tafs_clouds_products_draw_as_cards_in_rank_order_with_the_shops_words_and_no_buy_button()
    {
        var served = ProductsServed();
        var p = ProductsOf(served);
        Assert.Equal(served["preview"]!["how"]!["text"]!.GetValue<string>(), p.How.Text);
        Assert.Equal("tafs", p.How.By);
        var picks = served["preview"]!["items"]!.AsArray();
        Assert.Equal(picks.Count, p.Items.Count);
        Assert.Equal(p.Items.Select(x => x.Rank).Order().ToList(), p.Items.Select(x => x.Rank).ToList());
        foreach (var x in p.Items)
        {
            var s = picks.First(n => n!["product"]!.GetValue<string>() == x.Id)!;
            Assert.Equal(s["title"]!["text"]!.GetValue<string>(), x.Title.Text);
            Assert.True(x.Title.Quoted, "a product's title is the shop's words");
            Assert.Equal(s["price"]!["display"]!.GetValue<string>(), x.Price);
            Assert.Equal(s["shop_domain"]!.GetValue<string>(), x.Shop);
            Assert.Equal(s["price"]!["from"]?.GetValue<bool>() == true, x.From);
            Assert.Equal(s["was"]?["display"]?.GetValue<string>(), x.Was);
            Assert.Equal(s["thumb"]!["src"]!.GetValue<string>(), x.ThumbSrc);
            Assert.True(TafItems.ThumbPath(x.ThumbSrc!));
        }
        // No Buy button: a products item answers no action here.
        Assert.Empty(TafItems.Card(Item(served)).Actions);
    }

    [Fact]
    public void A_price_that_depends_on_a_choice_says_from_and_an_earlier_price_is_the_shops_claim()
    {
        var items = ProductsOf(ProductsServed()).Items;
        var a = items.First(x => x.Was is not null);
        var (price, was) = a.PriceLines(English);
        Assert.Equal(a.Price, price);
        Assert.Contains(a.Was!, was!, StringComparison.Ordinal);
        foreach (var word in was!.ToLowerInvariant().Split(' '))
            Assert.DoesNotContain(word, new[] { "save", "sale", "deal", "off" });
        Assert.DoesNotContain("%", was, StringComparison.Ordinal);
        var b = items.First(x => x.From);
        Assert.Equal(English("commerce.price_from", b.Price), b.PriceLines(English).Price);
        // An unread line falls back to the display, never to nothing.
        Assert.Equal((b.Price, (string?)null), b.PriceLines((_, _) => null));
    }

    [Fact]
    public void A_product_that_breaks_the_contract_is_left_out_never_the_preview()
    {
        var served = ProductsServed();
        var good = served["preview"]!["items"]![0]!;
        JsonNode Copy(Action<JsonObject> change) { var c = (JsonObject)good.DeepClone(); change(c); return c; }
        // A picture from a shop's address, or a path the contract doesn't allow: the product stays, without its picture.
        foreach (var src in new[] { "https://tv-shop-a.example/a.jpg", "/v1/thumbs/../me", "/v1/thumbs/", "//v1/thumbs/x" })
        {
            served["preview"]!["items"] = new JsonArray(Copy(c => { c["rank"] = 7; c["thumb"]!["src"] = src; }));
            Assert.Null(ProductsOf(served).Items[0].ThumbSrc);
        }
        // An earlier price in another currency isn't drawn.
        served["preview"]!["items"] = new JsonArray(Copy(c => c["was"] = JsonNode.Parse(
            """{"value": {"type": "money", "amount_minor": 1, "currency": "USD"}, "display": "$0.01", "by": "them"}""")));
        Assert.Null(ProductsOf(served).Items[0].Was);
        var all = new JsonArray(
            Copy(c => { c.Remove("rank"); c["late"] = true; c["product"] = "late find"; }),
            Copy(c => { c["rank"] = 2; c["product"] = "second"; }),
            good.DeepClone(),
            // A rank and late, neither, a rank out of 1 to 8, no price display, no shop, a rank already drawn.
            Copy(c => { c["late"] = true; c["rank"] = 3; c["product"] = "rank and late"; }),
            Copy(c => { c.Remove("rank"); c["product"] = "neither"; }),
            Copy(c => { c["rank"] = 0; c["product"] = "rank 0"; }),
            Copy(c => { c["rank"] = 9; c["product"] = "rank 9"; }),
            Copy(c => { c["rank"] = 4; c["price"]!.AsObject().Remove("display"); }),
            Copy(c => { c["rank"] = 5; c.Remove("shop_domain"); }),
            Copy(c => c["product"] = "rank 1 again"));
        served["preview"]!["items"] = all;
        Assert.Equal(new[] { good["product"]!.GetValue<string>(), "second", "late find" }, ProductsOf(served).Items.Select(x => x.Id));
        // Nothing that reads: the preview is drawn as nothing, and the item still reads.
        served["preview"]!["items"] = new JsonArray(JsonNode.Parse("""{"product": "x"}"""));
        Assert.Null(TafItems.Card(Item(served)).Preview);
    }

    [Fact]
    public void At_most_twelve_products_are_read()
    {
        var served = ProductsServed();
        var good = served["preview"]!["items"]![0]!;
        var many = new JsonArray();
        for (var i = 0; i < 20; i++)
        {
            var c = (JsonObject)good.DeepClone();
            c.Remove("rank");
            c["late"] = true;
            c["product"] = $"p{i}";
            many.Add(c);
        }
        served["preview"]!["items"] = many;
        Assert.Equal(TafItems.MostProducts, ProductsOf(served).Items.Count);
    }
}
