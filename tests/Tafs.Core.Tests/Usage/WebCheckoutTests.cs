using System.Text;
using System.Text.Json;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Usage;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Usage;

/// <summary>
/// A checkout on kiff.dev from Choose a plan: one POST of the offering item's id as it came, shape-checked, as a plan or a
/// pack, and nothing else; only Stripe's own checkout page opened; a refusal in KIFF's words or the app's line for its status.
/// What is offered is <see cref="OfferingTests"/>.
/// </summary>
[Part("calendar")]
public class WebCheckoutTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static string Sent(CheckoutItem item) => Encoding.UTF8.GetString(item.Body());

    [Fact]
    public void A_plan_or_a_pack_is_posted_by_its_id_as_it_came_and_nothing_else_is_sent()
    {
        Assert.Equal("/v1/me/billing/checkout", WebCheckout.Path);
        Assert.Equal("""{"plan":"solo"}""", Sent(CheckoutItem.ForPlan("solo")!));
        Assert.Equal("""{"plan":"solo_plus"}""", Sent(CheckoutItem.ForPlan("solo_plus")!));
        Assert.Equal("""{"plan":"solo_max"}""", Sent(CheckoutItem.ForPlan("solo_max")!));
        Assert.Equal("""{"pack":"credits-500"}""", Sent(CheckoutItem.ForPack("credits-500")!));
        foreach (var id in new[] { "Solo", "credits 500", "../x", "", "solo\n", "a\"b", "solo.plus", "x".PadLeft(41, 'x') })
        {
            Assert.Null(CheckoutItem.ForPlan(id));
            Assert.Null(CheckoutItem.ForPack(id));
        }
        Assert.NotNull(CheckoutItem.ForPack("x".PadLeft(40, 'x')));
    }

    [Fact]
    public void Only_an_item_kiff_says_this_account_can_buy_has_a_checkout()
    {
        Assert.Equal("""{"plan":"solo_plus"}""", Sent(CheckoutItem.For(new OfferItem("solo_plus", false, "Solo Plus") { Buy = true })!));
        Assert.Equal("""{"pack":"credits-500"}""", Sent(CheckoutItem.For(new OfferItem("credits-500", true, "500 credits") { Buy = true })!));
        Assert.Null(CheckoutItem.For(new OfferItem("solo_plus", false, "Solo Plus")));
        Assert.Null(CheckoutItem.For(new OfferItem("credits-500", true, "500 credits") { Current = true, Featured = true }));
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
