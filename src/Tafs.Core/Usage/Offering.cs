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
/// "upgrade" or "downgrade"), and a plan's <c>scheduled</c> mark with its <c>scheduled_line</c>: the account moves to it at the
/// renewal (a downgrade chosen in the period), as KIFF read it from the store's own record. A field KIFF leaves out is none.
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
    public bool Scheduled { get; init; }
    public string? ScheduledLine { get; init; }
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
        // Only a store's own subscription can be changed in place; on kiff.dev (the desktop's one place to buy) it never can.
        return Replaces(item) ? OfferDraw.None : OfferDraw.Choose;
    }

    /// <summary>A plan that would replace the account's plan: it names a change, KIFF says who bills the plan, or a plan is current.</summary>
    public bool Replaces(OfferItem item) =>
        !item.IsPack && (item.Change is not null || BilledBy is not null || Plans.Any(p => p.Current));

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
            Scheduled = kind == "plan" && Lenient.Bool(e, "scheduled"),
            ScheduledLine = kind == "plan" ? Text(e, "scheduled_line") : null,
        };
    }
}

/// <summary>
/// Why a card has no Buy, drawn in the button's place (<c>vectors/plan-cards.json</c>'s <c>slot</c>): the account's plan
/// ("Current plan"); the account already moves to it at the renewal, with KIFF's <c>scheduled_line</c> (a Buy would ask for
/// the same change twice); another channel bills it, with KIFF's <c>billed_elsewhere</c>; the account holds a plan kiff.dev's
/// checkout can't change, with KIFF's <c>cancel_first</c>; on sale, but KIFF sent no period for its price, so no price and no
/// Buy; else not available here. The last two in the app's own line, "Not available here right now.".
/// </summary>
public enum NoBuy { None, Current, Scheduled, BilledElsewhere, CancelFirst, NotPriced, NotAvailable }

/// <summary>
/// A card in Choose a plan: its item, what its Buy sends when it has one, and when it hasn't, why, with KIFF's line for it
/// (<c>billed_elsewhere</c> or <c>cancel_first</c>), drawn on the card in the button's place, so no card is left blank.
/// </summary>
public sealed record PlanCard(OfferItem Item, BuyItem? Buy, NoBuy Why = NoBuy.None, string? WhyLine = null);

/// <summary>
/// Choose a plan as drawn from the offering, as the owner's single list on every app: one column of full-width cards, each
/// with its name and who it's for, its price and KIFF's line after it, one filled Buy ("Get {plan} on kiff.dev") the same on
/// every card that can be bought, and in its place on any other card why not (the current plan, or KIFF's line); then what the
/// plan adds to the one before it (<see cref="Adds"/>). Once under the cards, KIFF's renewal line; then the packs with their
/// title and line, and KIFF's <c>none</c> when it sent one. No badge, bar, price per 1,000 or comparison. A Buy only where
/// <see cref="Offering.Draw"/> says so: KIFF's <c>buy</c> and a product, not the current plan, and for a plan nothing that would
/// change or sit beside the plan the account has; nothing is drawn from anything else. A failed read draws nothing, and so does
/// one for someone who doesn't manage billing: only they see Choose a plan and its Buys, since only they can change the plan
/// (<c>billing.manage</c>), on kiff.dev's upgrade page too.
/// </summary>
public sealed record PlansView(IReadOnlyList<PlanCard> Plans, string? Renews, string? PacksTitle, string? PacksSub,
    IReadOnlyList<PlanCard> Packs, string? None)
{
    /// <summary>KIFF's <c>words.per_month</c>, drawn after each plan's price; none when it sent none.</summary>
    public string? PerMonth { get; init; }

    public static readonly PlansView Nothing = new([], null, null, null, [], null);

    public bool Empty => Plans.Count == 0 && Packs.Count == 0 && None is null;

    /// <summary>Whether KIFF marks one of the plans as the account's: Plan & usage's row reads Change plan, else Choose a plan.</summary>
    public bool HasCurrent => Plans.Any(p => p.Item.Current);

    /// <summary>
    /// Choose a plan from KIFF's offering, for whoever manages billing (the session's <c>billing.manage</c>); for anyone else,
    /// and for a failed read, nothing: no Choose a plan and no Buy.
    /// </summary>
    public static PlansView Of(Offering? offering, bool managesBilling)
    {
        if (offering is null || !managesBilling) return Nothing;
        var w = offering.Words;
        PlanCard Card(OfferItem i) => offering.Draw(i) switch
        {
            // No price without its period: a plan on sale with no per_month has no Buy.
            OfferDraw.Choose when !i.IsPack && w.PerMonth is null => new(i, null, NoBuy.NotPriced),
            OfferDraw.Choose when BuyItem.For(i) is { } buy => new(i, buy),
            // An id BuyItem won't send has no Buy, as if KIFF didn't sell it here.
            OfferDraw.Choose => new(i, null, NoBuy.NotAvailable),
            OfferDraw.Current => new(i, null, NoBuy.Current),
            // The change the store already holds for the renewal, in KIFF's words, in the Buy's place: before any other reason,
            // since it's what is true of this plan. Marked with no line, it's drawn as any other card with no Buy.
            _ when !i.IsPack && i.Scheduled && i.ScheduledLine is { } line => new(i, null, NoBuy.Scheduled, line),
            // The reason a plan can't be bought here, whatever KIFF's buy says, with KIFF's line for it: another channel bills
            // the account's plan, or the account holds a plan kiff.dev's checkout can't change. Without KIFF's line, the
            // app's own. A pack has no such reason.
            _ when !i.IsPack && offering.BilledElsewhere && w.BilledElsewhere is { } line => new(i, null, NoBuy.BilledElsewhere, line),
            _ when !i.IsPack && !offering.BilledElsewhere && offering.Replaces(i) && w.CancelFirst is { } line =>
                new(i, null, NoBuy.CancelFirst, line),
            _ => new(i, null, NoBuy.NotAvailable),
        };
        var cards = offering.Plans.Select(Card).ToList();
        var packs = offering.Packs.Select(Card).ToList();
        return new(cards,
            cards.Count > 0 ? w.Renews : null,
            packs.Count > 0 ? w.PacksTitle : null,
            packs.Count > 0 ? w.PacksSub : null,
            packs, w.None)
        {
            PerMonth = w.PerMonth,
        };
    }

    /// <summary>
    /// What a plan adds to the one before it, in KIFF's order: "Everything in {that plan}, plus:" and the lines of KIFF's
    /// <c>included</c> the one before doesn't have, in this plan's order. The first plan has no plan before it, and lists all it
    /// includes. Every line is KIFF's; none is made up here.
    /// </summary>
    public (OfferItem? Previous, IReadOnlyList<string> Lines) Adds(int index)
    {
        var item = Plans[index].Item;
        if (index == 0) return (null, item.Included);
        var before = Plans[index - 1].Item;
        if (!Builds(item, before)) return (null, item.Included);
        return (before, item.Included.Where(l => !before.Included.Contains(l, StringComparer.Ordinal)).ToList());
    }

    /// <summary>
    /// Whether a plan builds on the one before it, so its card can say "Everything in {before}, plus:": every line KIFF gives
    /// the plan before is this plan's too, but at most its credits line (the included line that starts with KIFF's own
    /// <c>line</c> for it), which a larger plan replaces. Otherwise the card lists all the plan includes, with no heading.
    /// </summary>
    static bool Builds(OfferItem plan, OfferItem before)
    {
        // The plan before must have lines and a credits line of its own, even when nothing is missing: without one, there's no
        // credits line it can replace, and no heading is drawn (the reference and iOS, plan-cards.json's `line: ""`).
        if (before.Included.Count == 0 || before.Line is not { Length: > 0 } line) return false;
        var missing = before.Included.Where(l => !plan.Included.Contains(l, StringComparer.Ordinal)).ToList();
        return missing.Count <= 1 && missing.All(l => l.StartsWith(line, StringComparison.Ordinal));
    }

    /// <summary>
    /// A plan's line after its price: KIFF's <c>words.per_month</c> as it sent it ("a month, VAT included" or "a month", KIFF's
    /// call for the channel and the country). When KIFF sent none, nothing: the price is drawn alone, never with a "month" or a
    /// VAT of the app's own.
    /// </summary>
    public string? PriceLine => PerMonth;

    /// <summary>A plan's price as KIFF wrote it, only with its period (<see cref="PriceLine"/>): never a price without it.</summary>
    public string? PriceOf(OfferItem item) => PerMonth is null ? null : item.Price?.Text;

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
