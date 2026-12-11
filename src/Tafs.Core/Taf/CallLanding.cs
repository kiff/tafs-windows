namespace Tafs.Core.Taf;

/// <summary>
/// Where a taf's chat lands when a call ends (End call, or the call ending by itself): at its newest, as Android and the
/// iPhone do, even if the person had scrolled up before Talk. Taken once: the chat's next showing after the call lands at
/// its newest, and the one after keeps the usual rule (at its newest only if the person was already there).
/// </summary>
public sealed class CallLanding
{
    bool ended;

    /// <summary>The call ended: the chat's next showing lands at its newest.</summary>
    public void CallEnded() => ended = true;

    /// <summary>The call made small: the chat under its bar lands at its newest too, where the call's turns are.</summary>
    public void CallMadeSmall() => ended = true;

    /// <summary>
    /// Whether this showing of the chat goes to its newest: <paramref name="atEnd"/> (the person was there), or the call
    /// that just ended. The call's part is used up here.
    /// </summary>
    public bool Take(bool atEnd)
    {
        var land = atEnd || ended;
        ended = false;
        return land;
    }
}
