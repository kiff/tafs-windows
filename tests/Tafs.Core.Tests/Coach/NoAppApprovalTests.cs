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
/// A no-app taf's approval (KIFF's Cards alone, no grant), as the phones approve it: tafs cloud's checked words, this PC's own
/// read of KIFF's draft at their version, and every Card one of tafs cloud's item Cards (<see cref="ItemCards"/>), judged here.
/// KIFF's draft is tafs cloud's fixture as KIFF answers it (kiff/tafs <c>runtime/test/fixtures/kiff-item-draft-view.json</c>).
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
        string text = "No app to connect. Approve the Card that lets it keep its own items.") =>
        CoachThread.Read(JsonDocument.Parse($$$"""
            {"messages": [{"at": "2026-12-08T09:00:00Z", "from": "owner", "text": "Remind me to clean the kettle", "session": "s1"}],
             "components": [{"at": "2026-12-08T09:00:05Z", "session": "s1", "run": "r1", "component": {"type": "approval", "id": "a1",
               "draft": "drf_01KETTLE", "draft_version": "{{{version}}}", "title": "{{{title}}}", "text": "{{{text}}}", "signs": {{{signs}}}}}]}
            """).RootElement)!.Shown[0].Card;

    /// <summary>KIFF's draft as it answers it reads here whole, both item Cards kept as sent, and passes the check.</summary>
    [Fact]
    public void KIFF_s_draft_with_the_two_item_Cards_passes()
    {
        var draft = Draft();
        Assert.Equal(("drf_01KETTLE", "kettle-x1", "v1"), (draft.Id, draft.AgentId, draft.Version));
        Assert.Equal(2, draft.Cards!.Count);
        Assert.Equal(2, draft.RawCards!.Count);
        Assert.False(draft.Signed);
        Assert.Null(CoachCard.CardsRefusal(draft));
        Assert.True(ItemCards.Only(draft.RawCards, draft.AgentId));
        // The ids under the draft's own agent are the same Cards; under another agent's, never.
        Assert.Null(CoachCard.CardsRefusal(Draft(o => CardAt(o, 0)["id"] = "kettle-x1-items-write")));
        Assert.Equal("not_an_item_card", CoachCard.CardsRefusal(Draft(o => CardAt(o, 0)["id"] = "other-items-write")));
    }

    /// <summary>One refusal per term, by its name and in the phones' order: a Card that isn't exactly tafs cloud's is never approved.</summary>
    [Theory]
    [InlineData("no_agent")]
    [InlineData("card_not_object")]
    [InlineData("not_an_item_card")]
    [InlineData("item_card_twice")]
    [InlineData("card_key")]
    [InlineData("revises_other")]
    [InlineData("unchanged_not_bool")]
    [InlineData("subject")]
    [InlineData("domain")]
    [InlineData("on_exceed")]
    [InlineData("grants")]
    [InlineData("grant_key")]
    [InlineData("actions")]
    [InlineData("aggregates")]
    [InlineData("count_key")]
    [InlineData("count")]
    public void Each_term_that_differs_is_refused_by_its_name(string why)
    {
        var raw = Draft().RawCards!.Select(c => JsonNode.Parse(c.GetRawText())!.AsObject()).ToList();
        var agent = "kettle-x1";
        var w = raw[0];
        switch (why)
        {
            case "no_agent": agent = " "; break;
            case "card_not_object": raw.Insert(0, null!); break;
            case "not_an_item_card": w["id"] = "items-delete"; break;
            case "item_card_twice": raw[1] = JsonNode.Parse(w.ToJsonString())!.AsObject(); break;
            case "card_key": w["environment"] = "prod"; break;
            case "revises_other": w["revises"] = "items-read"; break;
            case "unchanged_not_bool": w["unchanged"] = "yes"; break;
            case "subject": w["subject"] = "another-taf"; break;
            case "domain": w["domain"] = "browser"; break;
            case "on_exceed": w["on_exceed"] = "hold"; break;
            case "grants": w.Remove("grants"); break;
            case "grant_key": w["grants"]![0]!.AsObject()["vendor"] = "x"; break;
            case "actions": w["grants"]!.AsArray().Add(new JsonObject { ["action"] = "tafs_delete_item" }); break;
            case "aggregates": w["aggregates"]!.AsArray().Add(JsonNode.Parse(w["aggregates"]![0]!.ToJsonString())); break;
            case "count_key": w["aggregates"]![0]!.AsObject()["per"] = "item"; break;
            case "count": w["aggregates"]![0]!.AsObject()["limit"] = 501; break;
        }
        var cards = raw.Select(c => c is null ? JsonDocument.Parse("null").RootElement : JsonDocument.Parse(c.ToJsonString()).RootElement).ToList();
        Assert.Equal(why, ItemCards.Refusal(cards, agent));
    }

    /// <summary>A hold's expiry is a key no item Card has (card_key, as the iPhone's test reads it), and no Cards at all is no_cards.</summary>
    [Fact]
    public void A_hold_expiry_and_no_Cards_are_refused_by_name()
    {
        var w = JsonNode.Parse(Draft().RawCards![0].GetRawText())!.AsObject();
        w["hold_expiry"] = "P1D";
        Assert.Equal("card_key", ItemCards.Refusal([JsonDocument.Parse(w.ToJsonString()).RootElement], "kettle-x1"));
        Assert.Equal("no_cards", ItemCards.Refusal([], "kettle-x1"));
        // A draft with no Card at all (an empty list) carries nothing to refuse: the words alone say what's approved.
        Assert.Null(CoachCard.CardsRefusal(Draft(o => o["cards"] = new JsonArray())));
        // One whose Cards weren't read at all (no list) is refused, as both phones refuse it: never signed. A cards that isn't a
        // list never makes a draft at all.
        Assert.Equal("cards_not_read", CoachCard.CardsRefusal(Draft(o => o.Remove("cards"))));
        var notList = JsonNode.Parse(FixtureText)!.AsObject();
        notList["cards"] = "none";
        Assert.Null(KiffDrafts.Read(JsonDocument.Parse(notList.ToJsonString()).RootElement));
    }

    /// <summary>
    /// Approve is offered only under tafs cloud's words (signs.card true, a title, a text and the draft's version), and on only
    /// when this PC's read of the draft agrees: the same id, unsigned, at that version, its Cards passing the check.
    /// </summary>
    [Fact]
    public void Approve_is_on_only_when_the_words_and_KIFF_s_draft_agree()
    {
        var card = Card();
        Assert.True(card.IsNoApp);
        Assert.Equal(new NoAppWords("Set up Kettle cleaning reminder", "No app to connect. Approve the Card that lets it keep its own items.", "v1"), card.NoAppWords);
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
        Assert.Null(card.NoAppApprovable(Draft(o => CardAt(o, 0)["on_exceed"] = "hold")));

        // No words, no Approve: the gate line, as before.
        foreach (var unworded in new[] { Card(signs: """{"card": false}"""), Card(signs: "null"), Card(version: ""), Card(title: " "), Card(text: "") })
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

    sealed class Calls(string ask)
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
            (path, body, signature) => { Sent.Add("confirm"); return Task.FromResult((200, """{"id": "drf_01KETTLE", "status": "confirmed"}""")); },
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
                     (Card(), Draft(o => CardAt(o, 1)["subject"] = "another-taf")), (Card(signs: """{"card": false}"""), Draft()) })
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

    /// <summary>A no-app approval whose title or text draws nothing has no words, so no Approve (table B, B2g/B2h).</summary>
    [Fact]
    public void No_Approve_under_words_that_draw_nothing()
    {
        var unseen = Card(title: "\\u200B");
        Assert.Null(unseen.NoAppWords);
        Assert.False(ApprovalCard.OffersApprove(unseen));
        Assert.Null(Card(text: "\\u2060\\uFEFF").NoAppWords);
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
