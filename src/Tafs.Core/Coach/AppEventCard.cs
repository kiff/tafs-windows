using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Coach;

/// <summary>
/// Coach's app-event card (approvals in Coach): once a version is live, one card for each app event it still waits on,
/// <c>{type: "app_event", taf_id, version, trigger}</c>, so the person approves it where they are. Everything it shows is the
/// live dial's: the stop's label and words, and whether it's approved; Approve is the dial's own approval. A card whose version
/// isn't the live one any more approves nothing.
/// </summary>
public static class AppEventCard
{
    /// <summary>The card's answers, as tafs cloud takes them: approved once the dial's approval went through, declined for Not now.</summary>
    public const string Approved = "approved", Declined = "declined";

    /// <summary>
    /// The stop the card is drawn from: the live dial's app event named by the card's <c>trigger</c>, only while the dial's live
    /// version is the card's. None when the card names no version or stop, the live version is another, or the stop isn't
    /// there: a newer dial replaced it, and nothing is approved from it.
    /// </summary>
    public static KnobItem? Stop(TafKnob knob, CoachCard c) =>
        c is { Kind: "app_event", Version: { } version, Trigger: { } trigger } && knob.Version == version
            ? knob.AppEvents.FirstOrDefault(i => i.Id == trigger) : null;

    /// <summary>The card's answered line: Approved or Declined in the person's language, else the answer as recorded; none unanswered.</summary>
    public static string? Outcome(WordBook w, CoachThread thread, string id) => thread.AnswerTo(id) switch
    {
        null => null,
        { Text: Approved } => w.Get("coach.answer.approved_short"),
        { Text: Declined } => w.Get("coach.answer.declined_short"),
        { Text: CardReply.Noted } noted => noted.NotedLine(w),
        var other => other.Text,
    };

    /// <summary>
    /// What stands where Approve would, on a PC that can't approve an event: that it's done on the phone, and in which place there
    /// (<paramref name="place"/>, a word key). Only for whoever manages the taf: a phone gives nobody else its Approve either, so
    /// they're told nothing.
    /// </summary>
    public static string? OnPhone(WordBook w, bool manages, string place) =>
        manages ? w.Get("approval.go_on_on_phone", ("place", w.Get(place))) : null;
}
