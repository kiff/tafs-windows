using System.Net.Http;
using System.Text.Json;
using Tafs.Core.Approvals;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Coach;

/// <summary>How Start ended: Coach started, or why not.</summary>
public enum StartOutcome { Started, CantApprove, Cancelled, FirstStart, Failed, Changed }

/// <summary>What Start came to, with the person's words for why when it didn't, and Coach's id once it's there.</summary>
public sealed record StartResult(StartOutcome Outcome, string? Why = null, string? Coach = null)
{
    public bool Started => Outcome == StartOutcome.Started;

    /// <summary>Coach talked first: its agent alone, with no Card and no Windows Hello, and planque not set up yet.</summary>
    public bool TalkedFirst { get; init; }
}

/// <summary>
/// What Start sends, and how, given by the app and faked in tests. <see cref="SignDraft"/> signs a draft with this PC's
/// passkey, which is its one Windows Hello. <see cref="SignTogether"/> signs tafs cloud's pair once, the same way
/// (<see cref="RequestsTogether"/>); <see cref="SendBatch"/> sends its batch
/// to KIFF's gateway. <see cref="Confirm"/> asks Windows Hello over a message. Each send throws
/// <see cref="HttpRequestException"/> when not reached. <see cref="SignedAt"/> is <see cref="SigningTime.Next"/>'s time, kept as
/// written. <see cref="Current"/> says whether the session Start began in is still signed in.
/// </summary>
public sealed record StartCalls(
    Func<Task<CloudRead>> ReadSetup,
    Func<byte[], byte[], Task> Confirm,
    Func<byte[], string, Task<(string Header, string Value)>> SignDraft,
    Func<StartRequest, StartRequest, string, Task<(string Header, string Batch, string Draft)>> SignTogether,
    Func<Task<EnrolResult>> Enrol,
    Func<byte[], (string Header, string Value), Task<(int Status, string Body)>> SendBatch,
    Func<byte[], (string Header, string Value), Task<(int Status, string Body)>> SubmitDraft,
    Func<byte[], Task<CloudRead>> Claim,
    Func<string> SignedAt,
    Func<bool> Current,
    Func<Task>? KeepAlerts = null)
{
    /// <summary>tafs cloud's first start as Start's screen showed it, when it did: after a Card step, only that is signed.</summary>
    public FirstStart? Shown { get; init; }

    /// <summary>
    /// KIFF's preview of a first start's draft, over this PC's own session, as <see cref="SignCheck"/> reads it: the draft's
    /// canonical bytes to <c>POST /v1/me/agent-drafts/preview</c>, or, with the tools batch signed with it, both to the
    /// gateway's <c>POST /v1/connections/batch/preview</c>. Set, a first start signs only a draft KIFF words for this PC, and
    /// sends those canonical bytes; none, the draft is signed as tafs cloud served it.
    /// </summary>
    public Func<StartRequest, StartRequest?, Task<CloudRead>>? Preview { get; init; }

    /// <summary>Coach's own control server at this app's tafs cloud (<c>…/v1/mcp</c>), which a tools batch must connect.</summary>
    public string Mcp { get; init; } = "";

    /// <summary>
    /// A talks-first draft signed by this session's TPM key with no Windows Hello (<c>KIFF-Device-Signature</c> over
    /// <c>kiff.request.v1</c> for <c>POST /v1/me/agent-drafts</c>), as the iPhone's <c>signConfirmed</c>; none, and Coach
    /// doesn't talk first on this PC.
    /// </summary>
    public Func<byte[], string, Task<(string Header, string Value)>>? SignDevice { get; init; }

    /// <summary>
    /// Started from Send in Coach's talks-first box, as the iPhone's <c>startCoachTalksFirst</c>: only the talks-first way.
    /// When tafs cloud's start isn't that any more, nothing is signed or asked, and Start comes back <see cref="StartOutcome.Changed"/>
    /// to be read and drawn again: a Send never raises Windows Hello for a screen that wasn't shown.
    /// </summary>
    public bool TalksFirstOnly { get; init; }
}

/// <summary>
/// Starting Coach, as the iPad's <c>AppModel.startSetup</c> from Start (<c>SetupChatView.introBefore</c>): planque first, as
/// its <c>setUpPlanque</c>, then Setup from a draft with no tools, whose key tafs cloud claims, so the key never reaches this
/// PC. Behind one Windows Hello, as the iPad's one Face ID: only a passkey session that knows its passkey starts Coach. A key
/// session's device key asks no one, so it never gives the authority Start gives; a view session can't approve. Any of them may
/// start Coach talking first (<see cref="MayTalkFirst"/>): talking to Coach is no act.
/// </summary>
public static class CoachStart
{
    public const string SetupPath = "/v1/setup";
    public const string DraftPath = "/v1/me/agent-drafts";

    /// <summary>KIFF's gateway, as the iPad's <c>KIFFClient.gatewayURL</c>: where Coach's tools batch goes, with the session's token.</summary>
    public static readonly Uri Gateway = new("https://mcp.kiff.dev");

    /// <summary>Whether a call may go to the gateway: https, on exactly its host, on the default port, with no user in it.</summary>
    public static bool IsGateway(Uri url) =>
        url.IsAbsoluteUri && url.Scheme == Uri.UriSchemeHttps && url.UserInfo.Length == 0 && url.IsDefaultPort
        && string.Equals(url.Host, Gateway.Host, StringComparison.OrdinalIgnoreCase);

    /// <summary>Setup's agent in KIFF, as the iPad's <c>AppModel.setupAgent</c>.</summary>
    public const string SetupAgent = "setup";

    /// <summary>
    /// Coach's agent in KIFF as tafs cloud names it in <c>GET /v1/setup</c> (<c>setup.kiff_agent</c>: the agent Setup's key
    /// is bound to, the Mac's <c>Coach.kiffAgent</c>, the iPhone's <c>setupTaf.kiffAgent</c>), which KIFF's held calls name
    /// as their <c>subject</c> when they're Coach's. None before Coach is started, or when it names none or a blank one.
    /// </summary>
    public static string? AgentOf(JsonElement setup) =>
        Lenient.Field(setup, "setup") is { ValueKind: JsonValueKind.Object } s && Lenient.Text(s, "kiff_agent") is { } agent
        && agent.Trim() is { Length: > 0 } trimmed ? trimmed : null;

    /// <summary>What Start confirms, as the iPad's Face ID prompt signs it: <c>tafs.setup.v1|{tenant}</c>.</summary>
    public static byte[] Message(string tenant) => System.Text.Encoding.UTF8.GetBytes($"tafs.setup.v1|{tenant}");

    /// <summary>Setup's draft, as the iPad's <c>submitNoToolsDraft(agentID: "setup", label: "Setup")</c>: an agent that holds no tools.</summary>
    public static byte[] DraftBody() => JsonSerializer.SerializeToUtf8Bytes(new { agent_id = SetupAgent, label = "Setup", no_tools = true });

    /// <summary>tafs cloud's claim of the draft's key, as the iPad's <c>TafsCloud.startSetup</c>.</summary>
    public static byte[] ClaimBody(string draftId, string claimSecret) =>
        JsonSerializer.SerializeToUtf8Bytes(new { draft_id = draftId, claim_secret = claimSecret });

    /// <summary>
    /// tafs cloud's claim from a session that approves nothing (kiff/tafs docs/coach.md, "A device that approves nothing starts
    /// Coach too"): KIFF's <c>sealed_claim</c>, sealed to tafs cloud, sent exactly as it came. Only tafs cloud opens it; this PC
    /// never reads what's inside, so it never holds what mints Coach's key.
    /// </summary>
    public static byte[] SealedClaimBody(string draftId, string sealedClaim) =>
        JsonSerializer.SerializeToUtf8Bytes(new { draft_id = draftId, sealed_claim = sealedClaim });

    /// <summary>
    /// Setup's draft signed as an approval, as the iPad's under its biometric Face ID: <c>KIFF-Passkey-Assertion</c> by this
    /// PC's passkey, which shows Windows Hello, over exactly <paramref name="body"/> at <paramref name="signedAt"/>, which is
    /// what's sent. Anything but a passkey session that knows its passkey fails closed: nothing is signed.
    /// </summary>
    public static async Task<(string Header, string Value)> SignDraftAsync(KeptSession session, PasskeyApprover? passkey,
        byte[] body, string signedAt, CancellationToken cancel = default)
    {
        if (session.Mode != ApprovalMode.Passkey || passkey is null) throw new PasskeyRefusedException("only this PC's passkey signs the draft");
        return (PasskeyApprover.HeaderName, await passkey.ApproveAsync(session.Tenant, "POST", DraftPath, body, signedAt, cancel));
    }

    /// <summary>Whether this session may start Coach at all: only a passkey session that knows its passkey.</summary>
    /// <summary>Coach's own control server at this app's tafs cloud, as the iPhone's <c>coachMCP</c>: <c>{api}/v1/mcp</c>.</summary>
    public static string Mcp(Uri api) => new Uri(api, "/v1/mcp").AbsoluteUri;

    public static bool MayStart(KeptSession session) => session.Mode == ApprovalMode.Passkey && session.PasskeyId is not null;

    /// <summary>
    /// KIFF's refusal as the iPad's <c>KIFFClient.send</c> reads it: a 401 is signed out of KIFF; otherwise KIFF's <c>error</c>,
    /// else "KIFF answered {status}". Never tafs cloud's reading.
    /// </summary>
    public static string KiffRefused(WordBook w, int status, string body)
    {
        if (status == 401) return w.Get("error.signed_out");
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (Lenient.Text(doc.RootElement, "error") is { Length: > 0 } error) return error;
        }
        catch (JsonException) { }
        return w.Get("error.kiff_answered", ("status", status.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// Starts Coach, in the iPad's order: planque first unless it's ready, then, with no Coach yet, Setup's draft and tafs
    /// cloud's claim of its key. The one confirmation comes before anything is sent: for a passkey session, Windows Hello
    /// asserting Setup's draft itself, built in full first (as the iPad's prepared requests), or, with Coach already there,
    /// over <see cref="Message"/>. <c>/v1/setup</c> is read before it, so nothing is asked for what won't be sent.
    /// With tafs cloud's first start (<see cref="FirstStart"/>, as the iPad's <c>startCoachTogether</c>), its draft goes in
    /// place of Setup's: alone, signed as Setup's is; or with the tools batch, both signed once (<c>kiff.requests.v1</c>, by
    /// this PC's passkey, its one Windows Hello, in KIFF's <c>KIFF-Passkey-Assertion</c> with <c>with=</c>), the batch first
    /// and the draft once the batch answered. With tafs cloud's talks-first start, Coach's agent alone, signed by the device key
    /// with no Windows Hello (<see cref="TalkFirstAsync"/>), for a key session too.
    /// </summary>
    public static async Task<StartResult> StartAsync(WordBook w, KeptSession session, bool planqueReady, StartCalls calls)
    {
        var cant = new StartResult(StartOutcome.CantApprove, w.Get("approval.device_can_not_approve_approve"));
        if (!MayStart(session) && !MayTalkFirst(session, calls)) return cant;
        var read = await calls.ReadSetup();
        if (read.Answer is not { } setup) return Failed(w, read.Why);
        var coach = Lenient.Text(Lenient.Field(setup, "setup") ?? default, "id");
        // Coach talks first: its agent alone, signed by the device key with no Windows Hello, and nothing else.
        if (coach is null && MayTalkFirst(session, calls) && FirstStart.Read(setup) is { TalksFirstStartable: true } talk)
            return await TalkFirstAsync(w, talk, calls);
        if (calls.TalksFirstOnly) return new(StartOutcome.Changed, w.Get("version.out_of_date_card"));
        if (!MayStart(session)) return cant;
        if (coach is not null && planqueReady) return new(StartOutcome.Started, Coach: coach);
        var first = coach is null && FirstStart.Read(setup) is { Startable: true } f ? f : null;
        // Signed only as Start's own screen draws it (its words, Coach's Cards in KIFF's): the tools step that shows them
        // otherwise isn't on this PC yet.
        if (first is { OneScreen: false }) return new(StartOutcome.FirstStart);
        // After a Card step (or before one the person hasn't seen), only what it showed is signed, as the iPhone's startSetup:
        // this read's requests byte for byte, its plain list exactly the draft's Cards, and its batch Coach's own. On any
        // difference nothing is signed or sent, and the step is drawn again from this read, to read and approve again.
        if ((first is { CardStep: true } || calls.Shown is { CardStep: true })
            && (first is not { CardStep: true } || calls.Shown is not { CardStep: true } shown || !shown.SignsAsShown(first)
                || !first.CardStepSigns(calls.Mcp)))
            return new(StartOutcome.Changed, w.Get("version.out_of_date_card"));

        // Shown = signed from this PC's own read of KIFF (SignCheck): the draft's canonical bytes are previewed, and signed and
        // sent only if KIFF words them, every Card and nothing else, for Coach. A preview that doesn't answer starts nothing;
        // one that words something else is a changed start, read and drawn again.
        StartRequest? worded = null;
        // No way to ask KIFF's preview is no start: a draft is never signed as tafs cloud served it, unread.
        if (coach is null && first is { Draft: not null } && calls.Preview is null) return Failed(w, null);
        if (coach is null && first is { Draft: { } served } && calls.Preview is { } preview)
        {
            if (SignCheck.Canonical(served.Body) is not { } canonical) return new(StartOutcome.Changed, w.Get("version.out_of_date_card"));
            var asked = served with { Body = canonical };
            var read2 = await preview(asked, first.Connect);
            if (!calls.Current()) return new(StartOutcome.Cancelled);
            if (read2.Answer is not { } answer) return Failed(w, read2.Why);
            if (SignCheck.Draft(canonical, answer, first.AgentId) is null) return new(StartOutcome.Changed, w.Get("version.out_of_date_card"));
            worded = asked;
        }

        byte[]? draft = null;
        (string Header, string Value) signature = default;
        (string Header, string Batch, string Draft)? together = null;
        // Windows Hello closed by the person: "Cancelled. Nothing changed.", as Refuse and Your step say it. One that doesn't
        // verify, or a sign-out meanwhile, stays quiet, as before.
        var closed = false;
        StartResult Stopped() => new(StartOutcome.Cancelled, closed && calls.Current() ? w.Get("approval.cancelled") : null);
        async Task Hello(byte[] id, byte[] message)
        {
            try { await calls.Confirm(id, message); }
            catch (OperationCanceledException) { closed = true; throw; }
        }
        if (coach is null)
        {
            draft = worded?.Body ?? first?.Draft!.Body ?? DraftBody();
            // A Windows Hello closed or not verified stops quietly, as the iPad's failed Face ID: nothing is sent.
            try
            {
                if (first is { Together: true }) together = await calls.SignTogether(first.Connect!, worded ?? first.Draft!, calls.SignedAt());
                else signature = await calls.SignDraft(draft, calls.SignedAt());
            }
            catch (OperationCanceledException)
            {
                closed = true;
                return Stopped();
            }
            catch (PasskeyRefusedException) { return new(StartOutcome.Cancelled); }
        }
        else if (await PlanqueEnrolment.GateAsync(w, session, Hello, Message(session.Tenant)) is { } stopped)
        {
            return stopped.Outcome == EnrolOutcome.Cancelled ? Stopped() : new(StartOutcome.Failed, stopped.Why);
        }
        // Signed out meanwhile: nothing more is sent, as the iPad's accountGeneration checks after each await.
        if (!calls.Current()) return new(StartOutcome.Cancelled);

        // KIFF's alerts kept with tafs cloud, behind the Windows Hello just asked, as the iPad's keepKIFFAlerts before planque.
        // Best effort: nothing here stops Start.
        if (calls.KeepAlerts is { } keepAlerts)
        {
            // Whatever goes wrong keeping them, Start goes on: only a cancellation is Start's own to stop for.
            try { await keepAlerts(); }
            catch (Exception e) when (e is not OperationCanceledException) { }
        }
        if (!calls.Current()) return new(StartOutcome.Cancelled);

        if (!planqueReady)
        {
            EnrolResult enrol;
            // planque's enrolment is signed inside KIFF's approval window: a Windows Hello closed there sends nothing.
            try { enrol = await calls.Enrol(); }
            catch (OperationCanceledException)
            {
                closed = true;
                return Stopped();
            }
            if (!calls.Current()) return new(StartOutcome.Cancelled);
            if (!enrol.Ready) return new(StartOutcome.Failed, enrol.Why);
        }
        if (coach is not null) return new(StartOutcome.Started, Coach: coach);

        int status;
        string body;
        if (together is { } pair)
        {
            // The batch first; the draft only once it answered, as the iPad's sendTogether.
            try { (status, body) = await calls.SendBatch(first!.Connect!.Body, (pair.Header, pair.Batch)); }
            catch (HttpRequestException) { return Failed(w, CloudRead.Unreached(w).Why); }
            if (!calls.Current()) return new(StartOutcome.Cancelled);
            if (status is < 200 or > 299) return Failed(w, KiffRefused(w, status, body));
            signature = (pair.Header, pair.Draft);
        }
        try { (status, body) = await calls.SubmitDraft(draft!, signature); }
        catch (HttpRequestException) { return Failed(w, CloudRead.Unreached(w).Why); }
        if (!calls.Current()) return new(StartOutcome.Cancelled);
        if (status is < 200 or > 299) return Failed(w, KiffRefused(w, status, body));
        // No claim secret: tafs cloud's first start wraps it in "Couldn't start.", as the iPad's catch; Setup's own draft says it bare.
        if (Drafted(body) is not { Secret: { } secret } made)
            return first is null ? new(StartOutcome.Failed, w.Get("kiff.kiff_did_not_answer_expected")) : Failed(w, w.Get("kiff.kiff_did_not_answer_expected"));
        var claimed = await calls.Claim(ClaimBody(made.Id, secret));
        if (claimed.Answer is not { } c) return Failed(w, claimed.Why);
        return Lenient.Text(Lenient.Field(c, "setup") ?? default, "id") is { } started
            ? new(StartOutcome.Started, Coach: started)
            : Failed(w, w.Get("error.ours"));
    }

    /// <summary>
    /// Whether this session may start Coach talking first: any session with a device key to sign the draft, a view session
    /// too, since talking to Coach is no act (kiff/tafs docs/coach.md). Whether it's offered is tafs cloud's: it serves the
    /// talks-first start to a view session only while it holds the key KIFF seals that session's claim to. It needs no
    /// Windows Hello.
    /// </summary>
    public static bool MayTalkFirst(KeptSession session, StartCalls calls) => calls.SignDevice is not null;

    /// <summary>
    /// Coach talks before its own Cards, as the iPhone's <c>startCoachTalksFirst</c>: tafs cloud's one draft, exactly as served
    /// (<see cref="FirstStart.TalksFirstStartable"/>), signed by the device key with no Windows Hello, sent to KIFF, then its
    /// key claimed by tafs cloud as ever. It grants nothing: KIFF's gateway offers an agent only the tools a Card of its own
    /// covers. No planque and no alerts here: those come with Coach's tools, under their own approval.
    /// </summary>
    static async Task<StartResult> TalkFirstAsync(WordBook w, FirstStart talk, StartCalls calls)
    {
        var draft = talk.Draft!.Body;
        var signature = await calls.SignDevice!(draft, calls.SignedAt());
        if (!calls.Current()) return new(StartOutcome.Cancelled);
        int status;
        string body;
        try { (status, body) = await calls.SubmitDraft(draft, signature); }
        catch (HttpRequestException) { return Failed(w, CloudRead.Unreached(w).Why); }
        if (!calls.Current()) return new(StartOutcome.Cancelled);
        if (status is < 200 or > 299) return Failed(w, KiffRefused(w, status, body));
        if (Drafted(body) is not { } made) return Failed(w, w.Get("kiff.kiff_did_not_answer_expected"));
        // KIFF answers a session that approves with the claim secret, and one that approves nothing with the claim sealed to
        // tafs cloud: exactly one of them goes on, as it came.
        var claimed = await calls.Claim(made.Secret is { } s ? ClaimBody(made.Id, s) : SealedClaimBody(made.Id, made.Sealed!));
        if (!calls.Current()) return new(StartOutcome.Cancelled);
        if (claimed.Answer is not { } c) return Failed(w, claimed.Why);
        return Lenient.Text(Lenient.Field(c, "setup") ?? default, "id") is { } started
            ? new(StartOutcome.Started, Coach: started) { TalkedFirst = true }
            : Failed(w, w.Get("error.ours"));
    }

    static StartResult Failed(WordBook w, string? why) => new(StartOutcome.Failed, w.Get("coach.couldnt_start", ("why", why ?? "")));

    /// <summary>
    /// The draft's id and its claim, shown once in KIFF's answer to the submit: its <c>claim_secret</c>, or, from a session that
    /// approves nothing, its <c>sealed_claim</c>. Exactly one: both, or neither, isn't KIFF's answer, and nothing is claimed.
    /// </summary>
    static (string Id, string? Secret, string? Sealed)? Drafted(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (Lenient.Text(doc.RootElement, "id") is not { Length: > 0 } id) return null;
            var secret = Lenient.Text(doc.RootElement, "claim_secret") is { Length: > 0 } s ? s : null;
            var sealedClaim = Lenient.Text(doc.RootElement, "sealed_claim") is { Length: > 0 } c ? c : null;
            return (secret is null) != (sealedClaim is null) ? (id, secret, sealedClaim) : null;
        }
        catch (JsonException) { return null; }
    }
}
