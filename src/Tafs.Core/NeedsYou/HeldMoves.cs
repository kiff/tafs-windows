using System.Text.Json;

namespace Tafs.Core.NeedsYou;

/// <summary>
/// What a held money call moves, as KIFF read it (<c>moves</c>, cloud#736), as Android's <c>HeldMoves</c> and the iPhone's:
/// read, with KIFF's own text ("€20.00"), or not read, when KIFF couldn't read an amount in a currency. Read only in KIFF's
/// shape: anything else is none, and the card is as before. A held call's amount is then KIFF's own, never a figure worked
/// out here.
/// </summary>
public sealed record HeldMoves(bool Read, string? Text)
{
    /// <summary>The <c>moves</c> on a hold or a brief decision, read apart: a shape that doesn't read is none, never a failed hold.</summary>
    public static HeldMoves? Of(JsonElement holder) =>
        holder.ValueKind == JsonValueKind.Object && holder.TryGetProperty("moves", out var m) ? From(m) : null;

    /// <summary>
    /// KIFF's <c>moves</c> object, or none for any other shape: <c>read</c> a boolean; when true, <c>minor</c> and <c>scale</c>
    /// whole numbers from 0, <c>currency</c> three capital letters, and <c>text</c> that isn't blank once its direction
    /// characters are gone.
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
