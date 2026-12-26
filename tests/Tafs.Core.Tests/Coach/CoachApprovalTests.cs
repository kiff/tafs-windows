using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Approvals;
using Tafs.Core.Coach;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Contracts;
using Tafs.Core.Tests.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// Approve on Coach's approval card, as the iPad's <c>approve</c>: what's asked of tafs cloud, its decision read as strictly as
/// the iPad's decoder, the message this device may sign rebuilt from the card, and the report signed as a setup call.
/// </summary>
[Part("approvals")]
public class CoachApprovalTests
{
    const string Digest = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";

    static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement;

    static ApprovalDecision? Decision(string json) => CoachApproval.Read(Json(json));

    static ApprovalAsk Ask(string ask) => Decision($$"""{"outcome": "sign", "ask": {{ask}}}""")!.Ask!;

    /// <summary>
    /// tafs cloud's decisions as the iPad's test has them: a connect step with planque's body as tafs cloud built it, a cards
    /// step with KIFF's draft at its version, and answers with their note, conversation and run.
    /// </summary>
    [Fact]
    public void A_decision_reads_as_tafs_cloud_sends_it()
    {
        var connect = Decision($$"""
            {"outcome": "sign", "ask": {"id": "ask_1", "step": "connect", "message": "tafs.connect.v1|t_01|g_01|{{Digest}}",
             "reason": "Connect Stripe to Refunds",
             "planque": {"grant": "g_01", "body": {"digest": "{{Digest}}", "kiff_profile": {"profile_sha256": "ab", "words_sha256": "cd"} } } } }
            """)!;
        Assert.Equal("sign", connect.Outcome);
        var ask = connect.Ask!;
        Assert.Equal(("ask_1", "connect", $"tafs.connect.v1|t_01|g_01|{Digest}", "Connect Stripe to Refunds"), (ask.Id, ask.Step, ask.Message, ask.Reason));
        Assert.Equal(("g_01", Digest), (ask.Planque!.Grant, ask.Planque.Digest));
        // planque's body as tafs cloud built it, sent as it is.
        Assert.Equal("ab", ask.Planque.Body.GetProperty("kiff_profile").GetProperty("profile_sha256").GetString());
        Assert.Equal($$"""{"digest": "{{Digest}}", "kiff_profile": {"profile_sha256": "ab", "words_sha256": "cd"} }""", ask.Planque.Body.GetRawText());
        Assert.Null(ask.Kiff);
        Assert.Null(ask.Key);

        var cards = Ask("""{"id": "ask_2", "step": "cards", "message": "tafs.cards.v1|t_01|d_01|v3", "reason": "Give refunds its Card", "kiff": {"draft": "d_01", "version": "v3"}}""");
        Assert.Equal(new ApprovalKiff("d_01", "v3"), cards.Kiff);
        Assert.Null(cards.Planque);

        Assert.Equal(new ApprovalDecision("answered", "approved", null, null, "s1", "r1"),
            Decision("""{"outcome": "answered", "answer": "approved", "session": "s1", "run": "r1"}"""));
        Assert.Equal(new ApprovalDecision("answered", "already approved: Stripe is connected and its Card is confirmed", "Already approved", null, "s1", "r1"),
            Decision("""{"outcome": "answered", "answer": "already approved: Stripe is connected and its Card is confirmed", "note": "Already approved", "session": "s1", "run": "r1"}"""));
        Assert.Equal(new ApprovalDecision("read_again", null, "This card is out of date.", null, null, null),
            Decision("""{"outcome": "read_again", "note": "This card is out of date.", "ask": null, "later": {"field": 1}}"""));
        Assert.Equal("sign_in_not_confirmed", CoachApproval.SignInNotConfirmed);
    }

    /// <summary>The key a call takes is a hint, read leniently as the iPad's <c>LenientItem</c>: another shape is none, never a failed decision.</summary>
    [Fact]
    public void The_key_hint_is_read_leniently()
    {
        const string CardsAsk = """{"id": "a", "step": "cards", "message": "m", "reason": "r", "kiff": {"draft": "d", "version": "v"}""";
        Assert.Equal("window", Ask(CardsAsk + """, "key": "window"}""").Key);
        Assert.Equal("critical", Ask(CardsAsk + """, "key": "critical"}""").Key);
        Assert.Null(Ask(CardsAsk + """, "key": 5}""").Key);
        Assert.Null(Ask(CardsAsk + """, "key": {"kind": "window"}}""").Key);
        Assert.Null(Ask(CardsAsk + """, "key": null}""").Key);
    }

    /// <summary>Read as strictly as the iPad's decoder: a required field missing, or any field of another shape, fails the decision.</summary>
    [Fact]
    public void A_decision_of_another_shape_is_none()
    {
        foreach (var json in new[]
        {
            """{"answer": "approved"}""",
            """{"outcome": 1}""",
            """{"outcome": "answered", "note": 1}""",
            """{"outcome": "answered", "answer": true}""",
            """{"outcome": "answered", "session": ["s1"]}""",
            """{"outcome": "answered", "run": 2}""",
            """{"outcome": "sign", "ask": "ask_1"}""",
            """{"outcome": "sign", "ask": {"step": "cards", "message": "m", "reason": "r"}}""",
            """{"outcome": "sign", "ask": {"id": "a", "message": "m", "reason": "r"}}""",
            """{"outcome": "sign", "ask": {"id": "a", "step": "cards", "reason": "r"}}""",
            """{"outcome": "sign", "ask": {"id": "a", "step": "cards", "message": "m"}}""",
            """{"outcome": "sign", "ask": {"id": "a", "step": "cards", "message": 1, "reason": "r"}}""",
            """{"outcome": "sign", "ask": {"id": "a", "step": "connect", "message": "m", "reason": "r", "planque": {"body": {"digest": "d"}}}}""",
            """{"outcome": "sign", "ask": {"id": "a", "step": "connect", "message": "m", "reason": "r", "planque": {"grant": "g"}}}""",
            """{"outcome": "sign", "ask": {"id": "a", "step": "connect", "message": "m", "reason": "r", "planque": {"grant": "g", "body": "d"}}}""",
            """{"outcome": "sign", "ask": {"id": "a", "step": "connect", "message": "m", "reason": "r", "planque": {"grant": "g", "body": {}}}}""",
            """{"outcome": "sign", "ask": {"id": "a", "step": "connect", "message": "m", "reason": "r", "planque": {"grant": "g", "body": {"digest": "d", "kiff_profile": {"profile_sha256": "ab"}}}}}""",
            """{"outcome": "sign", "ask": {"id": "a", "step": "connect", "message": "m", "reason": "r", "planque": "g"}}""",
            """{"outcome": "sign", "ask": {"id": "a", "step": "cards", "message": "m", "reason": "r", "kiff": {"draft": "d"}}}""",
            """{"outcome": "sign", "ask": {"id": "a", "step": "cards", "message": "m", "reason": "r", "kiff": {"draft": "d", "version": 3}}}""",
            """["outcome"]""",
        })
            Assert.Null(Decision(json));
    }

    /// <summary>
    /// As the iPad's <c>testTheExpectedMessageIsRebuiltFromTheCardAndTheAccount</c>: the message is rebuilt from the card and
    /// the account, never taken from the ask. The digest and version are the ones shown; nothing shown, nothing signed.
    /// </summary>
    [Fact]
    public void The_expected_message_is_rebuilt_from_the_card_and_the_account()
    {
        // The card: grant g_01, no draft; withDraft: grant g_01 and draft d_01.
        var connect = Ask("""{"id": "ask_1", "step": "connect", "message": "x", "reason": "r", "planque": {"grant": "g_01", "body": {"digest": "d1"}}}""");
        Assert.Equal("tafs.connect.v1|t_01|g_01|d1", CoachApproval.ExpectedMessage(connect, "g_01", null, "t_01", "d1", null));
        Assert.Null(CoachApproval.ExpectedMessage(connect, "g_01", null, "t_01", "d2", null));
        Assert.Null(CoachApproval.ExpectedMessage(connect, "g_01", null, "t_01", null, null));
        // Another grant than the card's, or a card with none.
        Assert.Null(CoachApproval.ExpectedMessage(connect, "g_02", null, "t_01", "d1", null));
        Assert.Null(CoachApproval.ExpectedMessage(connect, null, null, "t_01", "d1", null));

        var cards = Ask("""{"id": "ask_1", "step": "cards", "message": "x", "reason": "r", "kiff": {"draft": "d_01", "version": "v3"}}""");
        Assert.Equal("tafs.cards.v1|t_01|d_01|v3", CoachApproval.ExpectedMessage(cards, "g_01", "d_01", "t_01", null, "v3"));
        Assert.Null(CoachApproval.ExpectedMessage(cards, "g_01", "d_01", "t_01", null, "v2"));
        Assert.Null(CoachApproval.ExpectedMessage(cards, "g_01", "d_01", "t_01", null, null));
        Assert.Null(CoachApproval.ExpectedMessage(cards, "g_01", null, "t_01", null, "v3"));
        Assert.Null(CoachApproval.ExpectedMessage(cards, "g_01", "d_02", "t_01", null, "v3"));

        var other = Ask("""{"id": "ask_1", "step": "resume", "message": "x", "reason": "r"}""");
        Assert.Null(CoachApproval.ExpectedMessage(other, "g_01", null, "t_01", "d1", null));
        // A step with neither planque nor KIFF named.
        Assert.Null(CoachApproval.ExpectedMessage(Ask("""{"id": "a", "step": "connect", "message": "x", "reason": "r"}"""), "g_01", null, "t_01", "d1", null));
        Assert.Null(CoachApproval.ExpectedMessage(Ask("""{"id": "a", "step": "cards", "message": "x", "reason": "r"}"""), "g_01", "d_01", "t_01", null, "v3"));
    }

    /// <summary>
    /// As the iPad's <c>stepMatchesMark</c>: a card marked as signing the Card takes only a step that signs it, one marked as
    /// not only a step that doesn't; with no mark, any step.
    /// </summary>
    [Fact]
    public void The_step_asked_must_match_the_card_s_mark()
    {
        foreach (var step in new[] { "connect", "cards", "key_and_cards", "tools_and_cards", "resume" })
        {
            Assert.True(CoachApproval.StepMatchesMark(null, step));
            Assert.True(CoachApproval.StepMatchesMark(new CardSigns(null, "Its Card: you approve it next", null), step));
        }
        var signsCard = new CardSigns(true, null, null);
        Assert.True(CoachApproval.StepMatchesMark(signsCard, "cards"));
        Assert.True(CoachApproval.StepMatchesMark(signsCard, "key_and_cards"));
        Assert.True(CoachApproval.StepMatchesMark(signsCard, "tools_and_cards"));
        Assert.False(CoachApproval.StepMatchesMark(signsCard, "connect"));
        Assert.False(CoachApproval.StepMatchesMark(signsCard, "resume"));

        var cardNext = new CardSigns(false, "Its Card: you approve it next", "window");
        Assert.True(CoachApproval.StepMatchesMark(cardNext, "connect"));
        Assert.False(CoachApproval.StepMatchesMark(cardNext, "cards"));
        Assert.False(CoachApproval.StepMatchesMark(cardNext, "tools_and_cards"));
    }

    /// <summary>
    /// What's asked of tafs cloud, as the iPad's <c>ApprovalAskBody</c>: the grant and what the card showed, with the
    /// conversation; a field with no value left out. Only the cards step is signed here, so neither words nor can is sent.
    /// </summary>
    [Fact]
    public void Approve_asks_tafs_cloud_with_what_the_card_showed()
    {
        Assert.Equal("/v1/tafs/taf-setup/components/connect-stripe/approval", CoachApproval.Path("taf-setup", "connect-stripe"));
        Assert.Equal("/v1/tafs/taf%20setup/components/a%2Fb/approval", CoachApproval.Path("taf setup", "a/b"));

        Assert.Equal($$"""{"grant":"g_01","shown_digest":"{{Digest}}","session":"s1"}""",
            Encoding.UTF8.GetString(CoachApproval.AskBody("g_01", Digest, null, null, "s1")));
        Assert.Equal($$"""{"grant":"g_01","shown_digest":"{{Digest}}","draft":"d_01","shown_draft":"v3"}""",
            Encoding.UTF8.GetString(CoachApproval.AskBody("g_01", Digest, "d_01", "v3", null)));
        Assert.Equal("""{"grant":"g_01"}""", Encoding.UTF8.GetString(CoachApproval.AskBody("g_01", null, null, null, null)));
    }

    /// <summary>
    /// What came of the call, as the iPad's <c>approvalReport</c>: to the ask's own path, never an answer, signed as a setup call
    /// (<c>kiff.request.v1</c> over exactly the body sent) in <c>KIFF-Device-Signature</c>.
    /// </summary>
    [Fact]
    public async Task The_report_says_what_came_of_the_call_signed_as_a_setup_call()
    {
        var path = CoachApproval.ReportPath("taf-setup", "refunds-card", "ask_2");
        Assert.Equal("/v1/tafs/taf-setup/components/refunds-card/approval/ask_2", path);
        Assert.Equal("/v1/tafs/taf-setup/components/refunds-card/approval/a%2Fb", CoachApproval.ReportPath("taf-setup", "refunds-card", "a/b"));

        var body = CoachApproval.ReportBody("confirmed", null, null, "s1");
        Assert.Equal("""{"result":"confirmed","session":"s1"}""", Encoding.UTF8.GetString(body));
        Assert.Equal("""{"result":"failed","why":"KIFF didn't answer"}""", Encoding.UTF8.GetString(CoachApproval.ReportBody("failed", null, "KIFF didn't answer", null)));
        Assert.Equal("""{"result":"listed","status":"listed"}""", Encoding.UTF8.GetString(CoachApproval.ReportBody("listed", "listed", null, null)));
        using (var sent = JsonDocument.Parse(body))
            Assert.False(sent.RootElement.TryGetProperty("answer", out _), "this device never builds an answer");

        const string SignedAt = "2026-11-15T18:00:00.123Z";
        var message = CoachApproval.ReportMessage("t_01", path, body, SignedAt);
        Assert.StartsWith("kiff.request.v1\nt_01\nPOST\n/v1/tafs/taf-setup/components/refunds-card/approval/ask_2\n", Encoding.UTF8.GetString(message));
        Assert.Equal(KiffSigning.Message("kiff.request.v1", "t_01", "POST", path, KiffSigning.Sha256Hex(body), SignedAt), message);

        using var key = new TestSigner();
        var header = CoachApproval.ReportSignature(SignedAt, await key.SignDerAsync(message));
        Assert.StartsWith($"t={SignedAt},v1=", header);
        Assert.True(TestSigner.Verify(key.PublicKeyDer, message, Convert.FromBase64String(header[$"t={SignedAt},v1=".Length..])));
    }

    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    const string CardsAsk = """{"outcome": "sign", "ask": {"id": "ask_2", "step": "cards", "message": "tafs.cards.v1|t_01|d_01|v3", "reason": "r", "kiff": {"draft": "d_01", "version": "v3"}}}""";

    /// <summary>tafs cloud, planque's proof, Windows Hello, KIFF and the device key as fakes: what each answers, and what was sent.</summary>
    sealed class Fakes
    {
        public string AskAnswer { get; init; } = CardsAsk;
        public CloudRead? AskRead { get; init; }
        public (int, string) Confirmed { get; init; } = (200, """{"id": "d_01", "status": "confirmed"}""");
        public bool ConfirmUnreached { get; init; }
        public Exception? Hello { get; init; }
        public Exception? ReportKey { get; init; }
        public string ReportAnswer { get; init; } = """{"outcome": "answered", "answer": "approved", "note": "Approved", "session": "s1", "run": "r2"}""";
        public string? SignOutAfter { get; init; }
        public List<string> Sent { get; } = [];
        public string? ReportSent;
        public string? ReportHeader;
        public string? ReportProof;
        int proofs;
        bool current = true;
        readonly TestSigner key = new();

        void Did(string what)
        {
            Sent.Add(what);
            if (what == SignOutAfter) current = false;
        }

        public ApproveCalls Calls => new(
            () => { Did($"proof{++proofs}"); return Task.FromResult<string?>($"proof{proofs}"); },
            (path, body, proof) => { Did($"ask {path} {proof}"); return Task.FromResult(AskRead ?? CloudRead.Of(JsonDocument.Parse(AskAnswer).RootElement)); },
            (path, body) =>
            {
                if (Hello is { } e) return Task.FromException<(string, string)>(e);
                Did($"hello {path} {Encoding.UTF8.GetString(body)}");
                return Task.FromResult(("KIFF-Passkey-Assertion", "t=x,a=y"));
            },
            (path, body, signature) =>
            {
                Did($"confirm {path} {signature.Header}");
                return ConfirmUnreached ? Task.FromException<(int, string)>(new HttpRequestException("x")) : Task.FromResult(Confirmed);
            },
            async message =>
            {
                if (ReportKey is { } e) throw e;
                Did("sign report");
                return await key.SignDerAsync(message);
            },
            (path, body, signature, proof) =>
            {
                Did($"report {path}");
                (ReportSent, ReportHeader, ReportProof) = (Encoding.UTF8.GetString(body), signature, proof);
                return Task.FromResult(CloudRead.Of(JsonDocument.Parse(ReportAnswer).RootElement));
            },
            () => "2026-11-15T22:30:00.123Z", () => current, e => $"0x{e.HResult:X8}");

        public Task<ApproveResult> Approve(CoachCard? card = null, string? shownDraft = "v3", Tafs.Core.Approvals.KindsPicked? kinds = null) =>
            CoachApproval.ApproveAsync(En, "taf_coach", card ?? Card, "t_01", "s1", Digest, shownDraft, Calls, kinds: kinds);
    }

    static readonly CoachCard Card = new("approval", "a1") { Grant = "g_01", Draft = "d_01" };

    static readonly CoachCard Connects = new("approval", "a1") { Grant = "g_01" };

    static string TapAsk(string more = ", \"tap\": true", string digest = Digest) => $$$"""
        {"outcome": "sign", "ask": {"id": "ask_3", "step": "connect", "message": "tafs.connect.v1|t_01|g_01|{{{digest}}}", "reason": "r", "key": "window"{{{more}}},
          "planque": {"grant": "g_01", "body": {"digest": "{{{digest}}}" } } } }
        """;

    /// <summary>A sign-in pressed on the approval card: what tafs cloud answers, what planque's two steps come to, and what was sent.</summary>
    static async Task<(ApproveResult Result, List<string> Sent)> Pressed(string answer, ConnectCame? came)
    {
        var sent = new List<string>();
        var calls = ApproveCalls.OnTap(() => Task.FromResult<string?>("proof"),
            (path, body, proof) =>
            {
                sent.Add($"{path} {Encoding.UTF8.GetString(body)} {proof}");
                return Task.FromResult(CloudRead.Of(Json(path.EndsWith("/approval", StringComparison.Ordinal) ? answer
                    : """{"outcome": "answered", "answer": "approved", "note": "Signed in"}""")));
            }, () => true, e => e.Message,
            (planque, body) => { sent.Add($"open {planque.Grant} {Encoding.UTF8.GetString(body)}"); return Task.FromResult(came); });
        return (await CoachApproval.ApproveAsync(En, "taf_coach", Connects, "t_01", "s1", Digest, null, calls), sent);
    }

    /// <summary>
    /// A sign-in that gives nothing yet, pressed on the approval card: tafs cloud says that this very request is one, planque's page
    /// opens by the person's session, and it's reported with no signature, since nobody signed.
    /// </summary>
    [Fact]
    public async Task A_sign_in_on_the_approval_card_is_asked_opened_and_reported_unsigned()
    {
        var (result, sent) = await Pressed(TapAsk(), new("connected"));
        Assert.Equal(new ApproveResult("Signed in", ReadAgain: true), result);
        Assert.Equal([
            $$"""/v1/tafs/taf_coach/components/a1/approval {"grant":"g_01","shown_digest":"{{Digest}}","session":"s1"} proof""",
            $$"""open g_01 {"digest":"{{Digest}}"}""",
            """/v1/tafs/taf_coach/components/a1/approval/ask_3 {"result":"connected","session":"s1"} proof"""], sent);
    }

    /// <summary>
    /// Nothing opens without tafs cloud's own <c>true</c>, or for a request other than the one shown; and where either server wants a
    /// signature, the card is told so, with nothing reported.
    /// </summary>
    [Fact]
    public async Task A_sign_in_on_the_approval_card_opens_only_on_tafs_clouds_word_for_this_request()
    {
        foreach (var said in new[] { "", ", \"tap\": false", ", \"tap\": \"true\"", ", \"tap\": 1" })
        {
            var (signs, asked) = await Pressed(TapAsk(said), new("connected"));
            Assert.Equal(new ApproveResult(null, TakesSignature: true), signs);
            Assert.Single(asked);
        }
        var (other, before) = await Pressed(TapAsk(digest: new string('b', 64)), new("connected"));
        Assert.Equal(En.Get("coach.ask_not_this_cards"), other.Note);
        Assert.Single(before);
        var (after, opened) = await Pressed(TapAsk(), null);
        Assert.Equal(new ApproveResult(null, TakesSignature: true), after);
        Assert.Equal(2, opened.Count);
    }

    /// <summary>
    /// The cards step, as the iPad's approve: the ask with the proof, one Windows Hello over KIFF's confirm of the version
    /// shown, the confirm, a fresh proof, and the report signed by the device key over this very request; then tafs cloud's note.
    /// </summary>
    [Fact]
    public async Task The_Card_is_asked_signed_once_confirmed_and_reported()
    {
        var fakes = new Fakes();
        Assert.Equal(new ApproveResult("Approved", ReadAgain: true), await fakes.Approve());
        Assert.Equal([
            "proof1", "ask /v1/tafs/taf_coach/components/a1/approval proof1",
            """hello /v1/me/agent-drafts/d_01/confirm {"version":"v3"}""", "confirm /v1/me/agent-drafts/d_01/confirm KIFF-Passkey-Assertion",
            "proof2", "sign report", "report /v1/tafs/taf_coach/components/a1/approval/ask_2"], fakes.Sent);
        Assert.Equal("""{"result":"confirmed","session":"s1"}""", fakes.ReportSent);
        Assert.Equal("proof2", fakes.ReportProof);
        Assert.StartsWith("t=2026-11-15T22:30:00.123Z,v1=", fakes.ReportHeader);
    }

    /// <summary>The person's kinds go on the one confirm Windows Hello signs, beside the version; half a pair signs nothing.</summary>
    [Fact]
    public async Task The_persons_kinds_go_on_the_one_signed_confirm()
    {
        var picked = new Tafs.Core.Approvals.KindsPicked(new Dictionary<string, string> { ["stripe_get_balance"] = "read" },
            new Dictionary<string, string> { ["crd_1"] = "ks_1" });
        var fakes = new Fakes();
        Assert.Equal(new ApproveResult("Approved", ReadAgain: true), await fakes.Approve(kinds: picked));
        Assert.Contains("""hello /v1/me/agent-drafts/d_01/confirm {"kinds":{"stripe_get_balance":"read"},"kinds_said":{"crd_1":"ks_1"},"version":"v3"}""", fakes.Sent);
        var half = new Fakes();
        Assert.Equal(new ApproveResult(En.Get("version.out_of_date_card"), ReadAgain: true),
            await half.Approve(kinds: picked with { Said = new Dictionary<string, string>() }));
        Assert.DoesNotContain(half.Sent, s => s.StartsWith("hello", StringComparison.Ordinal) || s.StartsWith("confirm", StringComparison.Ordinal));
    }

    /// <summary>KIFF's refusal or no answer is reported as failed, with why: never an answer, only what happened.</summary>
    [Fact]
    public async Task A_confirm_that_fails_is_reported_as_failed_with_why()
    {
        var refused = new Fakes { Confirmed = (409, """{"error": "version_changed"}""") };
        await refused.Approve();
        // As the iPad reports it: the line the person reads, never KIFF's own reason.
        using (var sent = System.Text.Json.JsonDocument.Parse(refused.ReportSent!))
        {
            Assert.Equal("failed", sent.RootElement.GetProperty("result").GetString());
            Assert.Equal(En.Get("error.changed"), sent.RootElement.GetProperty("why").GetString());
            Assert.Equal("s1", sent.RootElement.GetProperty("session").GetString());
        }
        var unreached = new Fakes { ConfirmUnreached = true };
        await unreached.Approve();
        Assert.Contains("\"result\":\"failed\"", unreached.ReportSent);
    }

    /// <summary>
    /// Nothing is signed for an ask this card doesn't imply (another version, another draft), a step not on this PC yet, or one
    /// its mark says it doesn't sign; tafs cloud's answered and read-again notes show as they are.
    /// </summary>
    [Fact]
    public async Task Nothing_is_signed_but_this_card_s_Card()
    {
        async Task<(ApproveResult, List<string>)> Run(string answer, CoachCard? card = null, string? shown = "v3")
        {
            var f = new Fakes { AskAnswer = answer };
            return (await f.Approve(card, shown), f.Sent);
        }
        var (other, sent) = await Run(CardsAsk, shown: "v2");
        Assert.Equal(new ApproveResult(En.Get("coach.ask_not_this_cards")), other);
        Assert.DoesNotContain(sent, s => s.StartsWith("hello") || s.StartsWith("confirm") || s.StartsWith("report"));
        (other, _) = await Run(CardsAsk.Replace("tafs.cards.v1|t_01|d_01|v3", "tafs.cards.v1|t_01|d_01|v4"));
        Assert.Equal(new ApproveResult(En.Get("coach.ask_not_this_cards")), other);
        (other, sent) = await Run($$"""{"outcome": "sign", "ask": {"id": "a", "step": "connect", "message": "tafs.connect.v1|t_01|g_01|{{Digest}}", "reason": "r", "planque": {"grant": "g_01", "body": {"digest": "{{Digest}}"} } } }""");
        Assert.Equal(new ApproveResult(En.Get("approval.device_can_not_approve_approve")), other);
        Assert.Equal(2, sent.Count);
        (other, _) = await Run(CardsAsk, Card with { Signs = new CardSigns(false, null, null) });
        Assert.Equal(new ApproveResult(En.Get("version.out_of_date_card"), ReadAgain: true), other);
        (other, _) = await Run("""{"outcome": "answered", "answer": "approved", "note": "Already approved", "session": "s1", "run": "r1"}""");
        Assert.Equal(new ApproveResult("Already approved", ReadAgain: true), other);
        (other, _) = await Run("""{"outcome": "read_again"}""");
        Assert.Equal(new ApproveResult(En.Get("version.out_of_date_card"), ReadAgain: true), other);
        (other, _) = await Run("""{"outcome": "something_new"}""");
        Assert.Equal(new ApproveResult(En.Get("coach.unknown_answer")), other);
    }

    /// <summary>
    /// The steps that sign the Card with something this PC doesn't sign (a key, or an app's tools) are another device's: the
    /// card says to approve on another device signed in to the account, as Linux's does, and nothing is signed, confirmed or
    /// reported. It never says the app needs an update, since no update changes it.
    /// </summary>
    [Theory]
    [InlineData("key_and_cards")]
    [InlineData("tools_and_cards")]
    public async Task A_combined_step_says_to_approve_on_another_device_and_signs_nothing(string step)
    {
        var fakes = new Fakes { AskAnswer = CardsAsk.Replace("\"step\": \"cards\"", $"\"step\": \"{step}\"", StringComparison.Ordinal) };
        var result = await fakes.Approve(Card with { Signs = new CardSigns(true, null, "fingerprint") });
        Assert.Equal(new ApproveResult(En.Get("approval.device_can_not_approve_approve")), result);
        Assert.NotEqual(En.Get("coach.unknown_answer"), result.Note);
        Assert.Equal(["proof1", "ask /v1/tafs/taf_coach/components/a1/approval proof1"], fakes.Sent);
    }

    /// <summary>
    /// Windows Hello closed sends nothing and says nothing; a refusal or a TPM error says why; tafs cloud not reached says the
    /// answer didn't reach Coach, and a sign-in it doesn't confirm yet says tafs cloud's own line.
    /// </summary>
    [Fact]
    public async Task A_failure_says_why_and_sends_nothing_more()
    {
        var closed = new Fakes { Hello = new OperationCanceledException() };
        Assert.Equal(new ApproveResult("Cancelled, so nothing was approved. The request is kept: approve again when you're ready."), await closed.Approve());
        Assert.Equal(2, closed.Sent.Count);
        var tpm = new System.Security.Cryptography.CryptographicException("x");
        var failed = new Fakes { Hello = tpm };
        Assert.Equal(new ApproveResult($"0x{tpm.HResult:X8}"), await failed.Approve());
        Assert.Equal(2, failed.Sent.Count);
        Assert.Equal(new ApproveResult("no user verification"), await new Fakes { Hello = new PasskeyRefusedException("no user verification") }.Approve());

        var down = new Fakes { AskRead = new CloudRead(null, "It didn't reach the server.") };
        Assert.Equal(new ApproveResult(En.Get("coach.answer_not_reached", ("why", "It didn't reach the server.")), ReadAgain: true), await down.Approve());
        var notConfirmed = new Fakes { AskRead = new CloudRead(null, "Approve again to confirm the sign-in.", 409, CoachApproval.SignInNotConfirmed) };
        Assert.Equal(new ApproveResult("Approve again to confirm the sign-in.", ReadAgain: true), await notConfirmed.Approve());
        var unreadable = new Fakes { AskAnswer = """{"note": "no outcome"}""" };
        Assert.Equal(new ApproveResult(En.Get("coach.answer_not_reached", ("why", En.Get("kiff.kiff_did_not_answer_expected"))), ReadAgain: true), await unreadable.Approve());
    }

    /// <summary>
    /// The device key failing over the report after the confirm went through: the report isn't sent, the card says the answer
    /// didn't reach Coach, and the thread is read again (tafs cloud learns of the confirm from KIFF).
    /// </summary>
    [Fact]
    public async Task A_report_that_can_t_be_signed_says_so_and_reads_again()
    {
        var tpm = new System.Security.Cryptography.CryptographicException("gone");
        var fakes = new Fakes { ReportKey = tpm };
        Assert.Equal(new ApproveResult(En.Get("coach.answer_not_reached", ("why", $"0x{tpm.HResult:X8}")), ReadAgain: true), await fakes.Approve());
        Assert.Contains(fakes.Sent, s => s.StartsWith("confirm"));
        Assert.DoesNotContain(fakes.Sent, s => s.StartsWith("report"));
    }

    /// <summary>A sign-out after any step sends nothing more, as the iPad's accountGeneration checks.</summary>
    [Theory]
    [InlineData("proof1", 1)]
    [InlineData("ask /v1/tafs/taf_coach/components/a1/approval proof1", 2)]
    [InlineData("""hello /v1/me/agent-drafts/d_01/confirm {"version":"v3"}""", 3)]
    [InlineData("confirm /v1/me/agent-drafts/d_01/confirm KIFF-Passkey-Assertion", 4)]
    [InlineData("proof2", 5)]
    [InlineData("sign report", 6)]
    [InlineData("report /v1/tafs/taf_coach/components/a1/approval/ask_2", 7)]
    public async Task A_sign_out_meanwhile_sends_nothing_more(string after, int sent)
    {
        var fakes = new Fakes { SignOutAfter = after };
        Assert.Equal(ApproveResult.Stopped, await fakes.Approve());
        Assert.Equal(sent, fakes.Sent.Count);
    }

    /// <summary>
    /// Coach's connect step signs only the approve body this PC rebuilds from what the card showed: tafs
    /// cloud's body with another profile, other words, words missing, or a field more is refused, and nothing goes to planque.
    /// </summary>
    [Theory]
    [InlineData("""{"digest": "dg", "kiff_profile": {"profile_sha256": "p1", "words_sha256": "w1"}}""", true)]
    [InlineData("""{"kiff_profile": {"words_sha256": "w1", "profile_sha256": "p1"}, "digest": "dg"}""", true)]
    [InlineData("""{"digest": "dg", "kiff_profile": {"profile_sha256": "p2", "words_sha256": "w1"}}""", false)]
    [InlineData("""{"digest": "dg", "kiff_profile": {"profile_sha256": "p1", "words_sha256": "w2"}}""", false)]
    [InlineData("""{"digest": "dg"}""", false)]
    [InlineData("""{"digest": "dg", "kiff_profile": {"profile_sha256": "p1", "words_sha256": "w1"}, "scope": "all"}""", false)]
    [InlineData("""{"digest": "other", "kiff_profile": {"profile_sha256": "p1", "words_sha256": "w1"}}""", false)]
    public void Only_the_approve_body_the_card_showed_is_signed(string body, bool signed)
    {
        var words = new ProfileWords([], "p1", "w1");
        var planque = new ApprovalPlanque("g_01", "dg", JsonDocument.Parse(body).RootElement.Clone());
        var mine = CoachApproval.ApproveBodyShown(planque, "dg", words);
        Assert.Equal(signed, mine is not null);
        if (mine is not null) Assert.Equal("""{"digest":"dg","kiff_profile":{"profile_sha256":"p1","words_sha256":"w1"}}""", Encoding.UTF8.GetString(mine));
        // A grant with no profile: only the digest, and no kiff_profile.
        Assert.NotNull(CoachApproval.ApproveBodyShown(new ApprovalPlanque("g_01", "dg", JsonDocument.Parse("""{"digest": "dg"}""").RootElement.Clone()), "dg", null));
        Assert.Null(CoachApproval.ApproveBodyShown(planque, null, words));
    }

    /// <summary>French words: tafs cloud's body carries their language as KIFF gave it, and only that body is signed.</summary>
    [Theory]
    [InlineData("""{"digest": "dg", "kiff_profile": {"profile_sha256": "p1", "words_sha256": "w1", "words_lang": "fr"}}""", true)]
    [InlineData("""{"digest": "dg", "kiff_profile": {"profile_sha256": "p1", "words_sha256": "w1"}}""", false)]
    [InlineData("""{"digest": "dg", "kiff_profile": {"profile_sha256": "p1", "words_sha256": "w1", "words_lang": "de"}}""", false)]
    [InlineData("""{"digest": "dg", "kiff_profile": {"profile_sha256": "p1", "words_sha256": "w1", "words_lang": "fr", "more": 1}}""", false)]
    public void French_words_sign_their_language(string body, bool signed)
    {
        var words = new ProfileWords([], "p1", "w1", "fr");
        var mine = CoachApproval.ApproveBodyShown(new ApprovalPlanque("g_01", "dg", JsonDocument.Parse(body).RootElement.Clone()), "dg", words);
        Assert.Equal(signed, mine is not null);
        if (mine is not null)
            Assert.Equal("""{"digest":"dg","kiff_profile":{"profile_sha256":"p1","words_sha256":"w1","words_lang":"fr"}}""", Encoding.UTF8.GetString(mine));
        // English words never sign a language: a body with one is refused, and the one without is signed as it is.
        var english = CoachApproval.ApproveBodyShown(new ApprovalPlanque("g_01", "dg", JsonDocument.Parse(body).RootElement.Clone()), "dg", words with { Lang = null });
        Assert.Equal(!body.Contains("words_lang", StringComparison.Ordinal), english is not null);
        if (english is not null) Assert.DoesNotContain("words_lang", Encoding.UTF8.GetString(english));
    }

    /// <summary>
    /// French words go to tafs cloud with their language in <c>words</c>; the approve body built from exactly those fields (as
    /// tafs cloud's <c>kiff_profile</c> echoes them) is the one this PC signs. English words send, and expect, none.
    /// </summary>
    [Fact]
    public void French_words_go_to_tafs_cloud_with_their_language_and_come_back_signed()
    {
        var french = new ProfileWords([], "p1", "w1", "fr");
        foreach (var (words, sent) in new[] {
            (french, """{"profile_sha256":"p1","words_sha256":"w1","words_lang":"fr"}"""),
            (french with { Lang = null }, """{"profile_sha256":"p1","words_sha256":"w1"}""") })
        {
            var ask = JsonNode.Parse(CoachApproval.AskBody("g_01", "dg", null, null, null, words))!;
            Assert.Equal(sent, ask["words"]!.ToJsonString());
            // tafs cloud's body: the digest, and kiff_profile as exactly the words asked with.
            var body = new JsonObject { ["digest"] = "dg", ["kiff_profile"] = ask["words"]!.DeepClone() };
            var planque = new ApprovalPlanque("g_01", "dg", JsonDocument.Parse(body.ToJsonString()).RootElement.Clone());
            var mine = CoachApproval.ApproveBodyShown(planque, "dg", words);
            Assert.NotNull(mine);
            Assert.True(JsonNode.DeepEquals(body, JsonNode.Parse(mine)));
        }
    }

    [Fact]
    public void A_decision_s_kiff_profile_may_name_its_words_language_as_text_only()
    {
        string D(string lang) => $$"""
            {"outcome": "sign", "ask": {"id": "ask_1", "step": "connect", "message": "m", "reason": "r",
             "planque": {"grant": "g_01", "body": {"digest": "{{Digest}}", "kiff_profile": {"profile_sha256": "ab", "words_sha256": "cd", "words_lang": {{lang}}} } } } }
            """;
        Assert.NotNull(Decision(D("\"fr\"")));
        Assert.Null(Decision(D("1")));
    }

    /// <summary>Whether the key is absent, null, or one of the values this runner knows.</summary>
    static bool Known(JsonElement o, string key, params string[] values) =>
        !o.TryGetProperty(key, out var v) || v.ValueKind == JsonValueKind.Null || values.Contains(v.GetString());

    /// <summary>
    /// <c>reports</c> is tafs cloud's check of a signed report, and what a phone does after it. This PC only signs the ask
    /// on Windows Hello, so it runs none of them. Each one is still read here, so a key a case adds fails until someone
    /// decides whether a computer acts on it.
    /// </summary>
    [Fact]
    public void The_approval_reports_and_open_questions_hold_only_keys_this_runner_knows()
    {
        using var flow = JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract("flows/approval.json")));
        var reports = flow.RootElement.GetProperty("reports").EnumerateArray().ToList();
        Assert.NotEmpty(reports);
        foreach (var c in reports) FlowKeys.ReadsAll(c, ["id", "given", "expect"], ["asked", "sent", "kiff"], ["code", "phone"]);
        foreach (var q in flow.RootElement.GetProperty("open").EnumerateArray())
        {
            FlowKeys.ReadsOnly(q, ["id", "question"], "approval.json open");
            Assert.False(string.IsNullOrWhiteSpace(q.GetProperty("question").GetString()), q.GetProperty("id").GetString());
        }
    }

    /// <summary>
    /// The shared approval flow (<c>contracts/flows/approval.json</c>): a phone taps only on <c>takes: "tap"</c>, and a
    /// computer never taps. Each of the file's cards is approved here with its mark as tafs cloud sends it: whatever
    /// <c>takes</c> says, KIFF's confirm goes only with a Windows Hello assertion, connecting goes only through KIFF's window
    /// (opened with this PC's passkey, <c>ConnectFlow.AskedAsync</c>), and a step this card doesn't approve sends nothing.
    /// </summary>
    [Fact]
    public async Task No_card_in_the_shared_approval_flow_is_approved_with_a_tap()
    {
        using var flow = JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract("flows/approval.json")));
        Assert.Equal("approval", flow.RootElement.GetProperty("flow").GetString());
        FlowKeys.ReadsOnly(flow.RootElement, ["flow", "about", "rule", "cards", "reports", "open"], "approval.json");
        var cases = flow.RootElement.GetProperty("cards").EnumerateArray().ToList();
        Assert.NotEmpty(cases);
        // The file has a card marked as a tap, so this test reads the mark that would send a phone to its tap.
        Assert.Contains(cases, c => c.GetProperty("expect").GetProperty("takes").GetString() == "tap");
        foreach (var c in cases)
        {
            var id = c.GetProperty("id").GetString()!;
            // confirm_key and phone are read only to be sure they're the ones the file names: this PC approves on Windows
            // Hello whatever they say.
            FlowKeys.ReadsAll(c, ["id", "given", "expect"], ["step", "confirm_key"], ["takes", "phone"]);
            Assert.True(Known(c.GetProperty("given"), "confirm_key", "window", "critical"), $"{id}: a confirm_key this runner doesn't know");
            foreach (var how in new[] { "takes", "phone" })
                Assert.True(Known(c.GetProperty("expect"), how, "tap", "fingerprint"), $"{id}: {how} names a way this runner doesn't know");
            var step = c.GetProperty("given").GetProperty("step").GetString()!;
            var takes = c.GetProperty("expect").GetProperty("takes").GetString();
            var card = Card with { Signs = new CardSigns(step != "connect", null, takes) };
            var ask = step switch
            {
                "connect" => """{"outcome": "sign", "ask": {"id": "ask_1", "step": "connect", "message": "tafs.connect.v1|t_01|g_01|DIGEST", "reason": "r", "planque": {"grant": "g_01", "body": {"digest": "DIGEST"}}}}""".Replace("DIGEST", Digest, StringComparison.Ordinal),
                _ => """{"outcome": "sign", "ask": {"id": "ask_2", "step": "STEP", "message": "tafs.cards.v1|t_01|d_01|v3", "reason": "r", "kiff": {"draft": "d_01", "version": "v3"}}}""".Replace("STEP", step, StringComparison.Ordinal),
            };
            var fakes = new Fakes { AskAnswer = ask };
            var connected = 0;
            var calls = fakes.Calls with
            {
                Connect = (planque, body) =>
                {
                    connected++;
                    fakes.Sent.Add("connect in KIFF's window");
                    return Task.FromResult(new ConnectCame("connected"));
                },
            };
            var result = await CoachApproval.ApproveAsync(En, "taf_coach", card, "t_01", "s1", Digest, "v3", calls);

            // KIFF's confirm never goes without Windows Hello's assertion before it.
            var confirm = fakes.Sent.FindIndex(s => s.StartsWith("confirm ", StringComparison.Ordinal));
            var hello = fakes.Sent.FindIndex(s => s.StartsWith("hello ", StringComparison.Ordinal));
            if (confirm >= 0)
            {
                Assert.True(hello >= 0 && hello < confirm, $"{id}: confirmed with no Windows Hello first");
                Assert.EndsWith(PasskeyApprover.HeaderName, fakes.Sent[confirm]);
            }
            switch (step)
            {
                case "cards":
                    Assert.True(confirm >= 0, $"{id}: the Card wasn't confirmed");
                    Assert.Single(fakes.Sent, s => s.StartsWith("hello ", StringComparison.Ordinal));
                    break;
                case "connect":
                    Assert.Equal(1, connected);
                    Assert.True(hello < 0 && confirm < 0, $"{id}: connecting went around KIFF's window");
                    break;
                default:
                    // Not approved on this card on this PC: nothing signed, nothing confirmed, nothing reported.
                    Assert.True(hello < 0 && confirm < 0 && connected == 0, $"{id}: {step} was approved here");
                    Assert.DoesNotContain(fakes.Sent, s => s.StartsWith("report ", StringComparison.Ordinal));
                    // And the card says where it can be approved, never that this app needs an update.
                    Assert.Equal(new ApproveResult(En.Get("approval.device_can_not_approve_approve")), result);
                    break;
            }
        }
    }

    const string ConnectAsk = """{"outcome": "sign", "ask": {"id": "ask_1", "step": "connect", "message": "tafs.connect.v1|t_01|g_01|DIGEST", "reason": "r", "planque": {"grant": "g_01", "body": {"digest": "DIGEST"}}KEY}}""";

    [Fact]
    public async Task A_reask_is_never_signed_tapped_or_sent_from_this_pc()
    {
        var gate = new ApproveResult(En.Get("approval.device_can_not_approve_approve"));
        // The re-ask's own card, and a taf's card on that grant, name no other device, since none people have approves a re-ask
        // yet: it can't be approved here. A "critical" connect on a plain grant is a phone's: the other-device line.
        var reaskGate = new ApproveResult(En.Get("approval.ask_cant_approve_here"));
        Assert.NotEqual(gate, reaskGate);
        async Task<(ApproveResult Result, List<string> Sent, int Connected)> Run(CoachCard card, bool reasked, string key = "")
        {
            var fakes = new Fakes { AskAnswer = ConnectAsk.Replace("DIGEST", Digest, StringComparison.Ordinal).Replace("KEY", key, StringComparison.Ordinal) };
            var connected = 0;
            var calls = fakes.Calls with
            {
                Connect = (planque, body) => { connected++; fakes.Sent.Add("connect in KIFF's window"); return Task.FromResult(new ConnectCame("connected")); },
            };
            var result = await CoachApproval.ApproveAsync(En, "taf_coach", card, "t_01", "s1", Digest, "v3", calls, grantReasked: reasked);
            return (result, fakes.Sent, connected);
        }
        var connectCard = Card with { Signs = new CardSigns(false, null, "tap") };

        // The re-ask's own card (no taf's Card): nothing is asked of tafs cloud, nothing signed, tapped or reported.
        var own = await Run(connectCard with { Draft = null }, reasked: true);
        Assert.Equal(reaskGate, own.Result);
        Assert.Empty(own.Sent);
        // A card naming a taf's Card on that grant: tafs cloud may still answer connect, and the window is never tapped.
        var taf = await Run(connectCard, reasked: true);
        Assert.Equal(reaskGate, taf.Result);
        Assert.Equal(0, taf.Connected);
        Assert.DoesNotContain(taf.Sent, s => s.StartsWith("hello ", StringComparison.Ordinal) || s.StartsWith("confirm ", StringComparison.Ordinal) || s.StartsWith("report ", StringComparison.Ordinal));
        // A connect that takes the approval key ("critical", a re-ask's approve), whatever this PC read of the grant: never this PC's.
        var critical = await Run(connectCard, reasked: false, key: ", \"key\": \"critical\"");
        Assert.Equal(gate, critical.Result);
        Assert.Equal(0, critical.Connected);
        Assert.DoesNotContain(critical.Sent, s => s.StartsWith("hello ", StringComparison.Ordinal) || s.StartsWith("report ", StringComparison.Ordinal));
        // A re-ask's approve is sent as a "critical" connect: on a re-asked grant it still names no other device.
        var reaskedCritical = await Run(connectCard, reasked: true, key: ", \"key\": \"critical\"");
        Assert.Equal(reaskGate, reaskedCritical.Result);
        Assert.Equal(0, reaskedCritical.Connected);
        // No re-ask and no critical key: connecting goes through KIFF's window, as before.
        Assert.Equal(1, (await Run(connectCard, reasked: false)).Connected);
    }

    [Fact]
    public async Task A_cards_step_with_the_critical_key_is_still_signed_here_on_a_grant_with_no_reask()
    {
        // tafs cloud names "critical" on the Card step whenever KIFF's draft names no other confirm key: this PC signs it with
        // its passkey, as before the re-ask guard.
        var fakes = new Fakes { AskAnswer = CardsAsk.Replace("\"step\": \"cards\"", "\"step\": \"cards\", \"key\": \"critical\"", StringComparison.Ordinal) };
        Assert.Contains("\"key\": \"critical\"", fakes.AskAnswer, StringComparison.Ordinal);
        var result = await fakes.Approve();
        Assert.NotEqual(new ApproveResult(En.Get("approval.device_can_not_approve_approve")), result);
        Assert.Contains(fakes.Sent, s => s.StartsWith("hello ", StringComparison.Ordinal));
        Assert.Contains(fakes.Sent, s => s.StartsWith("confirm ", StringComparison.Ordinal));
        Assert.Contains(fakes.Sent, s => s.StartsWith("report ", StringComparison.Ordinal));
    }
}
