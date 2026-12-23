using Tafs.Core.Kiff;

namespace Tafs.Core.Tests.Kiff;

[Part("pairing")]
public class SignDoorTests
{
    [Theory]
    [InlineData(AskRefused.NoPhone, DoorAnswer.AddPhone)]
    [InlineData(AskRefused.ViewOnly, DoorAnswer.AddPhone)]
    [InlineData(AskRefused.NotAskable, DoorAnswer.OnPhone)]
    [InlineData(AskRefused.AskOpen, DoorAnswer.AskPhone)]
    [InlineData(AskRefused.Paused, DoorAnswer.AskPhone)]
    [InlineData(AskRefused.StaleCapped, DoorAnswer.AskPhone)]
    [InlineData(AskRefused.Unavailable, DoorAnswer.AskPhone)]
    [InlineData(AskRefused.Other, DoorAnswer.AskPhone)]
    public void A_refused_ask_adds_a_phone_goes_to_it_or_can_be_asked_again(AskRefused refused, DoorAnswer next) =>
        Assert.Equal(next, SignDoor.After(refused));
}
