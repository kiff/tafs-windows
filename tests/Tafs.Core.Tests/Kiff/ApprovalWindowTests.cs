using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Tafs.Core.Kiff;

namespace Tafs.Core.Tests.Kiff;

/// <summary>The approval window a PC's own passkey opens, and planque's taps inside it (KIFF's desktop client contract §2.3, §3).</summary>
[Part("approvals")]
public class ApprovalWindowTests
{
    sealed class Key : IKiffSigner
    {
        readonly ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        public byte[]? Signed { get; private set; }
        public byte[] PublicKeyDer => key.ExportSubjectPublicKeyInfo();
        public Task<byte[]> SignDerAsync(byte[] message, CancellationToken cancel = default)
        {
            Signed = message;
            return Task.FromResult(key.SignData(message, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
        }
    }

    const string Win = "win_abcdefghijklmnopqrstuvwxyz";

    [Fact]
    public void Its_opening_says_the_window_message_ending_within_five_minutes()
    {
        var now = new DateTimeOffset(2026, 11, 17, 2, 0, 0, TimeSpan.Zero);
        Assert.Equal("""{"message":"kiff.window.v1","expires":"2026-11-17T02:05:00Z","nonce":"n_0123456789abcdef"}""",
            Encoding.UTF8.GetString(ApprovalWindow.OpenBody(now, "n_0123456789abcdef")));
        var nonce = JsonDocument.Parse(ApprovalWindow.OpenBody(now)).RootElement.GetProperty("nonce").GetString()!;
        Assert.InRange(nonce.Length, 16, 128);
        Assert.Equal("/v1/me/window/" + Win + "/close", ApprovalWindow.ClosePath(Win));
    }

    [Fact]
    public void A_window_reads_only_with_its_id_and_is_used_only_while_open_and_a_device_key_s()
    {
        var now = new DateTimeOffset(2026, 11, 17, 2, 0, 0, TimeSpan.Zero);
        var w = ApprovalWindow.Read(JsonDocument.Parse($$$"""{"window": {"id": "{{{Win}}}", "opened": "2026-11-17T02:00:00Z", "expires": "2026-11-17T02:05:00Z", "open": true, "key": "device", "words": "Tap to approve"}}""").RootElement)!;
        Assert.Equal((Win, true, "device", "Tap to approve"), (w.Id, w.Open, w.Key, w.Words));
        Assert.True(ApprovalWindow.Usable(w, now));
        Assert.False(ApprovalWindow.Usable(w, now.AddMinutes(5)));
        Assert.False(ApprovalWindow.Usable(w with { Open = false }, now));
        Assert.False(ApprovalWindow.Usable(w with { Key = "critical" }, now));
        Assert.Null(ApprovalWindow.Read(JsonDocument.Parse("""{"window": null, "words": "No window"}""").RootElement));
        Assert.Null(ApprovalWindow.Read(JsonDocument.Parse("""{"window": {"id": "win_SHORT", "open": true}}""").RootElement));
        Assert.False(ApprovalWindow.IsId("win_abcdefghijklmnopqrstuvwxy1"));
    }

    [Fact]
    public async Task A_tap_in_the_window_signs_planque_s_v2_message_with_the_window_last()
    {
        var key = new Key();
        var body = ApprovalWindow.ApproveBody("sha256:d1", "p1", "w1");
        Assert.Equal("""{"digest":"sha256:d1","kiff_profile":{"profile_sha256":"p1","words_sha256":"w1"}}""", Encoding.UTF8.GetString(body));
        Assert.Equal("""{"digest":"sha256:d1"}""", Encoding.UTF8.GetString(ApprovalWindow.ApproveBody("sha256:d1")));
        Assert.Equal("""{"digest":"sha256:d1","kiff_profile":{"profile_sha256":"p1","words_sha256":"w1","words_lang":"fr"}}""",
            Encoding.UTF8.GetString(ApprovalWindow.ApproveBody("sha256:d1", "p1", "w1", "fr")));
        var keyHash = Convert.ToHexString(SHA256.HashData("k"u8.ToArray())).ToLowerInvariant();
        Assert.Equal($$$"""{"digest":"sha256:d1","key_sha256":"{{{keyHash}}}","kiff_profile":{"profile_sha256":"p1","words_sha256":"w1","words_lang":"pt-BR"}}""",
            Encoding.UTF8.GetString(Tafs.Core.Connections.KeySheet.KeyBody("sha256:d1", "k", "p1", "w1", "pt-BR")));
        Assert.DoesNotContain("words_lang", Encoding.UTF8.GetString(Tafs.Core.Connections.KeySheet.KeyBody("sha256:d1", "k", "p1", "w1")));
        var path = ApprovalWindow.ApprovePath("t_1", "grt_9");
        Assert.Equal("/v1/accounts/t_1/grants/grt_9/approve", path);
        var header = await ApprovalWindow.PlanqueTapAsync("t_1", "dev_1", Win, key, "2026-11-17T02:00:00.000Z", "POST", path, body);
        Assert.StartsWith("t=2026-11-17T02:00:00.000Z,v2=", header);
        Assert.EndsWith(",w=" + Win + ",d=dev_1", header);
        Assert.Equal(string.Join('\n', "planque.request.v2", "https://planque.kiff.dev", "t_1", "POST", path,
            Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant(), "2026-11-17T02:00:00.000Z", Win), Encoding.UTF8.GetString(key.Signed!));
        Assert.Equal("""{"confirm":"c_42"}""", Encoding.UTF8.GetString(ApprovalWindow.ConfirmBody("c_42")));
    }

    [Fact]
    public void Planque_s_approve_answers_a_sign_in_page_or_a_code()
    {
        var page = ApprovalWindow.Approved(JsonDocument.Parse("""{"status": "approved", "sign_in_url": "https://accounts.google.com/o/oauth2?x=1", "expires_at": "2026-11-17T02:15:00Z"}""").RootElement)!;
        Assert.Equal(("approved", "accounts.google.com"), (page.Status, page.SignIn!.Host));
        var held = ApprovalWindow.Approved(JsonDocument.Parse("""{"status": "signed_in", "confirm": "c_42"}""").RootElement)!;
        Assert.Equal((null, "c_42"), (held.SignIn, held.ConfirmCode));
        Assert.Null(ApprovalWindow.Approved(JsonDocument.Parse("""{"status": "approved", "sign_in_url": "http://evil.example"}""").RootElement)!.SignIn);
        Assert.Null(ApprovalWindow.Approved(JsonDocument.Parse("""{"sign_in_url": "https://x"}""").RootElement));
    }

    [Fact]
    public void A_touch_too_late_for_the_body_it_signed_sends_nothing_and_says_so()
    {
        var made = new DateTimeOffset(2026, 12, 8, 17, 0, 0, TimeSpan.Zero);
        // A touch at once, or within four minutes: the window it opens still has a minute or more.
        Assert.False(ApprovalWindow.TouchTooLate(made, made));
        Assert.False(ApprovalWindow.TouchTooLate(made, made.AddMinutes(3).AddSeconds(59)));
        // Hello left up four minutes or more: less than a minute would be left, or the expires already past.
        Assert.True(ApprovalWindow.TouchTooLate(made, made.AddMinutes(4)));
        Assert.True(ApprovalWindow.TouchTooLate(made, made.AddMinutes(5)));
        Assert.True(ApprovalWindow.TouchTooLate(made, made.AddMinutes(30)));
        // Counted by a stopwatch from when the body was made: the same edges, whatever the clock says.
        Assert.False(ApprovalWindow.TouchTooLate(TimeSpan.Zero));
        Assert.False(ApprovalWindow.TouchTooLate(TimeSpan.FromMinutes(3) + TimeSpan.FromSeconds(59)));
        Assert.True(ApprovalWindow.TouchTooLate(TimeSpan.FromMinutes(4)));
        // The clock set back an hour while Hello was up for four minutes: the wall clock says it's early, the stopwatch holds.
        Assert.False(ApprovalWindow.TouchTooLate(made, made.AddMinutes(4).AddHours(-1)));
        // The body's expires is the window's length from when it was made, the same length the check counts.
        var body = JsonDocument.Parse(ApprovalWindow.OpenBody(made, "n_0123456789abcdef")).RootElement;
        Assert.Equal(made + ApprovalWindow.Length, DateTimeOffset.Parse(body.GetProperty("expires").GetString()!, System.Globalization.CultureInfo.InvariantCulture));
        // The words it says are read in every language.
        foreach (var language in Directory.EnumerateDirectories(Strings.SharedFiles.Strings).Select(Path.GetFileName))
            Assert.True(Words.WordBook.Load(Strings.SharedFiles.Strings, language!).Has(ApprovalWindow.TooLateKey), language);
    }

    [Fact]
    public void The_window_opening_checks_the_touch_before_it_sends()
    {
        // The call in the app: the body is made once, Hello signs it, and the late touch is checked before KIFF is asked.
        var source = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.Connect.cs"));
        var counted = source.IndexOf("var waited = System.Diagnostics.Stopwatch.StartNew();", StringComparison.Ordinal);
        var made = source.IndexOf("var body = ApprovalWindow.OpenBody(made);", StringComparison.Ordinal);
        var signed = source.IndexOf("passkey.ApproveAsync(session.Tenant, \"POST\", ApprovalWindow.Path, body", StringComparison.Ordinal);
        // Checked both ways: by the stopwatch, which a clock set back can't move, and by the clock.
        var late = source.IndexOf("if (ApprovalWindow.TouchTooLate(waited.Elapsed) || ApprovalWindow.TouchTooLate(made, DateTimeOffset.UtcNow))", StringComparison.Ordinal);
        var sent = source.IndexOf("KiffHttp.PostAsync(new Uri(kiff, ApprovalWindow.Path), body", StringComparison.Ordinal);
        Assert.True(counted > 0 && made > counted && signed > made && late > signed && sent > late, $"{counted} {made} {signed} {late} {sent}");
    }

    /// <summary>
    /// The window lasts while the person uses tafs (KIFF's sliding idle): the app renews it, device-signed with an empty body,
    /// at most once in 30 s, only while it's open; and closes it, the same way, when the screen locks.
    /// </summary>
    [Fact]
    public async Task It_is_renewed_while_used_and_closed_on_lock_each_device_signed_over_its_own_path()
    {
        var key = new Key();
        var renew = await ApprovalWindow.SignedAsync(key, "t1", ApprovalWindow.RenewPath(Win), "2026-12-18T01:00:00.000Z");
        Assert.Equal("/v1/me/window/" + Win + "/renew", ApprovalWindow.RenewPath(Win));
        Assert.Equal(KiffSigning.RequestV1("t1", "POST", "/v1/me/window/" + Win + "/renew", [], "2026-12-18T01:00:00.000Z"), key.Signed);
        Assert.StartsWith("t=2026-12-18T01:00:00.000Z,", renew);
        await ApprovalWindow.SignedAsync(key, "t1", ApprovalWindow.ClosePath(Win), "2026-12-18T01:00:01.000Z");
        Assert.Equal(KiffSigning.RequestV1("t1", "POST", "/v1/me/window/" + Win + "/close", [], "2026-12-18T01:00:01.000Z"), key.Signed);

        var now = DateTimeOffset.Parse("2026-12-18T01:00:00Z");
        var open = new OpenWindow(Win, now.AddMinutes(4), true, "device", null);
        Assert.True(ApprovalWindow.RenewDue(open, null, now));
        Assert.False(ApprovalWindow.RenewDue(open, now.AddSeconds(-29), now));
        Assert.True(ApprovalWindow.RenewDue(open, now.AddSeconds(-30), now));
        // Never for a window that isn't open, has ended, or isn't the device key's.
        Assert.False(ApprovalWindow.RenewDue(open with { Open = false }, null, now));
        Assert.False(ApprovalWindow.RenewDue(open with { Expires = now.AddSeconds(-1) }, null, now));
        Assert.False(ApprovalWindow.RenewDue(open with { Key = "approval" }, null, now));
        Assert.False(ApprovalWindow.RenewDue(null, null, now));
    }

    /// <summary>
    /// What the app keeps of this session's window: the one it read or opened. A use renews it (once in 30 s, taking KIFF's slid
    /// end); KIFF saying it's gone (404, or 409 with it ended) forgets it, so nothing more is sent; offline keeps it to try at
    /// the next use. A lock closes it and forgets it, and with none known nothing is sent.
    /// </summary>
    [Fact]
    public async Task The_kept_window_is_renewed_by_use_forgotten_when_KIFF_ends_it_and_closed_on_lock()
    {
        var now = DateTimeOffset.Parse("2026-12-18T01:00:00Z");
        var sent = new List<string>();
        var answers = new Queue<(int, string)>();
        var keeper = new WindowKeeper(path => { sent.Add(path); return Task.FromResult(answers.Dequeue()); });

        await keeper.UsedAsync(now);
        await keeper.LockedAsync();
        Assert.Empty(sent);

        keeper.Known(new OpenWindow(Win, now.AddMinutes(1), true, "device", null));
        answers.Enqueue((200, $$$"""{"window":{"id":"{{{Win}}}","expires":"2026-12-18T01:05:00Z","open":true,"key":"device"}}"""));
        await keeper.UsedAsync(now);
        Assert.Equal(["/v1/me/window/" + Win + "/renew"], sent);
        Assert.Equal(now.AddMinutes(5), keeper.Window?.Expires);
        // Within 30 s, nothing; past the old end but inside the slid one, again.
        await keeper.UsedAsync(now.AddSeconds(29));
        Assert.Single(sent);
        answers.Enqueue((0, ""));
        await keeper.UsedAsync(now.AddMinutes(2));
        Assert.Equal(2, sent.Count);
        Assert.NotNull(keeper.Window);
        answers.Enqueue((409, $$$"""{"error":"window_required","window":{"id":"{{{Win}}}","open":false,"key":"device"}}"""));
        await keeper.UsedAsync(now.AddMinutes(3));
        Assert.Null(keeper.Window);
        await keeper.UsedAsync(now.AddMinutes(4));
        Assert.Equal(3, sent.Count);

        // A window that isn't open, or isn't the device key's, is never kept.
        keeper.Known(new OpenWindow(Win, now.AddMinutes(5), false, "device", null));
        keeper.Known(new OpenWindow(Win, now.AddMinutes(5), true, "approval", null));
        Assert.Null(keeper.Window);

        keeper.Known(new OpenWindow(Win, now.AddMinutes(5), true, "device", null));
        answers.Enqueue((404, """{"error":"no_such_window"}"""));
        await keeper.UsedAsync(now.AddMinutes(4));
        Assert.Null(keeper.Window);

        keeper.Known(new OpenWindow(Win, now.AddMinutes(5), true, "device", null));
        answers.Enqueue((200, "{}"));
        await keeper.LockedAsync();
        Assert.Equal("/v1/me/window/" + Win + "/close", sent[^1]);
        Assert.Null(keeper.Window);
        await keeper.LockedAsync();
        Assert.Equal(5, sent.Count);
    }

    [Fact]
    public void The_app_keeps_each_window_it_reads_or_opens_and_renews_it_on_use_and_closes_it_on_lock()
    {
        var connect = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.Connect.cs"));
        Assert.Contains("KeepWindow(session, reading, (await KiffReadAsync(bearer, ApprovalWindow.Path)).Answer", connect);
        Assert.Contains("KeepWindow(session, reading, ApprovalWindow.Read(a))", connect);
        var kept = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.Window.cs"));
        foreach (var hook in new[] { "UIElement.PointerPressedEvent", "UIElement.PointerWheelChangedEvent", "UIElement.KeyDownEvent" })
            Assert.Contains("Root.AddHandler(" + hook, kept);
        Assert.Contains("SystemEvents.SessionSwitch += OnWindowSessionSwitch", kept);
        Assert.Contains("ApprovalWindow.SignedAsync(key, session.Tenant, path,", kept);
        Assert.Contains("signature: (\"KIFF-Device-Signature\", header)", kept);
        var main = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "MainWindow.xaml.cs"));
        Assert.Contains("KeepWindowWhileUsed();", main);
        Assert.Contains("windowKeeper = null;", main);
    }
}
