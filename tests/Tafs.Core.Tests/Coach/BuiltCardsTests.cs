using System.Text;
using System.Text.Json;
using Tafs.Core.Coach;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// The Cards tafs cloud built from the agreed rules, in place of Coach's (<c>built_cards</c>), as the iPhone and Android sign them:
/// offered only where this PC says it signs them, the ask read whole, KIFF's own preview of exactly the canonical bytes shown and
/// nothing else, one Windows Hello on the screen's Approve, the bytes to KIFF, and the draft KIFF made reported.
/// </summary>
[Part("coach")]
public class BuiltCardsTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    const string Digest = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";

    /// <summary>tafs cloud's built body, in its own key order: never the bytes signed.</summary>
    const string Body = """{"label":"Refunds","agent_id":"refunds","cards":[{"subject":"refunds","id":"refunds-reads","domain":"gateway","grants":[{"action":"list_charges"}]}],"openings_digest":"od_1"}""";

    /// <summary>The same body as its canonical JSON (JCS): what this PC previews, signs and sends.</summary>
    const string Canonical = """{"agent_id":"refunds","cards":[{"domain":"gateway","grants":[{"action":"list_charges"}],"id":"refunds-reads","subject":"refunds"}],"label":"Refunds","openings_digest":"od_1"}""";

    const string Preview = """{"agent_id":"refunds","card_title":"Refunds","cards":[{"id":"refunds-reads","title":"Reads","lines":["List charges: reads only"]}],"openings_digest":"od_1"}""";

    const string Request = "{\"id\": \"draft\", \"method\": \"POST\", \"path\": \"/v1/me/agent-drafts\", \"body\": " + Body + "}";

    static string Ask(string more = "", string scheme = "\"kiff.request.v1\"", string message = "", string request = "") =>
        "{\"outcome\": \"sign\", \"ask\": {\"id\": \"ask_3\", \"step\": \"built_cards\", \"scheme\": " + scheme
        + ", \"message\": \"" + message + "\", \"reason\": \"Set up Refunds\", \"key\": \"critical\", \"request\": "
        + (request.Length > 0 ? request : Request)
        + ", \"preview\": {\"card_title\": \"tafs cloud's title\", \"cards\": [{\"id\": \"refunds-reads\", \"lines\": [\"tafs cloud's line\"]}]}" + more + "}}";

    sealed class Fakes
    {
        public string AskAnswer { get; init; } = Ask();
        public CloudRead? DraftRead { get; init; }
        public CloudRead? PreviewRead { get; init; }
        public bool Approves { get; init; } = true;
        public Exception? Hello { get; init; }
        public (int, string) Made { get; init; } = (201, """{"id": "dr_9", "status": "draft"}""");
        public bool Unreached { get; init; }
        public List<string> Sent { get; } = [];
        public string? AskSent;
        public string? ReportSent;
        public (string Title, IReadOnlyList<CardWords> Cards)? Shown;
        int proofs;
        readonly TestSigner key = new();

        public ApproveCalls Calls => new(
            () => { Sent.Add($"proof{++proofs}"); return Task.FromResult<string?>($"proof{proofs}"); },
            (path, body, proof) =>
            {
                AskSent = Encoding.UTF8.GetString(body);
                Sent.Add($"ask {path}");
                return Task.FromResult(CloudRead.Of(JsonDocument.Parse(AskAnswer).RootElement));
            },
            (path, body) => { Sent.Add($"hello {path}"); return Task.FromResult(("KIFF-Passkey-Assertion", "t=x,a=y")); },
            (path, body, signature) => { Sent.Add($"confirm {path}"); return Task.FromResult((200, "{}")); },
            async message => { Sent.Add("sign report"); return await key.SignDerAsync(message); },
            (path, body, signature, proof) =>
            {
                Sent.Add($"report {path}");
                ReportSent = Encoding.UTF8.GetString(body);
                return Task.FromResult(CloudRead.Of(JsonDocument.Parse("""{"outcome": "answered", "answer": "approved", "note": "Approved"}""").RootElement));
            },
            () => "2026-12-18T20:30:00.000Z", () => true, e => $"0x{e.HResult:X8}",
            Built: new BuiltCardsCalls(
                id => { Sent.Add($"draft {id}"); return Task.FromResult(DraftRead ?? CloudRead.Of(JsonDocument.Parse("""{"id": "d_01", "agent_id": "refunds"}""").RootElement)); },
                bytes =>
                {
                    Sent.Add($"preview {Encoding.UTF8.GetString(bytes)}");
                    return Task.FromResult(PreviewRead ?? CloudRead.Of(JsonDocument.Parse(Preview).RootElement));
                },
                (title, cards) => { Shown = (title, cards); Sent.Add("shown"); return Task.FromResult(Approves); },
                (path, bytes) =>
                {
                    if (Hello is { } e) return Task.FromException<(string, string)>(e);
                    Sent.Add($"hello {path} {Encoding.UTF8.GetString(bytes)}");
                    return Task.FromResult(("KIFF-Passkey-Assertion", "t=x,a=y"));
                },
                (path, bytes, signature) =>
                {
                    Sent.Add($"send {path} {Encoding.UTF8.GetString(bytes)} {signature.Header}");
                    return Unreached ? Task.FromException<(int, string)>(new HttpRequestException("x")) : Task.FromResult(Made);
                }));

        public Task<ApproveResult> Approve(CoachCard? card = null, bool offer = true) =>
            CoachApproval.ApproveAsync(En, "taf_coach", card ?? Card, "t_01", "s1", Digest, "v3", Calls, offerBuilt: offer);

        public bool Signed => Sent.Any(s => s.StartsWith("hello", StringComparison.Ordinal) || s.StartsWith("send", StringComparison.Ordinal));
    }

    static readonly CoachCard Card = new("approval", "a1") { Grant = "g_01", Draft = "d_01" };

    [Fact]
    public async Task KIFF_s_words_for_the_canonical_bytes_are_shown_then_signed_once_sent_and_the_draft_reported()
    {
        var f = new Fakes();
        Assert.Equal(new ApproveResult("Approved", ReadAgain: true), await f.Approve());
        Assert.Equal([
            "proof1", "ask /v1/tafs/taf_coach/components/a1/approval", "draft d_01", $"preview {Canonical}", "shown",
            $"hello /v1/me/agent-drafts {Canonical}", $"send /v1/me/agent-drafts {Canonical} KIFF-Passkey-Assertion",
            "proof2", "sign report", "report /v1/tafs/taf_coach/components/a1/approval/ask_3"], f.Sent);
        // KIFF's title and lines, never tafs cloud's relayed preview.
        Assert.Equal("Refunds", f.Shown!.Value.Title);
        Assert.Equal(["List charges: reads only"], f.Shown.Value.Cards.Single().Lines);
        Assert.Equal("""{"result":"confirmed","draft":"dr_9","session":"s1"}""", f.ReportSent);
        Assert.Contains("\"can\":[\"built_cards\"]", f.AskSent);
    }

    /// <summary>Offered only where this PC signs it: an app's Card with a draft, never a grant in the owner's own Chrome.</summary>
    [Fact]
    public async Task The_built_set_is_offered_only_where_this_PC_signs_it_and_signed_only_where_offered()
    {
        var chrome = new Fakes();
        Assert.Equal(new ApproveResult(En.Get("coach.ask_not_this_cards")), await chrome.Approve(offer: false));
        Assert.DoesNotContain("\"can\"", chrome.AskSent);
        Assert.False(chrome.Signed);
        Assert.DoesNotContain("shown", chrome.Sent);
        var noDraft = new Fakes();
        await noDraft.Approve(Card with { Draft = null });
        Assert.DoesNotContain("\"can\"", noDraft.AskSent);
        Assert.False(noDraft.Signed);
    }

    /// <summary>The ask read whole: KIFF's draft route alone, posted, with no message to sign; anything else signs nothing.</summary>
    [Theory]
    [InlineData("another scheme", "\"kiff.requests.v1\"", "", "")]
    [InlineData("no scheme", "null", "", "")]
    [InlineData("a message to sign", "\"kiff.request.v1\"", "tafs.cards.v1|t_01|d_01|v3", "")]
    [InlineData("KIFF's preview route", "\"kiff.request.v1\"", "", """{"id": "draft", "method": "POST", "path": "/v1/me/agent-drafts/preview", "body": BODY}""")]
    [InlineData("the gateway's route", "\"kiff.request.v1\"", "", """{"id": "draft", "method": "POST", "path": "/v1/connections/batch", "body": BODY}""")]
    [InlineData("a draft's own route", "\"kiff.request.v1\"", "", """{"id": "draft", "method": "POST", "path": "/v1/me/agent-drafts/d_01/confirm", "body": BODY}""")]
    [InlineData("another method", "\"kiff.request.v1\"", "", """{"id": "draft", "method": "PUT", "path": "/v1/me/agent-drafts", "body": BODY}""")]
    [InlineData("another request", "\"kiff.request.v1\"", "", """{"id": "connect", "method": "POST", "path": "/v1/me/agent-drafts", "body": BODY}""")]
    public async Task An_ask_that_isn_t_KIFF_s_draft_route_signs_nothing(string what, string scheme, string message, string request)
    {
        var f = new Fakes { AskAnswer = Ask(scheme: scheme, message: message, request: request.Replace("BODY", Body)) };
        var result = await f.Approve();
        Assert.True(result.Note == En.Get("coach.ask_not_this_cards") || result.ReadAgain, what);
        Assert.False(f.Signed, what);
        Assert.DoesNotContain("shown", f.Sent);
    }

    /// <summary>A request with more than its four keys, or a body that isn't an object, isn't an answer this PC reads.</summary>
    [Theory]
    [InlineData("""{"id": "draft", "method": "POST", "path": "/v1/me/agent-drafts", "body": {}, "signed_at": "x"}""")]
    [InlineData("""{"id": "draft", "method": "POST", "path": "/v1/me/agent-drafts", "body": "{}"}""")]
    [InlineData("""{"id": "draft", "method": "POST", "path": "/v1/me/agent-drafts"}""")]
    public void The_request_is_read_whole(string request) =>
        Assert.Null(CoachApproval.Read(JsonDocument.Parse(Ask(request: request)).RootElement));

    /// <summary>Whose Cards: the card's own draft's agent, from KIFF. A body for another agent, or a Card for one, signs nothing.</summary>
    [Fact]
    public async Task The_Cards_are_the_card_s_own_draft_s_agent_s()
    {
        var other = new Fakes { DraftRead = CloudRead.Of(JsonDocument.Parse("""{"id": "d_01", "agent_id": "nora"}""").RootElement) };
        Assert.Equal(new ApproveResult(En.Get("coach.ask_not_this_cards")), await other.Approve());
        Assert.False(other.Signed);
        var none = new Fakes { DraftRead = CloudRead.Of(JsonDocument.Parse("""{"id": "d_01"}""").RootElement) };
        Assert.Equal(new ApproveResult(En.Get("coach.ask_not_this_cards")), await none.Approve());
        Assert.DoesNotContain(none.Sent, s => s.StartsWith("preview", StringComparison.Ordinal));
    }

    /// <summary>KIFF not answering the draft or the preview: nothing shown, and the card says why.</summary>
    [Fact]
    public async Task Unread_KIFF_shows_and_signs_nothing()
    {
        var draft = new Fakes { DraftRead = new CloudRead(null, "offline") };
        Assert.Equal(new ApproveResult(En.Get("connect.approve_not_read", ("why", "offline"))), await draft.Approve());
        var preview = new Fakes { PreviewRead = new CloudRead(null, "offline") };
        Assert.Equal(new ApproveResult(En.Get("connect.approve_not_read", ("why", "offline"))), await preview.Approve());
        Assert.False(draft.Signed || preview.Signed);
        Assert.DoesNotContain("shown", draft.Sent.Concat(preview.Sent));
    }

    /// <summary>A preview that words something else, or has no title of KIFF's: nothing is shown or signed.</summary>
    [Theory]
    [InlineData("""{"agent_id":"refunds","cards":[{"id":"refunds-reads","lines":["x"]}],"openings_digest":"od_1"}""")]
    [InlineData("""{"agent_id":"refunds","card_title":" ","cards":[{"id":"refunds-reads","lines":["x"]}],"openings_digest":"od_1"}""")]
    [InlineData("""{"agent_id":"refunds","card_title":"Refunds","cards":[{"id":"refunds-other","lines":["x"]}],"openings_digest":"od_1"}""")]
    [InlineData("""{"agent_id":"refunds","card_title":"Refunds","cards":[{"id":"refunds-reads","lines":["x"]}],"openings_digest":"od_2"}""")]
    public async Task What_KIFF_didn_t_word_with_its_title_is_never_shown(string preview)
    {
        var f = new Fakes { PreviewRead = CloudRead.Of(JsonDocument.Parse(preview).RootElement) };
        Assert.Equal(new ApproveResult(En.Get("coach.ask_not_this_cards")), await f.Approve());
        Assert.DoesNotContain("shown", f.Sent);
        Assert.False(f.Signed);
    }

    /// <summary>Cancel on the screen, or Windows Hello closed: nothing signed or sent, and nothing reported.</summary>
    [Fact]
    public async Task Cancel_sends_and_reports_nothing()
    {
        var cancel = new Fakes { Approves = false };
        Assert.Equal(new ApproveResult(En.Get("common.not_done_unconfirmed")), await cancel.Approve());
        Assert.False(cancel.Signed);
        Assert.Null(cancel.ReportSent);
        var hello = new Fakes { Hello = new OperationCanceledException() };
        Assert.Equal(new ApproveResult(En.Get("approval.cancelled_nothing_approved_request_kept")), await hello.Approve());
        Assert.DoesNotContain(hello.Sent, s => s.StartsWith("send", StringComparison.Ordinal));
        Assert.Null(hello.ReportSent);
    }

    /// <summary>KIFF's refusal, no answer, or no draft named: reported as failed, with why, and no draft.</summary>
    [Fact]
    public async Task What_KIFF_didn_t_make_is_reported_as_failed()
    {
        var refused = new Fakes { Made = (409, """{"error": "draft_exists"}""") };
        await refused.Approve();
        Assert.Equal("""{"result":"failed","why":"draft_exists","session":"s1"}""", refused.ReportSent);
        var unreached = new Fakes { Unreached = true };
        await unreached.Approve();
        Assert.Equal("failed", JsonDocument.Parse(unreached.ReportSent!).RootElement.GetProperty("result").GetString());
        Assert.Equal(En.Get("error.offline"), JsonDocument.Parse(unreached.ReportSent!).RootElement.GetProperty("why").GetString());
        var unnamed = new Fakes { Made = (201, """{"status": "draft"}""") };
        await unnamed.Approve();
        Assert.Equal(En.Get("coach.no_draft_named"), JsonDocument.Parse(unnamed.ReportSent!).RootElement.GetProperty("why").GetString());
        Assert.False(JsonDocument.Parse(unnamed.ReportSent!).RootElement.TryGetProperty("draft", out _));
    }

    /// <summary>The card's mark said it signs no Card: the built set isn't signed, and the card is read again.</summary>
    [Fact]
    public void Built_cards_signs_a_Card()
    {
        Assert.True(CoachApproval.StepMatchesMark(new CardSigns(true, null, null), "built_cards"));
        Assert.False(CoachApproval.StepMatchesMark(new CardSigns(false, null, null), "built_cards"));
        Assert.True(CoachApproval.StepMatchesMark(null, "built_cards"));
    }
}
