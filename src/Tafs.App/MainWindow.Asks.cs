using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.SignIn;

namespace Tafs.App;

/// <summary>
/// A held call's Approve once asked of the phone, while this PC can't approve (design/2026-12-15-computer-asks-phone.md, the
/// computer's screen): the ask names the hold with no body (<see cref="Asks.AskedWithNoBody"/>), signed by the device key with nothing
/// asked of the person, since it grants nothing. The phone reads the hold itself and signs its own answer. Needs you shows who it
/// went to and the time left, with Cancel; once it ends, how (<see cref="HeldAskScreen"/>), and an approval reads Home again.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>Each held call's ask, by its KIFF id, while it's being sent, open, or ended and still shown.</summary>
    readonly Dictionary<string, PhoneAsk> heldAsks = [];

    /// <summary>
    /// "Approve on your phone instead", or Ask again: the hold's Approve once sent to KIFF as an ask, for a session that may ask
    /// and a hold this PC answers. One ask at a time per hold; a sign-out meanwhile ends it quietly.
    /// </summary>
    async Task AskPhoneAsync(HeldCall call)
    {
        if (App.Sessions.Kept() is not { } session || sampleHeld || !HeldAskScreen.Offers(call) || call.KiffId is not { } id) return;
        if (heldAsks.TryGetValue(id, out var before) && before.Waits) return;
        if (!Asks.MayAsk(session) || !TpmKey.Exists(session.KeyName) || !HeldAnswers.CanAnswer(call, session.Tenant, true)) return;
        var reading = sessions;
        // One whose end couldn't be read is read again, never sent twice.
        var ask = before is { Unread: true } ? before : null;
        bool Here() => reading == sessions && heldAsks.GetValueOrDefault(id) == ask;
        ask ??= new PhoneAsk(AskCalls(session, AskService.Kiff, "POST", HeldAnswers.Path(id, new HeldAnswer.ApproveOnce()), []), Here, () => { if (Here()) ShowHeld(held); });
        heldAsks[id] = ask;
        // Approved, Home is read again so the call leaves Needs you with the phone's answer.
        if (await ask.AskAsync() == PhoneAskEnd.Approved && cloudRead is { } read) await ReadHomeAsync(read);
    }

    /// <summary>Cancel on an open ask; refused, it ended on the phone first, and the card says how.</summary>
    async Task CancelAskAsync(HeldCall call)
    {
        if (call.KiffId is { } id && heldAsks.TryGetValue(id, out var ask)) await ask.CancelAsync();
    }

    /// <summary>
    /// One act's ask at KIFF as <paramref name="session"/>: sent and cancelled signed by its TPM key with nothing asked of the
    /// person, since an ask grants nothing until the phone signs. KIFF refusing the session itself signs this window out, once.
    /// </summary>
    PhoneAskCalls AskCalls(KeptSession session, AskService service, string method, string path, byte[] body)
    {
        var reading = sessions;
        var calls = new KiffAskCalls(session.AccessToken, App.Words.Language);
        async Task<Checked> Read(Task<Checked> asking)
        {
            var read = await asking;
            if (read.Kind == CheckedKind.SignedOut && reading == sessions) await SessionRefusedAsync();
            return read;
        }
        async Task<Checked> CancelSigned(Asked asked)
        {
            using var key = TpmKey.Open(session.KeyName);
            return await AskFlow.CancelAsync(session, asked, key, SigningTime.Next(DateTimeOffset.UtcNow), calls);
        }
        return new(
            async () =>
            {
                using var key = TpmKey.Open(session.KeyName);
                var sent = await AskFlow.AskAsync(session, service, method, path, body, key, SigningTime.Next(DateTimeOffset.UtcNow), calls);
                if (sent.Kind == SentKind.SignedOut && reading == sessions) await SessionRefusedAsync();
                return sent;
            },
            asked => Read(AskFlow.CheckAsync(asked, calls)),
            asked => Read(CancelSigned(asked)));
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
