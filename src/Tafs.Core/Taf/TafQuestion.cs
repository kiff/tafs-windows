using System.Text.Json.Nodes;
using Tafs.Core.Coach;
using Tafs.Core.Words;

namespace Tafs.Core.Taf;

/// <summary>
/// A taf's own question for the person its run acts for (kiff/agents' <c>ask_owner</c>, tafs docs/chat.md "A taf's question"),
/// as Android's <c>AskOwnerCard</c>: drawn in the taf's own chat, its words and its choices the taf's. A choice answers it on the
/// taf's card route with the question's own chat; with choices or none, a message typed in that chat answers it too, and the run
/// goes on where it stopped. It's words, never an approval: nothing here signs, and answering it widens nothing.
/// </summary>
public static class TafQuestion
{
    /// <summary>The card's kind, as kiff/agents names it.</summary>
    public const string Kind = "ask_owner";

    /// <summary>The thread's questions, in its order; none from a thread without them.</summary>
    public static IReadOnlyList<ShownCard> Of(CoachThread thread) => thread.Shown.Where(c => c.Card.Kind == Kind).ToList();

    /// <summary>
    /// How it was answered, in kiff/agents' words, once the thread records an answer: words when it gave some, "" when it gave
    /// none. None while it waits.
    /// </summary>
    public static string? Answered(ShownCard card) => card.Answer is { } a ? a.Words.Trim() : null;

    /// <summary>
    /// The question a typed line answers (<c>answers: {run, card}</c> on the message), as every app reads it: walking back
    /// from the box past the person's own lines, the first thing from the taf must be its own question, still waiting. The
    /// taf's side is everything it drew: its messages, its cards, its result cards, its cards for Coach and its questions that
    /// ran out (<paramref name="alsoDrawn"/>, when each was drawn). A held call of this taf that waits counts too; with no
    /// time of its own to place it by, any such call names nothing (<paramref name="heldWaits"/>). None otherwise, and the
    /// line goes to the chat as any other. tafs cloud and the engine check it again, so a question drawn since is never
    /// answered by it.
    /// </summary>
    public static (string Run, string Card)? AnsweredBy(CoachThread thread, IEnumerable<DateTimeOffset>? alsoDrawn = null, bool heldWaits = false)
    {
        if (heldWaits || thread.Shown.Count == 0) return null;
        var last = thread.Shown.MaxBy(c => c.FirstAt)!;
        if (last.Card.Kind != Kind || last.Answer is not null || last.Run.Length == 0 || last.Card.Id.Length == 0) return null;
        var tafsSide = thread.Messages.Where(m => m.From is ChatFrom.Taf or ChatFrom.Voice).Select(m => m.At)
            .Concat(thread.AskCoach.Select(a => a.At)).Concat(thread.LoopCards.Select(l => l.At)).Concat(thread.Results.Select(r => r.At))
            .Concat(alsoDrawn ?? []);
        return tafsSide.Any(at => at > last.FirstAt) ? null : (last.Run, last.Card.Id);
    }

    /// <summary>Its choices: one button each, in the taf's own labels; none for a question answered in words.</summary>
    public static IReadOnlyList<CardChoice> Choices(ShownCard card) =>
        (card.Card.Options ?? []).Where(o => ServedWords.Shows(o.Label) && o.Value.Length > 0).ToList();

    /// <summary>
    /// A choice's answer, as Android's <c>AppModel.answerCard</c>: the option's value to the taf's own route
    /// (<c>POST /v1/tafs/{id}/components/{card}/answer</c>) with the question's own chat, which kiff/agents takes it only from.
    /// None once it's answered, for a value it doesn't offer, or for a question with no chat to send it with.
    /// </summary>
    public static (string Path, byte[] Body)? Answer(string taf, ShownCard card, string value)
    {
        if (card.Card.Kind != Kind || card.Answer is not null || card.Session.Length == 0 || !Choices(card).Any(o => o.Value == value)) return null;
        var body = new JsonObject { ["answer"] = value, ["session"] = card.Session };
        return ($"/v1/tafs/{CloudRead.PathPart(taf)}/components/{CloudRead.PathPart(card.Card.Id)}/answer",
            System.Text.Encoding.UTF8.GetBytes(body.ToJsonString()));
    }
}
