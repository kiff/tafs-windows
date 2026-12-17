using System.Globalization;
using Tafs.Core.Words;

namespace Tafs.Core.Coach;

/// <summary>A card of a kind this app can't draw, as it's said: that it's there, and "answer by" its time when it carries one.</summary>
public sealed record OtherDeviceLines(string Text, string? By);

/// <summary>
/// A card of a kind this app doesn't know (<see cref="CoachCard.Known"/>), as Android's <c>UnknownCard</c> (tafs#3607) and the Mac's:
/// never nothing while it waits, since it may wait on the person. While unanswered it says "This needs a newer tafs. Open it on
/// another device, or update the app." (<c>coach.card_other_device</c>) and, when it carries <c>expires</c>, "answer by" its time in
/// the account's zone, as a held call's row words it. Once answered, it's left out.
/// </summary>
public static class OtherDeviceCard
{
    /// <summary>Whether the card is one this app doesn't know that still waits: no answer recorded on it, none sent since it showed.</summary>
    public static bool Waits(CoachThread thread, ShownCard shown) =>
        !shown.Card.Known && shown.Answer is null && thread.AnswerTo(shown.Card.Id) is null;

    /// <summary>What it says, or none when it's a kind this app knows or it was answered.</summary>
    public static OtherDeviceLines? Of(WordBook w, CoachThread thread, ShownCard shown, TimeZoneInfo zone, DateTimeOffset? now = null) =>
        !Waits(thread, shown) ? null : new(w.Get("coach.card_other_device"),
            shown.Card.Expires is { } at
                ? w.Get("needs_you.answer_by", ("time", ChatTime.Deadline(at, now ?? DateTimeOffset.Now, zone, w)))
                : null);
}
