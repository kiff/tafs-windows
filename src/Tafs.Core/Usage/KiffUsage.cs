using System.Globalization;
using System.Text.Json;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Usage;

/// <summary>A pack of credits KIFF sells: its id, name and KIFF's line, and whether it's the First month pack (bought once).</summary>
public sealed record UsagePack(string Id, string Name, string Line, bool Once);

/// <summary>
/// A member's request to the account's admins (<c>kind</c> <c>raise</c>, or a <c>pack</c> naming it): its reason, and where it
/// stands (open, approved, declined, withdrawn or expired), with the admin's note when declined.
/// </summary>
public sealed record PackRequest(string Id, string Kind, string? Pack, string Reason, string Status, string? Note);

/// <summary>
/// KIFF's usage (<c>GET /v1/me/usage</c>), as the iPad's <c>KIFFClient.Usage</c>: the plan, who bills it, the packs on sale,
/// and members' requests (every open one for someone who manages billing, this person's own otherwise). Buying is the phone's
/// (a PC has no store); Raise and Decline are signed by the device key after Windows Hello (<see cref="DeviceSigning"/>).
/// </summary>
public sealed record KiffUsage(string? Plan, string? BillingSource, DateTimeOffset? AppleSoloUntil, IReadOnlyList<UsagePack> Packs,
    IReadOnlyList<PackRequest> Requests)
{
    public const string Path = "/v1/me/usage";
    public const string RequestsPath = "/v1/me/pack-requests";
    public static string WithdrawPath(string id) => RequestsPath + "/" + CloudRead.PathPart(id) + "/withdraw";
    public static string DeclinePath(string id) => RequestsPath + "/" + CloudRead.PathPart(id) + "/decline";

    /// <summary>KIFF's answer; a field it can't read is none, a pack or request it can't read is left out.</summary>
    public static KiffUsage? Read(JsonElement a)
    {
        if (a.ValueKind != JsonValueKind.Object) return null;
        var billing = Lenient.Field(a, "billing") is { ValueKind: JsonValueKind.Object } b ? b : (JsonElement?)null;
        var packs = Lenient.Field(a, "store") is { ValueKind: JsonValueKind.Object } store
            ? Lenient.Array(store, "packs").Where(p => p.ValueKind == JsonValueKind.Object && Lenient.Text(p, "id") is not null && Lenient.Text(p, "name") is not null)
                .Select(p => new UsagePack(Lenient.Text(p, "id")!, Lenient.Text(p, "name")!, Lenient.Text(p, "line") ?? "", Lenient.Bool(p, "once"))).ToList()
            : [];
        var requests = Lenient.Array(a, "requests").Where(r => r.ValueKind == JsonValueKind.Object && Lenient.Text(r, "id") is not null && Lenient.Text(r, "status") is not null)
            .Select(r => new PackRequest(Lenient.Text(r, "id")!, Lenient.Text(r, "kind") ?? "pack", Lenient.Text(r, "pack"), Lenient.Text(r, "reason") ?? "",
                Lenient.Text(r, "status")!, Lenient.Text(r, "note"))).ToList();
        var tiers = Lenient.Field(a, "store") is { ValueKind: JsonValueKind.Object } listed
            ? Lenient.Array(listed, "plans").Where(p => p.ValueKind == JsonValueKind.Object && Lenient.Text(p, "id") is not null && Lenient.Text(p, "name") is not null)
                .Select(p => new UsageTier(Lenient.Text(p, "id")!, Lenient.Text(p, "name")!, Lenient.Bool(p, "current"))).ToList()
            : [];
        return new(Lenient.Text(a, "plan"), billing is { } bill ? Lenient.Text(bill, "source") : null,
            billing is { } bill2 ? Lenient.At(bill2, "apple_solo_until") : null, packs, requests) { Tiers = tiers };
    }

    /// <summary>The plans KIFF's store lists (<c>store.plans</c>: Solo and its tiers), with the one the account is on; none while KIFF lists none.</summary>
    public IReadOnlyList<UsageTier> Tiers { get; init; } = [];

    /// <summary>
    /// Solo on kiff.dev, "Get {plan} on kiff.dev" by the name KIFF's store gives it: only when KIFF's <c>can_buy.web.solo</c>
    /// (<see cref="WebBuy"/>, from <c>GET /v1/me/usage/credits</c>) is exactly <c>true</c>, and KIFF's store names Solo and the
    /// account isn't on it. KIFF decides who may buy it and checks it all again at checkout; the app keeps no rule of its own.
    /// </summary>
    public UsageTier? SoloOnWeb(WebBuy? web) =>
        web?.Solo == true && Tiers.FirstOrDefault(t => t.Id == CheckoutItem.Solo) is { Current: false } solo ? solo : null;

    /// <summary>
    /// Solo Plus and Max on kiff.dev, one "Get {plan} on kiff.dev" each: only when KIFF's <c>can_buy.web.tiers</c> is exactly
    /// <c>true</c>; KIFF's store gives the list, less the one the account is on, Solo (it has its own flag) and any the app
    /// doesn't buy.
    /// </summary>
    public IReadOnlyList<UsageTier> TiersOnWeb(WebBuy? web) =>
        web?.Tiers == true ? Tiers.Where(t => !t.Current && t.Id != CheckoutItem.Solo && CheckoutItem.ForPlan(t.Id) is not null).ToList() : [];

    /// <summary>
    /// The credit packs on kiff.dev, one "Get {pack} on kiff.dev" each, in the store's order: those KIFF's <c>can_buy.web.packs</c>
    /// lists that KIFF's store sells too (its name), never the First month pack, which is bought once in an app store.
    /// </summary>
    public IReadOnlyList<UsagePack> PacksOnWeb(WebBuy? web) =>
        web?.Packs is { Count: > 0 } listed
            ? Packs.Where(p => !p.Once && listed.Contains(p.Id) && CheckoutItem.ForPack(p.Id) is not null).DistinctBy(p => p.Id).ToList()
            : [];

    /// <summary>Who bills the plan, in one line; none when no plan is billed.</summary>
    public string? BillingLine(WordBook w) => BillingSource switch
    {
        "apple" => w.Get("billing.by_apple"),
        "google" => w.Get("billing.by_google_play"),
        "stripe" => w.Get("billing.by_kiff"),
        "contract" => w.Get("billing.by_agreement"),
        _ => null,
    };

    /// <summary>
    /// What someone who doesn't manage billing asks an admin for on this plan, as the iPad: a raise of the spend limit on
    /// Company (<c>team</c>), a pack on Solo while packs are on sale; nothing on others. True is a raise.
    /// </summary>
    public bool? Asks => Plan switch
    {
        "team" => true,
        "solo" => Packs.Any(p => !p.Once) ? false : null,
        _ => null,
    };

    /// <summary>The packs a member may ask for: those that can be bought again.</summary>
    public IReadOnlyList<UsagePack> Askable => Packs.Where(p => !p.Once).ToList();

    /// <summary>This member's own request still open.</summary>
    public PackRequest? Waiting(bool managesBilling) => managesBilling ? null : Requests.FirstOrDefault(r => r.Status == "open");

    /// <summary>The member's request while it waits, in the line both apps share.</summary>
    public static string AskedLine(WordBook w, PackRequest r) => w.Get(r.Kind == "raise" ? "billing.ask.asked_raise" : "billing.ask.asked_pack");

    /// <summary>The member's latest answered request, in the lines both apps share; none while none was answered.</summary>
    public string? LastAnswer(WordBook w, bool managesBilling)
    {
        if (managesBilling || Requests.FirstOrDefault() is not { } r) return null;
        return r.Status switch
        {
            "approved" => w.Get(r.Kind == "raise" ? "billing.ask.raised" : "billing.ask.added_pack"),
            "declined" => r.Note is { Length: > 0 } note ? w.Get("billing.ask.declined_note", ("note", note)) : w.Get("billing.ask.declined"),
            "expired" => w.Get("billing.ask.expired"),
            _ => null,
        };
    }

    /// <summary>Open requests, for someone who manages billing.</summary>
    public IReadOnlyList<PackRequest> Open(bool managesBilling) => managesBilling ? Requests.Where(r => r.Status == "open").ToList() : [];

    /// <summary>An open request as someone who manages billing reads it: "Someone asks to raise the spend limit.", "Someone asks for Rayo."</summary>
    public string RequestLine(WordBook w, PackRequest r) =>
        r.Kind == "raise" ? w.Get("billing.ask.someone_raise") : w.Get("billing.ask.someone_pack", ("pack", PackLine(w, r.Pack)));

    /// <summary>A pack's line, as KIFF sells it; "a pack" when it isn't on sale.</summary>
    public string PackLine(WordBook w, string? id) =>
        id is null ? w.Get("usage.pack_credits") : Packs.FirstOrDefault(p => p.Id == id)?.Line is { Length: > 0 } line ? line
        : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(id);

    /// <summary>The ask: <c>{"kind": "raise", "reason"}</c>, or <c>{"pack", "reason"}</c> (no kind means a pack).</summary>
    public static byte[] AskBody(bool raise, string? pack, string reason)
    {
        var body = new Dictionary<string, string> { ["reason"] = reason.Trim() };
        if (raise) body["kind"] = "raise";
        else if (pack is not null) body["pack"] = pack;
        return JsonSerializer.SerializeToUtf8Bytes(body);
    }

    public static byte[] DeclineBody(string note) => JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { ["note"] = note.Trim() });
}
