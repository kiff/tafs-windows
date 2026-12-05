using Tafs.Core.Home;

namespace Tafs.Core.NeedsYou;

/// <summary>Coach's held install (kiff/tafs#206), as the iPad's <c>beginCoachInstall</c>: the taf its version is for.</summary>
public static class CoachInstalls
{
    /// <summary>
    /// The taf Coach's hold names: by tafs cloud's id, else by its name ignoring case, as the iPad matches it, but only when
    /// exactly one taf on Home has that name: two of the same name could install on the wrong one, so then it's none. None
    /// also when no taf is either, and then nothing is installed.
    /// </summary>
    public static HomeTaf? Find(VersionInstall ask, IReadOnlyList<HomeTaf> tafs)
    {
        if (tafs.FirstOrDefault(t => t.Id == ask.Taf) is { } byId) return byId;
        var named = tafs.Where(t => string.Equals(t.Name, ask.Taf, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
        return named.Count == 1 ? named[0] : null;
    }

    /// <summary>
    /// Coach's held install of version <paramref name="n"/> of this taf, when one waits: so installing that version from
    /// anywhere (Coach's dial card, the taf's Versions) answers it once the version is live, as installing it from Needs you
    /// does, and it never stays in Needs you after the owner installed. Matched on tafs cloud's id exactly, never through
    /// <see cref="Find"/>'s name: this answers a hold the owner never looked at, so a name that resolves to another taf here
    /// than at tafs cloud must not approve it (Needs you's own Install, which the owner taps, keeps <see cref="Find"/>). Not
    /// one read only in part (Refuse only), not another version's, and not another taf's.
    /// </summary>
    public static HeldCall? HeldFor(IReadOnlyList<HeldCall> held, string tafId, int n) =>
        held.FirstOrDefault(h => h.Install is { } ask && ask.N == n && h.KiffId is not null && !h.PartlyRead
            && string.Equals(ask.Taf, tafId, StringComparison.Ordinal));
}
