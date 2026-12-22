using System.Text;
using Tafs.Core.Kiff;
using Tafs.Core.SignIn;

namespace Tafs.Core.Tests.Kiff;

[Part("pairing")]
public class SignDoorTests
{
    const string Confirm = "/v1/me/agent-drafts/d_1/confirm";
    static readonly byte[] Body = Encoding.UTF8.GetBytes("{}");

    static KeptSession Kept(ApprovalMode mode, string? device = "d1", string? passkey = null) =>
        KeptSession.Of(DeviceSignIn.Api, "token", "t1", "s1", device, mode, TimeSpan.FromDays(90),
            new(2026, 12, 22, 20, 0, 0, TimeSpan.Zero), "tafs device key") with { PasskeyId = passkey };

    [Fact]
    public void A_computer_that_can_sign_signs_here() =>
        Assert.Equal(DoorAnswer.SignHere, SignDoor.For(Kept(ApprovalMode.Passkey, passkey: "p1"), "POST", Confirm, Body));

    [Theory]
    [InlineData(ApprovalMode.View)]
    [InlineData(ApprovalMode.Key)]
    [InlineData(ApprovalMode.Phone)]
    [InlineData(ApprovalMode.Passkey)] // a passkey session whose own passkey isn't kept on this PC
    public void A_computer_that_cant_sign_asks_the_phone(ApprovalMode mode) =>
        Assert.Equal(DoorAnswer.AskPhone, SignDoor.For(Kept(mode), "POST", Confirm, Body));

    [Fact]
    public void A_computer_no_phone_added_adds_one_first()
    {
        Assert.Equal(DoorAnswer.AddPhone, SignDoor.For(Kept(ApprovalMode.View, device: null), "POST", Confirm, Body));
        Assert.Equal(DoorAnswer.AddPhone, SignDoor.After(AskRefused.NoPhone));
        Assert.Equal(DoorAnswer.AddPhone, SignDoor.After(AskRefused.ViewOnly));
    }

    [Fact]
    public void An_act_KIFF_never_takes_as_an_ask_is_done_on_the_phone()
    {
        foreach (var r in Asks.NeverAskable)
            Assert.Equal(DoorAnswer.OnPhone, SignDoor.For(Kept(ApprovalMode.Phone), r.Method,
                r.Path.Replace("{id}", "x1").Replace("{subject}", "x2"), []));
        // One KIFF has no row for, and one in a form KIFF refuses.
        Assert.Equal(DoorAnswer.OnPhone, SignDoor.For(Kept(ApprovalMode.Phone), "POST", "/v1/halt/resume", Body));
        Assert.Equal(DoorAnswer.OnPhone, SignDoor.For(Kept(ApprovalMode.Phone), "POST", "/v1/me/card-exceptions/c_1/approve-once", Body));
        Assert.Equal(DoorAnswer.OnPhone, SignDoor.After(AskRefused.NotAskable));
    }

    [Fact]
    public void Another_accounts_grant_is_never_asked()
    {
        var body = Asks.GrantApproveBody(new string('a', 64), null)!;
        Assert.Equal(DoorAnswer.AskPhone, SignDoor.For(Kept(ApprovalMode.Phone), "POST", "/v1/accounts/t1/grants/grt_AAAAAAAAAAAAAAAA/approve", body));
        Assert.Equal(DoorAnswer.OnPhone, SignDoor.For(Kept(ApprovalMode.Phone), "POST", "/v1/accounts/t2/grants/grt_AAAAAAAAAAAAAAAA/approve", body));
    }

    [Theory]
    [InlineData(AskRefused.AskOpen)]
    [InlineData(AskRefused.Paused)]
    [InlineData(AskRefused.StaleCapped)]
    [InlineData(AskRefused.Unavailable)]
    [InlineData(AskRefused.Other)]
    public void A_refusal_that_passes_leaves_the_phone_to_ask_again(AskRefused refused) =>
        Assert.Equal(DoorAnswer.AskPhone, SignDoor.After(refused));
}
