namespace Tafs.Core.Coach;

/// <summary>
/// Whether a chat goes to its end when it's drawn again. It does from the moment it's opened, however it grows while its cards are
/// read, until its person moves away from the end: then it stays where they read, a card before its yes say. Back at the end, a
/// message of theirs or another chat, and it follows again.
/// </summary>
public sealed class ChatEnd
{
    /// <summary>How near the end still is the end, as a taf's own chat has it.</summary>
    public const double Near = 24;

    double at;

    /// <summary>The next drawing goes to the chat's end.</summary>
    public bool Follows { get; private set; } = true;

    /// <summary>Opened, or something of the person's own was sent: its end is what they look at.</summary>
    public void Again() => Follows = true;

    /// <summary>
    /// Where the view stands now, of how far it can go. A chat that only grew left it where it was, and nobody moved.
    /// <paramref name="ours"/>: the app put it there itself, a sent message at the top.
    /// </summary>
    public void Moved(double offset, double end, bool ours = false)
    {
        var moved = Math.Abs(offset - at) > 2;
        at = offset;
        if (offset >= end - Near) Follows = true;
        else if (moved && !ours) Follows = false;
    }
}
