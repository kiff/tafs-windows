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
/// A plan or a credit pack in KIFF's offering: its id (sent as it came with a Buy), its name, who it's for, its credits and
/// their line, the bar KIFF drew to scale (<c>bar_pct</c>, 0 to 100), the "What you get" lines, the price, the badge, and
/// whether it's the account's plan (<c>current</c>), the highlighted one (<c>featured</c>), and on sale to this account here
/// now (<c>buy</c>), the product the channel sells it as (<c>product</c>), and the plan change it would be (<c>change</c>,
/// "upgrade" or "downgrade"). A field KIFF leaves out is none.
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
    public string? Product { get; init; }
    public string? Change { get; init; }
}

/// <summary>How an item of the offering is drawn: as the account's current plan, with a Buy, or with no button.</summary>
public enum OfferDraw { None, Current, Choose }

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
/// usage: its channel, the store it answers for (<c>store</c>, <c>web</c> here), who bills the account's plan
/// (<c>billed_by</c>: <c>stripe</c> for kiff.dev, <c>apple</c> or <c>google</c> for a store), the items and the words. Its <c>country</c> is for display only and isn't read, nor are the who-line's and badge's keys (<c>who_key</c>,
/// <c>badge_key</c>, ids for tests): who and badge are drawn as sent. Read leniently: a read that isn't reached, isn't a 2xx or isn't an object is none, never said as an error and never
/// made up from anything else; an item without an id of KIFF's shape, a kind the app knows or a name is left out, and so is a
/// field of the wrong kind.
/// </summary>
public sealed record Offering(string? Channel, string? BilledBy, IReadOnlyList<OfferItem> Items, OfferWords Words)
{
    public const string Path = "/v1/offering?channel=web";

    /// <summary>The store KIFF answered for: <c>web</c> for kiff.dev, which is where the desktop buys.</summary>
    public string? Store { get; init; }

    /// <summary>Who bills a plan bought in each store: Apple, Google Play, and Stripe for kiff.dev.</summary>
    static readonly Dictionary<string, string> StoreBiller = new(StringComparer.Ordinal)
    {
        ["apple"] = "apple",
        ["google"] = "google",
        ["web"] = "stripe",
    };

    /// <summary>
    /// Whether another channel bills the account's plan: KIFF names who bills it (<c>billed_by</c>) and it isn't this store's
    /// own (Stripe for kiff.dev), whether or not KIFF sent its <c>billed_elsewhere</c> line.
    /// </summary>
    public bool BilledElsewhere =>
        BilledBy is not null && !(StoreBiller.TryGetValue(Store ?? "web", out var own) && own == BilledBy);

    /// <summary>
    /// How an item is drawn. The account's plan is drawn as the current plan, with no Buy. Any other item has a Buy only when
    /// KIFF says <c>buy</c> and names its product; a plan also not while another channel bills the account's plan, and not when
    /// buying it would change a plan (it names a change, the account's plan is billed, or a plan is current): kiff.dev's
    /// checkout starts a plan, it never changes one, and the desktop buys only there. Whatever KIFF's <c>buy</c> says.
    /// </summary>
    public OfferDraw Draw(OfferItem item)
    {
        if (item.Current) return OfferDraw.Current;
        if (!item.Buy || item.Product is null) return OfferDraw.None;
        if (item.IsPack) return OfferDraw.Choose;
        if (BilledElsewhere) return OfferDraw.None;
        var replaces = item.Change is not null || BilledBy is not null || Plans.Any(p => p.Current);
        // Only a store's own subscription can be changed in place; on kiff.dev (the desktop's one place to buy) it never can.
        return replaces ? OfferDraw.None : OfferDraw.Choose;
    }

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
        return new(Text(answer, "channel"), Text(answer, "billed_by"), items, words) { Store = Text(answer, "store") };
    }

    /// <summary>A line as drawn: no direction mark, no line break, and none when nothing is left.</summary>
    static string? Text(JsonElement o, string name) =>
        Lenient.Text(o, name) is { } t && KiffHeld.Visible(t).Trim() is { Length: > 0 } shown ? shown : null;

    static OfferItem? Item(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        var kind = Lenient.Text(e, "kind");
        if (kind is not ("plan" or "pack") || Lenient.Text(e, "id") is not { } id || !BuyItem.IsItemId(id) || Text(e, "name") is not { } name)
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
            Product = Text(e, "product"),
            Change = Text(e, "change"),
        };
    }
}

/// <summary>A card in Choose a plan: its item, whether it's the highlighted one, and what its Buy sends when it has one.</summary>
public sealed record PlanCard(OfferItem Item, bool Featured, BuyItem? Buy);

/// <summary>
/// Choose a plan as drawn from the offering, side by side on the desktop: the plans' cards (the featured one outlined, with the
/// only filled button), the one line in place of the plans' buttons when some can't be bought here (KIFF's
/// <c>cancel_first</c> or <c>billed_elsewhere</c>, whichever it sent, once), the renewal line under the buttons, then the
/// packs with their title and line, and KIFF's <c>none</c> when it sent one. A Buy only where <see cref="Offering.Draw"/> says
/// so: KIFF's <c>buy</c> and a product, not the current plan, and for a plan nothing that would change or sit beside the plan
/// the account has; nothing is drawn from anything else. A failed read draws nothing, and so does one for someone who doesn't manage billing: only they
/// see Choose a plan and its Buys, since only they can change the plan (<c>billing.manage</c>), on kiff.dev's upgrade page too.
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
        BuyItem? Buy(OfferItem i) => offering.Draw(i) == OfferDraw.Choose ? BuyItem.For(i) : null;
        var cards = plans.Select(p => new PlanCard(p, p.Id == featured, Buy(p))).ToList();
        var packs = offering.Packs.Select(p => new PlanCard(p, false, Buy(p))).ToList();
        var w = offering.Words;
        return new(cards,
            cards.Any(c => c.Buy is null) ? w.CancelFirst ?? w.BilledElsewhere : null,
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
    /// call for the channel and the country). When KIFF sent none, nothing: the price is drawn alone, never with a "month" or a
    /// VAT of the app's own.
    /// </summary>
    public string? PriceLine => PerMonth;

    /// <summary>
    /// The price per 1,000 credits, as KIFF wrote it: "€16.33 per 1,000 credits", with 1,000 written as the language writes
    /// numbers; none when KIFF sent none.
    /// </summary>
    public static string? PerThousand(WordBook w, OfferPrice? price) =>
        price?.PerThousand is { } p
            ? w.Get("plans.per_thousand", ("price", p), ("thousand", 1000.ToString("N0", Locale.Culture(w.Language))))
            : null;

    /// <summary>
    /// What a Buy reads, on a plan's card and a pack's row alike: the word book's <c>billing.tier_on_web</c> ("Get {plan} on
    /// kiff.dev") filled with the item's own name as KIFF's offering sends it ("Get Solo Plus on kiff.dev", "Get 500 credits on
    /// kiff.dev"), as the Mac's and the Linux app's Buy read.
    /// </summary>
    public static string BuyLabel(WordBook w, OfferItem item) => w.Get("billing.tier_on_web", ("plan", item.Name));

    /// <summary>A plan's Buy, by name: "Choose Solo Plus · €49 a month" (its button reads Get Solo Plus on kiff.dev).</summary>
    public static string BuyName(WordBook w, OfferItem item) => item.Price is { } price
        ? w.Get("plans.choose_price", ("plan", item.Name), ("price", price.Text))
        : item.Name;
}
