using System.Net.Http;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using QRCoder;
using Tafs.Core.Approvals;
using Tafs.Core.Kiff;
using Tafs.Core.Pairing;
using Tafs.Core.SignIn;
using Windows.Storage.Streams;

namespace Tafs.App;

/// <summary>
/// One pairing of this PC with a phone, whatever draws it: the device key from the TPM, this PC's own Windows Hello passkey in the QR
/// when Windows makes one, then the claim to KIFF until the phone approves. The page that adds this PC and the guide both draw this one.
/// </summary>
sealed class PairingRun
{
    readonly Action<PairingStep, string?> show;
    readonly bool offline;
    readonly string? terms;
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    CancellationTokenSource cancel = new();
    TpmKey? deviceKey;
    /// <summary>This pairing's own key's name, new for each pairing: kept by the session once KIFF hands one over.</summary>
    string? deviceKeyName;
    /// <summary>KIFF handed a session over with this key: it isn't this pairing's to remove.</summary>
    bool keyKept;
    /// <summary>The passkey the QR offers; claimed the moment KIFF answers, so nothing removes a registered one.</summary>
    readonly OfferedPasskey offered = new();

    /// <summary>What the code on screen offers; none before the first, or for a PC that was added already.</summary>
    public PairingOffer? Offer { get; private set; }

    /// <summary>Its code, to scan.</summary>
    public BitmapImage? Qr { get; private set; }

    /// <summary>
    /// The phone said yes and KIFF handed this PC a session, on its way to being kept: nothing takes that back, so what draws this
    /// waits for its end, which is said next. False again once the end is said to be anything but added.
    /// </summary>
    public bool Landed { get; private set; }

    /// <summary>Whether a code offers this PC's own passkey: until the person chose to pair without one.</summary>
    public bool WithPasskey { get; set; } = true;

    /// <summary>A code is being made, or waited on: no other is asked for meanwhile.</summary>
    public event Action<bool>? Making;

    /// <summary>KIFF handed over this PC's session, and it's kept.</summary>
    public static event Action<PairedSession>? Paired;

    /// <summary>KIFF said the terms changed since the tick (409 <c>terms_outdated</c>): the welcome unticks its box and says why.</summary>
    public static event Action? TermsOutdated;

    /// <summary>A first sign-in with no ticked terms asked for a code: none is made, and the window opens where the tick is.</summary>
    public static event Action? SignInNeeded;

    /// <param name="show">Where the pairing stands, and why where there's a reason to say.</param>
    /// <param name="offline">For a screenshot: a QR whose key has no private half anywhere, and nothing asked of the TPM, Windows Hello or KIFF.</param>
    /// <param name="terms">The terms version the welcome's tick agreed to, sent with the claim; null outside the welcome, and never a later tick's.</param>
    public PairingRun(Action<PairingStep, string?> show, bool offline = false, string? terms = null)
    {
        (this.show, this.offline, this.terms) = (show, offline, terms);
        clock.Tick += (_, _) =>
        {
            if (Offer is not null && Offer.IsExpired(DateTimeOffset.UtcNow))
            {
                Say(PairingStep.Expired);
                // Its passkey was never registered: out of Windows' list. A new code makes another.
                ForgetPasskey();
            }
        };
    }

    /// <summary>Stops the pairing at once: no other claim is sent, and a session on its way is ended.</summary>
    public void StopClaim() => cancel.Cancel();

    /// <summary>What drew it has gone: nothing more is asked, and a key no session took leaves the TPM.</summary>
    public void End()
    {
        clock.Stop();
        cancel.Cancel();
        DropKey();
    }

    /// <summary>
    /// This pairing's key, and the passkey offered with it, let go: a key no session took leaves the TPM (it was never a
    /// device's). With the page, or once KIFF refused it, so a new code makes another.
    /// </summary>
    void DropKey()
    {
        deviceKey?.Dispose();
        deviceKey = null;
        if (deviceKeyName is { } unused && !keyKept)
        {
            try { TpmKey.Delete(unused); } catch (System.Security.Cryptography.CryptographicException) { }
        }
        deviceKeyName = null;
        ForgetPasskey();
    }

    /// <summary>A new code, and KIFF asked until the phone approves it, it runs out or it's refused.</summary>
    public async Task NewCodeAsync()
    {
        cancel.Cancel();
        cancel = new CancellationTokenSource();
        var token = cancel.Token;
        Making?.Invoke(true);
        var name = PairingScreen.DeviceName(App.Words, PairingScreen.ThisComputer());
        try
        {
            if (offline)
            {
                Offer = PairingOffer.Create(PairingScreen.KeyWithNoPrivateHalf(), approvalPub: null, name, DateTimeOffset.UtcNow);
                await SayCodeAsync();
                return;
            }

            // Already paired (kept from an earlier launch): never the same key in a new QR, which KIFF would refuse.
            if (PairingScreen.Opening(App.Sessions.Kept()) == PairingStep.Added)
            {
                Offer = null;
                Say(PairingStep.Added);
                return;
            }
            // No code for a first sign-in the terms weren't ticked for: the signed-out window opens, and asks for the tick.
            if (!PairingClaim.MayClaim(App.Sessions.Kept() is not null, terms)) { SignInNeeded?.Invoke(); return; }
            // A store that refuses stops the pairing before the code: a session KIFF hands over must be kept.
            App.Sessions.CheckWritable();
            // The session this PC is signed in with, which the new one replaces, and which this pairing rests on.
            var replaces = App.Sessions.Kept()?.AccessToken;
            deviceKeyName ??= TpmKey.NewPairingKeyName();
            deviceKey ??= TpmKey.OpenOrCreate(deviceKeyName);
            MakePasskey? make = WithPasskey && HelloHere.IsAvailable()
                ? (challenge, c) => new WindowsHello(() => App.WindowHandle)
                    .CreateAsync(PairingAttempt.PasskeyUserId(deviceKey.PublicKeyDer), name, name, challenge, c)
                : null;
            (Offer, var made) = await PairingAttempt.OfferAsync(deviceKey.PublicKeyDer, name, make, offered.Current,
                () => DateTimeOffset.UtcNow, Features.PairingPasskeyProof, token);
            // A new code that made another passkey leaves the one before unused: out of Windows' list.
            PairingAttempt.Discard(offered.Offer(made), WindowsHello.DeletePlatformCredential);
            if (token.IsCancellationRequested) return;
            await SayCodeAsync();

            var result = await PairingClaim.PollAsync(Offer, deviceKey,
                body => KiffHttp.PostAsync(PairingClaim.Path, body), () => DateTimeOffset.UtcNow, Task.Delay, token, terms);
            // Stopped while KIFF answered no: nothing is said, on this page or the welcome.
            if (result.Session is null && token.IsCancellationRequested) return;
            if (result.Status == ClaimStatus.TermsOutdated) TermsOutdated?.Invoke();
            if (result.Session is { } session)
            {
                var kept = false;
                var stays = await SessionLanding.KeepAsync(async () =>
                {
                    // Claimed before anything is awaited: a code expiring, or the page closing, while it's kept removes nothing.
                    offered.Claim();
                    keyKept = Landed = true;
                    clock.Stop();
                    // Kept before Added shows, so a relaunch reads it instead of pairing the same key again.
                    // A passkey session keeps its passkey's credential id, the one the QR offered, so Windows Hello can be asked for it.
                    await App.Sessions.KeepAsync(KeptSession.Of(DeviceSignIn.Api, session.AccessToken, session.Tenant, session.Subject,
                        session.DeviceId, session.Mode, session.ExpiresIn, DateTimeOffset.UtcNow, deviceKeyName!) with
                    {
                        PasskeyId = session.Mode == ApprovalMode.Passkey && offered.Current is { } passkey ? KiffSigning.Base64Url(passkey.CredentialId) : null,
                        // And its public key, so a Windows Hello answer for Raise and Decline is checked here against it.
                        PasskeyKey = session.Mode == ApprovalMode.Passkey && offered.Current is { } ownKey ? KiffSigning.Base64Url(ownKey.PublicKeyDer) : null,
                    });
                    kept = true;
                },
                async () =>
                {
                    await AppSignInFlow.EndAsync(session.AccessToken);
                    // Kept a moment: its key went with it (SessionStore), and so does the passkey made for it.
                    if (kept) PairingAttempt.Discard(offered.Current, WindowsHello.DeletePlatformCredential);
                },
                // A PC that was signed in already has let its older session go once this one is kept, so this one stays.
                () => kept && replaces is not null ? false
                    : token.IsCancellationRequested || (!kept && !PairingClaim.Stands(replaces, App.Sessions.Kept()?.AccessToken)));
                if (!stays) { Landed = false; return; }
                Paired?.Invoke(session);
            }
            var step = PairingScreen.After(result.Status);
            // KIFF refused this key: the next code is a new key's, so the phone isn't refused again for the same one.
            if (step == PairingStep.Refused) DropKey();
            // A refusal says which, by KIFF's reason; a failure, KIFF's status.
            Say(step, step switch
            {
                PairingStep.Failed => PairingScreen.Why(App.Words, result),
                PairingStep.Refused => result.Reason,
                _ => null,
            });
        }
        catch (Exception e) when (token.IsCancellationRequested && (e is OperationCanceledException or HttpRequestException))
        {
            // A new code, or the page closed.
        }
        catch (CryptographicException e)
        {
            Say(PairingStep.Failed, e.Message); // no TPM, or it refused: Windows' own words
        }
        catch (HttpRequestException)
        {
            Say(PairingStep.Offline);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Say(PairingStep.Failed, SessionStore.Why(e)); // the session store refused
        }
        finally
        {
            Making?.Invoke(false);
        }
    }

    /// <summary>
    /// The passkey the QR offered, removed when no session holds it (<see cref="OfferedPasskey.Release"/>). Gone or not (an older
    /// Windows keeps it), it's no longer offered: a new code makes another. Once KIFF answered, nothing.
    /// </summary>
    void ForgetPasskey()
    {
        if (offline) return;
        PairingAttempt.Discard(offered.Release(), WindowsHello.DeletePlatformCredential);
    }

    async Task SayCodeAsync()
    {
        Qr = await QrImageAsync(Offer!.ToQrJson());
        Say(PairingStep.Waiting);
        clock.Start();
    }

    void Say(PairingStep step, string? why = null)
    {
        if (step != PairingStep.Added) Landed = false;
        show(step, why);
        if (step == PairingStep.Waiting) return;
        clock.Stop();
        cancel.Cancel(); // an expired code stops its claim too
    }

    /// <summary>The QR as a PNG, black on white with its quiet zone, medium error correction.</summary>
    static async Task<BitmapImage> QrImageAsync(string text)
    {
        using var data = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(8);
        var image = new BitmapImage();
        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(png.AsBuffer());
        stream.Seek(0);
        await image.SetSourceAsync(stream);
        return image;
    }
}
