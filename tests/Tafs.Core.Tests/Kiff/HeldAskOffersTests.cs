using System.Text.Json;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Kiff;

/// <summary>
/// Which held calls this PC asks its phone to approve once (<see cref="HeldAskScreen.Offers"/>): those KIFF says are
/// <c>askable</c>, by the rule it holds the ask to, and that read whole here. The card and the ask itself both go by it, and this
/// PC keeps no copy of KIFF's rule, so a hold KIFF says nothing about is never asked.
/// </summary>
[Part("pairing")]
public class HeldAskOffersTests
{
    static readonly Lazy<WordBook> En = new(() => WordBook.Load(SharedFiles.Strings, "en"));

    static string Call(string extra) => $$"""
        {"id":"ce_1","subject":"shop-taf","action":"SHOP_ORDER","entity_id":"call_1","status":"held","accounting_version":3,
          "created_at":"2026-12-15T11:03:00Z","reason_text":"Over 1 order a day","summary":"Place an order","details":[],
          "arguments":{"item":"Paper"},
          "breaches":[{"outcome":"limit_reached","quantity":"count","limit":1,"used":1,"draw":1,"window":"calendar_day"}],
          "askable":true{{extra}}}
        """;

    static HeldCall Held(string extra = "") =>
        KiffHeld.ToHeldCall(En.Value, KiffHeld.ReadEach(JsonDocument.Parse("""{"exceptions":[""" + Call(extra) + "]}").RootElement)!.Holds.Single(), "Shop", 0);

    [Fact]
    public void A_hold_KIFF_says_is_askable_is_asked()
    {
        Assert.True(HeldAskScreen.Offers(Held()));
    }

    [Theory]
    [InlineData("not_held")]
    [InlineData("expired")]
    [InlineData("not_approvable_once")]
    [InlineData("install")]
    [InlineData("phone_only")]
    [InlineData("unchecked")]
    public void A_hold_KIFF_says_is_not_askable_is_never_asked(string why)
    {
        var held = Held($$""","askable":false,"askable_reason":"{{why}}" """);
        Assert.False(held.Askable);
        Assert.False(HeldAskScreen.Offers(held));
    }

    [Fact]
    public void A_hold_KIFF_says_nothing_about_is_never_asked_rather_than_guessed_here()
    {
        Assert.False(HeldAskScreen.Offers(Held(""","askable":null""")));
        Assert.False(HeldAskScreen.Offers(Held() with { Askable = false }));
    }

    [Fact]
    public void A_purchase_KIFF_says_is_phone_only_is_never_asked()
    {
        var purchase = Held(""","purchase":{"case_id":"pc_1","version":2,"total":{"minor":1299,"unit":"EUR","scale":2}},"askable":false,"askable_reason":"phone_only" """);
        Assert.True(purchase.Purchase);
        Assert.False(HeldAskScreen.Offers(purchase));
    }

    [Fact]
    public void A_hold_read_only_in_part_is_never_asked()
    {
        var part = Held(""","arguments_unavailable":true""");
        Assert.True(part.PartlyRead);
        Assert.False(HeldAskScreen.Offers(part));
    }

    [Fact]
    public void A_hold_with_no_accounting_version_or_none_of_KIFF_s_is_never_asked()
    {
        Assert.False(HeldAskScreen.Offers(Held() with { AccountingVersion = null }));
        Assert.False(HeldAskScreen.Offers(Held() with { KiffId = null }));
    }
}
