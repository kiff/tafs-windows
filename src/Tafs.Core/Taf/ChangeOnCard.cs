using Tafs.Core.Approvals;

namespace Tafs.Core.Taf;

/// <summary>What the yes on a change's card came to: live, or its new Card to read first, on the taf's Versions, or why not.</summary>
public sealed record ChangeInstalled(bool Live, bool ReadItsCard = false, string? Why = null);

/// <summary>
/// The yes on a change's card in Coach's chat, for the version the card names and no other: the install its taf's Versions make, asked of
/// the phone or signed here. A version that brings a new Card stops before that Card's yes, since the chat doesn't draw its lines.
/// </summary>
public static class ChangeOnCard
{
    /// <param name="askPhone">Where this PC asks a phone: <see cref="TafSwitch.AskAsync"/>. None where Windows Hello signs here.</param>
    /// <param name="isLive">Whether the version is live, read again: a phone's yes doesn't say that it is.</param>
    public static async Task<ChangeInstalled> InstallAsync(int n, Func<int, Task<(VersionSwitch? Waits, string? Why)>>? askPhone,
        Func<int, bool, bool, Task<SwitchBegun>> begin, Func<int, AgentDraft?, Task<SwitchResult>> install, Func<int, Task<bool>> isLive)
    {
        if (askPhone is not null)
        {
            var (waits, why) = await askPhone(n);
            if (waits?.Draft is not null) return new(false, ReadItsCard: true);
            return why is null && await isLive(n) ? new(true) : new(false, Why: why);
        }
        var begun = await begin(n, false, false);
        if (begun.Switch is not { } sw) return new(false, Why: begun.Why);
        if (sw.Draft is not null) return new(false, ReadItsCard: true);
        var done = await install(n, null);
        return new(done.Live, ReadItsCard: done.Changed is not null, Why: done.Why);
    }
}
