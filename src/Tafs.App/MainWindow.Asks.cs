using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.SignIn;

namespace Tafs.App;

/// <summary>
/// A held call's Approve once asked of the phone, while this PC can't approve (design/2026-12-15-computer-asks-phone.md, the
/// computer's screen): the ask names the hold with no body (<see cref="Asks.NoBody"/>), signed by the device key with nothing
/// asked of the person, since it grants nothing. The phone reads the hold itself and signs its own answer. Needs you shows who it
/// went to and the time left, with Cancel; once it ends, how (<see cref="HeldAskScreen"/>), and an approval reads Home again.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>Each held call's ask, by its KIFF id, while it's being sent, open, or ended and still shown.</summary>
    readonly Dictionary<string, HeldAsk> heldAsks = [];

    /// <summary>How often an open ask is read again: the phone's answer shows within this.</summary>
    static readonly TimeSpan AskReadEvery = TimeSpan.FromSeconds(3);

    /// <summary>
    /// "Approve on your phone instead", or Ask again: the hold's Approve once sent to KIFF as an ask, for a session that may ask
    /// and a hold this PC answers. One ask at a time per hold; a sign-out meanwhile ends it quietly.
    /// </summary>
    async Task AskPhoneAsync(HeldCall call)
    {
        if (App.Sessions.Kept() is not { } session || sampleHeld || !HeldAskScreen.Offers(call) || call.KiffId is not { } id) return;
        // One ask at a time per hold: an open one past its end and the grace isn't open any more (no answer came).
        if (heldAsks.TryGetValue(id, out var now)
            && (now.Sending || now.Asked is { } open && !open.Status.IsOver() && !AskLines.PastGrace(open, DateTimeOffset.UtcNow))) return;
        if (!Asks.MayAsk(session) || !TpmKey.Exists(session.KeyName) || !HeldAnswers.CanAnswer(call, session.Tenant, true)) return;
        var reading = sessions;
        heldAsks[id] = new HeldAsk(Sending: true);
        ShowHeld(held);
        var calls = new KiffAskCalls(session.AccessToken, App.Words.Language);
        Sent sent;
        try
        {
            using var key = TpmKey.Open(session.KeyName);
            sent = await AskFlow.AskAsync(session, "POST", HeldAnswers.Path(id, new HeldAnswer.ApproveOnce()), [], key, SigningTime.Next(DateTimeOffset.UtcNow), calls);
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or InvalidOperationException)
        {
            sent = new Sent(SentKind.Failed);
        }
        if (reading != sessions) return;
        switch (sent.Kind)
        {
            case SentKind.Asked when sent.Asked is { } asked:
                heldAsks[id] = new HeldAsk(Asked: asked);
                ShowHeld(held);
                await WaitOnAskAsync(id, asked, calls, reading);
                return;
            case SentKind.SignedOut:
                heldAsks.Remove(id);
                await SessionRefusedAsync();
                return;
            case SentKind.Refused:
                heldAsks[id] = new HeldAsk(Refused: sent.Refused, RefusedPhone: sent.RefusedPhone);
                break;
            case SentKind.NotAsked:
                heldAsks.Remove(id);
                break;
            default:
                heldAsks[id] = new HeldAsk(Failed: true);
                break;
        }
        ShowHeld(held);
    }

    /// <summary>
    /// Reads the open ask again every few seconds until it ends (or a little past its end), drawing each change. Done, Home and
    /// Needs you are read again: the phone's answer took the call. Another ask for this hold since, or a sign-out, stops it.
    /// </summary>
    async Task WaitOnAskAsync(string id, Asked asked, IAskCalls calls, int reading)
    {
        var stopAt = AskEnd(asked) + AskLines.Grace;
        while (!asked.Status.IsOver() && DateTimeOffset.UtcNow < stopAt)
        {
            await Task.Delay(AskReadEvery);
            if (reading != sessions || !heldAsks.TryGetValue(id, out var still) || still.Asked?.Id != asked.Id) return;
            var read = await AskFlow.CheckAsync(asked, calls);
            if (reading != sessions || !heldAsks.TryGetValue(id, out still) || still.Asked?.Id != asked.Id) return;
            if (read.Kind == CheckedKind.SignedOut)
            {
                heldAsks.Remove(id);
                await SessionRefusedAsync();
                return;
            }
            if (read is not { Kind: CheckedKind.Now, Asked: { } fresh } || fresh.Status == asked.Status) continue;
            asked = fresh with { PhoneName = fresh.PhoneName.Length > 0 ? fresh.PhoneName : asked.PhoneName };
            Ended(id, asked);
        }
        // Still open by the last read past its end and the grace (the reads failed, or KIFF hadn't said): drawn again, so the
        // card says no answer came and its countdown stops.
        if (!asked.Status.IsOver() && reading == sessions && heldAsks.TryGetValue(id, out var last) && last.Asked?.Id == asked.Id)
            ShowHeld(held);
    }

    /// <summary>
    /// The ask as KIFF says it now: Cancelled puts the card back as it was; Done reads Home again so the call leaves Needs you
    /// with the phone's answer; anything else is drawn where it is.
    /// </summary>
    void Ended(string id, Asked asked)
    {
        if (asked.Status == AskStatus.Cancelled) heldAsks.Remove(id);
        else heldAsks[id] = new HeldAsk(Asked: asked);
        ShowHeld(held);
        if (asked.Status == AskStatus.Done && cloudRead is { } read) _ = ReadHomeAsync(read);
    }

    /// <summary>
    /// Cancel on an open ask: signed by the device key with no body; KIFF ends it as cancelled (a miss). Refused, it ended on the
    /// phone first, and the ask is read again for how.
    /// </summary>
    async Task CancelAskAsync(HeldCall call)
    {
        if (App.Sessions.Kept() is not { } session || call.KiffId is not { } id ||
            !heldAsks.TryGetValue(id, out var now) || now.Asked is not { } asked || asked.Status.IsOver()) return;
        var reading = sessions;
        var calls = new KiffAskCalls(session.AccessToken, App.Words.Language);
        Checked done;
        try
        {
            using var key = TpmKey.Open(session.KeyName);
            done = await AskFlow.CancelAsync(session, asked, key, SigningTime.Next(DateTimeOffset.UtcNow), calls);
            if (done.Kind == CheckedKind.Failed && reading == sessions) done = await AskFlow.CheckAsync(asked, calls);
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or InvalidOperationException)
        {
            done = new Checked(CheckedKind.Failed);
        }
        if (reading != sessions || !heldAsks.TryGetValue(id, out var still) || still.Asked?.Id != asked.Id) return;
        if (done.Kind == CheckedKind.SignedOut)
        {
            heldAsks.Remove(id);
            await SessionRefusedAsync();
            return;
        }
        if (done is { Kind: CheckedKind.Now, Asked: { } fresh })
            Ended(id, fresh with { PhoneName = fresh.PhoneName.Length > 0 ? fresh.PhoneName : asked.PhoneName });
    }

    /// <summary>The ask's end as KIFF said it; an end this app can't read is now, so the wait is only the grace.</summary>
    static DateTimeOffset AskEnd(Asked asked) =>
        DateTimeOffset.TryParse(asked.ExpiresAt, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal, out var end) && end - DateTimeOffset.UtcNow <= AskLines.Longest
            ? end
            : DateTimeOffset.UtcNow + (Asks.IsTime(asked.ExpiresAt) ? AskLines.Longest : TimeSpan.Zero);

    /// <summary>
    /// Coach's tools batch asked of the phone (3.1), exactly as tafs cloud served it, signed by this session's TPM key with nothing
    /// asked of the person: the ask grants nothing until the phone signs and sends it.
    /// </summary>
    async Task<Sent> AskPhoneForToolsAsync(KeptSession session, byte[] batch)
    {
        try
        {
            using var key = TpmKey.Open(session.KeyName);
            var sent = await AskFlow.AskAsync(session, "POST", "/v1/connections/batch", batch, key, SigningTime.Next(DateTimeOffset.UtcNow),
                new KiffAskCalls(session.AccessToken, App.Words.Language));
            if (sent.Kind == SentKind.SignedOut) await SessionRefusedAsync();
            return sent;
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or InvalidOperationException)
        {
            return new Sent(SentKind.Failed);
        }
    }

    /// <summary>
    /// planque's approve of a connection's grant asked of the phone (3.1), its body the digest this PC shows (and the profile's hash
    /// for a grant with one), signed by this session's TPM key with nothing asked of the person. AskFlow holds it to the session's own
    /// account and to the body KIFF takes (<see cref="Asks.GrantApproveAskable"/>).
    /// </summary>
    async Task<Sent> AskPhoneForGrantAsync(KeptSession session, string path, byte[] body)
    {
        try
        {
            using var key = TpmKey.Open(session.KeyName);
            var sent = await AskFlow.AskAsync(session, "POST", path, body, key, SigningTime.Next(DateTimeOffset.UtcNow),
                new KiffAskCalls(session.AccessToken, App.Words.Language));
            if (sent.Kind == SentKind.SignedOut) await SessionRefusedAsync();
            return sent;
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or InvalidOperationException)
        {
            return new Sent(SentKind.Failed);
        }
    }

    /// <summary>An ask read again at KIFF, as the session.</summary>
    static Task<Checked> ReadToolsAskAsync(KeptSession session, Asked asked) =>
        AskFlow.CheckAsync(asked, new KiffAskCalls(session.AccessToken, App.Words.Language));

    /// <summary>This PC's Cancel on an open ask, signed by the session's TPM key with no body.</summary>
    static async Task<Checked> CancelToolsAskAsync(KeptSession session, Asked asked)
    {
        try
        {
            using var key = TpmKey.Open(session.KeyName);
            return await AskFlow.CancelAsync(session, asked, key, SigningTime.Next(DateTimeOffset.UtcNow),
                new KiffAskCalls(session.AccessToken, App.Words.Language));
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or InvalidOperationException)
        {
            return new Checked(CheckedKind.Failed);
        }
    }

    /// <summary>An ask's calls to KIFF as the session: the signed ask, a read, and a signed Cancel. None when it wasn't reached.</summary>
    sealed class KiffAskCalls(string bearer, string language) : IAskCalls
    {
        public async Task<AskAnswer?> SendAsync(SignedAsk signed, CancellationToken cancel) =>
            await Post(Asks.Path, signed.Body, signed.Header, cancel);

        public async Task<AskAnswer?> ReadAsync(string path, CancellationToken cancel)
        {
            try
            {
                var (status, body) = await KiffHttp.GetAsync(new Uri(DeviceSignIn.Api, path), bearer, language, cancel);
                return new AskAnswer(status, System.Text.Encoding.UTF8.GetBytes(body));
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return null; }
        }

        public async Task<AskAnswer?> CancelAsync(string path, string header, CancellationToken cancel) =>
            await Post(path, [], header, cancel);

        async Task<AskAnswer?> Post(string path, byte[] body, string header, CancellationToken cancel)
        {
            try
            {
                var (status, answer) = await KiffHttp.PostAsync(new Uri(DeviceSignIn.Api, path), body, bearer, language, cancel,
                    signature: ("KIFF-Device-Signature", header));
                return new AskAnswer(status, System.Text.Encoding.UTF8.GetBytes(answer));
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return null; }
        }
    }
}
