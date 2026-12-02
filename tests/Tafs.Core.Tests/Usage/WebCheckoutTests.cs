using System.Text;
using System.Text.Json;
using Tafs.Core.Contracts;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Usage;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Usage;

/// <summary>
/// Solo, Solo Plus and Max, and credit packs on kiff.dev from Plan &amp; usage: offered only as KIFF says kiff.dev sells them
/// (<c>can_buy.web</c> on KIFF's <c>GET /v1/me/usage/credits</c>, never the app stores' <c>can_buy.solo</c>, <c>tiers</c> or
/// <c>packs</c>; a read that fails sells nothing); one POST of a plan from a closed set or a pack by KIFF's id; only Stripe's own
/// checkout page opened.
/// </summary>
[Part("calendar")]
public class WebCheckoutTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    /// <summary>KIFF's answer to <c>GET /v1/me/usage/credits</c> with <c>can_buy.web</c>, kept here beside its tests.</summary>
    static readonly string WebFixture = Path.Combine(RepoFiles.Root, "tests", "Tafs.Core.Tests", "Usage", "kiff-usage-credits-web.json");

    /// <summary>
    /// A store with Solo, Plus and Max listed, the account on <paramref name="current"/>, and its credit packs: the First month
    /// one too, and one kiff.dev doesn't list.
    /// </summary>
    static KiffUsage Usage(string current = "solo")
    {
        var plans = string.Join(",", new[] { "solo", "plus", "max" }.Select(id =>
            $$"""{"id":"{{id}}","name":"N {{id}}","line":"l","current":{{(id == current ? "true" : "false")}}}"""));
        var packs = string.Join(",", new[] { ("credits-firstmonth", true), ("credits-500", false), ("credits-1500", false), ("credits-app", false) }.Select(p =>
            $$"""{"id":"{{p.Item1}}","name":"N {{p.Item1}}","line":"l","once":{{(p.Item2 ? "true" : "false")}}}"""));
        return KiffUsage.Read(JsonDocument.Parse("{\"plan\":\"solo\",\"store\":{\"solo_product\":\"s\",\"plans\":[" + plans + "],\"packs\":[" + packs + "]}}").RootElement)!;
    }

    /// <summary>KIFF's credits read, answered as sent (200), with <paramref name="canBuy"/> as its <c>can_buy</c>.</summary>
    static WebBuy CanBuy(string canBuy) => WebBuy.Of(CloudRead.Of(JsonDocument.Parse("{\"kind\":\"solo\",\"can_buy\":" + canBuy + "}").RootElement));

    /// <summary>KIFF's credits read with <paramref name="web"/> as its <c>can_buy.web</c>, beside the app stores' flags all on.</summary>
    static WebBuy Web(string web) => CanBuy("{\"solo\":true,\"packs\":true,\"once\":true,\"tiers\":true,\"web\":" + web + "}");

    static string Sent(CheckoutItem item) => Encoding.UTF8.GetString(item.Body());

    [Fact]
    public void The_fixture_offers_the_packs_kiff_dev_sells_and_no_plan_whatever_the_store_flags_say()
    {
        // KIFF's can_buy.web as its usage/credits says it, beside the app stores' flags (tiers true there).
        Assert.Equal("/v1/me/usage/credits", WebBuy.Path);
        var said = WebBuy.Of(CloudRead.Of(ContractFile.Answer(WebFixture)));
        Assert.Equal(["credits-500", "credits-1500", "credits-5000"], said.Packs);
        Assert.False(said.Solo);
        Assert.False(said.Tiers);
        Assert.Null(Usage(current: "none").SoloOnWeb(said));
        Assert.Empty(Usage().TiersOnWeb(said));
        // Only those the store sells too, by its name: never the First month pack, never one the store doesn't list.
        Assert.Equal(["credits-500", "credits-1500"], Usage().PacksOnWeb(said).Select(p => p.Id));
        Assert.Equal("Get N credits-500 on kiff.dev", En.Get("billing.tier_on_web", ("plan", Usage().PacksOnWeb(said)[0].Name)));
    }

    [Fact]
    public void The_tiers_by_kiff_s_names_when_web_tiers_is_true_less_the_one_the_account_is_on_and_never_solo()
    {
        var said = Web("""{"tiers":true}""");
        Assert.Equal(["plus", "max"], Usage().TiersOnWeb(said).Select(t => t.Id));
        Assert.Equal(["max"], Usage(current: "plus").TiersOnWeb(said).Select(t => t.Id));
        Assert.Equal(["plus", "max"], Usage(current: "none").TiersOnWeb(said).Select(t => t.Id));
        // KIFF's own store, as the contract has it: Solo Plus and Solo Max, by their names.
        var plans = ContractFile.Answer(SharedFiles.Contract("kiff-usage-plans.json")).GetRawText();
        var store = KiffUsage.Read(JsonDocument.Parse("{\"plan\":\"solo\",\"store\":" + plans + "}").RootElement)!;
        Assert.Equal(["Solo Plus", "Solo Max"], store.TiersOnWeb(said).Select(t => t.Name));
        Assert.Equal("Get Solo Plus on kiff.dev", En.Get("billing.tier_on_web", ("plan", store.TiersOnWeb(said)[0].Name)));
        // The tiers alone: no Solo, no pack.
        Assert.Null(Usage(current: "none").SoloOnWeb(said));
        Assert.Empty(Usage().PacksOnWeb(said));
    }

    [Fact]
    public void Solo_by_kiff_s_name_when_web_solo_is_true_and_the_account_isn_t_on_it()
    {
        var said = Web("""{"solo":true}""");
        Assert.Equal("N solo", Usage(current: "none").SoloOnWeb(said)!.Name);
        Assert.Null(Usage().SoloOnWeb(said));
        Assert.Empty(Usage(current: "none").TiersOnWeb(said));
        // No name for Solo in KIFF's store: nothing to show.
        var nameless = KiffUsage.Read(JsonDocument.Parse("""{"store":{"plans":[{"id":"solo","current":false},{"id":"plus","name":"P","current":false}]}}""").RootElement)!;
        Assert.Null(nameless.SoloOnWeb(said));
        Assert.Null(KiffUsage.Read(JsonDocument.Parse("""{"plan":null}""").RootElement)!.SoloOnWeb(said));
        // KIFF's own store, as the contract has it: Solo by its name, which the account there is on already.
        var plans = ContractFile.Answer(SharedFiles.Contract("kiff-usage-plans.json")).GetRawText();
        var store = KiffUsage.Read(JsonDocument.Parse("{\"store\":" + plans + "}").RootElement)!;
        Assert.Null(store.SoloOnWeb(said));
        var notOn = store with { Tiers = store.Tiers.Select(t => t with { Current = false }).ToList() };
        Assert.Equal("Get Solo on kiff.dev", En.Get("billing.tier_on_web", ("plan", notOn.SoloOnWeb(said)!.Name)));
    }

    [Theory]
    [InlineData("""{"solo":true,"tiers":true,"packs":true,"once":true}""")]
    [InlineData("""{"solo":true,"tiers":true,"packs":true,"web":null}""")]
    [InlineData("""{"solo":true,"tiers":true,"packs":true,"web":{}}""")]
    [InlineData("""{"solo":true,"tiers":true,"packs":true,"web":[]}""")]
    [InlineData("""{"solo":true,"tiers":true,"packs":true,"web":"all"}""")]
    [InlineData("""{"solo":true,"tiers":true,"packs":true,"web":true}""")]
    [InlineData("""{"solo":true,"tiers":true,"packs":true,"web":{"solo":false,"tiers":false,"packs":[]}}""")]
    [InlineData("""{"web":{"solo":"true","tiers":1,"packs":"credits-500"}}""")]
    [InlineData("""{"web":{"solo":{},"tiers":[true],"packs":{"credits-500":true}}}""")]
    [InlineData("""{"web":{"solo":null,"tiers":null,"packs":null}}""")]
    [InlineData("""{"Web":{"solo":true,"tiers":true,"packs":["credits-500"]}}""")]
    [InlineData("""{}""")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("""[{"web":{"solo":true}}]""")]
    [InlineData("\"web\"")]
    public void Nothing_on_kiff_dev_but_what_can_buy_web_says_exactly(string canBuy) => SellsNothing(CanBuy(canBuy));

    [Theory]
    [InlineData("""{"kind":"solo","state":"ok"}""")]
    [InlineData("""{"web":{"solo":true,"tiers":true,"packs":["credits-500"]}}""")]
    [InlineData("""{"buy":{"web":{"solo":true,"tiers":true,"packs":["credits-500"]}}}""")]
    [InlineData("""{"balance":{"can_buy":{"web":{"solo":true,"tiers":true,"packs":["credits-500"]}}}}""")]
    [InlineData("""[{"can_buy":{"web":{"solo":true}}}]""")]
    [InlineData("""{}""")]
    [InlineData("null")]
    [InlineData("7")]
    public void An_answer_without_a_top_level_can_buy_web_sells_nothing(string answer) =>
        SellsNothing(WebBuy.Of(CloudRead.Of(JsonDocument.Parse(answer).RootElement)));

    [Fact]
    public void A_read_that_failed_sells_nothing_whatever_it_carried()
    {
        const string all = """{"can_buy":{"web":{"solo":true,"tiers":true,"packs":["credits-500"]}}}""";
        var answer = JsonDocument.Parse(all).RootElement;
        Assert.Equal(["credits-500"], WebBuy.Of(CloudRead.Of(answer)).Packs);
        // Not read, not reached, refused (its body as sent), unreadable, or an answer under any status but a 2xx.
        SellsNothing(WebBuy.Of(null));
        SellsNothing(WebBuy.Of(CloudRead.Unreached(En)));
        SellsNothing(WebBuy.Of(CloudRead.Refused(En, 503, all)));
        SellsNothing(WebBuy.Of(CloudRead.Refused(En, 404, "")));
        SellsNothing(WebBuy.Of(CloudRead.Refused(En, 200, "")));
        SellsNothing(WebBuy.Of(new CloudRead(answer, Status: 0)));
        SellsNothing(WebBuy.Of(new CloudRead(answer, Status: 403)));
        SellsNothing(WebBuy.Of(new CloudRead(answer, Status: 302)));
        SellsNothing(WebBuy.Of(new CloudRead(null, Status: 200)));
        SellsNothing(WebBuy.None);
    }

    static void SellsNothing(WebBuy said)
    {
        Assert.False(said.Solo);
        Assert.False(said.Tiers);
        Assert.Empty(said.Packs);
        Assert.Null(Usage(current: "none").SoloOnWeb(said));
        Assert.Empty(Usage(current: "none").TiersOnWeb(said));
        Assert.Empty(Usage().PacksOnWeb(said));
    }

    [Fact]
    public void A_pack_kiff_dev_lists_is_kept_only_in_kiff_s_id_shape()
    {
        var said = Web("""{"packs":["credits-500","Credits-1500","credits 1500","../x","","credits-500",7,null,{"id":"credits-1500"},"credits-firstmonth","credits-app\n","a-very-long-pack-id-that-runs-past-forty-x"]}""");
        Assert.Equal(["credits-500", "credits-firstmonth"], said.Packs);
        // The First month pack, even listed, is never offered.
        Assert.Equal(["credits-500"], Usage().PacksOnWeb(said).Select(p => p.Id));
        Assert.Empty(Usage().PacksOnWeb(null));
    }

    [Fact]
    public void No_web_read_or_nothing_listed_offers_nothing()
    {
        var all = Web("""{"solo":true,"tiers":true,"packs":["credits-500"]}""");
        Assert.Null(Usage(current: "none").SoloOnWeb(null));
        Assert.Empty(Usage().TiersOnWeb(null));
        // While KIFF's tiers are off (Solo alone): nothing to list, whatever web says.
        var off = KiffUsage.Read(JsonDocument.Parse("""{"store":{"solo_product":"s","plans":[{"id":"solo","name":"Solo","line":"l","current":true}]}}""").RootElement)!;
        Assert.Empty(off.TiersOnWeb(all));
        Assert.Empty(off.PacksOnWeb(all));
        var bare = KiffUsage.Read(JsonDocument.Parse("""{"plan":"solo"}""").RootElement)!;
        Assert.Empty(bare.TiersOnWeb(all));
        Assert.Null(bare.SoloOnWeb(all));
        Assert.Empty(bare.PacksOnWeb(all));
    }

    [Fact]
    public void A_plan_is_one_of_kiff_s_three_a_pack_is_its_id_and_nothing_else_is_sent()
    {
        Assert.Equal("/v1/me/billing/checkout", WebCheckout.Path);
        Assert.Equal("""{"plan":"solo"}""", Sent(CheckoutItem.ForPlan("solo")!));
        Assert.Equal("""{"plan":"solo_plus"}""", Sent(CheckoutItem.ForPlan("plus")!));
        Assert.Equal("""{"plan":"solo_max"}""", Sent(CheckoutItem.ForPlan("max")!));
        Assert.Equal("""{"pack":"credits-500"}""", Sent(CheckoutItem.ForPack("credits-500")!));
        foreach (var plan in new[] { "ultra", "team", "solo_plus", "Solo", "", "plus " })
            Assert.Null(CheckoutItem.ForPlan(plan));
        foreach (var pack in new[] { "Credits-500", "credits 500", "../x", "", "credits-500\n", "a\"b", "x".PadLeft(41, 'x') })
            Assert.Null(CheckoutItem.ForPack(pack));
        Assert.NotNull(CheckoutItem.ForPack("x".PadLeft(40, 'x')));
        // Every button's body, from the offers alone, is in the closed set.
        var all = Web("""{"solo":true,"tiers":true,"packs":["credits-500","credits-1500","credits-firstmonth"]}""");
        var bodies = new[] { Usage(current: "none").SoloOnWeb(all)! }.Concat(Usage(current: "none").TiersOnWeb(all)).Select(t => Sent(CheckoutItem.ForPlan(t.Id)!))
            .Concat(Usage().PacksOnWeb(all).Select(p => Sent(CheckoutItem.ForPack(p.Id)!)));
        Assert.Equal(["""{"plan":"solo"}""", """{"plan":"solo_plus"}""", """{"plan":"solo_max"}""", """{"pack":"credits-500"}""", """{"pack":"credits-1500"}"""], bodies);
    }

    [Fact]
    public void Stripe_s_own_checkout_page_opens()
    {
        var answer = WebCheckout.Read(En, 200, """{"url":"https://checkout.stripe.com/c/pay/cs_live_1"}""");
        Assert.Equal("https://checkout.stripe.com/c/pay/cs_live_1", answer.Url!.AbsoluteUri);
        Assert.Null(answer.Said);
    }

    [Theory]
    [InlineData("https://evil.example/pay")]
    [InlineData("http://checkout.stripe.com/c/pay/x")]
    [InlineData("https://checkout.stripe.com.evil.example/x")]
    [InlineData("https://evilcheckout.stripe.com/x")]
    [InlineData("https://pay.checkout.stripe.com/x")]
    [InlineData("https://checkout.stripe.com./x")]
    [InlineData("https://checkout.stripe.com@evil.example/x")]
    [InlineData("https://user:pass@checkout.stripe.com/x")]
    [InlineData("https://evil.example@checkout.stripe.com/x")]
    [InlineData("https://checkout.stripe.com:8443/x")]
    [InlineData("https://checkout.stripe.com\\@evil.example/x")]
    [InlineData("https://checkout.stripe.com/x y")]
    [InlineData("//checkout.stripe.com/x")]
    [InlineData("/c/pay/x")]
    [InlineData("javascript:alert(1)")]
    [InlineData("")]
    public void Anything_but_stripe_s_checkout_reads_as_unreadable(string url)
    {
        var answer = WebCheckout.Read(En, 200, JsonSerializer.Serialize(new { url }));
        Assert.Null(answer.Url);
        Assert.Equal(En.Get("billing.request.not_sent", ("why", En.Get("error.ours"))), answer.Said);
    }

    [Fact]
    public void An_answer_without_a_link_reads_as_unreadable()
    {
        foreach (var body in new[] { "{}", """{"url":7}""", "not json", "" })
            Assert.Equal(En.Get("billing.request.not_sent", ("why", En.Get("error.ours"))), WebCheckout.Read(En, 200, body).Said);
    }

    [Fact]
    public void A_refusal_is_kiff_s_words_as_sent()
    {
        var answer = WebCheckout.Read(En, 409, """{"error":"billed_by_apple","message":"Apple bills this account's plan. Change it there."}""");
        Assert.Null(answer.Url);
        Assert.Equal("Apple bills this account's plan. Change it there.", answer.Said);
        // Its words drawn as a line: no direction mark, no line of their own.
        Assert.Equal("Apple bills it.", WebCheckout.Read(En, 409, "{\"message\":\"Apple bills\\u202E\\nit.\"}").Said);
    }

    [Theory]
    [InlineData(409, "error.changed")]
    [InlineData(403, "error.not_allowed")]
    [InlineData(503, "error.down")]
    [InlineData(429, "error.busy")]
    [InlineData(400, "error.ours")]
    [InlineData(0, "error.offline")]
    public void A_refusal_without_words_is_the_app_s_line_for_its_status_never_its_code(int status, string why)
    {
        var said = WebCheckout.Read(En, status, """{"error":"tiers_not_sold"}""").Said;
        Assert.Equal(En.Get("billing.request.not_sent", ("why", En.Get(why))), said);
        Assert.DoesNotContain("tiers_not_sold", said);
        Assert.Equal(said, WebCheckout.Read(En, status, """{"error":"tiers_not_sold","message":"  "}""").Said);
    }
}
