namespace Tafs.Core.Taf;

/// <summary>
/// Whether a read of the page on screen got no answer at all, so what it's for is read again by itself once the internet is back.
/// One that tafs cloud answered, a refusal too, isn't missed: asking again would say the same.
/// </summary>
public sealed class MissedReads
{
    bool missed;

    /// <summary><paramref name="read"/>, with a miss noted.</summary>
    public Func<string, Task<CloudRead>> Noting(Func<string, Task<CloudRead>> read) => async path => Noted(await read(path));

    /// <summary><paramref name="read"/>, which carries a proof, with a miss noted.</summary>
    public Func<string, string?, Task<CloudRead>> Noting(Func<string, string?, Task<CloudRead>> read) => async (path, proof) => Noted(await read(path, proof));

    CloudRead Noted(CloudRead read)
    {
        // Nobody answered, or a busy server did (Account.Busy): a refusal of its own isn't missed, and asking again wouldn't change it.
        if (read is { Status: 0, Answer: null } or { Status: 429, Answer: null, Code: null, Words: null }) missed = true;
        return read;
    }

    /// <summary>Whether to read again now: the internet is here and something was missed. Said once, until another read is missed.</summary>
    public bool Again(bool internet)
    {
        if (!internet || !missed) return false;
        missed = false;
        return true;
    }
}
