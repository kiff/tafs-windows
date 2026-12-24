using Tafs.Core.Kiff;

namespace Tafs.Core.Coach;

/// <summary>
/// planque's grants as Coach's panel last read them, and the cards they were read for. A card that came after the reading isn't spoken
/// for by it: right after a sign-in the older one says "signed in, no tool chosen", and the new card would say that this device can't
/// approve. Until it's read again the card has no grant here, so it says that it's being read, and the list is asked for again.
/// </summary>
public sealed class GrantReads
{
    HashSet<(string, string?, string?, string?)> cards = [];
    int asked, taken;

    /// <summary>The account's grants, as last read; none before the first reading.</summary>
    public IReadOnlyList<PlanqueGrant>? All { get; private set; }

    /// <summary>That the list couldn't be read, the last time it was asked for.</summary>
    public bool Failed { get; private set; }

    /// <summary>A reading begins: its place among the others, for <see cref="Took"/>.</summary>
    public int Ask() => ++asked;

    /// <summary>
    /// What reading <paramref name="order"/> came to, made for <paramref name="readFor"/>, the cards in the thread when it began. One
    /// that ends after a newer one was taken is dropped, and so is an older one's failure. Whether it was taken.
    /// </summary>
    public bool Took(int order, IReadOnlyList<PlanqueGrant>? read, IEnumerable<CoachCard> readFor)
    {
        if (order <= taken) return false;
        if (read is null)
        {
            if (order == asked) Failed = true;
            return false;
        }
        (All, taken, cards, Failed) = (read, order, readFor.Select(Asks).ToHashSet(), false);
        return true;
    }

    /// <summary>The grant <paramref name="c"/> names; none for a card that waits on the person and came after the reading.</summary>
    public PlanqueGrant? For(CoachThread? thread, CoachCard c) =>
        c.Grant is not { } id || Older(thread, c) ? null : All?.FirstOrDefault(g => g.Id == id);

    /// <summary>Whether a card that waits needs the list read again: it came after the reading, or <see cref="ApprovalCard.GrantsBehind"/>.</summary>
    public bool Behind(CoachThread? thread) =>
        thread is not null && (ApprovalCard.GrantsBehind(thread, All) || thread.Shown.Any(s => s.Card.Grant is not null && Older(thread, s.Card)));

    /// <summary>Another conversation, or Try again: a failure is forgotten, and the list stays.</summary>
    public void ForgetFailure() => Failed = false;

    /// <summary>Another account: nothing read for the last one stays, and a reading of its still on the way is dropped.</summary>
    public void Forget() => (All, cards, Failed, taken) = (null, [], false, asked);

    /// <summary>A card and what it asks for: over another request, draft or version, the same card is another one.</summary>
    static (string, string?, string?, string?) Asks(CoachCard c) => (c.Id, c.Grant, c.Draft, c.DraftVersion);

    bool Older(CoachThread? thread, CoachCard c) =>
        c is { Waits: "owner", Kind: "approval" or "sign_in" } && !cards.Contains(Asks(c))
        && thread?.AnswerTo(c.Id) is null or { Failed: true } && !(thread is not null && ApprovalCard.Replaced(thread, c.Id));
}
