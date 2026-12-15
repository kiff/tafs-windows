using System.Text.Json;
using Tafs.Core.Taf;

namespace Tafs.Core.Coach;

/// <summary>
/// A run that ended done with no answer while a call wasn't sent or its outcome isn't known, as tafs cloud's conversation says
/// it (<c>ended</c>, tafs docs/chat.md, Stop, caps and failures): the run, and tafs cloud's words for it, Activity's line for
/// that run. The app writes none of its own and draws them as they are.
/// </summary>
public sealed record RunEnded(string Run, string Words)
{
    /// <summary>The conversation's <c>ended</c>: none without its run or its words (a non-object has neither).</summary>
    public static RunEnded? Read(JsonElement answer) =>
        Lenient.Field(answer, "ended") is { } e
        && Lenient.Text(e, "run") is { Length: > 0 } run && Lenient.Text(e, "words")?.Trim() is { Length: > 0 } words
            ? new(run, words) : null;

    /// <summary>
    /// The words a taf's chat draws last, or none: only while no <c>failed</c> is served (that run says its own line), the taf
    /// isn't at work, and nothing is sending or followed live (<paramref name="busy"/>), as tafs cloud asked.
    /// </summary>
    public static string? Shown(CoachThread thread, bool busy) =>
        thread.Ended is { } e && thread.Failed is null && thread.Working is null && !busy ? e.Words : null;
}
