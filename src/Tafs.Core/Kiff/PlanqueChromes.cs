using System.Text.Json;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Kiff;

/// <summary>
/// A Chrome paired to the account: planque's id, the name it was given, and what it says it is; with the connections that run
/// in it, as planque decides them (none when planque doesn't say: an older planque).
/// </summary>
/// <remarks>
/// <c>KeepPictures</c> is whether its pairer chose to keep pictures of a taf's steps in it, and <c>Yours</c> whether this
/// person paired it, as planque lists them; both false from a planque that doesn't say.
/// </remarks>
public sealed record PairedChrome(string Id, string Name, string? Browser, string? Os, IReadOnlyList<ChromeUse>? Connections = null,
    bool KeepPictures = false, bool Yours = false)
{
    /// <summary>When it was paired (<c>paired_at</c>); none from a planque that doesn't say, or a time that isn't one.</summary>
    public DateTimeOffset? PairedAt { get; init; }
}

/// <summary>A connection that runs in a Chrome, as planque lists it: its grant, the taf's name, and the sites it reaches.</summary>
public sealed record ChromeUse(string Grant, string Name, IReadOnlyList<string> Sites)
{
    /// <summary>planque says that it lists no site: its taf's Card is what limits it. Not so where it doesn't say, which tells nothing.</summary>
    public bool ListsNone { get; init; }
}

/// <summary>
/// Account › Chrome (docs/chrome.md), as the iPad's <c>ChromesView</c> and <c>PlanqueClient</c>'s Chrome routes: the Chromes
/// paired to the account, read and unpaired as this device (planque's <c>signedSafe</c> routes: the device key is enough, with
/// no approval window). Pairing binds the approval key the extension later trusts, so it stays on the phone (as planque's
/// own code decides it). planque's own switch decides whether Chrome shows at all.
/// </summary>
public static class PlanqueChromes
{
    /// <summary>
    /// What Pair a Chrome says on this computer: where to pair it, tafs on the phone (<c>chrome.pair_on_phone</c>), since the
    /// extension trusts only the phone's approval key. Before those words are shared, that it can't approve here.
    /// </summary>
    public static string PairLine(WordBook w) =>
        w.Get(w.Has("chrome.pair_on_phone") ? "chrome.pair_on_phone" : "approval.device_can_not_approve_approve");

    public static string ListPath(string tenant) => $"/v1/accounts/{CloudRead.PathPart(tenant)}/chromes";
    public static string ChromePath(string tenant, string chrome) => ListPath(tenant) + "/" + CloudRead.PathPart(chrome);

    /// <summary>The Chromes, as planque lists them; one it can't read is left out. None for an answer that isn't a list.</summary>
    public static IReadOnlyList<PairedChrome>? Read(JsonElement a) =>
        a.ValueKind == JsonValueKind.Object && Lenient.Field(a, "chromes") is { ValueKind: JsonValueKind.Array } list
            ? list.EnumerateArray()
                .Where(c => c.ValueKind == JsonValueKind.Object && Lenient.Text(c, "chrome_id") is { Length: > 0 } && Lenient.Text(c, "name") is not null)
                .Select(c => new PairedChrome(Lenient.Text(c, "chrome_id")!, Lenient.Text(c, "name")!, Lenient.Text(c, "browser"), Lenient.Text(c, "os"),
                    Lenient.Field(c, "connections") is { ValueKind: JsonValueKind.Array } on ? Uses(on) : null,
                    KeepPictures: Lenient.Bool(c, "keep_pictures"), Yours: Lenient.Bool(c, "yours"))
                {
                    PairedAt = Lenient.Text(c, "paired_at") is { } at && Asks.IsTime(at)
                        && DateTimeOffset.TryParse(at, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var paired) ? paired : null,
                })
                .ToList()
            : null;

    /// <summary>
    /// Whether Account shows Chrome, from planque's answer to the list: only once it lists them. Its route off (404), or a person
    /// who may not connect tools (403, <c>capConnect</c>), shows none, as the iPad does while <c>chromes</c> is nil.
    /// </summary>
    public static bool Offered(int status) => status is >= 200 and <= 299;

    /// <summary>"Chrome on Windows", when the Chrome says both.</summary>
    public static string? Says(WordBook w, PairedChrome c) =>
        c.Browser is { Length: > 0 } b && c.Os is { Length: > 0 } o ? w.Get("chrome.browser_on", ("browser", b), ("system", o)) : null;

    /// <summary>
    /// planque's connections on a Chrome (<c>connections: [{grant, name, sites}]</c>, planque#370): the live ones, decided by
    /// planque once so no app writes the rule again. One without a grant is left out; its sites are the texts among them.
    /// </summary>
    static List<ChromeUse> Uses(JsonElement on) =>
        on.EnumerateArray()
            .Where(u => u.ValueKind == JsonValueKind.Object && Lenient.Text(u, "grant") is { Length: > 0 })
            .Select(u => new ChromeUse(Lenient.Text(u, "grant")!, Lenient.Text(u, "name") ?? "",
                Lenient.Array(u, "sites").Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Where(x => x.Length > 0).ToList())
            {
                ListsNone = u.TryGetProperty("sites", out var sites)
                    && (sites.ValueKind == JsonValueKind.Null || sites.ValueKind == JsonValueKind.Array && sites.GetArrayLength() == 0),
            })
            .ToList();

    /// <summary>
    /// The sites a Chrome's connections reach, as the owner reads them ("wikipedia.org, shop.example"): each once, in planque's
    /// order. Empty when it has none, or planque didn't say.
    /// </summary>
    public static string Sites(PairedChrome c)
    {
        var seen = new List<string>();
        foreach (var site in (c.Connections ?? []).SelectMany(u => u.Sites)) if (!seen.Contains(site)) seen.Add(site);
        return string.Join(", ", seen);
    }

    /// <summary>"Used for wikipedia.org, shop.example" under a Chrome; none when nothing runs in it.</summary>
    public static string? UsedFor(WordBook w, PairedChrome c) => Sites(c) is { Length: > 0 } sites ? w.Get("chrome.used_for", ("sites", sites)) : null;

    /// <summary>What Unpair says it ends, before it asks ("Your Chrome" 3); none when nothing runs in it.</summary>
    public static string? UnpairEnds(WordBook w, PairedChrome c) => Sites(c) is { Length: > 0 } sites ? w.Get("chrome.unpair_ends", ("sites", sites)) : null;

    // Pictures of pages: kept pictures of a taf's steps in a Chrome are its pairer's choice, and
    // an admin's off covers every Chrome on the account. This computer only takes pictures away: the pairer's off for their own
    // Chrome, an admin's off for every Chrome. Turning them on is the phone's, so a switch that's off is drawn greyed, with why.

    /// <summary>Whether an admin turned pictures off for every Chrome on the account, as planque's list says; false when it doesn't.</summary>
    public static bool PicturesOff(JsonElement a) => a.ValueKind == JsonValueKind.Object && Lenient.Bool(a, "pictures_off");

    /// <summary>A Chrome's own pictures switch: <c>PUT …/chromes/{chrome}/pictures</c>.</summary>
    public static string PicturesPath(string tenant, string chrome) => ChromePath(tenant, chrome) + "/pictures";

    /// <summary>Every Chrome's pictures, an admin's: <c>PUT …/chromes/pictures</c>.</summary>
    public static string PicturesOffPath(string tenant) => ListPath(tenant) + "/pictures";

    /// <summary>The pairer's off, the only body this computer sends to <see cref="PicturesPath"/>.</summary>
    public static ReadOnlySpan<byte> KeepOffBody => """{"keep":false}"""u8;

    /// <summary>An admin's off for every Chrome, the only body this computer sends to <see cref="PicturesOffPath"/>.</summary>
    public static ReadOnlySpan<byte> OffAllBody => """{"off":true}"""u8;

    /// <summary>What may change every Chrome's pictures: KIFF's <c>account.settings</c>, an admin's.</summary>
    public const string Admin = "account.settings";

    /// <summary>The section's lines it can't be drawn without.</summary>
    public static readonly IReadOnlyList<string> PictureKeys =
    [
        "chrome.pictures_this_chrome", "chrome.pictures_this_chrome_note", "chrome.pictures_off_all",
        "chrome.pictures_off_all_note", "chrome.pictures_deleting", "chrome.pictures_admin_off",
    ];

    /// <summary>The section's words; <c>OnFromPhone</c> only once the words say it (a phone draws turning it on).</summary>
    public sealed record PictureLines(string ThisChrome, string ThisChromeNote, string OffAll, string OffAllNote, string Deleting,
        string AdminOff, string? OnFromPhone);

    /// <summary>The section's words, or none until every one of <see cref="PictureKeys"/> is in the pinned words: never half a section.</summary>
    public static PictureLines? Lines(WordBook w) =>
        PictureKeys.All(w.Has)
            ? new(w.Get(PictureKeys[0]), w.Get(PictureKeys[1]), w.Get(PictureKeys[2]), w.Get(PictureKeys[3]), w.Get(PictureKeys[4]),
                w.Get(PictureKeys[5]), w.Has("chrome.pictures_on_from_phone") ? w.Get("chrome.pictures_on_from_phone") : null)
            : null;

    /// <summary>A Chrome's switch as drawn here: on, and whether it may be turned off from this computer (never on).</summary>
    public sealed record Switch(bool On, bool MayTurnOff);

    /// <summary>The switch for a Chrome this person paired; none for anyone else's, or from a planque that doesn't say.</summary>
    public static Switch? SwitchFor(PairedChrome c, bool picturesOff)
    {
        if (!c.Yours) return null;
        var on = c.KeepPictures && !picturesOff;
        return new(on, MayTurnOff: on);
    }

    /// <summary>Why a switch is greyed: an admin's off for every Chrome, else where it turns on again; none for one that turns off.</summary>
    public static string? GreyedReason(Switch s, bool picturesOff, PictureLines l) =>
        s.MayTurnOff ? null : picturesOff ? l.AdminOff : l.OnFromPhone;

    /// <summary>Whether "Turn off for every Chrome" is drawn: for an admin alone, while pictures aren't off already. Back on is the phone's.</summary>
    public static bool OffersOffAll(IReadOnlyList<string>? capabilities, bool picturesOff) =>
        !picturesOff && capabilities is not null && capabilities.Contains(Admin);

    /// <summary>Whether the section is drawn: a Chrome is paired, and its words are pinned.</summary>
    public static bool DrawsSection(IReadOnlyList<PairedChrome> chromes, PictureLines? lines) => chromes.Count > 0 && lines is not null;

    /// <summary>Whether planque's answer to an off says some kept pictures are still being deleted.</summary>
    public static bool Deleting(JsonElement a) => a.ValueKind == JsonValueKind.Object && Lenient.Bool(a, "deleting");
}
