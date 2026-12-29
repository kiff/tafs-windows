using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Tafs.Core.Kiff;
using Tafs.Core.SignIn;

namespace Tafs.Core.Tests.Kiff;

[Part("pairing")]
public class AsksTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 15, 1, 0, 0, TimeSpan.Zero);
    static readonly byte[] Empty = [];

    static KeptSession Kept(ApprovalMode mode, string tenant = "t1", string? device = "d1") =>
        KeptSession.Of(DeviceSignIn.Api, "token", tenant, "s1", device, mode, TimeSpan.FromDays(90), Now, "tafs device key");

    static JsonElement Read(Ask ask) => JsonDocument.Parse(ask.Body).RootElement;

    [Theory]
    [InlineData(AskService.Kiff, "POST", "/v1/me/agent-drafts/d_1/confirm", "https://api.kiff.dev/v1/me/agent-drafts/d_1/confirm")]
    [InlineData(AskService.Kiff, "POST", "/v1/me/mandates", "https://api.kiff.dev/v1/me/mandates")]
    [InlineData(AskService.Kiff, "POST", "/v1/me/mandates/m-2/extra-room", "https://api.kiff.dev/v1/me/mandates/m-2/extra-room")]
    [InlineData(AskService.Tafs, "POST", "/v1/tafs/notes/versions/3/switch", "https://cloud.tafs.kiff.dev/v1/tafs/notes/versions/3/switch")]
    [InlineData(AskService.Tafs, "POST", "/v1/tafs/notes/versions/1/live", "https://cloud.tafs.kiff.dev/v1/tafs/notes/versions/1/live")]
    [InlineData(AskService.Tafs, "POST", "/v1/tafs/notes/versions/2147483647/live", "https://cloud.tafs.kiff.dev/v1/tafs/notes/versions/2147483647/live")]
    [InlineData(AskService.Tafs, "POST", "/v1/tafs/notes/trial/install", "https://cloud.tafs.kiff.dev/v1/tafs/notes/trial/install")]
    public void Each_act_is_asked_as_its_exact_request_on_its_own_host(AskService service, string method, string path, string url)
    {
        var body = Encoding.UTF8.GetBytes("{\"why\":\"tidy \\\"notes\\\" — é\"}");
        var ask = Ask.Of(service, method, path, body)!;
        var r = Read(ask);
        Assert.Equal(["method", "url", "body"], r.EnumerateObject().Select(p => p.Name));
        Assert.Equal(method, r.GetProperty("method").GetString());
        Assert.Equal(url, r.GetProperty("url").GetString());
        Assert.Equal(Encoding.UTF8.GetString(body), r.GetProperty("body").GetString());
    }

    [Fact]
    public void Approving_a_held_call_once_is_asked_with_no_body_at_KIFF()
    {
        // The phone reads the held call itself and signs its own answer over KIFF's record: the ask names the hold, never its words.
        var r = Read(Ask.Of(AskService.Kiff, "POST", "/v1/me/card-exceptions/c_1/approve-once", Empty)!);
        Assert.Equal(["method", "url", "body"], r.EnumerateObject().Select(p => p.Name));
        Assert.Equal("POST", r.GetProperty("method").GetString());
        Assert.Equal("https://api.kiff.dev/v1/me/card-exceptions/c_1/approve-once", r.GetProperty("url").GetString());
        Assert.Equal("", r.GetProperty("body").GetString());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData(" ")]
    [InlineData("\n")]
    [InlineData("{\"note\":\"go ahead\"}")]
    [InlineData("{\"answer\":\"approve-once\"}")]
    public void Approving_a_held_call_once_with_any_body_is_never_asked(string body)
    {
        // Any byte would be this PC's words signed as the person's: KIFF refuses it, so it's never sent.
        Assert.Null(Ask.Of(AskService.Kiff, "POST", "/v1/me/card-exceptions/c_1/approve-once", Encoding.UTF8.GetBytes(body)));
    }

    [Theory]
    [InlineData("/v1/me/mandates/")]
    [InlineData("/v1/me/mandates?x=1")]
    [InlineData("/v1/me/mandates#x")]
    [InlineData("/v1/me//mandates")]
    [InlineData("/v1/me/./mandates")]
    [InlineData("/v1/me/mandates/../pairings")]
    [InlineData("/v1/me/mandates/../extra-room")]
    [InlineData("/v1/tafs/../versions/3/switch")]
    [InlineData("/v1/me/mandates/%2e%2e/extra-room")]
    [InlineData("/v1/me/mandates/a%2Fb/extra-room")]
    [InlineData("/v1/me/mandates/a\\b/extra-room")]
    [InlineData("/v1/me/mandates/a+b/extra-room")]
    [InlineData("/v1/tafs/no tes/versions/3/switch")]
    [InlineData("/v2/me/mandates")]
    [InlineData("v1/me/mandates")]
    [InlineData("https://example.com/v1/me/mandates")]
    public void A_path_a_server_could_read_as_another_is_never_asked(string path)
    {
        foreach (var service in Enum.GetValues<AskService>())
            Assert.Null(Ask.Of(service, "POST", path, Empty));
    }

    /// <summary>
    /// Which acts a phone is asked for is KIFF's to say: this PC keeps no list, so one KIFF doesn't take is asked in its own form, and
    /// KIFF's answer says where it's done instead (<see cref="GoOn"/>).
    /// </summary>
    [Theory]
    [InlineData(AskService.Tafs, "DELETE", "/v1/tafs/notes", "https://cloud.tafs.kiff.dev/v1/tafs/notes")]
    [InlineData(AskService.Tafs, "POST", "/v1/tafs/notes/versions/12/go-back", "https://cloud.tafs.kiff.dev/v1/tafs/notes/versions/12/go-back")]
    [InlineData(AskService.Kiff, "POST", "/v1/me/card-exceptions/c_1/change-card", "https://api.kiff.dev/v1/me/card-exceptions/c_1/change-card")]
    public void An_act_KIFF_may_not_take_is_asked_as_it_is(AskService service, string method, string path, string url)
    {
        var r = Read(Ask.Of(service, method, path, Empty)!);
        Assert.Equal((method, url), (r.GetProperty("method").GetString(), r.GetProperty("url").GetString()));
    }

    [Fact]
    public void An_id_is_1_to_128_url_safe_characters()
    {
        Assert.NotNull(Ask.Of(AskService.Kiff, "POST", "/v1/me/mandates/" + new string('a', 128) + "/extra-room", Empty));
        Assert.Null(Ask.Of(AskService.Kiff, "POST", "/v1/me/mandates/" + new string('a', 129) + "/extra-room", Empty));
        Assert.NotNull(Ask.Of(AskService.Kiff, "POST", "/v1/me/mandates/A.b_c~d-9/extra-room", Empty));
        Assert.Null(Ask.Of(AskService.Kiff, "POST", "/v1/me/mandates/é/extra-room", Empty));
    }

    [Fact]
    public void A_body_that_isnt_text_or_is_too_long_is_never_asked()
    {
        Assert.Null(Ask.Of(AskService.Kiff, "POST", "/v1/me/mandates", [0xC3, 0x28]));
        // A letter escapes as itself, so it's the body's own limit that refuses one byte more, never the ask's.
        Assert.Null(Ask.Of(AskService.Kiff, "POST", "/v1/me/mandates", Encoding.UTF8.GetBytes(new string('a', Asks.MaxBody + 1))));
        var most = Encoding.UTF8.GetBytes(new string('a', Asks.MaxBody));
        Assert.NotNull(Ask.Of(AskService.Kiff, "POST", "/v1/me/mandates", most));
    }

    [Fact]
    public void A_body_within_its_limit_whose_escaped_ask_is_too_long_is_never_asked()
    {
        // Each quote doubles when escaped: a whole body of them is within MaxBody, but the ask isn't within MaxAsk.
        var quotes = Encoding.UTF8.GetBytes(new string('"', Asks.MaxBody));
        Assert.Null(Ask.Of(AskService.Kiff, "POST", "/v1/me/mandates", quotes));
        Assert.True(Ask.Of(AskService.Kiff, "POST", "/v1/me/mandates", new byte[] { (byte)'"' })!.Body.Length <= Asks.MaxAsk);
    }

    [Fact]
    public void The_ask_body_is_a_copy()
    {
        var ask = Ask.Of(AskService.Kiff, "POST", "/v1/me/mandates", Empty)!;
        ask.Body[0] = (byte)'x';
        Assert.Equal((byte)'{', ask.Body[0]);
    }

    [Fact]
    public async Task The_device_key_signs_the_ask_for_asks_and_never_the_act_itself()
    {
        using var key = new TestSigner();
        var act = Encoding.UTF8.GetBytes("{\"max\":5}");
        var ask = Ask.Of(AskService.Kiff, "POST", "/v1/me/mandates", act)!;
        var signed = (await ask.SignAsync("t1", key, "2026-12-15T01:00:00Z"))!;
        Assert.Equal(ask.Body, signed.Body);
        Assert.StartsWith("t=2026-12-15T01:00:00Z,v1=", signed.Header);
        var der = Convert.FromBase64String(signed.Header["t=2026-12-15T01:00:00Z,v1=".Length..]);
        Assert.True(TestSigner.Verify(key.PublicKeyDer,
            KiffSigning.RequestV1("t1", "POST", Asks.Path, signed.Body, "2026-12-15T01:00:00Z"), der));
        Assert.False(TestSigner.Verify(key.PublicKeyDer,
            KiffSigning.RequestV1("t1", "POST", "/v1/me/mandates", act, "2026-12-15T01:00:00Z"), der));
        Assert.False(TestSigner.Verify(key.PublicKeyDer,
            KiffSigning.RequestV1("t2", "POST", Asks.Path, signed.Body, "2026-12-15T01:00:00Z"), der));
    }

    [Fact]
    public async Task No_tenant_or_no_time_signs_nothing()
    {
        using var key = new TestSigner();
        var ask = Ask.Of(AskService.Kiff, "POST", "/v1/me/mandates", Empty)!;
        Assert.Null(await ask.SignAsync("", key, "2026-12-15T01:00:00Z"));
        Assert.Null(await ask.SignAsync("t1", key, ""));
    }

    [Fact]
    public void Any_session_with_a_tenant_may_ask_paired_or_not_and_KIFF_says_which_phone()
    {
        // Whatever the mode: a key PC with no Windows Hello asks too. A sign-in through the browser keeps no device id here, and KIFF
        // knows this PC by the key it signed in with: it asks the person's own phone, or answers 403 no_phone_to_ask.
        foreach (var mode in new[] { ApprovalMode.Phone, ApprovalMode.Key, ApprovalMode.Passkey, ApprovalMode.View })
            Assert.True(Asks.MayAsk(Kept(mode)));
        Assert.False(Asks.MayAsk(Kept(ApprovalMode.Phone, tenant: "")));
        Assert.True(Asks.MayAsk(Kept(ApprovalMode.View, device: null)));
        Assert.False(Asks.MayAsk(null));
    }

    [Fact]
    public void A_phone_session_approves_nothing_itself_and_is_kept_as_phone()
    {
        Assert.True(ApprovalMode.Phone.IsViewOnly());
        Assert.True(ApprovalMode.View.IsViewOnly());
        Assert.False(ApprovalMode.Key.IsViewOnly());
        Assert.False(ApprovalMode.Passkey.IsViewOnly());
        Assert.True(ApprovalMode.Phone.AsksPhone());
        Assert.False(ApprovalMode.View.AsksPhone());
        var kept = Kept(ApprovalMode.Phone);
        Assert.Equal(ApprovalMode.Phone, KeptSessions.Read(KeptSessions.Write(kept), DeviceSignIn.Api, Now)!.Mode);
    }

    [Theory]
    [InlineData("open", AskStatus.Open, false)]
    [InlineData("done", AskStatus.Done, true)]
    [InlineData("declined", AskStatus.Declined, true)]
    [InlineData("expired", AskStatus.Expired, true)]
    [InlineData("ended", AskStatus.Ended, true)]
    [InlineData("stale", AskStatus.Stale, true)]
    [InlineData("signed", AskStatus.NotKnown, false)]
    [InlineData(null, AskStatus.NotKnown, false)]
    public void A_status_word_this_app_doesnt_know_waits_on(string? word, AskStatus status, bool over)
    {
        Assert.Equal(status, Asks.StatusOf(word));
        Assert.Equal(over, status.IsOver());
    }

    /// <summary>"done" says that the phone signed. What its act came to stands beside it, and a word this app doesn't know isn't "taken".</summary>
    [Theory]
    [InlineData("done", null, AskStatus.Done, true)]
    [InlineData("done", "taken", AskStatus.Done, true)]
    [InlineData("done", "acting", AskStatus.Acting, false)]
    [InlineData("done", "refused", AskStatus.NotDone, true)]
    [InlineData("done", "unknown", AskStatus.Unclear, true)]
    [InlineData("done", "half", AskStatus.Unclear, true)]
    [InlineData("declined", "taken", AskStatus.Declined, true)]
    [InlineData("open", "taken", AskStatus.Open, false)]
    public void A_signed_ask_says_what_its_act_came_to(string word, string? cameTo, AskStatus status, bool over)
    {
        var body = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string?>
            { ["id"] = "a1", ["status"] = word, ["came_to"] = cameTo, ["expires_at"] = "2026-12-15T12:05:00Z" });
        Assert.Equal((status, over), (Asked.Read(body)!.Status, status.IsOver()));
    }

    [Fact]
    public void An_id_with_a_tilde_is_asked_with_the_tilde_as_itself()
    {
        // The paths acts use keep `~` as itself (KIFF takes no `%` in an ask); any other escape isn't asked.
        var path = "/v1/me/agent-drafts/" + Tafs.Core.Taf.CloudRead.PathPart("inbox.v2~a") + "/confirm";
        Assert.Equal("/v1/me/agent-drafts/inbox.v2~a/confirm", path);
        Assert.NotNull(Ask.Of(AskService.Kiff, "POST", path, Empty));
        Assert.Null(Ask.Of(AskService.Kiff, "POST", "/v1/me/agent-drafts/" + Tafs.Core.Taf.CloudRead.PathPart("d 1") + "/confirm", Empty));
    }

    [Theory]
    // As KIFF's Go writes expires_at: any number of fraction digits, Z or an offset, the largest time it holds.
    [InlineData("2026-12-15T01:05:00Z", true)]
    [InlineData("2026-12-15T01:00:00.123456789Z", true)]
    [InlineData("2026-12-15T01:00:00.000000007Z", true)]
    [InlineData("2026-12-15T01:00:00.1Z", true)]
    [InlineData("2026-12-15T02:00:00+01:00", true)]
    [InlineData("2026-12-14T15:30:00-09:30", true)]
    [InlineData("9999-12-31T23:59:59.999999999Z", true)]
    // RFC 3339's other ways, as the Linux core reads them.
    [InlineData("2026-12-15 01:00:00Z", true)]
    [InlineData("2026-12-15t01:00:00z", true)]
    [InlineData("2026-12-15T01:00:60Z", true)]
    [InlineData("2026-12-15T01:00:00-00:00", true)]
    // Not a time: no zone, no seconds, a date alone, another format, a date that doesn't exist.
    [InlineData("2026-12-15T01:00:00", false)]
    [InlineData("2026-12-15T01:00Z", false)]
    [InlineData("2026-12-15", false)]
    [InlineData("12/15/2026 01:00:00", false)]
    [InlineData("Tue, 15 Dec 2026 01:00:00 GMT", false)]
    [InlineData("2026-12-15T01:00:00+0100", false)]
    [InlineData("2026-12-15T01:00:00.Z", false)]
    [InlineData(" 2026-12-15T01:00:00Z", false)]
    [InlineData("2026-02-30T01:00:00Z", false)]
    [InlineData("2026-12-15T25:00:00Z", false)]
    [InlineData("soon", false)]
    // Nothing after it, not even a line end, and ASCII digits only, as the Linux core reads it.
    [InlineData("2026-12-15T01:00:00Z\n", false)]
    [InlineData("\u0662\u0660\u0662\u0666-12-15T01:00:00Z", false)]
    [InlineData("0000-01-01T00:00:00Z", true)]
    [InlineData("0000-12-31T23:59:59+01:00", true)]
    [InlineData("9999-12-31T23:59:59-01:00", true)]
    [InlineData("0001-01-01T00:00:00+01:00", true)]
    [InlineData("0000-02-29T00:00:00Z", true)]
    [InlineData("2000-02-29T00:00:00Z", true)]
    [InlineData("1900-02-29T00:00:00Z", false)]
    [InlineData("2028-02-29T00:00:00Z", true)]
    [InlineData("2026-02-29T00:00:00Z", false)]
    [InlineData("2026-12-15T01:00:00+23:59", true)]
    [InlineData("2026-12-15T01:00:00+24:00", false)]
    [InlineData("2026-12-15T01:00:00+23:60", false)]
    [InlineData("2026-12-15T01:00:61Z", false)]
    [InlineData("2026-12-15T24:00:00Z", false)]
    [InlineData("2026-12-15T01:60:00Z", false)]
    [InlineData("2026-00-15T01:00:00Z", false)]
    [InlineData("2026-12-00T01:00:00Z", false)]
    [InlineData("2026-04-31T01:00:00Z", false)]
    public void An_asks_end_is_a_time_as_RFC_3339_writes_one(string ends, bool time)
    {
        Assert.Equal(time, Asks.IsTime(ends));
        var body = Encoding.UTF8.GetBytes("{\"id\":\"ask_1\",\"status\":\"open\",\"expires_at\":" + JsonSerializer.Serialize(ends) + "}");
        Assert.Equal(time, Asked.Read(body) is not null);
    }

    [Fact]
    public void KIFFs_answer_is_read_and_its_path_never_names_another_route()
    {
        var asked = Asked.Read(Encoding.UTF8.GetBytes("{\"id\":\"ask_1\",\"status\":\"open\",\"expires_at\":\"2026-12-15T01:10:00Z\"}"))!;
        Assert.Equal(new Asked("ask_1", AskStatus.Open, "2026-12-15T01:10:00Z"), asked);
        Assert.Equal("/v1/me/asks/ask_1", asked.ReadPath);
        // An id the phone wouldn't read (a slash, a space, over 128) names no path to read again.
        foreach (var odd in new[] { "a/b", "a b", "a%2Fb", new string('a', 129) })
            Assert.Null(new Asked(odd, AskStatus.Open, "").ReadPath);
        Assert.Equal("/v1/me/asks/a.b~c_d-1", new Asked("a.b~c_d-1", AskStatus.Open, "").ReadPath);
        Assert.Null(new Asked("..", AskStatus.Open, "").ReadPath);
        Assert.Null(new Asked(".", AskStatus.Open, "").ReadPath);
        foreach (var bad in new[] { "{\"status\":\"open\"}", "{\"id\":\"a\"}", "{\"id\":\"\",\"status\":\"open\"}", "[]", "nope", "{\"id\":1,\"status\":\"open\"}",
                                    // No end: KIFF always says one, and a wait with none would never stop.
                                    "{\"id\":\"a\",\"status\":\"open\"}", "{\"id\":\"a\",\"status\":\"open\",\"expires_at\":\"\"}", "{\"id\":\"a\",\"status\":\"open\",\"expires_at\":7}", "{\"id\":\"a\",\"status\":\"open\",\"expires_at\":\"soon\"}" })
            Assert.Null(Asked.Read(Encoding.UTF8.GetBytes(bad)));
    }

    [Theory]
    [InlineData(409, "{\"error\":\"ask_open\"}", AskRefused.AskOpen)]
    [InlineData(403, "{\"error\":\"asks_paused\"}", AskRefused.Paused)]
    [InlineData(403, "{\"error\":\"view_only\"}", AskRefused.ViewOnly)]
    [InlineData(400, "{\"error\":\"not_askable\"}", AskRefused.NotAskable)]
    [InlineData(429, "{\"error\":\"asks_stale\"}", AskRefused.StaleCapped)]
    [InlineData(429, "{\"error\":\"too_many\"}", AskRefused.Other)]
    [InlineData(503, "{\"error\":\"ask_unavailable\"}", AskRefused.Unavailable)]
    [InlineData(503, "down", AskRefused.Unavailable)]
    [InlineData(403, "{\"error\":\"ask_open\"}", AskRefused.Other)]
    [InlineData(400, "{\"error\":\"invalid_request\"}", AskRefused.Other)]
    [InlineData(500, "", AskRefused.Other)]
    public void Why_KIFF_didnt_take_an_ask_is_read_by_status_and_word(int status, string body, AskRefused why) =>
        Assert.Equal(why, Asks.RefusedOf(status, Encoding.UTF8.GetBytes(body)));
    const string Digest = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    const string Profile = "1111111111111111111111111111111111111111111111111111111111111111";
    const string Words = "2222222222222222222222222222222222222222222222222222222222222222";
    const string Grant = "/v1/accounts/t1/grants/grt_AbCd-_0123456789/approve";

    /// <summary>
    /// A Coach connection's approval at planque, asked of the phone (KIFF's <c>GrantApproveAskable</c>): on planque's host, one of
    /// the account's grants by planque's id shape, its body the approve this PC showed in its JCS bytes, hashes only.
    /// </summary>
    [Fact]
    public void A_grants_approve_is_asked_at_planque_as_its_JCS_bytes()
    {
        var plain = Asks.GrantApproveBody(Digest, null)!;
        Assert.Equal("{\"digest\":\"" + Digest + "\"}", Encoding.UTF8.GetString(plain));
        // A profile is asked by its own hash alone: its words' hash is in the phone's language, the phone's to add when it signs.
        var profiled = Asks.GrantApproveBody(Digest, Profile)!;
        Assert.Equal("{\"digest\":\"" + Digest + "\",\"kiff_profile\":{\"profile_sha256\":\"" + Profile + "\"}}", Encoding.UTF8.GetString(profiled));
        foreach (var body in new[] { plain, profiled })
        {
            Assert.True(Asks.GrantApproveAskable(Grant, "t1", body));
            var r = Read(Ask.Of(AskService.Planque, "POST", Grant, body)!);
            Assert.Equal("https://planque.kiff.dev" + Grant, r.GetProperty("url").GetString());
            Assert.Equal(Encoding.UTF8.GetString(body), r.GetProperty("body").GetString());
        }
    }

    [Fact]
    public void A_grants_approve_in_any_other_form_or_for_another_grant_is_never_asked()
    {
        var good = "{\"digest\":\"" + Digest + "\"}";
        foreach (var bad in new[]
        {
            "", "{}", "null", "[]",
            "{ \"digest\":\"" + Digest + "\"}",
            "{\"digest\":\"" + Digest.ToUpperInvariant() + "\"}",
            "{\"digest\":\"" + Digest[..63] + "\"}",
            "{\"digest\":\"" + Digest + "\",\"scope\":\"all\"}",
            "{\"digest\":\"" + Digest + "\",\"digest\":\"" + Digest + "\"}",
            "{\"digest\":\"" + Digest + "\"} {}",
            // The same values, not in JCS order: the bytes KIFF closes on would differ.
            "{\"kiff_profile\":{\"profile_sha256\":\"" + Profile + "\"},\"digest\":\"" + Digest + "\"}",
            // A words hash or language: the phone's to add, never this PC's.
            "{\"digest\":\"" + Digest + "\",\"kiff_profile\":{\"profile_sha256\":\"" + Profile + "\",\"words_sha256\":\"" + Words + "\"}}",
            "{\"digest\":\"" + Digest + "\",\"kiff_profile\":{\"profile_sha256\":\"" + Profile + "\",\"words_lang\":\"fr\"}}",
            "{\"digest\":\"" + Digest + "\",\"kiff_profile\":{}}",
            "{\"digest\":\"" + Digest + "\",\"kiff_profile\":{\"profile_sha256\":\"" + new string('A', 64) + "\"}}",
            "{\"digest\":\"" + Digest + "\",\"kiff_profile\":{\"profile_sha256\":\"" + Profile + "\",\"words_sha256\":\"" + Words + "\",\"words_lang\":\"fr\"}}",
            "{\"digest\":\"" + Digest + "\",\"kiff_profile\":{\"profile_sha256\":\"" + Profile + "\",\"words_lang\":\"\",\"words_sha256\":\"" + Words + "\"}}",
            "{\"digest\":\"" + Digest + "\",\"kiff_profile\":{\"lines\":[],\"profile_sha256\":\"" + Profile + "\",\"words_sha256\":\"" + Words + "\"}}",
        })
        {
            Assert.False(Asks.GrantApproveAskable(Grant, "t1", Encoding.UTF8.GetBytes(bad)), bad);
            Assert.True(Ask.Of(AskService.Planque, "POST", Grant, Encoding.UTF8.GetBytes(bad)) is null, bad);
        }
        var body = Encoding.UTF8.GetBytes(good);
        // Another account's grant, or an id that isn't planque's shape, is never asked.
        Assert.False(Asks.GrantApproveAskable(Grant, "t2", body));
        Assert.False(Asks.GrantApproveAskable(Grant, "", body));
        foreach (var id in new[] { "grt_short", "grt_AbCd-_01234567890", "gr_AbCd-_0123456789x", "grt_AbCd-_012345678.", "grt_AbCd-_012345678~" })
        {
            var path = "/v1/accounts/t1/grants/" + id + "/approve";
            Assert.False(Asks.GrantApproveAskable(path, "t1", body), id);
            Assert.True(Ask.Of(AskService.Planque, "POST", path, body) is null, id);
        }
        Assert.Null(Asks.GrantApproveBody(Digest.ToUpperInvariant(), null));
        Assert.Null(Asks.GrantApproveBody(Digest, new string('A', 64)));
    }

    /// <summary>tafs's pinned <c>vectors/asks-ask.json</c>: an act's own request in, the ask this PC sends out, or none.</summary>
    static JsonElement AskVector() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "shared", "vectors", "asks-ask.json"))).RootElement;

    /// <summary>A vector request's body as bytes: its <c>body</c>, or <c>body_repeat</c>'s text said <c>count</c> times.</summary>
    static byte[] RequestBody(JsonElement request) =>
        Encoding.UTF8.GetBytes(request.TryGetProperty("body_repeat", out var repeat)
            ? string.Concat(Enumerable.Repeat(repeat.GetProperty("text").GetString()!, repeat.GetProperty("count").GetInt32()))
            : request.GetProperty("body").GetString()!);

    [Fact]
    public void Each_ask_in_the_shared_vector_is_sent_as_tafs_writes_it()
    {
        var v = AskVector();
        Assert.Equal(v.GetProperty("kiff").GetString() + "/", Asks.Origin(AskService.Kiff).AbsoluteUri);
        Assert.Equal(v.GetProperty("tafs").GetString() + "/", Asks.Origin(AskService.Tafs).AbsoluteUri);
        var asked = v.GetProperty("asked").EnumerateArray().ToList();
        Assert.NotEmpty(asked);
        foreach (var c in asked)
        {
            var name = c.GetProperty("name").GetString();
            var request = c.GetProperty("request");
            var body = RequestBody(request);
            var service = c.GetProperty("ask").GetProperty("url").GetString()!.StartsWith(v.GetProperty("tafs").GetString()!, StringComparison.Ordinal) ? AskService.Tafs : AskService.Kiff;
            var ask = Ask.Of(service, request.GetProperty("method").GetString()!, request.GetProperty("path").GetString()!, body);
            Assert.True(ask is not null, name);
            var sent = Read(ask!);
            var want = c.GetProperty("ask");
            Assert.True(want.EnumerateObject().Select(p => p.Name).SequenceEqual(sent.EnumerateObject().Select(p => p.Name)), name);
            foreach (var field in new[] { "method", "url", "body" })
                Assert.True(want.GetProperty(field).GetString() == sent.GetProperty(field).GetString(), $"{name}: {field}");
            Assert.True(Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant() == c.GetProperty("body_sha256").GetString(), $"{name}: body_sha256");
        }
    }
}

[Part("pairing")]
public class AskFlowTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 15, 1, 0, 0, TimeSpan.Zero);
    const string At = "2026-12-15T01:00:00Z";
    static readonly byte[] Act = Encoding.UTF8.GetBytes("{\"max\":5}");

    static KeptSession Kept(ApprovalMode mode, string tenant = "t1", string? device = "d1") =>
        KeptSession.Of(DeviceSignIn.Api, "token", tenant, "s1", device, mode, TimeSpan.FromDays(90), Now, "tafs device key");

    static AskAnswer Answer(int status, string json) => new(status, Encoding.UTF8.GetBytes(json));

    const string Open = "{\"id\":\"ask_1\",\"status\":\"open\",\"expires_at\":\"2026-12-15T01:10:00Z\"}";

    [Fact]
    public void A_cancelled_ask_is_its_own_word_and_over()
    {
        Assert.Equal(AskStatus.Cancelled, Asks.StatusOf("cancelled"));
        Assert.True(AskStatus.Cancelled.IsOver());
        Assert.Equal(AskStatus.NotKnown, Asks.StatusOf("canceled"));
    }

    [Theory]
    [InlineData("{\"id\":\"ask_1\",\"status\":\"open\",\"expires_at\":\"2026-12-15T01:10:00Z\",\"phone_name\":\"Sam's Pixel\"}", "Sam's Pixel")]
    [InlineData("{\"id\":\"ask_1\",\"status\":\"open\",\"expires_at\":\"2026-12-15T01:10:00Z\",\"phone_name\":\" \\u202ePixel\\u200b \"}", "Pixel")]
    [InlineData("{\"id\":\"ask_1\",\"status\":\"open\",\"expires_at\":\"2026-12-15T01:10:00Z\"}", "")]
    [InlineData("{\"id\":\"ask_1\",\"status\":\"open\",\"expires_at\":\"2026-12-15T01:10:00Z\",\"phone_name\":7}", "")]
    public void The_phones_name_is_KIFFs_drawn_with_nothing_hidden(string json, string name) =>
        Assert.Equal(name, Asked.Read(Encoding.UTF8.GetBytes(json))!.PhoneName);

    [Fact]
    public void A_long_phone_name_is_capped()
    {
        var json = "{\"id\":\"ask_1\",\"status\":\"open\",\"expires_at\":\"2026-12-15T01:10:00Z\",\"phone_name\":\"" + new string('p', 100) + "\"}";
        var name = Asked.Read(Encoding.UTF8.GetBytes(json))!.PhoneName;
        Assert.Equal(new string('p', Asked.PhoneNameLimit) + "…", name);
    }

    [Fact]
    public async Task Cancel_is_signed_by_this_PC_with_no_body_and_reads_KIFFs_cancelled_ask()
    {
        using var key = new TestSigner();
        var kiff = new Fake(Answer(200, "{\"id\":\"ask_1\",\"status\":\"cancelled\",\"expires_at\":\"2026-12-15T01:10:00Z\"}"));
        var asked = new Asked("ask_1", AskStatus.Open, "2026-12-15T01:10:00Z");
        var done = await AskFlow.CancelAsync(Kept(ApprovalMode.Key), asked, key, At, kiff);
        Assert.Equal(CheckedKind.Now, done.Kind);
        Assert.Equal(AskStatus.Cancelled, done.Asked!.Status);
        var (path, header) = Assert.Single(kiff.Cancelled);
        Assert.Equal("/v1/me/asks/ask_1/cancel", path);
        var der = Convert.FromBase64String(header[$"t={At},v1=".Length..]);
        Assert.True(TestSigner.Verify(key.PublicKeyDer, KiffSigning.RequestV1("t1", "POST", path, [], At), der));
    }

    [Theory]
    [InlineData(409, "{\"error\":\"ask_not_open\"}", CheckedKind.Failed)]
    [InlineData(404, "{\"error\":\"not_found\"}", CheckedKind.Failed)]
    [InlineData(401, "{}", CheckedKind.SignedOut)]
    [InlineData(200, "{\"id\":\"ask_2\",\"status\":\"cancelled\",\"expires_at\":\"2026-12-15T01:10:00Z\"}", CheckedKind.Failed)]
    public async Task A_cancel_KIFF_didnt_take_or_answered_for_another_ask_is_no_cancel(int status, string body, CheckedKind kind)
    {
        // Not open any more: it ended on the phone first, so the PC reads it again for how it ended.
        using var key = new TestSigner();
        var asked = new Asked("ask_1", AskStatus.Open, "2026-12-15T01:10:00Z");
        var done = await AskFlow.CancelAsync(Kept(ApprovalMode.Phone), asked, key, At, new Fake(Answer(status, body)));
        Assert.Equal(kind, done.Kind);
        Assert.Null(done.Asked);
    }

    [Fact]
    public async Task Nothing_is_cancelled_for_a_session_that_may_not_ask_or_an_id_that_names_another_route()
    {
        using var key = new TestSigner();
        var kiff = new Fake();
        Assert.Equal(CheckedKind.Failed, (await AskFlow.CancelAsync(null, new Asked("ask_1", AskStatus.Open, "2026-12-15T01:10:00Z"), key, At, kiff)).Kind);
        Assert.Equal(CheckedKind.Failed, (await AskFlow.CancelAsync(Kept(ApprovalMode.Phone), new Asked("..", AskStatus.Open, "2026-12-15T01:10:00Z"), key, At, kiff)).Kind);
        Assert.Equal(CheckedKind.Failed, (await AskFlow.CancelAsync(Kept(ApprovalMode.Phone), new Asked("ask_1", AskStatus.Open, "2026-12-15T01:10:00Z"), key, "", kiff)).Kind);
        Assert.Empty(kiff.Cancelled);
    }

    /// <summary>KIFF as the app's HTTP: each call answered in turn, and what was sent kept.</summary>
    sealed class Fake(params AskAnswer?[] answers) : IAskCalls
    {
        readonly Queue<AskAnswer?> answers = new(answers);
        public List<SignedAsk> Sent { get; } = [];
        public List<string> Read { get; } = [];

        public Task<AskAnswer?> SendAsync(SignedAsk signed, CancellationToken cancel)
        {
            Sent.Add(signed);
            return Task.FromResult(answers.Dequeue());
        }

        public Task<AskAnswer?> ReadAsync(string path, CancellationToken cancel)
        {
            Read.Add(path);
            return Task.FromResult(answers.Dequeue());
        }

        public List<(string Path, string Header)> Cancelled { get; } = [];

        public Task<AskAnswer?> CancelAsync(string path, string header, CancellationToken cancel)
        {
            Cancelled.Add((path, header));
            return Task.FromResult(answers.Dequeue());
        }
    }

    [Fact]
    public async Task An_ask_sends_the_acts_request_signed_and_waits_on_KIFFs_id()
    {
        using var key = new TestSigner();
        var kiff = new Fake(Answer(201, Open));
        var sent = await AskFlow.AskAsync(Kept(ApprovalMode.Phone), AskService.Kiff, "POST", "/v1/me/mandates", Act, key, At, kiff);
        Assert.Equal(SentKind.Asked, sent.Kind);
        Assert.Equal(new Asked("ask_1", AskStatus.Open, "2026-12-15T01:10:00Z"), sent.Asked);
        var signed = Assert.Single(kiff.Sent);
        Assert.Equal(Ask.Of(AskService.Kiff, "POST", "/v1/me/mandates", Act)!.Body, signed.Body);
        var der = Convert.FromBase64String(signed.Header[$"t={At},v1=".Length..]);
        Assert.True(TestSigner.Verify(key.PublicKeyDer, KiffSigning.RequestV1("t1", "POST", Asks.Path, signed.Body, At), der));
    }

    /// <summary>Sent on to the phone its person picked: that same act, signed anew, with the ask that ran out and the phone, by their ids.</summary>
    [Fact]
    public async Task An_ask_that_goes_on_names_the_one_that_ran_out_and_the_phone()
    {
        using var key = new TestSigner();
        var kiff = new Fake(Answer(201, Open));
        var phone = new OtherPhone("dev_2", "Pixel 9", DateTimeOffset.UnixEpoch, New: true);
        var ranOut = new Asked("ask_0", AskStatus.Expired, "2026-12-15T01:00:00Z") { Others = [phone] };
        Assert.Equal(SentKind.Asked, (await AskFlow.AskAsync(Kept(ApprovalMode.Phone), AskService.Kiff, "POST", "/v1/me/mandates", Act, key, At, kiff, (ranOut, phone))).Kind);
        Assert.Equal(Ask.Of(AskService.Kiff, "POST", "/v1/me/mandates", Act, (ranOut, phone))!.Body, Assert.Single(kiff.Sent).Body);
        // One that didn't run out goes nowhere else.
        Assert.Equal(SentKind.NotAsked, (await AskFlow.AskAsync(Kept(ApprovalMode.Phone), AskService.Kiff, "POST", "/v1/me/mandates", Act, key, At, kiff,
            (ranOut with { Status = AskStatus.Declined }, phone))).Kind);
        Assert.Single(kiff.Sent);
    }

    [Fact]
    public async Task Nothing_is_sent_for_a_session_that_may_not_ask_or_a_path_that_isnt_plain()
    {
        using var key = new TestSigner();
        foreach (var kept in new KeptSession?[] { null, Kept(ApprovalMode.Key, tenant: ""), Kept(ApprovalMode.Phone, tenant: "") })
        {
            var kiff = new Fake();
            Assert.Equal(SentKind.NotAsked, (await AskFlow.AskAsync(kept, AskService.Kiff, "POST", "/v1/me/mandates", Act, key, At, kiff)).Kind);
            Assert.Empty(kiff.Sent);
        }
        // Signed in through the browser, and paired by no phone: asked all the same, by this PC's own key. KIFF says which phone.
        var browser = new Fake(Answer(201, Open));
        Assert.Equal(SentKind.Asked, (await AskFlow.AskAsync(Kept(ApprovalMode.View, device: null), AskService.Kiff, "POST", "/v1/me/mandates", Act, key, At, browser)).Kind);
        Assert.Single(browser.Sent);
        var none = new Fake();
        Assert.Equal(SentKind.NotAsked, (await AskFlow.AskAsync(Kept(ApprovalMode.Phone), AskService.Kiff, "POST", "/v1/me/../pairings", Act, key, At, none)).Kind);
        Assert.Equal(SentKind.NotAsked, (await AskFlow.AskAsync(Kept(ApprovalMode.Phone), AskService.Kiff, "POST", "/v1/me/mandates", Act, key, "", none)).Kind);
        Assert.Empty(none.Sent);
    }

    /// <summary>KIFF's own time to ask again is kept, for that refusal alone, and one that isn't a time is none.</summary>
    [Theory]
    [InlineData(429, "{\"error\":\"asks_wait\",\"retry_at\":\"2026-12-15T01:10:00Z\"}", AskRefused.TooSoon, "2026-12-15T01:10:00Z")]
    [InlineData(429, "{\"error\":\"asks_wait\",\"retry_at\":\"soon\"}", AskRefused.TooSoon, null)]
    [InlineData(429, "{\"error\":\"asks_wait\"}", AskRefused.TooSoon, null)]
    [InlineData(429, "{\"error\":\"asks_stale\",\"retry_at\":\"2026-12-15T01:10:00Z\"}", AskRefused.StaleCapped, null)]
    public async Task A_PC_that_asked_too_soon_keeps_when_it_may_ask_again(int status, string body, AskRefused refused, string? at)
    {
        using var key = new TestSigner();
        var sent = await AskFlow.AskAsync(Kept(ApprovalMode.View, device: null), AskService.Kiff, "POST", "/v1/me/mandates", Act, key, At,
            new Fake(Answer(status, body)));
        Assert.Equal((SentKind.Refused, refused), (sent.Kind, sent.Refused!.Value));
        Assert.Equal(at is null ? null : DateTimeOffset.Parse(at, System.Globalization.CultureInfo.InvariantCulture), sent.RetryAt);
    }

    [Theory]
    [InlineData(409, "{\"error\":\"ask_open\"}", SentKind.Refused, AskRefused.AskOpen)]
    [InlineData(403, "{\"error\":\"asks_paused\"}", SentKind.Refused, AskRefused.Paused)]
    [InlineData(403, "{\"error\":\"view_only\"}", SentKind.Refused, AskRefused.ViewOnly)]
    [InlineData(403, "{\"error\":\"no_phone_to_ask\"}", SentKind.Refused, AskRefused.NoPhone)]
    [InlineData(403, "{\"error\":\"no_phone_to_ask\",\"go_on\":\"add_phone\"}", SentKind.Refused, AskRefused.NoPhone)]
    [InlineData(403, "{\"error\":\"no_phone_to_ask\",\"phone_name\":\"Pixel 9\"}", SentKind.Refused, AskRefused.PhoneSignedOut)]
    [InlineData(403, "{\"error\":\"no_phone_to_ask\",\"phone_name\":\"Pixel 9\",\"go_on\":\"add_phone\"}", SentKind.Refused, AskRefused.PhoneSignedOut)]
    [InlineData(503, "{}", SentKind.Refused, AskRefused.Unavailable)]
    [InlineData(401, "{}", SentKind.SignedOut, null)]
    [InlineData(201, "{\"status\":\"open\"}", SentKind.Failed, null)]
    [InlineData(201, "{\"id\":\"..\",\"status\":\"open\",\"expires_at\":\"2026-12-15T01:10:00Z\"}", SentKind.Failed, null)]
    [InlineData(201, "{\"id\":\"\",\"status\":\"open\"}", SentKind.Failed, null)]
    public async Task KIFFs_refusals_end_the_ask_and_an_unreadable_taking_is_no_ask(int status, string body, SentKind kind, AskRefused? why)
    {
        using var key = new TestSigner();
        var sent = await AskFlow.AskAsync(Kept(ApprovalMode.Phone), AskService.Kiff, "POST", "/v1/me/mandates", Act, key, At, new Fake(Answer(status, body)));
        Assert.Equal(kind, sent.Kind);
        Assert.Equal(why, sent.Refused);
        Assert.Null(sent.Asked);
    }

    [Fact]
    public async Task A_grants_approve_is_asked_only_for_the_sessions_own_account()
    {
        using var key = new TestSigner();
        var body = Asks.GrantApproveBody("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", null)!;
        var other = new Fake();
        Assert.Equal(SentKind.NotAsked,
            (await AskFlow.AskAsync(Kept(ApprovalMode.Phone), AskService.Planque, "POST", "/v1/accounts/t2/grants/grt_AbCd-_0123456789/approve", body, key, At, other)).Kind);
        Assert.Empty(other.Sent);
        var kiff = new Fake(Answer(201, Open));
        var sent = await AskFlow.AskAsync(Kept(ApprovalMode.Phone), AskService.Planque, "POST", "/v1/accounts/t1/grants/grt_AbCd-_0123456789/approve", body, key, At, kiff);
        Assert.Equal(SentKind.Asked, sent.Kind);
        Assert.Single(kiff.Sent);
    }

    /// <summary>KIFF's word for how it goes on comes with its refusal; none, or one this app doesn't know, says nothing and offers nothing.</summary>
    [Theory]
    [InlineData("\"sign\"", GoOn.Sign)]
    [InlineData("\"ask\"", GoOn.Ask)]
    [InlineData("\"add_phone\"", GoOn.AddPhone)]
    [InlineData("\"not_yet\"", GoOn.NotYet)]
    [InlineData("\"on_phone\"", GoOn.OnPhone)]
    [InlineData("\"approved\"", GoOn.Unsaid)]
    [InlineData("\"On_Phone\"", GoOn.Unsaid)]
    [InlineData("7", GoOn.Unsaid)]
    [InlineData("null", GoOn.Unsaid)]
    public async Task A_refusal_says_how_it_goes_on(string word, GoOn how)
    {
        using var key = new TestSigner();
        var sent = await AskFlow.AskAsync(Kept(ApprovalMode.Phone), AskService.Kiff, "POST", "/v1/me/mandates", Act, key, At,
            new Fake(Answer(400, "{\"error\":\"not_askable\",\"go_on\":" + word + "}")));
        Assert.Equal((SentKind.Refused, AskRefused.NotAskable, how), (sent.Kind, sent.Refused!.Value, sent.GoOn));
        Assert.Equal(GoOn.Unsaid, GoOns.Of(Encoding.UTF8.GetBytes("not json")));
        Assert.Equal(GoOn.Unsaid, GoOns.Of(Encoding.UTF8.GetBytes("[\"sign\"]")));
        Assert.Equal(GoOn.Unsaid, GoOns.Of(Encoding.UTF8.GetBytes("{\"error\":\"not_askable\"}")));
    }

    [Fact]
    public async Task Five_stale_asks_this_hour_are_KIFFs_own_refusal()
    {
        using var key = new TestSigner();
        var sent = await AskFlow.AskAsync(Kept(ApprovalMode.Phone), AskService.Kiff, "POST", "/v1/me/mandates", Act, key, At,
            new Fake(Answer(429, "{\"error\":\"asks_stale\"}")));
        Assert.Equal(SentKind.Refused, sent.Kind);
        Assert.Equal(AskRefused.StaleCapped, sent.Refused);
    }

    [Fact]
    public async Task A_pause_carries_the_phone_KIFF_names_drawn_as_an_asks()
    {
        using var key = new TestSigner();
        var hidden = "{\"error\":\"asks_paused\",\"phone_name\":\"Pixel\u200B 9\",\"detail\":\"x\"}";
        var sent = await AskFlow.AskAsync(Kept(ApprovalMode.Phone), AskService.Kiff, "POST", "/v1/me/mandates", Act, key, At, new Fake(Answer(403, hidden)));
        Assert.Equal(AskRefused.Paused, sent.Refused);
        Assert.Equal("Pixel 9", sent.RefusedPhone);
        Assert.Equal(new string('x', 64) + "…", Asks.RefusedPhoneOf(403, Encoding.UTF8.GetBytes("{\"error\":\"asks_paused\",\"phone_name\":\"" + new string('x', 70) + "\"}")));
        Assert.Equal("Pixel 9", Asks.RefusedPhoneOf(403, Encoding.UTF8.GetBytes("{\"error\":\"no_phone_to_ask\",\"phone_name\":\"Pixel 9\"}")));
        // Only a pause and a phone that's signed out name it; any other refusal, a name that isn't text, or none at all, names none.
        Assert.Equal("", Asks.RefusedPhoneOf(403, Encoding.UTF8.GetBytes("{\"error\":\"view_only\",\"phone_name\":\"Pixel 9\"}")));
        Assert.Equal("", Asks.RefusedPhoneOf(403, Encoding.UTF8.GetBytes("{\"error\":\"asks_paused\",\"phone_name\":7}")));
        Assert.Equal("", Asks.RefusedPhoneOf(403, Encoding.UTF8.GetBytes("{\"error\":\"asks_paused\"}")));
        Assert.Equal("", Asks.RefusedPhoneOf(403, Encoding.UTF8.GetBytes("not json")));
    }

    [Fact]
    public async Task An_ask_that_didnt_get_there_failed()
    {
        using var key = new TestSigner();
        Assert.Equal(SentKind.Failed, (await AskFlow.AskAsync(Kept(ApprovalMode.Phone), AskService.Kiff, "POST", "/v1/me/mandates", Act, key, At, new Fake([null]))).Kind);
    }

    [Fact]
    public async Task Checking_reads_the_ask_again_and_only_its_own_answer_counts()
    {
        var asked = Asked.Read(Encoding.UTF8.GetBytes(Open))!;
        var kiff = new Fake(Answer(200, "{\"id\":\"ask_1\",\"status\":\"done\",\"created_at\":\"x\",\"expires_at\":\"2026-12-15T01:10:00Z\",\"ended_at\":\"z\"}"));
        var now = await AskFlow.CheckAsync(asked, kiff);
        Assert.Equal("/v1/me/asks/ask_1", Assert.Single(kiff.Read));
        Assert.Equal(CheckedKind.Now, now.Kind);
        Assert.True(now.Asked!.Status.IsOver());

        foreach (var (answer, kind) in new (AskAnswer?, CheckedKind)[]
                 {
                     (Answer(200, "{\"id\":\"ask_2\",\"status\":\"done\",\"expires_at\":\"2026-12-15T01:10:00Z\"}"), CheckedKind.Failed),
                     (Answer(200, "{\"id\":\"ask_1\"}"), CheckedKind.Failed),
                     (Answer(404, "{\"error\":\"not_found\"}"), CheckedKind.Failed),
                     (Answer(401, "{}"), CheckedKind.SignedOut),
                     (null, CheckedKind.Failed),
                 })
            Assert.Equal(kind, (await AskFlow.CheckAsync(asked, new Fake(answer))).Kind);

        // A word this app doesn't know is read, and waited on: never done.
        var unknown = await AskFlow.CheckAsync(asked, new Fake(Answer(200, "{\"id\":\"ask_1\",\"status\":\"signed\",\"expires_at\":\"2026-12-15T01:10:00Z\"}")));
        Assert.Equal(AskStatus.NotKnown, unknown.Asked!.Status);
        Assert.False(unknown.Asked.Status.IsOver());
        // An id that names another route is never read.
        var dots = new Fake();
        Assert.Equal(CheckedKind.Failed, (await AskFlow.CheckAsync(asked with { Id = ".." }, dots)).Kind);
        Assert.Empty(dots.Read);
    }

    /// <summary>
    /// Coach's tools step, asked of the phone (KIFF's <c>asks.Askable</c>): the batch at KIFF's gateway, only as the account's
    /// control server's tools with no key named twice (KIFF's <c>BatchAskable</c>). Any other batch KIFF refuses as not askable, so it's
    /// never sent.
    /// </summary>
    [Fact]
    public void Coachs_tools_step_is_asked_at_the_gateway_only_as_the_control_servers_tools()
    {
        var batch = "{\"connections\":[{\"name\":\"coach_read\",\"control\":true,\"url\":\"https://cloud.tafs.kiff.dev/mcp\"}]}";
        var r = JsonDocument.Parse(Ask.Of(AskService.Gateway, "POST", "/v1/connections/batch", Encoding.UTF8.GetBytes(batch))!.Body).RootElement;
        Assert.Equal("https://mcp.kiff.dev/v1/connections/batch", r.GetProperty("url").GetString());
        Assert.Equal(batch, r.GetProperty("body").GetString());
        foreach (var bad in new[]
        {
            "", "{}", "[]", "{\"connections\":[]}", "{\"connections\":[{\"name\":\"a\"}]}",
            "{\"connections\":[{\"name\":\"a\",\"control\":false}]}",
            "{\"connections\":[{\"name\":\"a\",\"control\":true},{\"name\":\"stripe\",\"url\":\"https://mcp.vendor.example\"}]}",
            "{\"connections\":[{\"name\":\"a\",\"control\":\"true\"}]}",
            "{\"connections\":[{\"name\":\"b\"}],\"connections\":[{\"name\":\"a\",\"control\":true}]}",
            "{\"connections\":[{\"name\":\"a\",\"control\":false,\"control\":true}]}",
            "{\"connections\":[{\"name\":\"a\",\"control\":true}]} {}",
        })
            Assert.True(Ask.Of(AskService.Gateway, "POST", "/v1/connections/batch", Encoding.UTF8.GetBytes(bad)) is null, bad);
    }
}
