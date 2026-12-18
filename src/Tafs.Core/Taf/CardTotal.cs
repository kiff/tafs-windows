using System.Collections.Concurrent;
using System.Globalization;
using Tafs.Core.Words;

namespace Tafs.Core.Taf;

/// <summary>
/// An amount as KIFF gives it (the iPad's Money): an integer, its unit (a currency code such as "EUR", another unit, or
/// none) and its decimal places. Without a unit it's a bare number, scale 0: the app never guesses a currency or a scale.
/// </summary>
public sealed record KiffAmount
{
    public KiffAmount(long minor, string? unit, int scale)
    {
        Minor = minor;
        Unit = string.IsNullOrWhiteSpace(unit) ? null : unit;
        Scale = Unit is null ? 0 : Math.Max(0, scale);
    }

    public long Minor { get; }
    public string? Unit { get; }
    public int Scale { get; }

    /// <summary>
    /// The most decimal places an amount is written with, as the iPad's <c>Money</c>: past it, 10 to that power overflows,
    /// so KIFF's amount isn't read as a figure at all.
    /// </summary>
    public const int MaxScale = 18;

    /// <summary>Its scale is one a figure can be written with (<see cref="MaxScale"/>).</summary>
    public bool Writable => Scale <= MaxScale;

    public static KiffAmount Euros(decimal euros) => new((long)decimal.Round(euros * 100), "EUR", 2);

    /// <summary>The same unit and scale: amounts that can be taken from one another.</summary>
    public bool SameKind(KiffAmount other) => Unit == other.Unit && Scale == other.Scale;

    /// <summary>
    /// As shown in the app's language, never the PC's region: "€2,000" (a currency keeps its own symbol and isn't
    /// converted), "1,500 credits" for another unit, "30,000" for none. Decimals only when it has some. With a scale past
    /// <see cref="MaxScale"/>, "–": no amount rather than a wrong one, and never a crash on KIFF's answer.
    /// </summary>
    public string Figure(WordBook w)
    {
        if (!Writable) return "–";
        var culture = Tafs.Core.Words.Locale.Culture(w.Language);
        var value = Minor / (decimal)Math.Pow(10, Scale);
        var places = value == decimal.Truncate(value) ? 0 : Scale;
        if (Unit is null) return value.ToString("N" + places, culture);
        if (Symbol(Unit, culture) is { } symbol)
        {
            var format = (NumberFormatInfo)culture.NumberFormat.Clone();
            format.CurrencySymbol = symbol;
            // The symbol never wraps away from its number: the space between them doesn't break.
            return value.ToString("C" + places, format).Replace(' ', '\u00A0');
        }
        return $"{value.ToString("N" + places, culture)} {Unit}";
    }

    /// <summary>As shown on its own: the figure, or for a bare number, saying it has none ("30,000 (no currency)").</summary>
    public string Formatted(WordBook w) => Unit is null ? w.Get("card.no_currency", ("amount", Figure(w))) : Figure(w);

    static readonly ConcurrentDictionary<(string, string), string?> Symbols = new();

    /// <summary>
    /// A currency code's symbol as the app's language writes it: its own region's when that region uses the currency
    /// ("€" in French), else another region of the same language that does ("€" in English, from Ireland), else the code
    /// itself ("USD" in French). None for a code no region uses: then it's a unit, not a currency.
    /// </summary>
    static string? Symbol(string code, CultureInfo language) => Symbols.GetOrAdd((code.ToUpperInvariant(), language.TwoLetterISOLanguageName), key =>
    {
        var (c, lang) = key;
        var regions = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
            .Select(ci => (Culture: ci, Region: Region(ci)))
            .Where(x => x.Region?.ISOCurrencySymbol == c)
            .ToList();
        if (regions.Count == 0) return null;
        var own = CultureInfo.CreateSpecificCulture(language.Name);
        return regions.FirstOrDefault(x => x.Culture.Name == own.Name).Region?.CurrencySymbol
            ?? regions.FirstOrDefault(x => x.Culture.TwoLetterISOLanguageName == lang).Region?.CurrencySymbol
            ?? c;
    });

    static RegionInfo? Region(CultureInfo ci)
    {
        try { return new RegionInfo(ci.Name); }
        catch (ArgumentException) { return null; }
    }
}

/// <summary>
/// A Card's spending window: KIFF's own name for it and its words, as the iPad's Window. <paramref name="Label"/> ends a
/// limit ("a day"); <paramref name="Current"/> is its use so far ("today"). A window this app doesn't know reads as sent.
/// </summary>
public sealed record CardWindow(string Raw, string Label, string Current)
{
    /// <summary>Ends an amount's total: "in total a day" for a day's, so a bare number reads apart from a count.</summary>
    public string SumLabel(WordBook w) => Raw == "calendar_day" ? w.Get("card.window.in_total_window", ("window", Label)) : Label;

    static readonly Dictionary<string, (string Each, string Now)> Known = new()
    {
        ["calendar_day"] = ("card.window.a_day", "card.window.today"),
        // The sample's week ("€25,000 a week"), as the iPad's and Android's: KIFF's own week is rolling_7d.
        ["week"] = ("card.window.a_week", "card.window.this_week"),
        ["rolling_24h"] = ("card.window.any_day", "card.window.last_day"),
        ["rolling_7d"] = ("card.window.any_week", "card.window.last_week"),
        ["rolling_1h"] = ("card.window.any_hour", "card.window.last_hour"),
        ["lifetime"] = ("card.window.in_total", "card.window.so_far"),
    };

    /// <summary>
    /// KIFF's window in the app's own words for the windows it knows, in the person's language; tafs cloud's words only for
    /// a window the app doesn't know, then KIFF's name. tafs cloud's words came first before, and where tafs cloud has no
    /// words for the language (Arabic, Hebrew, Urdu) its English "today" went into an Arabic line.
    /// </summary>
    public static CardWindow Of(WordBook w, string raw, string? each = null, string? now = null) =>
        Known.TryGetValue(raw, out var k)
            ? new(raw, w.Get(k.Each), w.Get(k.Now))
            : new(raw, each ?? raw, now ?? raw);
}

/// <summary>
/// A Card's money total for its window, as KIFF says it: its limit at the ceiling it has now, and what it has used (null
/// when KIFF couldn't read it, never zero). With extra room: the room, the Card's own limit without it, and when the room
/// ends, always shown apart, never summed into the Card's own limit. <paramref name="Pending"/> is what of its use is from
/// calls the tool refused, and <paramref name="UnitWords"/> why it has no currency, both in KIFF's words as sent.
/// </summary>
public sealed record CardTotal(KiffAmount Limit, KiffAmount? Used, CardWindow Window, KiffAmount? Extra = null, KiffAmount? Base = null,
    DateTimeOffset? RoomEnds = null, string? Pending = null, string? UnitWords = null)
{
    /// <summary>
    /// What's left of the limit in this window, as KIFF says it (<c>remaining</c>, passed on by tafs cloud beside a use KIFF
    /// read): never below zero, and never worked out here from the limit and the use. None when it isn't served.
    /// </summary>
    public KiffAmount? Remaining { get; init; }

    /// <summary>When a calendar day's total starts again (<c>window_end</c>); none for a rolling or lifetime total.</summary>
    public DateTimeOffset? WindowEnd { get; init; }
}

/// <summary>
/// A Card's count of calls for its window: its limit, how many it has made (null when KIFF couldn't read it), and the
/// extra room, own limit and room's end and pending use when KIFF says them, kept for the Card tab.
/// </summary>
public sealed record CallsTotal(int Limit, int? Used, CardWindow Window, int? Extra = null, int? Base = null, DateTimeOffset? RoomEnds = null,
    string? Pending = null)
{
    /// <summary>How many calls are left in this window, as KIFF says it (<c>remaining</c>); never worked out here. None when it isn't served.</summary>
    public int? Remaining { get; init; }

    /// <summary>When a calendar day's count starts again (<c>window_end</c>); none for a rolling or lifetime count.</summary>
    public DateTimeOffset? WindowEnd { get; init; }
}
