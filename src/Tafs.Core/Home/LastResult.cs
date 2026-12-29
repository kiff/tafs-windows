using System.Text.Json;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Home;

/// <summary>
/// What came of a taf's job the last time it ran, as Home's own answer carries it (<c>last_result {session, at, status, line, error}</c>): its
/// report's first line, or why it stopped, in the reader's language. An app asks for no taf's runs one by one to draw it.
/// </summary>
/// <param name="At">When that run started; with none, its job hasn't run yet.</param>
public sealed record LastResult(DateTimeOffset? At = null, string? Line = null, string? Error = null)
{
    /// <summary>Its job hasn't run yet: tafs cloud says so (<c>null</c>), which isn't the same as saying nothing.</summary>
    public static readonly LastResult None = new();

    /// <summary>A taf's, from its row of Home; none where Home doesn't carry it: it couldn't be read just now, or tafs cloud is an older one.</summary>
    public static LastResult? Read(JsonElement taf) => Lenient.Field(taf, "last_result") switch
    {
        { ValueKind: JsonValueKind.Null } => None,
        { ValueKind: JsonValueKind.Object } r => new(Lenient.At(r, "at"), Said(r, "line"), Said(r, "error")),
        _ => null,
    };

    static string? Said(JsonElement r, string field) => Lenient.Text(r, field) is { } said && ServedWords.Shows(said) ? said.Trim() : null;

    /// <summary>
    /// The Overview's Last result: what it said, else why it stopped, else when it ran; "Nothing yet" only where tafs cloud says that it
    /// hasn't run. Unread, it's when it last ran (<paramref name="lastRun"/>), and with that unknown too, "–": never "nothing yet".
    /// </summary>
    public static string Words(WordBook w, LastResult? result, DateTimeOffset? lastRun, TimeZoneInfo zone, DateTimeOffset? now = null)
    {
        if (result?.Line is { } line) return line;
        if (result?.Error is { } error) return error;
        if ((result is null ? lastRun : result.At) is { } at) return Coach.ChatTime.Since(w, "people.last_ran", "people.last_ran_day", at, now ?? DateTimeOffset.Now, zone);
        return result is null ? "–" : w.Get("overview.nothing_yet");
    }
}
