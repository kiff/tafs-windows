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

    public static Then On(Open open, bool hasBrief) => (open, hasBrief) switch
    {
        (Open.NeedsYou, true) => Then.NeedsYouUnderIt,
        (Open.Brief, false) => Then.NeedsYou,
        _ => Then.Stays,
    };
}
