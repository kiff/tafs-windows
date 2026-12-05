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
    const string Notice = """{"type": "notice", "id": "rules_list", "title": "Your rules", "text": "Refund up to €5 each, €20 a day. Anything over waits for you."}""";
    const string Bare = """{"type": "notice", "id": "rules_list", "title": "Your rules"}""";
    const string Confirm = $$"""{"type": "confirm", "id": "rules", "title": "Use these rules?", "agrees": "rules_list", "options": {{Options}}}""";

    static ShownCard Shown(string component, string at = "03:24", string session = "s1") =>
        ShownCard.Read(JsonDocument.Parse($$"""{"at": "2026-12-05T14:{{at}}Z", "session": "{{session}}", "run": "r1", "component": {{component}}}""").RootElement)!;

    static ShownCard TheConfirm => Shown(Confirm, "03:25");

    [Fact]
    public void ReadsTheNoticeAConfirmAgreesTo()
    {
        Assert.Equal("rules_list", TheConfirm.Card.Agrees);
        Assert.True(TheConfirm.Card.OffersAgree);
        Assert.True(Shown(Notice).Card.ShowsRules);
        Assert.False(Shown(Bare).Card.ShowsRules);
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
