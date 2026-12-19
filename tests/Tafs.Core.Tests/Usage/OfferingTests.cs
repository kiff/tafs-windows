using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Contracts;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Usage;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Usage;

/// <summary>
/// Choose a plan, from KIFF's <c>GET /v1/offering?channel=web</c> as its contract files have it at the pin
/// (<c>shared/contracts/kiff-offering-*.json</c>): the plans side by side, the featured one highlighted, a Buy only where KIFF says <c>buy</c>, KIFF's own
/// line once in place of the plans' buttons, the packs, and every figure as KIFF gave it.
/// </summary>
[Part("calendar")]
public class OfferingTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static Offering File(string name) => Offering.Of(CloudRead.Of(ContractFile.Answer(SharedFiles.Contract(name))))!;

    static PlansView View(string name) => PlansView.Of(File(name), managesBilling: true);

    static string Sent(BuyItem item) => Encoding.UTF8.GetString(item.Body());

    static Offering? Answer(string json) => Offering.Of(CloudRead.Of(JsonDocument.Parse(json).RootElement));

    [Fact]
    public void The_web_file_draws_three_plans_with_no_buy_on_plus_or_max_cancel_first_once_and_the_packs_for_sale()
    {
        Assert.Equal("/v1/offering?channel=web", Offering.Path);
        var view = View("kiff-offering-web.json");
        Assert.Equal(["Solo", "Solo Plus", "Solo Max"], view.Plans.Select(p => p.Item.Name));
        // Solo is the account's plan; while kiff.dev bills it, no other plan can be bought here.
        Assert.True(view.Plans[0].Item.Current);
        Assert.All(view.Plans, p => Assert.Null(p.Buy));
        Assert.Equal(NoBuy.Current, view.Plans[0].Why);
        Assert.All(view.Plans.Skip(1), p => Assert.Equal(NoBuy.CancelFirst, p.Why));
        Assert.All(view.Plans.Skip(1), p => Assert.Equal("Cancel your current plan in the billing portal. Once it ends, choose the new plan here.", p.WhyLine));
        Assert.Equal("Renews monthly until you cancel in kiff.dev's billing portal. Unused credits don't roll over; packs never expire.", view.Renews);
        // The 5,000 pack is off sale: the contract lists the two left.
        Assert.Equal(["credits-500", "credits-1500"], view.Packs.Select(p => p.Item.Id));
        Assert.Equal(["""{"pack":"credits-500"}""", """{"pack":"credits-1500"}"""], view.Packs.Select(p => Sent(p.Buy!)));
        Assert.Equal("Packs of credits", view.PacksTitle);
        Assert.Equal("For when a month runs out, on any Solo plan. Packs never expire.", view.PacksSub);
        Assert.Null(view.None);
    }

    /// <summary>
    /// KIFF's mark on a plan the account already moves to at the renewal (a downgrade chosen in the period, from the store's own
    /// record): its <c>scheduled_line</c> in the Buy's place, before any other reason, and no Buy. Marked with no line, or a
    /// line that is only space or marks, the card is drawn as it would be without the mark; a pack's mark is no mark.
    /// </summary>
    [Fact]
    public void A_plan_the_account_already_moves_to_at_the_renewal_shows_kiff_s_scheduled_line_in_the_buy_s_place()
    {
        const string line = "You'll move to Solo Plus at your next renewal, on 9 January 2027.";
        PlansView With(Action<JsonNode> change)
        {
            var answer = JsonNode.Parse(ContractFile.Answer(SharedFiles.Contract("kiff-offering-web.json")).GetRawText())!;
            change(answer);
            return PlansView.Of(Answer(answer.ToJsonString()), managesBilling: true);
        }
        JsonNode Plan(JsonNode a, string id) => a["items"]!.AsArray().Single(i => (string?)i!["id"] == id)!;

        var marked = With(a => { Plan(a, "solo_plus")["scheduled"] = true; Plan(a, "solo_plus")["scheduled_line"] = line; });
        Assert.Equal([NoBuy.Current, NoBuy.Scheduled, NoBuy.CancelFirst], marked.Plans.Select(p => p.Why));
        Assert.Equal(line, marked.Plans[1].WhyLine);
        Assert.Null(marked.Plans[1].Buy);
        Assert.True(marked.Plans[1].Item.Scheduled);

        // While a store bills the plan, the change it holds is still what is true of that card.
        var store = With(a =>
        {
            a["billed_by"] = "apple";
            a["words"]!["billed_elsewhere"] = "Your plan is billed by the App Store. Change it there.";
            Plan(a, "solo_plus")["scheduled"] = true;
            Plan(a, "solo_plus")["scheduled_line"] = line;
        });
        Assert.Equal(NoBuy.Scheduled, store.Plans[1].Why);
        Assert.Equal(NoBuy.BilledElsewhere, store.Plans[2].Why);

        // A mark with no line, a blank line or one of only marks: as if unmarked.
        foreach (var said in new JsonNode?[] { null, "", "   ", "\u200f\u200e" })
        {
            var bare = With(a =>
            {
                Plan(a, "solo_plus")["scheduled"] = true;
                if (said is not null) Plan(a, "solo_plus")["scheduled_line"] = JsonNode.Parse("\"" + (string)said! + "\"");
            });
            Assert.Equal([NoBuy.Current, NoBuy.CancelFirst, NoBuy.CancelFirst], bare.Plans.Select(p => p.Why));
        }

        // The mark is exactly true: a string, a number or null is no mark.
        foreach (var said in new[] { "\"true\"", "1", "null" })
        {
            var loose = With(a => { Plan(a, "solo_plus")["scheduled"] = JsonNode.Parse(said); Plan(a, "solo_plus")["scheduled_line"] = line; });
            Assert.Equal(NoBuy.CancelFirst, loose.Plans[1].Why);
        }

        // A line without the mark draws nothing of it.
        var unmarked = With(a => Plan(a, "solo_plus")["scheduled_line"] = line);
        Assert.Equal(NoBuy.CancelFirst, unmarked.Plans[1].Why);

        // The account's own plan stays Current, and a plan on sale keeps its Buy: the mark never takes one away.
        var current = With(a => { Plan(a, "solo")["scheduled"] = true; Plan(a, "solo")["scheduled_line"] = line; });
        Assert.Equal(NoBuy.Current, current.Plans[0].Why);

        // A plan on sale here (no plan yet, KIFF says buy) keeps its Buy, marked or not.
        var noPlan = JsonNode.Parse(ContractFile.Answer(SharedFiles.Contract("kiff-offering-web-no-plan.json")).GetRawText())!;
        Plan(noPlan, "solo_plus")["scheduled"] = true;
        Plan(noPlan, "solo_plus")["scheduled_line"] = line;
        var onSale = PlansView.Of(Answer(noPlan.ToJsonString()), managesBilling: true).Plans.Single(p => p.Item.Id == "solo_plus");
        Assert.Equal(NoBuy.None, onSale.Why);
        Assert.NotNull(onSale.Buy);

        // A pack's mark is no mark.
        var pack = With(a =>
        {
            var p = a["items"]!.AsArray().First(i => (string?)i!["kind"] == "pack")!;
            p["scheduled"] = true;
            p["scheduled_line"] = line;
        });
        Assert.All(pack.Packs, p => Assert.False(p.Item.Scheduled));
        Assert.All(pack.Packs, p => Assert.NotEqual(NoBuy.Scheduled, p.Why));
    }

    public static IEnumerable<object[]> Shipped() => WordBook.Shipped(SharedFiles.Strings).Select(l => new object[] { l });

    [Theory]
    [MemberData(nameof(Shipped))]
    public void A_buy_reads_get_the_item_on_kiff_dev_in_each_language_with_the_plan_s_or_the_pack_s_own_name(string language)
    {
        // The pinned billing.tier_on_web, as the Mac's and Linux's Buy read, on a plan's card and a pack's row alike.
        var w = WordBook.Load(SharedFiles.Strings, language);
        Assert.True(w.Has("billing.tier_on_web"), language);
        Assert.Equal("plan", Assert.Single(w.Placeholders("billing.tier_on_web")));
        var view = View("kiff-offering-web.json");
        var plus = view.Plans[1].Item;
        var pack = view.Packs[0].Item;
        foreach (var item in new[] { plus, pack })
        {
            var label = PlansView.BuyLabel(w, item);
            Assert.Equal(w.Get("billing.tier_on_web", ("plan", item.Name)), label);
            Assert.Contains(item.Name, label);
            Assert.Contains("kiff.dev", label);
            Assert.DoesNotContain("{", label);
        }
        Assert.NotEqual(PlansView.BuyLabel(w, plus), PlansView.BuyLabel(w, pack));
    }

    [Fact]
    public void A_buy_reads_get_solo_plus_or_the_pack_on_kiff_dev_never_buy_on_kiff_dev()
    {
        var view = View("kiff-offering-web.json");
        Assert.Equal("Get Solo Plus on kiff.dev", PlansView.BuyLabel(En, view.Plans[1].Item));
        Assert.Equal($"Get {view.Packs[0].Item.Name} on kiff.dev", PlansView.BuyLabel(En, view.Packs[0].Item));
        Assert.Equal(["Get Solo on kiff.dev", "Get Solo Plus on kiff.dev", "Get Solo Max on kiff.dev"], view.Plans.Select(p => PlansView.BuyLabel(En, p.Item)));
        var fr = WordBook.Load(SharedFiles.Strings, "fr");
        Assert.Equal("Passer à Solo Plus sur kiff.dev", PlansView.BuyLabel(fr, view.Plans[1].Item));
        var de = WordBook.Load(SharedFiles.Strings, "de");
        Assert.Equal($"{view.Packs[0].Item.Name} auf kiff.dev holen", PlansView.BuyLabel(de, view.Packs[0].Item));
        // The screen reader still hears the plan and its price.
        Assert.Equal("Choose Solo Plus · €49 a month", PlansView.BuyName(En, view.Plans[1].Item));
    }

    /// <summary>
    /// The owner's single list: every card that can be bought has the same Buy (none is the highlighted one), and every other
    /// card says why not in the Buy's place: Current plan, or KIFF's line for the plan it applies to. No card is left blank.
    /// </summary>
    [Fact]
    public void Every_card_has_the_same_buy_or_why_not_in_its_place()
    {
        var current = View("kiff-offering-web.json");
        Assert.Equal([NoBuy.Current, NoBuy.CancelFirst, NoBuy.CancelFirst], current.Plans.Select(p => p.Why));
        Assert.All(current.Plans, p => Assert.Null(p.Buy));
        var cancelFirst = File("kiff-offering-web.json").Words.CancelFirst;
        Assert.NotNull(cancelFirst);
        Assert.Equal([null, cancelFirst, cancelFirst], current.Plans.Select(p => p.WhyLine));
        Assert.True(current.HasCurrent);
        var none = View("kiff-offering-web-no-plan.json");
        Assert.All(none.Plans, p => Assert.Equal(NoBuy.None, p.Why));
        Assert.All(none.Plans, p => Assert.NotNull(p.Buy));
        Assert.False(none.HasCurrent);
        // A featured mark changes nothing drawn: no card is set apart.
        var featured = PlansView.Of(Answer("""{"items":[{"id":"a","kind":"plan","name":"A","product":"pa","buy":true,"featured":true},{"id":"b","kind":"plan","name":"B","product":"pb","buy":true}],"words":{"per_month":"a month"}}"""), managesBilling: true);
        Assert.All(featured.Plans, p => Assert.NotNull(p.Buy));
    }

    [Fact]
    public void Each_figure_is_kiff_s_as_given()
    {
        var plus = View("kiff-offering-web.json").Plans[1].Item;
        Assert.Equal("For one person whose tafs run every day.", plus.Who);
        Assert.Equal("New", plus.Badge);
        Assert.Equal("3,000 credits a month", plus.Line);
        Assert.Equal(3000, plus.Credits);
        Assert.Equal(25, plus.BarPct);
        Assert.Equal(4, plus.Included.Count);
        Assert.Equal("3,000 credits a month for your tafs' runs", plus.Included[0]);
        Assert.Equal(new OfferPrice(4900, "EUR", "€49", "€16.33", VatIncluded: true), plus.Price);
        Assert.Equal("a month, VAT included", View("kiff-offering-web.json").PriceLine);
        Assert.Equal("Choose Solo Plus · €49 a month", PlansView.BuyName(En, plus));
        var plans = View("kiff-offering-web.json").Plans.Select(p => p.Item).ToList();
        Assert.Equal([4, 25, 100], plans.Select(p => p.BarPct!.Value));
        Assert.Equal(["€12.49", "€49", "€149"], plans.Select(p => p.Price!.Text));
        Assert.Equal(["€24.98", "€16.33", "€12.42"], plans.Select(p => p.Price!.PerThousand!));
        Assert.Equal("Best value", plans[2].Badge);
        Assert.Null(plans[0].Badge);
        // A bar out of 0 to 100 isn't drawn; it is never worked out from the credits.
        var odd = Answer("""{"items":[{"id":"a","kind":"plan","name":"A","credits":500,"bar_pct":140},{"id":"b","kind":"plan","name":"B","credits":500,"bar_pct":"4"}]}""")!;
        Assert.All(odd.Plans, p => Assert.Null(p.BarPct));
    }

    [Fact]
    public void The_line_after_each_price_is_kiff_s_per_month_as_sent_and_without_it_no_price_is_drawn()
    {
        foreach (var name in new[] { "kiff-offering-web.json", "kiff-offering-web-billed-elsewhere.json", "kiff-offering-web-no-plan.json" })
        {
            var view = View(name);
            var perMonth = ContractFile.Answer(SharedFiles.Contract(name)).GetProperty("words").GetProperty("per_month").GetString();
            Assert.Equal(perMonth, File(name).Words.PerMonth);
            Assert.Equal(perMonth, view.PerMonth);
            Assert.Equal(perMonth, view.PriceLine);
        }
        // KIFF decides it, for the channel and the country: "a month" is drawn as sent, never with VAT added on a guess.
        var month = PlansView.Of(Answer("""{"items":[{"id":"a","kind":"plan","name":"A","price":{"text":"$40","vat":"included"}}],"words":{"per_month":"a month"}}"""), managesBilling: true);
        Assert.Equal("a month", month.PriceLine);
        Assert.Equal("$40", month.PriceOf(month.Plans[0].Item));
        // When KIFF sent none, no price is drawn, VAT included or not: never a price without its period. A plan on sale has no
        // Buy then either: not priced.
        var none = PlansView.Of(Answer("""{"items":[{"id":"a","kind":"plan","name":"A","price":{"text":"€49","vat":"included"},"buy":true,"product":"p_a"},{"id":"b","kind":"plan","name":"B","price":{"text":"$40"}}]}"""), managesBilling: true);
        Assert.Null(none.PerMonth);
        Assert.Null(none.PriceLine);
        Assert.All(none.Plans, p => Assert.Null(none.PriceOf(p.Item)));
        Assert.Null(none.Plans[0].Buy);
        Assert.Equal([NoBuy.NotPriced, NoBuy.NotAvailable], none.Plans.Select(p => p.Why));
    }

    [Fact]
    public void Who_and_badge_are_drawn_as_sent_and_their_keys_and_the_country_are_not_read()
    {
        var answer = ContractFile.Answer(SharedFiles.Contract("kiff-offering-web.json"));
        Assert.Equal("FR", answer.GetProperty("country").GetString());
        var items = answer.GetProperty("items").EnumerateArray().Where(i => i.GetProperty("kind").GetString() == "plan").ToList();
        Assert.All(items, i => Assert.StartsWith("plans.who_", i.GetProperty("who_key").GetString(), StringComparison.Ordinal));
        Assert.Equal(["plans.badge_new", "plans.badge_best_value"],
            items.Where(i => i.TryGetProperty("badge_key", out _)).Select(i => i.GetProperty("badge_key").GetString()));
        var plans = View("kiff-offering-web.json").Plans.Select(p => p.Item).ToList();
        Assert.Equal(items.Select(i => i.GetProperty("who").GetString()), plans.Select(p => p.Who));
        Assert.Equal([null, "New", "Best value"], plans.Select(p => p.Badge));
        // The country changes nothing drawn.
        var without = Offering.Read(JsonDocument.Parse(answer.GetRawText().Replace("\"country\": \"FR\",", "")).RootElement)!;
        Assert.Equal(File("kiff-offering-web.json").Items.Select(i => (i.Id, i.Who, i.Badge)), without.Items.Select(i => (i.Id, i.Who, i.Badge)));
    }

    [Fact]
    public void Billed_elsewhere_says_where_on_each_card_it_applies_to_and_keeps_the_packs()
    {
        var view = View("kiff-offering-web-billed-elsewhere.json");
        Assert.Equal(3, view.Plans.Count);
        Assert.All(view.Plans, p => Assert.Null(p.Buy));
        var others = view.Plans.Where(p => !p.Item.Current).ToList();
        Assert.NotEmpty(others);
        Assert.All(others, p => Assert.Equal(NoBuy.BilledElsewhere, p.Why));
        Assert.All(others, p => Assert.Equal("Your plan is billed by Google Play. Change it in the tafs app on Android.", p.WhyLine));
        // The 5,000 pack is off sale: the contract lists the two left.
        Assert.Equal(2, view.Packs.Count(p => p.Buy is not null));
        Assert.Equal("google", File("kiff-offering-web-billed-elsewhere.json").BilledBy);
    }

    [Fact]
    public void No_plan_buys_each_of_the_three_by_its_id_and_lists_no_pack()
    {
        var view = View("kiff-offering-web-no-plan.json");
        Assert.Equal(["""{"plan":"solo"}""", """{"plan":"solo_plus"}""", """{"plan":"solo_max"}"""], view.Plans.Select(p => Sent(p.Buy!)));
        Assert.All(view.Plans, p => Assert.Equal(NoBuy.None, p.Why));
        Assert.Empty(view.Packs);
        Assert.Null(view.PacksTitle);
        Assert.NotNull(view.Renews);
        Assert.DoesNotContain(view.Plans, p => p.Item.Current);
    }

    [Fact]
    public void Nothing_on_sale_says_kiff_s_none()
    {
        var view = View("kiff-offering-none.json");
        Assert.Empty(view.Plans);
        Assert.Empty(view.Packs);
        Assert.Equal("Nothing can be bought here right now. Your plan and credits keep working.", view.None);
        Assert.Null(view.Renews);
        Assert.False(view.Empty);
    }

    /// <summary>
    /// The account's current plan, listed alone (KIFF lists it even when it isn't on sale in this channel, with no buy and on
    /// the web perhaps no price): "Current plan", no Buy, no price line, and KIFF's none line where the Buys would be.
    /// </summary>
    [Fact]
    public void A_current_plan_alone_is_current_plan_with_no_buy_and_kiff_s_none()
    {
        var view = PlansView.Of(Answer("""{"items":[{"id":"solo_plus","kind":"plan","name":"Solo Plus","current":true,"buy":false}],"words":{"none":"Nothing can be bought here right now. Your plan and credits keep working."}}"""), managesBilling: true);
        var card = Assert.Single(view.Plans);
        Assert.True(card.Item.Current);
        Assert.Null(card.Buy);
        Assert.Null(card.Item.Price);
        Assert.Equal(NoBuy.Current, card.Why);
        Assert.Equal("Nothing can be bought here right now. Your plan and credits keep working.", view.None);
        Assert.Empty(view.Packs);
    }

    [Fact]
    public void No_buy_without_buy_true()
    {
        foreach (var buy in new[] { "false", "\"true\"", "1", "null" })
        {
            var view = PlansView.Of(Answer($$$"""{"items":[{"id":"solo","kind":"plan","name":"Solo","buy":{{{buy}}}},{"id":"credits-500","kind":"pack","name":"500","buy":{{{buy}}}}],"words":{"cancel_first":"C"}}"""), managesBilling: true);
            Assert.Null(view.Plans[0].Buy);
            Assert.Null(view.Packs[0].Buy);
            // KIFF doesn't sell it here: no Buy, and not its cancel-first line, which is about changing a plan.
            Assert.Equal(NoBuy.NotAvailable, view.Plans[0].Why);
            Assert.Null(view.Plans[0].WhyLine);
        }
        // An id that isn't KIFF's shape isn't listed, so it's never posted.
        var odd = Answer("""{"items":[{"id":"Solo Plus","kind":"plan","name":"S","buy":true},{"id":"x","kind":"bundle","name":"X","buy":true},{"kind":"plan","name":"N","buy":true},{"id":"y","kind":"plan","buy":true}]}""")!;
        Assert.Empty(odd.Items);
    }

    [Fact]
    public void A_read_that_fails_draws_nothing_and_never_says_so()
    {
        var answer = ContractFile.Answer(SharedFiles.Contract("kiff-offering-web.json"));
        Assert.Null(Offering.Of(null));
        Assert.Null(Offering.Of(CloudRead.Unreached(En)));
        Assert.Null(Offering.Of(CloudRead.Refused(En, 503, answer.GetRawText())));
        Assert.Null(Offering.Of(new CloudRead(answer, Status: 0)));
        Assert.Null(Offering.Of(new CloudRead(answer, Status: 403)));
        Assert.Null(Offering.Of(new CloudRead(answer, Status: 302)));
        Assert.Null(Offering.Of(new CloudRead(null, Status: 200)));
        Assert.Null(Answer("[]"));
        Assert.Null(Answer("\"items\""));
        Assert.True(PlansView.Of(null, managesBilling: true).Empty);
        // An object with no items: nothing, and KIFF's none when it sends one.
        Assert.True(PlansView.Of(Answer("{}"), managesBilling: true).Empty);
    }

    [Fact]
    public void Someone_who_does_not_manage_billing_gets_no_choose_a_plan_and_no_buy()
    {
        // Only billing.manage changes the plan: a member's Plan & usage has no Choose a plan, and so nothing to Buy, as on Linux.
        foreach (var name in new[] { "kiff-offering-web.json", "kiff-offering-web-billed-elsewhere.json", "kiff-offering-web-no-plan.json", "kiff-offering-none.json" })
        {
            Assert.False(View(name).Empty);
            var member = PlansView.Of(File(name), managesBilling: false);
            Assert.True(member.Empty);
            Assert.Empty(member.Plans);
            Assert.Empty(member.Packs);
            Assert.Null(member.None);
        }
        // Whoever manages billing still gets a Buy only where KIFF says buy.
        var buys = Answer("""{"items":[{"id":"solo","kind":"plan","name":"Solo","product":"kiff_solo_monthly","buy":true},{"id":"credits-500","kind":"pack","name":"500","product":"kiff_credits_500","buy":true}],"words":{"per_month":"a month"}}""");
        Assert.NotNull(PlansView.Of(buys, managesBilling: true).Plans[0].Buy);
        Assert.NotNull(PlansView.Of(buys, managesBilling: true).Packs[0].Buy);
        Assert.True(PlansView.Of(buys, managesBilling: false).Empty);
    }

    /// <summary>
    /// The shared vector for buying from KIFF's offering (<c>shared/vectors/offering-buy.json</c>), for its kiff.dev cases, the
    /// one place the desktop buys: each starts from its contract's answer, sets then removes JSON pointers, and Choose a plan,
    /// drawn for whoever manages billing, has a Buy exactly where the case says choose, the current plan with no Buy where it
    /// says current, no Buy where it says none, and no item it doesn't list. A tap that buys finds a Buy on the item, and that
    /// item is the product the case buys; a tap that does nothing finds no Buy.
    /// </summary>
    [Fact]
    public void Every_kiff_dev_case_of_the_buy_vector_draws_and_buys_as_it_says()
    {
        var vector = JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(RepoFiles.Root, "shared", "vectors", "offering-buy.json")))!;
        var ran = 0;
        foreach (var c in vector["cases"]!.AsArray())
        {
            var name = (string)c!["name"]!;
            var contract = SharedFiles.Contract(Path.GetFileName((string)c["contract"]!));
            var answer = JsonNode.Parse(ContractFile.Answer(contract).GetRawText())!;
            if ((string?)answer["store"] != "web") continue;
            foreach (var (pointer, value) in c["set"]?.AsObject() ?? new JsonObject())
                Set(answer, pointer, value?.DeepClone());
            foreach (var pointer in c["remove"]?.AsArray() ?? [])
                Remove(answer, (string)pointer!);
            var view = PlansView.Of(Answer(answer.ToJsonString()), managesBilling: true);
            var cards = view.Plans.Concat(view.Packs).ToList();
            var draw = c["expect"]!["draw"]!.AsObject();
            Assert.True(draw.Select(d => d.Key).Order(StringComparer.Ordinal).SequenceEqual(cards.Select(k => k.Item.Id).Order(StringComparer.Ordinal)), name);
            foreach (var (id, how) in draw)
            {
                var card = cards.Single(k => k.Item.Id == id);
                var drawn = card.Buy is not null ? "choose" : card.Item.Current && !card.Item.IsPack ? "current" : "none";
                Assert.True((string)how! == drawn, $"{name}: {id} is drawn {drawn}, not {how}");
            }
            var tap = c["expect"]!["tap"]!;
            var tapped = cards.SingleOrDefault(k => k.Item.Id == (string)c["tap"]!);
            switch ((string)tap["do"]!)
            {
                case "purchase":
                    Assert.True(tapped?.Buy is not null, name);
                    Assert.Equal((string)tap["product"]!, tapped!.Item.Product);
                    break;
                case "nothing":
                    Assert.True(tapped?.Buy is null, name);
                    break;
                default:
                    Assert.Fail($"{name}: kiff.dev never replaces a plan");
                    break;
            }
            ran++;
        }
        // Seven kiff.dev cases at the pin: a lost one fails here.
        Assert.True(ran >= 7, $"{ran} kiff.dev cases ran");
    }

    /// <summary>An RFC 6901 pointer's tokens.</summary>
    static string[] Tokens(string pointer) => pointer.Split('/').Skip(1).Select(t => t.Replace("~1", "/").Replace("~0", "~")).ToArray();

    static JsonNode Parent(JsonNode doc, string[] path)
    {
        var at = doc;
        foreach (var t in path[..^1])
            at = (at is JsonArray a ? a[int.Parse(t, System.Globalization.CultureInfo.InvariantCulture)] : at[t]) ?? throw new InvalidOperationException($"no /{string.Join('/', path)}");
        return at;
    }

    static void Set(JsonNode doc, string pointer, JsonNode? value)
    {
        var path = Tokens(pointer);
        var p = Parent(doc, path);
        if (p is JsonArray a) a[int.Parse(path[^1], System.Globalization.CultureInfo.InvariantCulture)] = value;
        else p[path[^1]] = value;
    }

    static void Remove(JsonNode doc, string pointer)
    {
        var path = Tokens(pointer);
        var p = Parent(doc, path);
        if (p is JsonArray a) a.RemoveAt(int.Parse(path[^1], System.Globalization.CultureInfo.InvariantCulture));
        else Assert.True(p.AsObject().Remove(path[^1]), $"no {pointer}");
    }

    [Fact]
    public void A_line_is_drawn_as_a_line()
    {
        var o = Answer("{\"items\":[{\"id\":\"a\",\"kind\":\"plan\",\"name\":\"A\\u202E\\nB\",\"included\":[\"x\",7,\" \"]}],\"words\":{\"renews\":\"  \"}}")!;
        Assert.Equal("A B", o.Items[0].Name);
        Assert.Equal(["x"], o.Items[0].Included);
        Assert.Null(o.Words.Renews);
    }

    /// <summary>
    /// What each plan adds to the one before it: the first lists all it includes; each later one, "Everything in {the one
    /// before}, plus:" and only KIFF's lines the one before doesn't have, in its own order. No line is made up.
    /// </summary>
    [Fact]
    public void Each_plan_lists_what_it_adds_to_the_one_before()
    {
        var view = View("kiff-offering-web.json");
        var (first, all) = view.Adds(0);
        Assert.Null(first);
        Assert.Equal(view.Plans[0].Item.Included, all);
        var (before, adds) = view.Adds(1);
        Assert.Equal(view.Plans[0].Item, before);
        Assert.Equal(view.Plans[1].Item.Included.Where(l => !view.Plans[0].Item.Included.Contains(l)), adds);
        Assert.Contains("3,000 credits a month for your tafs' runs", adds);
        Assert.DoesNotContain(adds, l => l.StartsWith("Coach", StringComparison.Ordinal));
        for (var i = 1; i < view.Plans.Count; i++)
            Assert.All(view.Adds(i).Lines, l => Assert.Contains(l, view.Plans[i].Item.Included));
        Assert.Equal("Everything in Solo, plus:", En.Get("plans.everything_in", ("plan", "Solo")));
        // A credits line that is empty starts every line: it never makes a plan build on the one before.
        var blank = view with { Plans = [view.Plans[0] with { Item = view.Plans[0].Item with { Line = "" } }, view.Plans[1]] };
        Assert.Null(blank.Adds(1).Previous);
        // With nothing missing either: a plan before with no credits line, empty or absent, gives no heading.
        var whole = view.Plans[1] with { Item = view.Plans[1].Item with { Included = [.. view.Plans[0].Item.Included, "More"] } };
        foreach (var line in new string?[] { "", null })
        {
            var noLine = view with { Plans = [view.Plans[0] with { Item = view.Plans[0].Item with { Line = line } }, whole] };
            Assert.Null(noLine.Adds(1).Previous);
            Assert.Equal(whole.Item.Included, noLine.Adds(1).Lines);
        }
    }

    static JsonNode ContractAnswer(JsonArray buys, JsonNode c)
    {
        var from = buys.Single(b => (string)b!["name"]! == (string)c["from"]!)!;
        return JsonNode.Parse(ContractFile.Answer(SharedFiles.Contract(Path.GetFileName((string)from["contract"]!))).GetRawText())!;
    }

    /// <summary>
    /// The shared plan cards (<c>shared/vectors/plan-cards.json</c>), for their kiff.dev cases: each starts from an offering-buy case's answer and pointers, then its own, and each card has what the case
    /// says in the button's place, KIFF's price only with its period, the plan it builds on and its lines, in KIFF's order.
    /// </summary>
    [Fact]
    public void Every_kiff_dev_case_of_the_plan_cards_vector_draws_each_card_as_it_says()
    {
        JsonNode Read(string name) => JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(RepoFiles.Root, "shared", "vectors", name)))!;
        var buys = Read("offering-buy.json")["cases"]!.AsArray();
        // The vector's own count of kiff.dev cases, so a case skipped by anything but its store fails.
        var web = Read("plan-cards.json")["cases"]!.AsArray().Count(c => (string?)ContractAnswer(buys, c!)["store"] == "web");
        var ran = 0;
        foreach (var c in Read("plan-cards.json")["cases"]!.AsArray())
        {
            var name = (string)c!["name"]!;
            var from = buys.Single(b => (string)b!["name"]! == (string)c["from"]!)!;
            var contract = SharedFiles.Contract(Path.GetFileName((string)from["contract"]!));
            var answer = JsonNode.Parse(ContractFile.Answer(contract).GetRawText())!;
            if ((string?)answer["store"] != "web") continue;
            foreach (var step in new[] { from, c })
            {
                foreach (var (pointer, value) in step["set"]?.AsObject() ?? new JsonObject())
                    Set(answer, pointer, value?.DeepClone());
                foreach (var pointer in step["remove"]?.AsArray() ?? [])
                    Remove(answer, (string)pointer!);
            }
            var view = PlansView.Of(Answer(answer.ToJsonString()), managesBilling: true);
            var want = c["expect"]!["cards"]!.AsArray();
            Assert.True(want.Count == view.Plans.Count, $"{name}: cards");
            for (var i = 0; i < want.Count; i++)
            {
                var (card, w) = (view.Plans[i], want[i]!);
                var id = card.Item.Id;
                Assert.True((string)w["id"]! == id, $"{name}: order");
                var slot = card.Why switch
                {
                    NoBuy.None when card.Buy is not null => "choose",
                    NoBuy.Current => "current",
                    NoBuy.Scheduled => "scheduled",
                    NoBuy.BilledElsewhere => "billed_elsewhere",
                    NoBuy.CancelFirst => "cancel_first",
                    NoBuy.NotPriced => "not_priced",
                    NoBuy.NotAvailable => "not_available",
                    _ => "blank",
                };
                Assert.True((string)w["slot"]! == slot, $"{name}: {id} is {slot}, not {w["slot"]}");
                if (slot is "billed_elsewhere" or "cancel_first")
                    Assert.True((string?)answer["words"]![slot] == card.WhyLine, $"{name}: {id}'s line");
                if (slot == "scheduled")
                    Assert.True(card.WhyLine is { } l && l == (string?)answer["items"]!.AsArray().Single(x => (string?)x!["id"] == id)!["scheduled_line"], $"{name}: {id}'s scheduled line");
                Assert.True((string?)w["price"] == view.PriceOf(card.Item), $"{name}: {id}'s price");
                var (before, lines) = view.Adds(i);
                Assert.True((string?)w["everything_in"] == before?.Id, $"{name}: {id} builds on");
                Assert.True(w["lines"]!.AsArray().Select(l => (string)l!).SequenceEqual(lines), $"{name}: {id}'s lines");
            }
            if (want.Count == 0)
                Assert.True(((bool?)c["expect"]!["none"] ?? false) == (view.None is not null), $"{name}: none");
            ran++;
        }
        Assert.True(web > 0 && ran == web, $"{ran} of {web} kiff.dev cases ran");
    }

    [Fact]
    public void A_plan_that_drops_more_than_the_credits_line_of_the_one_before_lists_all_it_includes_with_no_heading()
    {
        var view = View("kiff-offering-web.json");
        var (a, b) = (view.Plans[0], view.Plans[1]);
        var lacking = b with { Item = b.Item with { Included = b.Item.Included.Where(l => l != a.Item.Included.Last()).ToList() } };
        var odd = view with { Plans = [a, lacking] };
        if (a.Item.Included.Count(l => !lacking.Item.Included.Contains(l)) > 1 || !a.Item.Included.Last().StartsWith(a.Item.Line!))
        {
            var (before, lines) = odd.Adds(1);
            Assert.Null(before);
            Assert.Equal(lacking.Item.Included, lines);
        }
        var none = view with { Plans = [a with { Item = a.Item with { Included = [] } }, b] };
        Assert.Equal((null, b.Item.Included), (none.Adds(1).Previous, none.Adds(1).Lines));
    }

    /// <summary>Served words that draw nothing are none (table B, B2g/B2h): an item with no name isn't offered, a blank line isn't drawn.</summary>
    [Fact]
    public void Words_that_draw_nothing_are_not_said()
    {
        var offering = Offering.Read(JsonDocument.Parse("""
            {"items":[{"id":"solo","kind":"plan","name":"Solo","included":["Five tafs","\u200B"]},{"id":"solo_plus","kind":"plan","name":"\u2060\uFEFF"}]}
            """).RootElement)!;
        var item = Assert.Single(offering.Items);
        Assert.Equal("solo", item.Id);
        Assert.Equal(["Five tafs"], item.Included);
    }
}
