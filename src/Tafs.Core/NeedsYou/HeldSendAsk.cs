using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.NeedsYou;

/// <summary>
/// One field of a held send as its view shows it: its name and value, or, for a secret, only its length and last 4
/// characters. A masked value is never kept, even if one were sent.
/// </summary>
public sealed record HeldField(string Name, string? Value, bool Masked, int Length, string? Last4);

/// <summary>
/// A held send's view, planque's answer to Open: the one-time page, and what Send it would send, exactly: the method, the
/// origin and host it goes to, the path, the fields and the query. <see cref="Digest"/> is what Send it signs.
/// </summary>
public sealed record HeldSendView(Uri View, string Digest, string Method, string Origin, string To, string Path,
    IReadOnlyList<HeldField> Fields, IReadOnlyList<HeldField> Query);

/// <summary>
/// A held send's asks to planque, each signed by this device (planque's server.go): Open,
/// <c>POST /v1/accounts/{tenant}/grants/{grant}/hands/{hand}/view</c> with <c>{}</c>, inside KIFF's approval window; and Not
/// now, or OK on a notice, <c>…/decline</c> with <c>{}</c>, by the device key alone (<see cref="SignDeclineAsync"/>). There is no Send it here: it's on planque's own view, so this PC never asks planque to
/// send a held request.
/// </summary>
public static class HeldSendAsk
{
    /// <summary>The longest digest planque takes.</summary>
    public const int MaxDigest = 128;

    static readonly Regex Host = new("^[a-z0-9-]+(\\.[a-z0-9-]+)+$", RegexOptions.CultureInvariant);

    static string HandPath(string tenant, string grant, string hand) =>
        PlanqueProof.GrantsPath(tenant) + "/" + CloudRead.PathPart(grant) + "/hands/" + CloudRead.PathPart(hand);

    public static string ViewPath(string tenant, string grant, string hand) => HandPath(tenant, grant, hand) + "/view";

    public static string DeclinePath(string tenant, string grant, string hand) => HandPath(tenant, grant, hand) + "/decline";

    /// <summary>
    /// Not now's (and a notice's OK's) <c>Planque-Device-Signature</c>: this device's key alone, over exactly planque's decline
    /// for this hand with <c>{}</c>. planque takes a decline as a sign-in's cancel (it only ends the hand), so it needs no
    /// approval window: Windows Hello isn't asked, and a PC with no passkey can still say Not now. None with no account or no
    /// device, as <see cref="PlanqueProof.SignAsync"/>.
    /// </summary>
    public static Task<string?> SignDeclineAsync(string? tenant, string? device, Func<Task<string?>> loadDevice, IKiffSigner key,
        Func<string> signedAt, string grant, string hand, CancellationToken cancel = default) =>
        PlanqueProof.SignAsync(tenant, device, loadDevice, key, signedAt, "POST",
            tenant is null ? "" : DeclinePath(tenant, grant, hand), Empty, cancel);

    /// <summary>Open's and Not now's body, exactly: what the device signs.</summary>
    public static byte[] Empty => "{}"u8.ToArray();

    /// <summary>
    /// planque's answer to Open.
    /// <list type="bullet">
    /// <item>A view off planque's views is planque down, never opened (<see cref="SiteSignIn.Opens"/>).</item>
    /// <item>An answer that isn't a held send's view (no <c>kind: send</c>, no digest planque takes, no method, origin or
    /// host) is the app's own error, never drawn as one.</item>
    /// <item>410: it no longer waits; gone, in planque's words when it sends them.</item>
    /// <item>Any other refusal: planque's words when it sends them, else the plain line.</item>
    /// </list>
    /// </summary>
    public static (HeldSendView? View, bool Gone, string? Why) ReadView(WordBook w, int status, string body)
    {
        var json = Parse(body);
        if (status == 410) return (null, true, Words(json));
        if (status is < 200 or > 299) return (null, false, Words(json) ?? SiteSignIn.Plain(w, status));
        if (json is not { } j || Lenient.Text(j, "view") is not { } address) return (null, false, w.Get("error.ours"));
        if (!Uri.TryCreate(address, UriKind.Absolute, out var view) || !SiteSignIn.Opens(view)) return (null, false, w.Get("error.down"));
        if (Lenient.Text(j, "kind") != "send" || Lenient.Text(j, "digest") is not { Length: > 0 and <= MaxDigest } digest
            || Lenient.Text(j, "method") is not { Length: > 0 } method || Lenient.Text(j, "origin") is not { Length: > 0 } origin
            || Lenient.Text(j, "to") is not { Length: <= 253 } to || !Host.IsMatch(to))
            return (null, false, w.Get("error.ours"));
        return (new HeldSendView(view, digest, method, origin, to, Lenient.Text(j, "path") ?? "", Fields(j, "fields"), Fields(j, "query")), false, null);
    }

    static JsonElement? Parse(string body)
    {
        try { return JsonDocument.Parse(body).RootElement.Clone(); }
        catch (JsonException) { return null; }
    }

    static string? Words(JsonElement? json) => json is { ValueKind: JsonValueKind.Object } j ? BrowserWays.Shown(Lenient.Text(j, "words")) : null;

    static IReadOnlyList<HeldField> Fields(JsonElement j, string name)
    {
        if (Lenient.Field(j, name) is not { ValueKind: JsonValueKind.Array } list) return [];
        var fields = new List<HeldField>();
        foreach (var f in list.EnumerateArray())
        {
            if (f.ValueKind != JsonValueKind.Object || Lenient.Text(f, "name") is not { Length: > 0 } n) continue;
            var masked = f.TryGetProperty("masked", out var m) && m.ValueKind == JsonValueKind.True;
            fields.Add(masked
                ? new HeldField(n, null, true, Lenient.Int(f, "length") ?? 0, Lenient.Text(f, "last4"))
                : new HeldField(n, Lenient.Text(f, "value") ?? "", false, 0, null));
        }
        return fields;
    }
}
