using Tafs.Core.Approvals;
using Tafs.Core.Kiff;
using Tafs.Core.SignIn;

namespace Tafs.Core.Tests.SignIn;

/// <summary>What waited for a yes goes on after a phone is added, for the same person alone.</summary>
[Part("pairing")]
public class WaitedYesTests
{
    static KeptSession Session(string token, string tenant, string subject) =>
        new("https://kiff.example", token, tenant, subject, "dev_1", default(ApprovalMode), DateTimeOffset.UnixEpoch, "key-" + token);

    static readonly WaitedYes Waited = WaitedYes.In(Session("before", "tenant-a", "person-a"), "Office paper", "conversation-1");

    [Fact]
    public void It_goes_on_in_the_new_session_of_the_same_person() =>
        Assert.True(Waited.GoesOnIn(Session("after", "tenant-a", "person-a")));

    [Theory]
    [InlineData("tenant-b", "person-a")]
    [InlineData("tenant-a", "person-b")]
    [InlineData("tenant-b", "person-b")]
    public void A_phone_of_another_account_or_person_drops_it(string tenant, string subject) =>
        Assert.False(Waited.GoesOnIn(Session("after", tenant, subject)));

    [Fact]
    public void Signed_out_it_goes_nowhere() => Assert.False(Waited.GoesOnIn(null));
}
