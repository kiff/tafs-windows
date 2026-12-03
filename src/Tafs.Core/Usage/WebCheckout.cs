using System.Text.Json;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Usage;

/// <summary>
/// What a checkout on kiff.dev buys, as KIFF's <c>POST /v1/me/billing/checkout</c> takes it: one field and its value, and nothing
/// else. A plan (<c>{"plan": "solo_plus"}</c>) or a credit pack (<c>{"pack": "credits-500"}</c>), each by the id KIFF's
/// <c>GET /v1/offering</c> gives the item, posted as it came once its shape is checked. Made only by <see cref="ForPlan"/>,
/// <see cref="ForPack"/> and <see cref="For"/>.
/// </summary>
public sealed record CheckoutItem
{
    /// <summary>
    /// KIFF's item ids: lowercase letters, digits, hyphens and underscores, 1 to 40 of them, and nothing after (not even a line
    /// end). A plan's are <c>solo</c>, <c>solo_plus</c>, <c>solo_max</c>; a pack's <c>credits-500</c>.
    /// </summary>
    static readonly System.Text.RegularExpressions.Regex ItemId = new(@"\A[a-z0-9_-]{1,40}\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public string Field { get; }
    public string Value { get; }

    CheckoutItem(string field, string value) => (Field, Value) = (field, value);

    /// <summary>Whether <paramref name="id"/> has the shape of KIFF's item ids.</summary>
    public static bool IsItemId(string? id) => id is not null && ItemId.IsMatch(id);

    /// <summary>A plan's checkout (<c>{"plan": id}</c>); none for an id that isn't KIFF's shape.</summary>
    public static CheckoutItem? ForPlan(string id) => IsItemId(id) ? new("plan", id) : null;

    /// <summary>A credit pack's checkout (<c>{"pack": id}</c>); none for an id that isn't KIFF's shape.</summary>
    public static CheckoutItem? ForPack(string id) => IsItemId(id) ? new("pack", id) : null;

    /// <summary>
    /// The checkout for an item of the offering: only one KIFF says this account can buy here now (<c>buy</c>), by its id as
    /// it came; none otherwise.
    /// </summary>
    public static CheckoutItem? For(OfferItem item) => !item.Buy ? null : item.IsPack ? ForPack(item.Id) : ForPlan(item.Id);

    /// <summary>The body KIFF reads: this item's one field.</summary>
    public byte[] Body() => JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { [Field] = Value });
}

/// <summary>How a checkout ended: Stripe's page to open in the browser, or what the person reads in the panel instead.</summary>
public sealed record CheckoutAnswer(Uri? Url, string? Said);

/// <summary>
/// Buying on kiff.dev from Plan &amp; usage: KIFF opens a Stripe checkout for the item and answers its page, which the app opens in
/// the browser only when it is Stripe's own (<c>https://checkout.stripe.com/…</c>). KIFF decides who may buy and checks it all again
/// at checkout; the app keeps no rule of its own.
/// </summary>
public static class WebCheckout
{
    public const string Path = "/v1/me/billing/checkout";

    /// <summary>The only host a checkout page opens on.</summary>
    public const string StripeHost = "checkout.stripe.com";

    /// <summary>
    /// KIFF's answer, as the person reads it: a 2xx with Stripe's page opens it; a 2xx with anything else is unreadable; a refusal
    /// is KIFF's <c>message</c> (in the app's language, as sent), else the app's line for its status, never its code.
    /// </summary>
    public static CheckoutAnswer Read(WordBook w, int status, string body)
    {
        JsonElement json = default;
        try { json = JsonDocument.Parse(body).RootElement.Clone(); }
        catch (JsonException) { }
        if (status is < 200 or > 299)
        {
            var message = Lenient.Text(json, "message") is { } m && KiffHeld.Visible(m).Trim() is { Length: > 0 } shown ? shown : null;
            return new(null, message ?? NotSent(w, KiffErrors.Words(w, status)));
        }
        return StripePage(Lenient.Text(json, "url")) is { } url ? new(url, null) : new(null, NotSent(w, w.Get("error.ours")));
    }

    static string NotSent(WordBook w, string why) => w.Get("billing.request.not_sent", ("why", why));

    /// <summary>
    /// The link when it is Stripe's own checkout page: https, exactly <see cref="StripeHost"/>, its own port, no user part, and
    /// nothing a browser could read another way (a backslash, a space, a control character). None otherwise.
    /// </summary>
    public static Uri? StripePage(string? raw)
    {
        if (raw is null || raw.Any(c => c == '\\' || char.IsWhiteSpace(c) || char.IsControl(c) || Tafs.Core.Files.FileText.IsDirection(c))) return null;
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var url)) return null;
        if (url.Scheme != Uri.UriSchemeHttps || url.Host != StripeHost || url.UserInfo.Length > 0 || !url.IsDefaultPort) return null;
        if (!raw.StartsWith("https://" + StripeHost + "/", StringComparison.OrdinalIgnoreCase)) return null;
        return url;
    }
}
