using System.Globalization;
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

    /// <summary>`{name}` or `{name|form}`: the whole token, modifier included, is what's compared.</summary>
    [GeneratedRegex(@"\{\w+(?:\|\w+)?\}")]
    private static partial Regex Token();

    /// <summary>A markdown link, a tag (opening or closing), or an entity.</summary>
    [GeneratedRegex(@"\[[^\]]*\]\([^)]*\)|</?[A-Za-z][^>]*>|&#?\w+;")]
    private static partial Regex Markup();

    /// <summary>A URL, a web or mail address, a domain, or a phone number.</summary>
    [GeneratedRegex(@"[a-z][a-z0-9+.-]*://\S+|www\.\S+|[\w.+-]+@[\w-]+(?:\.[\w-]+)+|\b(?:[a-z0-9-]+\.)+[a-z]{2,}\b|\+?\d[\d ().-]{6,}\d",
        RegexOptions.IgnoreCase)]
    private static partial Regex Address();

    /// <summary>
    /// The served line for <paramref name="key"/> checked against the build's: <see cref="Verdict.Taken"/> and the line when
    /// it may be used, else why not. <paramref name="built"/> is null when the build has no such key.
    /// </summary>
    public static Verdict Check(string key, JsonElement served, WordBook.Shape? built, HeldList held)
    {
        if (built is null) return Verdict.NotInBuild;
        if (held.Holds(key)) return Verdict.Held;

        if (built.Text is not null)
        {
            if (served.ValueKind != JsonValueKind.String) return Verdict.WrongShape;
            return Compare(built.Text, served.GetString()!);
        }

        if (served.ValueKind != JsonValueKind.Object) return Verdict.WrongShape;
        var forms = new Dictionary<string, string>();
        foreach (var f in served.EnumerateObject())
        {
            if (f.Value.ValueKind != JsonValueKind.String) return Verdict.WrongShape;
            forms[f.Name] = f.Value.GetString()!;
        }
        if (!forms.Keys.ToHashSet().SetEquals(built.Forms!.Keys)) return Verdict.WrongForms;
        foreach (var (form, text) in built.Forms!)
        {
            var v = Compare(text, forms[form]);
            if (v != Verdict.Taken) return v;
        }
        return Verdict.Taken;
    }

    static Verdict Compare(string built, string served)
    {
        // Blank, or only spaces and direction marks: a label or a refusal is never served empty.
        if (served.All(c => char.IsWhiteSpace(c) || Invisible(c))) return Verdict.Empty;
        if (!SameBag(Tokens(built), Tokens(served))) return Verdict.WrongPlaceholders;
        if (!served.Where(Invisible).ToHashSet().IsSubsetOf(built.Where(Invisible))) return Verdict.NewControl;
        if (!Markup().Matches(served).Select(m => m.Value).ToHashSet(StringComparer.Ordinal)
                .IsSubsetOf(Markup().Matches(built).Select(m => m.Value))) return Verdict.NewMarkup;
        if (!Addresses(served).IsSubsetOf(Addresses(built))) return Verdict.NewAddress;
        return Verdict.Taken;
    }

    /// <summary>A control, format (direction marks, zero widths) or separator character.</summary>
    static bool Invisible(char c) => CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format
        or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;

    static List<string> Tokens(string text) => Token().Matches(text).Select(m => m.Value).Order(StringComparer.Ordinal).ToList();

    static bool SameBag(List<string> a, List<string> b) => a.SequenceEqual(b, StringComparer.Ordinal);

    /// <summary>Each address as compared: a phone number by its digits, anything else in lower case.</summary>
    static HashSet<string> Addresses(string text) => Address().Matches(text)
        .Select(m => Phone().IsMatch(m.Value) ? "tel:" + new string(m.Value.Where(char.IsAsciiDigit).ToArray()) : m.Value.ToLowerInvariant())
        .ToHashSet(StringComparer.Ordinal);

    [GeneratedRegex(@"^\+?\d[\d ().-]{6,}\d$")]
    private static partial Regex Phone();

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
        /// The build's own <c>held.json</c> in <paramref name="stringsRoot"/>; none when the build has no such file. One that
        /// can't be read, or whose lists aren't lists of words, holds everything.
        /// </summary>
        public static HeldList Read(string stringsRoot)
        {
            var file = Path.Combine(stringsRoot, "held.json");
            if (!File.Exists(file)) return None;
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
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return Everything; }
        }
    }
}
