namespace Tafs.Core.Missions;

/// <summary>
/// Held calls that are over, by KIFF's own list, while a read of the brief may still name them (<see cref="BriefPlace.Without"/>): the
/// list had them and, read again whole, hasn't.
/// </summary>
public sealed class CallsOver
{
    /// <summary>The calls of the last list that was read whole, and those seen since.</summary>
    HashSet<string> known = new(StringComparer.Ordinal);

    readonly HashSet<string> over = new(StringComparer.Ordinal);

    public IReadOnlySet<string> Ids => over;

    /// <summary>
    /// KIFF's list, read again; those that are over since. None while a call on it couldn't be read (<paramref name="unread"/>), since it
    /// may be any that's missing: that's told at the next whole list. One that's on the list again waits again.
    /// </summary>
    public IReadOnlyList<string> Read(IEnumerable<string?> list, int unread)
    {
        var now = list.OfType<string>().ToHashSet(StringComparer.Ordinal);
        over.ExceptWith(now);
        if (unread > 0)
        {
            known.UnionWith(now);
            return [];
        }
        var gone = known.Where(id => !now.Contains(id)).ToList();
        known = now;
        over.UnionWith(gone);
        return gone;
    }

    /// <summary>Another account: nothing of the last one's is kept.</summary>
    public void Forget()
    {
        known.Clear();
        over.Clear();
    }
}
