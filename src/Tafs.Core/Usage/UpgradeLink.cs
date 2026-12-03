using System.Text.Json;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Usage;

/// <summary>
/// What a Buy is for, as KIFF's <c>POST /v1/me/upgrade-link</c> takes it: one field and its value, and nothing else. A plan
/// (<c>{"plan": "solo_plus"}</c>) or a credit pack (<c>{"pack": "credits-500"}</c>), each by the id KIFF's
/// <c>GET /v1/offering</c> gives the item, sent as it came once its shape is checked. Made only by <see cref="ForPlan"/>,
/// <see cref="ForPack"/> and <see cref="For"/>.
/// </summary>
public sealed record BuyItem
{
    /// <summary>
    /// KIFF's item ids: lowercase letters, digits, hyphens and underscores, 1 to 40 of them, and nothing after (not even a line
    /// end). A plan's are <c>solo</c>, <c>solo_plus</c>, <c>solo_max</c>; a pack's <c>credits-500</c>.
    /// </summary>
    static readonly System.Text.RegularExpressions.Regex ItemId = new(@"\A[a-z0-9_-]{1,40}\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public string Field { get; }
    public string Value { get; }

    BuyItem(string field, string value) => (Field, Value) = (field, value);

    /// <summary>Whether <paramref name="id"/> has the shape of KIFF's item ids.</summary>
    public static bool IsItemId(string? id) => id is not null && ItemId.IsMatch(id);

    /// <summary>A plan's Buy (<c>{"plan": id}</c>); none for an id that isn't KIFF's shape.</summary>
    public static BuyItem? ForPlan(string id) => IsItemId(id) ? new("plan", id) : null;

    /// <summary>A credit pack's Buy (<c>{"pack": id}</c>); none for an id that isn't KIFF's shape.</summary>
    public static BuyItem? ForPack(string id) => IsItemId(id) ? new("pack", id) : null;

    /// <summary>
    /// The Buy for an item of the offering: only one KIFF says this account can buy here now (<c>buy</c>), by its id as it
    /// came; none otherwise.
    /// </summary>
    public static BuyItem? For(OfferItem item) => !item.Buy ? null : item.IsPack ? ForPack(item.Id) : ForPlan(item.Id);

    /// <summary>The body KIFF reads: this item's one field.</summary>
    public byte[] Body() => JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { [Field] = Value });
}

/// <summary>How a Buy ended: kiff.dev's upgrade page to open in the browser, or what the person reads instead.</summary>
public sealed record UpgradeAnswer(Uri? Url, string? Said);

/// <summary>
/// Buying from Choose a plan: kiff.dev's upgrade page (<c>https://app.kiff.dev/upgrade</c>) is the one place tafs is bought on
/// the web, and it starts Stripe's checkout itself. The app asks KIFF for a one-time link that opens the page signed in to this
/// account (<c>POST /v1/me/upgrade-link</c>, its one-time token in the fragment, <c>#t=</c>) and opens it in the browser, as
/// given, only when it is that page. Where KIFF doesn't have the link yet (404, 405, 501) or isn't reached, the plain page
/// opens, with a normal sign-in there and no fragment. KIFF decides who may buy and checks it all again on the page; the app
/// keeps no rule of its own.
/// </summary>
public static class UpgradeLink
{
    public const string Path = "/v1/me/upgrade-link";

    /// <summary>The only host the upgrade page opens on, and its path.</summary>
    public const string Host = "app.kiff.dev";
    public const string PagePath = "/upgrade";

    /// <summary>KIFF's language tags for the page's <c>lang</c>: English and every language KIFF writes.</summary>
    static readonly HashSet<string> Langs = new(ProfileWords.KiffLanguages.Append("en"), StringComparer.Ordinal);

    /// <summary>Whether KIFF's answer means the link isn't there to ask for: not built (404, 405, 501), or not reached (0).</summary>
    public static bool FallsBack(int status) => status is 0 or 404 or 405 or 501;

    /// <summary>
    /// KIFF's answer, as the person reads it: a 2xx with the upgrade page opens it; a 2xx with anything else is unreadable; no
    /// link to ask for opens the plain page (<see cref="Plain"/>); any other refusal is KIFF's <c>message</c> (in the app's
    /// language, as sent), else the app's line for its status, never its code, and opens nothing.
    /// </summary>
    public static UpgradeAnswer Read(WordBook w, BuyItem item, int status, string body, bool fromWindows)
    {
        if (FallsBack(status)) return new(Plain(item, w.Language, fromWindows), null);
        JsonElement json = default;
        try { json = JsonDocument.Parse(body).RootElement.Clone(); }
        catch (JsonException) { }
        if (status is < 200 or > 299)
        {
            var message = Lenient.Text(json, "message") is { } m && KiffHeld.Visible(m).Trim() is { Length: > 0 } shown ? shown : null;
            return new(null, message ?? NotSent(w, KiffErrors.Words(w, status)));
        }
        return Page(Lenient.Text(json, "url"), fromWindows) is { } url ? new(url, null) : new(null, NotSent(w, w.Get("error.ours")));
    }

    static string NotSent(WordBook w, string why) => w.Get("billing.request.not_sent", ("why", why));

    /// <summary>
    /// The link when it is kiff.dev's upgrade page: https, exactly <see cref="Host"/>, its own port, no user part, the path
    /// exactly <see cref="PagePath"/>, either no query or only the keys tafs cloud's <c>/upgrade</c> takes
    /// (<see cref="QueryAllowed"/>: <c>plan</c>, <c>pack</c>, <c>lang</c>, <c>from</c>), either no fragment or KIFF's one-time token as the only fragment
    /// (<c>#t=</c> and 16 to 512 base64url characters, nothing else: <see cref="TokenFragment"/>), and nothing a browser could
    /// read another way (a backslash, a space, a control character, a direction mark). None otherwise. The link is opened as
    /// given, never rebuilt, so the token stays in the fragment: the page swaps it by a POST, and it never reaches a server log
    /// or a Referer. <paramref name="fromWindows"/>: the Windows app's link, whose <c>from</c> can only be <c>windows</c>.
    /// </summary>
    public static Uri? Page(string? raw, bool fromWindows)
    {
        if (raw is null || raw.Any(c => c == '\\' || char.IsWhiteSpace(c) || char.IsControl(c) || Tafs.Core.Files.FileText.IsDirection(c))) return null;
        var hash = raw.IndexOf('#');
        var head = hash < 0 ? raw : raw[..hash];
        var fragment = hash < 0 ? null : raw[(hash + 1)..];
        if (fragment is not null && !TokenFragment.IsMatch(fragment)) return null;
        const string page = "https://" + Host + PagePath;
        if (head != page && !(head.StartsWith(page + "?", StringComparison.Ordinal) && QueryAllowed(head[(page.Length + 1)..], fromWindows))) return null;
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var url)) return null;
        if (url.Scheme != Uri.UriSchemeHttps || url.Host != Host || url.UserInfo.Length > 0 || !url.IsDefaultPort || url.AbsolutePath != PagePath) return null;
        if (url.Fragment != (fragment is null ? "" : "#" + fragment) || url.OriginalString != raw) return null;
        return url;
    }

    /// <summary>
    /// Whether <paramref name="query"/> (after the <c>?</c>) is one tafs cloud's <c>/upgrade</c> takes: one or more
    /// <c>key=value</c> pairs joined by <c>&amp;</c>, each key one of <c>plan</c>, <c>pack</c>, <c>lang</c>, <c>from</c> and
    /// each at most once, each value 1 to 40 of <c>A</c>–<c>Z</c>, <c>a</c>–<c>z</c>, <c>0</c>–<c>9</c>, <c>_</c>, <c>-</c>
    /// (so <c>pt-BR</c>), and nothing else: no empty query, key or value, no <c>%</c> escape, no <c>+</c>, no other character.
    /// From Windows, <c>from</c> is only <c>windows</c>.
    /// </summary>
    static bool QueryAllowed(string query, bool fromWindows)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pair in query.Split('&'))
        {
            var m = QueryPair.Match(pair);
            if (!m.Success || !seen.Add(m.Groups[1].Value)) return false;
            if (fromWindows && m.Groups[1].Value == "from" && m.Groups[2].Value != "windows") return false;
        }
        return seen.Count > 0;
    }

    /// <summary>One of the upgrade page's query pairs: an allowed key, <c>=</c>, and 1 to 40 of <c>[A-Za-z0-9_-]</c>.</summary>
    static readonly System.Text.RegularExpressions.Regex QueryPair = new(@"\A(plan|pack|lang|from)=([A-Za-z0-9_-]{1,40})\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// The upgrade link's only fragment: KIFF's one-time token, <c>t=</c> and 16 to 512 base64url characters (letters, digits,
    /// <c>-</c>, <c>_</c>), and nothing after (no other key, no <c>&amp;</c>, no escape, not even a line end).
    /// </summary>
    static readonly System.Text.RegularExpressions.Regex TokenFragment = new(@"\At=[A-Za-z0-9_-]{16,512}\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// The plain upgrade page for <paramref name="item"/>, signed in on the page: <c>?plan=</c> or <c>?pack=</c> with its id;
    /// <c>&amp;lang=</c> the app's language when it is one of KIFF's tags, else none; and <c>&amp;from=windows</c> from Windows,
    /// which only lets the page show Open tafs (the app's own link). Nothing else goes in it.
    /// </summary>
    public static Uri Plain(BuyItem item, string? appLanguage, bool fromWindows)
    {
        var query = new List<(string Name, string Value)> { (item.Field, item.Value) };
        if (appLanguage is { } lang && Langs.Contains(lang)) query.Add(("lang", lang));
        if (fromWindows) query.Add(("from", "windows"));
        return new Uri("https://" + Host + PagePath + "?" + string.Join("&", query.Select(q => Uri.EscapeDataString(q.Name) + "=" + Uri.EscapeDataString(q.Value))));
    }

    /// <summary>
    /// The upgrade page's way back to the app on Windows (its Open tafs, shown only with <c>from=windows</c>): exactly
    /// <c>tafs://upgrade/done</c>. It carries nothing: the app comes to the front and reads the offering and Get tafs ready
    /// again, so what's shown is what KIFF says, never what the link says was bought.
    /// </summary>
    public const string Back = "tafs://upgrade/done";

    /// <summary>
    /// Whether <paramref name="url"/> is <see cref="Back"/> exactly: the <c>tafs</c> scheme, host <c>upgrade</c>, path
    /// <c>/done</c>, and no user, port, query or fragment. Anything else (a bare <c>tafs://</c>, a query such as <c>?paid=</c>)
    /// isn't, and is dropped as any unknown link is.
    /// </summary>
    public static bool IsBack(Uri? url) =>
        url is { IsAbsoluteUri: true } && url.OriginalString == Back
        && url.Scheme == PlanqueSignIn.Scheme && url.Host == "upgrade" && url.AbsolutePath == "/done"
        && url.UserInfo.Length == 0 && url.IsDefaultPort && url.Query.Length == 0 && url.Fragment.Length == 0;
}
