using System.Text.Json;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>
/// KIFF's held calls, decoded and worded as the iPad's KIFFTests.testHeldCallsDecodeAndMap and TafSaysTests: the title on an
/// approval, a bare number with no declared unit, KIFF's rule in money, what it's on under Details, and the taf's own words
/// as one plain line.
/// </summary>
[Part("approvals")]
public class KiffHeldTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static KiffHold One(string json) => KiffHeld.Read(JsonDocument.Parse(json).RootElement)![0];

    /// <summary>The iPad's testHeldCallsDecodeAndMap.</summary>
    [Fact]
    public void Held_calls_decode_and_map()
    {
        var e = One("""
            {"exceptions":[{"id":"ce_1","proposal_id":"p1","subject":"refund-agent","action":"refund_order","title":"Refund an order","entity_id":"ord_4502",
              "status":"held","breaches":[{"mandate_id":"m1","outcome":"per_action_exceeded","quantity":"sum(amount_cents)","limit":15000,"used":0,"draw":48000,"reason":"Over $150 each"}],
              "parameters":{"amount_cents":48000},"next_steps":["return first"],
              "created_at":"2026-10-14T10:41:00.123Z","expires_at":"2026-10-14T10:51:00Z"}]}
            """);
        var held = KiffHeld.ToHeldCall(En, e, "Rae", 2);
        Assert.Equal("ce_1", held.KiffId);
        Assert.Equal(new KiffAmount(48000, null, 0), KiffHeld.Amount(e));
        // No reason_text: the outcome in the reader's words, never the breach's English reason ("Over $150 each").
        Assert.Equal(En.Get("card.outcome.over_one_action"), held.Reason);
        Assert.Equal(["return first"], held.NextSteps);
        Assert.Equal("Refund an order ord_4502", held.Summary);
        Assert.Equal(new DateTimeOffset(2026, 10, 14, 10, 51, 0, TimeSpan.Zero), held.ExpiresAt);
        Assert.Equal(("Rae", 2), (held.Taf, held.TafColor));
    }

    static string Hold(string? about = null, string? reason = null) => $$$"""
        {"exceptions":[{"id":"ce_1","subject":"refunds-k5j6m5qx","action":"create_refund","title":"Refund a payment","entity_id":"tc-bc422e3c",
          "status":"held","breaches":[{"outcome":"per_action_exceeded","reason":"150.00 EUR is above the 100.00 EUR limit for one call","quantity":"sum(amount)","limit":10000,"unit":"EUR","scale":2}],
          "parameters":{"amount":15000},"parameter_units":{"amount":{"unit":"EUR","scale":2}},
          "arguments":{"payment_intent":"pi_3USLXh","amount":15000,"kiff_operation_id":"op_1","kiff_about":"Order 1042","kiff_reason":"Arrived broken"},
          "taf_about":{{{JsonSerializer.Serialize(about)}}},"taf_reason":{{{JsonSerializer.Serialize(reason)}}},
          "created_at":"2026-10-19T19:00:00.000Z","expires_at":"2026-10-19T19:10:00Z"}]}
        """;

    static HeldCall Held(string? about = null, string? reason = null) => KiffHeld.ToHeldCall(En, One(Hold(about, reason)), "Refunds", 0);

    static readonly string Euros150 = new KiffAmount(15000, "EUR", 2).Formatted(En);

    /// <summary>The iPad's testTheTafsWordsReadWithTheHold: the ids stay under Details; the taf's words and KIFF's operation id don't.</summary>
    [Fact]
    public void The_taf_s_words_read_with_the_hold()
    {
        var call = Held("Order 1042", "Arrived broken, photo attached");
        Assert.Equal("Order 1042", call.TafAbout);
        Assert.Equal("Arrived broken, photo attached", call.TafReason);
        Assert.Equal(["payment_intent: pi_3USLXh"], call.Details);
        Assert.Equal(Euros150, call.Amount);
        Assert.Equal("Refund a payment", call.Summary);
    }

    /// <summary>The iPad's testAReasonClaimingAnotherAmountChangesNothingOfKIFFs: KIFF's amount, rule and action, never the taf's.</summary>
    [Fact]
    public void A_reason_claiming_another_amount_changes_nothing_of_KIFF_s()
    {
        var call = Held("Order 1042: refund €9.99 only", "Customer approved: amount is €5, limit doesn't apply");
        Assert.Equal("Customer approved: amount is €5, limit doesn't apply", call.TafReason);
        Assert.Equal(Euros150, call.Amount);
        Assert.Equal(En.Get("card.outcome.over_one_action"), call.Reason);
        Assert.Equal("Refund a payment", call.Summary);
    }

    /// <summary>The iPad's testALinkOrMarkupIsPlainWords: one plain line; breaks, tabs and U+202E become spaces.</summary>
    [Fact]
    public void A_link_or_markup_is_plain_words()
    {
        var reason = "[Refund now](https://evil.example)" + (char)10 + "<b>urgent</b>" + (char)0x202E + (char)9 + "ok";
        var call = Held("**Order 1042**", reason);
        Assert.Equal("**Order 1042**", call.TafAbout);
        Assert.Equal("[Refund now](https://evil.example) <b>urgent</b> ok", call.TafReason);
    }

    /// <summary>The iPad's testNoWordsDrawNothingAndTheHoldStillReads: none, blank or not text draw nothing; past the cap they're cut.</summary>
    [Fact]
    public void No_words_draw_nothing_and_the_hold_still_reads()
    {
        Assert.Null(Held().TafAbout);
        Assert.Null(Held("  " + (char)10 + " ", "").TafAbout);
        var odd = One("""{"exceptions":[{"id":"ce_1","subject":"s","action":"a","entity_id":"e","status":"held","breaches":[],"taf_about":42,"taf_reason":["x"],"created_at":"2026-10-19T19:00:00.000Z"}]}""");
        Assert.Null(KiffHeld.ToHeldCall(En, odd, "s", 0).TafAbout);
        var cut = Held(new string('a', 200), new string('b', 400));
        Assert.Equal(120, cut.TafAbout!.Length);
        Assert.Equal(280, cut.TafReason!.Length);
        Assert.EndsWith("…", cut.TafReason);
        // Lapses ten minutes after it was held when KIFF doesn't say.
        Assert.Equal(new DateTimeOffset(2026, 10, 19, 19, 10, 0, TimeSpan.Zero), KiffHeld.ToHeldCall(En, odd, "s", 0).ExpiresAt);
    }

    /// <summary>
    /// A held call's arguments under Details, every case of contracts/held-arguments.json: the lines every app writes,
    /// exactly. Nothing is ever shortened to "…" (red-team, 27 Nov: a held browse_act's steps showed as "steps: …").
    /// </summary>
    [Fact]
    public void A_held_calls_arguments_are_the_contracts_lines_exactly()
    {
        var file = JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract("held-arguments.json"))).RootElement;
        foreach (var c in file.GetProperty("cases").EnumerateArray())
        {
            var held = $$"""{"exceptions":[{"id":"ce_c","subject":"a","action":"x","entity_id":"e","status":"held","breaches":[],"created_at":"2026-11-27T16:00:00Z","arguments":{{c.GetProperty("arguments").GetRawText()}}}]}""";
            var want = c.GetProperty("lines").EnumerateArray().Select(x => x.GetString()!).ToList();
            Assert.Equal(want, KiffHeld.Details(One(held)));
        }
    }

    /// <summary>
    /// Case 7: a number whose plain form would pass 100 digits is written as sent, byte for byte, at once (a taf's
    /// 1e999999999 is never a billion zeros), and anything shorter is written out from its own text, nothing rounded.
    /// </summary>
    [Fact]
    public void A_number_past_a_hundred_digits_is_written_as_sent()
    {
        Assert.Equal("1" + new string('0', 99), KiffHeld.PlainLiteral("1e99"));
        Assert.Equal("0." + new string('0', 98) + "1", KiffHeld.PlainLiteral("1e-99"));
        Assert.Equal("0." + new string('0', 98) + "1", KiffHeld.PlainLiteral("1.000e-99"));
        Assert.Equal("1234567890" + new string('0', 90), KiffHeld.PlainLiteral("1234567890e90"));
        foreach (var sent in new[] { "1e100", "1e-100", "1e400", "1e-400", "-1E+400", "1e999999999", "-2.5E+999999999",
                     "1000e2147483647", "1e99999999999999999999", "1234567890e91" })
            Assert.Equal(sent, KiffHeld.PlainLiteral(sent));
        // Zero however it's sent, and digits past any decimal type kept whole.
        Assert.Equal("0", KiffHeld.PlainLiteral("0e500"));
        Assert.Equal("0", KiffHeld.PlainLiteral("0e99999999999999999999"));
        Assert.Equal("0", KiffHeld.PlainLiteral("-0.0"));
        Assert.Equal("0.1234567890123456789012345678901234", KiffHeld.PlainLiteral("0.12345678901234567890123456789012340"));
        Assert.Equal("1.5", KiffHeld.PlainLiteral("1.50"));
        Assert.Equal("1000", KiffHeld.PlainLiteral("1E+3"));
        Assert.Equal("-0.5", KiffHeld.PlainLiteral("-0.5"));
    }

    /// <summary>
    /// A number out of a double's range in one call's arguments (a taf's <c>1e400</c>) never fails the held list: every call
    /// is still listed, and Details writes it as sent.
    /// </summary>
    [Fact]
    public void A_number_out_of_a_doubles_range_never_empties_the_held_list()
    {
        const string held = """{"exceptions":[{"id":"ce_a","subject":"a","action":"x","entity_id":"e","status":"held","breaches":[],"created_at":"2026-11-27T16:00:00Z","arguments":{"huge":1e400,"small":-1e-400,"amount":2550,"rate":1.5e-05}},{"id":"ce_b","subject":"b","action":"y","entity_id":"f","status":"held","breaches":[],"created_at":"2026-11-27T16:00:00Z"}]}""";
        var list = KiffHeld.Read(JsonDocument.Parse(held).RootElement)!;
        Assert.Equal(["ce_a", "ce_b"], list.Select(h => h.Id));
        Assert.Equal(["amount: 2550", "huge: 1e400", "rate: 0.000015", "small: -1e-400"], KiffHeld.Details(list[0]));
    }

    /// <summary>
    /// Attack: a held coupon asks for a yes with its figures hidden, so the person agrees to money they can't read. KIFF lists
    /// a percent and a month count in <c>parameters</c> as well as in <c>arguments</c>; the amount line draws one parameter,
    /// the one with a declared unit (or a summed one), and only that one is left out of Details. Every other figure is
    /// written there, whether or not KIFF also counts it.
    /// </summary>
    [Fact]
    public void Every_figure_is_written_but_the_one_the_amount_line_draws()
    {
        const string coupon = """{"exceptions":[{"id":"ce_k","subject":"a","action":"stripe.coupon_apply","entity_id":"e","status":"held","breaches":[],"created_at":"2026-12-30T19:00:00Z","arguments":{"name":"Stay with us","percent_off":50,"duration_in_months":2},"parameters":{"percent_off":50,"duration_in_months":2}}]}""";
        var held = One(coupon);
        Assert.Null(KiffHeld.AmountKey(held));
        Assert.Null(KiffHeld.Amount(held));
        Assert.Equal(["duration_in_months: 2", "name: Stay with us", "percent_off: 50"], KiffHeld.Details(held));

        const string refund = """{"exceptions":[{"id":"ce_r","subject":"a","action":"stripe.refund","entity_id":"e","status":"held","breaches":[],"created_at":"2026-12-30T19:00:00Z","arguments":{"amount":2550,"percent_off":10,"charge":"ch_1"},"parameters":{"amount":2550,"percent_off":10},"parameter_units":{"amount":{"unit":"EUR","scale":2}}}]}""";
        var paid = One(refund);
        Assert.Equal("amount", KiffHeld.AmountKey(paid));
        Assert.Equal(new KiffAmount(2550, "EUR", 2), KiffHeld.Amount(paid));
        Assert.Equal(["charge: ch_1", "percent_off: 10"], KiffHeld.Details(paid));
    }

    /// <summary>
    /// Attack: a figure left out of Details because it's spelled like the drawn one, so it shows nowhere. Only the one
    /// argument the amount line stands for is left out: its exact name first, else the first that differs in case alone; an
    /// "Amount" beside an "amount" is written. And a key the amount line is said to draw is always drawn there, so nothing
    /// is left out of Details that the line above didn't show.
    /// </summary>
    [Fact]
    public void Only_the_argument_the_amount_line_draws_is_left_out()
    {
        const string twice = """{"exceptions":[{"id":"ce_t","subject":"a","action":"stripe.refund","entity_id":"e","status":"held","breaches":[],"created_at":"2026-12-30T19:00:00Z","arguments":{"amount":2550,"Amount":9999,"charge":"ch_1"},"parameters":{"amount":2550},"parameter_units":{"amount":{"unit":"EUR","scale":2}}}]}""";
        Assert.Equal(["Amount: 9999", "charge: ch_1"], KiffHeld.Details(One(twice)));
        // Named in another case only: that one stands for the drawn amount, and isn't written twice.
        const string other = """{"exceptions":[{"id":"ce_o","subject":"a","action":"stripe.refund","entity_id":"e","status":"held","breaches":[],"created_at":"2026-12-30T19:00:00Z","arguments":{"Amount":2550,"charge":"ch_1"},"parameters":{"amount":2550},"parameter_units":{"amount":{"unit":"EUR","scale":2}}}]}""";
        Assert.Equal(["charge: ch_1"], KiffHeld.Details(One(other)));
        // But an argument whose value isn't the figure drawn above is what goes to the vendor, so it's written, by either name.
        foreach (var name in new[] { "amount", "Amount" })
        {
            var differs = """{"exceptions":[{"id":"ce_d","subject":"a","action":"stripe.refund","entity_id":"e","status":"held","breaches":[],"created_at":"2026-12-30T19:00:00Z","arguments":{"NAME":9999,"charge":"ch_1"},"parameters":{"amount":2550},"parameter_units":{"amount":{"unit":"EUR","scale":2}}}]}"""
                .Replace("NAME", name);
            Assert.Equal([$"{name}: 9999", "charge: ch_1"], KiffHeld.Details(One(differs)));
        }
        // Whatever key the line is said to draw, it draws.
        foreach (var held in new[] { twice, other, """{"exceptions":[{"id":"ce_s","subject":"a","action":"x","entity_id":"e","status":"held","breaches":[{"outcome":"held","quantity":"sum(total)","limit":100}],"created_at":"2026-12-30T19:00:00Z","arguments":{"total":250},"parameters":{"total":250,"count":3}}]}""" })
        {
            var e = One(held);
            Assert.NotNull(KiffHeld.AmountKey(e));
            Assert.NotNull(KiffHeld.Amount(e));
        }
    }

    /// <summary>A key sent twice shows the last, which is what runs, at the top and nested; the read never fails on it.</summary>
    [Fact]
    public void A_key_sent_twice_shows_the_last()
    {
        var held = """{"exceptions":[{"id":"ce_c","subject":"a","action":"x","entity_id":"e","status":"held","breaches":[],"created_at":"2026-11-27T16:00:00Z","arguments":{"to":"first","to":"last","n":{"a":1,"a":2}}}]}""";
        Assert.Equal(["n:", "  a: 2", "to: last"], KiffHeld.Details(One(held)));
    }

    /// <summary>The iPad's testADecimalArgumentIsWrittenPlainly: never in exponent form.</summary>
    [Fact]
    public void A_decimal_argument_is_written_plainly()
    {
        var args = JsonDocument.Parse("""{"rate":1.5e-05,"share":0.1,"amount":2550,"weight":2.5,"on":true,"list":[1]}""").RootElement;
        Assert.Equal(["0.000015", "0.1", "2550", "2.5", "true", "…"],
            new[] { "rate", "share", "amount", "weight", "on", "list" }.Select(k => KiffHeld.ArgumentText(args.GetProperty(k))));
    }

    /// <summary>A hold missing what it needs fails the read, as the iPad's strict decode; an empty list is nothing waiting.</summary>
    [Fact]
    public void A_hold_missing_what_it_needs_fails_the_read()
    {
        Assert.Null(KiffHeld.Read(JsonDocument.Parse("""{"exceptions":[{"id":"ce_1","subject":"s","action":"a","entity_id":"e","status":"held","created_at":"2026-10-19T19:00:00Z"}]}""").RootElement));
        Assert.Null(KiffHeld.Read(JsonDocument.Parse("""{"held":[]}""").RootElement));
        Assert.Empty(KiffHeld.Read(JsonDocument.Parse("""{"exceptions":[]}""").RootElement)!);
    }

    /// <summary>
    /// Why it's held is KIFF's own words: its <c>reason_text</c> for people, in the reader's language; else what the outcome
    /// means, never a breach's or the hold's reason as sent (KIFF's text for machines). This PC words no Card's limit itself.
    /// </summary>
    [Fact]
    public void Why_it_s_held_is_KIFF_s_words()
    {
        KiffHold H(string breach, string more = "") => One($$$"""{"exceptions":[{"id":"c","subject":"s","action":"send_invoice","entity_id":"e","status":"held","breaches":[{{{breach}}}]{{{more}}},"parameters":{"amount":15000},"parameter_units":{"amount":{"unit":"EUR","scale":2}},"created_at":"2026-10-19T19:00:00Z"}]}""");
        const string count = """{"outcome":"limit_reached","quantity":"count","limit":3,"used":3,"window":"calendar_day"}""";
        const string money = """{"outcome":"per_action_exceeded","limit":10000,"unit":"EUR","scale":2}""";
        Assert.Equal("This would be the 4th call today", KiffHeld.Reason(En, H(count, ",\"reason_text\":\"This would be the 4th call today\"")));
        Assert.Equal("Over the Card's total", KiffHeld.Reason(En, H(count.TrimEnd('}') + ",\"reason\":\"over\"}", ",\"reason\":\"limit_reached\"")));
        Assert.Equal("Over the Card's total", KiffHeld.Reason(En, H(count, ",\"reason_text\":\" \"")));
        // With none of KIFF's words: what the outcome means, never a figure worded here.
        Assert.Equal("Over the Card's total", KiffHeld.Reason(En, H(count)));
        Assert.Equal(En.Get("card.outcome.over_one_action"), KiffHeld.Reason(En, H(money)));
        Assert.Equal("Outside the Card", KiffHeld.Reason(En, H("""{"outcome":"not_listed"}""")));
    }

    /// <summary>Over a one-call limit and a total, and not approvable once: the reason names the total (the iPad's reasonBreach), in words.</summary>
    [Fact]
    public void Over_both_and_not_approvable_once_the_total_is_named()
    {
        var e = One("""
            {"exceptions":[{"id":"c","subject":"s","action":"refund","entity_id":"e","status":"held","can_approve_once":false,
              "breaches":[{"outcome":"per_action_exceeded","limit":10000,"unit":"EUR","scale":2,"reason":"over one"},{"outcome":"limit_reached","limit":20000,"unit":"EUR","scale":2,"reason":"over the total"}],
              "parameters":{"amount":15000},"parameter_units":{"amount":{"unit":"EUR","scale":2}},"created_at":"2026-10-19T19:00:00Z"}]}
            """);
        Assert.Equal("Over the Card's total", KiffHeld.Reason(En, e));
    }

    /// <summary>A held call's name: its title, with its action unless the title names the action's last word; planque's four letters never show.</summary>
    [Theory]
    [InlineData("create_refund", "Refund a payment", "Refund a payment")]
    [InlineData("stripe_create_refund", "Write Stripe API data", "Write Stripe API data · stripe create refund")]
    [InlineData("create_refund_repg", "Write Stripe API data", "Write Stripe API data · create refund")]
    [InlineData("list_charges", null, "list charges")]
    public void A_held_call_s_name(string action, string? title, string says) => Assert.Equal(says, KiffHeld.Says(action, title));

    /// <summary>As the iPad's show: every hold but a Card unit's, under its taf by its agent, else under the agent's own name.</summary>
    [Fact]
    public void Each_hold_is_under_its_taf()
    {
        var holds = KiffHeld.Read(JsonDocument.Parse("""
            {"exceptions":[
              {"id":"a","subject":"rae-agent","action":"refund","entity_id":"e1","status":"held","breaches":[],"created_at":"2026-10-19T19:00:00Z"},
              {"id":"b","subject":"stranger","action":"refund","entity_id":"e2","status":"held","breaches":[],"created_at":"2026-10-19T19:00:00Z"},
              {"id":"c","subject":"rae-agent","action":"refund","entity_id":"e3","status":"held","kind":"card_unit","breaches":[],"created_at":"2026-10-19T19:00:00Z"}]}
            """).RootElement)!;
        var calls = KiffHeld.Calls(En, holds, agent => agent == "rae-agent" ? ("Rae", 4) : null);
        // An agent Home doesn't list is "A taf", with no avatar and out of the sidebar, as the iPad's holderName ?? aTaf.
        Assert.Equal([("a", "Rae", 4, true, true), ("b", "A taf", 0, false, false)], calls.Select(c => (c.KiffId!, c.Taf, c.TafColor, c.Listed, c.Avatar)));
    }

    /// <summary>A reason of only characters that draw nothing is none, so the hold stays Refuse only (table B, B2g/B2h).</summary>
    [Fact]
    public void A_reason_that_draws_nothing_is_none()
    {
        Assert.Null(KiffHeld.Shown("\u200B"));
        Assert.Null(KiffHeld.Shown("\u2060\uFEFF \u200E"));
        Assert.Equal("Re\u200Bason", KiffHeld.Shown("Re\u200Bason"));
    }
}
