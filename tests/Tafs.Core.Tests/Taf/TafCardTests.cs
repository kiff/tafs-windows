using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Taf;

[Part("record")]
public class TafCardTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");
    static readonly CardWindow Day = CardWindow.Of(En, "calendar_day");

    public static IEnumerable<object[]> Shipped() => WordBook.Shipped(SharedFiles.Strings).Select(l => new object[] { l });

    static readonly CardRule Refunds = new("refund", "Refunds", Day, KiffAmount.Euros(150), KiffAmount.Euros(2_000));

    /// <summary>The face, with what's left as KIFF serves it (<c>remaining</c>), beside a use it read.</summary>
    static string Hero(KiffAmount limit, KiffAmount? used, KiffAmount? remaining = null)
    {
        var (figure, words) = new TafCard("c", "Refunds", [Refunds], new CardTotal(limit, used, Day) { Remaining = remaining }).Hero(En)!.Value;
        return $"{figure} {words}";
    }

    [Fact]
    public void Its_figure_is_what_s_left_of_KIFF_s_total()
    {
        Assert.Equal("€1,520 left today of €2,000", Hero(KiffAmount.Euros(2_000), KiffAmount.Euros(480), KiffAmount.Euros(1_520)));
        Assert.Equal("€0 left today of €100", Hero(KiffAmount.Euros(100), KiffAmount.Euros(140), KiffAmount.Euros(0)));
        Assert.Equal("€12.50 left today of €20", Hero(new(2000, "EUR", 2), new(750, "EUR", 2), new(1250, "EUR", 2)));
        Assert.Equal("1,500 credits left today of 2,000 credits", Hero(new(2_000, "credits", 0), new(500, "credits", 0), new(1_500, "credits", 0)));
        // KIFF's figure, never the limit minus the use worked out here: it is what the Card lets through now.
        Assert.Equal("€300 left today of €2,000", Hero(KiffAmount.Euros(2_000), KiffAmount.Euros(480), KiffAmount.Euros(300)));
    }

    /// <summary>What's left is KIFF's (<c>remaining</c>): with none served, the limit alone, its use unavailable, never a figure worked out here.</summary>
    [Fact]
    public void With_no_remaining_served_it_shows_the_limit_alone()
    {
        Assert.Equal("€2,000 a day · use unavailable", Hero(KiffAmount.Euros(2_000), KiffAmount.Euros(480)));
        Assert.Equal("€2,000 a day · use unavailable", Hero(KiffAmount.Euros(2_000), KiffAmount.Euros(480), new(1_520, "USD", 2)));
        Assert.Equal("200 calls a day · use unavailable", new TafCard("r", "Reads", [], Calls: new CallsTotal(200, 20, Day)).Hero(En) is var (f, w2) ? $"{f} {w2}" : "");
    }

    /// <summary>The iPad's TafCard.hero: no left figure unless the use is known in the limit's own unit and scale.</summary>
    [Fact]
    public void With_its_use_unknown_or_in_another_unit_it_shows_the_limit_alone()
    {
        Assert.Equal("€2,000 a day · use unavailable", Hero(KiffAmount.Euros(2_000), null));
        Assert.Equal("€2,000 a day · use unavailable", Hero(KiffAmount.Euros(2_000), new(4000, "USD", 2)));
        Assert.Equal("€2,000 a day · use unavailable", Hero(KiffAmount.Euros(2_000), new(40, "EUR", 0)));
    }

    [Fact]
    public void A_bare_number_stands_bare_and_says_so_once()
    {
        Assert.Equal("29,000 left today of 30,000 · no currency", Hero(new(30_000, null, 2), new(1_000, "", 0), new(29_000, null, 2)));
        Assert.Equal("30,000 a day · use unavailable · no currency", Hero(new(30_000, null, 0), null));
        Assert.Equal("30,000 (no currency)", new KiffAmount(30_000, null, 2).Formatted(En));
    }

    [Fact]
    public void Its_calls_show_when_it_has_no_money_total()
    {
        var reads = new TafCard("r", "Read Stripe", [], Calls: new CallsTotal(200, 20, Day) { Remaining = 180 });
        Assert.Equal(("180", "calls left today of 200"), reads.Hero(En));
        Assert.Equal(("1", "call left today of 200"), (reads with { Calls = new CallsTotal(200, 199, Day) { Remaining = 1 } }).Hero(En));
        Assert.Equal(("200", "calls a day · use unavailable"), (reads with { Calls = new CallsTotal(200, null, Day) }).Hero(En));
        Assert.Null(new TafCard("n", "Nothing", []).Hero(En));
    }

    [Fact]
    public void A_rule_s_limits_read_as_KIFF_s_Cards_say_them()
    {
        Assert.Equal("up to €150 each; more asks you first · €2,000 in total a day, then it asks you", Refunds.Summary(En));
        Assert.Equal("Outside: held for you", Refunds.OutsideWords(En));
        Assert.Equal("≤ €150 each · €2,000 a day", (Refunds with { Outside = Outside.Refuse }).Summary(En));
        Assert.Equal("Outside: refused", (Refunds with { Outside = Outside.Refuse }).OutsideWords(En));
        Assert.Equal("never", (Refunds with { Never = true }).Summary(En));
        Assert.Equal("always asks you", (Refunds with { AlwaysAsk = true }).Summary(En));
        var calls = new CardRule("list_charges", "List charges", Day, CountPerWindow: 200);
        Assert.Equal("200 calls a day, then it asks you", calls.Summary(En));
        Assert.Equal("Each call asks you first", (calls with { CountPerWindow = 0 }).Summary(En));
        Assert.Equal("200 calls a day", (calls with { Outside = Outside.Refuse }).Summary(En));
        Assert.Equal("10 (no currency) in total a day", new CardRule("x", "X", Day, PerWindow: new(10, null, 0), Outside: Outside.Refuse).Summary(En));
    }

    [Fact]
    public void Its_facts_are_its_main_rule_and_its_tools_or_without_a_figure_its_rules()
    {
        var credits = Refunds with { Action = "credit", Label = "Credits", PerAction = KiffAmount.Euros(100) };
        var card = new TafCard("c", "Refunds · Stripe", [Refunds, credits], new CardTotal(KiffAmount.Euros(2_000), KiffAmount.Euros(480), Day) { Remaining = KiffAmount.Euros(1_520) });
        Assert.Equal(new[] { "up to €150 each; more asks you first", "2 tools" }, card.Facts(En));

        var noFigure = card with { Total = null, Rules = [Refunds, credits, Refunds with { Label = "Payouts" }] };
        Assert.Equal(new[] { "refunds up to €150 each; more asks you first · €2,000 in total a day, then it asks you",
            "credits up to €100 each; more asks you first · €2,000 in total a day, then it asks you", "1 more" }, noFigure.Facts(En));
    }

    [Fact]
    public void Its_bar_names_it_with_its_environment_and_the_taf_s_other_Cards()
    {
        var card = new TafCard("c", "Refunds · Stripe test", [Refunds], new CardTotal(KiffAmount.Euros(2_000), KiffAmount.Euros(480), Day) { Remaining = KiffAmount.Euros(1_520) },
            Environment: "test", Live: false);
        Assert.Equal("TEST", card.EnvironmentLabel);
        Assert.Equal(new CardBarLine("€1,520 left today of €2,000", "Refunds · Stripe test · Test · 3 Cards"), card.Bar(En, 3));
        Assert.Null((card with { Live = true }).EnvironmentLabel);
        Assert.Equal(new CardBarLine("Nothing", "Nothing"), new TafCard("n", "Nothing", []).Bar(En, 1));
    }

    static readonly DateTimeOffset Now = new(2026, 11, 15, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// tafs cloud's limit and a rule's per_window include the extra room. The Card's own limit and the room are shown
    /// apart, never summed ("€1,550 left today of €2,030" would be wrong).
    /// </summary>
    [Fact]
    public void Extra_room_is_shown_apart_from_the_Card_s_own_limit()
    {
        var total = new CardTotal(KiffAmount.Euros(2_030), KiffAmount.Euros(480), Day, Extra: KiffAmount.Euros(30), Base: KiffAmount.Euros(2_000)) { Remaining = KiffAmount.Euros(1_550) };
        var card = new TafCard("c", "Refunds", [Refunds], total);
        Assert.Equal(("€1,550", "left today of €2,000 + €30 extra room"), card.Hero(En, TimeZoneInfo.Utc, Now));
        Assert.Equal(("€1,550", "left today of €2,000 + €30 extra room until 23:59"),
            (card with { Total = total with { RoomEnds = new DateTimeOffset(2026, 11, 15, 23, 59, 0, TimeSpan.Zero) } }).Hero(En, TimeZoneInfo.Utc, Now));

        var rule = Refunds with { PerWindow = KiffAmount.Euros(2_030), ExtraRoom = KiffAmount.Euros(30), BaseLimit = KiffAmount.Euros(2_000) };
        Assert.Equal("up to €150 each; more asks you first · €2,000 in total a day, then it asks you · +€30 extra room today",
            rule.Summary(En, TimeZoneInfo.Utc, Now));
        Assert.Equal("+€30 extra room until 16 Nov 2026, 00:00",
            (rule with { RoomEnds = new DateTimeOffset(2026, 11, 16, 0, 0, 0, TimeSpan.Zero) }).RoomWords(En, TimeZoneInfo.Utc, Now));
        Assert.Equal("≤ €150 each · €2,000 a day · +€30 extra room today", (rule with { Outside = Outside.Refuse }).Summary(En, TimeZoneInfo.Utc, Now));
        Assert.Equal(KiffAmount.Euros(2_030), (rule with { ExtraRoom = null }).OwnTotal);
        Assert.Null((rule with { BaseLimit = null }).RoomWords(En));
    }

    /// <summary>Room without KIFF's own limit: the total has it folded in, so neither the figure nor the rule shows a total.</summary>
    [Fact]
    public void Room_without_the_Card_s_own_limit_never_shows_a_summed_total()
    {
        var rule = Refunds with { PerWindow = KiffAmount.Euros(2_030), ExtraRoom = KiffAmount.Euros(30) };
        Assert.Null(rule.OwnTotal);
        Assert.Equal("up to €150 each; more asks you first", rule.Summary(En));
        var total = new CardTotal(KiffAmount.Euros(2_030), KiffAmount.Euros(480), Day, Extra: KiffAmount.Euros(30)) { Remaining = KiffAmount.Euros(1_550) };
        Assert.Null(new TafCard("c", "Refunds", [rule], total).Hero(En));
        Assert.Equal(("180", "calls left today of 200"),
            new TafCard("c", "Refunds", [rule], total, new CallsTotal(200, 20, Day) { Remaining = 180 }).Hero(En));
    }

    [Theory]
    [InlineData("en", "EUR", "€2,000")]
    [InlineData("en", "USD", "$2,000")]
    [InlineData("fr", "EUR", "2 000 €")]
    [InlineData("de", "EUR", "2.000 €")]
    public void A_currency_s_symbol_is_the_app_language_s(string language, string code, string shown) =>
        Assert.Equal(shown, new KiffAmount(200_000, code, 2).Figure(WordBook.Load(SharedFiles.Strings, language)).Replace(' ', ' ').Replace(' ', ' '));

    /// <summary>
    /// .NET writes French's currency pattern ("n $") with a plain space (U+0020) before "€", only the thousands with U+202F,
    /// so "2 000 €" broke before "€" in a narrow column. The space before the symbol is U+00A0.
    /// </summary>
    [Fact]
    public void A_currency_s_symbol_never_wraps_away_from_its_number()
    {
        var figure = new KiffAmount(200_000, "EUR", 2).Figure(WordBook.Load(SharedFiles.Strings, "fr"));
        Assert.Equal('\u00A0', figure[figure.IndexOf('€') - 1]);
        Assert.DoesNotContain(" ", figure);
    }

    [Fact]
    public void A_currency_its_language_has_no_region_for_reads_as_its_code() =>
        Assert.DoesNotContain("$", new KiffAmount(200_000, "USD", 2).Figure(WordBook.Load(SharedFiles.Strings, "fr")));

    [Fact]
    public void A_count_is_written_plain_as_on_the_iPad() =>
        Assert.Equal(("1000", "calls left today of 1000"), new TafCard("r", "Reads", [], Calls: new CallsTotal(1000, 0, Day) { Remaining = 1000 }).Hero(En));

    /// <summary>The iPad's TafCardFace.spoken: figure first, then name, facts, issuer, and its end as it is.</summary>
    [Fact]
    public void Narrator_reads_a_Card_figure_first_and_its_end_as_it_is()
    {
        var card = TafScreen.SampleCards(En)[0];
        Assert.Equal("28 calls left today of 40. Support replies · Zendesk. 3 tools. Issued by You. No end date.",
            card.Spoken(En, "You", revoked: false));
        var ends = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
        Assert.EndsWith("Until 31 Dec 2026.", (card with { Expires = ends }).Spoken(En, "You", false));
        Assert.EndsWith("Ended 31 Dec 2026.", (card with { Expires = ends, Active = false }).Spoken(En, "You", false));
        Assert.EndsWith("Ended.", (card with { Active = false }).Spoken(En, "You", false));
        Assert.EndsWith("Revoked.", (card with { Expires = ends }).Spoken(En, "You", revoked: true));
        Assert.Equal("Refunds · Stripe test, TEST. No actions yet. Issued by You. No end date.",
            new TafCard("t", "Refunds · Stripe test", [], Environment: "test", Live: false).Spoken(En, "You", false));
    }

    [Fact]
    public void A_window_it_knows_is_in_the_app_s_words_and_one_it_doesnt_in_tafs_cloud_s()
    {
        Assert.Equal(new CardWindow("fortnight", "fortnight", "fortnight"), CardWindow.Of(En, "fortnight"));
        Assert.Equal("this sprint", CardWindow.Of(En, "sprint", now: "this sprint").Current);
        Assert.Equal("in any hour", CardWindow.Of(En, "rolling_1h").SumLabel(En));
        // tafs cloud has no Arabic, so it sends English: KIFF's own windows stay in the person's language.
        var ar = WordBook.Load(SharedFiles.Strings, "ar");
        var day = CardWindow.Of(ar, "calendar_day", each: "a day", now: "today");
        Assert.Equal(ar.Get("card.window.today"), day.Current);
        Assert.Equal(ar.Get("card.window.a_day"), day.Label);
        Assert.DoesNotContain("today", day.Current);
    }

    /// <summary>The reference set's taf-card.png: Support replies' one live Card, named for its helpdesk, its replies counted.</summary>
    [Fact]
    public void The_sample_s_Cards_are_the_reference_s()
    {
        var card = Assert.Single(TafScreen.SampleCards(En));
        Assert.Equal("Support replies · Zendesk", card.Title);
        Assert.Equal(("28", "calls left today of 40"), card.Hero(En));
        Assert.Equal(new[] { "3 tools" }, card.Facts(En));
        Assert.Equal(new[] { "reply_ticket", "promise", "share_customer_data" }, card.Rules.Select(r => r.Action));
        Assert.True(card.Live);
        Assert.All(card.Rules, r => Assert.True(r.PerAction is null && r.PerWindow is null, r.Action));
    }

    [Theory]
    [MemberData(nameof(Shipped))]
    public void The_sample_s_Card_reads_in_every_shipped_language(string language)
    {
        var w = WordBook.Load(SharedFiles.Strings, language);
        var card = TafScreen.SampleOwnCard(w);
        Assert.All(card.Rules, r => Assert.DoesNotContain("{", r.Summary(w)));
        Assert.All(TafScreen.SampleCards(w), c => Assert.DoesNotContain("{", string.Join(" ", c.Facts(w)) + c.Hero(w)));
        Assert.DoesNotContain("{", card.Bar(w, 3).Hero + card.Bar(w, 3).Under);
        Assert.All(card.Facts(w), f => Assert.DoesNotContain("{", f));
    }

    [Fact]
    public void Pending_use_shows_only_on_a_live_active_Card_and_unit_words_say_why_there_is_no_currency()
    {
        var total = new CardTotal(KiffAmount.Euros(2_000), KiffAmount.Euros(480), Day, Pending: " €30 pending from a refused call ",
            UnitWords: " Its currency comes from Stripe, which isn't connected. ") { Remaining = KiffAmount.Euros(1_520) };
        var calls = new CallsTotal(20, 4, Day, Pending: "1 call pending") { Remaining = 16 };
        var card = new TafCard("c", "Refunds", [Refunds], total, calls);
        Assert.Equal(["€30 pending from a refused call", "1 call pending"], card.PendingLines);
        Assert.Equal("Its currency comes from Stripe, which isn't connected.", card.UnitWords);
        // A test Card's or an ended one's totals aren't what the taf may do: no pending lines.
        Assert.Empty((card with { Live = false }).PendingLines);
        Assert.Empty((card with { Active = false }).PendingLines);
        // Nothing pending, no unit words: none drawn.
        var plain = new TafCard("c", "Refunds", [Refunds], new CardTotal(KiffAmount.Euros(2_000), null, Day, Pending: "  "));
        Assert.Empty(plain.PendingLines);
        Assert.Null(plain.UnitWords);
    }
}
