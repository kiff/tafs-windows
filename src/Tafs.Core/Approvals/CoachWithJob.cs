using System.Text.Json;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Approvals;

/// <summary>One of Coach's own tools on a job's card, in KIFF's words.</summary>
/// <param name="Limit">How often a day, and what happens past it, as KIFF says it; null for one that asks each time.</param>
public sealed record CoachToolLine(string Name, string Does, string? Limit);

/// <summary>
/// Coach's own tools, that a job's one yes can give too (KIFF's docs/coach-tools.md › With a job's one yes): <c>coach</c> on
/// <c>GET /v1/me/agent-drafts/{id}?coach=1</c>. Every word is KIFF's.
/// </summary>
/// <param name="Digest">The whole list's, which the confirm names: a yes to it is to these tools and no others.</param>
/// <param name="Line">The one line that stands in sight; the tools are one tap away, on the same card.</param>
/// <param name="Each">The words over the folded tools: "Each tool and its limits".</param>
public sealed record CoachWithJob(string Digest, string Line, string Each, IReadOnlyList<CoachToolLine> GoesAhead, IReadOnlyList<CoachToolLine> AsksFirst)
{
    /// <summary>
    /// The offer on a draft, read whole or not at all. The digest signs every tool on KIFF's list, so with one that doesn't read, or one
    /// that goes ahead with no limit said, nothing is offered: the card is the job's alone, and so is its yes.
    /// </summary>
    public static CoachWithJob? Read(JsonElement draft)
    {
        if (Lenient.Field(draft, "coach") is not { ValueKind: JsonValueKind.Object } coach) return null;
        return Lenient.Text(coach, "digest") is { Length: 64 } digest && digest.All(char.IsAsciiHexDigitLower) && Said(coach, "line") is { } line
            && Said(coach, "each") is { } each && Tools(coach, "goes_ahead", limited: true) is { } ahead && Tools(coach, "asks_first", limited: false) is { } asks && ahead.Count + asks.Count > 0
            ? new(digest, line, each, ahead, asks) : null;
    }

    /// <summary>KIFF's refusal of a yes to a list that isn't the one it would give now (<c>reason: coach_changed</c>).</summary>
    public static bool Changed(string answer)
    {
        try
        {
            using var doc = JsonDocument.Parse(answer);
            return Lenient.Text(doc.RootElement, "reason") == "coach_changed";
        }
        catch (JsonException) { return false; }
    }

    static IReadOnlyList<CoachToolLine>? Tools(JsonElement coach, string group, bool limited)
    {
        if (Lenient.Field(coach, group) is not { ValueKind: JsonValueKind.Array } list) return null;
        var tools = new List<CoachToolLine>();
        foreach (var t in list.EnumerateArray())
        {
            if (t.ValueKind != JsonValueKind.Object || Said(t, "name") is not { } name || Said(t, "does") is not { } does) return null;
            var limit = Said(t, "limit");
            // One that asks each time has no limit: were one served there, it's on the wrong side or not known here.
            if (limited != limit is not null) return null;
            tools.Add(new(name, does, limit));
        }
        return tools;
    }

    static string? Said(JsonElement e, string field) =>
        Lenient.Text(e, field) is { } said && KiffHeld.Visible(said).Trim() is { Length: > 0 } words && ServedWords.Shows(words) ? words : null;
}
