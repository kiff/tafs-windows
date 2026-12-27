namespace Tafs.Core.NeedsYou;

/// <summary>
/// A card as it stands in a page's window: its top from the window's, its height, and two questions that look all through it: whether the
/// keyboard's focus is in it, and whether its reader opened something on it. They're asked only of a card in sight, since a page may ask
/// at each step of a scroll.
/// </summary>
public readonly record struct CardInSight(double Top, double Height, Func<bool> Focused, Func<bool> Opened);

/// <summary>
/// Which card of a list stays where it is while the list is read again: the one somebody reads, wherever in the window it stands, and not
/// the one that happens to stand at the top. What comes in or goes above it moves the others.
/// </summary>
public static class ReadersPlace
{
    /// <summary>
    /// The card to hold, by its place in <paramref name="cards"/>: of those in sight, the one with the focus; else the first with something
    /// opened on it; else the first that's whole; else the first. None with no card in sight.
    /// </summary>
    public static int? Holds(IReadOnlyList<CardInSight> cards, double window)
    {
        var sight = Enumerable.Range(0, cards.Count)
            .Where(i => cards[i].Height > 0 && cards[i].Top < window && cards[i].Top + cards[i].Height > 0)
            .OrderBy(i => cards[i].Top).ToList();
        int? First(Func<CardInSight, bool> which) => sight.Where(i => which(cards[i])).Select(i => (int?)i).FirstOrDefault();
        return First(c => c.Focused()) ?? First(c => c.Opened()) ?? First(c => c.Top >= 0 && c.Top + c.Height <= window) ?? First(_ => true);
    }
}
