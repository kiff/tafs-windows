using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Tafs.Core.SignIn;
using Tafs.Core.Taf;

namespace Tafs.Core.Kiff;

/// <summary>The service an ask's request goes to, and so the host its url names.</summary>
public enum AskService { Kiff, Tafs, Gateway, Planque }

/// <summary>
/// Where an ask is. <see cref="Ended"/>: a device was removed. <see cref="Cancelled"/>: this PC's Cancel.
/// <see cref="Stale"/>: a Coach connection's ask its phone ended because the grant changed after this PC showed it (no miss).
/// <see cref="NotKnown"/>: a word this app doesn't know, never shown as done. The last three are of an ask the phone signed
/// (<see cref="Asks.CameTo"/>): its act is being done, was refused, or nobody can say whether it was done.
/// </summary>
public enum AskStatus { Open, Done, Declined, Expired, Ended, Cancelled, Stale, NotKnown, Acting, NotDone, Unclear }

/// <summary>Why KIFF didn't take an ask.</summary>
public enum AskRefused
{
    /// <summary><c>409 ask_open</c>: one ask is already waiting on the phone.</summary>
    AskOpen,
    /// <summary><c>403 asks_paused</c>: three asks declined, expired or cancelled within an hour; the phone lifts it.</summary>
    Paused,
    /// <summary><c>403 view_only</c>: KIFF reads this PC as view now (its phone removed).</summary>
    ViewOnly,
    /// <summary><c>400 not_askable</c>: not an act a phone is asked for.</summary>
    NotAskable,
    /// <summary><c>403 no_phone_to_ask</c>: no phone paired this PC (another computer did, or its phone is gone).</summary>
    NoPhone,
    /// <summary>
    /// <c>403 no_phone_to_ask</c> that names a phone (<c>phone_name</c>): the person's own is there, and is signed out of tafs, by
    /// somebody or by its time. Signing in there again is what helps, whatever word stands beside it for apps that don't read the name.
    /// </summary>
    PhoneSignedOut,
    /// <summary>
    /// <c>429 asks_stale</c>: five of this PC's asks went stale within the hour (what it asked about kept changing). It can ask
    /// again an hour after the first of them.
    /// </summary>
    StaleCapped,
    /// <summary>
    /// <c>429 asks_wait</c>: this PC is one no phone paired, and its person's phone said no, or nothing, a moment ago. It may ask again
    /// at <see cref="Asks.RetryAtOf"/>, which KIFF says.
    /// </summary>
    TooSoon,
    /// <summary><c>503 ask_unavailable</c>: try again.</summary>
    Unavailable,
    /// <summary>Anything else.</summary>
    Other,
}

/// <summary>
/// Asks (KIFF's asks, "Add this PC" with a phone): a PC whose key isn't in a TPM, added with a phone that still stands (KIFF's
/// <c>phone</c>), approves nothing itself. Instead it asks that phone to sign one act: it sends KIFF the act's exact request,
/// <c>{method, url, body}</c>, and the phone shows it, signs it, or declines. The phone's signature is what grants; the ask grants
/// nothing, so this PC's device key signs it with nothing asked of the person.
/// <para>
/// Which acts a phone is asked for is KIFF's to say, and it says how the act goes on where it takes none (<see cref="GoOn"/>): this
/// PC keeps no list of them, and each screen names the service its own act goes to. What's held here is the ask's own form: a plain
/// path, whose ids a phone can read, a held call approved once with no body, and a batch or a grant's approve in the one form KIFF
/// and the phone read alike.
/// </para>
/// </summary>
public static class Asks
{
    /// <summary>Where an ask goes: KIFF's API.</summary>
    public const string Path = "/v1/me/asks";

    /// <summary>The most an ask's body may hold (KIFF's <c>asks.MaxBody</c>).</summary>
    public const int MaxBody = 64 * 1024;

    /// <summary>The most a whole ask may be, its body escaped in it (KIFF reads <c>asks.MaxBody</c> + 4 KB).</summary>
    public const int MaxAsk = MaxBody + 4 * 1024;

    /// <summary>
    /// Whether this is the act asked with no body, zero bytes: approving a held call once. The phone reads the held call itself and
    /// signs its own <c>kiff.answer.v1</c> over KIFF's record, so the ask names the hold and never carries its words or this PC's.
    /// KIFF refuses one with any body, <c>{}</c>, <c>null</c> and white space included.
    /// </summary>
    public static bool AskedWithNoBody(string method, string path) =>
        method == "POST" && Matches("/v1/me/card-exceptions/{id}/approve-once", path);

    /// <summary>The host an ask's url names for a service: KIFF's API, tafs cloud, or KIFF's gateway.</summary>
    public static Uri Origin(AskService service) => service switch
    {
        AskService.Kiff => DeviceSignIn.Api,
        AskService.Gateway => Tafs.Core.Coach.CoachStart.Gateway,
        AskService.Planque => PlanqueProof.Api,
        _ => KeptSessions.TafsCloud,
    };

    /// <summary>
    /// KIFF's <c>asks.BatchAskable</c>: a batch asked of the phone is one JSON object whose every connection is the account's
    /// control server's (<c>control: true</c>), with no key named twice anywhere, so the phone, KIFF and the gateway all read the
    /// same connections. Any other batch KIFF refuses as not askable.
    /// </summary>
    public static bool BatchAskable(byte[] body)
    {
        if (!NoRepeatedKeys(body)) return false;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("connections", out var conns) ||
                conns.ValueKind != JsonValueKind.Array || conns.GetArrayLength() == 0)
                return false;
            return conns.EnumerateArray().All(c => c.ValueKind == JsonValueKind.Object && c.TryGetProperty("control", out var on) &&
                on.ValueKind == JsonValueKind.True);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Whether <paramref name="body"/> is exactly one JSON value in which no object names a key twice.</summary>
    static bool NoRepeatedKeys(byte[] body)
    {
        var reader = new Utf8JsonReader(body, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Disallow });
        var keys = new Stack<HashSet<string>>();
        try
        {
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject: keys.Push([]); break;
                    case JsonTokenType.EndObject: keys.Pop(); break;
                    case JsonTokenType.PropertyName:
                        if (!keys.Peek().Add(reader.GetString()!)) return false;
                        break;
                }
            }
            return reader.BytesConsumed == body.Length && body.Length > 0;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Whether <paramref name="method"/> and <paramref name="path"/> are planque's approve of a grant, asked only as <see cref="GrantApproveAskable"/>.</summary>
    public static bool IsGrantApprove(string method, string path) =>
        method == "POST" && Matches("/v1/accounts/{tenant}/grants/{id}/approve", path);

    /// <summary>
    /// KIFF's <c>asks.GrantApproveAskable</c>: a grant's approve asked of the phone names one of <paramref name="tenant"/>'s grants by
    /// planque's id shape (<c>grt_</c> and 16 base64url characters), and its body is the approve this PC showed and nothing else,
    /// <c>{digest, kiff_profile?: {profile_sha256}}</c>, in its JCS bytes (<see cref="GrantApproveBody"/>): lowercase hex SHA-256
    /// values, keys sorted, no white space. Hashes only, so this PC can't show the phone words of its own. Any other form of the same values KIFF refuses as not askable, since the phone rebuilds these bytes and signs only
    /// when they're the same.
    /// </summary>
    public static bool GrantApproveAskable(string path, string tenant, byte[] body)
    {
        var parts = path.Split('/');
        if (parts.Length != 7 || tenant.Length == 0 || parts[3] != tenant || !IsGrantId(parts[5]) || !IsGrantApprove("POST", path) ||
            !NoRepeatedKeys(body))
            return false;
        try
        {
            using var doc = JsonDocument.Parse(body);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object || r.EnumerateObject().Any(p => p.Name is not ("digest" or "kiff_profile")) ||
                !r.TryGetProperty("digest", out var d) || d.ValueKind != JsonValueKind.String)
                return false;
            string? profile = null;
            if (r.TryGetProperty("kiff_profile", out var p))
            {
                if (p.ValueKind != JsonValueKind.Object || p.EnumerateObject().Any(f => f.Name != "profile_sha256") ||
                    !p.TryGetProperty("profile_sha256", out var ps) || ps.ValueKind != JsonValueKind.String)
                    return false;
                profile = ps.GetString()!;
            }
            return GrantApproveBody(d.GetString()!, profile) is { } canonical && canonical.AsSpan().SequenceEqual(body);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// The approve this PC asks the phone for, in its JCS bytes: <c>{"digest":…}</c>, with
    /// <c>"kiff_profile":{"profile_sha256":…}</c> for a grant that carries a profile, no white space. A profile's words are in the
    /// phone's own language, so their hash is the phone's to add when it signs: this PC never sends one. None when a hash isn't 64
    /// lowercase hex. Its values are hex, so nothing in it is escaped.
    /// </summary>
    public static byte[]? GrantApproveBody(string digest, string? profileSha256)
    {
        if (!HexSha256(digest) || profileSha256 is { } p && !HexSha256(p))
            return null;
        var text = "{\"digest\":\"" + digest + "\"";
        if (profileSha256 is { } q)
            text += ",\"kiff_profile\":{\"profile_sha256\":\"" + q + "\"}";
        return System.Text.Encoding.UTF8.GetBytes(text + "}");
    }

    /// <summary>planque's grant id: <c>grt_</c> and 16 base64url characters.</summary>
    public static bool IsGrantId(string id) =>
        id.Length == 20 && id.StartsWith("grt_", StringComparison.Ordinal) && id[4..].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    static bool HexSha256(string s) => s.Length == 64 && s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    /// <summary>The askable route whose body is a batch of connections (<see cref="BatchAskable"/>).</summary>
    public static bool IsBatch(string method, string path) => method == "POST" && path == "/v1/connections/batch";

    /// <summary>
    /// Whether this session may ask a phone: any with a tenant to sign the ask for, whatever its mode, paired or signed in through
    /// the browser, since either gave KIFF this PC's device key. Who is asked is KIFF's: the phone that paired this PC, or for one
    /// nobody paired its person's own phone, which says so and offers "This wasn't me"; with none, <c>403 no_phone_to_ask</c>.
    /// </summary>
    public static bool MayAsk(KeptSession? kept) => kept is { Tenant.Length: > 0 };

    /// <summary>
    /// A path as KIFF takes one in an ask: under <c>/v1/</c>, each part an id or a word a phone can read (<see cref="IsId"/>), so with
    /// no escape, query, fragment, empty, <c>.</c> or <c>..</c> part, nothing a server would read as another path.
    /// </summary>
    internal static bool Plain(string path) =>
        path.StartsWith("/v1/", StringComparison.Ordinal) && path.Split('/').Skip(1).All(s => IsId(s) && s != "." && s != "..");

    /// <summary>Whether <paramref name="pattern"/> matches <paramref name="path"/> part by part, <c>{name}</c> standing for one id.</summary>
    internal static bool Matches(string pattern, string path)
    {
        var (p, q) = (pattern.Split('/'), path.Split('/'));
        return p.Length == q.Length && p.Zip(q).All(pair =>
            pair.First.StartsWith('{') && pair.First.EndsWith('}') ? IsId(pair.Second) : pair.First == pair.Second);
    }

    /// <summary>An id as the phone reads one: 1 to 128 URL-safe characters (letters, digits, <c>.</c>, <c>_</c>, <c>~</c>, <c>-</c>).</summary>
    public static bool IsId(string s) => s.Length is > 0 and <= 128 && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '~' or '-');

    static readonly System.Text.RegularExpressions.Regex Rfc3339 = new(
        @"\A([0-9]{4})-([0-9]{2})-([0-9]{2})[Tt ]([0-9]{2}):([0-9]{2}):([0-9]{2})(\.[0-9]+)?(?:[Zz]|[+-]([0-9]{2}):([0-9]{2}))\z",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// A time as RFC 3339 writes one, as KIFF's <c>expires_at</c> is (Go's <c>time.Time</c>: any number of fraction digits, <c>Z</c>
    /// or an offset), and as the Linux core reads it: <c>T</c>, <c>t</c> or a space between date and time, a leap second, and a
    /// real date, in ASCII digits with nothing after it. A date alone, a time with no zone, or any other way of writing one isn't a time here.
    /// Every year from 0000 to 9999 is one, whatever the offset: the fields are read, not turned into a .NET time, which holds no
    /// year 0 and nothing past 9999 in UTC.
    /// </summary>
    public static bool IsTime(string s)
    {
        var m = Rfc3339.Match(s);
        if (!m.Success) return false;
        int N(int group) => m.Groups[group].Success ? int.Parse(m.Groups[group].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
        int year = N(1), month = N(2), day = N(3);
        if (month is < 1 or > 12 || day < 1) return false;
        var leap = year % 4 == 0 && (year % 100 != 0 || year % 400 == 0);
        int[] days = [31, leap ? 29 : 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];
        return day <= days[month - 1] && N(4) <= 23 && N(5) <= 59 && N(6) <= 60 && N(8) <= 23 && N(9) <= 59;
    }

    /// <summary>A status word as KIFF says it; any other word is <see cref="AskStatus.NotKnown"/>.</summary>
    public static AskStatus StatusOf(string? word) => word switch
    {
        "open" => AskStatus.Open,
        "done" => AskStatus.Done,
        "declined" => AskStatus.Declined,
        "expired" => AskStatus.Expired,
        "ended" => AskStatus.Ended,
        "cancelled" => AskStatus.Cancelled,
        "stale" => AskStatus.Stale,
        _ => AskStatus.NotKnown,
    };

    /// <summary>Whether the ask is over: done, declined, expired, ended, cancelled or stale. Open, or a word this app doesn't know, waits on until the ask's end.</summary>
    public static bool IsOver(this AskStatus status) => status is not (AskStatus.Open or AskStatus.NotKnown or AskStatus.Acting);

    /// <summary>
    /// What a <c>done</c> ask is by KIFF's word beside it, <c>came_to</c>: <c>done</c> alone says that the phone signed, and not that
    /// its act was done. With no word, from an act whose service doesn't say it yet, it's <see cref="AskStatus.Done"/> as before.
    /// One this app doesn't know is <see cref="AskStatus.Unclear"/>, and never said as done.
    /// </summary>
    public static AskStatus CameTo(AskStatus status, string? word) => status != AskStatus.Done ? status : word switch
    {
        null or "taken" => AskStatus.Done,
        "acting" => AskStatus.Acting,
        "refused" => AskStatus.NotDone,
        _ => AskStatus.Unclear,
    };

    /// <summary>Why KIFF didn't take an ask, by its status and its <c>error</c> word.</summary>
    public static AskRefused RefusedOf(int status, byte[] body)
    {
        string? word = null;
        var named = false;
        try
        {
            using var doc = JsonDocument.Parse(body);
            word = Lenient.Text(doc.RootElement, "error");
            named = Lenient.Text(doc.RootElement, "phone_name") is not null;
        }
        catch (JsonException)
        {
        }
        return (status, word) switch
        {
            (409, "ask_open") => AskRefused.AskOpen,
            (403, "asks_paused") => AskRefused.Paused,
            (403, "view_only") => AskRefused.ViewOnly,
            (403, "no_phone_to_ask") => named ? AskRefused.PhoneSignedOut : AskRefused.NoPhone,
            (400, "not_askable") => AskRefused.NotAskable,
            (429, "asks_stale") => AskRefused.StaleCapped,
            (429, "asks_wait") => AskRefused.TooSoon,
            (503, _) => AskRefused.Unavailable,
            _ => AskRefused.Other,
        };
    }

    /// <summary>When a PC asked too soon may ask again (<c>retry_at</c>); none for any other refusal, or a time this app can't read.</summary>
    public static DateTimeOffset? RetryAtOf(int status, byte[] body)
    {
        if (RefusedOf(status, body) != AskRefused.TooSoon) return null;
        using var doc = JsonDocument.Parse(body);
        return Lenient.Text(doc.RootElement, "retry_at") is { } at && IsTime(at) &&
            DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time : null;
    }

    /// <summary>
    /// The phone KIFF names in a pause, or as signed out (<c>phone_name</c>), drawn as an ask's (<see cref="Asked.PhoneName"/>);
    /// empty for any other refusal, or when KIFF named none.
    /// </summary>
    public static string RefusedPhoneOf(int status, byte[] body)
    {
        if (RefusedOf(status, body) is not (AskRefused.Paused or AskRefused.PhoneSignedOut)) return "";
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.TryGetProperty("phone_name", out var p) && p.ValueKind == JsonValueKind.String
                ? Asked.Phone(p.GetString())
                : "";
        }
        catch (JsonException)
        {
            return "";
        }
    }
}

/// <summary>An ask: <c>POST /v1/me/asks</c>'s body, exactly one act's request. Only <see cref="Of"/> makes one.</summary>
public sealed class Ask
{
    // The body as text, escaped only where JSON must be: KIFF reads it as JSON, and the whole ask stays within its limit.
    static readonly JsonWriterOptions Writing = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    readonly byte[] body;

    Ask(byte[] body) => this.body = body;

    /// <summary>What's sent: <c>{"method","url","body"}</c>. A copy, so the ask can't change once made.</summary>
    public byte[] Body => body.ToArray();

    /// <summary>
    /// The ask for one request of <paramref name="service"/>'s, as the act would send it if this PC approved: a plain path, a body of text no longer than
    /// <see cref="Asks.MaxBody"/>, and the whole ask no longer than <see cref="Asks.MaxAsk"/>. None for anything else.
    /// </summary>
    /// <param name="to">The phone its person picked for an ask that ran out, with that ask: the same request goes there. None: KIFF knows which phone.</param>
    public static Ask? Of(AskService service, string method, string path, byte[] requestBody, (Asked RanOut, OtherPhone Phone)? to = null)
    {
        // Only an ask that ran out, and only a phone that KIFF listed for it: a No, or one still open, goes nowhere else.
        if (to is { } pick && !(pick.RanOut.Status == AskStatus.Expired && pick.RanOut.Others.Contains(pick.Phone))) return null;
        if (!Asks.Plain(path) || requestBody.Length > Asks.MaxBody) return null;
        if (requestBody.Length > 0 && Asks.AskedWithNoBody(method, path)) return null;
        if (Asks.IsBatch(method, path) && !Asks.BatchAskable(requestBody)) return null;
        // A grant's approve names its tenant in the path: AskFlow holds it to the session's own (GrantApproveAskable).
        if (Asks.IsGrantApprove(method, path) && !Asks.GrantApproveAskable(path, path.Split('/')[3], requestBody)) return null;
        string text;
        try
        {
            text = new System.Text.UTF8Encoding(false, true).GetString(requestBody);
        }
        catch (ArgumentException)
        {
            return null;
        }
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, Writing))
        {
            w.WriteStartObject();
            w.WriteString("method", method);
            w.WriteString("url", new Uri(Asks.Origin(service), path).AbsoluteUri);
            w.WriteString("body", text);
            if (to is { } other)
            {
                w.WriteStartObject("other_phone");
                w.WriteString("ask", other.RanOut.Id);
                w.WriteString("phone", other.Phone.Id);
                w.WriteEndObject();
            }
            w.WriteEndObject();
        }
        var bytes = stream.ToArray();
        return bytes.Length <= Asks.MaxAsk ? new Ask(bytes) : null;
    }

    /// <summary>
    /// The ask signed by this PC's device key, with nothing asked of the person: the ask grants nothing until the phone signs. Only
    /// its bytes, only for <c>POST /v1/me/asks</c>. None without a tenant or a time.
    /// </summary>
    public async Task<SignedAsk?> SignAsync(string tenant, IKiffSigner key, string signedAt, CancellationToken cancel = default)
    {
        if (tenant.Length == 0 || signedAt.Length == 0) return null;
        var der = await key.SignDerAsync(KiffSigning.RequestV1(tenant, "POST", Asks.Path, body, signedAt), cancel);
        return new SignedAsk(Body, KiffSigning.SignatureHeaderV1(signedAt, der));
    }
}

/// <summary>The ask signed by the device key: its body, and <c>KIFF-Device-Signature</c>'s value over it.</summary>
public sealed record SignedAsk(byte[] Body, string Header);

/// <summary>
/// Another phone of this person's, which KIFF lists for an ask that ran out (<c>other_phones</c>): they may send the same request to it, by
/// their own tap alone. <paramref name="New"/>: added in the last days, which its row says, since its owner may not know of it.
/// </summary>
public sealed record OtherPhone(string Id, string Name, DateTimeOffset AddedAt, bool New)
{
    /// <summary>
    /// The list as KIFF gives it, in KIFF's order, each once and read by itself: one with no id, no name or no day isn't a phone that a person
    /// could tell from another, and isn't offered. KIFF says <c>new</c> of a new one
    /// alone, so one without it isn't; a word there that this PC can't read marks it, since its owner may not know of it.
    /// </summary>
    internal static IReadOnlyList<OtherPhone> ReadAll(JsonElement ask)
    {
        var all = new List<OtherPhone>();
        if (Lenient.Field(ask, "other_phones") is not { ValueKind: JsonValueKind.Array } list) return [];
        foreach (var p in list.EnumerateArray())
            if (p.ValueKind == JsonValueKind.Object && Lenient.Text(p, "id") is { } id && Asks.IsId(id) && Asked.Phone(Lenient.Text(p, "name")) is { Length: > 0 } name
                && Lenient.Text(p, "added_at") is { } added && Asks.IsTime(added)
                && DateTimeOffset.TryParse(added, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) && all.All(o => o.Id != id))
                all.Add(new(id, name, at, Lenient.Field(p, "new") is not (null or { ValueKind: JsonValueKind.False or JsonValueKind.Null })));
        return all.Count > 0 ? all : [];
    }
}

/// <summary>KIFF's answer about an ask: its <c>201</c> once taken, and <c>GET /v1/me/asks/{id}</c> after.</summary>
public sealed record Asked(string Id, AskStatus Status, string ExpiresAt, string PhoneName = "")
{
    /// <summary>The person's other phones, for an ask that ran out and no other: none is chosen for them, or marked as likely.</summary>
    public IReadOnlyList<OtherPhone> Others { get; init; } = [];

    /// <summary>Whether a phone took the alert (<c>told</c>): false is that no phone was told, and none that KIFF doesn't know, which says nothing.</summary>
    public bool? Told { get; init; }

    /// <summary>The most of the phone's name drawn, in code points (a device name's limit), then an ellipsis.</summary>
    public const int PhoneNameLimit = Tafs.Core.Pairing.PairingScreen.NameLimit;

    /// <summary>The ask's id, status and end, as KIFF said them. No id, no status or no end (a time) isn't KIFF's answer: KIFF always says when an ask ends, and a wait with no end would never stop.</summary>
    public static Asked? Read(byte[] body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return null;
            string? Text(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
            return Text("id") is { } id && Text("status") is { } status && Text("expires_at") is { } ends && Asks.IsTime(ends)
                ? new Asked(id, Asks.CameTo(Asks.StatusOf(status), Text("came_to")), ends, Phone(Text("phone_name")))
                    {
                        Others = Asks.StatusOf(status) == AskStatus.Expired ? OtherPhone.ReadAll(r) : [],
                        Told = Lenient.Field(r, "told") switch { { ValueKind: JsonValueKind.True } => true, { ValueKind: JsonValueKind.False } => false, _ => null },
                    }
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// KIFF's <c>phone_name</c>, words a phone chose, as drawn: each hidden code point dropped
    /// (<see cref="Tafs.Core.Account.BuyingPlaces.Shown"/>) and capped at <see cref="PhoneNameLimit"/>. None when KIFF sent none,
    /// and none when nothing is left once cleaned, so the card reads "A device" rather than the "?" that Shown puts there.
    /// </summary>
    internal static string Phone(string? name)
    {
        if (name is null) return "";
        var shown = Tafs.Core.Account.BuyingPlaces.Shown(name);
        if (shown == "?" && name.Trim() != "?") return "";
        var cut = 0;
        for (var n = 0; cut < shown.Length && n < PhoneNameLimit; n++) cut += char.IsSurrogatePair(shown, cut) ? 2 : 1;
        return cut < shown.Length ? shown[..cut] + "…" : shown;
    }

    /// <summary>The path to read this ask again, or none for an id that would name another route.</summary>
    public string? ReadPath => Id is "." or ".." || !Asks.IsId(Id) ? null : Asks.Path + "/" + Id;

    /// <summary>The path to cancel this ask (<c>POST /v1/me/asks/{id}/cancel</c>), or none for an id that would name another route.</summary>
    public string? CancelPath => ReadPath is { } path ? path + "/cancel" : null;
}

/// <summary>One answer from KIFF: its status and body. None from a call means it didn't get there.</summary>
public sealed record AskAnswer(int Status, byte[] Body);

/// <summary>The calls an ask makes, the app's HTTP: KIFF's API, with the session's token.</summary>
public interface IAskCalls
{
    /// <summary>The signed ask to <c>POST /v1/me/asks</c>, <c>KIFF-Device-Signature</c> beside it. None when it didn't get there.</summary>
    Task<AskAnswer?> SendAsync(SignedAsk signed, CancellationToken cancel);

    /// <summary><c>GET</c> at KIFF of this path (<see cref="Asked.ReadPath"/>). None when it didn't get there.</summary>
    Task<AskAnswer?> ReadAsync(string path, CancellationToken cancel);

    /// <summary>
    /// <c>POST</c> at KIFF of this path (<see cref="Asked.CancelPath"/>) with no body, <c>KIFF-Device-Signature</c> beside it.
    /// None when it didn't get there.
    /// </summary>
    Task<AskAnswer?> CancelAsync(string path, string header, CancellationToken cancel);
}

/// <summary>What sending an ask came to.</summary>
public enum SentKind
{
    /// <summary>KIFF took it: the phone has it, and this PC waits on it (<see cref="AskFlow.CheckAsync"/>).</summary>
    Asked,
    /// <summary>KIFF didn't take it (<see cref="Sent.Refused"/> says why).</summary>
    Refused,
    /// <summary>Nothing sent: this session may not ask (<see cref="Asks.MayAsk"/>), or the request isn't one that can be put in an ask.</summary>
    NotAsked,
    /// <summary>Nothing sent: the person said Not now on the page about the yes, before it was asked for.</summary>
    NotNow,
    /// <summary>KIFF's <c>401</c>: the session ended.</summary>
    SignedOut,
    /// <summary>It didn't get there, or KIFF's answer wasn't one.</summary>
    Failed,
}

/// <summary>What sending an ask came to, with KIFF's ask when it took it, and why when it didn't, with how it goes on from there.</summary>
public sealed record Sent(SentKind Kind, Asked? Asked = null, AskRefused? Refused = null, string RefusedPhone = "", GoOn GoOn = GoOn.Unsaid,
    DateTimeOffset? RetryAt = null);

/// <summary>What reading an ask again came to.</summary>
public enum CheckedKind
{
    /// <summary>Where the ask is now (<see cref="Checked.Asked"/>; <see cref="Asks.IsOver"/> says whether to stop waiting).</summary>
    Now,
    /// <summary>KIFF's <c>401</c>: the session ended.</summary>
    SignedOut,
    /// <summary>
    /// It didn't get there, KIFF refused the read, or its answer was for another ask or none: the wait goes on until the ask's end,
    /// and nothing is shown as done.
    /// </summary>
    Failed,
}

/// <summary>What reading an ask again came to, with the ask as KIFF says it now.</summary>
public sealed record Checked(CheckedKind Kind, Asked? Asked = null);

/// <summary>Sending an ask, and reading it again, over the app's <see cref="IAskCalls"/>.</summary>
public static class AskFlow
{
    /// <summary>
    /// Asks the phone for one act's request: the ask made from it (<see cref="Ask.Of"/>), signed by the device key with nothing asked
    /// of the person, and sent to KIFF. Nothing is sent for a session that may not ask, or a request that can't be put in an ask. KIFF's
    /// <c>201</c> must name an id this PC can read again, or it isn't an ask.
    /// </summary>
    /// <param name="to">The phone its person picked for an ask that ran out, with that ask (<see cref="Ask.Of"/>).</param>
    public static async Task<Sent> AskAsync(KeptSession? kept, AskService service, string method, string path, byte[] body, IKiffSigner key, string signedAt,
        IAskCalls calls, (Asked RanOut, OtherPhone Phone)? to = null, CancellationToken cancel = default)
    {
        if (!Asks.MayAsk(kept) || Asks.IsGrantApprove(method, path) && !Asks.GrantApproveAskable(path, kept!.Tenant, body) ||
            Ask.Of(service, method, path, body, to) is not { } ask ||
            await ask.SignAsync(kept!.Tenant, key, signedAt, cancel) is not { } signed)
            return new(SentKind.NotAsked);
        if (await calls.SendAsync(signed, cancel) is not { } answer) return new(SentKind.Failed);
        return answer.Status switch
        {
            401 => new(SentKind.SignedOut),
            >= 200 and <= 299 => Asked.Read(answer.Body) is { ReadPath: not null } asked ? new(SentKind.Asked, asked) : new(SentKind.Failed),
            _ => new(SentKind.Refused, Refused: Asks.RefusedOf(answer.Status, answer.Body),
                RefusedPhone: Asks.RefusedPhoneOf(answer.Status, answer.Body), GoOn: GoOns.Of(answer.Body),
                RetryAt: Asks.RetryAtOf(answer.Status, answer.Body)),
        };
    }

    /// <summary>
    /// This PC's Cancel (<c>POST /v1/me/asks/{id}/cancel</c>), signed by the device key with no body: KIFF ends the ask as
    /// <c>cancelled</c> and counts it as a miss. Refused (<c>409 ask_not_open</c>: it ended on the phone first), or answered about
    /// another ask, it's no cancel, and the PC reads the ask again for how it ended.
    /// </summary>
    public static async Task<Checked> CancelAsync(KeptSession? kept, Asked asked, IKiffSigner key, string signedAt, IAskCalls calls,
        CancellationToken cancel = default)
    {
        if (!Asks.MayAsk(kept) || asked.CancelPath is not { } path || signedAt.Length == 0) return new(CheckedKind.Failed);
        var der = await key.SignDerAsync(KiffSigning.RequestV1(kept!.Tenant, "POST", path, [], signedAt), cancel);
        if (await calls.CancelAsync(path, KiffSigning.SignatureHeaderV1(signedAt, der), cancel) is not { } answer) return new(CheckedKind.Failed);
        return answer.Status switch
        {
            401 => new(CheckedKind.SignedOut),
            >= 200 and <= 299 when Asked.Read(answer.Body) is { } now && now.Id == asked.Id => new(CheckedKind.Now, now),
            _ => new(CheckedKind.Failed),
        };
    }

    /// <summary>Reads <paramref name="asked"/> again at KIFF (<c>GET /v1/me/asks/{id}</c>). An answer about another ask is no answer.</summary>
    public static async Task<Checked> CheckAsync(Asked asked, IAskCalls calls, CancellationToken cancel = default)
    {
        if (asked.ReadPath is not { } path || await calls.ReadAsync(path, cancel) is not { } answer) return new(CheckedKind.Failed);
        return answer.Status switch
        {
            401 => new(CheckedKind.SignedOut),
            >= 200 and <= 299 when Asked.Read(answer.Body) is { } now && now.Id == asked.Id => new(CheckedKind.Now, now),
            _ => new(CheckedKind.Failed),
        };
    }
}
