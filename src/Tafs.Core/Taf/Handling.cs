using System.Text.Json;

namespace Tafs.Core.Taf;

/// <summary>
/// What a taf is handling, as its conversation says it (<c>handling_count</c>, the running list): how many items are open, how
/// many need the person, and the chat's one line, written whole by tafs cloud ("Handling 11 · 2 need you"). The app joins no
/// words and applies no plural or zero rule of its own: it draws <see cref="Line"/> as it is, with a mark only while
/// something needs the person.
/// </summary>
public sealed record HandlingCount(int Open, int NeedYou, string Line)
{
    /// <summary>The mark beside the line: only while something needs the person.</summary>
    public bool NeedsYou => NeedYou > 0;

    /// <summary>
    /// The conversation's <c>handling_count</c>: none without it, with nothing open, or without its line (a non-object has
    /// neither), so nothing open draws no line. A count that isn't a whole number from 0 is read as 0.
    /// </summary>
    public static HandlingCount? Read(JsonElement answer) =>
        Lenient.Field(answer, "handling_count") is { } h
        && Lenient.Int(h, "open") is > 0 and var open && Lenient.Text(h, "line")?.Trim() is { Length: > 0 } line
            ? new(open, Lenient.Int(h, "need_you") is > 0 and var needYou ? needYou : 0, line) : null;
}
