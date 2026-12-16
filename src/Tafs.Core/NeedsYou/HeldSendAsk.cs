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
/// How Send it ended: sent, as planque says (<c>sent: true</c>); not sent, as planque says (<c>sent: false</c>), final;
/// not yet (nothing went and the send still waits, so it can be sent again from its view); gone (it no longer waits); or
/// unknown (no answer that says either), which the next read of Home settles.
/// </summary>
public enum HeldSendEnd { Sent, NotSent, NotYet, Gone, Unknown }

/// <summary>Send it's answer: how it ended, and planque's words for it, else the plain line.</summary>
public sealed record HeldSendAnswer(HeldSendEnd End, string? Title, string? Words)
{
    /// <summary>
    /// Whether the row stays in Needs you: it does while the send still waits (not yet) or may still wait (unknown, until
    /// the next read of Home says), and leaves once planque says it went, didn't, or no longer waits.
    /// </summary>
    public bool Stays => End is HeldSendEnd.NotYet or HeldSendEnd.Unknown;

    /// <summary>
    /// Whether Send it can be pressed again on the row: only on not yet, where planque said nothing went. On unknown it may
    /// have gone, so it waits for the next read of Home rather than ask twice.
    /// </summary>
    public bool CanSendAgain => End == HeldSendEnd.NotYet;
}

/// <summary>
/// A held send's asks to planque, each signed by this device (planque's server.go): Open,
/// <c>POST /v1/accounts/{tenant}/grants/{grant}/hands/{hand}/view</c> with <c>{}</c>; Send it, <c>…/send</c> with the
/// digest its view showed (<c>{digest, nonce}</c>); and Not now, or OK on a notice, <c>…/decline</c> with <c>{}</c>.
/// </summary>
public static class HeldSendAsk
{
    /// <summary>The longest digest planque takes.</summary>
    public const int MaxDigest = 128;

    static readonly Regex Host = new("^[a-z0-9-]+(\\.[a-z0-9-]+)+$", RegexOptions.CultureInvariant);

    static string HandPath(string tenant, string grant, string hand) =>
        PlanqueProof.GrantsPath(tenant) + "/" + CloudRead.PathPart(grant) + "/hands/" + CloudRead.PathPart(hand);

    public static string ViewPath(string tenant, string grant, string hand) => HandPath(tenant, grant, hand) + "/view";

    public static string SendPath(string tenant, string grant, string hand) => HandPath(tenant, grant, hand) + "/send";

    public static string DeclinePath(string tenant, string grant, string hand) => HandPath(tenant, grant, hand) + "/decline";

    /// <summary>Open's and Not now's body, exactly: what the device signs.</summary>
    public static byte[] Empty => "{}"u8.ToArray();

    /// <summary>Send it's body, exactly: the digest the view showed, and a nonce so the signed request is never the same twice.</summary>
    public static byte[] SendBody(string digest, string nonce) =>
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new Dictionary<string, string> { ["digest"] = digest, ["nonce"] = nonce }));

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

    /// <summary>
    /// planque's answer to Send it. Only <c>sent: true</c> is sent. A 409 with <c>sent: false</c> is not sent, final, in
    /// planque's words when it sends them; any other 409 (<c>{error}</c> alone: the page couldn't be checked, or the send
    /// wasn't viewed) is not yet: nothing went, the send still waits and its row stays, with the plain line, as planque's
    /// <c>error</c> is for the log. 410 is gone; anything else (no answer, planque down, an answer that says neither) is unknown: it may have gone, and the
    /// next read of Home says which.
    /// </summary>
    public static HeldSendAnswer ReadSend(WordBook w, int status, string body)
    {
        var json = Parse(body);
        string? Title() => json is { } j ? BrowserWays.Shown(Lenient.Text(j, "title")) : null;
        return status switch
        {
            >= 200 and <= 299 when json is { } j && j.ValueKind == JsonValueKind.Object && j.TryGetProperty("sent", out var s) && s.ValueKind == JsonValueKind.True
                => new(HeldSendEnd.Sent, Title(), Words(json)),
            409 when json is { ValueKind: JsonValueKind.Object } j && j.TryGetProperty("sent", out var s) && s.ValueKind == JsonValueKind.False
                => new(HeldSendEnd.NotSent, Title(), Words(json) ?? SiteSignIn.Plain(w, status)),
            409 => new(HeldSendEnd.NotYet, null, w.Get("error.down")),
            410 => new(HeldSendEnd.Gone, Title(), Words(json)),
            >= 200 and <= 299 => new(HeldSendEnd.Unknown, null, w.Get("error.ours")),
            _ => new(HeldSendEnd.Unknown, null, Words(json) ?? SiteSignIn.Plain(w, status)),
        };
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
