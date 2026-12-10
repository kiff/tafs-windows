using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Tafs.Core.Kiff;

namespace Tafs.Core.Tests.Kiff;

/// <summary>The picture a paired Chrome kept before a taf's step, as the iPad's ChromeShotView and Linux's chrome_shots.</summary>
[Part("pairing")]
public class ChromeShotsTests
{
    /// <summary>A WebP's header and a few bytes: what the check looks at (RIFF … WEBP).</summary>
    static readonly byte[] Webp = [.. "RIFF"u8, 0x10, 0, 0, 0, .. "WEBP"u8, .. "VP8L"u8, 1, 2, 3, 4];

    static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    static string Hex(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

    /// <summary>A JPEG's start: FF D8 FF, a JFIF marker and a few bytes, as the hosted browser's covered picture begins.</summary>
    static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, .. "JFIF"u8, 0, 1, 2, 3, 4];

    static string Answer(string step, byte[] bytes, string? sha = null, string? takenAt = "2026-11-22T20:00:00Z", string? image = null,
        JsonNode? hosted = null, string? type = null)
    {
        var o = new JsonObject { ["step"] = step, ["sha256"] = sha ?? Hex(bytes), ["image"] = image ?? B64(bytes) };
        if (takenAt is not null) o["taken_at"] = takenAt;
        if (hosted is not null) o["hosted"] = hosted;
        if (type is not null) o["type"] = type;
        return o.ToJsonString();
    }

    [Fact]
    public void The_reads_are_planque_s_routes_with_the_operation_and_the_step_escaped()
    {
        Assert.Equal("/v1/accounts/t/chromes/screenshots?op=prp_1%26x%3D2", ChromeShots.ListPath("t", "prp_1&x=2"));
        Assert.Equal("/v1/accounts/t/chromes/screenshots/s%2F1", ChromeShots.ShotPath("t", "s/1"));
    }

    [Fact]
    public void The_list_reads_and_none_is_no_link()
    {
        var l = ChromeShots.ReadList(200, """{"shots":[{"step":"s1","taken_at":"2026-11-22T20:00:00Z","sha256":"ab"},{"step":" "},{"step":"s2"}]}""");
        Assert.Equal(["s1", "s2"], l.Select(s => s.Step));
        Assert.Empty(ChromeShots.ReadList(200, """{"shots":[]}"""));
        Assert.Empty(ChromeShots.ReadList(404, ""));
        Assert.Empty(ChromeShots.ReadList(500, ""));
        Assert.Empty(ChromeShots.ReadList(200, "not json"));
    }

    [Fact]
    public void A_picture_is_shown_only_when_it_checks_out()
    {
        var (read, shot) = ChromeShots.Read(200, Answer("s1", Webp), "s1");
        Assert.Equal(ShotRead.Shown, read);
        Assert.Equal(Webp, shot!.Image);
        Assert.Equal(DateTimeOffset.Parse("2026-11-22T20:00:00Z"), shot.TakenAt);
        // Another step's picture is never shown under this one.
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s2", Webp), "s1").Read);
        // Another hash, not WebP, too big, no time, a bad time, padded base64: no picture.
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", Webp, sha: new string('0', 64)), "s1").Read);
        byte[] png = [0x89, .. "PNG"u8, 13, 10, 26, 10, .. "0000000000"u8];
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", png), "s1").Read);
        var big = Webp.Concat(new byte[ChromeShots.Largest]).ToArray();
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", big), "s1").Read);
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", Webp, takenAt: null), "s1").Read);
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", Webp, takenAt: "yesterday"), "s1").Read);
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", Webp, image: Convert.ToBase64String(Webp) + "="), "s1").Read);
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, "not json", "s1").Read);
        // None kept is said as such; any other refusal is a failed read.
        Assert.Equal(ShotRead.None, ChromeShots.Read(404, "", "s1").Read);
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(503, "", "s1").Read);
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(403, "", "s1").Read);
    }

    /// <summary>
    /// planque's hosted browser keeps its covered picture of a step that acted: the same answer, marked <c>hosted: true</c> with
    /// <c>type: "image/jpeg"</c> and JPEG bytes. It's shown on the same checks, and neither kind is ever taken for the other.
    /// </summary>
    [Fact]
    public void A_hosted_browser_s_JPEG_is_shown_only_as_what_it_says_it_is()
    {
        var (read, shot) = ChromeShots.Read(200, Answer("s1", Jpeg, hosted: true, type: "image/jpeg"), "s1");
        Assert.Equal(ShotRead.Shown, read);
        Assert.Equal(Jpeg, shot!.Image);
        Assert.True(shot.Hosted);
        Assert.False(ChromeShots.Read(200, Answer("s1", Webp), "s1").Shot!.Hosted);
        // A JPEG not marked hosted, or marked with anything but a JSON true: never shown (a paired Chrome's is a WebP).
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", Jpeg), "s1").Read);
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", Jpeg, type: "image/jpeg"), "s1").Read);
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", Jpeg, hosted: "true", type: "image/jpeg"), "s1").Read);
        // Marked hosted, but WebP bytes, another type, or no type: never shown.
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", Webp, hosted: true, type: "image/jpeg"), "s1").Read);
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", Webp, hosted: true, type: "image/webp"), "s1").Read);
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", Jpeg, hosted: true, type: "image/png"), "s1").Read);
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", Jpeg, hosted: true), "s1").Read);
        // The same checks as a Chrome's: its hash, its size, its time and its step.
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", Jpeg, sha: new string('0', 64), hosted: true, type: "image/jpeg"), "s1").Read);
        var big = Jpeg.Concat(new byte[ChromeShots.Largest]).ToArray();
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", big, hosted: true, type: "image/jpeg"), "s1").Read);
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", Jpeg, takenAt: null, hosted: true, type: "image/jpeg"), "s1").Read);
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s2", Jpeg, hosted: true, type: "image/jpeg"), "s1").Read);
        // Only a whole JPEG start: FF D8 then a marker, never FF D8 alone.
        byte[] cut = [.. Jpeg];
        cut[2] = 0x00;
        Assert.Equal(ShotRead.Failed, ChromeShots.Read(200, Answer("s1", cut, hosted: true, type: "image/jpeg"), "s1").Read);
    }

    /// <summary>
    /// A picture is drawn only at a page's size: no wider than 4096, no taller than 8000, its pixels at most 64 MB decoded, and never
    /// with no size.
    /// </summary>
    [Theory]
    [InlineData(1280u, 8000u, true)]
    [InlineData(4096u, 1u, true)]
    [InlineData(1u, 1u, true)]
    [InlineData(4097u, 1u, false)]
    [InlineData(1u, 8001u, false)]
    [InlineData(0u, 10u, false)]
    [InlineData(10u, 0u, false)]
    [InlineData(uint.MaxValue, uint.MaxValue, false)]
    [InlineData(4096u, 8000u, false)]
    [InlineData(4096u, 4096u, true)]
    [InlineData(4096u, 4097u, false)]
    [InlineData(4096u, 4000u, true)]
    [InlineData(2097u, 8000u, true)]
    [InlineData(2098u, 8000u, false)]
    public void A_picture_is_drawn_only_at_a_pages_size(uint width, uint height, bool drawn) =>
        Assert.Equal(drawn, ChromeShots.Fits(width, height));
}
