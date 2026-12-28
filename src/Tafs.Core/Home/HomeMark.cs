using System.Text.Json;

namespace Tafs.Core.Home;

/// <summary>
/// Whether anything changed since the Home that this window holds: a taf made, renamed or removed on the phone, a card answered
/// there. A PC gets no push, so it asks tafs cloud for one small mark (<c>GET /v1/home/changed</c>) with its minute's read, only
/// while the window is in front, and as it comes back within a minute of Home's last read; Home is read again only where the mark is another one than
/// Home's own answer carried. The mark says that something changed and never what, and is only ever compared.
/// </summary>
public sealed class HomeMark
{
    public const string Path = "/v1/home/changed";

    string? held;

    /// <summary>Whether there's a mark to compare with. None before Home was read, or where Home couldn't give one: Home is then read as before.</summary>
    public bool Asks => held is not null;

    /// <summary>Home was read: its mark is from before its own reads, so what changed during them shows at the next look.</summary>
    public void Took(JsonElement home) => held = Of(home);

    /// <summary>Another session's Home isn't this one's.</summary>
    public void Forget() => held = null;

    /// <summary>What to compare an answer with that's asked for now: a Home read meanwhile makes that answer say nothing.</summary>
    public string? Now => held;

    /// <summary>
    /// Whether Home is read again: the mark that was asked for when <paramref name="then"/> was held is another one, and no Home was read
    /// since. One that wasn't read isn't the same mark, nor another: nothing is read on it, and the next minute asks again.
    /// </summary>
    public bool Moved(string? then, JsonElement? answer) =>
        then is not null && then == held && answer is { } a && Of(a) is { } read && read != held;

    static string? Of(JsonElement answer) =>
        answer.ValueKind == JsonValueKind.Object && answer.TryGetProperty("changed", out var c) && c.ValueKind == JsonValueKind.String && c.GetString() is { Length: > 0 } mark ? mark : null;
}
