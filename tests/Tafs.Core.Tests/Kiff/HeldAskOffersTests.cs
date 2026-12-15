using System.Text.Json;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Kiff;

/// <summary>
/// Which held calls this PC asks its phone to approve once (<see cref="HeldAskScreen.Offers"/>), as the Mac's
/// <c>HeldAsk.offers</c> and Android's <c>heldAskable</c>: the card and the ask itself both go by it, so each refusal is pinned here.
/// </summary>
[Part("pairing")]
public class HeldAskOffersTests
{
    static readonly Lazy<WordBook> En = new(() => WordBook.Load(SharedFiles.Strings, "en"));

    static string Call(string extra) => $$"""
        {"id":"ce_1","subject":"shop-taf","action":"SHOP_ORDER","entity_id":"call_1","status":"held","accounting_version":3,
          "created_at":"2026-12-15T11:03:00Z","reason_text":"Over 1 order a day","summary":"Place an order","details":[],
          "arguments":{"item":"Paper"},
          "breaches":[{"outcome":"limit_reached","quantity":"count","limit":1,"used":1,"draw":1,"window":"calendar_day"}]{{extra}}}
        """;

    static HeldCall Held(string extra = "") =>
        KiffHeld.ToHeldCall(En.Value, KiffHeld.ReadEach(JsonDocument.Parse("""{"exceptions":[""" + Call(extra) + "]}").RootElement)!.Holds.Single(), "Shop", 0);

    [Fact]
    public void A_whole_hold_approvable_once_is_asked()
    {
        Assert.True(HeldAskScreen.Offers(Held()));
    }

    [Fact]
    public void A_purchase_is_never_asked_it_is_answered_on_the_phone_alone()
    {
        var purchase = Held(""","purchase":{"case_id":"pc_1","version":2,"total":{"minor":1299,"unit":"EUR","scale":2}}""");
        Assert.True(purchase.Purchase);
        Assert.False(HeldAskScreen.Offers(purchase));
        // A null purchase is no purchase.
        Assert.False(Held(""","purchase":null""").Purchase);
        Assert.True(HeldAskScreen.Offers(Held(""","purchase":null""")));
    }

    [Fact]
    public void A_sealed_fill_is_never_asked()
    {
        var fill = Held(""","browser":{"site":"shop.example","act":"fill","sealed_fill":{"field":"card"}}""");
        Assert.True(fill.NeedsRelease);
        Assert.False(HeldAskScreen.Offers(fill));
    }

    [Fact]
    public void A_hold_over_a_total_approving_once_cannot_pass_is_never_asked()
    {
        Assert.False(HeldAskScreen.Offers(Held(""","can_approve_once":false""")));
    }

    [Fact]
    public void A_hold_read_only_in_part_is_never_asked()
    {
        var part = Held(""","arguments_unavailable":true""");
        Assert.True(part.PartlyRead);
        Assert.False(HeldAskScreen.Offers(part));
    }

    [Fact]
    public void An_install_is_never_asked_whether_or_not_its_version_reads()
    {
        Assert.False(HeldAskScreen.Offers(Held() with { Action = "version_install" }));
    }

    [Fact]
    public void A_hold_with_no_accounting_version_or_none_of_KIFF_s_is_never_asked()
    {
        Assert.False(HeldAskScreen.Offers(Held() with { AccountingVersion = null }));
        Assert.False(HeldAskScreen.Offers(Held() with { KiffId = null }));
    }
}
