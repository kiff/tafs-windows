using Tafs.Core.Words;

namespace Tafs.Core.Taf;

/// <summary>What tafs cloud said of a connection Setup offered to remove as unused.</summary>
public enum DisconnectCheckOutcome { Unused, InUse, Failed }

/// <summary>
/// Removing a connection a taf no longer uses, as the iPad's <c>AppModel.disconnectUnused</c>: tafs cloud checks again that
/// it's still unused (<c>POST /v1/tafs/{taf}/connections/{grant}/disconnect-check</c>, with the grants proof). Still unused,
/// it's planque's own disconnect, as any other (the confirmation, then the signed end). In use now, nothing is
/// disconnected: tafs cloud's words say why, and Setup is read again.
/// </summary>
public static class UnusedConnection
{
    public static string CheckPath(string taf, string grant) =>
        $"/v1/tafs/{CloudRead.PathPart(taf)}/connections/{CloudRead.PathPart(grant)}/disconnect-check";

    /// <summary>
    /// tafs cloud's answer: any answer is unused (its body isn't read); any 409 is in use, with tafs cloud's words when it
    /// sends them; anything else failed, with why.
    /// </summary>
    public static (DisconnectCheckOutcome Outcome, string? Words) Check(CloudRead read) =>
        read.Answer is not null ? (DisconnectCheckOutcome.Unused, null)
        : read.Status == 409 ? (DisconnectCheckOutcome.InUse, read.Words)
        : (DisconnectCheckOutcome.Failed, read.Words ?? read.Why);

    /// <summary>
    /// Checks, then ends it when it's still unused. In use: says why and reads Setup again, nothing ended. Failed: says why,
    /// nothing else. Unused: <paramref name="end"/> (the confirmation and planque's signed end), then Setup read again when
    /// it ended. True when it was disconnected.
    /// </summary>
    public static async Task<(bool Done, string? Refused)> DisconnectAsync(WordBook w, Func<Task<CloudRead>> check,
        Func<Task<bool>> end, Func<Task> reload)
    {
        var (outcome, words) = Check(await check());
        switch (outcome)
        {
            case DisconnectCheckOutcome.InUse:
                await reload();
                return (false, words ?? w.Get("error.down"));
            case DisconnectCheckOutcome.Failed:
                return (false, words);
        }
        var done = await end();
        if (done) await reload();
        return (done, null);
    }
}
