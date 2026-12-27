using System.Text.Json;
using Tafs.Core.Missions;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;
using static Tafs.Core.Missions.BriefPlace;

namespace Tafs.Core.Tests.Missions;

/// <summary>Your brief and Needs you share a row: which one stands there after a read, and never a swap under its reader.</summary>
[Part("home")]
public class BriefPlaceTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static CloudRead Sent(string json) => CloudRead.Of(JsonDocument.Parse(json).RootElement);

    const string OneDecision = """{"decisions":[{"id":"hold:ce_1","question":"Read inbox emails?","answers":[{"words":"Approve","answer":"approve"}],"ref":{"kind":"hold","id":"ce_1"}}]}""";

    [Fact]
    public void A_first_brief_leaves_needs_you_open_for_whoever_reads_it()
    {
        // As it was met: Needs you open with no brief, a taf's look comes in, and Home is read again for its name.
        var brief = After(null, Sent(OneDecision));
        Assert.NotNull(brief);
        Assert.Equal(Then.NeedsYouUnderIt, On(Open.NeedsYou, brief is not null));
    }

    [Fact]
    public void An_open_brief_stays_while_there_is_one_and_needs_you_comes_once_its_empty()
    {
        Assert.Equal(Then.Stays, On(Open.Brief, hasBrief: true));
        Assert.Equal(Then.NeedsYou, On(Open.Brief, hasBrief: false));
        Assert.Equal(Then.Stays, On(Open.NeedsYou, hasBrief: false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Another_page_on_that_row_isnt_touched(bool hasBrief) => Assert.Equal(Then.Stays, On(Open.Other, hasBrief));

    [Theory]
    [InlineData(0)]
    [InlineData(500)]
    [InlineData(503)]
    [InlineData(429)]
    public void A_brief_that_wasnt_read_isnt_a_brief_with_nothing_in_it(int status)
    {
        var last = After(null, Sent(OneDecision));
        Assert.Same(last, After(last, new CloudRead(null, "not read", status)));
        Assert.Null(After(null, new CloudRead(null, "not read", status)));
    }

    [Fact]
    public void An_answer_that_says_there_is_none_ends_it()
    {
        var last = After(null, Sent(OneDecision));
        Assert.Null(After(last, Sent("""{"decisions":[],"done":[]}""")));
        Assert.Null(After(last, CloudRead.Answered(En, 404, """{"error":"not_found"}""")));
    }

    [Fact]
    public void An_answer_that_isnt_a_brief_leaves_the_last_one()
    {
        var last = After(null, Sent(OneDecision));
        Assert.Same(last, After(last, Sent("[]")));
    }
}
