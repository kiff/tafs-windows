using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tafs.Core.Account;

/// <summary>
/// A company's tax id, by the country of its invoice address, from the one table tafs cloud, KIFF and the other apps read
/// (tafs's <c>contracts/tax-ids.json</c>, carried inside the library), never a pattern of this app's own. A listed country's
/// id is checked for its shape: trimmed, its separators left out, its letters upper-cased as in English (never the PC's
/// language), then the whole of it against the country's pattern. A country with no pattern, or not listed, takes the id
/// as typed. Only the shape: whether the id exists is the shop's and its tax office's to say. The id is kept as typed.
/// </summary>
public static class TaxIds
{
    /// <summary>The longest id taken as typed, in characters, as tafs cloud's <c>TAX_ID_FREE_MAX</c>.</summary>
    public const int FreeMax = 40;

    sealed record Table(string Separators, IReadOnlyDictionary<string, (string? Name, Regex? Shape)> Countries);

    static readonly Lazy<Table> Data = new(() =>
    {
        using var file = typeof(TaxIds).Assembly.GetManifestResourceStream("tax-ids.json")
            ?? throw new InvalidOperationException("tax-ids.json isn't in the library: build with shared/ synced");
        using var json = JsonDocument.Parse(file);
        var countries = new Dictionary<string, (string?, Regex?)>(StringComparer.Ordinal);
        foreach (var c in json.RootElement.GetProperty("countries").EnumerateArray())
        {
            var pattern = c.GetProperty("pattern").GetString();
            countries[c.GetProperty("country").GetString()!] = (c.GetProperty("name").GetString(),
                pattern is null ? null : new Regex(@"\A(?:" + pattern + @")\z", RegexOptions.CultureInvariant));
        }
        return new Table(json.RootElement.GetProperty("separators").GetString()!, countries);
    });

    /// <summary>
    /// The id as kept (as typed, trimmed), or none when it isn't one: a listed country's not in its shape, or any id empty,
    /// longer than <see cref="FreeMax"/>, or not one line of printable characters.
    /// </summary>
    public static string? Of(string? id, string country)
    {
        if (id?.Trim() is not { Length: > 0 } kept || kept.EnumerateRunes().Count() > FreeMax || kept.EnumerateRunes().Any(Hidden))
            return null;
        if (!Data.Value.Countries.TryGetValue(country.ToUpperInvariant(), out var listed) || listed.Shape is null) return kept;
        var bare = new StringBuilder();
        // The table's separators only (a space, a no-break or narrow one pasted from a PDF, a dot, a dash, a slash), as tafs
        // cloud leaves out: any other space is part of the id, and the shape refuses it.
        foreach (var ch in kept) if (!Data.Value.Separators.Contains(ch)) bare.Append(ch);
        return listed.Shape.IsMatch(bare.ToString().ToUpper(CultureInfo.InvariantCulture)) ? kept : null;
    }

    /// <summary>A control or format character, or a line or paragraph separator: none is printed on an invoice.</summary>
    static bool Hidden(Rune r) => Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format
        or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
}
