using System.Text.Json;
using Tafs.Core.Coach;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// A confirm that agrees to rules offers Agree only where tafs cloud says it takes it (<c>agreeable</c>, served on each confirm
/// from the check its answer meets): nothing is agreed to unseen, and this PC keeps no copy of the check.
/// </summary>
[Part("coach")]
public class RulesAgreeTests
{
    const string Options = """[{"label": "Agree", "value": "agree"}, {"label": "Change them", "value": "change"}]""";

    static ShownCard Shown(string component) =>
        ShownCard.Read(JsonDocument.Parse($$"""{"at": "2026-12-05T14:03:25Z", "session": "s1", "run": "r1", "component": {{component}}}""").RootElement)!;

    static CoachCard Confirm(string agreeable) =>
        Shown($$"""{"type": "confirm", "id": "rules", "title": "Use these rules?", "agrees": "rules_list", "options": {{Options}}{{agreeable}}}""").Card;

    [Fact]
    public void Offers_Agree_only_where_tafs_cloud_says_it_takes_it()
    {
        var taken = Confirm(""", "agreeable": true""");
        Assert.Equal("rules_list", taken.Agrees);
        Assert.True(taken.OffersAgree);
        Assert.True(taken.Agreeable);
        Assert.True(CoachCard.AgreeTaken(taken));
        Assert.False(CoachCard.AgreeTaken(Confirm(""", "agreeable": false""")), "tafs cloud says it would refuse it");
        // Not said (a stream that couldn't read the chat yet, or a tafs cloud before the field): no Agree until a read says.
        var unsaid = Confirm("");
        Assert.Null(unsaid.Agreeable);
        Assert.False(CoachCard.AgreeTaken(unsaid), "tafs cloud didn't say");
    }

    [Fact]
    public void A_confirm_without_Agree_is_offered_as_it_comes()
    {
        var plain = Shown("""{"type": "confirm", "id": "mode", "options": [{"label": "Test", "value": "test"}, {"label": "Live", "value": "live"}]}""").Card;
        Assert.False(plain.OffersAgree);
        Assert.True(CoachCard.AgreeTaken(plain));
    }

    [Fact]
    public void An_agreeable_that_isnt_a_boolean_fails_the_card()
    {
        var bad = $$$"""{"at": "2026-12-05T14:03:25Z", "session": "s1", "run": "r1", "component": {"type": "confirm", "id": "rules", "agrees": "rules_list", "options": {{{Options}}}, "agreeable": "yes"}}""";
        Assert.Null(ShownCard.Read(JsonDocument.Parse(bad).RootElement)?.Card);
    }
}
