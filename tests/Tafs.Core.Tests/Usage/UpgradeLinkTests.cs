using System.Text;
using System.Text.Json;
using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Usage;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Usage;

/// <summary>
/// A Buy from Choose a plan: one POST to KIFF's upgrade link with the offering item's id as it came, shape-checked, as a plan
/// or a pack, and nothing else; only kiff.dev's own upgrade page opened; the plain page where KIFF has no link to ask for; any
/// other refusal in KIFF's words or the app's line for its status, opening nothing. What is offered is <see cref="OfferingTests"/>.
/// </summary>
[Part("calendar")]
public class UpgradeLinkTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");
    static readonly WordBook Fr = WordBook.Load(SharedFiles.Strings, "fr");

    static readonly BuyItem Plus = BuyItem.ForPlan("solo_plus")!;
    static readonly BuyItem Pack = BuyItem.ForPack("credits-500")!;

    static string Sent(BuyItem item) => Encoding.UTF8.GetString(item.Body());

    static string Unreadable => En.Get("billing.request.not_sent", ("why", En.Get("error.ours")));

    [Fact]
    public void A_plan_or_a_pack_is_sent_by_its_id_as_it_came_and_nothing_else()
    {
        Assert.Equal("/v1/me/upgrade-link", UpgradeLink.Path);
        Assert.Equal("""{"plan":"solo"}""", Sent(BuyItem.ForPlan("solo")!));
        Assert.Equal("""{"plan":"solo_plus"}""", Sent(Plus));
        Assert.Equal("""{"plan":"solo_max"}""", Sent(BuyItem.ForPlan("solo_max")!));
        Assert.Equal("""{"pack":"credits-500"}""", Sent(Pack));
        foreach (var id in new[] { "Solo", "credits 500", "../x", "", "solo\n", "a\"b", "solo.plus", "a&b=c", "x".PadLeft(41, 'x') })
        {
            Assert.Null(BuyItem.ForPlan(id));
            Assert.Null(BuyItem.ForPack(id));
        }
        Assert.NotNull(BuyItem.ForPack("x".PadLeft(40, 'x')));
    }

    [Fact]
    public void Only_an_item_kiff_says_this_account_can_buy_has_a_buy()
    {
        Assert.Equal("""{"plan":"solo_plus"}""", Sent(BuyItem.For(new OfferItem("solo_plus", false, "Solo Plus") { Buy = true })!));
        Assert.Equal("""{"pack":"credits-500"}""", Sent(BuyItem.For(new OfferItem("credits-500", true, "500 credits") { Buy = true })!));
        Assert.Null(BuyItem.For(new OfferItem("solo_plus", false, "Solo Plus")));
        Assert.Null(BuyItem.For(new OfferItem("credits-500", true, "500 credits") { Current = true, Featured = true }));
    }

    [Fact]
    public void No_buy_without_buy_true_or_for_someone_who_does_not_manage_billing()
    {
        var offering = Offering.Read(JsonDocument.Parse("""
            {"items":[{"id":"solo","kind":"plan","name":"Solo","product":"kiff_solo_monthly","buy":true},{"id":"solo_plus","kind":"plan","name":"Solo Plus"},
                      {"id":"credits-500","kind":"pack","name":"500","product":"kiff_credits_500","buy":true},{"id":"credits-1500","kind":"pack","name":"1500","buy":false}],"words":{"per_month":"a month"}}
            """).RootElement);
        var manager = PlansView.Of(offering, managesBilling: true);
        Assert.Equal(["""{"plan":"solo"}""", null], manager.Plans.Select(p => p.Buy is { } b ? Sent(b) : null));
        Assert.Equal(["""{"pack":"credits-500"}""", null], manager.Packs.Select(p => p.Buy is { } b ? Sent(b) : null));
        var member = PlansView.Of(offering, managesBilling: false);
        Assert.Empty(member.Plans);
        Assert.Empty(member.Packs);
    }

    [Theory]
    [InlineData("https://app.kiff.dev/upgrade")]
    [InlineData("https://app.kiff.dev/upgrade?plan=solo_plus")]
    // KIFF's real shape: the one-time token in the fragment, swapped by a POST on the page.
    [InlineData("https://app.kiff.dev/upgrade#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ")]
    [InlineData("https://app.kiff.dev/upgrade?plan=solo_plus&lang=fr&from=windows#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ")]
    [InlineData("https://app.kiff.dev/upgrade#t=0123456789abcdef")]
    public void Kiff_dev_s_upgrade_page_opens(string url)
    {
        var answer = UpgradeLink.Read(En, Plus, 200, JsonSerializer.Serialize(new { url }), fromWindows: true);
        // Opened exactly as given: not rebuilt or re-encoded, so the token stays in the fragment.
        Assert.Equal(url, answer.Url!.OriginalString);
        Assert.Equal(url, answer.Url.AbsoluteUri);
        Assert.Null(answer.Said);
        // The answer read leniently: other fields don't matter.
        Assert.NotNull(UpgradeLink.Read(En, Plus, 201, JsonSerializer.Serialize(new { url, expires_in = 120, x = new[] { 1 } }), fromWindows: true).Url);
    }

    [Theory]
    [InlineData("http://app.kiff.dev/upgrade")]
    [InlineData("https://kiff.dev/upgrade")]
    [InlineData("https://evil.example/upgrade")]
    [InlineData("https://app.kiff.dev.evil.example/upgrade")]
    [InlineData("https://evilapp.kiff.dev/upgrade")]
    [InlineData("https://x.app.kiff.dev/upgrade")]
    [InlineData("https://app.kiff.dev./upgrade")]
    [InlineData("https://APP.KIFF.DEV/upgrade")]
    [InlineData("https://user:pass@app.kiff.dev/upgrade")]
    [InlineData("https://app.kiff.dev@evil.example/upgrade")]
    [InlineData("https://evil.example@app.kiff.dev/upgrade")]
    [InlineData("https://app.kiff.dev:8443/upgrade")]
    [InlineData("https://app.kiff.dev:443/upgrade")]
    [InlineData("https://app.kiff.dev/upgradeX")]
    [InlineData("https://app.kiff.dev/upgrade/")]
    [InlineData("https://app.kiff.dev/upgrade/x")]
    [InlineData("https://app.kiff.dev/Upgrade")]
    [InlineData("https://app.kiff.dev/dashboard")]
    [InlineData("https://app.kiff.dev/")]
    [InlineData("https://app.kiff.dev/x/../upgrade")]
    [InlineData("https://app.kiff.dev/%75pgrade")]
    [InlineData("https://app.kiff.dev/upgrade#x")]
    [InlineData("https://app.kiff.dev/upgrade#")]
    [InlineData("https://app.kiff.dev/upgrade#t=")]
    [InlineData("https://app.kiff.dev/upgrade#t=short")]
    [InlineData("https://app.kiff.dev/upgrade#t=0123456789abcde")]
    [InlineData("https://app.kiff.dev/upgrade#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ&x=1")]
    [InlineData("https://app.kiff.dev/upgrade#x=1&t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ")]
    [InlineData("https://app.kiff.dev/upgrade#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ#b")]
    [InlineData("https://app.kiff.dev/upgrade#t=a#b")]
    [InlineData("https://app.kiff.dev/upgrade##t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ")]
    [InlineData("https://app.kiff.dev/upgrade#t=%41%41%41%41%41%41%41%41%41%41%41%41%41%41%41%41")]
    [InlineData("https://app.kiff.dev/upgrade#T=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ")]
    [InlineData("https://app.kiff.dev/upgrade#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ=")]
    [InlineData("https://app.kiff.dev/upgrade#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ+/")]
    [InlineData("https://app.kiff.dev/upgrade#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ ")]
    [InlineData("https://app.kiff.dev/upgrade#t=Zm9vYmFy YmF6cXV4LV9f")]
    [InlineData("https://app.kiff.dev/upgrade#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ\n")]
    [InlineData("https://app.kiff.dev/upgrade#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ\u202E")]
    [InlineData("https://app.kiff.dev/upgrade#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ\u200F")]
    [InlineData("https://app.kiff.dev/upgrade#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ\u2066")]
    [InlineData("https://app.kiff.dev/upgradeX#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ")]
    [InlineData("https://app.kiff.dev/upgrade/#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ")]
    [InlineData("https://evil.example/upgrade#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ")]
    [InlineData("https://evil.example/#https://app.kiff.dev/upgrade")]
    [InlineData("https://app.kiff.dev:443/upgrade#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ")]
    [InlineData("https://user@app.kiff.dev/upgrade#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ")]
    [InlineData("http://app.kiff.dev/upgrade#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ")]
    [InlineData("https://app.kiff.dev\\@evil.example/upgrade")]
    [InlineData("https://app.kiff.dev/upgrade?x= y")]
    [InlineData("https://app.kiff.dev/upgrade?x=\u202Ey")]
    [InlineData("//app.kiff.dev/upgrade")]
    [InlineData("/upgrade")]
    [InlineData("upgrade?plan=solo")]
    [InlineData("javascript:alert(1)")]
    [InlineData("")]
    public void Anything_but_the_upgrade_page_opens_nothing_and_reads_as_unreadable(string url)
    {
        Assert.Null(UpgradeLink.Page(url, fromWindows: true));
        var answer = UpgradeLink.Read(En, Plus, 200, JsonSerializer.Serialize(new { url }), fromWindows: true);
        Assert.Null(answer.Url);
        Assert.Equal(Unreadable, answer.Said);
    }

    [Theory]
    [InlineData("https://app.kiff.dev/upgrade?plan=solo_plus")]
    [InlineData("https://app.kiff.dev/upgrade?pack=credits-500")]
    [InlineData("https://app.kiff.dev/upgrade?lang=pt-BR")]
    [InlineData("https://app.kiff.dev/upgrade?from=windows")]
    [InlineData("https://app.kiff.dev/upgrade?plan=solo&pack=credits-500&lang=zh-Hant&from=windows")]
    [InlineData("https://app.kiff.dev/upgrade?from=windows&lang=fr&plan=solo_max")]
    [InlineData("https://app.kiff.dev/upgrade?lang=sr-Latn&pack=credits-1500#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ")]
    public void The_query_takes_plan_pack_lang_and_from(string url)
    {
        Assert.Equal(url, UpgradeLink.Page(url, fromWindows: true)!.OriginalString);
        Assert.Equal(url, UpgradeLink.Page(url, fromWindows: false)!.OriginalString);
        Assert.NotNull(UpgradeLink.Page("https://app.kiff.dev/upgrade?plan=" + new string('x', 40), fromWindows: true));
    }

    [Theory]
    // A key tafs cloud's /upgrade doesn't take.
    [InlineData("https://app.kiff.dev/upgrade?u=1")]
    [InlineData("https://app.kiff.dev/upgrade?next=x")]
    [InlineData("https://app.kiff.dev/upgrade?return=x")]
    [InlineData("https://app.kiff.dev/upgrade?t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ")]
    [InlineData("https://app.kiff.dev/upgrade?t=Zm9vYmFy&plan=solo_plus")]
    [InlineData("https://app.kiff.dev/upgrade?plan=solo&next=x")]
    [InlineData("https://app.kiff.dev/upgrade?Plan=solo")]
    // A key twice.
    [InlineData("https://app.kiff.dev/upgrade?plan=solo&plan=solo_plus")]
    [InlineData("https://app.kiff.dev/upgrade?lang=fr&plan=solo&lang=fr")]
    // Empty parts.
    [InlineData("https://app.kiff.dev/upgrade?")]
    [InlineData("https://app.kiff.dev/upgrade?#t=Zm9vYmFyYmF6cXV4LV9fLTEyMzQ")]
    [InlineData("https://app.kiff.dev/upgrade?plan=")]
    [InlineData("https://app.kiff.dev/upgrade?plan")]
    [InlineData("https://app.kiff.dev/upgrade?=solo")]
    [InlineData("https://app.kiff.dev/upgrade?&plan=solo")]
    [InlineData("https://app.kiff.dev/upgrade?plan=solo&")]
    [InlineData("https://app.kiff.dev/upgrade?plan=solo&&lang=fr")]
    [InlineData("https://app.kiff.dev/upgrade??plan=solo")]
    [InlineData("https://app.kiff.dev/upgrade?plan==solo")]
    // Escapes, '+' and other characters.
    [InlineData("https://app.kiff.dev/upgrade?plan=solo%5Fplus")]
    [InlineData("https://app.kiff.dev/upgrade?pl%61n=solo")]
    [InlineData("https://app.kiff.dev/upgrade?plan=solo+plus")]
    [InlineData("https://app.kiff.dev/upgrade?plan=solo\u200B")]
    [InlineData("https://app.kiff.dev/upgrade?plan=\u200Bsolo")]
    [InlineData("https://app.kiff.dev/upgrade?plan=solo\uFEFF")]
    [InlineData("https://app.kiff.dev/upgrade?\uFEFFplan=solo")]
    [InlineData("https://app.kiff.dev/upgrade?plan=s\u00F6lo")]
    [InlineData("https://app.kiff.dev/upgrade?plan=solo;lang=fr")]
    [InlineData("https://app.kiff.dev/upgrade?from=https://evil.example")]
    [InlineData("https://app.kiff.dev/upgrade?from=a/b")]
    [InlineData("https://app.kiff.dev/upgrade?from=a:b")]
    [InlineData("https://app.kiff.dev/upgrade?lang=fr.x")]
    [InlineData("https://app.kiff.dev/upgrade?plan=solo.plus")]
    [InlineData("https://app.kiff.dev/upgrade?plan=solo~")]
    // Over 40 characters.
    [InlineData("https://app.kiff.dev/upgrade?plan=xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx")]
    public void Any_other_query_opens_nothing(string url)
    {
        Assert.Null(UpgradeLink.Page(url, fromWindows: true));
        Assert.Null(UpgradeLink.Page(url, fromWindows: false));
        Assert.Null(UpgradeLink.Read(En, Plus, 200, JsonSerializer.Serialize(new { url }), fromWindows: true).Url);
    }

    [Fact]
    public void From_windows_from_is_only_windows()
    {
        foreach (var from in new[] { "linux", "mac", "Windows", "windows_", "x" })
        {
            var url = "https://app.kiff.dev/upgrade?plan=solo&from=" + from;
            Assert.Null(UpgradeLink.Page(url, fromWindows: true));
            Assert.Equal(url, UpgradeLink.Page(url, fromWindows: false)!.OriginalString);
        }
        Assert.Null(UpgradeLink.Read(En, Plus, 200, """{"url":"https://app.kiff.dev/upgrade?from=linux"}""", fromWindows: true).Url);
        Assert.NotNull(UpgradeLink.Read(En, Plus, 200, """{"url":"https://app.kiff.dev/upgrade?from=linux"}""", fromWindows: false).Url);
    }

    [Fact]
    public void The_app_s_own_plain_page_passes_the_same_check()
    {
        var langs = ProfileWords.KiffLanguages.Cast<string?>().Append("en").Append("xx").Append(null);
        foreach (var item in new[] { Plus, Pack, BuyItem.ForPlan("solo")!, BuyItem.ForPack("x".PadLeft(40, 'x'))! })
        foreach (var lang in langs)
        foreach (var fromWindows in new[] { true, false })
        {
            var plain = UpgradeLink.Plain(item, lang, fromWindows);
            Assert.Equal(plain.OriginalString, UpgradeLink.Page(plain.OriginalString, fromWindows)!.OriginalString);
            Assert.Equal(plain.AbsoluteUri, UpgradeLink.Page(plain.AbsoluteUri, fromWindows)!.AbsoluteUri);
        }
    }

    [Fact]
    public void The_token_is_16_to_512_base64url_characters()
    {
        Assert.NotNull(UpgradeLink.Page("https://app.kiff.dev/upgrade#t=" + new string('A', 16), fromWindows: true));
        Assert.NotNull(UpgradeLink.Page("https://app.kiff.dev/upgrade#t=" + new string('-', 256) + new string('_', 256), fromWindows: true));
        Assert.Null(UpgradeLink.Page("https://app.kiff.dev/upgrade#t=" + new string('A', 15), fromWindows: true));
        Assert.Null(UpgradeLink.Page("https://app.kiff.dev/upgrade#t=" + new string('A', 513), fromWindows: true));
        var tooLong = "https://app.kiff.dev/upgrade#t=" + new string('A', 513);
        Assert.Null(UpgradeLink.Read(En, Plus, 200, JsonSerializer.Serialize(new { url = tooLong }), fromWindows: true).Url);
    }

    [Fact]
    public void The_plain_page_has_no_fragment()
    {
        foreach (var status in new[] { 0, 404, 405, 501 })
        {
            var url = UpgradeLink.Read(Fr, Plus, status, """{"url":"https://app.kiff.dev/upgrade#t=0123456789abcdef"}""", fromWindows: true).Url!;
            Assert.Equal("", url.Fragment);
            Assert.DoesNotContain('#', url.OriginalString);
        }
    }

    [Fact]
    public void An_answer_without_a_link_reads_as_unreadable_and_opens_nothing()
    {
        foreach (var body in new[] { "{}", """{"url":7}""", """{"url":null}""", "[]", "not json", "" })
        {
            var answer = UpgradeLink.Read(En, Plus, 200, body, fromWindows: true);
            Assert.Null(answer.Url);
            Assert.Equal(Unreadable, answer.Said);
        }
    }

    [Theory]
    [InlineData(404)]
    [InlineData(405)]
    [InlineData(501)]
    [InlineData(0)]
    public void Without_the_link_the_plain_page_opens(int status)
    {
        var answer = UpgradeLink.Read(Fr, Plus, status, """{"message":"Not found"}""", fromWindows: true);
        Assert.Equal("https://app.kiff.dev/upgrade?plan=solo_plus&lang=fr&from=windows", answer.Url!.AbsoluteUri);
        Assert.Null(answer.Said);
        Assert.Equal("https://app.kiff.dev/upgrade?pack=credits-500&lang=fr&from=windows", UpgradeLink.Read(Fr, Pack, status, "", fromWindows: true).Url!.AbsoluteUri);
    }

    [Fact]
    public void The_plain_page_is_the_item_kiff_s_language_tag_and_from_windows_and_nothing_else()
    {
        Assert.Equal("https://app.kiff.dev/upgrade?plan=solo_plus&lang=en&from=windows", UpgradeLink.Plain(Plus, "en", fromWindows: true).AbsoluteUri);
        Assert.Equal("https://app.kiff.dev/upgrade?pack=credits-500&lang=zh-Hant&from=windows", UpgradeLink.Plain(Pack, "zh-Hant", fromWindows: true).AbsoluteUri);
        Assert.Equal("https://app.kiff.dev/upgrade?plan=solo_plus&lang=sr-Latn&from=windows", UpgradeLink.Plain(Plus, "sr-Latn", fromWindows: true).AbsoluteUri);
        Assert.Equal("https://app.kiff.dev/upgrade?pack=credits-500&lang=pt-BR", UpgradeLink.Plain(Pack, "pt-BR", fromWindows: false).AbsoluteUri);
        // A language that isn't one of KIFF's tags is left out, whatever it holds.
        foreach (var lang in new[] { "xx", "fr-CA", "FR", "en&from=evil", "de#x", "en US", "", null })
        {
            Assert.Equal("https://app.kiff.dev/upgrade?plan=solo_plus&from=windows", UpgradeLink.Plain(Plus, lang, fromWindows: true).AbsoluteUri);
            Assert.Equal("https://app.kiff.dev/upgrade?pack=credits-500", UpgradeLink.Plain(Pack, lang, fromWindows: false).AbsoluteUri);
        }
        // Every plain page is one the app would open.
        foreach (var lang in new[] { "en", "ar", "zh-Hant", "pt-BR" })
            Assert.NotNull(UpgradeLink.Page(UpgradeLink.Plain(Plus, lang, fromWindows: true).AbsoluteUri, fromWindows: true));
    }

    [Fact]
    public void A_refusal_is_kiff_s_words_as_sent_and_opens_nothing()
    {
        var answer = UpgradeLink.Read(En, Plus, 409, """{"error":"billed_by_apple","message":"Apple bills this account's plan. Change it there."}""", fromWindows: true);
        Assert.Null(answer.Url);
        Assert.Equal("Apple bills this account's plan. Change it there.", answer.Said);
        // Its words drawn as a line: no direction mark, no line of their own.
        Assert.Equal("Apple bills it.", UpgradeLink.Read(En, Plus, 403, "{\"message\":\"Apple bills\\u202E\\nit.\"}", fromWindows: true).Said);
        // A refusal's url is never opened.
        Assert.Null(UpgradeLink.Read(En, Plus, 429, """{"url":"https://app.kiff.dev/upgrade","message":"Slow down."}""", fromWindows: true).Url);
    }

    [Theory]
    [InlineData(401, "error.signed_out")]
    [InlineData(403, "error.not_allowed")]
    [InlineData(409, "error.changed")]
    [InlineData(429, "error.busy")]
    [InlineData(500, "error.down")]
    [InlineData(503, "error.down")]
    [InlineData(400, "error.ours")]
    public void A_refusal_without_words_is_the_app_s_line_for_its_status_never_its_code(int status, string why)
    {
        var answer = UpgradeLink.Read(En, Plus, status, """{"error":"tiers_not_sold"}""", fromWindows: true);
        Assert.Null(answer.Url);
        Assert.Equal(En.Get("billing.request.not_sent", ("why", En.Get(why))), answer.Said);
        Assert.DoesNotContain("tiers_not_sold", answer.Said);
        Assert.Equal(answer.Said, UpgradeLink.Read(En, Plus, status, """{"error":"tiers_not_sold","message":"  "}""", fromWindows: true).Said);
    }

    /// <summary>
    /// The page's way back on Windows is exactly tafs://upgrade/done: nothing in it is read, and anything more or less (a bare
    /// tafs://, a query saying what was bought, another host or path, a port, a user, a fragment) isn't it.
    /// </summary>
    [Fact]
    public void The_way_back_is_exactly_tafs_upgrade_done_and_carries_nothing()
    {
        Assert.Equal("tafs://upgrade/done", UpgradeLink.Back);
        Assert.True(UpgradeLink.IsBack(new Uri("tafs://upgrade/done")));
        foreach (var other in new[]
        {
            "tafs://", "tafs://upgrade", "tafs://upgrade/", "tafs://upgrade/done/", "tafs://upgrade/done?paid=plan",
            "tafs://upgrade/done#plan", "tafs://upgrade:8080/done", "tafs://me@upgrade/done", "tafs://UPGRADE/done",
            "tafs://upgrade/DONE", "tafs://upgrade/done%2F", "tafs://planque/upgrade/done", "https://upgrade/done",
            "dev.kiff.tafs://upgrade/done", "tafs://upgrade/./done",
        })
            Assert.False(UpgradeLink.IsBack(new Uri(other)), other);
        Assert.False(UpgradeLink.IsBack(null));
        Assert.False(UpgradeLink.IsBack(new Uri("upgrade/done", UriKind.Relative)));
    }
}
