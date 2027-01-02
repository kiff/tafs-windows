using System.Text;
using System.Text.Json;
using Tafs.Core.Approvals;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Taf;

/// <summary>Install this version and the dial's changes, as the iPad's useVersion, changeKnob and adjustKnob.</summary>
[Part("record")]
public class TafSwitchTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static CloudRead Answer(string json) => CloudRead.Of(JsonDocument.Parse(json).RootElement);

    sealed class Calls
    {
        public List<string> Said { get; } = [];
        public Dictionary<string, CloudRead> Cloud { get; } = [];
        public string Draft { get; set; } = """{"id":"d_3","agent_id":"rae-k3f9","status":"draft","version":"v7"}""";
        public (int, string) Confirmed { get; set; } = (200, """{"id":"d_3","agent_id":"rae-k3f9","status":"confirmed","version":"v7"}""");
        public Exception? SignFails { get; set; }

        public SwitchCalls Make() => new(new TrialCalls(
            (method, path, body) =>
            {
                Said.Add($"{method} {path}");
                return Task.FromResult(Cloud.TryGetValue($"{method} {path}", out var a) ? a : Answer("""{"ok": true}"""));
            },
            path => { Said.Add("KIFF GET " + path); return Task.FromResult(Answer(Draft)); },
            (path, body) =>
            {
                Said.Add("sign " + path);
                return SignFails is { } e ? Task.FromException<(string, string)>(e) : Task.FromResult(("KIFF-Passkey-Assertion", "a"));
            },
            (path, body, signature) => { Said.Add("KIFF POST " + path); return Task.FromResult(Confirmed); },
            path => Task.FromResult((200, "{}")), () => true, e => e.Message,
            (path, body, signature) =>
            {
                Said.Add($"POST {path} {Encoding.UTF8.GetString(body)} {signature.Header}");
                return Task.FromResult(Cloud.TryGetValue($"POST {path}", out var a) ? a : Answer("""{"ok": true}"""));
            }));
    }

    /// <summary>The Card the owner read: d_3 at v7.</summary>
    static readonly Tafs.Core.Approvals.AgentDraft Shown = new("d_3", "rae-k3f9", "draft", "v7");

    static Calls WithCard()
    {
        var calls = new Calls();
        calls.Cloud["POST /v1/tafs/t1/versions/3/switch"] = Answer("""{"switching": {"n": 3, "draft": "d_3", "at": "2026-11-17T01:00:00Z"}}""");
        return calls;
    }

    [Fact]
    public async Task A_version_with_a_Card_is_begun_its_Card_confirmed_then_made_live()
    {
        var calls = WithCard();
        Assert.Equal(new SwitchResult(true), await TafSwitch.InstallAsync(En, "t1", "Rae", 3, Shown, calls.Make()));
        Assert.Equal(["POST /v1/tafs/t1/versions/3/switch", "KIFF GET /v1/me/agent-drafts/d_3", "sign /v1/me/agent-drafts/d_3/confirm",
            "KIFF POST /v1/me/agent-drafts/d_3/confirm", "POST /v1/tafs/t1/versions/3/live"], calls.Said);
        Assert.Equal("""{"redraft":false,"stop_blocking":true}""", Encoding.UTF8.GetString(TafSwitch.Body(false, true)));
    }

    [Fact]
    public async Task A_version_with_no_Card_is_installed_signed_over_the_request_itself()
    {
        var calls = new Calls();
        calls.Cloud["POST /v1/tafs/t1/versions/2/switch"] = Answer("""{"switching": {"n": 2, "at": "2026-11-17T01:00:00Z"}}""");
        Assert.True((await TafSwitch.InstallAsync(En, "t1", "Rae", 2, null, calls.Make())).Live);
        // The passkey asserts over POST …/live and its exact body, and that body is what's sent, with the assertion.
        Assert.Equal(["POST /v1/tafs/t1/versions/2/switch", "sign /v1/tafs/t1/versions/2/live",
            "POST /v1/tafs/t1/versions/2/live {} KIFF-Passkey-Assertion"], calls.Said);

        // Windows Hello closed: nothing is sent, and the switch it began is dropped.
        var closed = new Calls { SignFails = new OperationCanceledException() };
        closed.Cloud["POST /v1/tafs/t1/versions/2/switch"] = Answer("""{"switching": {"n": 2, "at": "2026-11-17T01:00:00Z"}}""");
        Assert.Equal(new SwitchResult(false), await TafSwitch.InstallAsync(En, "t1", "Rae", 2, null, closed.Make()));
        Assert.Equal("DELETE /v1/tafs/t1/switching", closed.Said[^1]);
        Assert.DoesNotContain(closed.Said, s => s.StartsWith("POST /v1/tafs/t1/versions/2/live", StringComparison.Ordinal));

        // The passkey refused: why, the switch dropped, nothing sent.
        var refused = new Calls { SignFails = new Tafs.Core.Approvals.PasskeyRefusedException("This PC's passkey isn't set up.") };
        refused.Cloud["POST /v1/tafs/t1/versions/2/switch"] = Answer("""{"switching": {"n": 2, "at": "2026-11-17T01:00:00Z"}}""");
        var result = await TafSwitch.InstallAsync(En, "t1", "Rae", 2, null, refused.Make());
        Assert.False(result.Live);
        Assert.Contains("This PC's passkey isn't set up.", result.Why);
        Assert.Equal("DELETE /v1/tafs/t1/switching", refused.Said[^1]);

        // tafs cloud refusing the signed install (with TAFS_SIGNED_VERSION on, a request it can't verify) says its words.
        var unsigned = new Calls();
        unsigned.Cloud["POST /v1/tafs/t1/versions/2/switch"] = Answer("""{"switching": {"n": 2, "at": "2026-11-17T01:00:00Z"}}""");
        unsigned.Cloud["POST /v1/tafs/t1/versions/2/live"] = new CloudRead(null, "Confirm it on a device that approves.", 403);
        Assert.Contains("Confirm it on a device that approves.", (await TafSwitch.InstallAsync(En, "t1", "Rae", 2, null, unsigned.Make())).Why);
    }

    [Fact]
    public async Task A_Card_changed_since_it_was_shown_is_shown_again_and_the_switch_dropped()
    {
        var calls = WithCard();
        calls.Draft = """{"id":"d_3","agent_id":"rae-k3f9","status":"draft","version":"v8"}""";
        var result = await TafSwitch.InstallAsync(En, "t1", "Rae", 3, Shown, calls.Make());
        Assert.Equal("v8", result.Changed!.Version);
        Assert.DoesNotContain(calls.Said, s => s.StartsWith("sign", StringComparison.Ordinal));
        Assert.Equal("DELETE /v1/tafs/t1/switching", calls.Said[^1]);

        // Begun again, another draft at the same version: not the one read, so never signed.
        var other = new Calls();
        other.Cloud["POST /v1/tafs/t1/versions/3/switch"] = Answer("""{"switching": {"n": 3, "draft": "d_9", "at": "2026-11-17T01:00:00Z"}}""");
        other.Draft = """{"id":"d_9","agent_id":"rae-k3f9","status":"draft","version":"v7"}""";
        Assert.Equal("d_9", (await TafSwitch.InstallAsync(En, "t1", "Rae", 3, Shown, other.Make())).Changed!.Id);
        Assert.DoesNotContain(other.Said, s => s.StartsWith("sign", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_Card_KIFF_says_moved_on_is_drafted_again()
    {
        var calls = WithCard();
        calls.Confirmed = (409, """{"error": "a Card changed", "code": "card_revised"}""");
        var result = await TafSwitch.InstallAsync(En, "t1", "Rae", 3, Shown, calls.Make());
        Assert.True(result.Stale);
        Assert.Equal("Version 3's Card is out of date: a Card changed since it was drafted. Draft it again, then read it before you approve.", result.Why);
        Assert.DoesNotContain(calls.Said, s => s.EndsWith("/live", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_run_in_the_way_says_so_in_tafs_cloud_s_words()
    {
        var calls = new Calls();
        calls.Cloud["POST /v1/tafs/t1/versions/3/switch"] = CloudRead.Refused(En, 409, """{"error": "busy", "words": "Rae is waiting on you for a refund."}""");
        var begun = await TafSwitch.BeginAsync(En, "t1", 3, false, false, calls.Make().Calls);
        Assert.Equal(new SwitchBegun(null, "Rae is waiting on you for a refund.", Blocked: true), begun);
    }

    [Fact]
    public async Task A_switch_that_stopped_a_waiting_task_names_it_in_tafs_cloud_s_words()
    {
        var calls = new Calls();
        calls.Cloud["POST /v1/tafs/t1/versions/3/switch"] = Answer("""
            {"switching": {"n": 3, "draft": null, "at": "2026-11-23T04:20:00Z"},
             "stopped": [{"run": "r1", "session": "s1"}, {"run": "r2"}, 7],
             "words": " The task that was waiting on your answer was stopped, and its message didn't run. "}
            """);
        var begun = await TafSwitch.BeginAsync(En, "t1", 3, false, true, calls.Make().Calls);
        Assert.Equal(3, begun.Switch!.N);
        Assert.Equal([new StoppedRun("r1", "s1")], begun.Stopped);
        Assert.Equal("The task that was waiting on your answer was stopped, and its message didn't run.", begun.StoppedWords);
        // Nothing waiting stopped: no words, even if some are sent.
        calls.Cloud["POST /v1/tafs/t1/versions/3/switch"] = Answer("""{"switching": {"n": 3}, "words": "x"}""");
        var quiet = await TafSwitch.BeginAsync(En, "t1", 3, false, true, calls.Make().Calls);
        Assert.Empty(quiet.Stopped);
        Assert.Null(quiet.StoppedWords);
    }

    [Fact]
    public void Retry_sends_the_owner_s_last_message_of_a_stopped_session_and_nothing_when_none_is_loaded()
    {
        var at = new DateTimeOffset(2026, 11, 23, 4, 0, 0, TimeSpan.Zero);
        Tafs.Core.Coach.ChatMessage M(Tafs.Core.Coach.ChatFrom from, string text, string session, int s) => new(at.AddSeconds(s), from, false, text, session);
        var messages = new[]
        {
            M(Tafs.Core.Coach.ChatFrom.Owner, "Refund Ana", "s1", 1),
            M(Tafs.Core.Coach.ChatFrom.Taf, "On it", "s1", 2),
            M(Tafs.Core.Coach.ChatFrom.Owner, "And Bo too", "s1", 3),
            M(Tafs.Core.Coach.ChatFrom.Owner, "Something else", "s2", 4),
        };
        Assert.Equal("And Bo too", TafSwitch.RetryText(messages, [new StoppedRun("r1", "s1")]));
        // None of the stopped session's messages loaded: no Retry, so nothing that ran is sent twice.
        Assert.Null(TafSwitch.RetryText(messages, [new StoppedRun("r9", "s9")]));
        Assert.Null(TafSwitch.RetryText([], [new StoppedRun("r1", "s1")]));
    }

    const string Dial = """
        {"version": 3, "pending": {"version": 4, "changes": 1}, "shown": 4, "draft": {"version": 4, "words": ["Every 2 hours"]},
         "wakes": [{"id": "w1", "kind": "schedule", "label": "Every hour",
                    "size": {"label": "How often", "index": 1, "choices": [
                      {"label": "Every 30 min", "setting": {"wakes": [{"type": "schedule", "every": "30m"}], "busy": "skip", "results": ["app"]}},
                      {"label": "Every hour", "setting": {"wakes": [{"type": "schedule", "every": "1h"}], "busy": "skip", "results": ["app"]}},
                      {"label": "Every 2 hours", "setting": {"wakes": [{"type": "schedule", "every": "2h"}], "busy": "skip", "results": ["app"]}}]}},
                   {"id": "e1", "kind": "app_event", "label": "New refund", "trigger": {"event": "refund.created", "type": "app_event"}}],
         "setting": {"wakes": [{"type": "schedule", "every": "1h"}, {"type": "app_event", "event": "refund.created"}], "when": {"busy": "skip"},
                     "results": ["app", {"place": "notion", "page": "p1"}], "why": "refunds"}}
        """;

    [Fact]
    public void A_change_to_the_dial_sends_the_live_setting_whole_with_one_thing_changed()
    {
        var k = TafKnob.Read(JsonDocument.Parse(Dial).RootElement)!;
        Assert.True(k.AcceptsChoices());
        Assert.False(k.AcceptsChoices(waitingFor: 5));
        Assert.Equal("""{"wakes":[{"type":"schedule","every":"1h"},{"type":"app_event","event":"refund.created"}],"when":{"busy":"latest"},"results":["app",{"place":"notion","page":"p1"}],"why":"refunds"}""",
            Encoding.UTF8.GetString(k.WithBusy("latest")!));
        Assert.Null(k.WithBusy("skip"));
        Assert.Equal("""{"wakes":[{"type":"schedule","every":"1h"}],"when":{"busy":"skip"},"results":["app",{"place":"notion","page":"p1"}],"why":"refunds"}""",
            Encoding.UTF8.GetString(k.WithoutWake(k.AppEvents.Single().Trigger!.Value)!));
        var size = k.Schedules.Single().Size!;
        Assert.Equal("Every 2 hours", size.Moving(1)!.Label);
        Assert.Equal("Every 30 min", size.Moving(-1)!.Label);
        Assert.Null(size.Moving(2));
        Assert.Equal("""{"wakes":[{"type":"schedule","every":"2h"}],"when":{"busy":"skip"},"results":["app"]}""",
            Encoding.UTF8.GetString(TafKnob.SettingBody(size.Moving(1)!.Setting)));
        var made = KnobChange.Read(JsonDocument.Parse("""{"version": 4, "words": ["Every 2 hours"]}""").RootElement)!;
        Assert.Equal((4, "Every 2 hours"), (made.Version, made.Words.Single()));
    }

    /// <summary>A PC that asks a phone asks for the switch and nothing else, byte for byte what every computer asks: the phone signs those bytes.</summary>
    [Fact]
    public void An_install_asked_of_the_phone_is_the_switch_itself()
    {
        var (method, path, body) = TafSwitch.Asked("t 1", 4);
        Assert.Equal((HttpMethod.Post, "/v1/tafs/t%201/versions/4/switch"), (method, path));
        Assert.Equal("{\"redraft\":false,\"stop_blocking\":false}", Encoding.UTF8.GetString(body));
    }

    const string Versions = "GET /v1/tafs/t1/versions";
    static CloudRead Waits(int n, string draft) => Answer($$$"""{"versions": [], "switching": {"n": {{{n}}}, "at": "2026-12-24T17:00:00Z"{{{draft}}}}}""");

    /// <summary>What the phone is asked for, each noted; <paramref name="yes"/> is what it comes to, and what a yes changes at tafs cloud.</summary>
    static Func<AskService, HttpMethod, string, byte[], Task<CloudRead?>> Phone(Calls calls, Func<CloudRead?> yes) => (service, method, path, body) =>
    {
        calls.Said.Add($"ask {service} {method} {path} {Encoding.UTF8.GetString(body)}");
        return Task.FromResult(yes());
    };

    static CloudRead At(int live) => Answer("{\"versions\": [" + string.Join(", ", new[] { 2, 3 }.Select(n =>
        $"{{\"n\": {n}, \"created\": \"2026-12-24T0{n}:00:00Z\", \"live\": {(n == live ? "true" : "false")}}}")) + "]}");

    static Task<(VersionSwitch? Waits, string? Why)> Ask(Calls calls, Func<CloudRead?> yes) =>
        TafSwitch.AskAsync(En, "t1", 3, Phone(calls, yes), calls.Make().Calls, _ => Task.CompletedTask);

    const string AskedSwitch = "ask Tafs POST /v1/tafs/t1/versions/3/switch {\"redraft\":false,\"stop_blocking\":false}";

    /// <summary>One yes for a version that changes nothing the taf may do; one that brings a Card comes back waiting for it.</summary>
    [Fact]
    public async Task Asked_of_the_phone_a_version_with_a_Card_comes_back_to_show_it()
    {
        var plain = new Calls();
        plain.Cloud[Versions] = At(live: 2);
        Assert.Equal((null, null), await Ask(plain, () => { plain.Cloud[Versions] = At(live: 3); return Answer("{}"); }));
        Assert.Equal([Versions, AskedSwitch, Versions], plain.Said);

        var card = new Calls();
        card.Cloud[Versions] = At(live: 2);
        Assert.Equal((new VersionSwitch(3, "d_3"), null), await Ask(card, () => { card.Cloud[Versions] = Waits(3, ", \"draft\": \"d_3\""); return Answer("{}"); }));

        // A switch with no Card, or another version's, is nothing to show; it's under way, so nothing is said of it either.
        foreach (var other in new[] { Waits(3, ""), Waits(4, ", \"draft\": \"d_4\"") })
        {
            card.Cloud[Versions] = other;
            Assert.Equal((null, null), await Ask(card, () => Answer("{}")));
        }
    }

    /// <summary>
    /// The phone's yes is counted before anything is installed: the versions are read until this one is live, and one that tafs cloud
    /// refused after the yes is said not to be live, never left as if it were.
    /// </summary>
    [Fact]
    public async Task After_the_yes_the_versions_are_read_until_it_is_live_or_said_not_to_be()
    {
        var calls = new Calls();
        calls.Cloud[Versions] = At(live: 2);
        var looks = 0;
        Task Wait(TimeSpan _)
        {
            calls.Cloud[Versions] = ++looks == 1 ? Waits(3, "") : At(live: 3);
            return Task.CompletedTask;
        }
        Assert.Equal((null, null), await TafSwitch.AskAsync(En, "t1", 3, Phone(calls, () => Answer("{}")), calls.Make().Calls, Wait));
        Assert.Equal(2, looks);

        calls.Cloud[Versions] = At(live: 2);
        Assert.Equal((null, "Version 3 isn't live."), await Ask(calls, () => Answer("{}")));
        // The versions couldn't be read: nothing is claimed of them.
        calls.Cloud[Versions] = new CloudRead(null, "offline");
        Assert.Equal((null, null), await Ask(calls, () => Answer("{}")));
    }

    /// <summary>Finish on one that waits for its Card goes on to the Card: the switch isn't asked for a second time.</summary>
    [Fact]
    public async Task Finish_on_a_version_that_waits_for_its_Card_asks_for_no_switch()
    {
        var calls = new Calls();
        calls.Cloud[Versions] = Waits(3, ", \"draft\": \"d_3\"");
        Assert.Equal((new VersionSwitch(3, "d_3"), null), await Ask(calls, () => null));
        Assert.Equal([Versions], calls.Said);
    }

    /// <summary>Finish on one that went live after the page stopped looking: the phone isn't asked for what's there.</summary>
    [Fact]
    public async Task Finish_on_a_version_that_is_live_by_now_asks_for_nothing()
    {
        var calls = new Calls();
        calls.Cloud[Versions] = At(live: 3);
        Assert.Equal((null, null), await Ask(calls, () => Answer("{}")));
        Assert.Equal([Versions], calls.Said);
    }

    /// <summary>No yes: nothing is read as if there had been one, and why is said where there's a why.</summary>
    [Fact]
    public async Task A_switch_the_phone_did_not_approve_goes_no_further()
    {
        var calls = new Calls();
        calls.Cloud[Versions] = At(live: 2);
        Assert.Equal((null, null), await Ask(calls, () => null));
        Assert.Equal((null, "no way"), await Ask(calls, () => new CloudRead(null, "no way")));
        Assert.Equal([Versions, AskedSwitch, Versions, AskedSwitch], calls.Said);
    }

    /// <summary>The Card asked for is the one that was read, at its version; with no yes to it the switch is dropped, and the taf runs again.</summary>
    [Fact]
    public async Task The_Card_read_is_the_one_asked_for_and_with_no_yes_the_taf_runs_again()
    {
        const string confirm = "ask Kiff POST /v1/me/agent-drafts/d_3/confirm {\"version\":\"v7\"}";
        var no = new Calls();
        Assert.Equal(new SwitchResult(false), await TafSwitch.AskCardAsync(En, "t1", 3, Shown, Phone(no, () => null), no.Make().Calls));
        Assert.Equal([confirm, "DELETE /v1/tafs/t1/switching"], no.Said);

        // After the yes it still waits for its Card for a moment: read again until it's live, and not dropped.
        var yes = new Calls();
        yes.Cloud[Versions] = Waits(3, ", \"draft\": \"d_3\"");
        Task Live(TimeSpan _) { yes.Cloud[Versions] = At(live: 3); return Task.CompletedTask; }
        Assert.Equal(new SwitchResult(false), await TafSwitch.AskCardAsync(En, "t1", 3, Shown, Phone(yes, () => Answer("{}")), yes.Make().Calls, Live));
        Assert.Equal([confirm, Versions, Versions], yes.Said);

        // Confirmed already, on another device or before: nobody is asked for it again, and what came of it is said.
        var signed = new Calls();
        signed.Cloud[Versions] = At(live: 2);
        Assert.Equal(new SwitchResult(false, Why: "Version 3 isn't live."), await TafSwitch.AskCardAsync(En, "t1", 3, Shown with { Status = "confirmed" },
            Phone(signed, () => null), signed.Make().Calls, _ => Task.CompletedTask));
        Assert.DoesNotContain(signed.Said, s => s != Versions);
    }

    const string ReadyCall = "POST /v1/tafs/t1/versions/3/ready";
    const string DraftCall = "KIFF GET /v1/me/agent-drafts/d_3";

    /// <summary>What a yes would be for is read first, and nobody is asked for anything by it: no switch, no phone, and nothing sent along.</summary>
    [Fact]
    public async Task What_a_version_brings_is_read_before_anybody_is_asked()
    {
        var card = new Calls();
        card.Cloud[ReadyCall] = Answer("""{"together": true, "draft": "d_3", "version": "v7"}""");
        var (ready, draft, why) = await TafSwitch.ReadyAsync(En, "t1", 3, card.Make().Calls);
        Assert.Equal((true, "d_3", "v7", null), (ready, draft!.Id, draft.Version, why));
        Assert.Equal([ReadyCall, DraftCall], card.Said);

        // It brings no Card: ready, with none.
        var plain = new Calls();
        plain.Cloud[ReadyCall] = Answer("""{"together": false}""");
        Assert.Equal((true, null, null), await TafSwitch.ReadyAsync(En, "t1", 3, plain.Make().Calls));

        // Refused, not reached, or its Card not read: not ready, with why. A refusal is never "it brings none".
        var no = new Calls();
        no.Cloud[ReadyCall] = new CloudRead(null, "whose_rules", 409) { Words = "Ask Coach to make this change again." };
        Assert.Equal((false, null, "Ask Coach to make this change again."), await TafSwitch.ReadyAsync(En, "t1", 3, no.Make().Calls));
        no.Cloud[ReadyCall] = new CloudRead(null, "No internet.");
        Assert.Equal((false, null, "Version 3 can't go live now. No internet."), await TafSwitch.ReadyAsync(En, "t1", 3, no.Make().Calls));
        no.Cloud[ReadyCall] = Answer("""{"together": true, "draft": "d_3", "version": "v7"}""");
        no.Draft = "[]";
        var unread = await TafSwitch.ReadyAsync(En, "t1", 3, no.Make().Calls);
        Assert.Equal((false, null, true), (unread.Ready, unread.Draft, unread.Why is { Length: > 0 }));
    }

    /// <summary>
    /// A version that can't be installed as it stands says so on the PC, in tafs cloud's words, and no phone is called: its card names no taf
    /// yet, or another one, or its person said no to it.
    /// </summary>
    [Theory]
    [InlineData(409, "card_names_none", "Approve this one in tafs on your phone.")]
    [InlineData(503, "card_names_another", "Your taf's Cards can't be read right now. Try again.")]
    [InlineData(409, "version_declined", "You said no to this one, so it can't be approved any more. Ask Coach for a new one.")]
    public async Task One_that_cant_be_installed_says_so_and_calls_nobody(int status, string code, string words)
    {
        var calls = new Calls();
        calls.Cloud[ReadyCall] = CloudRead.Answered(En, status, $$"""{"error":"no","code":"{{code}}","words":"{{words}}"}""");
        Assert.Equal((false, null, words), await TafSwitch.ReadyAsync(En, "t1", 3, calls.Make().Calls));
        Assert.Equal([ReadyCall], calls.Said);
    }

    /// <summary>KIFF's own draft of a change, as its test writes it: each line of what goes and what stays is on the sheet.</summary>
    [Fact]
    public async Task KIFFs_own_draft_of_a_change_is_what_the_sheet_draws()
    {
        var real = Tafs.Core.Contracts.ContractFile.Answer(Strings.SharedFiles.Contract("kiff-agent-draft-change.json"));
        var calls = new Calls { Draft = real.GetRawText() };
        calls.Cloud[ReadyCall] = Answer("""{"together": true, "draft": "drf_fixed"}""");
        var (ready, draft, _) = await TafSwitch.ReadyAsync(En, "t1", 3, calls.Make().Calls);
        Assert.True(ready);
        Assert.Equal(("drf_fixed", real.GetProperty("version").GetString()), (draft!.Id, draft.Version));
        // It brings no new Card and takes two away: a sheet that asked for a new one would have nothing to say.
        Assert.Empty(draft.Cards!);
        Assert.Equal(2, draft.Retires!.Count);
        var served = real.GetProperty("category_lines").EnumerateArray().Select(l => l.GetProperty("words").GetString()).Order();
        Assert.Equal(served, draft.OnSheet(En)!.Groups.SelectMany(g => g.Lines).Select(l => l.Words).Order());
    }

    /// <summary>
    /// One press after the sheet: the phone that takes both ends it, one that takes the version alone is asked for the very draft that was
    /// read, and a draft that moved on since is shown, and never asked for.
    /// </summary>
    [Fact]
    public async Task Only_the_Card_that_was_read_is_asked_for_after_the_version()
    {
        const string confirm = "ask Kiff POST /v1/me/agent-drafts/d_3/confirm {\"version\":\"v7\"}";
        async Task<(SwitchResult Result, List<string> Asks)> Install(AgentDraft? shown, Func<Calls, CloudRead> afterVersion, bool left = false)
        {
            var calls = new Calls();
            calls.Cloud[Versions] = At(live: 2);
            var yeses = 0;
            var phone = Phone(calls, () => { calls.Cloud[Versions] = ++yeses == 1 ? afterVersion(calls) : At(live: 3); return Answer("{}"); });
            var came = await TafSwitch.InstallByPhoneAsync(En, "t1", 3, shown, () => !left, phone, calls.Make().Calls, _ => Task.CompletedTask);
            return (came, calls.Said.Where(s => s.StartsWith("ask ", StringComparison.Ordinal)).ToList());
        }
        CloudRead Waiting(Calls _) => Waits(3, ", \"draft\": \"d_3\"");

        var both = await Install(Shown, _ => At(live: 3));
        Assert.Equal(new SwitchResult(false), both.Result);
        Assert.Equal([AskedSwitch], both.Asks);

        var two = await Install(Shown, Waiting);
        Assert.Equal(new SwitchResult(false), two.Result);
        Assert.Equal([AskedSwitch, confirm], two.Asks);

        // The page left while the version's yes was on its way: nothing more is asked, and nothing is dropped, so Finish stays.
        var gone = await Install(Shown, Waiting, left: true);
        Assert.Equal(new SwitchResult(false), gone.Result);
        Assert.Equal([AskedSwitch], gone.Asks);

        foreach (var shown in new[] { Shown with { Version = "v6" }, Shown with { Id = "d_2" }, null })
        {
            var moved = await Install(shown, Waiting);
            Assert.Equal("v7", moved.Result.Changed!.Version);
            Assert.Equal([AskedSwitch], moved.Asks);
        }
    }

    /// <summary>
    /// On such a PC the page begins no switch by itself, which would stop the taf before anybody said yes; what came of it is read from
    /// the versions; and Coach's held install is still asked by its own card, never installed beside it.
    /// </summary>
    [Fact]
    public void Its_page_begins_nothing_before_the_phones_yes()
    {
        string App(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file)).ReplaceLineEndings("\n");
        var page = App("TafPage.Install.cs");
        var asked = page.IndexOf("if (calls.Ready is { } read)", StringComparison.Ordinal);
        Assert.InRange(asked, 0, page.IndexOf("await calls.Begin(", StringComparison.Ordinal));
        var phone = page[asked..page.IndexOf("await calls.Begin(", StringComparison.Ordinal)];
        Assert.EndsWith("await ReadVersionCardAsync(v, null, card, begun: versions?.Switching == v.N);\n                return;\n            }\n            var begun = ", phone);
        // A version whose own Card has its yes already shows that Card, where there's nothing left to sign.
        Assert.Contains("if (card is null && v.Draft is { Length: > 0 } own)", phone);
        // The phone is asked again only while this very page is on the screen.
        Assert.Contains("await calls.Install(v.N, draft, () => opening == mine && IsLoaded)", page);
        // Its press asks for nothing: only the sheet's own button installs, and a Not now there drops only a switch that was begun.
        Assert.DoesNotContain("AskPhone", phone);
        Assert.Contains("if (begun) installWhy = await calls.Cancel();", page);
        // The Card is read here before it's asked for, with no Windows Hello named or waited for.
        Assert.Contains("calls.AskPhone is not null ? w.Get(removes ? \"version.card_note.removes\" : \"version.card_note.issues\")", page);
        Assert.Contains("if (calls.AskPhone is null) ApprovalGate.Notice(dialog);", page);
        var trials = App("MainWindow.Trials.cs");
        Assert.InRange(trials.IndexOf("if (AsksPhone(session))", StringComparison.Ordinal), 0, trials.IndexOf("TafSwitch.BeginAsync(", StringComparison.Ordinal));
        Assert.Contains("if (InstallingFor(taf) is not { AskPhone: null })", App("MainWindow.HoldInstall.cs"));
        // Setup's button doesn't wait for a Windows Hello that this install never asks.
        Assert.Contains("ApprovalGate.Wrap(live, hello: opening?.Installing?.AskPhone is null)", App("TafPage.Starts.cs"));
    }

    /// <summary>
    /// A version's Card that connects an app is one yes for the whole job, on its sheet as on Coach's card: only while the lines drawn
    /// name every app it connects, and only on the phone. A Card that connects nothing is as before, on either PC.
    /// </summary>
    [Fact]
    public void A_version_that_connects_an_app_takes_its_yes_on_the_phone_with_every_app_named()
    {
        static AgentDraft Draft(string more) => KiffDrafts.Read(JsonDocument.Parse(
            """{"id": "d_3", "agent_id": "rae-k3f9", "status": "draft", "version": "v7", "cards": [{"id": "c1", "lines": ["Read mail"]}]""" + more + "}").RootElement)!;
        const string Site = """{"grant": "grt_site", "digest": "aaaa", "app": "laposte.fr"}""";
        const string Mail = """{"grant": "grt_mail", "digest": "bbbb", "app": "Mail"}""";
        const string Line = """{"group": "goes_ahead", "category": "connection", "words": "Connects laposte.fr"}""";
        const string Reads = """{"group": "goes_ahead", "category": "read", "words": "Reads a page"}""";
        var named = Draft($$""", "connections": [{{Site}}], "category_lines": [{{Line}}, {{Reads}}]""");
        var unnamed = Draft($$""", "connections": [{{Site}}, {{Mail}}], "category_lines": [{{Line}}, {{Reads}}]""");
        var noLines = Draft($$""", "connections": [{{Site}}]""");
        var plain = Draft($$""", "category_lines": [{{Reads}}]""");
        // Every app named, asked of the phone: the sheet's yes stands.
        Assert.Null(TafSwitch.NoYesOnSheet(En, named, asksPhone: true));
        // This PC's own key never gives it: the phone does.
        Assert.Equal(En.Get("approval.device_can_not_approve_phone"), TafSwitch.NoYesOnSheet(En, named, asksPhone: false));
        // An app the lines don't name, or no lines at all: no yes on either PC, for what the sheet doesn't say.
        foreach (var phone in new[] { true, false })
        {
            Assert.Equal(En.Get("coach.card_other_device"), TafSwitch.NoYesOnSheet(En, unnamed, phone));
            Assert.Equal(En.Get("coach.card_other_device"), TafSwitch.NoYesOnSheet(En, noLines, phone));
            // A Card that connects nothing is as it was.
            Assert.Null(TafSwitch.NoYesOnSheet(En, plain, phone));
        }
        // The sheet says why, and its Install this version rests.
        string App(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file)).ReplaceLineEndings("\n");
        var page = App("TafPage.Install.cs");
        Assert.Contains("TafSwitch.NoYesOnSheet(w, drawn, calls.AskPhone is not null)", page);
        Assert.Contains("if (noYes is not null) body.Children.Add(Words(noYes, 13, \"TafsNoText\"));", page);
        Assert.Contains("IsPrimaryButtonEnabled = plain || draft?.Cards is not null && noYes is null,", page);
    }
}
