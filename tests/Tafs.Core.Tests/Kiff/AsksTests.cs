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
    [InlineData("POST", "/v1/me/agent-drafts/d_1/confirm", "https://api.kiff.dev/v1/me/agent-drafts/d_1/confirm")]
    [InlineData("POST", "/v1/me/mandates", "https://api.kiff.dev/v1/me/mandates")]
    [InlineData("POST", "/v1/me/mandates/m-2/extra-room", "https://api.kiff.dev/v1/me/mandates/m-2/extra-room")]
    [InlineData("POST", "/v1/tafs/notes/versions/3/switch", "https://cloud.tafs.kiff.dev/v1/tafs/notes/versions/3/switch")]
    [InlineData("POST", "/v1/tafs/notes/versions/12/go-back", "https://cloud.tafs.kiff.dev/v1/tafs/notes/versions/12/go-back")]
    [InlineData("POST", "/v1/tafs/notes/versions/1/live", "https://cloud.tafs.kiff.dev/v1/tafs/notes/versions/1/live")]
    [InlineData("POST", "/v1/tafs/notes/trial/install", "https://cloud.tafs.kiff.dev/v1/tafs/notes/trial/install")]
    public void Each_askable_act_is_asked_as_its_exact_request_on_its_own_host(string method, string path, string url)
    {
        var body = Encoding.UTF8.GetBytes("{\"why\":\"tidy \\\"notes\\\" — é\"}");
        var ask = Ask.Of(method, path, body)!;
        var r = Read(ask);
        Assert.Equal(["method", "url", "body"], r.EnumerateObject().Select(p => p.Name));
        Assert.Equal(method, r.GetProperty("method").GetString());
        Assert.Equal(url, r.GetProperty("url").GetString());
        Assert.Equal(Encoding.UTF8.GetString(body), r.GetProperty("body").GetString());
    }

    [Fact]
    public void Every_never_askable_route_is_never_asked_even_where_another_list_would_match()
    {
        foreach (var route in Asks.NeverAskable)
        {
            var path = route.Path.Replace("{id}", "x1").Replace("{subject}", "s1");
            Assert.Null(Asks.ServiceOf(route.Method, path));
            Assert.Null(Ask.Of(route.Method, path, Empty));
        }
    }

    [Theory]
    [InlineData("GET", "/v1/me/mandates")]
    [InlineData("PUT", "/v1/me/mandates")]
    [InlineData("POST", "/v1/me/mandates/")]
    [InlineData("POST", "/v1/me/mandates?x=1")]
    [InlineData("POST", "/v1/me/mandates#x")]
    [InlineData("POST", "/v1/me//mandates")]
    [InlineData("POST", "/v1/me/./mandates")]
    [InlineData("POST", "/v1/me/mandates/../pairings")]
    [InlineData("POST", "/v1/me/mandates/../extra-room")]
    [InlineData("POST", "/v1/me/mandates/./extra-room")]
    [InlineData("POST", "/v1/tafs/../versions/3/switch")]
    [InlineData("POST", "/v1/me/mandates/%2e%2e/extra-room")]
    [InlineData("POST", "/v1/me/mandates/a\\b/extra-room")]
    [InlineData("POST", "/v2/me/mandates")]
    [InlineData("POST", "v1/me/mandates")]
    [InlineData("POST", "/v1/tafs/notes/versions/03/switch")]
    [InlineData("POST", "/v1/tafs/notes/versions/0/switch")]
    [InlineData("POST", "/v1/tafs/notes/versions/-1/switch")]
    [InlineData("POST", "/v1/tafs/notes/versions/1.0/switch")]
    [InlineData("POST", "/v1/tafs/notes/versions/x/switch")]
    [InlineData("POST", "/v1/tafs/no tes/versions/3/switch")]
    [InlineData("POST", "/v1/tafs/notes/versions/3/delete")]
    [InlineData("POST", "/v1/me/devices/d1")]
    public void Anything_off_the_list_or_not_plain_is_never_asked(string method, string path)
    {
        Assert.Null(Asks.ServiceOf(method, path));
        Assert.Null(Ask.Of(method, path, Empty));
    }

    [Fact]
    public void An_id_is_1_to_128_url_safe_characters()
    {
        Assert.NotNull(Ask.Of("POST", "/v1/me/mandates/" + new string('a', 128) + "/extra-room", Empty));
        Assert.Null(Ask.Of("POST", "/v1/me/mandates/" + new string('a', 129) + "/extra-room", Empty));
        Assert.NotNull(Ask.Of("POST", "/v1/me/mandates/A.b_c~d-9/extra-room", Empty));
        Assert.Null(Ask.Of("POST", "/v1/me/mandates/é/extra-room", Empty));
    }

    [Fact]
    public void A_body_that_isnt_text_or_is_too_long_is_never_asked()
    {
        Assert.Null(Ask.Of("POST", "/v1/me/mandates", [0xC3, 0x28]));
        Assert.Null(Ask.Of("POST", "/v1/me/mandates", new byte[Asks.MaxBody + 1]));
        var most = Encoding.UTF8.GetBytes(new string('a', Asks.MaxBody));
        Assert.NotNull(Ask.Of("POST", "/v1/me/mandates", most));
    }

    [Fact]
    public void A_body_within_its_limit_whose_escaped_ask_is_too_long_is_never_asked()
    {
        // Each quote doubles when escaped: a whole body of them is within MaxBody, but the ask isn't within MaxAsk.
        var quotes = Encoding.UTF8.GetBytes(new string('"', Asks.MaxBody));
        Assert.Null(Ask.Of("POST", "/v1/me/mandates", quotes));
        Assert.True(Ask.Of("POST", "/v1/me/mandates", new byte[] { (byte)'"' })!.Body.Length <= Asks.MaxAsk);
    }

    [Fact]
    public void The_ask_body_is_a_copy()
    {
        var ask = Ask.Of("POST", "/v1/me/mandates", Empty)!;
        ask.Body[0] = (byte)'x';
        Assert.Equal((byte)'{', ask.Body[0]);
    }

    [Fact]
    public async Task The_device_key_signs_the_ask_for_asks_and_never_the_act_itself()
    {
        using var key = new TestSigner();
        var act = Encoding.UTF8.GetBytes("{\"max\":5}");
        var ask = Ask.Of("POST", "/v1/me/mandates", act)!;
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
        var ask = Ask.Of("POST", "/v1/me/mandates", Empty)!;
        Assert.Null(await ask.SignAsync("", key, "2026-12-15T01:00:00Z"));
        Assert.Null(await ask.SignAsync("t1", key, ""));
    }

    [Fact]
    public void Only_a_phone_session_with_a_tenant_may_ask()
    {
        Assert.True(Asks.MayAsk(Kept(ApprovalMode.Phone)));
        Assert.False(Asks.MayAsk(Kept(ApprovalMode.Phone, tenant: "")));
        Assert.False(Asks.MayAsk(Kept(ApprovalMode.Phone, device: null)));
        Assert.False(Asks.MayAsk(Kept(ApprovalMode.Phone, device: "")));
        Assert.False(Asks.MayAsk(Kept(ApprovalMode.View)));
        Assert.False(Asks.MayAsk(Kept(ApprovalMode.Key)));
        Assert.False(Asks.MayAsk(Kept(ApprovalMode.Passkey)));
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
    [InlineData("signed", AskStatus.NotKnown, false)]
    [InlineData(null, AskStatus.NotKnown, false)]
    public void A_status_word_this_app_doesnt_know_waits_on(string? word, AskStatus status, bool over)
    {
        Assert.Equal(status, Asks.StatusOf(word));
        Assert.Equal(over, status.IsOver());
    }

    [Fact]
    public void KIFFs_answer_is_read_and_its_path_never_names_another_route()
    {
        var asked = Asked.Read(Encoding.UTF8.GetBytes("{\"id\":\"ask_1\",\"status\":\"open\",\"expires_at\":\"2026-12-15T01:10:00Z\"}"))!;
        Assert.Equal(new Asked("ask_1", AskStatus.Open, "2026-12-15T01:10:00Z"), asked);
        Assert.Equal("/v1/me/asks/ask_1", asked.ReadPath);
        Assert.Equal("/v1/me/asks/a%2Fb", new Asked("a/b", AskStatus.Open, "").ReadPath);
        Assert.Null(new Asked("..", AskStatus.Open, "").ReadPath);
        Assert.Null(new Asked(".", AskStatus.Open, "").ReadPath);
        foreach (var bad in new[] { "{\"status\":\"open\"}", "{\"id\":\"a\"}", "{\"id\":\"\",\"status\":\"open\"}", "[]", "nope", "{\"id\":1,\"status\":\"open\"}" })
            Assert.Null(Asked.Read(Encoding.UTF8.GetBytes(bad)));
    }

    [Theory]
    [InlineData(409, "{\"error\":\"ask_open\"}", AskRefused.AskOpen)]
    [InlineData(403, "{\"error\":\"asks_paused\"}", AskRefused.Paused)]
    [InlineData(403, "{\"error\":\"view_only\"}", AskRefused.ViewOnly)]
    [InlineData(400, "{\"error\":\"not_askable\"}", AskRefused.NotAskable)]
    [InlineData(503, "{\"error\":\"ask_unavailable\"}", AskRefused.Unavailable)]
    [InlineData(503, "down", AskRefused.Unavailable)]
    [InlineData(403, "{\"error\":\"ask_open\"}", AskRefused.Other)]
    [InlineData(400, "{\"error\":\"invalid_request\"}", AskRefused.Other)]
    [InlineData(500, "", AskRefused.Other)]
    public void Why_KIFF_didnt_take_an_ask_is_read_by_status_and_word(int status, string body, AskRefused why) =>
        Assert.Equal(why, Asks.RefusedOf(status, Encoding.UTF8.GetBytes(body)));
}
