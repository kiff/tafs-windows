namespace Tafs.Core.Coach;

/// <summary>
/// What an app keeps for a card of a conversation: by the card's key there (<see cref="ShownCard.Ref"/>), since a card's id is
/// unique in its own conversation alone. So a new conversation's card never carries what was said of another's with the same id,
/// and what's still under way for a card stands when its conversation is opened again.
/// </summary>
public sealed class KeptByCard<T>
{
    readonly Dictionary<string, T> kept = new(StringComparer.Ordinal);

    static string Key(CoachThread? thread, string card) => thread?.CardRef(card) ?? "#" + card;

    public T? Of(CoachThread? thread, string card) => kept.GetValueOrDefault(Key(thread, card));
    public bool Has(CoachThread? thread, string card) => kept.ContainsKey(Key(thread, card));
    public void Keep(CoachThread? thread, string card, T what) => kept[Key(thread, card)] = what;
    public void Forget(CoachThread? thread, string card) => kept.Remove(Key(thread, card));
    public void Clear() => kept.Clear();
}
