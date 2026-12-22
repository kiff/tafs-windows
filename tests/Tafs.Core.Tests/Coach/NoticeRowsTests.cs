using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Coach;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// KIFF's rows on a rules notice (kiff/tafs docs/coach.md, "The notice's rows"), as Android's RulesNoticeTest and the iPhone's
/// SetupTests: drawn under each rule from KIFF's own lines, Agree only over rows drawn, and the Agree carries their digest.
/// </summary>
[Part("coach")]
public class NoticeRowsTests
{
    const string Options = """[{"label": "Agree", "value": "agree"}, {"label": "Change them", "value": "change"}]""";
    const string Rules = """[{"tool": "refund", "title": "Refunds"}, {"tool": "send_mail", "title": "Sends mail"}]""";
    const string Worded = """
        "cards": [{"id": "c1", "rule": 0, "lines": ["May refund up to 5.00 EUR a call"]}, {"id": "c2", "rule": 1, "lines": ["Sends mail: asks you each time"]},
                  {"id": "c3", "lines": ["Looks up payments"]}],
        "card_title": "Refunds desk", "rows_digest": "d1"
        """;
    const string Confirm = $$"""{"type": "confirm", "id": "rules", "agrees": "rules_list", "agreeable": true, "options": {{Options}}}""";

    static string Notice(string rows = Worded, string rules = Rules) =>
        $$"""{"type": "notice", "id": "rules_list", "text": "Here's what Refunds may do.", "rules": {{rules}}{{(rows.Length > 0 ? ", " + rows : "")}}}""";

    static ShownCard Shown(string component, string at = "03:24", string session = "s1") =>
        ShownCard.Read(JsonDocument.Parse($$"""{"at": "2026-12-05T14:{{at}}Z", "session": "{{session}}", "run": "r1", "component": {{component}}}""").RootElement)!;

    static ShownCard TheConfirm => Shown(Confirm, "03:25");

    [Fact]
    public void DrawsKiffsLinesUnderEachRuleThenTheCardsUnderNone()
    {
        var card = Shown(Notice()).Card;
        Assert.Equal("Refunds desk", card.CardTitleDrawn);
        var groups = card.AgreeableRows!;
        Assert.Equal(["Refunds", "Sends mail", null], groups.Select(g => g.Title));
        Assert.Equal("May refund up to 5.00 EUR a call", groups[0].Rows.Single().Single());
        Assert.Equal("Sends mail: asks you each time", groups[1].Rows.Single().Single());
        Assert.Equal("Looks up payments", groups[2].Rows.Single().Single());
    }

    [Fact]
    public void ACardUnderARuleTheNoticeLacksIsDrawnWithTheLooseOnes()
    {
        var card = Shown(Notice(Worded.Replace("\"rule\": 1", "\"rule\": 7"))).Card;
        var groups = card.AgreeableRows!;
        Assert.Equal(["Refunds", null], groups.Select(g => g.Title));
        Assert.Equal(2, groups[1].Rows.Count);
    }

    [Fact]
    public void WordsThatDrawNothingAreDroppedAndDirectionMarksTakenOut()
    {
        var card = Shown(Notice(Worded.Replace("Looks up payments", "\u202ELooks up\u200B payments").Replace("\"Refunds desk\"", "\"\u200B\""))).Card;
        Assert.Null(card.CardTitleDrawn);
        Assert.Equal("Looks up payments", card.AgreeableRows![2].Rows.Single().Single());
    }

    /// <summary>Anything less than whole rows draws none, and offers no Agree, as on Android and the iPhone.</summary>
    [Theory]
    [InlineData("lines_error")]
    [InlineData("no digest")]
    [InlineData("blank digest")]
    [InlineData("no cards")]
    [InlineData("empty cards")]
    [InlineData("a Card with no line that draws")]
    [InlineData("no rules list")]
    public void LessThanWholeRowsDrawsNoneAndOffersNoAgree(string what)
    {
        var notice = what switch
        {
            "lines_error" => Notice(""" "rows_digest": "d1", "lines_error": "money_unbuilt" """),
            "no digest" => Notice(Worded.Replace(""", "rows_digest": "d1" """.Trim(), "")),
            "blank digest" => Notice(Worded.Replace("\"d1\"", "\"  \"")),
            "no cards" => Notice(""" "card_title": "Refunds desk", "rows_digest": "d1" """),
            "empty cards" => Notice(""" "cards": [], "rows_digest": "d1" """),
            "a Card with no line that draws" => Notice(Worded.Replace("\"Looks up payments\"", "\"\u200B \u2060\"")),
            _ => """{"type": "notice", "id": "rules_list", "text": "Here's what Refunds may do.", """ + Worded + "}",
        };
        var shown = Shown(notice);
        Assert.True(shown.Card.ServedRows);
        Assert.Null(shown.Card.AgreeableRows);
        Assert.False(CoachCard.MayAgree(TheConfirm, [shown, TheConfirm]), what);
        Assert.Null(CoachCard.DrawnDigest(TheConfirm, [shown, TheConfirm]));
    }

    [Fact]
    public void AgreeStandsOnRowsDrawnAndTafsCloudsWord()
    {
        var notice = Shown(Notice());
        Assert.True(CoachCard.MayAgree(TheConfirm, [notice, TheConfirm]));
        // The lead-in alone has fewer rows than rules: with KIFF's rows, the rows are what's agreed to, not the text.
        Assert.False(notice.Card.ShowsRules);
        var unsaid = Shown(Confirm.Replace("\"agreeable\": true", "\"agreeable\": false"), "03:25");
        Assert.False(CoachCard.MayAgree(unsaid, [notice, unsaid]));
    }

    /// <summary>One tap agrees to the rules and signs the Card, so Approve waits until the notice it came with is drawn whole.</summary>
    [Fact]
    public void ApproveWaitsForTheNoticeItCameWith()
    {
        const string noRows = """ "lines_error": "unavailable" """;
        var approval = Shown("""{"type": "approval", "id": "a1", "grant": "g1", "draft": "d1"}""", "03:25");
        Assert.Equal("d1", approval.Card.Draft);
        Assert.True(CoachCard.ApprovedNoticeShown(approval, [Shown(Notice()), approval]));
        Assert.False(CoachCard.ApprovedNoticeShown(approval, [Shown(Notice(noRows)), approval]), "its rows didn't come");
        Assert.False(CoachCard.ApprovedNoticeShown(approval, [Shown(Notice(), "03:20"), Shown(Notice(noRows)), approval]), "the newest one counts");
        Assert.True(CoachCard.ApprovedNoticeShown(approval, [Shown(Notice(noRows), "03:20"), Shown(Notice()), approval]), "an older one doesn't");
        Assert.True(CoachCard.ApprovedNoticeShown(approval, [Shown(Notice()), approval, Shown(Notice(noRows), "03:26")]), "one after it is tafs cloud's to answer");
        Assert.True(CoachCard.ApprovedNoticeShown(approval, [Shown(Notice(noRows), session: "s0"), approval]), "another chat's");
        Assert.False(CoachCard.ApprovedNoticeShown(approval, [Shown(Notice("")), approval]), "served as before, a row short");
    }

    [Fact]
    public void ApproveWaitsForNoNoticeWhereNoRulesCameWithIt()
    {
        var approval = Shown("""{"type": "approval", "id": "a1", "grant": "g1", "draft": "d1"}""", "03:25");
        Assert.True(CoachCard.ApprovedNoticeShown(approval, [approval]));
        Assert.True(CoachCard.ApprovedNoticeShown(approval, [Shown("""{"type": "notice", "id": "n", "text": "Saved."}"""), approval]), "not a rules notice");
        var connection = Shown("""{"type": "approval", "id": "a1", "grant": "g1"}""", "03:25");
        Assert.True(CoachCard.ApprovedNoticeShown(connection, [Shown(Notice(""" "lines_error": "unavailable" """)), connection]), "it signs no Card");
    }

    [Fact]
    public void ANoticeServedAsBeforeKeepsItsTextCheckAndSendsNoDigest()
    {
        var before = Shown("""{"type": "notice", "id": "rules_list", "text": "Refunds up to €5.\nMail asks you.", "rules": [{"tool": "a"}, {"tool": "b"}]}""");
        Assert.False(before.Card.ServedRows);
        Assert.True(CoachCard.MayAgree(TheConfirm, [before, TheConfirm]));
        Assert.Null(CoachCard.DrawnDigest(TheConfirm, [before, TheConfirm]));
    }

    /// <summary>The digest sent is the notice's the confirm names: the newest in its chat, at or before it, never another chat's or a later one.</summary>
    [Fact]
    public void TheDigestIsTheAgreedNoticesOwn()
    {
        var earlier = Shown(Notice(Worded.Replace("d1", "d-earlier")), "03:20");
        var named = Shown(Notice(Worded.Replace("d1", "d-named")), "03:22");
        var other = Shown(Notice(Worded.Replace("d1", "d-other")), "03:24", session: "s2");
        var later = Shown(Notice(Worded.Replace("d1", "d-later")), "03:26");
        Assert.Equal("d-named", CoachCard.DrawnDigest(TheConfirm, [earlier, named, other, TheConfirm, later]));
    }

    [Fact]
    public void AnAgreeCarriesTheDigestDrawnAndNothingElseDoes()
    {
        static JsonNode Body(byte[] body) => JsonNode.Parse(body)!;
        var (path, agreed) = CoachChat.AnswerRequest("taf-coach", TheConfirm, "agree", "d1")!.Value;
        Assert.Equal("/v1/tafs/taf-coach/components/rules/answer", path);
        Assert.Equal("""{"answer":"agree","session":"s1","rows_digest":"d1"}""", Body(agreed).ToJsonString());
        var (_, changed) = CoachChat.AnswerRequest("taf-coach", TheConfirm, "change", "d1")!.Value;
        Assert.Null(Body(changed)["rows_digest"]);
        var (_, noRows) = CoachChat.AnswerRequest("taf-coach", TheConfirm, "agree")!.Value;
        Assert.Null(Body(noRows)["rows_digest"]);
        // A digest of only spaces, tabs or line breaks names no rows: the Agree goes without one.
        foreach (var blank in new[] { "", " ", "\t", " \n " })
        {
            var (_, blankRows) = CoachChat.AnswerRequest("taf-coach", TheConfirm, "agree", blank)!.Value;
            Assert.Equal("""{"answer":"agree","session":"s1"}""", Body(blankRows).ToJsonString());
        }
    }

    /// <summary>As the iPhone's decoder: a row key of another shape fails the card; a rule's heading of another shape is none.</summary>
    [Theory]
    [InlineData(""" "cards": "two" """)]
    [InlineData(""" "cards": [{"lines": "May refund"}] """)]
    [InlineData(""" "cards": [{"lines": ["May refund"], "rule": "0"}] """)]
    [InlineData(""" "cards": [{"lines": [3]}] """)]
    [InlineData(""" "rows_digest": 7 """)]
    [InlineData(""" "card_title": true """)]
    [InlineData(""" "lines_error": {} """)]
    public void ARowKeyOfAnotherShapeFailsTheCard(string rows) =>
        Assert.Null(ShownCard.Read(JsonDocument.Parse($$"""{"at": "2026-12-05T14:03:24Z", "session": "s1", "run": "r1", "component": {{Notice(rows)}}}""").RootElement));

    [Fact]
    public void ARuleWhoseHeadingDoesNotReadHasNone()
    {
        var card = Shown(Notice(rules: """[{"tool": "refund", "title": 5}, "send_mail"]""")).Card;
        Assert.Equal([null, null], card.RuleTitles!);
        Assert.Equal(2, card.Rules);
        Assert.NotNull(card.AgreeableRows);
    }
}
