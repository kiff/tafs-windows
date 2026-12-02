using System.Text.Json;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Kiff;

/// <summary>planque's live sign-in view: the one-time page to open, and planque's words for the person, plain.</summary>
public sealed record SiteSignInView(Uri View, string? Words);

/// <summary>
/// Sign in again on a cloud browser connection, as the iPad's <c>PlanqueClient.siteSignIn</c> and
/// <c>AppModel.openSiteSignIn</c>: <c>POST /v1/accounts/{tenant}/grants/{grant}/sign-in</c> with <c>{}</c>, signed by this
/// device, answers <c>{view, expires, words}</c>, a one-time page the person signs in to the site in themselves. It's
/// asked for fresh each time and opened only on planque's own https origin, under <c>/browser/view/</c>.
/// </summary>
public static class SiteSignIn
{
    /// <summary>Where planque keeps its views: a view anywhere else on planque isn't opened.</summary>
    public const string ViewPath = "/browser/view/";

    public static string Path(string tenant, string grant) =>
        PlanqueProof.GrantsPath(tenant) + "/" + CloudRead.PathPart(grant) + "/sign-in";

    /// <summary>The body sent, exactly: what the device signs.</summary>
    public static byte[] Body => "{}"u8.ToArray();

    /// <summary>
    /// Whether two addresses share one https origin: both absolute and https, the same host (never by suffix) and the same
    /// port, and neither carries a user.
    /// </summary>
    public static bool SameHttpsOrigin(Uri url, Uri origin) =>
        url.IsAbsoluteUri && origin.IsAbsoluteUri
        && url.Scheme == Uri.UriSchemeHttps && origin.Scheme == Uri.UriSchemeHttps
        && url.UserInfo.Length == 0 && origin.UserInfo.Length == 0
        && url.Host.Length > 0 && string.Equals(url.Host, origin.Host, StringComparison.OrdinalIgnoreCase)
        && url.Port == origin.Port;

    /// <summary>
    /// Whether a view may be opened: written as an address is (<see cref="Written"/>), on planque's own https origin, under
    /// <see cref="ViewPath"/>.
    /// </summary>
    public static bool Opens(Uri view) =>
        Written(view.OriginalString) && SameHttpsOrigin(view, PlanqueProof.Api)
        && view.AbsolutePath.StartsWith(ViewPath, StringComparison.Ordinal) && view.AbsolutePath.Length > ViewPath.Length;

    /// <summary>
    /// Whether planque wrote the view as an address is written (RFC 3986): only its letters, digits and marks, and each
    /// <c>%</c> before two hex digits. A space, an angle bracket or any other character an address can't hold means it isn't
    /// one, as the iPad's <c>URL(string:)</c> reads none from it, so nothing is opened: never a repaired form of it.
    /// </summary>
    public static bool Written(string address)
    {
        for (var i = 0; i < address.Length; i++)
        {
            var c = address[i];
            if (c == '%')
            {
                if (i + 2 >= address.Length || !Uri.IsHexDigit(address[i + 1]) || !Uri.IsHexDigit(address[i + 2])) return false;
                i += 2;
            }
            else if (!(char.IsAsciiLetterOrDigit(c) || "-._~:/?#[]@!$&'()*+,;=".Contains(c))) return false;
        }
        return address.Length > 0;
    }

    /// <summary>
    /// Whether the open view may go to <paramref name="uri"/>: a blank page, or planque's own https origin. The site's own
    /// pages show inside planque's view, never as the web view's own page.
    /// </summary>
    public static bool Allowed(string? uri) =>
        uri == "about:blank" || (Uri.TryCreate(uri, UriKind.Absolute, out var u) && SameHttpsOrigin(u, PlanqueProof.Api));

    /// <summary>
    /// planque's answer: the view, or why there's none in the person's words.
    /// <list type="bullet">
    /// <item>A view that isn't written as an address, off planque's origin, or outside its views, is planque down (the iPad's off-origin answer).</item>
    /// <item>An answer with no view is the app's own error.</item>
    /// <item>A refusal is planque's <c>words</c> when it sends them, else the plain line by what happened (<see cref="Plain"/>).
    /// planque's <c>error</c> is for the log.</item>
    /// </list>
    /// </summary>
    public static (SiteSignInView? View, string? Why) Read(WordBook w, int status, string body)
    {
        JsonElement json = default;
        var parsed = true;
        try { json = JsonDocument.Parse(body).RootElement.Clone(); }
        catch (JsonException) { parsed = false; }
        if (status is >= 200 and <= 299)
        {
            if (!parsed || Lenient.Text(json, "view") is not { } view) return (null, w.Get("error.ours"));
            if (!Uri.TryCreate(view, UriKind.Absolute, out var url) || !Opens(url)) return (null, w.Get("error.down"));
            return (new SiteSignInView(url, BrowserWays.Shown(Lenient.Text(json, "words"))), null);
        }
        return (null, (parsed ? BrowserWays.Shown(Lenient.Text(json, "words")) : null) ?? Plain(w, status));
    }

    /// <summary>
    /// The plain line by what happened, as the iPad's <c>PlainError.words(status:)</c>: signed out (401), not reached (0),
    /// not allowed (403), changed (409), busy (429), down (5xx), else ours.
    /// </summary>
    public static string Plain(WordBook w, int status) => w.Get(status switch
    {
        0 => "error.offline",
        401 => "error.youre_signed_out",
        403 => "error.not_allowed",
        409 => "error.changed",
        429 => "error.busy",
        >= 500 and <= 599 => "error.down",
        _ => "error.ours",
    });
}
