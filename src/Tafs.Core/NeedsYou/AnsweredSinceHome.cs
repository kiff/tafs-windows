namespace Tafs.Core.NeedsYou;

/// <summary>
/// The Needs you rows answered since Home's count was read, so every count that included one drops with it once the server
/// confirms the answer (the sidebar's, the Overview's line), never waiting for the next Home read. A row is kept by its kind
/// and id ("held:ce_1", "coach:s_2"), and goes once a Home read that began after its answer lands: that read's count no
/// longer has it. A read that began before the answer may still count it, so it leaves the row.
/// </summary>
public sealed class AnsweredSinceHome
{
    readonly Dictionary<string, long> rows = [];
    long tick;

    /// <summary>How many rows Home's count, as last read, may still include.</summary>
    public int Count => rows.Count;

    /// <summary>A row the server confirmed answered (held, set aside, done): counted until a later Home read.</summary>
    public void Answered(string key) => rows[key] = ++tick;

    /// <summary>Marks a Home read's start: what <see cref="HomeRead"/> is given when that read lands.</summary>
    public long ReadStarts() => tick;

    /// <summary>A Home read that began at <paramref name="started"/> landed: the rows answered before it are in its count.</summary>
    public void HomeRead(long started)
    {
        foreach (var key in rows.Where(r => r.Value <= started).Select(r => r.Key).ToList()) rows.Remove(key);
    }

    /// <summary>A sign-out or another session: nothing is kept from the last one.</summary>
    public void Clear() => rows.Clear();
}
