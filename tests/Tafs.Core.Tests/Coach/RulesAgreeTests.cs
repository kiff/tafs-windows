using System.Text.Json;
using Tafs.Core.Coach;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// A confirm that agrees to rules offers Agree only under the rules notice it names, drawn in the same session at or before
/// it, as Android's RulesNoticeTest (<c>agreedNoticeShown</c>), the Mac and the iPhone: nothing is agreed to unseen.
/// </summary>
[Part("coach")]
public class RulesAgreeTests
{
    const string Options = """[{"label": "Agree", "value": "agree"}, {"label": "Change them", "value": "change"}]""";
    const string Rule = """{"tool": "refund", "over": "ask"}""";
    const string Notice = $$"""{"type": "notice", "id": "rules_list", "title": "Your rules", "text": "Refunds up to €5 each go without asking.\nAnything over waits for you.", "rules": [{{Rule}}, {{Rule}}]}""";
    const string Bare = """{"type": "notice", "id": "rules_list", "title": "Your rules"}"""; // shown again with no rules
    const string Confirm = $$"""{"type": "confirm", "id": "rules", "title": "Use these rules?", "agrees": "rules_list", "options": {{Options}}}""";

    static ShownCard Shown(string component, string at = "03:24", string session = "s1") =>
        ShownCard.Read(JsonDocument.Parse($$"""{"at": "2026-12-05T14:{{at}}Z", "session": "{{session}}", "run": "r1", "component": {{component}}}""").RootElement)!;

    static ShownCard TheConfirm => Shown(Confirm, "03:25");

    [Fact]
    public void ReadsTheNoticeAConfirmAgreesTo()
    {
        Assert.Equal("rules_list", TheConfirm.Card.Agrees);
        Assert.True(TheConfirm.Card.OffersAgree);
        Assert.Equal(2, Shown(Notice).Card.Rules);
        Assert.True(Shown(Notice).Card.RulesDrawn);
    }

    [Fact]
    public void ANoticeWithNoRulesListShowsNoRules()
    {
        Assert.Null(Shown("""{"type": "notice", "id": "rules_list", "text": "Refund up to €5 each."}""").Card.Rules);
        Assert.False(Shown("""{"type": "notice", "id": "rules_list", "text": "Refund up to €5 each."}""").Card.RulesDrawn);
        Assert.False(Shown("""{"type": "notice", "id": "rules_list", "text": "Refund up to €5 each.", "rules": "two"}""").Card.RulesDrawn);
    }

    [Fact]
    public void OffersAgreeOnlyUnderItsNoticeWithItsRules()
    {
        var c = TheConfirm;
        Assert.True(CoachCard.AgreedNoticeShown(c, [Shown(Notice), c]));
        Assert.False(CoachCard.AgreedNoticeShown(c, [Shown(Bare), c]));
        Assert.False(CoachCard.AgreedNoticeShown(c, [Shown(Notice, session: "s0"), c]));
        Assert.False(CoachCard.AgreedNoticeShown(c, [Shown(Notice.Replace("rules_list", "rules-0")), c]));
        Assert.False(CoachCard.AgreedNoticeShown(c, [c, Shown(Notice, "03:26")]));
        Assert.False(CoachCard.AgreedNoticeShown(c, [Shown(Notice, "02:40"), Shown(Bare, "03:22"), c]));
        Assert.True(CoachCard.AgreedNoticeShown(c, [Shown(Bare, "02:40"), Shown(Notice, "03:22"), c]));
        Assert.False(CoachCard.AgreedNoticeShown(c, [c]));
    }

    [Fact]
    public void AConfirmThatNamesNoNoticeOffersNoAgreeAndOneWithoutAgreeIsAsItComes()
    {
        var unnamed = Shown($$"""{"type": "confirm", "id": "rules", "options": {{Options}}}""");
        Assert.False(CoachCard.AgreedNoticeShown(unnamed, [Shown(Notice), unnamed]));
        var plain = Shown("""{"type": "confirm", "id": "mode", "options": [{"label": "Test", "value": "test"}, {"label": "Live", "value": "live"}]}""");
        Assert.False(plain.Card.OffersAgree);
        Assert.True(CoachCard.AgreedNoticeShown(plain, []));
    }

    [Fact]
    public void AnAgreesOfAnotherShapeFailsTheCard() =>
        Assert.Null(ShownCard.Read(JsonDocument.Parse($$$"""{"at": "2026-12-05T14:03:25Z", "session": "s1", "run": "r1", "component": {"type": "confirm", "id": "rules", "agrees": 3, "options": {{{Options}}}}}""").RootElement));

    const string Yes = """, "agreeable": true""";

    static ShownCard Served(string served) =>
        Shown($$"""{"type": "confirm", "id": "rules", "title": "Use these rules?", "agrees": "rules_list", "options": {{Options}}{{served}}}""", "03:25");

    /// <summary>
    /// Agree needs both: its notice drawn here, and tafs cloud's yes, which says the notice's text has each rule. tafs cloud's
    /// yes never stands in for a notice this PC didn't draw, and this PC doesn't count the text's rows again.
    /// </summary>
    [Fact]
    public void AgreeNeedsItsNoticeDrawnHereAndTafsCloudsYes()
    {
        var c = Served(Yes);
        Assert.True(Served(Yes).Card.Agreeable);
        Assert.True(CoachCard.MayAgree(c, [Shown(Notice, "03:22"), c]));
        foreach (var served in new[] { """, "agreeable": false""", "", ", \"agreeable\": \"yes\"" })
        {
            var no = Served(served);
            Assert.False(CoachCard.MayAgree(no, [Shown(Notice, "03:22"), no]), served);
        }
        Assert.False(CoachCard.MayAgree(c, [c]), "no notice");
        Assert.False(CoachCard.MayAgree(c, [Shown(Notice, "03:22", "s0"), c]), "another session");
        Assert.False(CoachCard.MayAgree(c, [c, Shown(Notice, "03:26")]), "after it");
        Assert.False(CoachCard.MayAgree(c, [Shown(Notice.Replace("rules_list", "rules-0"), "03:22"), c]), "another id");
        // How many rows the text has is tafs cloud's to say: its no is a no, its yes is a yes.
        var oneRow = Shown($$"""{"type": "notice", "id": "rules_list", "text": "Read messages", "rules": [{{Rule}}, {{Rule}}]}""", "03:22");
        Assert.True(CoachCard.MayAgree(c, [oneRow, c]), "tafs cloud's yes");
        Assert.False(CoachCard.MayAgree(Served(""", "agreeable": false"""), [oneRow, c]), "tafs cloud's no");
        // A confirm without Agree is as it comes.
        var plain = Shown("""{"type": "confirm", "id": "mode", "options": [{"label": "Test", "value": "test"}]}""");
        Assert.True(CoachCard.MayAgree(plain, []));
    }
}
