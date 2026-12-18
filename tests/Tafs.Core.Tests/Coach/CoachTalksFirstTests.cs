using System.Text;
using System.Text.Json;
using Tafs.Core.Coach;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Ci;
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
        /// <summary>KIFF's answer to the draft: a claim secret, as to a session that approves, unless a test says otherwise.</summary>
        public string DraftAnswer = """{"id": "drf_1", "agent_id": "setup", "status": "confirmed", "claim_secret": "cs_1"}""";
        public byte[]? ClaimSent;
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
                return Task.FromResult((201, DraftAnswer));
            },
            body => { Did("claim"); ClaimSent = body; return Task.FromResult(CloudRead.Of(Read("""{"setup": {"id": "taf_coach"}}"""))); },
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

    /// <summary>
    /// A PC that approves nothing (a view session) starts Coach talking first too, since talking to Coach is no act
    /// (kiff/tafs docs/coach.md): tafs cloud's draft as served, signed by the device key with no Windows Hello. KIFF answers it
    /// with the claim sealed to tafs cloud, and that goes to <c>POST /v1/setup</c> exactly as it came, never opened here.
    /// </summary>
    [Fact]
    public async Task A_view_session_talks_first_and_sends_KIFF_s_sealed_claim_as_it_came()
    {
        const string sealedClaim = "kid1.c2VhbGVkLWJ5LWtpZmYtZm9yLXRhZnMtY2xvdWQ";
        var stubs = new Stubs(Served)
        {
            DraftAnswer = """{"id": "drf_1", "agent_id": "setup", "status": "confirmed", "sealed_claim": "kid1.c2VhbGVkLWJ5LWtpZmYtZm9yLXRhZnMtY2xvdWQ"}""",
        };
        var started = await stubs.Run(Session(ApprovalMode.View));
        Assert.Equal(StartOutcome.Started, started.Outcome);
        Assert.True(started.TalkedFirst);
        Assert.Equal(["read", "sign with the device key", "draft", "claim"], stubs.Calls);
        Assert.Equal($$"""{"draft_id":"drf_1","sealed_claim":"{{sealedClaim}}"}""", Encoding.UTF8.GetString(stubs.ClaimSent!));
        // A session that approves still sends its claim secret, and never a sealed claim.
        var key = new Stubs(Served);
        Assert.True((await key.Run(Session(ApprovalMode.Key))).TalkedFirst);
        Assert.Equal("""{"draft_id":"drf_1","claim_secret":"cs_1"}""", Encoding.UTF8.GetString(key.ClaimSent!));
    }

    /// <summary>Both a claim secret and a sealed claim, or neither, isn't KIFF's answer: nothing is claimed, for any session.</summary>
    [Theory]
    [InlineData("""{"id": "drf_1", "claim_secret": "cs_1", "sealed_claim": "kid1.c2VhbGVk"}""")]
    [InlineData("""{"id": "drf_1"}""")]
    [InlineData("""{"id": "drf_1", "claim_secret": "", "sealed_claim": ""}""")]
    [InlineData("""{"id": "drf_1", "sealed_claim": 7}""")]
    [InlineData("""{"sealed_claim": "kid1.c2VhbGVk"}""")]
    public async Task Both_claims_or_neither_claims_nothing(string answer)
    {
        foreach (var mode in new[] { ApprovalMode.View, ApprovalMode.Key })
        {
            var stubs = new Stubs(Served) { DraftAnswer = answer };
            var started = await stubs.Run(Session(mode));
            Assert.Equal(StartOutcome.Failed, started.Outcome);
            Assert.Contains(En.Get("kiff.kiff_did_not_answer_expected"), started.Why);
            Assert.DoesNotContain("claim", stubs.Calls);
        }
    }

    /// <summary>
    /// Start's own way, behind Windows Hello, is a passkey session's, which KIFF answers with a claim secret: a sealed claim there
    /// isn't KIFF's answer to it, so nothing is claimed.
    /// </summary>
    [Fact]
    public async Task Start_s_own_way_never_sends_a_sealed_claim()
    {
        var stubs = new Stubs("""{"setup": null, "tools": null}""") { DraftAnswer = """{"id": "drf_1", "sealed_claim": "kid1.c2VhbGVk"}""" };
        var started = await stubs.Run(Session(ApprovalMode.Passkey, "AQI"), planqueReady: true);
        Assert.False(started.Started);
        Assert.DoesNotContain("claim", stubs.Calls);
    }

    /// <summary>
    /// A view session that isn't offered talks-first keeps the start as before: tafs cloud offers it only while it holds the key
    /// KIFF seals to, and without it Start says this PC can't approve, reading and sending nothing past tafs cloud's read.
    /// </summary>
    [Fact]
    public async Task A_view_session_not_offered_talks_first_starts_nothing()
    {
        var view = new Stubs("""{"setup": null, "tools": null}""");
        var started = await view.Run(Session(ApprovalMode.View));
        Assert.Equal(StartOutcome.CantApprove, started.Outcome);
        Assert.Equal(["read"], view.Calls);
    }

    /// <summary>A session with no device key to sign can't talk first: nothing is read or sent.</summary>
    [Fact]
    public async Task A_session_with_no_device_signer_starts_nothing()
    {
        foreach (var mode in new[] { ApprovalMode.View, ApprovalMode.Key })
        {
            var unsigned = new Stubs(Served) { Devices = false };
            Assert.Equal(StartOutcome.CantApprove, (await unsigned.Run(Session(mode))).Outcome);
            Assert.Empty(unsigned.Calls);
        }
    }

    /// <summary>
    /// tafs cloud's <c>approves_here: false</c>, a JSON false only, says Coach's tools are another device's: the row is the app's
    /// own "approve on another device" line, with no Give. Missing, true or anything else reads as before.
    /// </summary>
    [Theory]
    [InlineData("false", false)]
    [InlineData("true", true)]
    [InlineData("\"false\"", true)]
    [InlineData("0", true)]
    [InlineData("null", true)]
    [InlineData(null, true)]
    public void Tools_given_elsewhere_only_when_tafs_cloud_says_false(string? flag, bool here)
    {
        var field = flag is null ? "" : $"\"approves_here\": {flag}, ";
        var tools = CoachTools.Read(Read("{\"setup\": {\"id\": \"taf_coach\"}, \"tools\": {" + field
            + "\"talks_first\": true, \"state\": \"to_give\", \"connect\": {\"body\": {\"connections\": []}, \"lines\": [\"Watch your tafs\"]}}}"))!;
        Assert.Equal(here, tools.ApprovesHere);
        Assert.Equal(here ? null : En.Get("approval.device_can_not_approve_approve"), tools.ElsewhereLine(En));
        // Given, there's no line either way.
        var given = CoachTools.Read(Read("{\"setup\": {\"id\": \"taf_coach\"}, \"tools\": {\"approves_here\": false, \"state\": \"given\"}}"))!;
        Assert.Null(given.ElsewhereLine(En));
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

    [Fact]
    public void The_tools_asks_step_is_drawn_again_without_reusing_an_element_its_last_draw_still_holds()
    {
        // Each draw builds a new body; the ask's line and wait text move into it, taken out of the last one first, so a second
        // draw (Give) can't throw before anything is sent.
        var tools = App("CoachPanel.Tools.cs");
        Assert.Contains("PlaceAt(body, 1, line);", tools);
        Assert.Contains("PlaceAt(body, 2, wait);", tools);
        Assert.DoesNotContain("body.Children.Insert(1, line)", tools);
        Assert.Contains("if (e.Parent is Panel before) before.Children.Remove(e);", tools);
    }

    static string App(string file) => File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file));

    /// <summary>
    /// The app builds on CI only, so its wiring is read here: Send in the talks-first box starts Coach for any session, a view
    /// session too, and its box shows only when tafs cloud serves the talks-first start; tools another device gives are the
    /// "approve on another device" line, which opens nothing.
    /// </summary>
    [Fact]
    public void The_app_lets_any_session_talk_first_and_draws_tools_given_elsewhere_as_a_line()
    {
        var main = App("MainWindow.xaml.cs");
        Assert.Contains("CoachMode.TalkFirst = () => StartCoachAsync(session, talksFirstOnly: true);", main);
        Assert.DoesNotContain("session.Mode == ApprovalMode.Key\n            ? () => StartCoachAsync(session, talksFirstOnly: true)", main);
        // Start's own way, behind Windows Hello, stays a passkey session's.
        Assert.Contains("CoachMode.StartCoach = Tafs.Core.Coach.CoachStart.MayStart(session) ? shown => StartCoachAsync(session, shown) : null;", main);
        Assert.Contains("talksFirst = coach is null && TalkFirst is not null && served is { TalksFirstStartable: true };", App("CoachPanel.xaml.cs"));
        var tools = App("CoachPanel.Tools.cs");
        Assert.Contains("var elsewhere = tools?.ElsewhereLine(App.Words, mayAsk);", tools);
        Assert.Contains("ToolsRow.IsEnabled = elsewhere is null;", tools);
        Assert.Contains("if (tools is not { ToGive: true, ApprovesHere: true } shown || GiveTools is not { } give) return;", tools);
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
