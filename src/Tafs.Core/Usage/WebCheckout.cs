using System.Text.Json;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Usage;

/// <summary>
/// A plan KIFF's store lists (<c>store.plans</c>): its id (<c>solo</c>, <c>plus</c>, <c>max</c>), its name ("Solo Plus"), and
/// whether the account is on it.
/// </summary>
public sealed record UsageTier(string Id, string Name, bool Current);

/// <summary>
/// What a checkout on kiff.dev buys, as KIFF's <c>POST /v1/me/billing/checkout</c> takes it: one field and its value, and nothing
/// else. A plan from a closed set (<c>{"plan": "solo" | "solo_plus" | "solo_max"}</c>) or a credit pack by KIFF's own id
/// (<c>{"pack": "credits-500"}</c>). Made only by <see cref="ForPlan"/> and <see cref="ForPack"/>.
/// </summary>
public sealed record CheckoutItem
{
    /// <summary>Solo's id in KIFF's store.</summary>
    public const string Solo = "solo";

    /// <summary>
    /// The plans the app buys on kiff.dev, by the id KIFF's store lists, from a closed set: <c>solo</c> is <c>solo</c>,
    /// <c>plus</c> is <c>solo_plus</c>, <c>max</c> is <c>solo_max</c>. Any other is never sent.
    /// </summary>
    static readonly IReadOnlyDictionary<string, string> Plans = new Dictionary<string, string>
    {
        [Solo] = "solo",
        ["plus"] = "solo_plus",
        ["max"] = "solo_max",
    };

    /// <summary>KIFF's pack ids: lowercase letters, digits and hyphens, 1 to 40 of them, and nothing after (not even a line end).</summary>
    static readonly System.Text.RegularExpressions.Regex PackId = new(@"\A[a-z0-9-]{1,40}\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public string Field { get; }
    public string Value { get; }

    CheckoutItem(string field, string value) => (Field, Value) = (field, value);

    /// <summary>The checkout plan for a plan KIFF's store lists; none for one the app doesn't buy.</summary>
    public static string? PlanFor(string id) => Plans.TryGetValue(id, out var plan) ? plan : null;

    /// <summary>Whether <paramref name="id"/> has the shape of KIFF's pack ids (<c>credits-500</c>).</summary>
    public static bool IsPackId(string? id) => id is not null && PackId.IsMatch(id);

    /// <summary>A plan's checkout (<c>{"plan"}</c>); none for a plan the app doesn't buy.</summary>
    public static CheckoutItem? ForPlan(string id) => PlanFor(id) is { } plan ? new("plan", plan) : null;

    /// <summary>A credit pack's checkout (<c>{"pack": id}</c>); none for an id that isn't KIFF's shape.</summary>
    public static CheckoutItem? ForPack(string id) => IsPackId(id) ? new("pack", id) : null;

    /// <summary>The body KIFF reads: this item's one field.</summary>
    public byte[] Body() => JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { [Field] = Value });
}

/// <summary>
/// What kiff.dev's checkout sells the account now, as KIFF says it: <c>can_buy.web</c> on KIFF's <c>GET /v1/me/usage/credits</c>,
/// read with the session that reads KIFF's usage. Solo (<c>solo</c>), Solo Plus and Max (<c>tiers</c>), and the credit packs it
/// lists by KIFF's id (<c>packs</c>). KIFF's <c>can_buy.solo</c>, <c>packs</c>, <c>once</c> and <c>tiers</c> beside it are the app
/// stores' and are never read for this. Read leniently, each part on its own: a flag is on only when it is exactly <c>true</c>,
/// and a pack only when it is a string of KIFF's id shape. A read that fails, or says no <c>web</c>, sells nothing on kiff.dev.
/// </summary>
public sealed record WebBuy(bool Solo, bool Tiers, IReadOnlyList<string> Packs)
{
    /// <summary>KIFF's read of the account's credits, whose <c>can_buy.web</c> says what kiff.dev sells it.</summary>
    public const string Path = "/v1/me/usage/credits";

    /// <summary>Nothing on kiff.dev: the read failed, or KIFF said no <c>can_buy.web</c>, or one the app can't read.</summary>
    public static readonly WebBuy None = new(false, false, []);

    /// <summary>
    /// KIFF's read as it came: only a 2xx with an answer is read (<see cref="FromCredits"/>); a read that wasn't reached, was
    /// refused or didn't parse sells nothing, and is never said as an error.
    /// </summary>
    public static WebBuy Of(CloudRead? read) =>
        read is { Answer: { } answer, Status: >= 200 and <= 299 } ? FromCredits(answer) : None;

    /// <summary>KIFF's answer to <see cref="Path"/>: its top-level <c>can_buy.web</c>; anything else sells nothing.</summary>
    public static WebBuy FromCredits(JsonElement answer) =>
        answer.ValueKind == JsonValueKind.Object && answer.TryGetProperty("can_buy", out var canBuy) && canBuy.ValueKind == JsonValueKind.Object
            && canBuy.TryGetProperty("web", out var web)
            ? Read(web)
            : None;

    /// <summary><c>can_buy.web</c> as sent; anything but an object offers nothing.</summary>
    public static WebBuy Read(JsonElement web)
    {
        if (web.ValueKind != JsonValueKind.Object) return None;
        bool True(string name) => web.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        IReadOnlyList<string> packs = web.TryGetProperty("packs", out var p) && p.ValueKind == JsonValueKind.Array
            ? p.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!)
                .Where(CheckoutItem.IsPackId).Distinct().ToList()
            : [];
        return new(True("solo"), True("tiers"), packs);
    }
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
