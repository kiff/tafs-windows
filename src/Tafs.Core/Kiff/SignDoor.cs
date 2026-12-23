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
}

/// <summary>What follows a refused ask, the same on every screen that asks the phone.</summary>
public static class SignDoor
{
    /// <summary>
    /// What Approve does once KIFF refused the ask: no phone to ask, or a PC it now reads as view only, adds a phone; an act it
    /// doesn't take is done on the phone. Any other refusal passes, and the phone can be asked again.
    /// </summary>
    public static DoorAnswer After(AskRefused refused) => refused switch
    {
        AskRefused.NoPhone or AskRefused.ViewOnly => DoorAnswer.AddPhone,
        AskRefused.NotAskable => DoorAnswer.OnPhone,
        _ => DoorAnswer.AskPhone,
    };
}
