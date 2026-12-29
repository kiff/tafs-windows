using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.SignIn;
using Tafs.Core.Taf;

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
        // One whose end couldn't be read is read again, never sent twice; one its person picked another phone for goes on to it.
        var ask = before is { Unread: true } || before?.GoesOn("") == true ? before : null;
        bool Here() => reading == sessions && heldAsks.GetValueOrDefault(id) == ask;
        ask ??= new PhoneAsk(AskCalls(session, AskService.Kiff, "POST", HeldAnswers.Path(id, new HeldAnswer.ApproveOnce()), []), Here, () => { if (Here()) ShowHeld(held); });
        heldAsks[id] = ask;
        // Approved, Home is read again so the call leaves Needs you with the phone's answer; not known, it's read for what's true.
        if (await ask.AskAsync() is PhoneAskEnd.Approved or PhoneAskEnd.Unclear && cloudRead is { } read) await ReadHomeAsync(read);
    }

    /// <summary>The person's tap on another phone for a call whose ask ran out: that ask goes on to it, by the card's own act.</summary>
    Task SendOnAsync(HeldCall call, OtherPhone phone) =>
        call.KiffId is { } id && heldAsks.GetValueOrDefault(id) is { } ask ? ask.SendOnAsync(phone, () => AskPhoneAsync(call)) : Task.CompletedTask;

    /// <summary>Cancel on an open ask; refused, it ended on the phone first, and the card says how.</summary>
    async Task CancelAskAsync(HeldCall call)
    {
        if (call.KiffId is { } id && heldAsks.TryGetValue(id, out var ask)) await ask.CancelAsync();
    }

    /// <summary>Whether <paramref name="session"/> has its acts signed by a phone: it approves nothing here, and its device key can ask.</summary>
    static bool AsksPhone(KeptSession session) =>
        !HeldAnswers.Approves(session.Mode, session.PasskeyId) && Asks.MayAsk(session) && TpmKey.Exists(session.KeyName);

    /// <summary>
    /// An act pressed outside a card, on a PC that doesn't approve: the press is the asking, and a window named by the act says how it
    /// goes (<see cref="PhonePanel"/>), as a card does. KIFF decides whether the phone is asked, and where it isn't, the window says
    /// where the act is done. Closed while the phone is being asked, the ask is cancelled, unless the phone signed it first
    /// (<see cref="PhoneAsk.LeaveAsync"/>). An empty answer once approved, for the screen to read again what changed; an answer that
    /// says it didn't go for a request no ask can carry; none otherwise, since the window has said why.
    /// </summary>
    async Task<CloudRead?> AskedOfPhoneAsync(PhoneAskCalls calls, string act, string place)
    {
        if (Content is not FrameworkElement { XamlRoot: { } root } frame) return null;
        var w = App.Words;
        var reading = sessions;
        var open = true;
        var unasked = false;
        PhoneAsk? ask = null;
        var said = new Border { MinWidth = 420 };
        var window = new ContentDialog { XamlRoot = root, RequestedTheme = frame.ActualTheme, Title = act, Content = said, CloseButtonText = w.Get("common.close") };
        AskShown Now() => HeldAskScreen.Shown(w, ask!.State, DateTimeOffset.UtcNow, place, ChatViews.Zone);
        void Draw()
        {
            if (!open) return;
            var now = Now();
            said.Child = now.Line is null
                ? new ProgressRing { IsActive = true, Width = 24, Height = 24 }
                : PhonePanel.Draw(now, new(Now, () => _ = GoAsync(), window.Hide, CoachMode.AddPhone is { } add ? () => { window.Hide(); add(null, null); } : null, null, frame.ActualTheme) { SendOn = p => _ = ask!.SendOnAsync(p, GoAsync) });
        }
        async Task GoAsync()
        {
            var end = await ask!.AskAsync();
            if (!open) return;
            // Not approved, and nothing to say of it: it was never sent.
            unasked = end == PhoneAskEnd.NotApproved && ask.State is null;
            if (unasked || end is PhoneAskEnd.Approved or PhoneAskEnd.SignedOut or PhoneAskEnd.Dropped || reading != sessions) window.Hide();
            else Draw();
        }
        ask = new PhoneAsk(calls, () => reading == sessions, Draw);
        window.Opened += (_, _) => _ = GoAsync();
        Draw();
        try { await window.ShowAsync(); }
        catch (System.Runtime.InteropServices.COMException) { return null; }
        open = false;
        if (unasked) return new CloudRead(null, w.Get("error.ours"));
        return await ask.LeaveAsync() == PhoneAskEnd.Approved ? new CloudRead(System.Text.Json.JsonDocument.Parse("{}").RootElement) : null;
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
        async Task<Sent> Send((Asked, OtherPhone)? to)
        {
            if (!await YesFirstAsync(FirstPages.Signer.Phone)) return new Sent(SentKind.NotNow);
            if (PhoneHere.Refused is { } none) return none;
            using var key = TpmKey.Open(session.KeyName);
            var sent = await AskFlow.AskAsync(session, service, method, path, body, key, SigningTime.Next(DateTimeOffset.UtcNow), calls, to);
            if (sent.Kind == SentKind.SignedOut && reading == sessions) await SessionRefusedAsync();
            return sent;
        }
        return new(() => Send(null), asked => Read(AskFlow.CheckAsync(asked, calls)), asked => Read(CancelSigned(asked)))
        {
            SendOn = (ranOut, phone) => Send((ranOut, phone)),
        };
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
