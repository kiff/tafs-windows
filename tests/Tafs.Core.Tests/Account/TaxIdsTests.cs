using System.Globalization;
using System.Text.Json;
using Tafs.Core.Account;
using Tafs.Core.Tests.Ci;

namespace Tafs.Core.Tests.Account;

/// <summary>
/// A company's tax id by its invoice country, against tafs's pinned <c>contracts/tax-ids.json</c>: each listed country's own
/// example fits and its other doesn't, as every reader of the table tests; any other country's id is taken as typed.
/// </summary>
[Part("account")]
public class TaxIdsTests
{
    static readonly JsonElement Table =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "shared", "contracts", "tax-ids.json"))).RootElement;

    public static IEnumerable<object[]> Shaped() =>
        Table.GetProperty("countries").EnumerateArray().Where(c => c.GetProperty("pattern").ValueKind == JsonValueKind.String)
            .Select(c => new object[] { c.GetProperty("country").GetString()!, c.GetProperty("fits").GetString()!, c.GetProperty("doesnt").GetString()! });

    [Theory]
    [MemberData(nameof(Shaped))]
    public void Each_country_s_own_example_fits_and_its_other_doesn_t(string country, string fits, string doesnt)
    {
        Assert.Equal(fits, TaxIds.Of(fits, country));
        Assert.Null(TaxIds.Of(doesnt, country));
        // In small letters, and with the country written in small letters, it's the same id, kept as typed.
        Assert.Equal(fits.ToLowerInvariant(), TaxIds.Of(fits.ToLowerInvariant(), country.ToLowerInvariant()));
    }

    [Fact]
    public void An_id_is_kept_as_typed_with_its_separators_and_checked_without_them()
    {
        Assert.Equal("DE 123.456-789", TaxIds.Of("  DE 123.456-789 ", "DE"));
        Assert.Equal("12.ABC.345/01DE-35", TaxIds.Of("12.ABC.345/01DE-35", "BR"));
        // Pasted from a PDF, with no-break and narrow spaces, as tafs cloud takes it.
        Assert.Equal("FR\u202F40\u00A0303\u202F265\u202F045", TaxIds.Of("FR\u202F40\u00A0303\u202F265\u202F045", "FR"));
        // Only the table's separators: an em space isn't one, as tafs cloud reads it.
        Assert.Null(TaxIds.Of("FR\u200340303265045", "FR"));
        // Greece writes its VAT id with EL; a Swiss UID on an Estonian address isn't Estonia's.
        Assert.NotNull(TaxIds.Of("EL123456789", "GR"));
        Assert.Null(TaxIds.Of("CHE123456789", "EE"));
        // The letters are upper-cased as in English, whatever the PC's language: Turkish would make "i" a dotted "İ".
        var was = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.NotNull(TaxIds.Of("ie1234567wi", "IE"));
        }
        finally { CultureInfo.CurrentCulture = was; }
    }

    [Fact]
    public void An_id_typed_on_a_phone_keyboard_is_read_as_the_table_reads_it_and_kept_as_typed()
    {
        // Full-width forms (a Japanese or Chinese keyboard), the ideographic space between them.
        Assert.Equal("２７ＡＡＰＦＵ０９３９Ｆ１ＺＷ", TaxIds.Of("２７ＡＡＰＦＵ０９３９Ｆ１ＺＷ", "IN"));
        Assert.Equal("12\u3000345\u3000678\u3000901", TaxIds.Of("12\u3000345\u3000678\u3000901", "AU"));
        // Arabic-Indic digits, and the Persian ones.
        Assert.Equal("١٢٣٤٥٦٧٨٩٠١", TaxIds.Of("١٢٣٤٥٦٧٨٩٠١", "AU"));
        Assert.Equal("۱۰۰۱۲۳۴۵۶۷۰۰۰۰۳", TaxIds.Of("۱۰۰۱۲۳۴۵۶۷۰۰۰۰۳", "AE"));
        // The thin space, the en dash and the minus sign phones and PDFs put in.
        Assert.NotNull(TaxIds.Of("12\u2009345\u2009678\u2009901", "AU"));
        Assert.NotNull(TaxIds.Of("ATU\u201312345678", "AT"));
        Assert.NotNull(TaxIds.Of("ATU\u221212345678", "AT"));
        // Read as ASCII, the shape still has to fit: 14 digits aren't a TRN, and another script's digits (Devanagari) aren't
        // read as anything.
        Assert.Null(TaxIds.Of("١٠٠١٢٣٤٥٦٧٠٠٠٠", "AE"));
        Assert.Null(TaxIds.Of("DE१२३४५६७८९", "DE"));
        Assert.Equal('A', TaxIds.Ascii('Ａ'));
        Assert.Equal('~', TaxIds.Ascii('～'));
        Assert.Equal('[', TaxIds.Ascii('［'));
        Assert.Equal('｟', TaxIds.Ascii('｟'));
    }

    [Fact]
    public void An_id_holding_a_character_that_draws_nothing_is_refused_before_the_trim()
    {
        // Blank to the eye, in a country that takes any id as typed: it would print blank on an invoice.
        Assert.Null(TaxIds.Of("\u3164", "KY"));
        Assert.Null(TaxIds.Of("\u2800", "SG"));
        Assert.Null(TaxIds.Of("\uFFA0", "KW"));
        Assert.Null(TaxIds.Of("KW-REF\u28000042", "KW"));
        // A byte-order mark pasted at either end is refused, never trimmed away, as tafs cloud does.
        Assert.Null(TaxIds.Of("\uFEFFDE123456789", "DE"));
        Assert.Null(TaxIds.Of("DE123456789\uFEFF", "DE"));
        Assert.Null(TaxIds.Of("\uFEFF201912345K", "SG"));
        // A hidden character .NET's Trim would take away is refused too: checked on the id as typed.
        Assert.Null(TaxIds.Of("DE123456789\n", "DE"));
        Assert.Null(TaxIds.Of("\tDE123456789", "DE"));
        Assert.Null(TaxIds.Of("DE123456789\u2028", "DE"));
        Assert.Null(TaxIds.Of("\u0085201912345K", "SG"));
        // A space at an end is still trimmed, the ideographic one too.
        Assert.Equal("DE123456789", TaxIds.Of("DE123456789\u3000", "DE"));
    }

    [Fact]
    public void Only_a_country_the_table_says_has_no_business_tax_id_asks_a_company_for_none()
    {
        Assert.True(TaxIds.AsksNone("KY"));
        Assert.True(TaxIds.AsksNone("kw"));
        Assert.False(TaxIds.AsksNone("DE"));
        Assert.False(TaxIds.AsksNone("AI")); // a name with no shape: one is asked for, taken as typed
        Assert.False(TaxIds.AsksNone("MC")); // not listed: one is asked for
    }

    [Fact]
    public void A_country_with_no_shape_or_not_listed_takes_one_printable_line_as_typed()
    {
        Assert.Equal("201912345K", TaxIds.Of("201912345K", "SG"));
        Assert.Equal("ABC 123", TaxIds.Of("ABC 123", "BM"));
        Assert.Equal("株式会社 123", TaxIds.Of("株式会社 123", "ZZ"));
        Assert.Equal(new string('7', TaxIds.FreeMax), TaxIds.Of(new string('7', TaxIds.FreeMax), "ZZ"));
        Assert.Null(TaxIds.Of(new string('7', TaxIds.FreeMax + 1), "ZZ"));
        Assert.Null(TaxIds.Of("   ", "ZZ"));
        Assert.Null(TaxIds.Of(null, "ZZ"));
        Assert.Null(TaxIds.Of("12\u202E34", "ZZ"));
        Assert.Null(TaxIds.Of("12\n34", "ZZ"));
        Assert.Null(TaxIds.Of("12\u202834", "ZZ"));
        // The joiners aren't on the shared hidden list: only the check after the trim refuses them.
        Assert.Null(TaxIds.Of("12\u200d34", "ZZ"));
        Assert.Null(TaxIds.Of("12\u200c34", "ZZ"));
    }

    [Fact]
    public void Letters_are_upper_cased_as_in_english_ligatures_and_sharp_s_included_as_tafs_cloud_reads_them()
    {
        // A ligature pasted from a PDF or typed on a phone is kept as typed, and fits as its letters (toLocaleUpperCase("en")).
        Assert.Equal("\uFB0112345678", TaxIds.Of("\uFB0112345678", "FI"));
        Assert.Equal("CHE-123.456.789 MW\uFB06", TaxIds.Of("CHE-123.456.789 MW\uFB06", "CH"));
        Assert.Equal("CHE123456789MW\uFB05", TaxIds.Of("CHE123456789MW\uFB05", "CH"));
        Assert.Null(TaxIds.Of("\uFB0212345678", "FI")); // FL isn't FI
        Assert.Equal("SS", TaxIds.English("\u00DF"));
        Assert.Equal("FFIFFLFFFLST", TaxIds.English("\uFB03\uFB04\uFB00\uFB02\uFB06"));
        // A Turkish keyboard's small i, the dotless ı, is I, as in English.
        Assert.Equal("\u0131t12345678901", TaxIds.Of("\u0131t12345678901", "IT"));
        // One for one everywhere else, as before: the long s, ñ.
        Assert.Equal("SIÑ", TaxIds.English("\u017F\u0131ñ"));
        // A capital no pattern holds stays one: ǰ's is J and a combining caron, which no shape takes either way.
        Assert.Null(TaxIds.Of("\u01F012345678", "FI"));
    }
}
