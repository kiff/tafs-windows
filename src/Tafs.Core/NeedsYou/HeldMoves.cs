using System.Text.Json;

namespace Tafs.Core.NeedsYou;

/// <summary>
/// What a held money call moves, as KIFF read it (<c>moves</c>, cloud#736), as Android's <c>HeldMoves</c> and the iPhone's:
/// read, with KIFF's own text ("€20.00"), or not read, when KIFF couldn't read an amount in a currency. Fails closed (the
/// Money ruling 7789898845): a <c>moves</c> KIFF sent that doesn't read in its shape is not read too, so the parameters'
/// figure never comes back by way of a shape the app can't read. Only no <c>moves</c>, or a JSON null, is none, for an older
/// KIFF, and the card is then as before. A held call's amount is otherwise KIFF's own, never a figure worked out here.
/// </summary>
public sealed record HeldMoves(bool Read, string? Text)
{
    /// <summary>
    /// The <c>moves</c> on a hold or a brief decision, read apart, never a failed hold: none when there's none or it is
    /// null; else KIFF's own, and not read for any shape <see cref="From"/> doesn't read.
    /// </summary>
    public static HeldMoves? Of(JsonElement holder) =>
        holder.ValueKind == JsonValueKind.Object && holder.TryGetProperty("moves", out var m) && m.ValueKind != JsonValueKind.Null
            ? From(m) ?? Unread
            : null;

    /// <summary>A <c>moves</c> that says, or by its shape shows, that KIFF's amount can't be read.</summary>
    public static readonly HeldMoves Unread = new(false, null);

    /// <summary>
    /// KIFF's <c>moves</c> object in its shape, or none for any other: <c>read</c> a boolean; when true, <c>minor</c> and
    /// <c>scale</c> whole numbers from 0, <c>currency</c> three capital letters, and <c>text</c> that isn't blank once its
    /// direction characters are gone.
    /// </summary>
    public static HeldMoves? From(JsonElement m)
    {
        if (m.ValueKind != JsonValueKind.Object || !m.TryGetProperty("read", out var read)) return null;
        if (read.ValueKind == JsonValueKind.False) return new(false, null);
        if (read.ValueKind != JsonValueKind.True) return null;
        if (!WholeFromZero(m, "minor") || !WholeFromZero(m, "scale")) return null;
        if (!m.TryGetProperty("currency", out var c) || c.ValueKind != JsonValueKind.String
            || c.GetString() is not { Length: 3 } code || !code.All(ch => ch is >= 'A' and <= 'Z')) return null;
        if (!m.TryGetProperty("text", out var t) || t.ValueKind != JsonValueKind.String) return null;
        var text = KiffHeld.Visible(t.GetString()!).Trim();
        return text.Length == 0 ? null : new(true, text);
    }

    static bool WholeFromZero(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetUInt64(out _);
}
