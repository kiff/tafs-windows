using System.Security.Cryptography;
using Tafs.Core.Words;

namespace Tafs.Core.Kiff;

/// <summary>One of KIFF's lines for a connection: the operation it's about (none for the whole connection), its kind and its text.</summary>
public sealed record ProfileLine(string? Op, string Kind, string Text)
{
    /// <summary>What KIFF can't check for this connection (missing, probation): shown in amber.</summary>
    public bool Caution => Kind is "missing" or "probation";
}

/// <summary>
/// KIFF's words for a connection's profile (<c>kiff.words.v2</c>, the words without KIFF's own bookkeeping), as the iPad's <c>ProfileWords</c>: what the person reads
/// before approving a connection, and signs. KIFF writes them, never Coach or the app: each line's text is shown verbatim, in
/// order. They're read with the session (<c>POST /v1/profiles/words?v=2</c>, the profile's RFC 8785 form as the body) and checked
/// against the profile shown before they're shown: approving then signs both digests into planque's approve body. They're asked
/// in the app's language (<c>lang=</c>) when it's one KIFF writes and not English; <see cref="Lang"/> is the language KIFF's
/// answer says its words are in (inside the words, so their digest covers it), none for English, and is signed as
/// <c>words_lang</c> only when it's there.
/// </summary>
public sealed record ProfileWords(IReadOnlyList<ProfileLine> Lines, string ProfileSha256, string WordsSha256, string? Lang = null)
{
    public const string Path = "/v1/profiles/words?v=2";
    public const string Version = "kiff.words.v2";

    /// <summary>
    /// The languages KIFF writes words in besides English, by KIFF's exact tags. Every word folder the app ships other than en is
    /// one of them; KIFF also writes some the app has no folder for yet.
    /// </summary>
    public static readonly IReadOnlySet<string> KiffLanguages = new HashSet<string>(StringComparer.Ordinal)
    {
        "ar", "az", "bg", "bn", "ca", "cs", "de", "dv", "dz", "el", "es", "et", "fr", "he", "hi", "hr", "hu", "hy", "id", "it", "ja",
        "ka", "km", "ko", "lo", "lt", "lv", "mk", "mn", "ne", "nl", "pl", "pt", "pt-BR", "ro", "si", "sk", "sl", "sq", "sr-Latn",
        "ta", "tg", "th", "tk", "tr", "ur", "vi", "zh-Hant",
    };

    /// <summary>The <c>lang</c> to ask KIFF for, from the app's language: none for English or a language KIFF doesn't write.</summary>
    public static string? AskedLang(string? appLanguage) =>
        appLanguage is { } l && l != "en" && KiffLanguages.Contains(l) ? l : null;

    /// <summary>The words route, with <c>&amp;lang=</c> when <paramref name="lang"/> is a language to ask for.</summary>
    public static string PathFor(string? lang) => lang is null ? Path : Path + "&lang=" + Uri.EscapeDataString(lang);

    /// <summary>
    /// Whether KIFF's answer to a request asked in <paramref name="sentLang"/> is to be asked again in English (no <c>lang</c>):
    /// a 400 to a request that carried a language. English words are then drawn and signed as English.
    /// </summary>
    public static bool AskAgainInEnglish(int status, string? sentLang) => status == 400 && sentLang is not null;

    /// <summary>The hex SHA-256 of a JSON value's RFC 8785 form.</summary>
    public static string Digest(JcsValue value) => Convert.ToHexString(SHA256.HashData(Jcs.Canonical(value))).ToLowerInvariant();

    /// <summary>The body KIFF renders: the profile, canonical.</summary>
    public static byte[] Body(JcsValue profile) => Jcs.Canonical(profile);

    /// <summary>
    /// KIFF's answer, checked against <paramref name="profile"/>, the profile shown: its version, that the words are for that
    /// profile, and that they're the ones their digest names. Otherwise why, in the iPad's words, and nothing to approve.
    /// </summary>
    public static (ProfileWords? Words, string? Why) Checked(WordBook w, byte[] answer, JcsValue profile)
    {
        JcsValue parsed;
        try { parsed = Jcs.Parse(answer); }
        catch (Jcs.Failure) { return NotWords(w); }
        if (parsed["words"] is not { } words || words["v"]?.AsString != Version || parsed["profile_sha256"]?.AsString is not { } profileSha
            || parsed["words_sha256"]?.AsString is not { } wordsSha || words["lines"]?.AsArray is not { } raw) return NotWords(w);
        // The language is KIFF's answer's own, inside the words: never the one asked for.
        var lang = words["lang"];
        if (lang is not null && lang.AsString is null) return NotWords(w);
        if (Digest(profile) != profileSha) return (null, w.Get("connect.words_another_connection_than_one"));
        if (Digest(words) != wordsSha) return (null, w.Get("kiff.kiff_words_do_not_match"));
        var lines = new List<ProfileLine>();
        foreach (var line in raw)
        {
            if (line["kind"]?.AsString is not { } kind || line["text"]?.AsString is not { } text) return NotWords(w);
            lines.Add(new(line["op"]?.AsString, kind, text));
        }
        return (new(lines, profileSha, wordsSha, lang?.AsString), null);
    }

    static (ProfileWords?, string?) NotWords(WordBook w) => (null, w.Get("connect.kiff_words_connection_could_not"));

    /// <summary>Whether these words are for exactly <paramref name="profile"/>: the only words shown for a grant.</summary>
    public bool For(JcsValue profile) => Digest(profile) == ProfileSha256;
}
