using Tafs.Core.Taf;

namespace Tafs.Core.Missions;

/// <summary>
/// Which of the two stands on Needs you's row, Your brief or Needs you, once the brief is read again. A page that somebody has
/// open is theirs: a read never puts the other one in its place while there's something on it, and their own click does.
/// </summary>
public static class BriefPlace
{
    public enum Open { Other, NeedsYou, Brief }

    public enum Then
    {
        /// <summary>The page stays as it is.</summary>
        Stays,

        /// <summary>A first brief came while Needs you is read: Needs you stays, as if opened from the brief, until another screen is chosen.</summary>
        NeedsYouUnderIt,

        /// <summary>The brief that's open has nothing left in it: Needs you comes in its place.</summary>
        NeedsYou,
    }

    /// <summary>
    /// The brief after a read: the one that was sent; none where it has nothing in it, or this account has none (404). One that
    /// couldn't be read says nothing about it, so the last one stays.
    /// </summary>
    public static Brief? After(Brief? last, CloudRead read)
    {
        if (read.Answer is not { } json) return read.Status == 404 ? null : last;
        return Brief.Read(json) is not { } sent ? last : sent.Empty ? null : sent;
    }

    /// <summary>
    /// Whether a label the brief is narrowed to has nothing left: that says nothing of the others, so the whole brief is read, and its
    /// labels are found again.
    /// </summary>
    public static bool RanEmpty(string? label, CloudRead read) => label is not null && read.Answer is { } json && Brief.Read(json) is { Empty: true };

    /// <summary>
    /// The held calls <paramref name="brief"/> asks about that are over: KIFF's list had them and, read again, hasn't. None while a call
    /// on that list couldn't be read (<paramref name="unread"/>), since it may be that one.
    /// </summary>
    public static IReadOnlyList<string> Over(Brief? brief, IEnumerable<string?> before, IEnumerable<string?> now, int unread)
    {
        if (brief is null || unread > 0) return [];
        var (was, still) = (before.ToHashSet(StringComparer.Ordinal), now.ToHashSet(StringComparer.Ordinal));
        return brief.Decisions.Select(CallOf).OfType<string>().Where(id => was.Contains(id) && !still.Contains(id)).ToList();
    }

    /// <summary><paramref name="brief"/> without what it asks about calls that are over: it was made before their answer.</summary>
    public static Brief? Without(Brief? brief, IReadOnlySet<string> over) =>
        brief is null || !brief.Decisions.Any(d => CallOf(d) is { } id && over.Contains(id)) ? brief
        : brief with { Decisions = brief.Decisions.Where(d => CallOf(d) is not { } id || !over.Contains(id)).ToList() };

    static string? CallOf(BriefDecision d) => Brief.Destination(d) is { Goes: BriefGoes.Hold, Id: { } id } ? id : null;

    public static Then On(Open open, bool hasBrief) => (open, hasBrief) switch
    {
        (Open.NeedsYou, true) => Then.NeedsYouUnderIt,
        (Open.Brief, false) => Then.NeedsYou,
        _ => Then.Stays,
    };
}
