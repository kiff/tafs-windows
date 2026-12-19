using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tafs.Core.Words;

/// <summary>
/// Words tafs cloud serves for one language (<c>GET /v1/app/words?lang=</c>: <c>{lang, version, lines}</c>), laid over the
/// built-in lines one key at a time. A served line is taken only when it has the built-in line's shape: the same key, the
/// same placeholders token for token, the same plural forms, and nothing the built-in line doesn't have (a control, format
/// or direction character, markup, a link, an address or a phone number). Anything else keeps the built-in line for that
/// key alone, and a held key (<c>held.json</c>) is never taken, whatever is served. The built-in lines are the floor.
/// </summary>
public static partial class ServedWords
{
    /// <summary>Why a served line wasn't taken; <see cref="Taken"/> when it was.</summary>
    public enum Verdict
    {
        Taken,
        NotInBuild,
        Held,
        WrongShape,
        Empty,
        WrongPlaceholders,
        WrongForms,
        NewControl,
        NewMarkup,
        NewAddress,
    }

    // The patterns are tafs's app/strings/served.py's, the reference every app's reader runs vectors/served-words.json against.

    /// <summary>Anything in braces, `{name}` or `{name|form}`: the whole token, modifier included, is what's compared.</summary>
    [GeneratedRegex(@"\{[^{}]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex Token();

    /// <summary>A markdown link, a tag (opening, closing or unclosed, a comment or doctype included), or an entity.</summary>
    [GeneratedRegex(@"\[[^\]]*\]\([^)]*\)|<\s*/?\s*[A-Za-z!][^>]*>?|&(?:[A-Za-z][A-Za-z0-9]*|#[0-9]+|#[xX][0-9A-Fa-f]+);",
        RegexOptions.CultureInvariant)]
    private static partial Regex Markup();

    /// <summary>A web address: a scheme's, or one starting <c>www.</c>.</summary>
    [GeneratedRegex(@"(?:[A-Za-z][A-Za-z0-9+.-]*://|www\.)[^\s<>()\[\]]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Url();

    /// <summary>An e-mail address.</summary>
    [GeneratedRegex(@"[^\s@<>()\[\]]+@[^\s@<>()\[\]]+\.[^\s@<>()\[\]]+", RegexOptions.CultureInvariant)]
    private static partial Regex Email();

    /// <summary>A bare domain, read once web and e-mail addresses are taken out.</summary>
    [GeneratedRegex(@"(?<![\w@.-])(?:[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?\.)+[A-Za-z]{2,24}(?![\w@-])", RegexOptions.CultureInvariant)]
    private static partial Regex Domain();

    /// <summary>A phone number: seven digits or more, with spaces, dots, dashes or brackets between.</summary>
    [GeneratedRegex(@"\+?\d(?:[\s().-]*\d){6,}", RegexOptions.CultureInvariant)]
    private static partial Regex Phone();

    /// <summary>
    /// The served line for <paramref name="key"/> checked against the build's: <see cref="Verdict.Taken"/> and the line when
    /// it may be used, else why not. <paramref name="built"/> is null when the build has no such key.
    /// </summary>
    public static Verdict Check(string key, JsonElement served, WordBook.Shape? built, HeldList held)
    {
        if (built is null) return Verdict.NotInBuild;
        if (held.Holds(key)) return Verdict.Held;

        if (built.Text is not null)
            return Text(served) is { } line ? Compare(built.Text, line) : Verdict.WrongShape;

        if (served.ValueKind != JsonValueKind.Object) return Verdict.WrongShape;
        var forms = new Dictionary<string, string>();
        foreach (var f in served.EnumerateObject())
        {
            if (Name(f) is not { } name || Text(f.Value) is not { } text) return Verdict.WrongShape;
            forms[name] = text;
        }
        if (!forms.Keys.ToHashSet().SetEquals(built.Forms!.Keys)) return Verdict.WrongForms;
        foreach (var (form, text) in built.Forms!)
        {
            var v = Compare(text, forms[form]);
            if (v != Verdict.Taken) return v;
        }
        return Verdict.Taken;
    }

    /// <summary>
    /// A JSON string's text; none for anything else, or for a string that isn't text (an escaped lone surrogate, which
    /// <see cref="JsonElement.GetString"/> refuses by throwing).
    /// </summary>
    public static string? Text(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.String) return null;
        try { return e.GetString(); }
        catch (InvalidOperationException) { return null; }
    }

    /// <summary>A property's name; none where it isn't text, as <see cref="Text"/>.</summary>
    public static string? Name(JsonProperty p)
    {
        try { return p.Name; }
        catch (InvalidOperationException) { return null; }
    }

    static Verdict Compare(string built, string served)
    {
        // Blank, or only spaces and characters that draw nothing (B2i's too): a label or a refusal is never served empty.
        if (served.EnumerateRunes().All(r => Rune.IsWhiteSpace(r) || Hidden(r) || DrawsNothing(r))) return Verdict.Empty;
        if (!SameBag(Tokens(built), Tokens(served))) return Verdict.WrongPlaceholders;
        if (!served.EnumerateRunes().Where(Hidden).ToHashSet().IsSubsetOf(built.EnumerateRunes().Where(Hidden))) return Verdict.NewControl;
        var have = Links(built);
        var added = Links(served).Where(l => !have.Contains(l)).ToList();
        if (added.Count == 0) return Verdict.Taken;
        return added.Any(l => Markup().Match(l) is { Success: true } m && m.Length == l.Length) ? Verdict.NewMarkup : Verdict.NewAddress;
    }

    /// <summary>
    /// A control, format (direction marks, zero widths) or separator character, by code point, so one outside the Basic
    /// Multilingual Plane counts too.
    /// </summary>
    internal static bool Hidden(Rune r) => Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format
        or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;

    /// <summary>
    /// Whether KIFF's words show something once drawn (<see cref="Tafs.Core.NeedsYou.KiffHeld.Visible"/>): a rune that is
    /// neither white space nor a character that draws nothing (<see cref="Hidden"/>, or the tag block U+E0000–E007F by code
    /// point, its unassigned ones included, as the iPhone and Linux list it). Words of none are no words (table B, B2g/B2h);
    /// such a character inside real words is drawn as sent.
    /// </summary>
    internal static bool Shows(string text) => Tafs.Core.NeedsYou.KiffHeld.Visible(text).EnumerateRunes()
        .Any(r => !Rune.IsWhiteSpace(r) && !Hidden(r) && !DrawsNothing(r) && r.Value is not (>= 0xE0000 and <= 0xE007F));

    /// <summary>
    /// The characters tafs cloud's own check counts as drawing nothing, as table B's B2i lists them, by code point: U+034F,
    /// U+0600 to U+0605, U+061C, U+06DD, U+070F, U+0890, U+0891, U+08E2, the Hangul fillers U+115F, U+1160, U+3164 and U+FFA0,
    /// U+17B4, U+17B5, U+180B to U+180D, U+180F, the blank braille cell U+2800, the variation selectors U+FE00 to U+FE0F,
    /// U+FFF9 to U+FFFB, U+110BD, U+110CD, U+13430 to U+1343F, U+1BCA0 to U+1BCA3 and U+1D173 to U+1D17A. By code point, not
    /// category, so a runtime whose Unicode tables are older reads them the same. They count only for whether words show:
    /// inside real words they're drawn as sent, so an emoji keeps its selector, and <see cref="Hidden"/>'s other readers
    /// don't take them.
    /// </summary>
    static bool DrawsNothing(Rune r) => r.Value is 0x034F or (>= 0x0600 and <= 0x0605) or 0x061C or 0x06DD or 0x070F
        or (>= 0x0890 and <= 0x0891) or 0x08E2 or (>= 0x115F and <= 0x1160) or (>= 0x17B4 and <= 0x17B5)
        or (>= 0x180B and <= 0x180D) or 0x180F or 0x2800 or 0x3164 or (>= 0xFE00 and <= 0xFE0F) or 0xFFA0
        or (>= 0xFFF9 and <= 0xFFFB) or 0x110BD or 0x110CD or (>= 0x13430 and <= 0x1343F) or (>= 0x1BCA0 and <= 0x1BCA3)
        or (>= 0x1D173 and <= 0x1D17A);

    /// <summary>
    /// Served words as a rules notice draws them (a row, a rule's heading, KIFF's title), as Android's <c>shownRow</c> and the
    /// iPhone's <c>Handling.shown</c>: direction marks out and a control a space (<see cref="Tafs.Core.NeedsYou.KiffHeld.Visible"/>),
    /// every character that draws nothing out, trimmed; none when nothing is left.
    /// </summary>
    internal static string? Drawn(string? text)
    {
        if (text is null) return null;
        var b = new StringBuilder(text.Length);
        foreach (var r in Tafs.Core.NeedsYou.KiffHeld.Visible(text).EnumerateRunes())
            if (!Hidden(r) && r.Value is not (>= 0xE0000 and <= 0xE007F)) b.Append(r.ToString());
        var drawn = b.ToString().Trim();
        return drawn.Length > 0 && Shows(drawn) ? drawn : null;
    }

    static List<string> Tokens(string text) => Token().Matches(text).Select(m => m.Value).Order(StringComparer.Ordinal).ToList();

    static bool SameBag(List<string> a, List<string> b) => a.SequenceEqual(b, StringComparer.Ordinal);

    /// <summary>
    /// What in a line could take a person somewhere: its markup, web and e-mail addresses as written, and, outside those,
    /// its domains in lower case and its phone numbers by their digits.
    /// </summary>
    static HashSet<string> Links(string text)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in Markup().Matches(text)) found.Add(m.Value);
        foreach (Match m in Url().Matches(text)) found.Add(m.Value);
        foreach (Match m in Email().Matches(text)) found.Add(m.Value);
        var bare = Email().Replace(Url().Replace(text, " "), " ");
        foreach (Match m in Domain().Matches(bare)) found.Add(m.Value.ToLowerInvariant());
        foreach (Match m in Phone().Matches(bare)) found.Add("tel:" + new string(m.Value.Where(char.IsDigit).ToArray()));
        return found;
    }

    /// <summary>
    /// Whether <paramref name="key"/> is held by a <c>held.json</c> (<c>{files, prefixes, keys}</c>): its feature (the part
    /// before the first dot) in <c>files</c>, a start in <c>prefixes</c>, or the key itself in <c>keys</c>.
    /// </summary>
    public sealed record HeldList(IReadOnlySet<string> Files, IReadOnlyList<string> Prefixes, IReadOnlySet<string> Keys)
    {
        public static readonly HeldList None = new(new HashSet<string>(), [], new HashSet<string>());

        public bool Holds(string key)
        {
            var dot = key.IndexOf('.');
            return (dot > 0 && Files.Contains(key[..dot])) || Prefixes.Any(p => key.StartsWith(p, StringComparison.Ordinal)) || Keys.Contains(key);
        }

        /// <summary>Holds every key: no served line is taken.</summary>
        public static readonly HeldList Everything = new(new HashSet<string>(), [""], new HashSet<string>());

        /// <summary>
        /// The build's own <c>held.json</c> in <paramref name="stringsRoot"/>. One that is missing, can't be read, or whose
        /// lists aren't lists of words, holds everything, as the reference's <c>load_held</c> refuses a missing file.
        /// </summary>
        public static HeldList Read(string stringsRoot)
        {
            var file = Path.Combine(stringsRoot, "held.json");
            if (!File.Exists(file)) return Everything;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                if (doc.RootElement.ValueKind != JsonValueKind.Object) return Everything;
                HashSet<string>? Set(string name)
                {
                    if (!doc.RootElement.TryGetProperty(name, out var a)) return new HashSet<string>(StringComparer.Ordinal);
                    if (a.ValueKind != JsonValueKind.Array || a.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.String)) return null;
                    return a.EnumerateArray().Select(e => e.GetString()!).ToHashSet(StringComparer.Ordinal);
                }
                return (Set("files"), Set("prefixes"), Set("keys")) is ({ } files, { } prefixes, { } keys)
                    ? new HeldList(files, prefixes.Order(StringComparer.Ordinal).ToList(), keys)
                    : Everything;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
            {
                return Everything;
            }
        }
    }
}
