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

    static CoachCard Confirm(string served) =>
        Shown($$"""{"type": "confirm", "id": "rules", "title": "Use these rules?", "agrees": "rules_list", "options": {{Options}}{{served}}}""", "03:25").Card;

    [Fact]
    public void ReadsTheNoticeAConfirmAgreesTo()
    {
        Assert.Equal("rules_list", Confirm("").Agrees);
        Assert.True(Confirm("").OffersAgree);
    }

    /// <summary>tafs cloud's yes offers Agree; its no, a word of another shape, or none doesn't.</summary>
    [Theory]
    [InlineData(""", "agreeable": true""", true)]
    [InlineData(""", "agreeable": false""", false)]
    [InlineData(", \"agreeable\": \"yes\"", false)]
    [InlineData("", false)]
    public void OffersAgreeOnlyWhereTafsCloudSaysSo(string served, bool agrees) => Assert.Equal(agrees, Confirm(served).MayAgree);

    [Fact]
    public void AConfirmWithoutAgreeIsAsItComes()
    {
        var plain = Shown("""{"type": "confirm", "id": "mode", "options": [{"label": "Test", "value": "test"}, {"label": "Live", "value": "live"}]}""").Card;
        Assert.False(plain.OffersAgree);
        Assert.True(plain.MayAgree);
    }

    [Fact]
    public void AnAgreesOfAnotherShapeFailsTheCard() =>
        Assert.Null(ShownCard.Read(JsonDocument.Parse($$$"""{"at": "2026-12-05T14:03:25Z", "session": "s1", "run": "r1", "component": {"type": "confirm", "id": "rules", "agrees": 3, "options": {{{Options}}}}}""").RootElement));
}
