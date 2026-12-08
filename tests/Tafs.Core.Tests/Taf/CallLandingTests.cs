using Tafs.Core.Taf;

namespace Tafs.Core.Tests.Taf;

/// <summary>After a call, the taf's chat lands at its newest, as on Android and the iPhone.</summary>
[Part("record")]
public class CallLandingTests
{
    [Fact]
    public void After_a_call_the_chat_lands_at_its_newest_even_when_the_person_had_scrolled_up()
    {
        var landing = new CallLanding();
        landing.CallEnded();
        Assert.True(landing.Take(atEnd: false));
    }

    [Fact]
    public void The_call_counts_once_then_the_usual_rule_holds()
    {
        var landing = new CallLanding();
        landing.CallEnded();
        Assert.True(landing.Take(atEnd: false));
        // The next showing (a run's answer coming in) leaves a person who scrolled up where they are.
        Assert.False(landing.Take(atEnd: false));
        Assert.True(landing.Take(atEnd: true));
    }

    [Fact]
    public void With_no_call_only_a_person_already_at_the_end_follows_it()
    {
        var landing = new CallLanding();
        Assert.False(landing.Take(atEnd: false));
        Assert.True(landing.Take(atEnd: true));
    }
}
