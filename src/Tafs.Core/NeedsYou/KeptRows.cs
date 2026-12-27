namespace Tafs.Core.NeedsYou;

/// <summary>
/// A list that's read again and again while somebody reads it. A row is one with its key: one that's still there stays the very row
/// it was and takes what's new, so what they opened on it stays open and the page can hold on to it; the others come, go and move
/// around it. Never emptied and filled again.
/// </summary>
public static class KeptRows
{
    /// <summary>
    /// <paramref name="rows"/> made to stand as <paramref name="next"/>, in its order. <paramref name="move"/> moves a row between two
    /// places, where the list can do that by itself.
    /// </summary>
    public static void Show<TRow, TNew>(IList<TRow> rows, IReadOnlyList<TNew> next, Func<TRow, string> keyOf, Func<TNew, string> newKey,
        Func<TNew, TRow> make, Action<TRow, TNew> take, Action<int, int> move)
    {
        // Counted, since two may come under one key: as many stay as still come.
        var left = next.GroupBy(newKey).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        for (var i = 0; i < rows.Count;)
        {
            if (left.TryGetValue(keyOf(rows[i]), out var n) && n > 0)
            {
                left[keyOf(rows[i])] = n - 1;
                i++;
            }
            else rows.RemoveAt(i);
        }
        for (var at = 0; at < next.Count; at++)
        {
            var key = newKey(next[at]);
            var from = at;
            while (from < rows.Count && keyOf(rows[from]) != key) from++;
            if (from == rows.Count) rows.Insert(at, make(next[at]));
            else
            {
                if (from != at) move(from, at);
                take(rows[at], next[at]);
            }
        }
    }
}
