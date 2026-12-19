using System.Text.Json;
using Tafs.Core.Coach;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// A confirm that agrees to rules offers Agree only where tafs cloud says the notice it names was drawn whole above it (its
/// served <c>agreeable</c>, the check it runs at Agree): nothing is agreed to unseen, and this PC keeps no copy of the check.
/// </summary>
[Part("coach")]
public class RulesAgreeTests
{
    const string Options = """[{"label": "Agree", "value": "agree"}, {"label": "Change them", "value": "change"}]""";

    static ShownCard Shown(string component, string at = "03:24", string session = "s1") =>
        ShownCard.Read(JsonDocument.Parse($$"""{"at": "2026-12-05T14:{{at}}Z", "session": "{{session}}", "run": "r1", "component": {{component}}}""").RootElement)!;

    const string Notice = """{"type": "notice", "id": "rules_list", "text": "Read messages", "rules": []}""";

    static ShownCard Confirm(string served) =>
        Shown($$"""{"type": "confirm", "id": "rules", "title": "Use these rules?", "agrees": "rules_list", "options": {{Options}}{{served}}}""", "03:25");

    const string Yes = """, "agreeable": true""";

    [Fact]
    public void ReadsTheNoticeAConfirmAgreesTo()
    {
        Assert.Equal("rules_list", Confirm("").Card.Agrees);
        Assert.True(Confirm("").Card.OffersAgree);
        Assert.True(Confirm(Yes).Card.Agreeable);
    }

    /// <summary>tafs cloud's yes, the notice here, offers Agree; its no, a word of another shape, or none doesn't.</summary>
    [Theory]
    [InlineData(Yes, true)]
    [InlineData(""", "agreeable": false""", false)]
    [InlineData(", \"agreeable\": \"yes\"", false)]
    [InlineData("", false)]
    public void OffersAgreeOnlyWhereTafsCloudSaysSo(string served, bool agrees)
    {
        var c = Confirm(served);
        Assert.Equal(agrees, CoachCard.MayAgree(c, [Shown(Notice, "03:22"), c]));
    }

    /// <summary>tafs cloud's yes with the notice not here (missing, in another session, after it, another id): no Agree.</summary>
    [Fact]
    public void OffersNoAgreeWhereItsNoticeIsntHere()
    {
        var c = Confirm(Yes);
        Assert.False(CoachCard.MayAgree(c, [c]));
        Assert.False(CoachCard.MayAgree(c, [Shown(Notice, "03:22", "s0"), c]));
        Assert.False(CoachCard.MayAgree(c, [c, Shown(Notice, "03:26")]));
        Assert.False(CoachCard.MayAgree(c, [Shown(Notice.Replace("rules_list", "rules-0"), "03:22"), c]));
    }

    [Fact]
    public void AConfirmWithoutAgreeIsAsItComes()
    {
        var plain = Shown("""{"type": "confirm", "id": "mode", "options": [{"label": "Test", "value": "test"}, {"label": "Live", "value": "live"}]}""");
        Assert.False(plain.Card.OffersAgree);
        Assert.True(CoachCard.MayAgree(plain, []));
    }

    [Fact]
    public void AnAgreesOfAnotherShapeFailsTheCard() =>
        Assert.Null(ShownCard.Read(JsonDocument.Parse($$$"""{"at": "2026-12-05T14:03:25Z", "session": "s1", "run": "r1", "component": {"type": "confirm", "id": "rules", "agrees": 3, "options": {{{Options}}}}}""").RootElement));
}
