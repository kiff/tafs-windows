using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Tafs.Core.Account;

/// <summary>
/// The account's buying profile, as tafs cloud keeps it (<c>runtime/src/cloud/buying.ts</c>, docs/buying.md): who a taf's
/// orders are in the name of, the email shops write to, where orders are delivered (1 to 5 addresses), what invoices say,
/// and where the shop's documents go. Only whoever manages billing reads or changes it (<c>billing.manage</c>). It gives
/// no taf anything: each buying taf's Card is drafted from it and signed.
/// </summary>
public sealed record BuyingAddress(string Line1, string PostalCode, string City, string Country, string? Name = null, string? Line2 = null, string? Region = null)
{
    public JsonObject Json()
    {
        var o = new JsonObject();
        if (Name is not null) o["name"] = Name;
        o["line1"] = Line1;
        if (Line2 is not null) o["line2"] = Line2;
        o["postal_code"] = PostalCode;
        o["city"] = City;
        if (Region is not null) o["region"] = Region;
        o["country"] = Country;
        return o;
    }

    internal static BuyingAddress? Of(JsonElement a)
    {
        if (a.ValueKind != JsonValueKind.Object) return null;
        string? S(string k) => a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        return S("line1") is { } l1 && S("postal_code") is { } pc && S("city") is { } c && S("country") is { } cc
            ? new BuyingAddress(l1, pc, c, cc, S("name"), S("line2"), S("region")) : null;
    }
}

/// <summary>Where the shop's documents go: the taf's own Files, a drive folder, an accounting app, or another taf.</summary>
public sealed record DocumentsPlace(string Kind, string? Connection = null, string? Folder = null, string? Taf = null)
{
    /// <summary>The kinds the form offers, in its order.</summary>
    public static readonly IReadOnlyList<string> Kinds = ["files", "drive", "accounting", "taf"];

    public JsonObject Json()
    {
        var o = new JsonObject { ["kind"] = Kind };
        if (Connection is not null) o["connection"] = Connection;
        if (Folder is not null) o["folder"] = Folder;
        if (Taf is not null) o["taf"] = Taf;
        return o;
    }
}

public sealed record BuyingInvoice(string Name, BuyingAddress Address, string? VatNumber = null);

public sealed record BuyingProfile(string BuyerName, string BuyerEmail, string? BuyerPhone, IReadOnlyList<BuyingAddress> DeliverTo,
    BuyingInvoice? Invoice, DocumentsPlace DocumentsTo)
{
    public const string Path = "/v1/me/buying";
    public const int DeliverToMax = 5;
    const int NameMax = 200;
    const int EmailMax = 254;
    const int AddressFieldMax = 200;

    /// <summary>The profile as tafs cloud takes it, field for field, optional ones only when given.</summary>
    public JsonObject Json()
    {
        var buyer = new JsonObject { ["name"] = BuyerName, ["email"] = BuyerEmail };
        if (BuyerPhone is not null) buyer["phone"] = BuyerPhone;
        var to = new JsonArray();
        foreach (var a in DeliverTo) to.Add(a.Json());
        var o = new JsonObject { ["buyer"] = buyer, ["deliver_to"] = to };
        if (Invoice is { } i)
        {
            var inv = new JsonObject { ["name"] = i.Name, ["address"] = i.Address.Json() };
            if (i.VatNumber is not null) inv["vat_number"] = i.VatNumber;
            o["invoice"] = inv;
        }
        o["documents_to"] = DocumentsTo.Json();
        return o;
    }

    /// <summary><c>PUT /v1/me/buying {profile, version}</c>: the change, drafted on the version it was read at.</summary>
    public byte[] Body(long version) =>
        JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["profile"] = Json(), ["version"] = version });

    /// <summary>
    /// A kept profile, only when this app reads the whole of it: sent back unchanged it's the same, field for field, and the form
    /// has its documents place. A Save sends the whole profile, so one read in part (an address with a field missing, a place or a
    /// field from a newer tafs) would erase what wasn't read. None for such a one, and the form isn't drawn over it.
    /// </summary>
    public static BuyingProfile? Whole(JsonElement p) =>
        Of(p) is { } read && DocumentsPlace.Kinds.Contains(read.DocumentsTo.Kind) && JsonNode.DeepEquals(JsonObject.Create(p), read.Json()) ? read : null;

    /// <summary>A profile's fields as far as they read; <see cref="Whole"/> says whether that was all of it.</summary>
    static BuyingProfile? Of(JsonElement p)
    {
        if (p.ValueKind != JsonValueKind.Object || !p.TryGetProperty("buyer", out var b) || b.ValueKind != JsonValueKind.Object) return null;
        string? S(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        if (S(b, "name") is not { } name || S(b, "email") is not { } email) return null;
        var to = new List<BuyingAddress>();
        if (p.TryGetProperty("deliver_to", out var d) && d.ValueKind == JsonValueKind.Array)
            foreach (var a in d.EnumerateArray()) if (BuyingAddress.Of(a) is { } address) to.Add(address);
        BuyingInvoice? invoice = null;
        if (p.TryGetProperty("invoice", out var i) && S(i, "name") is { } iname && i.TryGetProperty("address", out var ia) && BuyingAddress.Of(ia) is { } iaddress)
            invoice = new BuyingInvoice(iname, iaddress, S(i, "vat_number"));
        var docs = p.TryGetProperty("documents_to", out var dt) && S(dt, "kind") is { } kind
            ? new DocumentsPlace(kind, S(dt, "connection"), S(dt, "folder"), S(dt, "taf")) : new DocumentsPlace("files");
        return new BuyingProfile(name, email, S(b, "phone"), to, invoice, docs);
    }

    /// <summary>
    /// The profile a change asks for, checked whole as tafs cloud's <c>profileOf</c> checks it, in the same order, so the
    /// app says why before sending: the refusal's code (<c>buying.code_*</c>), or none when it would be kept.
    /// <paramref name="company"/>: the account is a company's. <paramref name="tafs"/>: the account's live tafs, for a taf named
    /// as the place; none leaves that to tafs cloud.
    /// </summary>
    public static string? Check(JsonElement body, bool company, IReadOnlySet<string>? tafs)
    {
        if (body.ValueKind != JsonValueKind.Object) return "not_a_profile";
        if (!Only(body, "buyer", "deliver_to", "invoice", "documents_to")) return "not_a_profile";
        if (!body.TryGetProperty("buyer", out var buyer) || buyer.ValueKind != JsonValueKind.Object || !Only(buyer, "name", "email", "phone")) return "not_a_profile";
        if (!Line(Get(buyer, "name"), NameMax)) return "buyer_name";
        if (!IsEmail(Get(buyer, "email"))) return "buyer_email";
        if (buyer.TryGetProperty("phone", out var phone) && !IsPhone(phone)) return "buyer_phone";

        if (!body.TryGetProperty("deliver_to", out var to) || to.ValueKind != JsonValueKind.Array || to.GetArrayLength() is 0 or > DeliverToMax) return "deliver_to";
        var seen = new HashSet<string>();
        foreach (var a in to.EnumerateArray())
        {
            if (!IsAddress(a)) return "deliver_to";
            if (!seen.Add(AddressKey(a))) return "deliver_to";
        }

        var vat = false;
        var asksNone = false;
        if (body.TryGetProperty("invoice", out var invoice))
        {
            if (invoice.ValueKind != JsonValueKind.Object || !Only(invoice, "name", "address", "vat_number")) return "invoice";
            if (!Line(Get(invoice, "name"), NameMax)) return "invoice";
            if (!invoice.TryGetProperty("address", out var ia) || !IsAddress(ia)) return "invoice";
            if (invoice.TryGetProperty("vat_number", out var v))
            {
                if (v.ValueKind != JsonValueKind.String || TaxIds.Of(v.GetString(), ia.GetProperty("country").GetString()!) is null) return "vat_number";
                vat = true;
            }
            asksNone = TaxIds.AsksNone(ia.GetProperty("country").GetString()!);
        }
        else if (company) return "invoice_needed";
        // A country with no business tax id to ask for (contracts/tax-ids.json, `name: null`) asks a company for none.
        if (company && !vat && !asksNone) return "vat_number";

        if (!body.TryGetProperty("documents_to", out var d) || d.ValueKind != JsonValueKind.Object
            || Get(d, "kind") is not { ValueKind: JsonValueKind.String } k) return "documents_to";
        string[]? want = k.GetString() switch
        {
            "files" => [],
            "drive" => ["connection", "folder"],
            "accounting" => ["connection"],
            "taf" => ["taf"],
            _ => null,
        };
        if (want is null) return "documents_to";
        foreach (var p in d.EnumerateObject()) if (p.Name != "kind" && !want.Contains(p.Name)) return "documents_to";
        if (!want.All(f => Line(Get(d, f), NameMax))) return "documents_to";
        if (k.GetString() == "files" && company) return "documents_files_only";
        if (k.GetString() == "taf" && tafs is not null && !tafs.Contains(d.GetProperty("taf").GetString()!)) return "documents_taf";
        return null;
    }

    /// <summary>The profile's own check, for the form before it's sent.</summary>
    public string? Check(bool company, IReadOnlySet<string>? tafs) =>
        Check(JsonSerializer.SerializeToElement(Json()), company, tafs);

    static JsonElement? Get(JsonElement o, string k) => o.TryGetProperty(k, out var v) ? v : null;

    static bool Only(JsonElement o, params string[] keys)
    {
        foreach (var p in o.EnumerateObject()) if (!keys.Contains(p.Name)) return false;
        return true;
    }

    /// <summary>One plain line: not blank, at most <paramref name="max"/> characters (code points), no hidden character.</summary>
    static bool Line(JsonElement? v, int max) =>
        v is { ValueKind: JsonValueKind.String } s && s.GetString()! is var x && x.Trim().Length > 0 && CodePoints(x) <= max && !HasHidden(x);

    static readonly string[] AddressRequired = ["line1", "postal_code", "city", "country"];
    static readonly string[] AddressOptional = ["name", "line2", "region"];

    /// <summary>An address as tafs cloud's <c>addressOf</c> takes it: line1, postal_code, city and a two-letter country; name, line2 and region if given.</summary>
    static bool IsAddress(JsonElement a)
    {
        if (a.ValueKind != JsonValueKind.Object) return false;
        foreach (var p in a.EnumerateObject()) if (!AddressRequired.Contains(p.Name) && !AddressOptional.Contains(p.Name)) return false;
        if (!AddressRequired.All(k => Line(Get(a, k), AddressFieldMax))) return false;
        if (!Regex.IsMatch(a.GetProperty("country").GetString()!, @"\A[A-Z]{2}\z")) return false;
        return AddressOptional.All(k => Get(a, k) is not { } v || Line(v, AddressFieldMax));
    }

    /// <summary>The same address twice: the same fields, whatever their order.</summary>
    static string AddressKey(JsonElement a) =>
        string.Join("\u0000", a.EnumerateObject().Select(p => p.Name + "=" + p.Value.GetString()).Order(StringComparer.Ordinal));

    /// <summary>One address, the same mailbox shape any mail system takes: one @, a dot in the domain, no spaces.</summary>
    public static bool IsEmail(JsonElement? v) =>
        v is { ValueKind: JsonValueKind.String } s && s.GetString()! is var x && x.Length <= EmailMax && !HasHidden(x)
        && Regex.IsMatch(x, @"\A[^\s@]+@[^\s@]+\.[^\s@]+\z");

    /// <summary>A phone number as shops and carriers take it: <c>+</c>, then 8 to 15 digits (E.164).</summary>
    public static bool IsPhone(JsonElement v) =>
        v.ValueKind == JsonValueKind.String && Regex.IsMatch(v.GetString()!, @"\A\+[1-9][0-9]{7,14}\z");

    static int CodePoints(string x)
    {
        var n = 0;
        for (var i = 0; i < x.Length; i += char.IsSurrogatePair(x, i) ? 2 : 1) n++;
        return n;
    }

    /// <summary>
    /// The code points no field may hold, inclusive, as tafs cloud's <c>HIDDEN</c> and the pinned
    /// <c>vectors/buying-profile.json</c> <c>hidden</c> list them: every control, format character and line or paragraph
    /// separator, but the joiners U+200C and U+200D, plus the characters that draw as nothing.
    /// </summary>
    public static readonly IReadOnlyList<(int From, int To)> Hidden =
    [
        (0x0000, 0x001F), (0x007F, 0x009F), (0x00AD, 0x00AD), (0x034F, 0x034F), (0x0600, 0x0605), (0x061C, 0x061C),
        (0x06DD, 0x06DD), (0x070F, 0x070F), (0x0890, 0x0891), (0x08E2, 0x08E2), (0x115F, 0x1160), (0x17B4, 0x17B5),
        (0x180B, 0x180F), (0x200B, 0x200B), (0x200E, 0x200F), (0x2028, 0x202E), (0x2060, 0x2064), (0x2066, 0x206F),
        (0x2800, 0x2800), (0x3164, 0x3164), (0xFE00, 0xFE0F), (0xFEFF, 0xFEFF), (0xFFA0, 0xFFA0), (0xFFF9, 0xFFFB),
        (0x110BD, 0x110BD), (0x110CD, 0x110CD), (0x13430, 0x1343F), (0x1BCA0, 0x1BCA3), (0x1D173, 0x1D17A), (0xE0000, 0xE007F),
    ];

    /// <summary>Whether text holds a hidden code point (<see cref="Hidden"/>), the form's <c>buying.code_hidden</c>.</summary>
    public static bool HasHidden(string x)
    {
        for (var i = 0; i < x.Length; i += char.IsSurrogatePair(x, i) ? 2 : 1)
        {
            var c = char.IsSurrogatePair(x, i) ? char.ConvertToUtf32(x, i) : x[i];
            foreach (var (from, to) in Hidden) if (c >= from && c <= to) return true;
        }
        return false;
    }
}

/// <summary>
/// <c>GET /v1/me/buying</c>'s answer, and the 409 <c>stale</c> answer's <c>buying</c>: the profile as kept (none until the
/// first change), the version a change is drafted on, and who changed it last and when. <see cref="NeedsNewer"/>: one is kept
/// that this app can't read whole (<see cref="BuyingProfile.Whole"/>), so it's neither shown as empty nor saved over.
/// </summary>
public sealed record KeptBuying(BuyingProfile? Profile, long Version, string? By, string? At, bool NeedsNewer = false)
{
    public static KeptBuying? Of(JsonElement answer)
    {
        if (answer.ValueKind != JsonValueKind.Object || !answer.TryGetProperty("buying", out var b) || b.ValueKind != JsonValueKind.Object
            || !b.TryGetProperty("version", out var v) || !v.TryGetInt64(out var version) || version < 0) return null;
        string? S(string k) => b.TryGetProperty(k, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null;
        var has = b.TryGetProperty("profile", out var p) && p.ValueKind != JsonValueKind.Null;
        var profile = has ? BuyingProfile.Whole(p) : null;
        return new KeptBuying(profile, version, S("by"), S("at"), NeedsNewer: has && profile is null);
    }

    /// <summary>A refused change's code from tafs cloud's 400 or 409 answer (<c>stale</c> on a 409), if it says one.</summary>
    public static string? Code(JsonElement answer) =>
        answer.ValueKind == JsonValueKind.Object && answer.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
}

/// <summary>
/// <c>GET /v1/me/buying/places</c>: what Settings → Buying offers to choose from, for whoever manages billing. Whether the
/// account is a company's; the tafs "another taf" may name, exactly the set the PUT takes; and the app connections a drive or
/// an accounting app may name, by grant id, each with the taf it was made for. <see cref="Connections"/> is none when tafs
/// cloud couldn't read them, never shown as an account with none. Names are drawn with any hidden code point dropped.
/// </summary>
public sealed record BuyingPlaces(bool Company, IReadOnlyList<(string Id, string Name)> Tafs, IReadOnlyList<(string Grant, string Name, string Taf)>? Connections)
{
    public const string Path = "/v1/me/buying/places";

    public static BuyingPlaces? Of(JsonElement answer)
    {
        if (answer.ValueKind != JsonValueKind.Object || !answer.TryGetProperty("places", out var p) || p.ValueKind != JsonValueKind.Object
            || !p.TryGetProperty("company", out var c) || c.ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            || !p.TryGetProperty("tafs", out var t) || t.ValueKind != JsonValueKind.Array) return null;
        static string? S(JsonElement e, string k) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String && v.GetString()!.Length > 0 ? v.GetString() : null;
        var tafs = new List<(string, string)>();
        foreach (var x in t.EnumerateArray())
            if (S(x, "id") is { } id && !tafs.Any(y => y.Item1 == id)) tafs.Add((id, Shown(S(x, "name") ?? id)));
        List<(string, string, string)>? connections = null;
        if (p.TryGetProperty("connections", out var cs) && cs.ValueKind == JsonValueKind.Array)
        {
            connections = [];
            foreach (var x in cs.EnumerateArray())
                if (S(x, "grant") is { } grant && S(x, "name") is { } name && S(x, "taf") is { } taf && !connections.Any(y => y.Item1 == grant))
                    connections.Add((grant, Shown(name), taf));
        }
        return new BuyingPlaces(c.GetBoolean(), tafs, connections);
    }

    /// <summary>A name as drawn: each hidden code point (<see cref="BuyingProfile.Hidden"/>) dropped, so none draws reversed or blank.</summary>
    public static string Shown(string name)
    {
        var b = new System.Text.StringBuilder(name.Length);
        for (var i = 0; i < name.Length; i += char.IsSurrogatePair(name, i) ? 2 : 1)
        {
            var piece = char.IsSurrogatePair(name, i) ? name.Substring(i, 2) : name[i].ToString();
            if (!BuyingProfile.HasHidden(piece)) b.Append(piece);
        }
        var shown = b.ToString().Trim();
        return shown.Length > 0 ? shown : name.Length > 0 ? "?" : "";
    }

    /// <summary>
    /// The grant a <paramref name="kind"/> place (drive or accounting) sends: the one chosen from the list; with the list
    /// unread (tafs cloud couldn't read the connections), the kept place's, but only for the kind it was kept as, so a change
    /// elsewhere in the form still saves rather than sending none, and an accounting app's grant never goes as a drive's. A
    /// list that was read is the whole choice: a kept grant no longer on it isn't sent.
    /// </summary>
    public string GrantToSend(string kind, string? chosen, DocumentsPlace? kept) =>
        chosen is { Length: > 0 } ? chosen
        : Connections is null && kept is { } k && k.Kind == kind ? k.Connection ?? ""
        : "";

    /// <summary>The ids the PUT takes for <c>documents_to: {kind: "taf"}</c>, for the form's own check.</summary>
    public IReadOnlySet<string> TafIds => Tafs.Select(t => t.Id).ToHashSet();
}
