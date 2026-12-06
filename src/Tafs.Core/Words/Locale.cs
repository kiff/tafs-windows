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
        try { culture = (CultureInfo)CultureInfo.GetCultureInfo(language).Clone(); }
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
    /// line with a right-to-left letter in it, as the Linux app's <c>in_layout</c> and tafs cloud's Apple alerts decide. So an
    /// Arabic line that starts with "taf" or "Coach" reads right to left, and a line with no right-to-left letter (a taf's
    /// English name, "Who's in?") reads as written, its "?" at its end.
    /// </summary>
    public static bool TakesLayoutDirection(string text, bool rightToLeftLayout) => rightToLeftLayout && HasRightToLeftLetter(text);

    /// <summary>
    /// Whether the text has a letter that reads right to left (bidi class R or AL): a letter in the Hebrew, Arabic, Syriac,
    /// Thaana, N'Ko and later blocks of U+0590–U+08FF, the presentation forms (U+FB1D–U+FDFF, U+FE70–U+FEFF), or the
    /// right-to-left planes' blocks (U+10800–U+10FFF, U+1E800–U+1EFFF). Digits, marks and punctuation don't count.
    /// </summary>
    public static bool HasRightToLeftLetter(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            var c = rune.Value;
            var inBlock = c is (>= 0x0590 and <= 0x08FF) or (>= 0xFB1D and <= 0xFDFF) or (>= 0xFE70 and <= 0xFEFF)
                or (>= 0x10800 and <= 0x10FFF) or (>= 0x1E800 and <= 0x1EFFF);
            if (inBlock && System.Text.Rune.IsLetter(rune)) return true;
        }
        return false;
    }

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
