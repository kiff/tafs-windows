using System.Text.Json;
using Tafs.Core.Account;

namespace Tafs.Core.Tests.Account;

/// <summary>What somebody may do: listed, none listed, and not read, each its own answer.</summary>
[Part("account")]
public class RightsTests
{
    static Rights Me(string capabilities) => Rights.Of(JsonDocument.Parse(
        $$"""{"tenant_id":"t_1","tenant_slug":"acme"{{capabilities}}}""").RootElement)!;

    [Fact]
    public void Rights_are_those_listed_and_all_where_none_is()
    {
        var answers = Me(""","capabilities":["holds.answer","tafs.use"]""");
        Assert.Equal((true, true, false, false), (answers.IsRead, answers.AnswersHolds, answers.ManagesCards, answers.MayStop));
        var manages = Me(""","capabilities":["cards.manage"]""");
        Assert.Equal((false, true, true), (manages.AnswersHolds, manages.ManagesCards, manages.MayStop));
        var none = Me(""","capabilities":[]""");
        Assert.Equal((false, false, false), (none.AnswersHolds, none.ManagesCards, none.MayStop));
        foreach (var unlisted in new[] { Me(""), Me(""","capabilities":null""") })
            Assert.Equal((true, true, true), (unlisted.AnswersHolds, unlisted.ManagesCards, unlisted.MayStop));
    }

    /// <summary>
    /// Attack: the first read of the account fails, and somebody whose answers KIFF refuses is shown Approve and alerts. Not read is
    /// none of them; only what stops a taf stays, since a failed read never takes the brake away.
    /// </summary>
    [Fact]
    public void Rights_that_werent_read_are_none_but_to_stop_a_taf()
    {
        Assert.Equal((false, false, false, true), (Rights.NotRead.IsRead, Rights.NotRead.AnswersHolds, Rights.NotRead.ManagesCards, Rights.NotRead.MayStop));
        Assert.Null(Rights.NotRead.Listed);
        Assert.Null(Rights.Of(null));
        Assert.Null(Rights.Of(JsonDocument.Parse("""{"error":"try again"}""").RootElement));
    }
}
