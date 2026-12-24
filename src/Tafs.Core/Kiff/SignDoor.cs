namespace Tafs.Core.Kiff;

/// <summary>What a screen's Approve does next, once KIFF refused to ask a phone.</summary>
public enum DoorAnswer
{
    /// <summary>The refusal passes: the phone can be asked again.</summary>
    AskPhone,
    /// <summary>No phone can be asked: Approve offers to add one, and nothing moves until it's done.</summary>
    AddPhone,
    /// <summary>KIFF doesn't take this act as an ask: the screen says where on the phone to do it.</summary>
    OnPhone,
    /// <summary>The tafs app on the phone doesn't draw this act yet: the screen says so, and where on the phone to do it.</summary>
    NotYet,
    /// <summary>This device signs it itself, and never as an ask.</summary>
    SignHere,
}

/// <summary>What follows a refused ask, the same on every screen that asks the phone.</summary>
public static class SignDoor
{
    /// <summary>
    /// What Approve does once KIFF refused the ask, by KIFF's own word for how it goes on. A PC it now reads as view only adds a
    /// phone, whatever word stands beside it: that one is about the ask itself, and not about the act. With no word KIFF couldn't tell, even for "no phone": nobody is sent to add one they may have, and it can be asked
    /// again.
    /// </summary>
    public static DoorAnswer After(AskRefused refused, GoOn goOn) => (refused, goOn) switch
    {
        (AskRefused.ViewOnly, _) => DoorAnswer.AddPhone,
        (AskRefused.NoPhone or AskRefused.NotAskable, GoOn.AddPhone) => DoorAnswer.AddPhone,
        (AskRefused.NoPhone or AskRefused.NotAskable, GoOn.OnPhone) => DoorAnswer.OnPhone,
        (AskRefused.NoPhone or AskRefused.NotAskable, GoOn.NotYet) => DoorAnswer.NotYet,
        (AskRefused.NoPhone or AskRefused.NotAskable, GoOn.Sign) => DoorAnswer.SignHere,
        _ => DoorAnswer.AskPhone,
    };
}
