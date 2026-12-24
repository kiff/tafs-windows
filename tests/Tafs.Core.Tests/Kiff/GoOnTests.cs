using Tafs.Core.Kiff;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Kiff;

/// <summary>KIFF's word for how a person goes on with a request nobody signed, as tafs cloud passes it on.</summary>
[Part("pairing")]
public class GoOnTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    [Theory]
    [InlineData("sign", GoOn.Sign)]
    [InlineData("ask", GoOn.Ask)]
    [InlineData("add_phone", GoOn.AddPhone)]
    [InlineData("not_yet", GoOn.NotYet)]
    [InlineData("on_phone", GoOn.OnPhone)]
    [InlineData("done", GoOn.Unsaid)]
    public void A_refusal_of_tafs_clouds_carries_KIFFs_word(string word, GoOn how)
    {
        var read = CloudRead.Refused(En, 403, "{\"code\":\"approval_required\",\"words\":\"Approve it first.\",\"go_on\":\"" + word + "\"}");
        Assert.Equal(how, read.GoOn);
        // What the person reads stays tafs cloud's, whatever the word.
        Assert.Equal("Approve it first.", read.Why);
    }

    [Theory]
    [InlineData("{\"code\":\"halted\",\"words\":\"This taf is halted.\"}")]
    [InlineData("{\"go_on\":true}")]
    [InlineData("not json")]
    [InlineData("")]
    public void With_no_word_nothing_is_offered(string body) => Assert.Equal(GoOn.Unsaid, CloudRead.Refused(En, 403, body).GoOn);

    [Fact]
    public void An_answer_and_a_server_not_reached_carry_none()
    {
        Assert.Equal(GoOn.Unsaid, CloudRead.Answered(En, 200, "{\"go_on\":\"ask\"}").GoOn);
        Assert.Equal(GoOn.Unsaid, CloudRead.Unreached(En).GoOn);
    }
}
