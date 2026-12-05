using System.Text.Json;
using Tafs.Core.Approvals;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Approvals;

/// <summary>KIFF's drafts as the person reads them before confirming, as the iPad's AgentDraft and DraftCard.</summary>
[Part("approvals")]
public class KiffDraftsTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static AgentDraft? Read(string json) => KiffDrafts.Read(JsonDocument.Parse(json).RootElement);

    static AgentDraft Draft(string cards, string more = "") =>
        Read($$"""{"id": "d_01", "agent_id": "agt_refunds", "status": "draft", "version": "v3", "label": " Refunds assistant ", "cards": [{{cards}}]{{more}}}""")!;

    /// <summary>Every field the iPad reads, in its shape; the claim secret is checked but never kept.</summary>
    [Fact]
    public void A_draft_is_read_whole()
    {
        var d = Draft("""{"grants": [{"action": "stripe__create_refund", "title": "Refund a payment", "per_action_max": [{"quantity": "sum(amount)", "max": 10000, "unit": "EUR", "scale": 2}], "resources": {"parameter": "payment", "values": ["pi_1"]}, "entity_states": ["open"]}], "aggregates": [{"quantity": "count", "limit": 20, "window": "calendar_day"}], "on_exceed": "owner", "revises": "c_1", "unchanged": false, "current": {"grants": [], "lines": ["Old"]}, "new_field": 1}""",
            """, "claim_secret": "secret", "card_ids": ["c_1"], "no_tools": false, "reason": null, "retires": [{"id": "c_0", "current": {"aggregates": []}}], "from_hold": "h_1" """);

        Assert.Equal(("d_01", "agt_refunds", "draft", "v3", "h_1"), (d.Id, d.AgentId, d.Status, d.Version, d.FromHold));
        var card = Assert.Single(d.Cards!);
        Assert.Equal(new DraftCap("sum(amount)", 10000, "EUR", 2), card.Grants![0].PerActionMax![0]);
        Assert.Equal(("c_1", false, true), (card.Revises, card.IsUnchanged, card.AsksPastLimits));
        Assert.Equal(["Old"], card.Current!.KiffLines!);
        Assert.Equal("c_0", d.Retires![0].Id);
        Assert.DoesNotContain("secret", d.ToString());
        Assert.False(d.Signed);
        Assert.True((d with { Status = "claimed" }).Signed);
    }

    /// <summary>As the iPad's synthesized decoder: a required field missing, or one of another shape, fails the draft.</summary>
    [Theory]
    [InlineData("""{"agent_id": "a", "status": "draft", "version": "v"}""")]
    [InlineData("""{"id": "d", "agent_id": "a", "status": "draft", "version": 3}""")]
    [InlineData("""{"id": "d", "agent_id": "a", "status": "draft", "version": "v", "cards": [{"grants": [{"title": "x"}]}]}""")]
    [InlineData("""{"id": "d", "agent_id": "a", "status": "draft", "version": "v", "cards": [{"grants": [{"action": "a", "per_action_max": [{"quantity": "count", "max": 1.5}]}]}]}""")]
    [InlineData("""{"id": "d", "agent_id": "a", "status": "draft", "version": "v", "cards": [{"aggregates": [{"quantity": "count", "limit": 1}]}]}""")]
    [InlineData("""{"id": "d", "agent_id": "a", "status": "draft", "version": "v", "cards": [{"lines": "x"}]}""")]
    [InlineData("""{"id": "d", "agent_id": "a", "status": "draft", "version": "v", "no_tools": "yes"}""")]
    public void A_draft_it_can_t_read_isn_t_shown(string json) => Assert.Null(Read(json));

    /// <summary>
    /// As the iPad's DraftCard.lines: each action by its title, with its cap on each call in KIFF's unit; the totals in KIFF's
    /// window; on a Card that asks past its limits, what asks you; KIFF's own lines win when sent.
    /// </summary>
    [Fact]
    public void A_Card_reads_as_its_lines()
    {
        var asks = Draft("""{"on_exceed": "owner", "grants": [{"action": "stripe__create_refund", "title": "Refund a payment", "per_action_max": [{"quantity": "sum(amount)", "max": 10000, "unit": "EUR", "scale": 2}]}, {"action": "stripe__list_charges"}, {"action": "send", "per_action_max": [{"quantity": "count", "max": 3}]}], "aggregates": [{"quantity": "sum(amount)", "limit": 100000, "window": "calendar_day", "unit": "EUR", "scale": 2}, {"quantity": "count", "limit": 20, "window": "calendar_day"}, {"quantity": "count", "limit": 0, "window": "calendar_day"}, {"quantity": "sum(amount)", "limit": 30000, "window": "calendar_day"}]}""");

        Assert.Equal(["Refund a payment: up to €100 each; more asks you first", "list charges", "send: up to 3 each; more asks you first",
            "€1,000 in total a day, then it asks you", "20 calls a day, then it asks you", "Each call asks you first",
            "30,000 (no currency) in total a day, then it asks you"], asks.CardLines(En)[0]);

        var refuses = Draft("""{"on_exceed": "refuse", "aggregates": [{"quantity": "count", "limit": 1, "window": "calendar_day"}, {"quantity": "count", "limit": 0, "window": "calendar_day"}]}""");
        Assert.Equal(["1 call a day", "0 calls a day"], refuses.CardLines(En)[0]);

        var kiff = Draft("""{"lines": ["KIFF's own line"], "grants": [{"action": "a"}]}""");
        Assert.Equal(["KIFF's own line"], kiff.CardLines(En)[0]);
    }

    /// <summary>
    /// As the iPad's DraftCardsView.shown: the new Cards as one, each Card's lines whole in the draft's order, where the first
    /// of them is; a revised Card as now and after; one re-issued as it is, its terms once; and each Card removed, by its lines now.
    /// </summary>
    [Fact]
    public void A_draft_s_Cards_show_new_ones_together_and_a_change_as_now_and_after()
    {
        var d = Draft("""
            {"lines": ["Read charges"], "revises": "crd_1", "current": {"lines": ["Read charges", "€50 in total a day"]}},
            {"lines": ["Send an email", "20 calls a day"]},
            {"lines": ["Keep notes"], "revises": "crd_2", "unchanged": true, "current": {"lines": ["Keep notes"]}},
            {"lines": ["Post to Slack", "20 calls a day"]}
            """, """, "retires": [{"id": "crd_3", "current": {"lines": ["Refund a payment: up to €100 each"]}}, {"id": "crd_4"}]""");
        var shown = d.Shown(En);
        Assert.Equal(3, shown.Count);
        Assert.Equal(new DraftShown(DraftShownKind.Changes, ["Read charges"], ["Read charges", "€50 in total a day"]), shown[0], Same);
        // The new Cards at the first one's place, each Card's lines whole: the second Card's bare "20 calls a day" is its own
        // limit, never folded into the first's.
        Assert.Equal(new DraftShown(DraftShownKind.New, ["Send an email", "20 calls a day", "Post to Slack", "20 calls a day"], []), shown[1], Same);
        Assert.Equal(new DraftShown(DraftShownKind.Unchanged, ["Keep notes"], []), shown[2], Same);
        Assert.Equal([["Refund a payment: up to €100 each"], []], d.RetiredLines(En));
        // Only a whole Card that reads exactly as one already shown is left out.
        var twice = Draft("""{"lines": ["Send an email", "20 calls a day"]}, {"lines": ["Send an email", "20 calls a day"]}, {"lines": ["Send an email"]}""");
        Assert.Equal(["Send an email", "20 calls a day", "Send an email"], Assert.Single(twice.Shown(En)).Lines);
        // A draft of new Cards only: one "A new Card"; no Cards: nothing.
        Assert.Equal(DraftShownKind.New, Assert.Single(Draft("""{"lines": ["a"]}, {"lines": ["b"]}""").Shown(En)).Kind);
        Assert.Empty(Read("""{"id": "d", "agent_id": "a", "status": "draft", "version": "v"}""")!.Shown(En));
        Assert.Empty(Read("""{"id": "d", "agent_id": "a", "status": "draft", "version": "v"}""")!.RetiredLines(En));
    }

    static readonly DraftShownComparer Same = new();

    sealed class DraftShownComparer : IEqualityComparer<DraftShown>
    {
        public bool Equals(DraftShown? x, DraftShown? y) =>
            x is not null && y is not null && x.Kind == y.Kind && x.Lines.SequenceEqual(y.Lines) && x.Now.SequenceEqual(y.Now);
        public int GetHashCode(DraftShown d) => d.Kind.GetHashCode();
    }

    /// <summary>Two grants that read alike, on one Card or two, each add their action in words; one alone stays as it is.</summary>
    [Fact]
    public void Grants_that_read_alike_add_their_action()
    {
        var d = Draft("""{"grants": [{"action": "stripe__create_refund_repg", "title": "Write Stripe API data"}, {"action": "stripe__list"}]}, {"grants": [{"action": "stripe__update_customer", "title": "write stripe api data"}]}""");

        Assert.Equal([["Write Stripe API data · create refund repg", "list"], ["write stripe api data · update customer"]], d.CardLines(En));
    }

    /// <summary>
    /// A scale past 18 would overflow the figure: a draft with one, on a cap or a total, isn't shown, never a crash; up to 18
    /// is written. The Card tab's amounts, made the same way, read "–".
    /// </summary>
    [Theory]
    [InlineData(19)]
    [InlineData(29)]
    [InlineData(64)]
    public void A_scale_past_18_is_never_written(int scale)
    {
        string Cap(int s) => $$"""{"grants": [{"action": "a", "per_action_max": [{"quantity": "sum(amount)", "max": 5, "unit": "EUR", "scale": {{s}}}]}]}""";
        string Total(int s) => $$"""{"aggregates": [{"quantity": "sum(amount)", "limit": 5, "window": "calendar_day", "unit": "EUR", "scale": {{s}}}]}""";
        Assert.Null(Read($$"""{"id": "d", "agent_id": "a", "status": "draft", "version": "v", "cards": [{{Cap(scale)}}]}"""));
        Assert.Null(Read($$"""{"id": "d", "agent_id": "a", "status": "draft", "version": "v", "cards": [{{Total(scale)}}]}"""));
        Assert.Equal(["a: up to €0.000000000000000005 each"], Draft(Cap(18)).CardLines(En)[0]);
        Assert.Equal("–", new Tafs.Core.Taf.KiffAmount(5, "EUR", scale).Figure(En));
    }

    /// <summary>As the iPad's cardTitle: the name it was submitted with, never its agent id.</summary>
    [Fact]
    public void The_Card_is_named_after_its_taf()
    {
        Assert.Equal("Refunds assistant's Card", Draft("").CardTitle(En));
        Assert.Equal("The taf's Card", (Draft("") with { Label = "  " }).CardTitle(En));
        Assert.Equal("/v1/me/agent-drafts/d%2F1", KiffDrafts.Path("d/1"));
    }

    /// <summary>
    /// As the iPad's <c>cardsUnworded</c> and Android's <c>opensUnworded</c>: a Card that opens a category, is scoped to named
    /// values or carries a purchase rule, sent without KIFF's lines, is refused before anything is drawn or signed. Windows' own
    /// lines can't word an opening, so it would read as a Card that opens nothing.
    /// </summary>
    [Fact]
    public void A_card_KIFF_sent_no_words_for_its_opening_is_refused()
    {
        static (AgentDraft? Draft, string? Why) ReadAs(string json) => KiffDrafts.Read(En, CloudRead.Of(JsonDocument.Parse(json).RootElement));
        static string D(string cards, string status = "draft", string more = "") =>
            $$"""{"id": "d", "agent_id": "a", "status": "{{status}}", "version": "v", "cards": [{{cards}}]{{more}}}""";
        const string opens = """{"action": "SEND", "opens": [{"class": "irreversible"}]}""";
        var missing = En.Get("approval.card_words_missing");

        // Opens, a scope to named values, or a purchase rule, with no lines (or only blank or direction-only lines): refused.
        foreach (var json in new[]
        {
            D($$"""{"grants": [{{opens}}]}"""),
            D($$"""{"grants": [{{opens}}], "lines": ["  ", "\u200E"]}"""),
            D("""{"grants": [{"action": "SEND", "resources": {"parameter": "to", "values": ["ana@shop.example"]}}]}"""),
            D("""{"grants": [{"action": "BUY", "purchase": {"max": 5000}}]}"""),
            // The terms in force it revises, and a Card it retires, count too.
            D($$$"""{"grants": [{"action": "READ"}], "lines": ["Read"], "current": {"grants": [{{{opens}}}]}}"""),
            D("""{"grants": [{"action": "READ"}], "lines": ["Read"]}""", more: $$$""", "retires": [{"id": "c_9", "current": {"grants": [{{{opens}}}]}}]"""),
        })
        {
            var read = ReadAs(json);
            Assert.Null(read.Draft);
            Assert.Equal(missing, read.Why);
        }

        // With KIFF's lines it reads, and they're what's drawn.
        var worded = ReadAs(D($$"""{"grants": [{{opens}}], "lines": ["Send email", "May do what can't be undone"]}"""));
        Assert.Null(worded.Why);
        Assert.Equal(["Send email", "May do what can't be undone"], worded.Draft!.CardLines(En)[0]);
        // A plain Card needs none of KIFF's lines; a draft signed already is never refused after the fact; a null purchase is none.
        Assert.NotNull(ReadAs(D("""{"grants": [{"action": "READ"}]}""")).Draft);
        Assert.NotNull(ReadAs(D($$"""{"grants": [{{opens}}]}""", status: "confirmed")).Draft);
        Assert.NotNull(ReadAs(D("""{"grants": [{"action": "READ", "purchase": null}]}""")).Draft);
    }

    /// <summary>As the iPad's <c>setupDraftErrors</c>: a draft that isn't read says why, KIFF's reason or that it answered otherwise.</summary>
    [Fact]
    public void A_draft_not_read_says_why()
    {
        var read = KiffDrafts.Read(En, CloudRead.Of(JsonDocument.Parse("""{"id": "d", "agent_id": "a", "status": "draft", "version": "v"}""").RootElement));
        Assert.Equal("d", read.Draft?.Id);
        Assert.Null(read.Why);

        var refused = KiffDrafts.Read(En, CloudRead.Refused(En, 404, """{"error": "No such draft"}"""));
        Assert.Null(refused.Draft);
        Assert.Equal("No such draft", refused.Why);
        Assert.Equal(CloudRead.Unreached(En).Why, KiffDrafts.Read(En, CloudRead.Unreached(En)).Why);

        var unread = KiffDrafts.Read(En, CloudRead.Of(JsonDocument.Parse("""{"id": "d"}""").RootElement));
        Assert.Null(unread.Draft);
        Assert.Equal("KIFF didn't answer as expected. Try again.", unread.Why);
        Assert.Equal("KIFF's draft of this Card couldn't be read. No such draft", En.Get("coach.card_draft_not_read", ("why", refused.Why!)));
    }
}
