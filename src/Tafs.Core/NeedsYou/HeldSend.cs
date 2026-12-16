using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tafs.Core.NeedsYou;

/// <summary>What a held send is: one handed to the person to send, or one that couldn't be shown, said once.</summary>
public enum HeldSendKind { Send, NotShown }

/// <summary>Every word on a held send is tafs cloud's, in the person's language: a send has Open and Not now, a notice OK alone.</summary>
public sealed record HeldSendWords(string Title, string Line, string? Until = null, string? Open = null, string? NotNow = null, string? Ok = null);

/// <summary>
/// A send planque's hosted browser held, as tafs cloud's Home lists it (<c>held_sends</c>, runtime/src/cloud/hands.ts
/// <c>heldSendsOf</c>). <see cref="HeldSendKind.Send"/> is handed to the person, who sees what it would send in its view and
/// sends it exactly as held, or not; <see cref="HeldSendKind.NotShown"/> couldn't be shown, so it was never sent and is only
/// said. <see cref="To"/> is the host the request goes to, which is what the person is asked about.
/// </summary>
public sealed record HeldSend(string Grant, string Hand, HeldSendKind Kind, string To, string Site, string Since, string Expires,
    string TafId, string TafName, HeldSendWords Words)
{
    /// <summary>Only a handed send can be opened and sent; a notice is acknowledged.</summary>
    public bool CanSend => Kind == HeldSendKind.Send;
}

/// <summary>Reading Home's held sends.</summary>
public static class HeldSends
{
    /// <summary>At most this many are read, as tafs cloud lists them: a hand lapses in ten minutes, so more is something gone wrong.</summary>
    public const int Max = 20;

    static readonly Regex Id = new("^[A-Za-z0-9_.:-]{1,128}$", RegexOptions.CultureInvariant);
    static readonly Regex Host = new("^[a-z0-9-]+(\\.[a-z0-9-]+)+$", RegexOptions.CultureInvariant);

    /// <summary>
    /// Home's <c>held_sends</c>, oldest first. None, null or anything not a list is none. Each one is read alone, and one that
    /// is malformed is left out, never drawn: a kind this doesn't know, an id or host that doesn't read as one, no taf, or
    /// missing the words its kind is drawn with (a send's title, line, Open and Not now; a notice's title, line and OK).
    /// </summary>
    public static IReadOnlyList<HeldSend> Read(JsonElement home)
    {
        if (home.ValueKind != JsonValueKind.Object || !home.TryGetProperty("held_sends", out var list) || list.ValueKind != JsonValueKind.Array) return [];
        var sends = new List<HeldSend>();
        foreach (var h in list.EnumerateArray().Take(Max))
            if (ReadOne(h) is { } send) sends.Add(send);
        return [.. sends.OrderBy(s => s.Since, StringComparer.Ordinal)];
    }

    static HeldSend? ReadOne(JsonElement h)
    {
        if (h.ValueKind != JsonValueKind.Object) return null;
        HeldSendKind? kind = Text(h, "kind") switch { "send" => HeldSendKind.Send, "send_not_shown" => HeldSendKind.NotShown, _ => null };
        if (kind is not { } k || Text(h, "grant") is not { } grant || !Id.IsMatch(grant) || Text(h, "hand") is not { } hand || !Id.IsMatch(hand)
            || Text(h, "to") is not { Length: <= 253 } to || !Host.IsMatch(to) || Text(h, "since") is not { } since || Text(h, "expires") is not { } expires
            || Field(h, "taf") is not { ValueKind: JsonValueKind.Object } taf || Text(taf, "id") is not { Length: > 0 } tafId
            || Field(h, "words") is not { ValueKind: JsonValueKind.Object } w || Said(w, "title") is not { } title || Said(w, "line") is not { } line)
            return null;
        var words = k == HeldSendKind.Send
            ? Said(w, "open") is { } open && Said(w, "not_now") is { } notNow ? new HeldSendWords(title, line, Said(w, "until"), open, notNow) : null
            : Said(w, "ok") is { } ok ? new HeldSendWords(title, line, Ok: ok) : null;
        return words is null ? null : new(grant, hand, k, to, Text(h, "site") ?? "", since, expires, tafId, Text(taf, "name") ?? "", words);
    }

    static string? Said(JsonElement e, string name) => Text(e, name)?.Trim() is { Length: > 0 } s ? s : null;

    static JsonElement? Field(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v : null;

    static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
