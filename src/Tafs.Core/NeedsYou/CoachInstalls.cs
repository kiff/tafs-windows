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
    /// Coach's held install of version <paramref name="n"/> of a taf (tafs cloud's id), if KIFF holds one, as the iPad's
    /// <c>heldCoachInstall</c> and Android's tafs#2867: once that version is live from anywhere (Versions, the dial's card, a
    /// trial), it's answered, so it never waits in Needs you for a version that's live. Matched on KIFF's own record of the
    /// held call only: the taf's id and the version, both exactly, never a name; only a hold of Coach's (<see
    /// cref="HeldCall.Install"/>) that KIFF can be answered on, and never one read only in part (Refuse only).
    /// </summary>
    public static HeldCall? HeldFor(IEnumerable<HeldCall> held, string taf, int n) =>
        held.FirstOrDefault(h => h.KiffId is not null && !h.PartlyRead && h.Install is { } i && string.Equals(i.Taf, taf, StringComparison.Ordinal) && i.N == n);
}
