using System.Text.Json;
using Tafs.Core.Missions;
using Tafs.Core.NeedsYou;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>
/// A held money call's amount is KIFF's own (<c>moves</c>, cloud#736), as Android's HeldMovesTest and the iPhone's
/// HeldMovesTests: drawn in KIFF's words when KIFF read it in a currency, "couldn't read" in its place when it couldn't or
/// when the <c>moves</c> KIFF sent doesn't read (it fails closed), and as before only with no
/// <c>moves</c> or a JSON null, for an older KIFF. Never a figure worked out here over KIFF's.
/// </summary>
[Part("approvals")]
public class HeldMovesTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    const string KiffRead = """{"read":true,"minor":2000,"currency":"EUR","scale":2,"text":"€20.00"}""";

    /// <summary>
    /// A held refund of €9,999.00 by its parameters, with KIFF's <c>moves</c> as given (none when null), over a €40.00 limit for
    /// one call; with <paramref name="unit"/>, the limit's unit is declared, so the reason line could be worked out in money.
    /// </summary>
    static KiffHold Held(string? moves, bool unit = false)
    {
        var extra = moves is null ? "" : $",\"moves\":{moves}";
        var declared = unit ? ",\"unit\":\"EUR\",\"scale\":2" : "";
        var json = $$$"""
            {"id":"ce_7","proposal_id":"p7","subject":"refunds","action":"stripe.refund","entity_id":"call_7","title":"Refund a payment",
              "status":"held","breaches":[{"outcome":"per_action_exceeded","quantity":"amount","limit":4000{{{declared}}}}],
              "parameters":{"amount":999900},"parameter_units":{"amount":{"unit":"EUR","scale":2}},
              "created_at":"2026-12-16T18:00:00Z","expires_at":"2099-12-16T18:10:00Z","accounting_version":1{{{extra}}}}
            """;
        return KiffHeld.Hold(JsonDocument.Parse(json).RootElement) ?? throw new InvalidOperationException("the hold didn't read");
    }

    static HeldCall Call(string? moves) => KiffHeld.ToHeldCall(En, Held(moves), "Refunds", 0);

    static HeldCallLines Card(string? moves) => NeedsYouScreen.Card(En, Call(moves), DateTimeOffset.Parse("2026-12-16T18:01:00Z"));

    [Fact]
    public void A_money_call_KIFF_read_carries_KIFFs_own_text_and_never_one_worked_out_here()
    {
        Assert.Equal(new HeldMoves(true, "€20.00"), Held(KiffRead).Moves);
        var worked = Card(null).Amount;
        Assert.NotNull(worked);
        var card = Card(KiffRead);
        Assert.Equal("€20.00", card.Amount);
        Assert.Null(card.AmountUnread);
        Assert.NotEqual(worked, card.Amount);
        // Narrator says it as Linux's, Android's and the iPhone's screen readers do.
        Assert.Equal("Amount: €20.00", card.AmountSpoken);
    }

    [Fact]
    public void A_money_call_KIFF_couldnt_read_says_so_in_the_amounts_place_and_shows_no_figure()
    {
        Assert.Equal(new HeldMoves(false, null), Held("""{"read":false}""").Moves);
        var card = Card("""{"read":false}""");
        Assert.Null(card.Amount);
        Assert.Equal("KIFF couldn't read the amount.", card.AmountUnread);
    }

    [Theory]
    [InlineData("\"€20\"")]
    [InlineData("""{"read":"true","minor":2000,"currency":"EUR","scale":2,"text":"€20.00"}""")]
    [InlineData("""{"read":true,"minor":2000,"currency":"eur","scale":2,"text":"€20.00"}""")]
    [InlineData("""{"read":true,"minor":-5,"currency":"EUR","scale":2,"text":"€20.00"}""")]
    [InlineData("""{"read":true,"minor":20.5,"currency":"EUR","scale":2,"text":"€20.00"}""")]
    [InlineData("""{"read":true,"minor":2000,"currency":"EUR","scale":2,"text":"  "}""")]
    [InlineData("""{"read":true,"minor":2000,"currency":"EUR","text":"€20.00"}""")]
    [InlineData("""{"read":true,"minor":2000,"currency":"EURO","scale":2,"text":"€20.00"}""")]
    public void Moves_present_that_doesnt_read_is_unread_and_shows_no_figure(string bad)
    {
        // Once KIFF sends moves, the parameters' figure never comes back by way of a shape the app can't read.
        Assert.Equal(new HeldMoves(false, null), Held(bad).Moves);
        var card = Card(bad);
        Assert.Null(card.Amount);
        Assert.Equal("KIFF couldn't read the amount.", card.AmountUnread);
        Assert.DoesNotContain("9,999", card.AmountSpoken);
    }

    [Fact]
    public void Moves_null_is_none_and_the_card_is_as_before()
    {
        Assert.Null(Held("null").Moves);
        var card = Card("null");
        Assert.Equal(Card(null).Amount, card.Amount);
        Assert.Null(card.AmountUnread);
    }

    [Fact]
    public void With_no_moves_the_card_is_as_before()
    {
        var card = Card(null);
        Assert.Null(Held(null).Moves);
        Assert.Contains("9,999", card.Amount);
        Assert.Null(card.AmountUnread);
        Assert.Equal(card.Amount, card.AmountSpoken);
    }

    [Fact]
    public void The_reason_line_and_the_notification_build_no_figure_once_KIFF_sends_its_moves()
    {
        var zone = TimeZoneInfo.Utc;
        // With no moves, a breach whose unit KIFF declares is worded in money from the parameters, as before.
        var before = KiffHeld.Reason(En, Held(null, unit: true));
        Assert.Contains("9,999", before);
        Assert.Contains("40", before);
        Assert.Equal(before, KiffHeld.Reason(En, Held("null", unit: true)));
        // Once KIFF sends moves, read, unread or a shape that doesn't read, neither the reason line nor the notification
        // carries the parameters' figure.
        foreach (var moves in new[] { KiffRead, """{"read":false}""", "\"€20\"" })
        {
            var hold = Held(moves, unit: true);
            Assert.DoesNotContain("9,999", KiffHeld.Reason(En, hold));
            var call = KiffHeld.ToHeldCall(En, hold, "Refunds", 0);
            var toast = HoldToast.Lines(En, call, zone)!;
            Assert.DoesNotContain("9,999", toast.Body);
            Assert.Contains(moves == KiffRead ? "€20.00" : "KIFF couldn't read the amount.", toast.Body);
        }
    }

    [Fact]
    public void KIFFs_text_loses_direction_characters_before_its_drawn()
    {
        var hold = Held("""{"read":true,"minor":2000,"currency":"EUR","scale":2,"text":"\u202e€20.00\u200f"}""");
        Assert.Equal("€20.00", hold.Moves?.Text);
    }

    static BriefDecision Decision(string moves) =>
        Brief.Read(JsonDocument.Parse($$$"""
            {"decisions":[{"id":"hold:ce_7","question":"Refund €20?","answers":[{"words":"Refund","answer":"approve"}],"moves":{{{moves}}},
              "ref":{"kind":"hold","id":"ce_7","taf":"Rae"}}],"words":{"title":"Your brief"}}
            """).RootElement)!.Decisions.Single();

    [Fact]
    public void A_brief_decision_says_KIFFs_amount_and_any_other_decision_none()
    {
        Assert.Equal(("Amount: €20.00", false), Decision(KiffRead).AmountLine(En));
        Assert.Equal(("KIFF couldn't read the amount.", true), Decision("""{"read":false}""").AmountLine(En));
        var bad = Decision("\"€20\"");
        Assert.Equal(("KIFF couldn't read the amount.", true), bad.AmountLine(En));
        Assert.Equal("Refund €20?", bad.Question);
        Assert.Null(Decision("null").AmountLine(En));
    }

    [Fact]
    public void Every_language_has_both_lines()
    {
        foreach (var dir in Directory.GetDirectories(SharedFiles.Strings))
        {
            var w = WordBook.Load(SharedFiles.Strings, Path.GetFileName(dir));
            Assert.Contains("€20.00", w.Get("needs_you.moves", ("amount", "€20.00")));
            Assert.NotEmpty(w.Get("needs_you.moves_unread"));
        }
    }
}
