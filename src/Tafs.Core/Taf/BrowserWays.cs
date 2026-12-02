using System.Text;
using System.Text.Json;

namespace Tafs.Core.Taf;

/// <summary>
/// One of the two ways a taf uses websites, as Connect apps lists them for the account (<c>ways</c>): the cloud browser or
/// the owner's Chrome, with tafs cloud's title, line, its facts and its state on this account ("2 sign-ins saved"), or none.
/// </summary>
public sealed record BrowserWay(string Way, string Title, string Line, IReadOnlyList<string> Facts, string? Status);

/// <summary>The other way's button on a taf's setup: its words, and what it writes in Coach's box.</summary>
public sealed record BrowsingSwitch(string Button, string Ask);

/// <summary>A route a site refused (a captcha, a bot check, an access-denied or empty page): tafs cloud's line, and the sites.</summary>
public sealed record BrowsingRefused(string Words, IReadOnlyList<string> Sites);

/// <summary>
/// How a taf uses websites, on its setup (<c>browsing</c>): its sites, its way and the way's words, Coach's reason in tafs
/// cloud's words (<c>why</c>), and the other way's button (<c>switch</c>); or, on a route a site refused, tafs cloud's line
/// for that in the button's place (<c>refused</c>), and no button.
/// </summary>
public sealed record Browsing(IReadOnlyList<string> Sites, string Way, string Title, string Line, string? Why,
    BrowsingSwitch? Switch, BrowsingRefused? Refused);

/// <summary>
/// How a taf uses websites (the iPad's <c>BrowserWays</c>; docs/api.md, "How a taf uses websites"): every word is tafs
/// cloud's, and the app works out nothing, not which way. Anything not sent whole is left out, never worded here.
/// </summary>
public static class BrowserWays
{
    /// <summary>Whether the app knows this way. A way it doesn't know is left out, never guessed.</summary>
    public static bool Known(string way) => way is "cloud" or "chrome";

    /// <summary>The characters that set a text's direction: taken out of tafs cloud's words, so a name can't turn a line around.</summary>
    static readonly HashSet<char> DirectionMarks = ['\u202A', '\u202B', '\u202C', '\u202D', '\u202E', '\u2066', '\u2067', '\u2068', '\u2069'];

    /// <summary>Text as tafs cloud sent it, direction characters taken out; none when it's blank.</summary>
    public static string? Shown(string? s)
    {
        if (s is null) return null;
        var kept = new StringBuilder(s.Length);
        foreach (var c in s) if (!DirectionMarks.Contains(c)) kept.Append(c);
        var text = kept.ToString();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    static string? Text(JsonElement o, string name) => o.ValueKind == JsonValueKind.Object ? Shown(Lenient.Text(o, name)) : null;

    static IReadOnlyList<string> Texts(JsonElement o, string name) =>
        Lenient.Array(o, name).Where(e => e.ValueKind == JsonValueKind.String).Select(e => Shown(e.GetString())).OfType<string>().ToList();

    /// <summary>Connect apps' <c>ways</c>: each read on its own, only the two this app knows, and none without its title and line.</summary>
    public static IReadOnlyList<BrowserWay> Ways(JsonElement answer) =>
        Lenient.Array(answer, "ways").Select(Way).OfType<BrowserWay>().ToList();

    static BrowserWay? Way(JsonElement w)
    {
        if (Text(w, "way") is not { } way || !Known(way)) return null;
        var words = Lenient.Field(w, "words") ?? default;
        if (Text(words, "title") is not { } title || Text(words, "line") is not { } line) return null;
        return new BrowserWay(way, title, line, Texts(words, "facts"), Text(words, "status"));
    }

    /// <summary>
    /// The taf's setup's <c>browsing</c>; none when it isn't there, names no way this app knows, or has no way words. A
    /// refusal in any shape, even one with no words to draw, means no switch: it fails closed.
    /// </summary>
    public static Browsing? Read(JsonElement setup)
    {
        if (Lenient.Field(setup, "browsing") is not { ValueKind: JsonValueKind.Object } b) return null;
        if (Text(b, "way") is not { } way || !Known(way)) return null;
        var words = Lenient.Field(b, "way_words") ?? default;
        if (Text(words, "title") is not { } title || Text(words, "line") is not { } line) return null;
        var sent = Lenient.Field(b, "refused");
        var anyRefusal = sent is { } r && r.ValueKind != JsonValueKind.Null;
        var refused = sent is { ValueKind: JsonValueKind.Object } o && Text(o, "words") is { } said ? new BrowsingRefused(said, Texts(o, "sites")) : null;
        BrowsingSwitch? change = null;
        if (!anyRefusal && Lenient.Field(b, "switch") is { ValueKind: JsonValueKind.Object } s
            && Text(Lenient.Field(s, "words") ?? default, "button") is { } button && Text(s, "ask") is { } ask)
            change = new BrowsingSwitch(button, ask);
        return new Browsing(Texts(b, "sites"), way, title, line, Text(b, "why"), change, refused);
    }
}
