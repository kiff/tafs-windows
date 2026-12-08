using System.Text;
using System.Text.Json;
using Tafs.Core.Coach;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// Coach talks before its own Cards (design/coach-talks-first-mockup): tafs cloud's start is Coach's agent alone, sent as
/// served, signed by the device key with no Windows Hello, then claimed; anything more than that exact draft isn't this.
/// </summary>
[Part("approvals")]
public class CoachTalksFirstTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    /// <summary>tafs cloud's talks-first start, as its handler serves it (<c>coachTalksFirst</c>).</summary>
    const string Served = """
        {"setup": null, "start": {"state": "to_give", "scheme": "kiff.request.v1", "agent_id": "setup", "talks_first": true,
         "requests": [{"id": "draft", "method": "POST", "path": "/v1/me/agent-drafts",
                       "body": {"agent_id": "setup", "label": "Coach", "no_tools": true}}]}}
        """;

    static KeptSession Session(ApprovalMode mode, string? passkey = null) =>
        new KeptSession("api.kiff.dev", "token", "t_01", "s1", "dev_pc01", mode, DateTimeOffset.MaxValue, "k") { PasskeyId = passkey };

    static JsonElement Read(string json) => JsonDocument.Parse(json).RootElement.Clone();

    static FirstStart Start(string json) => FirstStart.Read(Read(json))!;

    /// <summary>Every call Start makes, in order; the device key's signature, and whatever else would be asked.</summary>
    sealed class Stubs(string setup)
    {
        public readonly List<string> Calls = [];
        public byte[]? DraftSent;
        public (string, string) Signature;
        public bool Devices = true;
        public bool TalksFirstOnly;
        public string? SignOutAfter;
        bool current = true;

        void Did(string call)
        {
            Calls.Add(call);
            if (call == SignOutAfter) current = false;
        }

        public StartCalls Calls_() => new(
            () => { Did("read"); return Task.FromResult(CloudRead.Of(Read(setup))); },
            (_, _) => { Did("hello"); return Task.CompletedTask; },
            (body, at) => { Did("sign draft with the passkey"); return Task.FromResult(("KIFF-Passkey-Assertion", "passkey")); },
            (_, _, _) => { Did("sign together"); return Task.FromResult(("KIFF-Passkey-Assertion", "b", "d")); },
            () => { Did("enrol"); return Task.FromResult(new EnrolResult(EnrolOutcome.Enrolled)); },
            (_, _) => { Did("batch"); return Task.FromResult((200, "{}")); },
            (body, signature) =>
            {
                Did("draft");
                (DraftSent, Signature) = (body, signature);
                return Task.FromResult((201, """{"id": "drf_1", "agent_id": "setup", "status": "confirmed", "claim_secret": "cs_1"}"""));
            },
            _ => { Did("claim"); return Task.FromResult(CloudRead.Of(Read("""{"setup": {"id": "taf_coach"}}"""))); },
            () => "2026-12-08T18:00:00.123Z",
            () => current,
            () => { Did("alerts"); return Task.CompletedTask; })
        {
            SignDevice = Devices
                ? (body, at) => { Did("sign with the device key"); return Task.FromResult(("KIFF-Device-Signature", $"device {Encoding.UTF8.GetString(body)} at {at}")); }
                : null,
            Mcp = "https://tafs.test/v1/mcp",
            TalksFirstOnly = TalksFirstOnly,
        };

        public Task<StartResult> Run(KeptSession session, bool planqueReady = false) =>
            CoachStart.StartAsync(En, session, planqueReady, Calls_());
    }

    /// <summary>The served start is exactly the agent-alone draft, so this PC may send it with its device key.</summary>
    [Fact]
    public void Tafs_cloud_s_served_start_is_startable_talking_first()
    {
        var start = Start(Served);
        Assert.True(start.TalksFirst);
        Assert.True(start.TalksFirstStartable);
        // It carries no Card, so it's never the start that asks for Windows Hello.
        Assert.False(start.Startable);
    }

    /// <summary>
    /// A key session, which can't approve here, still starts Coach talking first: tafs cloud's draft exactly as served, signed by
    /// the device key with no Windows Hello, then claimed. No planque, no alerts, no passkey.
    /// </summary>
    [Fact]
    public async Task A_key_session_starts_Coach_talking_first_with_the_device_key_alone()
    {
        var stubs = new Stubs(Served);
        var started = await stubs.Run(Session(ApprovalMode.Key));
        Assert.Equal(StartOutcome.Started, started.Outcome);
        Assert.Equal("taf_coach", started.Coach);
        Assert.True(started.TalkedFirst);
        Assert.Equal(["read", "sign with the device key", "draft", "claim"], stubs.Calls);
        Assert.Equal("""{"agent_id": "setup", "label": "Coach", "no_tools": true}""", Encoding.UTF8.GetString(stubs.DraftSent!));
        Assert.Equal(("KIFF-Device-Signature", """device {"agent_id": "setup", "label": "Coach", "no_tools": true} at 2026-12-08T18:00:00.123Z"""),
            stubs.Signature);
    }

    /// <summary>A passkey session talks first the same way: the device key, never Windows Hello, for a draft that grants nothing.</summary>
    [Fact]
    public async Task A_passkey_session_talks_first_with_no_Windows_Hello()
    {
        var stubs = new Stubs(Served);
        Assert.True((await stubs.Run(Session(ApprovalMode.Passkey, "AQI"))).TalkedFirst);
        Assert.Equal(["read", "sign with the device key", "draft", "claim"], stubs.Calls);
    }

    /// <summary>A view session is refused every draft by KIFF, and a session with no device key to sign can't: nothing is read or sent.</summary>
    [Fact]
    public async Task A_view_session_or_one_with_no_device_signer_starts_nothing()
    {
        var view = new Stubs(Served);
        Assert.Equal(StartOutcome.CantApprove, (await view.Run(Session(ApprovalMode.View))).Outcome);
        Assert.Empty(view.Calls);

        var unsigned = new Stubs(Served) { Devices = false };
        Assert.Equal(StartOutcome.CantApprove, (await unsigned.Run(Session(ApprovalMode.Key))).Outcome);
        Assert.Empty(unsigned.Calls);
    }

    /// <summary>Signed out once the device key signed: nothing is sent.</summary>
    [Fact]
    public async Task Signed_out_after_the_device_key_signed_sends_nothing()
    {
        var stubs = new Stubs(Served) { SignOutAfter = "sign with the device key" };
        Assert.Equal(StartOutcome.Cancelled, (await stubs.Run(Session(ApprovalMode.Key))).Outcome);
        Assert.Equal(["read", "sign with the device key"], stubs.Calls);
    }

    /// <summary>
    /// The near misses, as the iPhone's: anything but that exact draft isn't sent with the device key. A key session then starts
    /// nothing; a passkey session goes the usual way, behind Windows Hello.
    /// </summary>
    public static TheoryData<string, string> NearMisses => new()
    {
        { "the switch off", Served.Replace(", \"talks_first\": true", "") },
        { "talks_first false", Served.Replace("\"talks_first\": true", "\"talks_first\": false") },
        { "talks_first a string", Served.Replace("\"talks_first\": true", "\"talks_first\": \"true\"") },
        { "talks_first a number", Served.Replace("\"talks_first\": true", "\"talks_first\": 1") },
        { "no_tools a number", Served.Replace("\"no_tools\": true", "\"no_tools\": 1") },
        { "no_tools false", Served.Replace("\"no_tools\": true", "\"no_tools\": false") },
        { "no_tools missing", Served.Replace(", \"no_tools\": true", "") },
        { "state given", Served.Replace("\"to_give\"", "\"given\"") },
        { "the pair's scheme", Served.Replace("kiff.request.v1", "kiff.requests.v1") },
        { "another agent", Served.Replace("\"agent_id\": \"setup\", \"talks_first\"", "\"agent_id\": \"other\", \"talks_first\"") },
        { "a draft for another agent", Served.Replace("{\"agent_id\": \"setup\", \"label\"", "{\"agent_id\": \"other\", \"label\"") },
        { "a Card in the body", Served.Replace("\"no_tools\": true}", "\"no_tools\": true, \"cards\": [{\"card_id\": \"c1\"}]}") },
        { "another key in the body", Served.Replace("\"no_tools\": true}", "\"no_tools\": true, \"scopes\": []}") },
        { "a key said twice", Served.Replace("\"no_tools\": true}", "\"no_tools\": true, \"agent_id\": \"setup\"}") },
        { "a key in another case, which KIFF's decoder folds", Served.Replace("\"no_tools\": true}", "\"no_tools\": true, \"No_Tools\": false}") },
        { "the label not words", Served.Replace("\"label\": \"Coach\"", "\"label\": 7") },
        { "KIFF's Card words", Served.Replace("\"body\":", "\"cards\": [{\"title\": \"Coach's tools\"}], \"body\":") },
        { "a card title", Served.Replace("\"body\":", "\"card_title\": \"Coach\", \"body\":") },
        { "to the gateway", Served.Replace("\"body\":", "\"gateway\": true, \"body\":") },
        { "another path", Served.Replace("/v1/me/agent-drafts", "/v1/me/agents") },
        { "another method", Served.Replace("\"POST\"", "\"PUT\"") },
        { "a second request", Served.Replace("}}]}}", "}}, {\"id\": \"connect\", \"method\": \"POST\", \"path\": \"/v1/connections/batch\", \"gateway\": true, \"body\": {}}]}}") },
        { "a second request this PC can't read", Served.Replace("}}]}}", "}}, {\"id\": \"connect\"}]}}") },
        { "Coach already there", Served.Replace("\"setup\": null", "\"setup\": {\"id\": \"taf_coach\"}") },
    };

    [Theory]
    [MemberData(nameof(NearMisses))]
    public async Task Anything_but_the_exact_draft_is_never_sent_with_the_device_key(string why, string setup)
    {
        // Each is a real change from the served start.
        Assert.NotEqual(Served, setup);
        Assert.False(FirstStart.Read(Read(setup)) is { TalksFirstStartable: true }, why);

        var key = new Stubs(setup);
        var keyStart = await key.Run(Session(ApprovalMode.Key));
        Assert.False(keyStart.TalkedFirst, why);
        Assert.DoesNotContain("sign with the device key", key.Calls);
        Assert.DoesNotContain("draft", key.Calls);

        var passkey = new Stubs(setup);
        Assert.False((await passkey.Run(Session(ApprovalMode.Passkey, "AQI"))).TalkedFirst, why);
        Assert.DoesNotContain("sign with the device key", passkey.Calls);
    }

    /// <summary>
    /// Send in the talks-first box starts only the talks-first way: when tafs cloud's read changed since the box was drawn (no
    /// start any more, the usual start, a Card step, Coach already there), nothing is signed or asked, for a key or a passkey
    /// session, and it comes back Changed to be read and drawn again. The served start still starts from Send.
    /// </summary>
    [Theory]
    [InlineData("""{"setup": null, "tools": null}""")]
    [InlineData("""{"setup": null, "start": {"state": "to_give", "scheme": "kiff.request.v1", "agent_id": "setup", "requests": [{"id": "draft", "method": "POST", "path": "/v1/me/agent-drafts", "cards": [{"title": "Coach's tools"}], "body": {"agent_id": "setup", "label": "Coach", "cards": []}}]}}""")]
    [InlineData("""{"setup": {"id": "taf_coach"}, "tools": null}""")]
    [InlineData(Served + " ")]
    public async Task Send_starts_only_the_talks_first_way_and_a_changed_read_signs_nothing(string changed)
    {
        foreach (var session in new[] { Session(ApprovalMode.Key), Session(ApprovalMode.Passkey, "AQI") })
        {
            var stubs = new Stubs(changed) { TalksFirstOnly = true };
            var started = await stubs.Run(session);
            if (changed.Trim() == Served.Trim())
            {
                Assert.True(started.TalkedFirst);
                continue;
            }
            Assert.Equal(StartOutcome.Changed, started.Outcome);
            Assert.Equal(["read"], stubs.Calls);
        }
    }

    /// <summary>Coach's box stays open while its tools are to give only when tafs cloud's read says <c>talks_first: true</c>, a JSON true.</summary>
    [Theory]
    [InlineData("true", false)]
    [InlineData("\"true\"", true)]
    [InlineData("1", true)]
    [InlineData("false", true)]
    [InlineData(null, true)]
    public void Coach_s_box_stays_open_only_when_the_read_says_it_talked_first(string? flag, bool locks)
    {
        var field = flag is null ? "" : $"\"talks_first\": {flag}, ";
        var tools = CoachTools.Read(Read("{\"setup\": {\"id\": \"taf_coach\"}, \"tools\": {" + field
            + "\"state\": \"to_give\", \"connect\": {\"body\": {\"connections\": []}, \"lines\": [\"Watch your tafs\"]}}}"))!;
        Assert.True(tools.ToGive);
        Assert.Equal(locks, tools.LocksBox);
    }
}
