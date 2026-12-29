using Tafs.Core.NeedsYou;

namespace Tafs.App;

/// <summary>
/// Who's answering the held calls on this PC and how it answers them (the iPad's <c>mayAnswerHolds</c>, <c>canAnswer</c>,
/// <c>canManageCards</c>, <c>unanswerable</c> and the cards being sent), for the card's answers.
/// </summary>
/// <param name="MayAnswerHolds">Whether the person answers held calls; null until their rights were read, when no answer is drawn.</param>
/// <param name="CanAnswer">Whether this PC answers the call: KIFF's hold with its version, the tenant and the device key.</param>
/// <param name="Approves">A passkey session with this PC's own passkey: Approve once and Extra room.</param>
/// <param name="Lasting">KIFF's lasting refusal for a hold, by its id.</param>
/// <param name="Sending">The holds whose answer is on its way.</param>
/// <param name="OffersAllow">Whether the card offers "Allow this from now on" (<see cref="HoldAllow.Offers"/>).</param>
/// <param name="MayImprove">Whether this person may improve the call's taf in Coach (the iPad's <c>mayImproveInCoach</c>):
/// they manage it and may use Coach. "Change the limit in Coach mode" shows only then.</param>
/// <param name="AskOf">While this PC can't approve, a held call's ask of the phone (design/2026-12-15-computer-asks-phone.md):
/// none for a session that may not ask (<see cref="Tafs.Core.Kiff.Asks.MayAsk"/>), and for one that may, the call's ask or
/// none yet. Null for a session that may not ask at all.</param>
/// <param name="Added">Whether a phone added this PC: an answer it can't sign or ask for is then done on that phone.</param>
sealed record HeldAnswering(bool? MayAnswerHolds, Func<HeldCall, bool> CanAnswer, bool Approves, bool ManagesCards,
    IReadOnlyDictionary<string, string> Lasting, IReadOnlySet<string> Sending, Func<HeldCall, bool> OffersAllow,
    Func<HeldCall, bool>? MayImprove = null, Func<HeldCall, Tafs.Core.Kiff.HeldAsk?>? AskOf = null, bool Added = false)
{
    /// <summary>The phone its person picked for a call whose ask ran out, kept until that ask is sent on. None where nothing can be asked.</summary>
    public Func<HeldCall, Tafs.Core.Kiff.OtherPhone, bool>? PickPhone { get; init; }

    /// <summary>Signed out, or the sample: nothing is sent. The sample's calls show the answers, as the iPad's, with the gate for approving.</summary>
    public static readonly HeldAnswering None = new(true, call => call.KiffId is null, false, false, new Dictionary<string, string>(), new HashSet<string>(),
        _ => false);
}
