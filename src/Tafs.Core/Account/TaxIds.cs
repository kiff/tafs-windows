using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tafs.Core.Account;

/// <summary>
/// A company's tax id, by the country of its invoice address, from the one table tafs cloud, KIFF and the other apps read
/// (tafs's <c>contracts/tax-ids.json</c>, carried inside the library), never a pattern of this app's own. A listed country's
/// id is checked for its shape: trimmed, read as ASCII where a phone keyboard typed it otherwise (full-width forms, the
/// ideographic space, Arabic-Indic digits), its separators left out, its letters upper-cased as in English (never the PC's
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
    /// The id as kept (as typed, trimmed), or none when it isn't one: holding a character the shared hidden list names
    /// (checked before the trim), a listed country's not in its shape, or any id empty, longer than <see cref="FreeMax"/>,
    /// or not one line of printable characters.
    /// </summary>
    public static string? Of(string? id, string country)
    {
        // What draws nothing or can't be seen (the shared hidden list, as every other buying field) is refused on the id as
        // typed, before the trim, as tafs cloud does: an id never prints blank, and a byte-order mark pasted at either end
        // is refused, never trimmed away.
        if (id is null || BuyingProfile.HasHidden(id)) return null;
        if (id.Trim() is not { Length: > 0 } kept || kept.EnumerateRunes().Count() > FreeMax || kept.EnumerateRunes().Any(Hidden))
            return null;
        if (!Data.Value.Countries.TryGetValue(country.ToUpperInvariant(), out var listed) || listed.Shape is null) return kept;
        var bare = new StringBuilder();
        // Read as the table reads it (Ascii), then the table's separators left out (spaces, the no-break, narrow and thin
        // ones too, dots, the dashes and minus sign, slashes), as tafs cloud does: any other space is part of the id, and the
        // shape refuses it.
        foreach (var ch in kept) if (Ascii(ch) is var c && !Data.Value.Separators.Contains(c)) bare.Append(c);
        return listed.Shape.IsMatch(English(bare.ToString())) ? kept : null;
    }

    /// <summary>
    /// Letters upper-cased as in English, as the table says and as tafs cloud's <c>toLocaleUpperCase("en")</c> does: each
    /// character's own capital, the dotless ı as I (a Turkish keyboard's small i), and the few whose capital is two or three
    /// letters a pattern can hold (ß, and the ligatures U+FB00 to U+FB06) as those letters, which .NET's invariant
    /// upper-casing leaves as they are. Checked against <c>toLocaleUpperCase("en")</c> for every character up to U+FFFF:
    /// these nine are the only ones whose capital a pattern can hold and .NET's differs. Only for the table's match: it
    /// isn't English upper-casing for any other text.
    /// </summary>
    internal static string English(string s)
    {
        var upper = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            var longer = ch switch
            {
                '\u0131' => "I",
                '\u00DF' => "SS",
                '\uFB00' => "FF",
                '\uFB01' => "FI",
                '\uFB02' => "FL",
                '\uFB03' => "FFI",
                '\uFB04' => "FFL",
                '\uFB05' or '\uFB06' => "ST",
                _ => null,
            };
            if (longer is null) upper.Append(char.ToUpperInvariant(ch));
            else upper.Append(longer);
        }
        return upper.ToString();
    }

    /// <summary>
    /// A character as the table reads it, as tafs cloud's <c>taxIdChar</c>: a full-width form (U+FF01 to U+FF5E) as its ASCII
    /// character, the ideographic space as a space, an Arabic-Indic digit (U+0660 to U+0669, U+06F0 to U+06F9) as 0 to 9; any
    /// other as it is. Only for the match: the id is kept as typed.
    /// </summary>
    public static char Ascii(char ch) => ch switch
    {
        >= '\uFF01' and <= '\uFF5E' => (char)(ch - 0xFEE0),
        '\u3000' => ' ',
        >= '\u0660' and <= '\u0669' => (char)('0' + (ch - 0x0660)),
        >= '\u06F0' and <= '\u06F9' => (char)('0' + (ch - 0x06F0)),
        _ => ch,
    };

    /// <summary>Whether the country has no business tax id to ask for (the table's <c>name: null</c>); one not listed has.</summary>
    public static bool AsksNone(string country) =>
        Data.Value.Countries.TryGetValue(country.ToUpperInvariant(), out var listed) && listed.Name is null;

    /// <summary>A control or format character, or a line or paragraph separator: none is printed on an invoice.</summary>
    static bool Hidden(Rune r) => Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format
        or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
}
