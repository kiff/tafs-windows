namespace Tafs.Core.SignIn;

/// <summary>
/// tafs's legal pages on kiff.dev, in the person's language where it has them: the signed-out window, Account and the plans
/// link them.
/// </summary>
public static class SignInScreen
{
    /// <summary>
    /// The languages kiff.dev has tafs's Terms and Privacy policy in, besides English, at
    /// <c>kiff.dev/&lt;lang&gt;/tafs/terms</c> and <c>/&lt;lang&gt;/tafs/privacy</c>, by KIFF's code (checked against kiff.dev,
    /// 22 Nov). The English pages govern.
    /// </summary>
    public static readonly IReadOnlySet<string> LegalLanguages = new HashSet<string>
    {
        "de", "es", "fr", "it", "nl", "pl", "pt", "ko", "ja", "et", "lt", "lv", "cs", "sk", "sl", "hu", "ro", "bg", "hr", "tr",
        "id", "vi", "th", "zh", "ar", "sr", "sq", "ka", "hy", "az", "bn", "he", "ca", "mk", "mn", "ne", "km", "lo", "el", "tk", "hi", "ur",
        // Brazilian Portuguese has its own pages, in lower case (kiff.dev answers 404 for /pt-BR/).
        "pt-br",
    };

    /// <summary>
    /// The code kiff.dev serves a language's legal pages under, if it has them: KIFF's code, so Traditional Chinese is "zh" and
    /// Latin Serbian "sr" (the iPad's <c>Legal.translated</c>). Brazilian Portuguese has its own pages, "pt-br", in lower case;
    /// plain Portuguese stays on "pt".
    /// </summary>
    public static string? LegalCode(string language)
    {
        var code = language switch { "zh-Hant" => "zh", "sr-Latn" => "sr", "pt-BR" => "pt-br", _ => language };
        return LegalLanguages.Contains(code) ? code : null;
    }

    /// <summary>tafs's own Terms, in the app's language where kiff.dev has it, else in English.</summary>
    public static Uri Terms(string language) => Legal(language, "terms");

    /// <summary>tafs's own Privacy policy, in the app's language where kiff.dev has it, else in English.</summary>
    public static Uri Privacy(string language) => Legal(language, "privacy");

    static Uri Legal(string language, string page) =>
        new(LegalCode(language) is { } code ? $"https://kiff.dev/{code}/tafs/{page}" : $"https://kiff.dev/tafs/{page}");
}
