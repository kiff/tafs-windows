using System.Collections.Concurrent;
using System.Globalization;

namespace Tafs.Core.Words;

/// <summary>
/// The culture each of tafs's languages formats dates, numbers and money with, as the iPad's <c>Words.locale</c> picks it,
/// and the language's direction.
/// </summary>
public static class Locale
{
    static readonly ConcurrentDictionary<string, CultureInfo> Cultures = new();

    /// <summary>
    /// The culture for a language the app speaks, as the iPad's <c>Words.locale</c> picks it: the language's own (pt is
    /// CLDR's pt, as on the iPad and Linux, though tafs's Portuguese words are Portugal's). Arabic writes the Gregorian calendar with Latin digits (the iPad's <c>ar-u-ca-gregory-nu-latn</c>; .NET formats
    /// Latin digits always); Thai keeps its Buddhist-era years, as the iPad does. A language .NET doesn't know formats as
    /// English would.
    /// </summary>
    public static CultureInfo Culture(string language) => Cultures.GetOrAdd(language, Make);

    static CultureInfo Make(string language)
    {
        CultureInfo culture;
        // Only a language that exists: Windows makes one up for any other, with this PC's own way of writing numbers.
        try { culture = (CultureInfo)CultureInfo.GetCultureInfo(language, predefinedOnly: true).Clone(); }
        catch (CultureNotFoundException) { return CultureInfo.GetCultureInfo("en"); }
        if (language == "ar" && culture.DateTimeFormat.Calendar is not GregorianCalendar)
        {
            var gregorian = culture.OptionalCalendars.OfType<GregorianCalendar>().FirstOrDefault() ?? new GregorianCalendar();
            culture.DateTimeFormat.Calendar = gregorian;
        }
        return CultureInfo.ReadOnly(culture);
    }

    /// <summary>
    /// Whether a language's letters join (Arabic, Urdu): monospaced text in it is drawn in the plain face, since a fixed-width face
    /// breaks its letters apart, as the iPad's <c>ScaledFont.design</c> and Android's <c>JOINED_SCRIPTS</c>.
    /// </summary>
    public static bool JoinedScript(string language) => language.Split('-')[0] is "ar" or "ur";

    /// <summary>
    /// Whether a language's small spaced headings (<c>TafsEyebrow</c>) drop the monospaced face and the spacing, as the iPad's
    /// <c>Eyebrow.ideographic</c>: Hangul, kana and Han, Arabic's and Urdu's joined letters, Devanagari's and Bengali's
    /// headstroke (Hindi, Nepali, Bengali) and Thai's, Lao's and Khmer's stacked marks, which spacing pulls apart. Georgian
    /// and Armenian neither join nor stack, so they keep the spaced face.
    /// </summary>
    public static bool PlainEyebrow(string language) =>
        language is "zh-Hant" || language.Split('-')[0] is "ja" or "ko" or "ar" or "ur" or "hi" or "ne" or "bn" or "th" or "lo" or "km";

    /// <summary>
    /// Whether a language reads right to left, from CLDR's data for it (<c>TextInfo.IsRightToLeft</c>), as the iPad reads
    /// <c>Locale.Language.characterDirection</c>: a language added later, or one written in another script (<c>uz-Arab</c>),
    /// needs no list changed here. A tag that isn't one reads left to right. Of tafs's, Arabic, Hebrew and Urdu.
    /// </summary>
    public static bool RightToLeft(string language)
    {
        if (string.IsNullOrWhiteSpace(language)) return false;
        try
        {
            return CultureInfo.GetCultureInfo(language.Replace('_', '-')).TextInfo.IsRightToLeft;
        }
        catch (CultureNotFoundException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether a line is laid out in the layout's direction rather than its own: only in a right-to-left layout, and only a
    /// line that holds a character of bidi class R or AL (<see cref="HoldsRightToLeft"/>), as every app decides (tafs's
    /// <c>contracts/flows/rtl-lines.json</c>). So an Arabic line that starts with "taf" or "Coach" reads right to left, and a
    /// line with none (a taf's English name, "Who's in?") reads as written, its "?" at its end.
    /// </summary>
    public static bool TakesLayoutDirection(string text, bool rightToLeftLayout) => rightToLeftLayout && HoldsRightToLeft(text);

    /// <summary>
    /// A line as the app draws it. A line that doesn't take a right-to-left layout's direction is laid out from its own first
    /// strong character (<c>DetectFromContent</c>), and U+200F (class R) and U+061C (AL) are strong. So each of its paragraphs
    /// loses a leading U+200F or U+061C, which would turn it right to left after all, and keeps a leading U+200E, which holds
    /// figures alone ("10:30 – 11:00") in the order written: as tafs cloud's alerts, Android and Linux do. A line that takes
    /// the layout's direction, or any line in a left-to-right layout, is drawn as it is.
    /// </summary>
    public static string Drawn(string text, bool rightToLeftLayout)
    {
        if (!rightToLeftLayout || HoldsRightToLeft(text)) return text;
        var drawn = new System.Text.StringBuilder(text.Length);
        var lead = true;
        foreach (var c in text)
        {
            if (EndsParagraph(c))
            {
                drawn.Append(c);
                lead = true;
                continue;
            }
            if (lead && (c is '\u200F' or '\u061C')) continue;
            if (c != '\u200E') lead = false;
            drawn.Append(c);
        }
        return drawn.ToString();
    }

    /// <summary>A paragraph separator, bidi class B: U+000A, U+000D, U+001C–U+001E, U+0085 and U+2029.</summary>
    static bool EndsParagraph(char c) => c is '\n' or '\r' or (>= '\u001C' and <= '\u001E') or '\u0085' or '\u2029';

    /// <summary>
    /// Whether the text holds a character of bidi class R or AL, Unicode's strong right to left, whatever its script, letter
    /// or not: the Arabic question mark and the tatweel count, Arabic-Indic digits and vowel marks don't. The classes come
    /// from the table every app reads (tafs's <c>contracts/unicode/bidi-r-al.json</c>, generated from the Unicode Character
    /// Database), since .NET has no public lookup. The direction marks themselves (U+200E, U+200F, U+061C) never decide,
    /// though U+200F is class R and U+061C AL.
    /// </summary>
    public static bool HoldsRightToLeft(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            var c = rune.Value;
            if (c is 0x200E or 0x200F or 0x061C) continue;
            if (InStrongRightToLeft(c)) return true;
        }
        return false;
    }

    static bool InStrongRightToLeft(int c)
    {
        var ranges = StrongRightToLeft.Value;
        int lo = 0, hi = ranges.Length - 1;
        while (lo <= hi)
        {
            var mid = (lo + hi) >>> 1;
            if (c < ranges[mid].First) hi = mid - 1;
            else if (c > ranges[mid].Last) lo = mid + 1;
            else return true;
        }
        return false;
    }

    static readonly Lazy<(int First, int Last)[]> StrongRightToLeft = new(() =>
    {
        using var table = typeof(Locale).Assembly.GetManifestResourceStream("bidi-r-al.json")
            ?? throw new InvalidOperationException("bidi-r-al.json isn't in the library: build with shared/ synced");
        using var json = System.Text.Json.JsonDocument.Parse(table);
        return json.RootElement.GetProperty("ranges").EnumerateArray()
            .Select(r => (r[0].GetInt32(), r[1].GetInt32())).ToArray();
    });

    /// <summary>
    /// A value set apart inside a line (U+2068 … U+2069), so a name or number in another direction keeps its own: the iPad's
    /// <c>Words.isolated</c>. Direction marks inside the value are taken out first (<see cref="WithoutDirection"/>), so a
    /// value can't close the isolate early or turn the rest of the line.
    /// </summary>
    public static string Isolated(string value) => "\u2068" + WithoutDirection(value) + "\u2069";

    /// <summary>The text with U+202A–U+202E, U+2066–U+2069, U+200E, U+200F and U+061C taken out, and nothing else changed (the iPad's <c>Words.withoutDirection</c>).</summary>
    public static string WithoutDirection(string text) =>
        string.Concat(text.Where(c => c is not ((>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069') or '\u200E' or '\u200F' or '\u061C')));
}
