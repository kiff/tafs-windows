namespace Tafs.Core.Taf;

/// <summary>
/// What a person just sent, which stands at the top of its chat with the answer growing under it (<see cref="ChatPin"/>), and whether
/// they scrolled since: then it's left where they put it, until their next message. Each redraw empties the chat and fills it again,
/// and the view can jump by itself meanwhile; such a jump is never read as theirs.
/// </summary>
public sealed class SentAtTop
{
    /// <summary>The message's words, by which its bubble is found; none when nothing stands at the top.</summary>
    public string? Words { get; private set; }

    /// <summary>The person scrolled since it was put at the top.</summary>
    public bool Touched { get; private set; }

    /// <summary>Where it was last put; under 0 before the first time.</summary>
    double at = -1;

    /// <summary>The view stood there since: only from then on is it moved away from it.</summary>
    bool arrived;

    /// <summary>Drawn again, and not yet put back.</summary>
    bool drawing;

    public void Next(string text)
    {
        Words = text.Trim() is { Length: > 0 } said ? said : null;
        (Touched, at, arrived, drawing) = (false, -1, false, false);
    }

    /// <summary>Another chat, or a message that wasn't sent at all.</summary>
    public void Clear() => Next("");

    /// <summary>The chat was drawn again: until <see cref="Put"/> or <see cref="Left"/>, the view moves by itself.</summary>
    public void Drawn() => drawing = true;

    /// <summary>
    /// Put at the top, at this offset, which is given back, while the view stands at <paramref name="now"/>. It gets there a little
    /// later, and what's heard before is where it stood.
    /// </summary>
    public double Put(double offset, double now)
    {
        (at, arrived, drawing) = (offset, Near(offset, now), false);
        return offset;
    }

    /// <summary>Drawn again, and left where its person put it.</summary>
    public void Left() => drawing = false;

    /// <summary>
    /// The person's own hand on the chat, a wheel or a finger: theirs at once, also while the message still slides to the top. What
    /// gives no such sign, a scrollbar or a screen reader, is known by where the view stands (<see cref="Moved"/>).
    /// </summary>
    public void Hand()
    {
        if (Words is not null) Touched = true;
    }

    /// <summary>The view stands here now.</summary>
    public void Moved(double offset)
    {
        if (Words is null || drawing || at < 0) return;
        if (Near(offset, at)) arrived = true;
        else if (arrived) Touched = true;
    }

    static bool Near(double one, double other) => Math.Abs(one - other) <= 2;
}
