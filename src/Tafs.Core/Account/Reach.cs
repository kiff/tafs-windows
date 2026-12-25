namespace Tafs.Core.Account;

/// <summary>
/// Whether there's internet, told from what Windows says and from who answers. Windows alone is believed neither way: some
/// offices' networks look like none to it and work, and a line that died a moment ago still looks fine.
/// </summary>
public static class Reach
{
    /// <param name="windows">Windows says there's internet.</param>
    /// <param name="doubted">A call of ours just didn't reach tafs cloud, so Windows' word isn't enough.</param>
    /// <param name="cloud">Whether tafs cloud answers, any answer.</param>
    /// <param name="kiff">
    /// Whether KIFF does: with Windows saying there's internet and KIFF answering, tafs cloud alone is away, and nobody is told
    /// that their internet is gone.
    /// </param>
    public static async Task<bool> HereAsync(bool windows, bool doubted, Func<Task<bool>> cloud, Func<Task<bool>> kiff)
    {
        if (windows && !doubted) return true;
        // Both at once: a dead line lets each run out its time, and somebody's message waits for the answer.
        var other = windows ? kiff() : Task.FromResult(false);
        return await cloud() || await other;
    }
}
