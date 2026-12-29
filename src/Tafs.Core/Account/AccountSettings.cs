using System.Text.Json;
using Tafs.Core.Words;

namespace Tafs.Core.Account;

/// <summary>The AI-data consent's words, tafs cloud's in the person's language.</summary>
public sealed record AiConsentWords(string Title, IReadOnlyList<string> Lines, string Allow, string NotNow, string Withdraw, string Given);

/// <summary>What's new since the version a yes was given at, and the current version's lines (tafs cloud's <c>upgrade</c>).</summary>
public sealed record AiConsentUpgrade(string WhatsNew, IReadOnlyList<string> Lines);

/// <summary>
/// The person's AI-data consent, from <c>GET /v1/me/ai-consent</c> (kiff/tafs <c>docs/accounts.md</c>, "Your data and the
/// AI"), as the iPad's <c>AIConsent</c>: given or not, the version it's for, and its words. Account shows it given with
/// Withdraw, or not given with its screen.
/// </summary>
public sealed record AiConsent(bool Given, string Version, AiConsentWords Words)
{
    public const string Path = "/v1/me/ai-consent";

    /// <summary>Not now on what's new, kept for the version on every device: <c>POST {version}</c>.</summary>
    public const string UpgradeSeenPath = "/v1/me/ai-consent/upgrade-seen";

    /// <summary>The version a yes still counted was given at, where it's earlier than <see cref="Version"/>.</summary>
    public string? GivenVersion { get; init; }

    /// <summary>For a yes at an earlier version: what's new and the current version's lines, shown once (tafs cloud's <c>upgrade</c>).</summary>
    public AiConsentUpgrade? Upgrade { get; init; }

    /// <summary>
    /// A yes still counted at an earlier version, with what's new to show: asked again once, Allow or Not now, as Android's
    /// <c>upgradeDrawable</c>. Nothing is refused meanwhile, so only this brings the screen up.
    /// </summary>
    // Its screen is a whole one, as Android's: a title, Allow and Not now beside what's new and a line; a given yes's own words
    // (Drawable) ask only its Given line, so they're no measure of it.
    public bool UpgradeDrawable => Given && Drawable && ServedWords.Shows(Words.Title) && ServedWords.Shows(Words.Allow) && ServedWords.Shows(Words.NotNow)
        && Upgrade is { } u && ServedWords.Shows(u.WhatsNew) && u.Lines.Count > 0;

    /// <summary>Not now on what's new, for the version it named: <c>POST {version}</c> to <see cref="UpgradeSeenPath"/>.</summary>
    public byte[] UpgradeSeenBody() => AllowBody();

    /// <summary>One the app can draw: its version, and the words for its state.</summary>
    // Words that draw nothing are none (table B, B2g/B2h): no screen, so no Allow under blank words.
    public bool Drawable => Version.Length > 0
        && (Given ? ServedWords.Shows(Words.Given)
            : ServedWords.Shows(Words.Title) && ServedWords.Shows(Words.Allow) && Words.Lines.Any(ServedWords.Shows));

    /// <summary>Allow, for the version the person read: <c>POST {version}</c>.</summary>
    public byte[] AllowBody() => JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { ["version"] = Version });

    /// <summary><c>{consent: {given, version, words: {title, lines, allow, not_now, withdraw, given}}}</c>; none for another shape.</summary>
    public static AiConsent? Read(JsonElement answer)
    {
        if (Obj(answer, "consent") is not { } c) return null;
        var w = Obj(c, "words") ?? default;
        var lines = w.ValueKind == JsonValueKind.Object && w.TryGetProperty("lines", out var l) && l.ValueKind == JsonValueKind.Array
            ? l.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim()).Where(ServedWords.Shows).ToList()
            : [];
        var up = Obj(c, "upgrade") ?? default;
        return new(c.TryGetProperty("given", out var g) && g.ValueKind == JsonValueKind.True, T(c, "version"),
            new(T(w, "title"), lines, T(w, "allow"), T(w, "not_now"), T(w, "withdraw"), T(w, "given")))
        {
            GivenVersion = T(c, "given_version") is { Length: > 0 } at ? at : null,
            Upgrade = up.ValueKind == JsonValueKind.Object ? new(T(up, "whats_new"), Lines(up)) : null,
        };
    }

    static List<string> Lines(JsonElement o) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty("lines", out var l) && l.ValueKind == JsonValueKind.Array
            ? l.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim()).Where(ServedWords.Shows).ToList()
            : [];

    internal static string T(JsonElement o, string name) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";

    internal static JsonElement? Obj(JsonElement o, string name) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;
}

/// <summary>
/// The account's "Show suggestions" setting, from <c>GET /v1/me/suggestions</c>, as the iPad's <c>TafsCloud.Suggestions</c>:
/// whether a new Coach conversation offers recipes, and tafs cloud's words for what the switch does now. Someone who
/// manages changes it (<c>PUT {show}</c>).
/// </summary>
public sealed record Suggestions(bool Show, string Words)
{
    public const string Path = "/v1/me/suggestions";

    public static byte[] Body(bool show) => JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, bool> { ["show"] = show });

    /// <summary><c>{suggestions: {show, reason, words}}</c>; none for another shape. On when it doesn't say, as tafs cloud's default.</summary>
    public static Suggestions? Read(JsonElement answer) =>
        AiConsent.Obj(answer, "suggestions") is { } s
            ? new(!(s.TryGetProperty("show", out var v) && v.ValueKind == JsonValueKind.False), AiConsent.T(s, "words"))
            : null;
}
