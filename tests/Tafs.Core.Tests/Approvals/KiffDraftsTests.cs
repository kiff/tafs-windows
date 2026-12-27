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
    /// A Card reads as KIFF's own lines, in the reader's language: this PC words none of a Card's terms itself, so a Card with
    /// terms and no lines has none to draw (and <see cref="KiffDrafts.Read(Tafs.Core.Words.WordBook, CloudRead)"/> refuses it).
    /// </summary>
    [Fact]
    public void A_Card_reads_as_KIFF_s_lines_only()
    {
        var kiff = Draft("""{"lines": ["KIFF's own line"], "on_exceed": "owner", "grants": [{"action": "a", "per_action_max": [{"quantity": "count", "max": 3}]}], "aggregates": [{"quantity": "count", "limit": 20, "window": "calendar_day"}]}""");
        Assert.Equal(["KIFF's own line"], kiff.CardLines[0]);
        var bare = Draft("""{"on_exceed": "owner", "grants": [{"action": "stripe__create_refund", "title": "Refund a payment"}], "aggregates": [{"quantity": "count", "limit": 20, "window": "calendar_day"}]}""");
        Assert.Empty(bare.CardLines[0]);
        Assert.True(bare.Unworded);
        // Lines that draw nothing are no words (table B, B2g/B2h): a zero width alone, or only hidden characters, spaces and a
        // direction mark. One inside real words still words the Card.
        Assert.True(Draft("""{"lines": ["\u200B"], "grants": [{"action": "stripe__create_refund", "title": "Refund a payment"}]}""").Unworded);
        Assert.True(Draft("""{"lines": ["\u2060\uFEFF \u00AD\u200E"], "grants": [{"action": "stripe__create_refund", "title": "Refund a payment"}]}""").Unworded);
        Assert.False(Draft("""{"lines": ["Refunds a pay\u200Bment"], "grants": [{"action": "stripe__create_refund", "title": "Refund a payment"}]}""").Unworded);
        // A tag code point that's unassigned (U+E0002: not Format) still draws nothing.
        Assert.True(Draft("""{"lines": ["\uDB40\uDC02"], "grants": [{"action": "stripe__create_refund", "title": "Refund a payment"}]}""").Unworded);
    }

    /// <summary>
    /// As the iPad's DraftCardsView.shown: the new Cards as one, each Card's lines whole in the draft's order, where the first
    /// of them is; a revised Card as now and after; one re-issued as it is, its terms once.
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
        var shown = d.Shown();
        Assert.Equal(3, shown.Count);
        Assert.Equal(new DraftShown(DraftShownKind.Changes, ["Read charges"], ["Read charges", "€50 in total a day"]), shown[0], Same);
        // The new Cards at the first one's place, each Card's lines whole: the second Card's bare "20 calls a day" is its own
        // limit, never folded into the first's.
        Assert.Equal(new DraftShown(DraftShownKind.New, ["Send an email", "20 calls a day", "Post to Slack", "20 calls a day"], []), shown[1], Same);
        Assert.Equal(new DraftShown(DraftShownKind.Unchanged, ["Keep notes"], []), shown[2], Same);
        // Only a whole Card that reads exactly as one already shown is left out.
        var twice = Draft("""{"lines": ["Send an email", "20 calls a day"]}, {"lines": ["Send an email", "20 calls a day"]}, {"lines": ["Send an email"]}""");
        Assert.Equal(["Send an email", "20 calls a day", "Send an email"], Assert.Single(twice.Shown()).Lines);
        // A draft of new Cards only: one "A new Card"; no Cards: nothing.
        Assert.Equal(DraftShownKind.New, Assert.Single(Draft("""{"lines": ["a"]}, {"lines": ["b"]}""").Shown()).Kind);
        Assert.Empty(Read("""{"id": "d", "agent_id": "a", "status": "draft", "version": "v"}""")!.Shown());
    }

    /// <summary>
    /// A change that takes something away, as KIFF's own code answers for it (tests/fixtures/version-sheet, written by KIFF's test of these
    /// lines): only its lines by category say what goes, and that a limit is gone is no "can't". They're what the version's sheet draws,
    /// whole and in KIFF's groups; its Cards' own lines stand there only where KIFF gave none.
    /// </summary>
    [Fact]
    public void A_version_s_sheet_says_what_the_change_takes_away_and_what_stays()
    {
        static MayDoShown Sheet(string name) => KiffDrafts.Read(JsonDocument.Parse(
            File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "tests", "fixtures", "version-sheet", $"kiff-{name}.json"))).RootElement)!.OnSheet(En)!;
        static IEnumerable<(MayDoGroup, string)> Said(MayDoShown sheet) => sheet.Groups.SelectMany(g => g.Lines.Select(l => (g.Group, l.Words)));

        // The limit goes and the tool stays: KIFF sends no Card for it, and the one it retires reads as if the refund itself went.
        Assert.Equal([(MayDoGroup.GoesAhead, "No longer: refund charge: up to €80 each; more asks you first")], Said(Sheet("a-figure-for-each-goes")));
        Assert.Contains((MayDoGroup.Cant, "No longer: read charge"), Said(Sheet("a-tool-with-a-limit-the-look-dropped")));
        var kept = Sheet("a-tool-with-a-limit-the-look-kept");
        Assert.Contains((MayDoGroup.GoesAhead, "Stripe: as before"), Said(kept));
        Assert.Contains("If it can't tell what a step would do, it doesn't do it.", kept.Details);
        // The one approval is said over a job's Approve in Coach's chat, and not on a version's sheet.
        Assert.Null(kept.OneApproval);
        Assert.Null(Draft("""{"lines": ["Read charges"]}""").OnSheet(En));
        // Every sheet a version is signed on draws the one thing: tried, installed, and installed after a try.
        var app = Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App");
        Assert.Contains("if (draft.OnSheet(w) is { } mayDo)", File.ReadAllText(Path.Combine(app, "TafPage.DraftCards.cs")));
        Assert.Equal(2, File.ReadAllText(Path.Combine(app, "TafPage.Trial.cs")).Split("body.Children.Add(DraftCards(").Length - 1);
        Assert.Single(File.ReadAllText(Path.Combine(app, "TafPage.Install.cs")).Split("body.Children.Add(DraftCards(").Skip(1));
    }

    /// <summary>
    /// The same answer of KIFF's with its line in a group this version doesn't know, as a newer KIFF may send: nothing would say what goes, so
    /// there's no draft to say yes to on any sheet, and where to answer it is said. The same for one with nothing to draw at all. Signed
    /// already, it still reads; and new Cards alone, with no lines by category, are still said by their own.
    /// </summary>
    [Fact]
    public void A_sheet_that_would_not_say_what_changes_takes_no_yes()
    {
        const string elsewhere = "This needs a newer tafs. Open it on another device, or update the app.";
        var served = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "tests", "fixtures", "version-sheet", "kiff-a-figure-for-each-goes.json"));
        string With(string json, string from, string to)
        {
            var changed = json.Replace(from, to);
            Assert.NotEqual(json, changed);
            return changed;
        }
        static CloudRead Answer(string json) => CloudRead.Of(JsonDocument.Parse(json).RootElement);

        Assert.NotNull(KiffDrafts.ReadVersions(En, Answer(served)).Draft);
        var newer = With(served, "\"group\": \"goes_ahead\"", "\"group\": \"a_newer_group\"");
        Assert.Equal((null, elsewhere), KiffDrafts.ReadVersions(En, Answer(newer)));
        // Coach's card reads a draft the same way: a Card that goes is said there too, or it takes no yes.
        Assert.Equal((null, elsewhere), KiffDrafts.Read(En, Answer(newer)));
        Assert.NotNull(KiffDrafts.ReadVersions(En, Answer(With(newer, "\"status\": \"draft\"", "\"status\": \"confirmed\""))).Draft);

        const string head = "\"id\": \"d_01\", \"agent_id\": \"agt_refunds\", \"status\": \"draft\", \"version\": \"v3\"";
        Assert.Equal((null, elsewhere), KiffDrafts.ReadVersions(En, Answer($"{{{head}, \"cards\": []}}")));
        Assert.Equal((null, elsewhere), KiffDrafts.ReadVersions(En, Answer($"{{{head}, \"cards\": [{{\"id\": \"c_1\"}}]}}")));
        Assert.NotNull(KiffDrafts.ReadVersions(En, Answer($"{{{head}, \"cards\": [{{\"lines\": [\"Read charges\"]}}]}}")).Draft);
        // Every sheet a version is signed on is drawn from that read, and its button needs the draft.
        var src = Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.Core", "Taf");
        Assert.DoesNotContain("(draft, why) = KiffDrafts.Read(", File.ReadAllText(Path.Combine(src, "TafTrials.cs")));
        Assert.DoesNotContain("KiffDrafts.Read(", File.ReadAllText(Path.Combine(src, "TafSwitch.cs")));
    }

    static readonly DraftShownComparer Same = new();

    sealed class DraftShownComparer : IEqualityComparer<DraftShown>
    {
        public bool Equals(DraftShown? x, DraftShown? y) =>
            x is not null && y is not null && x.Kind == y.Kind && x.Lines.SequenceEqual(y.Lines) && x.Now.SequenceEqual(y.Now);
        public int GetHashCode(DraftShown d) => d.Kind.GetHashCode();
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
        Assert.NotNull(Read($$"""{"id": "d", "agent_id": "a", "status": "draft", "version": "v", "cards": [{{Cap(18)}}]}"""));
        Assert.Equal("–", new Tafs.Core.Taf.KiffAmount(5, "EUR", scale).Figure(En));
    }

    /// <summary>A job is in what's signed, so it stands over the lines as KIFF quotes it; one that isn't on the screen is a Card with words missing.</summary>
    [Theory]
    [InlineData("follow up on late deliveries")]
    [InlineData("répondre aux demandes de l’équipe")]
    [InlineData("پیگیری سفارش\u200Cها")]
    public void A_job_thats_signed_is_shown_as_KIFF_quotes_it(string job)
    {
        const string Lines = """{"lines": ["Reads your mail"], "grants": [{"action": "mail__read"}]}""";
        var title = $"Rae's Card: “{job}”";
        AgentDraft With(string? j, string? t) => Draft(Lines) with { Label = "Rae", Job = j, ServedTitle = t };
        Assert.Equal((title, true), With(job, title).Heading(En));
        Assert.False(With(job, title).Unworded);
        // Named alone, as before, where the draft says no job.
        Assert.Equal(("Rae's Card", false), With(null, "Rae's Card").Heading(En));
        Assert.False(With(null, null).Unworded);
        foreach (var bad in new[] { null, "", "Rae's Card", $"Rae's Card: “{job[..^1]}”", $"Rae's \u202ECard: “{job}”", $"Rae's\nCard: “{job}”" })
        {
            Assert.True(With(job, bad).Unworded, bad);
            Assert.Equal(("Rae's Card", false), With(job, bad).Heading(En));
        }
        Assert.True(With("\u200B", "Rae's Card: “\u200B”").Unworded);
    }

    /// <summary>Read from KIFF's own fields, and a draft whose job or title isn't words is no draft.</summary>
    [Fact]
    public void A_drafts_job_is_read_beside_its_title()
    {
        string Json(string more) => $$"""{"id": "d", "agent_id": "a", "status": "draft", "version": "v", "label": "Rae"{{more}}}""";
        var read = Read(Json(""", "job": "watch late deliveries", "card_title": "Rae's Card: “watch late deliveries”" """))!;
        Assert.Equal(("watch late deliveries", "Rae's Card: “watch late deliveries”"), (read.Job, read.ServedTitle));
        Assert.Null(Read(Json(""))!.Job);
        Assert.Null(Read(Json(""", "job": "" """))!.Job);
        Assert.Null(Read(Json(""", "job": 3""")));
        Assert.Null(Read(Json(""", "card_title": []""")));
    }

    /// <summary>Every sheet that signs a draft draws its heading, and the one that doesn't signs none with a job.</summary>
    [Fact]
    public void No_sheet_signs_a_job_it_doesnt_show()
    {
        string Source(string f) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", f)).ReplaceLineEndings("\n");
        var coach = Source("Tafs.App/CoachPanel.xaml.cs");
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(coach, @"card\.Children\.Add\(CardHeading\(draft\)\)"));
        Assert.Contains("draft.Heading(App.Words)", coach);
        Assert.Contains("draft.Heading(w) is { Quoted: true } said", Source("Tafs.App/TafPage.DraftCards.cs"));
        // Installed after a try, it's the same drawing, its heading with it, and never the lines alone.
        Assert.Contains("body.Children.Add(DraftCards(draft, w));", Source("Tafs.App/TafPage.Trial.cs"));
        Assert.DoesNotContain("draft.CardLines", Source("Tafs.App/TafPage.Trial.cs"));
        Assert.Contains("if (draft.Job is not null) return false;", Source("Tafs.Core/NeedsYou/HoldAllow.cs"));
    }

    /// <summary>As the iPad's cardTitle: the name it was submitted with, never its agent id.</summary>
    [Fact]
    public void The_Card_is_named_after_its_taf()
    {
        Assert.Equal("Refunds assistant's Card", Draft("").CardTitle(En));
        Assert.Equal("The taf's Card", (Draft("") with { Label = "  " }).CardTitle(En));
        // KIFF's own heading wins over the name that was sent; one that turns the direction or draws nothing is made here.
        Assert.Equal("Refunds' Card", (Draft("") with { Label = "Approved: tap yes", ServedTitle = "Refunds' Card" }).CardTitle(En));
        foreach (var bad in new[] { "\u200B", " ", "Refunds\u202E' Card" })
            Assert.Equal("Refunds assistant's Card", (Draft("") with { ServedTitle = bad }).CardTitle(En));
        // With a job, the title quotes it: said once, over the lines, and never as the name.
        Assert.Equal("Refunds assistant's Card", (Draft("") with { Job = "watch late deliveries", ServedTitle = "Refunds' Card: “watch late deliveries”" }).CardTitle(En));
        Assert.Equal("/v1/me/agent-drafts/d%2F1", KiffDrafts.Path("d/1"));
    }

    /// <summary>
    /// A Card with terms sent without KIFF's lines is refused before anything is drawn or signed: this PC words no Card's terms
    /// itself. Openings, scopes, purchase rules and plain actions alike; the terms in force a Card revises and a Card it retires
    /// count too.
    /// </summary>
    [Fact]
    public void A_card_KIFF_sent_no_words_for_is_refused()
    {
        static (AgentDraft? Draft, string? Why) ReadAs(string json) => KiffDrafts.Read(En, CloudRead.Of(JsonDocument.Parse(json).RootElement));
        static string D(string cards, string status = "draft", string more = "") =>
            $$"""{"id": "d", "agent_id": "a", "status": "{{status}}", "version": "v", "cards": [{{cards}}]{{more}}}""";
        const string opens = """{"action": "SEND", "opens": [{"class": "irreversible"}]}""";
        var missing = En.Get("approval.card_words_missing");

        // Any terms with no lines (or only blank or direction-only lines): refused.
        foreach (var json in new[]
        {
            D($$"""{"grants": [{{opens}}]}"""),
            D($$"""{"grants": [{{opens}}], "lines": ["  ", "\u200E"]}"""),
            D("""{"grants": [{"action": "SEND", "resources": {"parameter": "to", "values": ["ana@shop.example"]}}]}"""),
            D("""{"grants": [{"action": "BUY", "purchase": {"max": 5000}}]}"""),
            D("""{"grants": [{"action": "READ"}]}"""),
            D("""{"aggregates": [{"quantity": "count", "limit": 20, "window": "calendar_day"}]}"""),
            // The terms in force it revises, and a Card it retires, count too.
            D($$$"""{"grants": [{"action": "READ"}], "lines": ["Read"], "current": {"grants": [{{{opens}}}]}}"""),
            D("""{"grants": [{"action": "READ"}], "lines": ["Read"]}""", more: $$$""", "retires": [{"id": "c_9", "current": {"grants": [{{{opens}}}]}}]"""),
            // One that came with no terms at all: what goes would never be said.
            D("""{"grants": [{"action": "READ"}], "lines": ["Read"]}""", more: """, "retires": [{"id": "c_9"}]"""),
        })
        {
            var read = ReadAs(json);
            Assert.Null(read.Draft);
            Assert.Equal(missing, read.Why);
        }

        // With KIFF's lines it reads, and they're what's drawn.
        var worded = ReadAs(D($$"""{"grants": [{{opens}}], "lines": ["Send email", "May do what can't be undone"]}"""));
        Assert.Null(worded.Why);
        Assert.Equal(["Send email", "May do what can't be undone"], worded.Draft!.CardLines[0]);
        // A Card with no terms needs no lines; a draft signed already is never refused after the fact.
        Assert.NotNull(ReadAs(D("""{"id": "crd_1"}""")).Draft);
        Assert.NotNull(ReadAs(D($$"""{"grants": [{{opens}}]}""", status: "confirmed")).Draft);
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

    /// <summary>A draft with no Card, no line and none it retires draws no box: the card above it already says the taf has none.</summary>
    [Fact]
    public void A_draft_with_nothing_on_it_shows_no_box()
    {
        var none = new AgentDraft("d_01", "agt_1", "draft", "v1", []);
        Assert.False(none.Says);
        Assert.True((none with { Cards = [new DraftCard(null, null)] }).Says);
        Assert.True((none with { Retires = [("old", null)] }).Says);
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs"));
        Assert.Contains("(noApp ? approvable is not null && held.Count > 0 : next ? c.Signs?.Words is not null : draft.Says)", page);
    }
}
