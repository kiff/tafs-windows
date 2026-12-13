using Tafs.Core.Words;
namespace Tafs.Core.Tests.Strings;

[Part("strings")]
public class RelativeTimeTests
{
    static readonly DateTimeOffset Now = new(2026, 11, 22, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("en", 3, "3 hours ago")]
    [InlineData("ja", 3, "3 時間前")]
    [InlineData("ar", 1, "قبل ساعة واحدة")]
    [InlineData("ar", 2, "قبل ساعتين")]
    [InlineData("ar", 3, "قبل 3 ساعات")]
    [InlineData("ar", 11, "قبل 11 ساعة")]
    [InlineData("he", 2, "לפני שעתיים")]
    [InlineData("he", 5, "לפני 5 שעות")]
    [InlineData("lt", 10, "prieš 10 valandų")]
    [InlineData("lt", 21, "prieš 21 valandą")]
    public void Hours_ago_read_as_CLDR_writes_them(string language, int hours, string said) =>
        Assert.Equal(said, RelativeTime.Ago(language, Now.AddHours(-hours), Now));

    [Fact]
    public void A_language_CLDR_lacks_says_it_in_English() =>
        Assert.Equal("3 hours ago", RelativeTime.Ago("xx", Now.AddHours(-3), Now));
}

[Part("strings")]
public class LocaleTests
{
    [Fact]
    public void Portuguese_formats_as_CLDR_s_pt_as_on_the_iPad() => Assert.Equal("pt", Locale.Culture("pt").Name);

    [Fact]
    public void Arabic_dates_are_Gregorian_with_Latin_digits()
    {
        var at = new DateTime(2026, 11, 22);
        Assert.IsType<System.Globalization.GregorianCalendar>(Locale.Culture("ar").DateTimeFormat.Calendar);
        Assert.Contains("2026", at.ToString("d MMMM yyyy", Locale.Culture("ar")));
    }

    [Theory]
    [InlineData("ar", true)]
    [InlineData("he", true)]
    [InlineData("ur", true)]
    [InlineData("ar-EG", true)]
    [InlineData("he_IL", true)]
    [InlineData("fr", false)]
    [InlineData("ja", false)]
    [InlineData("zh-Hant", false)]
    [InlineData("sr-Latn", false)]
    public void Arabic_Hebrew_and_Urdu_read_right_to_left(string language, bool rtl) => Assert.Equal(rtl, Locale.RightToLeft(language));

    /// <summary>
    /// The direction is CLDR's, not a list: languages tafs doesn't ship yet read right to left, a script wins over the language's
    /// usual one, and a tag that isn't one reads left to right.
    /// </summary>
    [Theory]
    [InlineData("fa", true)]
    [InlineData("ps", true)]
    [InlineData("sd", true)]
    [InlineData("ckb", true)]
    [InlineData("yi", true)]
    [InlineData("ug", true)]
    [InlineData("uz-Arab", true)]
    [InlineData("pa-Arab", true)]
    // Planted: the tag's "_" not read as "-". A platform's "uz_Arab" is the same language, right to left.
    [InlineData("uz_Arab", true)]
    [InlineData("ar_SA", true)]
    [InlineData("uz", false)]
    [InlineData("pa", false)]
    [InlineData("az-Latn", false)]
    [InlineData("", false)]
    [InlineData("not a tag", false)]
    public void The_direction_is_CLDR_s(string language, bool rtl) => Assert.Equal(rtl, Locale.RightToLeft(language));

    public static IEnumerable<object[]> Shipped() => WordBook.Shipped(SharedFiles.Strings).Select(l => new object[] { l });

    /// <summary>Every shipped language keeps its direction: Arabic, Hebrew and Urdu right to left, every other left to right.</summary>
    [Theory]
    [MemberData(nameof(Shipped))]
    public void Every_shipped_language_keeps_its_direction(string language) =>
        Assert.Equal(language is "ar" or "he" or "ur", Locale.RightToLeft(language));

    /// <summary>
    /// Right to left is bidi class R or AL, whatever the character: the Arabic question mark and the tatweel count. Digits
    /// (Arabic-Indic too), vowel marks and the Arabic comma aren't R or AL, and the direction marks never decide, so a line
    /// of them alone doesn't take the layout's direction. Written with escapes: no literal right-to-left text in source.
    /// </summary>
    [Theory]
    [InlineData("taf \u0648\u0627\u062d\u062f \u064a\u0639\u0645\u0644.", true)] // Arabic, after a Latin "taf"
    [InlineData("\u05e4\u05e8\u05d8\u05d9\u05dd", true)] // Hebrew
    [InlineData("\u062a\u0641\u0635\u06cc\u0644", true)] // Urdu
    [InlineData("\u0710\u0712", true)] // Syriac
    [InlineData("\ufb1d\ufe8d", true)] // presentation forms
    [InlineData("\U00010800", true)] // Cypriot, outside the BMP
    [InlineData("Refunds \u061f", true)] // the Arabic question mark is AL, though not a letter
    [InlineData("\u061b", true)] // the Arabic semicolon, AL
    [InlineData("\u0640", true)] // the tatweel, AL
    [InlineData("\u05be", true)] // the Hebrew maqaf, R
    [InlineData("Who's in?", false)]
    [InlineData("1 taf", false)]
    [InlineData("\u0661\u0662\u0663 \u06f4", false)] // Arabic-Indic digits (AN) and an extended one (EN)
    [InlineData("\u064b\u0670", false)] // Arabic vowel marks (NSM)
    [InlineData("\u060c", false)] // the Arabic comma, CS
    [InlineData("\u200fRefunds!", false)] // U+200F is R, but a direction mark never decides
    [InlineData("\u061cRefunds!", false)] // U+061C is AL, but a direction mark never decides
    [InlineData("\u200f\u2067\u2069", false)] // direction marks and isolates
    [InlineData("", false)]
    public void Right_to_left_is_bidi_s_R_or_AL_without_the_marks(string text, bool has) =>
        Assert.Equal(has, Locale.HoldsRightToLeft(text));

    /// <summary>
    /// Only a line that holds a character of bidi class R or AL takes a right-to-left layout's direction; any other line reads
    /// as written, so a taf's English name keeps its "?" at its end. In a left-to-right layout every line reads as written.
    /// </summary>
    [Theory]
    [InlineData("taf \u0648\u0627\u062d\u062f", true, true)]
    [InlineData("Who's in?", true, false)]
    [InlineData("12:30", true, false)]
    [InlineData("taf \u0648\u0627\u062d\u062f", false, false)]
    [InlineData("Who's in?", false, false)]
    public void A_line_takes_the_layout_s_direction_only_with_a_right_to_left_letter(string text, bool rightToLeftLayout, bool takes) =>
        Assert.Equal(takes, Locale.TakesLayoutDirection(text, rightToLeftLayout));

    /// <summary>
    /// A line that reads in its own direction is drawn without a leading U+200F or U+061C in any paragraph, which its first
    /// strong character would otherwise make right to left, and keeps a leading U+200E. A line that takes the layout's
    /// direction, and every line in a left-to-right layout, is drawn as it is.
    /// </summary>
    [Theory]
    [InlineData("\u200fRefunds!", true, "Refunds!")]
    [InlineData("\u061cRefunds!", true, "Refunds!")]
    [InlineData("\u200f\u200eRefunds!\n\u061cRefunds!", true, "\u200eRefunds!\nRefunds!")]
    [InlineData("\u200e10:30 \u2013 11:00", true, "\u200e10:30 \u2013 11:00")]
    [InlineData("Refunds \u200f!", true, "Refunds \u200f!")] // only a paragraph's leading marks
    [InlineData("\u200ftaf \u0648\u0627\u062d\u062f", true, "\u200ftaf \u0648\u0627\u062d\u062f")] // takes the layout's direction
    [InlineData("\u200fRefunds!", false, "\u200fRefunds!")]
    [InlineData("", true, "")]
    public void A_line_in_its_own_direction_drops_a_leading_right_to_left_mark(string text, bool rightToLeftLayout, string drawn) =>
        Assert.Equal(drawn, Locale.Drawn(text, rightToLeftLayout));

    /// <summary>Arabic's and Urdu's letters join, so their monospaced text is drawn in the plain face; Hebrew's don't.</summary>
    [Theory]
    [InlineData("ar", true)]
    [InlineData("ar-EG", true)]
    [InlineData("ur", true)]
    [InlineData("he", false)]
    [InlineData("en", false)]
    [InlineData("hi", false)]
    public void Arabic_letters_join(string language, bool joined) => Assert.Equal(joined, Locale.JoinedScript(language));

    /// <summary>
    /// The small spaced headings drop the monospaced face and the spacing in a script spacing pulls apart (the iPad's
    /// <c>Eyebrow.ideographic</c>), and keep both in Latin, Cyrillic, Hebrew, Georgian and Armenian.
    /// </summary>
    [Theory]
    [InlineData("ja", true)]
    [InlineData("ko", true)]
    [InlineData("zh-Hant", true)]
    [InlineData("ar", true)]
    [InlineData("ur", true)]
    [InlineData("hi", true)]
    [InlineData("ne", true)]
    [InlineData("bn", true)]
    [InlineData("th", true)]
    [InlineData("lo", true)]
    [InlineData("km", true)]
    [InlineData("en", false)]
    [InlineData("pt-BR", false)]
    [InlineData("bg", false)]
    [InlineData("he", false)]
    [InlineData("ka", false)]
    [InlineData("hy", false)]
    public void Small_headings_drop_the_spaced_face_where_spacing_breaks_the_word(string language, bool plain) =>
        Assert.Equal(plain, Locale.PlainEyebrow(language));
}

[Part("strings")]
public class IsolatedValuesTests
{
    [Fact]
    public void A_right_to_left_line_sets_each_value_apart_and_a_left_to_right_one_doesn_t()
    {
        // Ordinal: a culture's comparison ignores the isolates, which are what's checked here.
        Assert.Contains("\u20685\u2069", WordBook.Load(SharedFiles.Strings, "ar").Get("needs_you.tab_label", ("n", "5")), StringComparison.Ordinal);
        Assert.Contains("\u20685\u2069", WordBook.Load(SharedFiles.Strings, "he").Get("needs_you.tab_label", ("n", "5")), StringComparison.Ordinal);
        Assert.DoesNotContain("\u2068", WordBook.Load(SharedFiles.Strings, "fr").Get("needs_you.tab_label", ("n", "5")), StringComparison.Ordinal);
    }
}

[Part("strings")]
public class WithoutDirectionTests
{
    [Fact]
    public void A_value_can_t_close_its_isolate_or_turn_the_line() =>
        Assert.Equal("\u2068ab\u2069", Locale.Isolated("a\u2069\u202Eb\u200F"), StringComparer.Ordinal);
}
