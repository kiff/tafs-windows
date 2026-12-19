using System.Text.Json;
using Tafs.Core.Coach;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// A confirm that agrees to rules offers Agree only under the rules notice it names, drawn in the same session at or before
/// it with words, as Android's RulesNoticeTest (<c>agreedNoticeShown</c>), the Mac and the iPhone: nothing is agreed to unseen.
/// </summary>
[Part("coach")]
public class RulesAgreeTests
{
    const string Options = """[{"label": "Agree", "value": "agree"}, {"label": "Change them", "value": "change"}]""";
    const string Rule = """{"tool": "refund", "over": "ask"}""";
    const string Notice = $$"""{"type": "notice", "id": "rules_list", "title": "Your rules", "text": "Refunds up to €5 each go without asking.\nAnything over waits for you.", "rules": [{{Rule}}, {{Rule}}]}""";
    const string Bare = $$"""{"type": "notice", "id": "rules_list", "title": "Your rules", "rules": [{{Rule}}]}""";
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
        Assert.True(Shown(Notice).Card.ShowsRules);
        Assert.False(Shown(Bare).Card.ShowsRules);
    }

    /// <summary>The shared check at Agree (tafs cloud's, and every app's): a rules list, a row for each rule, and a row at least.</summary>
    [Theory]
    [InlineData("Read your Outlook mail, and only read it:", 2, false)] // the owner's notice: a lead-in, its two rules' lines dropped
    [InlineData("Read your Outlook mail:\nRead messages\nRead folders", 2, true)]
    [InlineData("A line\r\n\r\nAnother", 2, true)] // empty rows don't count, Windows line breaks do
    [InlineData("A line\n   \n", 2, false)]
    [InlineData("Lines\nmore\nthan rules", 1, true)] // KIFF's disclosure line has no rule of its own
    [InlineData("It only answers from its door.", 0, true)] // rules: [] is a taf with no tools: its words are what's agreed
    [InlineData("  ", 0, false)]
    [InlineData("\u200B", 0, false)] // a row of only characters that draw nothing is no row (table B, B2g/B2h)
    [InlineData("Read messages\n\u2060\uFEFF \u200E", 2, false)]
    public void ShowsRulesOnlyWithARowForEachRule(string text, int rules, bool shows)
    {
        var list = string.Join(", ", Enumerable.Repeat(Rule, rules));
        var card = Shown($$"""{"type": "notice", "id": "rules_list", "text": {{JsonSerializer.Serialize(text)}}, "rules": [{{list}}]}""").Card;
        Assert.Equal(shows, card.ShowsRules);
    }

    [Fact]
    public void ANoticeWithNoRulesListShowsNoRules()
    {
        Assert.Null(Shown("""{"type": "notice", "id": "rules_list", "text": "Refund up to €5 each."}""").Card.Rules);
        Assert.False(Shown("""{"type": "notice", "id": "rules_list", "text": "Refund up to €5 each."}""").Card.ShowsRules);
        Assert.False(Shown("""{"type": "notice", "id": "rules_list", "text": "Refund up to €5 each.", "rules": "two"}""").Card.ShowsRules);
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
}
