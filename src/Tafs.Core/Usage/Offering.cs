using System.Text.Json;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Usage;

/// <summary>
/// An item's price on kiff.dev, as KIFF pinned Stripe's: its amount in cents and currency, its <c>text</c> in the reader's
/// language ("€49"), the price per 1,000 credits as KIFF wrote it ("€16.33"), and whether VAT is included. Drawn as given: the
/// app works out none of it.
/// </summary>
public sealed record OfferPrice(long? Cents, string? Currency, string Text, string? PerThousand, bool VatIncluded);

/// <summary>
/// A plan or a credit pack in KIFF's offering: its id (posted as it came at checkout), its name, who it's for, its credits and
/// their line, the bar KIFF drew to scale (<c>bar_pct</c>, 0 to 100), the "What you get" lines, the price, the badge, and
/// whether it's the account's plan (<c>current</c>), the highlighted one (<c>featured</c>), and on sale to this account here
/// now (<c>buy</c>). A field KIFF leaves out is none.
/// </summary>
public sealed record OfferItem(string Id, bool IsPack, string Name)
{
    public string? Who { get; init; }
    public long? Credits { get; init; }
    public string? Line { get; init; }
    public int? BarPct { get; init; }
    public IReadOnlyList<string> Included { get; init; } = [];
    public OfferPrice? Price { get; init; }
    public string? Badge { get; init; }
    public bool Current { get; init; }
    public bool Featured { get; init; }
    public bool Buy { get; init; }
}

/// <summary>
/// The offering's lines that depend on the account or the channel, as KIFF writes them: how the plan renews, the packs' title
/// and line, why no other plan can be bought here (<c>cancel_first</c> while kiff.dev bills one, <c>billed_elsewhere</c> while a
/// store does), <c>none</c> when nothing is on sale, and <c>per_month</c>, what follows each plan's price ("a month, VAT included"
/// or "a month"), as KIFF decided it for the channel and the buyer's country.
/// </summary>
public sealed record OfferWords(string? Renews, string? PacksTitle, string? PacksSub, string? CancelFirst, string? BilledElsewhere, string? None)
{
    public static readonly OfferWords Empty = new(null, null, null, null, null, null);

    public string? PerMonth { get; init; }
}

/// <summary>
/// What kiff.dev sells the account, as KIFF's <c>GET /v1/offering?channel=web</c> says it, read with the session that reads KIFF's
/// usage. Its <c>country</c> is for display only and isn't read, nor are the who-line's and badge's keys (<c>who_key</c>,
/// <c>badge_key</c>, ids for tests): who and badge are drawn as sent. Read leniently: a read that isn't reached, isn't a 2xx or isn't an object is none, never said as an error and never
/// made up from anything else; an item without an id of KIFF's shape, a kind the app knows or a name is left out, and so is a
/// field of the wrong kind.
/// </summary>
public sealed record Offering(string? Channel, string? BilledBy, IReadOnlyList<OfferItem> Items, OfferWords Words)
{
    public const string Path = "/v1/offering?channel=web";

    public IReadOnlyList<OfferItem> Plans => Items.Where(i => !i.IsPack).ToList();
    public IReadOnlyList<OfferItem> Packs => Items.Where(i => i.IsPack).ToList();

    /// <summary>KIFF's read as it came: only a 2xx with an answer is read; anything else is none.</summary>
    public static Offering? Of(CloudRead? read) =>
        read is { Answer: { } answer, Status: >= 200 and <= 299 } ? Read(answer) : null;

    /// <summary>KIFF's answer; none when it isn't an object.</summary>
    public static Offering? Read(JsonElement answer)
    {
        if (answer.ValueKind != JsonValueKind.Object) return null;
        var items = new List<OfferItem>();
        foreach (var e in Lenient.Array(answer, "items"))
            if (Item(e) is { } item && items.All(i => i.Id != item.Id)) items.Add(item);
        var words = Lenient.Field(answer, "words") is { ValueKind: JsonValueKind.Object } w
            ? new OfferWords(Text(w, "renews"), Text(w, "packs_title"), Text(w, "packs_sub"), Text(w, "cancel_first"), Text(w, "billed_elsewhere"), Text(w, "none"))
            {
                PerMonth = Text(w, "per_month"),
            }
            : OfferWords.Empty;
        return new(Text(answer, "channel"), Text(answer, "billed_by"), items, words);
    }

    /// <summary>A line as drawn: no direction mark, no line break, and none when nothing is left.</summary>
    static string? Text(JsonElement o, string name) =>
        Lenient.Text(o, name) is { } t && KiffHeld.Visible(t).Trim() is { Length: > 0 } shown ? shown : null;

    static OfferItem? Item(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        var kind = Lenient.Text(e, "kind");
        if (kind is not ("plan" or "pack") || Lenient.Text(e, "id") is not { } id || !CheckoutItem.IsItemId(id) || Text(e, "name") is not { } name)
            return null;
        return new OfferItem(id, kind == "pack", name)
        {
            Who = Text(e, "who"),
            Credits = Lenient.Long(e, "credits") is >= 0 and var c ? c : null,
            Line = Text(e, "line"),
            BarPct = Lenient.Int(e, "bar_pct") is >= 0 and <= 100 and var pct ? pct : null,
            Included = Lenient.Array(e, "included").Where(l => l.ValueKind == JsonValueKind.String)
                .Select(l => KiffHeld.Visible(l.GetString()!).Trim()).Where(l => l.Length > 0).ToList(),
            Price = Lenient.Field(e, "price") is { ValueKind: JsonValueKind.Object } p && Text(p, "text") is { } text
                ? new OfferPrice(Lenient.Long(p, "cents"), Text(p, "currency"), text, Text(p, "per_thousand"), Lenient.Text(p, "vat") == "included")
                : null,
            Badge = Text(e, "badge"),
            Current = Lenient.Bool(e, "current"),
            Featured = Lenient.Bool(e, "featured"),
            Buy = Lenient.Bool(e, "buy"),
        };
    }
}

/// <summary>A card in Choose a plan: its item, whether it's the highlighted one, and its checkout when it has a Buy.</summary>
public sealed record PlanCard(OfferItem Item, bool Featured, CheckoutItem? Checkout);

/// <summary>
/// Choose a plan as drawn from the offering, side by side on the desktop: the plans' cards (the featured one outlined, with the
/// only filled button), the one line in place of the plans' buttons when some can't be bought here (KIFF's
/// <c>cancel_first</c> or <c>billed_elsewhere</c>, whichever it sent, once), the renewal line under the buttons, then the
/// packs with their title and line, and KIFF's <c>none</c> when it sent one. A Buy only where KIFF says <c>buy</c>; nothing is
/// drawn from anything else. A failed read draws nothing, and so does one for someone who doesn't manage billing: only they
/// see Choose a plan and its Buys, since KIFF's checkout (<c>POST /v1/me/billing/checkout</c>) needs <c>billing.manage</c>.
/// </summary>
public sealed record PlansView(IReadOnlyList<PlanCard> Plans, string? NoBuy, string? Renews, string? PacksTitle, string? PacksSub,
    IReadOnlyList<PlanCard> Packs, string? None)
{
    /// <summary>KIFF's <c>words.per_month</c>, drawn after each plan's price; none when it sent none.</summary>
    public string? PerMonth { get; init; }

    public static readonly PlansView Nothing = new([], null, null, null, null, [], null);

    public bool Empty => Plans.Count == 0 && Packs.Count == 0 && None is null;

    /// <summary>
    /// Choose a plan from KIFF's offering, for whoever manages billing (the session's <c>billing.manage</c>); for anyone else,
    /// and for a failed read, nothing: no Choose a plan and no Buy.
    /// </summary>
    public static PlansView Of(Offering? offering, bool managesBilling)
    {
        if (offering is null || !managesBilling) return Nothing;
        var plans = offering.Plans;
        // One featured plan at most: the first KIFF marks.
        var featured = plans.FirstOrDefault(p => p.Featured)?.Id;
        var cards = plans.Select(p => new PlanCard(p, p.Id == featured, CheckoutItem.For(p))).ToList();
        var packs = offering.Packs.Select(p => new PlanCard(p, false, CheckoutItem.For(p))).ToList();
        var w = offering.Words;
        return new(cards,
            cards.Any(c => c.Checkout is null) ? w.CancelFirst ?? w.BilledElsewhere : null,
            cards.Count > 0 ? w.Renews : null,
            packs.Count > 0 ? w.PacksTitle : null,
            packs.Count > 0 ? w.PacksSub : null,
            packs, w.None)
        {
            PerMonth = w.PerMonth,
        };
    }

    /// <summary>
    /// Compare plans: every "What you get" line of the plans, once each in the order they first come, and for each plan whether
    /// it has that line.
    /// </summary>
    public IReadOnlyList<(string Line, IReadOnlyList<bool> Has)> Compare() =>
        Plans.SelectMany(p => p.Item.Included).Distinct(StringComparer.Ordinal)
            .Select(l => (l, (IReadOnlyList<bool>)Plans.Select(p => p.Item.Included.Contains(l, StringComparer.Ordinal)).ToList())).ToList();

    /// <summary>
    /// A plan's line after its price: KIFF's <c>words.per_month</c> as it sent it ("a month, VAT included" or "a month", KIFF's
    /// call for the channel and the country). Only when KIFF sent none, the app's own "a month, VAT included" where the price
    /// says VAT is included, else "{price} a month", so VAT is never said included on a guess.
    /// </summary>
    public string PriceLine(WordBook w, OfferPrice price) =>
        PerMonth ?? (price.VatIncluded
            ? NewLines.Get(w, "plans.a_month_vat")
            : w.Get("billing.price_per", ("price", price.Text), ("period", w.Get("usage.month"))));

    /// <summary>
    /// The price per 1,000 credits, as KIFF wrote it: "€16.33 per 1,000 credits", with 1,000 written as the language writes
    /// numbers; none when KIFF sent none.
    /// </summary>
    public static string? PerThousand(WordBook w, OfferPrice? price) =>
        price?.PerThousand is { } p
            ? NewLines.Get(w, "plans.per_thousand", ("price", p), ("thousand", 1000.ToString("N0", Locale.Culture(w.Language))))
            : null;

    /// <summary>A plan's Buy, by name: "Choose Solo Plus · €49 a month" (its button reads Buy on kiff.dev).</summary>
    public static string BuyName(WordBook w, OfferItem item) => item.Price is { } price
        ? NewLines.Get(w, "plans.choose_price", ("plan", item.Name), ("price", price.Text))
        : item.Name;
}
