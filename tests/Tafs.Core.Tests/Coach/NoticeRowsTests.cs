using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Coach;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// A rules notice served with KIFF's rows (kiff/tafs docs/coach.md, "The notice's rows"): its text is the lead-in, KIFF's
/// Cards are drawn under the rule each sits in, and an Agree goes with the rows' digest, so tafs cloud takes it over exactly the
/// rows drawn. As Android's <c>rowsByRule</c> and <c>agreedNotice</c>.
/// </summary>
[Part("coach")]
public class NoticeRowsTests
{
    const string Options = """[{"label": "Agree", "value": "agree"}, {"label": "Change them", "value": "change"}]""";
    const string Rules = """[{"tool": "list_charges", "title": "Reading charges"}, {"tool": "refund_charge", "title": "Refunds"}]""";

    static ShownCard Shown(string component, string at = "2026-12-05T14:03:25Z", string session = "s1") =>
        ShownCard.Read(JsonDocument.Parse($$"""{"at": "{{at}}", "session": "{{session}}", "run": "r1", "component": {{component}}}""").RootElement)!;

    static string Notice(string rows) =>
        $$"""{"type": "notice", "id": "rules_list", "text": "Here are the rules.", "rules": {{Rules}}{{rows}}}""";

    const string Served = """, "card_title": "Refunds", "rows_digest": "d1", "cards": [{"id": "lookups", "lines": ["Reads charges and refunds"]}, {"id": "refunds", "lines": ["Refunds up to €5 each", ""], "rule": 1}, {"id": "reads", "lines": ["Reads your charges"], "rule": 0}, {"id": "odd", "lines": ["A rule it doesn't carry"], "rule": 7}]""";

    [Fact]
    public void Draws_each_rule_with_its_Cards_then_the_Cards_under_no_rule()
    {
        var notice = Shown(Notice(Served)).Card;
        Assert.True(notice.ServesRows);
        Assert.Equal("Refunds", notice.CardTitle);
        Assert.Equal("d1", notice.RowsDigest);
        var groups = notice.RowsByRule();
        Assert.Equal(["Reading charges", "Refunds", null], groups.Select(g => g.Rule));
        Assert.Equal(["reads"], groups[0].Cards.Select(c => c.Id));
        Assert.Equal(["refunds"], groups[1].Cards.Select(c => c.Id));
        // Under no rule, or a rule the notice doesn't carry, in KIFF's order: every Card served is drawn once.
        Assert.Equal(["lookups", "odd"], groups[2].Cards.Select(c => c.Id));
        Assert.Equal(4, groups.Sum(g => g.Cards.Count));
    }

    [Fact]
    public void A_notice_served_without_rows_or_with_none_to_agree_to()
    {
        var plain = Shown(Notice("")).Card;
        Assert.False(plain.ServesRows);
        Assert.Empty(plain.RowsByRule());
        var none = Shown(Notice(""", "lines_error": "no_grants" """)).Card;
        Assert.True(none.ServesRows);
        Assert.Equal("no_grants", none.LinesError);
        Assert.Empty(none.RowsByRule());
        // A row of another shape is left out, never the card.
        var odd = Shown(Notice(""", "rows_digest": "d2", "cards": [3, {"id": "reads", "lines": ["Reads your charges", 4], "rule": "0"}]""")).Card;
        var row = Assert.Single(odd.Rows!);
        Assert.Equal(["Reads your charges"], row.Lines);
        Assert.Null(row.Rule);
    }

    [Fact]
    public void An_Agree_goes_with_the_digest_of_the_rows_its_notice_drew()
    {
        var notice = Shown(Notice(Served), "2026-12-05T14:03:20Z");
        var confirm = Shown($$"""{"type": "confirm", "id": "ok", "agrees": "rules_list", "options": {{Options}}, "agreeable": true}""");
        var thread = new CoachThread([], [], null, [notice, confirm]);
        Assert.Equal("d1", thread.RowsDigestFor(confirm));
        var request = CoachChat.AnswerRequest("coach", confirm, CoachCard.Agree, thread.RowsDigestFor(confirm))!.Value;
        var body = JsonNode.Parse(request.Body)!;
        Assert.Equal("agree", (string?)body["answer"]);
        Assert.Equal("s1", (string?)body["session"]);
        Assert.Equal("d1", (string?)body["rows_digest"]);
        // Change them carries no digest, whatever it's given.
        Assert.Null(JsonNode.Parse(CoachChat.AnswerRequest("coach", confirm, "change", "d1")!.Value.Body)!["rows_digest"]);
        // Served without rows, or with none to agree to: no digest, as before.
        Assert.Null(new CoachThread([], [], null, [Shown(Notice(""), "2026-12-05T14:03:20Z"), confirm]).RowsDigestFor(confirm));
        Assert.Null(new CoachThread([], [], null, [Shown(Notice(""", "lines_error": "preview", "rows_digest": "d1" """), "2026-12-05T14:03:20Z"), confirm]).RowsDigestFor(confirm));
        // Another conversation's notice, or one shown after the confirm, isn't the one it agrees to.
        Assert.Null(new CoachThread([], [], null, [Shown(Notice(Served), "2026-12-05T14:03:20Z", "s2"), confirm]).RowsDigestFor(confirm));
        Assert.Null(new CoachThread([], [], null, [confirm, Shown(Notice(Served), "2026-12-05T14:03:30Z")]).RowsDigestFor(confirm));
    }
}
