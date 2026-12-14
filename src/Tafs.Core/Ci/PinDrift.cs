using System.Text.Json;

namespace Tafs.Core.Ci;

public sealed record DriftResult(bool Ok, TimeSpan Behind, int CommitsBehind, string Message);

/// <summary>
/// The drift check: the pin may not be more than 20 commits behind the shared repository's main, nor go more than 7 whole days
/// without a change main has (the days since the first commit past the pin), the same rule as the other desktop apps'.
/// </summary>
public static class PinDrift
{
    public const int MaxCommitsBehind = 20;
    public static readonly TimeSpan MaxTimeBehind = TimeSpan.FromDays(7);

    /// <summary>
    /// The drift check on GitHub's compare answer (<c>compare/{pin}...main</c>): main's commits past the pin
    /// (<c>ahead_by</c>), the first of them's date, and the pin's commits main doesn't have (<c>behind_by</c>).
    /// </summary>
    public static DriftResult FromCompare(JsonElement compare, DateTimeOffset now)
    {
        DateTimeOffset? first = compare.GetProperty("commits") is { ValueKind: JsonValueKind.Array } commits && commits.GetArrayLength() > 0
            ? commits[0].GetProperty("commit").GetProperty("committer").GetProperty("date").GetDateTimeOffset()
            : null;
        return Evaluate(first, now, compare.GetProperty("ahead_by").GetInt32(), compare.GetProperty("behind_by").GetInt32());
    }

    /// <param name="firstPastPin">When the first commit on main past the pin was made; none when main has none.</param>
    /// <param name="now">Now: how long this app has gone without that change is counted to it.</param>
    /// <param name="commitsBehind">How many commits main has beyond the pin.</param>
    /// <param name="notOnMain">How many commits the pin has that main doesn't (the compare's <c>behind_by</c>): a pin
    /// on a branch or a pull request's head is on no main, however few commits main has past it.</param>
    public static DriftResult Evaluate(DateTimeOffset? firstPastPin, DateTimeOffset now, int commitsBehind, int notOnMain = 0)
    {
        // A pin main doesn't hold isn't the shared words anyone reviewed and merged, so it never passes.
        if (notOnMain > 0)
            return new DriftResult(false, TimeSpan.Zero, commitsBehind,
                $"pin is on no main: it has {notOnMain} commit{(notOnMain == 1 ? "" : "s")} main doesn't. Pin a commit on main.");
        // A pin on main's tip is never behind, however old that tip is.
        if (commitsBehind <= 0)
            return new DriftResult(true, TimeSpan.Zero, 0, "pin is at main");

        // Not how old the pin is, nor how far apart it and main's tip are: one commit landing on main a minute ago fails nobody.
        var behind = firstPastPin is { } first && now > first ? now - first : TimeSpan.Zero;
        var problems = new List<string>();
        if (commitsBehind > MaxCommitsBehind)
            problems.Add($"{commitsBehind} commits behind (limit {MaxCommitsBehind})");
        // Whole days, as the other desktop apps count them: 7 days and 23 hours is still 7.
        if (behind.Days > MaxTimeBehind.Days)
            problems.Add($"{behind.TotalDays:0.#} days behind (limit {MaxTimeBehind.TotalDays:0})");

        return problems.Count == 0
            ? new DriftResult(true, behind, commitsBehind, $"{commitsBehind} commits, {behind.TotalDays:0.#} days behind: within limits")
            : new DriftResult(false, behind, commitsBehind, "pin has drifted: " + string.Join("; ", problems) + ". Bump shared-pin.json.");
    }
}
