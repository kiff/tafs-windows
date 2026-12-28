using System.Text;
using System.Text.Json;

namespace Tafs.Core.Taf;

/// <summary>
/// One of the two ways a taf uses websites, as Connect apps lists them for the account (<c>ways</c>): the cloud browser or
/// the owner's Chrome, with tafs cloud's title, line, its facts and its state on this account ("2 sign-ins saved"), or none.
/// </summary>
public sealed record BrowserWay(string Way, string Title, string Line, IReadOnlyList<string> Facts, string? Status)
{
    /// <summary>
    /// <c>cloud</c>'s <c>available</c>: whether the cloud browser is offered on this account; none when tafs cloud didn't say.
    /// </summary>
    public bool? Available { get; init; }
    /// <summary>
    /// <c>chrome</c>'s <c>paired</c>: whether a Chrome is paired. None when tafs cloud couldn't read the pairing (no grants
    /// proof), or is a tafs cloud before it: then no pairing is offered on a guess.
    /// </summary>
    public bool? Paired { get; init; }
    /// <summary>Why a way isn't offered on this account, in the person's language (<c>words.reason</c>).</summary>
    public string? Reason { get; init; }

    /// <summary>The cloud browser isn't offered on this account: tafs cloud's reason, drawn where Connect would be.</summary>
    public string? NotOffered => Way == "cloud" && Available == false ? Reason : null;

    /// <summary>No Chrome is paired yet: the card leads to pairing one, in Account › Chrome.</summary>
    public bool UnpairedChrome => Way == "chrome" && Paired == false;
}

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

/// <summary>Whether a sign-in's health line warns: soon in amber, stopped in red, else quiet.</summary>
public enum SignInTone { Plain, Soon, Stopped }

/// <summary>
/// A saved sign-in's health, as tafs cloud decided it from planque's check (<c>health</c>): its state (<c>signed_in</c>,
/// <c>needs_you_soon</c>, <c>stopped</c>, or <c>unknown</c> for anything else), its line, and the answer to Why? when sent.
/// </summary>
public sealed record SignInHealth(string State, string Line, string? Why)
{
    public SignInTone Tone => State switch { "needs_you_soon" => SignInTone.Soon, "stopped" => SignInTone.Stopped, _ => SignInTone.Plain };

    /// <summary>Sign in again is drawn in the accent when the sign-in needs the owner, soon or now.</summary>
    public bool AsksToSignIn => State is "needs_you_soon" or "stopped";
}

/// <summary>
/// One saved sign-in on a <c>cloud</c> connection, as Connect apps lists them (<c>saved_sign_ins</c>): the site, which tafs
/// use it and tafs cloud's words for them, its health, and Sign in again's title when tafs cloud offers it.
/// </summary>
public sealed record SavedSignIn(string Grant, string Site, IReadOnlyList<string> UsedBy, string? UsedByWords,
    SignInHealth? Health, string? SignIn)
{
    public string Id => Grant + "|" + Site;

    public string Initials => BrowserWays.Initials(Site);

    /// <summary>The health line, then who uses it, joined by " · "; either alone; with neither, none.</summary>
    public string? StatusLine => (Health?.Line, UsedByWords) switch
    {
        ({ } line, { } used) => line + " · " + used,
        ({ } line, null) => line,
        (null, { } used) => used,
        _ => null,
    };
}

/// <summary>A taf that opens a site in the cloud browser, with its own sign-in's health there, where a check said something.</summary>
public sealed record SiteTaf(string Id, string Name, string Grant, SignInHealth? Health);

/// <summary>One site of the cloud browser (<c>cloud_sites</c>): its tafs, their names in tafs cloud's words, and for how many this person has to sign in.</summary>
public sealed record CloudSite(string Site, IReadOnlyList<SiteTaf> Tafs, string? TafsWords, Connections.AppNeeds? Needs)
{
    public string Initials => BrowserWays.Initials(Site);
}

/// <summary>A way's title and line on a taf's connection (<c>way_words</c>).</summary>
public sealed record WayWords(string Title, string Line);

/// <summary>One site of a <c>cloud</c> connection in a taf's setup (<c>sites[]</c>), with its sign-in's health.</summary>
public sealed record SetupSite(string Site, SignInHealth? Health)
{
    public string Initials => BrowserWays.Initials(Site);
}

/// <summary>
/// A connection no version of the taf uses and nothing waits on (<c>unused</c>): tafs cloud's line, its Disconnect button,
/// and the confirmation's title and body. All or nothing.
/// </summary>
public sealed record UnusedOffer(string Words, string Remove, string ConfirmTitle, string? ConfirmBody);

/// <summary>Sign in again on a connected browser connection (<c>site_sign_in</c>): planque's live view, in tafs cloud's words.</summary>
public sealed record SiteSignInAction(string Title, string? Words);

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

    /// <summary>A true or false tafs cloud sent; none when it's missing or of another type.</summary>
    static bool? Flag(JsonElement o, string name) => Lenient.Field(o, name)?.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    static string? Text(JsonElement o, string name) => o.ValueKind == JsonValueKind.Object ? Shown(Lenient.Text(o, name)) : null;

    static IReadOnlyList<string> Texts(JsonElement o, string name) =>
        Lenient.Array(o, name).Where(e => e.ValueKind == JsonValueKind.String).Select(e => Shown(e.GetString())).OfType<string>().ToList();

    /// <summary>
    /// A site's tile: the first letters of its name's first two words ("supplier-portal.example" is "SP"), or its first two
    /// letters ("books.example" is "BO"), upper-cased, as the iPad's <c>initials</c>.
    /// </summary>
    public static string Initials(string site)
    {
        // Swift's split drops empty parts: ".example" names "example".
        var name = site.Split('.', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? site;
        var words = name.Split(['-', '_'], StringSplitOptions.RemoveEmptyEntries);
        var letters = words.Length > 1
            ? words.Take(2).Select(word => FirstElements(word, 1))
            : [FirstElements(name, 2)];
        return string.Concat(letters).ToUpperInvariant();
    }

    // Characters as a person sees them (Swift's prefix counts grapheme clusters, not UTF-16 units).
    static string FirstElements(string s, int n)
    {
        var e = System.Globalization.StringInfo.GetTextElementEnumerator(s);
        var kept = new StringBuilder();
        for (var i = 0; i < n && e.MoveNext(); i++) kept.Append(e.GetTextElement());
        return kept.ToString();
    }

    /// <summary>
    /// A sign-in's <c>health</c>; none when it doesn't read (no <c>words</c>, or no line), and the row it's on stays. A state
    /// this app doesn't know reads as <c>unknown</c>. Its times are never read: tafs cloud's line says them.
    /// </summary>
    public static SignInHealth? Health(JsonElement? sent)
    {
        if (sent is not { ValueKind: JsonValueKind.Object } h) return null;
        if (Lenient.Field(h, "words") is not { ValueKind: JsonValueKind.Object } words || Text(words, "line") is not { } line) return null;
        var state = Lenient.Text(h, "state") is { } s && s is "signed_in" or "needs_you_soon" or "stopped" or "unknown" ? s : "unknown";
        return new SignInHealth(state, line, Text(words, "why"));
    }

    /// <summary>
    /// Where Connect apps' saved sign-ins go in Browsers: under the cloud browser's way, the one way whose connections sign in
    /// to sites (<c>saved_sign_ins</c> lists only <c>cloud</c> connections). The way's index; none when tafs cloud sent no cloud
    /// way, and then they go after the ways, never dropped.
    /// </summary>
    public static int? SignInsAfter(IReadOnlyList<BrowserWay> ways)
    {
        for (var i = 0; i < ways.Count; i++)
            if (ways[i].Way == "cloud") return i;
        return null;
    }

    /// <summary>
    /// Connect apps' <c>saved_sign_ins</c>: each read on its own, and none without its connection and site. <c>used_by</c> is
    /// all or nothing, as the iPad decodes it: one name that isn't text lists none.
    /// </summary>
    public static IReadOnlyList<SavedSignIn> SavedSignIns(JsonElement answer) =>
        Lenient.Array(answer, "saved_sign_ins").Select(SavedSignIn).OfType<SavedSignIn>().ToList();

    /// <summary>Connect apps' <c>cloud_sites</c>, in tafs cloud's order: a taf with no connection to sign in with is left out, and a site with no taf.</summary>
    public static IReadOnlyList<CloudSite> CloudSites(JsonElement answer) => Lenient.Array(answer, "cloud_sites").Select(s =>
        Text(s, "site") is { } site && Lenient.Array(s, "tafs").Select(t => Text(t, "id") is { } id && Text(t, "name") is { } name && Text(t, "grant") is { } grant
            ? new SiteTaf(id, name, grant, Health(Lenient.Field(t, "health"))) : null).OfType<SiteTaf>().ToList() is { Count: > 0 } tafs
            ? new CloudSite(site, tafs, Text(s, "tafs_words"), Connections.AppPage.Needs(s)) : null).OfType<CloudSite>().ToList();

    static SavedSignIn? SavedSignIn(JsonElement s)
    {
        if (Text(s, "grant") is not { } grant || Text(s, "site") is not { } site) return null;
        return new SavedSignIn(grant, site, AllTexts(s, "used_by"), Text(s, "used_by_words"), Health(Lenient.Field(s, "health")),
            Action(Lenient.Field(s, "sign_in"), "title"));
    }

    /// <summary>A list of names read whole: any item that isn't text lists none; blank ones are left out.</summary>
    static IReadOnlyList<string> AllTexts(JsonElement o, string name)
    {
        var items = Lenient.Array(o, name).ToList();
        if (items.Any(e => e.ValueKind != JsonValueKind.String)) return [];
        return items.Select(e => Shown(e.GetString())).OfType<string>().ToList();
    }

    /// <summary>
    /// An object's field read as the iPad's decoder of <c>{title: String?}</c> reads it: none when the object isn't one, or
    /// when that field is there and isn't text (or null).
    /// </summary>
    static string? Action(JsonElement? sent, string name)
    {
        if (sent is not { ValueKind: JsonValueKind.Object } o) return null;
        return Lenient.Field(o, name) is { } v && v.ValueKind is not (JsonValueKind.String or JsonValueKind.Null) ? null : Text(o, name);
    }

    /// <summary>A connection's way words, when its way is one this app knows and both its title and line read.</summary>
    public static WayWords? WayWordsOf(JsonElement connection)
    {
        if (Text(connection, "way") is not { } way || !Known(way)) return null;
        var words = Lenient.Field(connection, "way_words") ?? default;
        return Text(words, "title") is { } title && Text(words, "line") is { } line ? new WayWords(title, line) : null;
    }

    /// <summary>A connection's <c>sites</c>, each read on its own, and none without its name.</summary>
    public static IReadOnlyList<SetupSite> Sites(JsonElement connection) =>
        Lenient.Array(connection, "sites").Select(s => Text(s, "site") is { } site ? new SetupSite(site, Health(Lenient.Field(s, "health"))) : null)
            .OfType<SetupSite>().ToList();

    /// <summary>
    /// A connection's <c>unused</c>: its line, its button and its confirmation's title, or none at all. A confirmation whose
    /// title or body is there and isn't text reads as none, as the iPad's.
    /// </summary>
    public static UnusedOffer? Unused(JsonElement connection)
    {
        if (Lenient.Field(connection, "unused") is not { ValueKind: JsonValueKind.Object } u) return null;
        var confirm = Lenient.Field(u, "confirm");
        string? title = null, body = null;
        if (confirm is { ValueKind: JsonValueKind.Object } c && TextOrNone(c, "title") && TextOrNone(c, "body"))
            (title, body) = (Text(c, "title"), Text(c, "body"));
        return Text(u, "words") is { } words && Text(u, "remove") is { } remove && title is not null
            ? new UnusedOffer(words, remove, title, body) : null;
    }

    static bool TextOrNone(JsonElement o, string name) =>
        Lenient.Field(o, name) is not { } v || v.ValueKind is JsonValueKind.String or JsonValueKind.Null;

    /// <summary>A connection's Sign in again (<c>site_sign_in</c>); none without its title.</summary>
    public static SiteSignInAction? SiteSignIn(JsonElement connection) =>
        Lenient.Field(connection, "site_sign_in") is { ValueKind: JsonValueKind.Object } a && Text(a, "title") is { } title
            ? new SiteSignInAction(title, Text(a, "words")) : null;

    /// <summary>Connect apps' <c>ways</c>: each read on its own, only the two this app knows, and none without its title and line.</summary>
    public static IReadOnlyList<BrowserWay> Ways(JsonElement answer) =>
        Lenient.Array(answer, "ways").Select(Way).OfType<BrowserWay>().ToList();

    static BrowserWay? Way(JsonElement w)
    {
        if (Text(w, "way") is not { } way || !Known(way)) return null;
        var words = Lenient.Field(w, "words") ?? default;
        if (Text(words, "title") is not { } title || Text(words, "line") is not { } line) return null;
        return new BrowserWay(way, title, line, Texts(words, "facts"), Text(words, "status"))
        {
            Available = Flag(w, "available"), Paired = Flag(w, "paired"), Reason = Text(words, "reason"),
        };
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
