using System.Globalization;

namespace Tafs.Core.Kiff;

/// <summary>
/// What this PC says while its phone is asked (design/2026-12-15-computer-asks-phone.md, the computer's screen): the time left
/// to the ask's end, and one line once it ends, by the words' keys (<c>approval.ask_*</c>). The phone's name fills each line's
/// <c>{device}</c>, the countdown <c>{time}</c>.
/// </summary>
public static class AskLines
{
    /// <summary>How long KIFF keeps an ask open: no countdown shows more.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The time left to <paramref name="asked"/>'s end as minutes and seconds (<c>4:12</c>), the seconds rounded down, never below
    /// <c>0:00</c> and never past <see cref="Longest"/>. None for an end that isn't a time this app reads as one.
    /// </summary>
    public static string? Left(Asked asked, DateTimeOffset now)
    {
        if (!Asks.IsTime(asked.ExpiresAt) ||
            !DateTimeOffset.TryParse(asked.ExpiresAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var end))
            return null;
        var left = end - now;
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        if (left > Longest) left = Longest;
        var seconds = (long)Math.Floor(left.TotalSeconds);
        return string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}:{seconds % 60:00}");
    }

    /// <summary>
    /// The line for an ask that ended: approved, declined, no answer (expired), or, a device gone, that this PC can't approve.
    /// None while it's open, after this PC's own Cancel (the item goes back to its Send, still held), or for a word this app
    /// doesn't know, which is never shown as an end.
    /// </summary>
    public static string? EndKey(AskStatus status) => status switch
    {
        AskStatus.Done => "approval.ask_approved_on",
        AskStatus.Declined => "approval.ask_declined_on",
        AskStatus.Expired => "approval.ask_no_answer",
        AskStatus.Ended => CantApprove,
        _ => null,
    };

    /// <summary>"This device can't approve. Approve on another device signed in to your account."</summary>
    const string CantApprove = "approval.device_can_not_approve_approve";

    /// <summary>Whether "Ask again" follows the end: after a decline or no answer, never after an approval or a device gone.</summary>
    public static bool OffersAgain(AskStatus status) => status is AskStatus.Declined or AskStatus.Expired;

    /// <summary>
    /// The line for an ask KIFF didn't take, where it has its own: a pause, which only the phone lifts (no Ask again), or no phone
    /// to ask, which says this PC can't approve.
    /// </summary>
    public static string? RefusedKey(AskRefused refused) => refused switch
    {
        AskRefused.Paused => "approval.ask_paused",
        AskRefused.NoPhone => CantApprove,
        _ => null,
    };
}
