using Tafs.Core.NeedsYou;

namespace Tafs.Core.Kiff;

/// <summary>What a screen's Approve does. A screen's words and buttons are the same in all four.</summary>
public enum DoorAnswer
{
    /// <summary>This PC signs it, with Windows Hello.</summary>
    SignHere,
    /// <summary>This PC can't sign, and KIFF takes the act as an ask: the phone that added this PC shows it and signs it.</summary>
    AskPhone,
    /// <summary>This PC can't sign and no phone can be asked: Approve offers to add one, and nothing moves until it's done.</summary>
    AddPhone,
    /// <summary>KIFF doesn't take this act as an ask: the screen says where on the phone to do it.</summary>
    OnPhone,
}

/// <summary>
/// The one place that decides what happens when a screen needs a signature (KIFF's asks, "one door"): the screen hands it the
/// act's request as the phone would be asked for it, and never chooses by itself.
/// </summary>
public static class SignDoor
{
    /// <summary>
    /// What Approve does for one act in <paramref name="session"/>. An act KIFF doesn't take, or one made in a form it refuses, is
    /// never asked: it's done on the phone. Whether a phone can be asked is KIFF's to say, so a paired PC asks and
    /// <see cref="After"/> reads the refusal.
    /// </summary>
    public static DoorAnswer For(KeptSession session, string method, string path, byte[] body)
    {
        if (HeldAnswers.Approves(session.Mode, session.PasskeyId)) return DoorAnswer.SignHere;
        if (Ask.Of(method, path, body) is null ||
            Asks.IsGrantApprove(method, path) && !Asks.GrantApproveAskable(path, session.Tenant, body))
            return DoorAnswer.OnPhone;
        return Asks.MayAsk(session) ? DoorAnswer.AskPhone : DoorAnswer.AddPhone;
    }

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
