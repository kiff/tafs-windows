using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Approvals;
using Tafs.Core.Coach;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// A no-app taf's approval (KIFF's Cards alone, no grant): tafs cloud's checked words, this PC's own read of KIFF's draft at their
/// version, and KIFF's lines for the Card it holds, whole. The draft is KIFF's own answer for one (tests/fixtures/no-app).
/// </summary>
[Part("coach")]
public class NoAppApprovalTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static string FixtureText => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "tests", "fixtures", "no-app", "kiff-item-draft-view.json"));

    static AgentDraft Draft(Action<JsonObject>? change = null)
    {
        var o = JsonNode.Parse(FixtureText)!.AsObject();
        change?.Invoke(o);
        return KiffDrafts.Read(JsonDocument.Parse(o.ToJsonString()).RootElement)!;
    }

    static JsonObject CardAt(JsonObject draft, int i) => draft["cards"]![i]!.AsObject();

    static CoachCard Card(string signs = """{"card": true}""", string version = "v1", string title = "Set up Kettle cleaning reminder",
        string text = "") =>
        CoachThread.Read(JsonDocument.Parse($$$"""
            {"messages": [{"at": "2026-12-08T09:00:00Z", "from": "owner", "text": "Remind me to clean the kettle", "session": "s1"}],
             "components": [{"at": "2026-12-08T09:00:05Z", "session": "s1", "run": "r1", "component": {"type": "approval", "id": "a1",
               "draft": "drf_01KETTLE", "draft_version": "{{{version}}}", "title": "{{{title}}}", "text": "{{{text}}}", "signs": {{{signs}}}}}]}
            """).RootElement)!.Shown[0].Card;

    static readonly NoAppWords Words = new("Set up Kettle cleaning reminder", null, "v1");

    /// <summary>KIFF's draft as it answers it reads here whole: its Cards, and its lines by category in the groups they're drawn in.</summary>
    [Fact]
    public void KIFF_s_draft_reads_with_its_Cards_and_its_lines()
    {
        var draft = Draft();
        Assert.Equal(("drf_01KETTLE", "kettle-x1", "v1"), (draft.Id, draft.AgentId, draft.Version));
        Assert.Equal((2, 2, 6), (draft.Cards!.Count, draft.RawCards!.Count, draft.MayDoLines.Count));
        Assert.False(draft.Signed || draft.WholeJob || draft.Unworded);
        Assert.Null(CoachCard.NoAppRefusal(Words, draft));
        var shown = MayDo.Shown(En, draft.MayDoLines)!;
        Assert.Equal(["goes_ahead", "cant"], shown.Groups.Select(g => MayDo.Id(g.Group)));
        Assert.Equal(6, shown.Groups.Sum(g => g.Lines.Count));
    }

    /// <summary>
    /// What a no-app draft holds is said, or it isn't approved: a Card by KIFF's lines, all of them placed, whatever its terms are;
    /// no Card by tafs cloud's text. A text never stands in for the lines, and never stands beside them: it's said of a draft with no Card.
    /// </summary>
    [Fact]
    public void A_Card_is_approved_only_by_KIFF_s_lines_whole_and_no_Card_only_by_a_text()
    {
        static AgentDraft Lines(Action<JsonObject> change) => Draft(o => change(o["category_lines"]![0]!.AsObject()));
        var text = Words with { Text = "It has no Card, so it can't move money." };
        Assert.Equal("text_and_cards", CoachCard.NoAppRefusal(text, Draft()));
        Assert.Null(CoachCard.NoAppRefusal(Words, Draft()));
        // The Card's own terms are KIFF's to say, and no list of this PC's: another action or limit is approved by its lines too.
        Assert.Null(CoachCard.NoAppRefusal(Words, Draft(o =>
        {
            CardAt(o, 0)["id"] = "phone-claim";
            CardAt(o, 0)["on_exceed"] = "owner";
            CardAt(o, 0)["grants"]![0]!["action"] = "phone_number_claim";
        })));
        foreach (var unsaid in new[] { Draft(o => o.Remove("category_lines")), Draft(o => o["category_lines"] = new JsonArray()),
                     Lines(l => l["group"] = "goes_sideways"), Lines(l => l.Remove("category")), Lines(l => l["words"] = "\u200B") })
            Assert.Equal("lines_missing", CoachCard.NoAppRefusal(Words, unsaid));
        // Cards that weren't read are never taken as none, and one this PC can't read is never left out.
        Assert.Equal("cards_not_read", CoachCard.NoAppRefusal(Words, Draft(o => o.Remove("cards"))));
        Assert.Equal("cards_read_differently", CoachCard.NoAppRefusal(Words, Draft() with { Cards = [Draft().Cards![0]] }));
        var none = Draft(o => o["cards"] = new JsonArray());
        Assert.Null(CoachCard.NoAppRefusal(text, none));
        Assert.Equal("no_text", CoachCard.NoAppRefusal(Words, none));
        // A cards that isn't a list never makes a draft at all.
        var notList = JsonNode.Parse(FixtureText)!.AsObject();
        notList["cards"] = "none";
        Assert.Null(KiffDrafts.Read(JsonDocument.Parse(notList.ToJsonString()).RootElement));
    }

    /// <summary>KIFF's lines don't say whose Card it is: one for another agent, alone or among others, or a draft that names none, isn't approved.</summary>
    [Fact]
    public void A_Card_for_another_agent_is_never_approved()
    {
        Assert.Null(CoachCard.NoAppRefusal(Words, Draft(o => CardAt(o, 0)["subject"] = "kettle-x1")));
        Assert.Equal("subject", CoachCard.NoAppRefusal(Words, Draft(o => CardAt(o, 1)["subject"] = "nora")));
        Assert.Equal("subject", CoachCard.NoAppRefusal(Words, Draft(o => CardAt(o, 0)["subjects"] = new JsonArray("kettle-x1", "nora"))));
        Assert.Equal("no_agent", CoachCard.NoAppRefusal(Words, Draft() with { AgentId = " " }));
    }

    /// <summary>A preview for "It only reads" that this card couldn't be approved by drops the pick, with why: the Card as drafted stays drawn.</summary>
    [Fact]
    public void A_preview_without_KIFF_s_lines_never_takes_the_Card_off_the_screen()
    {
        var card = Card();
        var whole = Draft();
        Assert.Equal((whole, null), card.NoAppPreview(whole, null, En));
        Assert.Equal((null, "KIFF's reason"), card.NoAppPreview(null, "KIFF's reason", En));
        Assert.Equal((null, En.Get("approval.card_words_missing")), card.NoAppPreview(Draft(o => o.Remove("category_lines")), null, En));
        Assert.Contains("= noApp.NoAppPreview(preview, why, App.Words);", File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "CoachPanel.xaml.cs")));
    }

    /// <summary>
    /// Approve is offered only under tafs cloud's words (signs.card true, a title and the draft's version), and on only when this
    /// PC's read of the draft agrees: the same id, unsigned, at that version, connecting no app, with what it holds said.
    /// </summary>
    [Fact]
    public void Approve_is_on_only_when_the_words_and_KIFF_s_draft_agree()
    {
        var card = Card();
        Assert.True(card.IsNoApp);
        Assert.Equal(new NoAppWords("Set up Kettle cleaning reminder", null, "v1"), card.NoAppWords);
        Assert.True(ApprovalCard.OffersApprove(card));
        Assert.Equal(card.NoAppWords, card.NoAppApprovable(Draft()));

        Assert.Null(card.NoAppApprovable(null));
        Assert.Null(card.NoAppApprovable(Draft(o => o["version"] = "v2")));
        Assert.Null(card.NoAppApprovable(Draft(o => o["id"] = "drf_other")));
        Assert.Null(card.NoAppApprovable(Draft(o => o["status"] = "confirmed")));
        // Signed, and tafs cloud not told of it: a tap tells it, under the same check. Never for a draft that ended another way.
        Assert.Equal(card.NoAppWords, card.NoAppTapped(Draft(o => o["status"] = "confirmed")));
        Assert.Null(card.NoAppTapped(Draft(o => (o["status"], o["version"]) = ("confirmed", "v2"))));
        Assert.Null(card.NoAppTapped(Draft(o => o["status"] = "expired")));
        // KIFF's draft read with no Cards list: Approve stays off, so Windows Hello never signs tafs.cards.v1 for it.
        Assert.Null(card.NoAppApprovable(Draft(o => o.Remove("cards"))));
        Assert.Null(card.NoAppApprovable(Draft(o => o.Remove("category_lines"))));
        // A draft that connects an app is approved with it, never as a taf with none.
        Assert.Null(card.NoAppApprovable(Draft(o => o["connections"] = JsonNode.Parse("""[{"grant": "g_01", "digest": "d", "app": "Mail"}]"""))));
        // A text beside its lines is said of a draft with no Card: the card couldn't be read, and offers nothing.
        var both = Card(text: "It has no Card, so it can't move money.");
        Assert.Null(both.NoAppApprovable(Draft()));
        Assert.Equal(CardRead.NotRead, ApprovalCard.Reading(both, null, Draft(), false, false, TimeSpan.Zero));
        Assert.Equal(CardRead.Read, ApprovalCard.Reading(card, null, Draft(), false, false, TimeSpan.Zero));

        // No words, no Approve: the gate line, as before.
        foreach (var unworded in new[] { Card(signs: """{"card": false}"""), Card(signs: "null"), Card(version: ""), Card(title: " ") })
        {
            Assert.Null(unworded.NoAppWords);
            Assert.False(ApprovalCard.OffersApprove(unworded));
            Assert.Null(unworded.NoAppApprovable(Draft()));
        }
        // Marked as nothing this PC can sign, it says so in tafs cloud's words.
        var unsignable = Card(signs: """{"card": false, "words": "Approve this on your phone."}""");
        Assert.True(unsignable.UnsignableNoApp);
        Assert.Equal("Approve this on your phone.", unsignable.UnsignableWords);
    }

    sealed class Calls(string ask, (int Status, string Body)? confirmed = null)
    {
        public string? Asked;
        public List<string> Sent { get; } = [];

        public ApproveCalls For => new(
            () => Task.FromResult<string?>("proof"),
            (path, body, proof) =>
            {
                Asked = Encoding.UTF8.GetString(body);
                Sent.Add("ask");
                return Task.FromResult(CloudRead.Of(JsonDocument.Parse(ask).RootElement));
            },
            (path, body) => { Sent.Add($"hello {Encoding.UTF8.GetString(body)}"); return Task.FromResult(("KIFF-Passkey-Assertion", "t=x,a=y")); },
            (path, body, signature) => { Sent.Add("confirm"); return Task.FromResult(confirmed ?? (200, """{"id": "drf_01KETTLE", "status": "confirmed"}""")); },
            message => { Sent.Add("sign report"); return Task.FromResult(new byte[] { 1 }); },
            (path, body, signature, proof) =>
            {
                Sent.Add("report");
                return Task.FromResult(CloudRead.Of(JsonDocument.Parse("""{"outcome": "answered", "answer": "approved", "note": "Approved"}""").RootElement));
            },
            () => "2026-12-08T09:01:00.000Z", () => true, e => "x");
    }

    const string CardsAsk = """{"outcome": "sign", "ask": {"id": "ask_1", "step": "cards", "message": "tafs.cards.v1|t_01|drf_01KETTLE|v1", "reason": "r", "kiff": {"draft": "drf_01KETTLE", "version": "v1"}}}""";

    /// <summary>
    /// Approved, it asks with no grant key and the words' version as the one shown (never a digest or KIFF's profile words), then
    /// signs the Card at that version once with Windows Hello, as the phones do.
    /// </summary>
    [Fact]
    public async Task It_asks_with_no_grant_and_signs_the_Card_at_the_words_version()
    {
        var calls = new Calls(CardsAsk);
        var result = await CoachApproval.ApproveAsync(En, "taf_coach", Card(), "t_01", "s1", "digest", "v9", calls.For, noAppDraft: Draft());
        Assert.Equal(new ApproveResult("Approved", ReadAgain: true), result);
        Assert.Equal("""{"draft":"drf_01KETTLE","shown_draft":"v1","session":"s1"}""", calls.Asked);
        Assert.Equal(["ask", """hello {"version":"v1"}""", "confirm", "sign report", "report"], calls.Sent);
    }

    /// <summary>KIFF's own offer, as it writes it (tests/fixtures/coach-with-job).</summary>
    static readonly string FixtureCoach = JsonNode.Parse(File.ReadAllText(
        Path.Combine(Ci.RepoFiles.Root, "tests", "fixtures", "coach-with-job", "offer.json")))!["coach"]!.ToJsonString();

    static AgentDraft WithCoach() => Draft(o => o["coach"] = JsonNode.Parse(FixtureCoach));

    /// <summary>One yes gives the job and Coach's tools: the list that was drawn is named inside the body Windows Hello signs. With none drawn, the job alone.</summary>
    [Fact]
    public async Task The_yes_names_the_list_of_Coachs_tools_that_was_drawn()
    {
        var calls = new Calls(CardsAsk);
        var result = await CoachApproval.ApproveAsync(En, "taf_coach", Card(), "t_01", "s1", null, "v1", calls.For, noAppDraft: WithCoach());
        Assert.Equal(new ApproveResult("Approved", ReadAgain: true), result);
        Assert.Contains($$"""hello {"coach":"{{new string('c', 64)}}","version":"v1"}""", calls.Sent);
        // A list that doesn't read whole isn't drawn, and a yes never names it.
        var half = Draft(o => { o["coach"] = JsonNode.Parse($$"""{"digest": "{{new string('c', 64)}}", "line": "Coach can see your tafs.", "goes_ahead": [{"tool": "x"}], "asks_first": []}"""); });
        Assert.Null(half.Coach);
        var alone = new Calls(CardsAsk);
        await CoachApproval.ApproveAsync(En, "taf_coach", Card(), "t_01", "s1", null, "v1", alone.For, noAppDraft: half);
        Assert.Contains("""hello {"version":"v1"}""", alone.Sent);
        // Attack: a job with no Card draws nothing of the list, and its yes gives the tools all the same.
        var none = Draft(o => { o["cards"] = new JsonArray(); o["coach"] = JsonNode.Parse(FixtureCoach); });
        var words = Card(text: "It has no Card, so it can't move money.");
        Assert.NotNull(none.Coach);
        Assert.NotNull(words.NoAppTapped(none));
        Assert.Null(words.CoachTools(none));
        var unseen = new Calls(CardsAsk);
        await CoachApproval.ApproveAsync(En, "taf_coach", words, "t_01", "s1", null, "v1", unseen.For, noAppDraft: none);
        Assert.Contains("""hello {"version":"v1"}""", unseen.Sent);
        Assert.Equal("/v1/me/agent-drafts/drf_01KETTLE?coach=1", KiffDrafts.WithCoachPath("drf_01KETTLE"));
    }

    /// <summary>Attack: the list changed after it was read, and the yes counts for the job alone, or Coach hears that it failed. Nothing was approved: read again.</summary>
    [Fact]
    public async Task A_list_that_changed_is_read_again_and_nothing_is_reported()
    {
        var calls = new Calls(CardsAsk, (409, """{"error": "the tools for Coach on this card changed since you read them; open it again", "reason": "coach_changed"}"""));
        var result = await CoachApproval.ApproveAsync(En, "taf_coach", Card(), "t_01", "s1", null, "v1", calls.For, noAppDraft: WithCoach());
        Assert.Equal(new ApproveResult(En.Get("version.out_of_date_card"), ReadAgain: true), result);
        Assert.Equal("confirm", calls.Sent[^1]);
        // Any other refusal is reported as it came.
        var other = new Calls(CardsAsk, (409, """{"error": "This Card changed", "reason": "version"}"""));
        await CoachApproval.ApproveAsync(En, "taf_coach", Card(), "t_01", "s1", null, "v1", other.For, noAppDraft: WithCoach());
        Assert.Equal("report", other.Sent[^1]);
    }

    /// <summary>Signed already, with tafs cloud not told: the tap tells it, and Windows Hello never signs that Card again, whatever it answers.</summary>
    [Fact]
    public async Task A_Card_signed_already_is_told_of_and_never_signed_again()
    {
        var signed = Draft(o => o["status"] = "confirmed");
        var told = new Calls("""{"outcome": "answered", "answer": "already approved", "note": "Already approved"}""");
        Assert.Equal(new ApproveResult("Already approved", ReadAgain: true),
            await CoachApproval.ApproveAsync(En, "taf_coach", Card(), "t_01", "s1", null, "v1", told.For, noAppDraft: signed));
        Assert.Equal(["ask"], told.Sent);
        var asked = new Calls(CardsAsk);
        Assert.Equal(new ApproveResult(En.Get("version.out_of_date_card"), ReadAgain: true),
            await CoachApproval.ApproveAsync(En, "taf_coach", Card(), "t_01", "s1", null, "v1", asked.For, noAppDraft: signed));
        Assert.Equal(["ask"], asked.Sent);
    }

    /// <summary>Without its words and KIFF's draft agreeing, nothing is sent; asked to sign anything but the Card, nothing is signed.</summary>
    [Fact]
    public async Task Nothing_is_sent_or_signed_outside_the_no_app_rule()
    {
        foreach (var (card, draft) in new[] { (Card(), (AgentDraft?)null), (Card(), Draft(o => o["version"] = "v2")),
                     (Card(), Draft(o => o.Remove("category_lines"))), (Card(signs: """{"card": false}"""), Draft()) })
        {
            var calls = new Calls(CardsAsk);
            Assert.Equal(new ApproveResult(null), await CoachApproval.ApproveAsync(En, "taf_coach", card, "t_01", "s1", null, "v1", calls.For, noAppDraft: draft));
            Assert.Empty(calls.Sent);
        }
        // A step the words didn't mark (connecting) is out of date, read again; one that signs more than the Card, or the Card at
        // another version, is refused. Each before Windows Hello.
        var refused = En.Get("coach.ask_not_this_cards");
        foreach (var (ask, note) in new[]
                 {
                     ("""{"outcome": "sign", "ask": {"id": "ask_1", "step": "connect", "message": "tafs.connect.v1|t_01|g_01|d", "reason": "r", "planque": {"grant": "g_01", "body": {"digest": "d"}}}}""",
                         En.Get("version.out_of_date_card")),
                     ("""{"outcome": "sign", "ask": {"id": "ask_1", "step": "key_and_cards", "message": "m", "reason": "r"}}""", refused),
                     ("""{"outcome": "sign", "ask": {"id": "ask_1", "step": "tools_and_cards", "message": "m", "reason": "r"}}""", refused),
                     (CardsAsk.Replace("|v1", "|v2").Replace("\"v1\"", "\"v2\""), refused),
                 })
        {
            var calls = new Calls(ask);
            var result = await CoachApproval.ApproveAsync(En, "taf_coach", Card(), "t_01", "s1", null, "v1", calls.For, noAppDraft: Draft());
            Assert.Equal(note, result.Note);
            Assert.Equal(["ask"], calls.Sent);
        }
    }

    /// <summary>A title that draws nothing is no words, so no Approve; a text that draws nothing is no text (table B, B2g/B2h).</summary>
    [Fact]
    public void No_Approve_under_words_that_draw_nothing()
    {
        var unseen = Card(title: "\\u200B");
        Assert.Null(unseen.NoAppWords);
        Assert.False(ApprovalCard.OffersApprove(unseen));
        Assert.Null(Card(text: "\\u2060\\uFEFF").NoAppWords!.Text);
    }

    /// <summary>
    /// Every row of the shared table every app's no-app Approve reads (tafs's <c>vectors/approve-offered.json</c>) comes out as it
    /// says, as the iPad's <c>ApproveOfferedVectorTests</c> and the Mac's: the approval card as tafs cloud sends it, read as this
    /// PC's thread reads it, KIFF's draft as this PC read it (null: not read), and whether <see cref="CoachCard.NoAppApprovable"/>
    /// offers Approve. A false row approved here would sign what no one drew.
    /// </summary>
    [Fact]
    public void Every_row_of_the_shared_no_app_table_comes_out_as_it_says()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "shared", "vectors", "approve-offered.json")));
        var rows = doc.RootElement.GetProperty("rows").EnumerateArray().ToList();
        Assert.True(rows.Count >= 16);
        var approved = 0;
        foreach (var row in rows)
        {
            var name = row.GetProperty("name").GetString()!;
            var thread = new JsonObject
            {
                ["messages"] = new JsonArray(new JsonObject { ["at"] = "2026-12-08T09:00:00Z", ["from"] = "owner", ["text"] = "Set it up", ["session"] = "s1" }),
                ["components"] = new JsonArray(new JsonObject
                {
                    ["at"] = "2026-12-08T09:00:05Z", ["session"] = "s1", ["run"] = "r1",
                    ["component"] = JsonNode.Parse(row.GetProperty("card").GetRawText()),
                }),
            };
            var card = CoachThread.Read(JsonDocument.Parse(thread.ToJsonString()).RootElement)!.Shown[0].Card;
            var draft = row.GetProperty("draft").ValueKind == JsonValueKind.Null ? null : KiffDrafts.Read(row.GetProperty("draft"));
            var want = row.GetProperty("no_app_approve").GetBoolean();
            Assert.True((card.NoAppApprovable(draft) is not null) == want, name);
            if (want) approved++;
        }
        Assert.Equal(1, approved);
    }

    /// <summary>
    /// Only a draft that's still a draft, as tafs cloud takes it (status "draft"): the table's approving row with its draft
    /// discarded, confirming, failed, rolling back or of a status this PC doesn't know offers no Approve.
    /// </summary>
    [Theory]
    [InlineData("discarded")]
    [InlineData("confirming")]
    [InlineData("failed")]
    [InlineData("rolling_back")]
    [InlineData("something_new")]
    public void A_no_app_draft_that_is_no_longer_a_draft_offers_nothing(string status)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "shared", "vectors", "approve-offered.json")));
        var row = doc.RootElement.GetProperty("rows").EnumerateArray().First(r => r.GetProperty("no_app_approve").GetBoolean());
        var thread = new JsonObject
        {
            ["messages"] = new JsonArray(new JsonObject { ["at"] = "2026-12-08T09:00:00Z", ["from"] = "owner", ["text"] = "Set it up", ["session"] = "s1" }),
            ["components"] = new JsonArray(new JsonObject
            {
                ["at"] = "2026-12-08T09:00:05Z", ["session"] = "s1", ["run"] = "r1",
                ["component"] = JsonNode.Parse(row.GetProperty("card").GetRawText()),
            }),
        };
        var card = CoachThread.Read(JsonDocument.Parse(thread.ToJsonString()).RootElement)!.Shown[0].Card;
        var draftJson = JsonNode.Parse(row.GetProperty("draft").GetRawText())!.AsObject();
        draftJson["status"] = status;
        var draft = KiffDrafts.Read(JsonDocument.Parse(draftJson.ToJsonString()).RootElement);
        Assert.Null(card.NoAppApprovable(draft));
    }
}
