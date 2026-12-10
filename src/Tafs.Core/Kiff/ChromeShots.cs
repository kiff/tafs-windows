using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Tafs.Core.Taf;

namespace Tafs.Core.Kiff;

/// <summary>One picture kept for an operation's Chrome step, as planque lists it: no bytes.</summary>
public sealed record ShotRef(string Step, DateTimeOffset? TakenAt);

/// <summary>
/// A step's picture, checked: the step, when it was taken, and its bytes as kept: a paired Chrome's WebP, or the hosted browser's
/// JPEG (<paramref name="Hosted"/>).
/// </summary>
public sealed record ChromeShot(string Step, DateTimeOffset TakenAt, byte[] Image, bool Hosted = false);

/// <summary>What reading a step's picture came to: shown, none kept (planque's 404), or a read or picture that didn't check out.</summary>
public enum ShotRead { Shown, None, Failed }

/// <summary>
/// The page as a paired Chrome showed it just before a taf's step acted (docs/chrome.md, "Screenshots of a run's acts"), or as planque's
/// hosted browser left it after a step that acted (its covered picture, marked <c>hosted</c>), as the
/// iPad's <c>ChromeShotView</c> and <c>PlanqueClient.chromeScreenshots</c>: a Record line's receipt lists the pictures kept for its
/// operation (KIFF's <c>proposal_id</c>), and each opens its step's. Both reads are planque's safe routes, signed by this PC's
/// device key with no session token; planque keeps none while its switch is off.
/// A picture is shown only if it checks out: WebP, or, marked <c>hosted: true</c> with <c>type: "image/jpeg"</c>, a JPEG (never one
/// taken for the other); at most 120 KB; its SHA-256 the one planque kept; the step asked for; and a time it was taken. Anything
/// else is no picture, never shown.
/// </summary>
public static class ChromeShots
{
    /// <summary>The most a picture may weigh: planque keeps none over 120 KB.</summary>
    public const int Largest = 120 * 1024;

    /// <summary>The widest picture drawn, in pixels: well over the 1280 the extension keeps (as Linux's <c>MAX_WIDTH</c>).</summary>
    public const uint MaxWidth = 4096;

    /// <summary>The tallest, as the extension and planque keep them: up to 8000, a whole tall page (Linux's <c>MAX_HEIGHT</c>).</summary>
    public const uint MaxHeight = 8000;

    /// <summary>
    /// The most memory one picture's pixels may take once decoded, four bytes each: 64 MB, as Linux's <c>MAX_ALLOC</c> (1280 × 8000
    /// is about 41 MB). A picture at both the widest and the tallest would take 131 MB, so it isn't decoded either.
    /// </summary>
    public const ulong MaxDecodedBytes = 64UL * 1024 * 1024;

    /// <summary>
    /// Whether a picture of this size, as its header says before anything is decoded, is one to draw: at most 120 KB can still
    /// claim any size, so one wider or taller than any page, one whose pixels would take more than <see cref="MaxDecodedBytes"/>,
    /// or one with no size, is no picture.
    /// </summary>
    public static bool Fits(uint width, uint height) =>
        width is > 0 and <= MaxWidth && height is > 0 and <= MaxHeight && (ulong)width * height * 4 <= MaxDecodedBytes;

    /// <summary><c>GET /v1/accounts/{t}/chromes/screenshots?op={operation}</c>: the pictures kept for one operation's Chrome steps.</summary>
    public static string ListPath(string tenant, string operation) =>
        $"{PlanqueChromes.ListPath(tenant)}/screenshots?op={Uri.EscapeDataString(operation)}";

    /// <summary><c>GET /v1/accounts/{t}/chromes/screenshots/{step}</c>: one step's picture.</summary>
    public static string ShotPath(string tenant, string step) => $"{PlanqueChromes.ListPath(tenant)}/screenshots/{CloudRead.PathPart(step)}";

    /// <summary>
    /// planque's list for an operation, oldest first: none when there are none, when its switch is off (404), or when the answer
    /// can't be read. A step without its id is left out.
    /// </summary>
    public static IReadOnlyList<ShotRef> ReadList(int status, string body)
    {
        if (status is < 200 or > 299) return [];
        try
        {
            var a = JsonDocument.Parse(body).RootElement;
            if (a.ValueKind != JsonValueKind.Object || Lenient.Field(a, "shots") is not { ValueKind: JsonValueKind.Array } list) return [];
            return list.EnumerateArray()
                .Where(s => s.ValueKind == JsonValueKind.Object && Lenient.Text(s, "step")?.Trim() is { Length: > 0 })
                .Select(s => new ShotRef(Lenient.Text(s, "step")!.Trim(), Time(Lenient.Text(s, "taken_at"))))
                .ToList();
        }
        catch (JsonException) { return []; }
    }

    /// <summary>planque's answer to a step's picture: shown when it checks out; none kept on a 404; failed for anything else.</summary>
    public static (ShotRead Read, ChromeShot? Shot) Read(int status, string body, string step)
    {
        if (status == 404) return (ShotRead.None, null);
        if (status is < 200 or > 299) return (ShotRead.Failed, null);
        return Checked(body) is { } shot && shot.Step == step ? (ShotRead.Shown, shot) : (ShotRead.Failed, null);
    }

    /// <summary>
    /// The picture, or none when it isn't one to show: not the shape, not base64url without padding, too big, not what it's said
    /// to be (a WebP, or a hosted JPEG), bytes whose SHA-256 isn't planque's, or no time it was taken.
    /// </summary>
    static ChromeShot? Checked(string body)
    {
        JsonElement v;
        try { v = JsonDocument.Parse(body).RootElement; }
        catch (JsonException) { return null; }
        if (v.ValueKind != JsonValueKind.Object) return null;
        if (Lenient.Text(v, "step") is not { } step || Lenient.Text(v, "sha256") is not { } sha || Lenient.Text(v, "image") is not { } encoded) return null;
        if (Base64Url(encoded) is not { } image || image.Length < 12 || image.Length > Largest) return null;
        // The hosted browser's picture says so, and what it is; a paired Chrome's is a WebP. Each is only what it says.
        var hosted = Lenient.Bool(v, "hosted");
        if (hosted ? !(Lenient.Text(v, "type") == HostedType && IsJpeg(image)) : !IsWebp(image)) return null;
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(image)), sha, StringComparison.OrdinalIgnoreCase)) return null;
        return Time(Lenient.Text(v, "taken_at")) is { } taken ? new ChromeShot(step, taken, image, hosted) : null;
    }

    /// <summary>What planque says the hosted browser's picture is: the worker's covered picture, a JPEG.</summary>
    public const string HostedType = "image/jpeg";

    /// <summary>A WebP's header: RIFF, its size, then WEBP.</summary>
    static bool IsWebp(byte[] b) =>
        b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P';

    /// <summary>A JPEG's start of image and its first marker: FF D8 FF.</summary>
    static bool IsJpeg(byte[] b) => b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF;

    /// <summary>base64url as planque writes it, with no padding; anything else (padding, other characters) is none.</summary>
    static byte[]? Base64Url(string text)
    {
        if (text.Length == 0 || text.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))) return null;
        var standard = text.Replace('-', '+').Replace('_', '/');
        standard += (standard.Length % 4) switch { 2 => "==", 3 => "=", 0 => "", _ => "!" };
        try { return Convert.FromBase64String(standard); }
        catch (FormatException) { return null; }
    }

    /// <summary>An RFC 3339 time with its offset; none for anything else.</summary>
    static DateTimeOffset? Time(string? text) =>
        text is not null && DateTimeOffset.TryParseExact(text, ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"], CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var t) ? t : null;
}
