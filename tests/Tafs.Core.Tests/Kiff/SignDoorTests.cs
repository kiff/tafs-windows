using Tafs.Core.Kiff;

namespace Tafs.Core.Tests.Kiff;

[Part("pairing")]
public class SignDoorTests
{
    [Theory]
    [InlineData(AskRefused.NoPhone, DoorAnswer.AskPhone)]
    [InlineData(AskRefused.ViewOnly, DoorAnswer.AddPhone)]
    [InlineData(AskRefused.NotAskable, DoorAnswer.AskPhone)]
    [InlineData(AskRefused.AskOpen, DoorAnswer.AskPhone)]
    [InlineData(AskRefused.Paused, DoorAnswer.AskPhone)]
    [InlineData(AskRefused.StaleCapped, DoorAnswer.AskPhone)]
    [InlineData(AskRefused.Unavailable, DoorAnswer.AskPhone)]
    [InlineData(AskRefused.Other, DoorAnswer.AskPhone)]
    public void With_no_word_from_KIFF_nobody_is_sent_anywhere(AskRefused refused, DoorAnswer next) =>
        Assert.Equal(next, SignDoor.After(refused, GoOn.Unsaid));

    [Theory]
    [InlineData(GoOn.AddPhone, DoorAnswer.AddPhone)]
    [InlineData(GoOn.OnPhone, DoorAnswer.OnPhone)]
    [InlineData(GoOn.NotYet, DoorAnswer.NotYet)]
    [InlineData(GoOn.Sign, DoorAnswer.SignHere)]
    [InlineData(GoOn.Ask, DoorAnswer.AskPhone)]
    public void KIFFs_word_says_how_an_act_goes_on(GoOn word, DoorAnswer next)
    {
        Assert.Equal(next, SignDoor.After(AskRefused.NotAskable, word));
        Assert.Equal(next, SignDoor.After(AskRefused.NoPhone, word));
        // A refusal that passes is asked again, and a PC that only views adds a phone, whatever stands beside them.
        foreach (var passes in new[] { AskRefused.AskOpen, AskRefused.Paused, AskRefused.StaleCapped, AskRefused.Unavailable, AskRefused.Other })
            Assert.Equal(DoorAnswer.AskPhone, SignDoor.After(passes, word));
        Assert.Equal(DoorAnswer.AddPhone, SignDoor.After(AskRefused.ViewOnly, word));
    }
}
