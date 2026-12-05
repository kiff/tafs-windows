using System.Text.Json;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Usage;

/// <summary>
/// tafs cloud's offer to raise the spend limit (the balance's <c>raise</c>), set only for someone who may raise it: its words
/// ("Raise the limit to €300"), the limit it's raised from (<c>from_cents</c>, which the raise signs), and that amount's currency
/// (<c>currency</c>, ISO 4217), which the app formats itself. Without the limit or a currency code, nothing is raised.
/// </summary>
public sealed record RaiseOffer(string Words, long? FromCents, string? Currency)
{
    /// <summary>The offer, leniently: no words, no offer; a <c>from_cents</c> that isn't a whole number, or a code that isn't one, is none.</summary>
    public static RaiseOffer? Read(JsonElement balance)
    {
        if (!balance.TryGetProperty("raise", out var r) || r.ValueKind != JsonValueKind.Object) return null;
        if (!r.TryGetProperty("words", out var w) || w.ValueKind != JsonValueKind.String || w.GetString() is not { Length: > 0 } words) return null;
        long? from = r.TryGetProperty("from_cents", out var f) && f.ValueKind == JsonValueKind.Number && f.TryGetInt64(out var n) && n >= 0 ? n : null;
        var currency = r.TryGetProperty("currency", out var c) && c.ValueKind == JsonValueKind.String && Currencies.IsCode(c.GetString()) ? c.GetString() : null;
        return new RaiseOffer(words, from, currency);
    }

    /// <summary>
    /// What Raise's sheet says before Windows Hello: tafs cloud's offer (the new limit) and the limit it's raised from ("The
    /// spend limit is €200 now."), the signed <c>from_cents</c> in the currency tafs cloud names, at that currency's own
    /// decimals and in the app's language. None without both, or in a code with no ISO digits: nothing is raised then, never a guessed currency.
    /// </summary>
    public (string Offer, string From)? Lines(WordBook w)
    {
        if (FromCents is not { } cents || Currency is not { } code) return null;
        if (Currencies.MinorDigits(code) is not { } digits) return null;
        var amount = new KiffAmount(cents, code, digits);
        return (Words, w.Get("usage.raise_limit.from", ("amount", amount.Figure(w))));
    }
}

/// <summary>Currency codes as tafs cloud sends them (ISO 4217): three capital letters, and how many decimals each one's amounts carry.</summary>
public static class Currencies
{
    /// <summary>Three capital letters A to Z, as ISO 4217 writes a code.</summary>
    public static bool IsCode(string? code) => code is { Length: 3 } && code.All(ch => ch is >= 'A' and <= 'Z');

    /// <summary>
    /// A currency's minor-unit digits (ISO 4217), from the one table every app reads (tafs's <c>vectors/currency-digits.json</c>,
    /// list one), never a platform's list. None for a code ISO gives no digits (metals, the SDR, testing and no-currency codes)
    /// and for any code not on the list as written: no amount is drawn then, never one at a guessed 2.
    /// </summary>
    public static int? MinorDigits(string code) => Digits.Value.TryGetValue(code, out var d) ? d : null;

    static readonly Lazy<IReadOnlyDictionary<string, int>> Digits = new(() =>
    {
        using var table = typeof(Currencies).Assembly.GetManifestResourceStream("currency-digits.json")
            ?? throw new InvalidOperationException("currency-digits.json isn't in the library: build with shared/ synced");
        using var json = System.Text.Json.JsonDocument.Parse(table);
        return json.RootElement.GetProperty("digits").EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.GetInt32(), StringComparer.Ordinal);
    });
}
