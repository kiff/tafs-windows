using System.Net.Http;
using System.Security.Cryptography;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;
using QRCoder;
using Tafs.Core.Approvals;
using Tafs.Core.Kiff;
using Tafs.Core.Pairing;
using Tafs.Core.SignIn;
using Windows.Storage.Streams;
using System.Runtime.InteropServices.WindowsRuntime;

namespace Tafs.App;

/// <summary>
/// Adds this PC with the phone: the device key from the TPM, this PC's own Windows Hello passkey in the QR when
/// Windows makes one, then the claim to KIFF until the phone approves. Navigated to with true (screenshots), it
/// shows a QR whose key has no private half anywhere, and asks nothing of the TPM, Windows Hello or KIFF.
/// </summary>
public sealed partial class PairingPage : Page
{
    /// <summary>The page's width from which the QR sits beside the steps: its card, the margins, and 300 for the steps and the check code.</summary>
    const double BesideFrom = 720;

    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    CancellationTokenSource cancel = new();
    PairingOffer? offer;
    TpmKey? deviceKey;
    /// <summary>This pairing's own key's name, new for each pairing: kept by the session once KIFF hands one over.</summary>
    string? deviceKeyName;
    /// <summary>KIFF handed a session over with this key: it isn't this page's to remove.</summary>
    bool keyKept;
    /// <summary>The passkey the QR offers; claimed the moment KIFF answers, so nothing removes a registered one.</summary>
    readonly OfferedPasskey offered = new();
    bool offline;

    /// <summary>KIFF handed over this PC's session. It's kept in memory for now.</summary>
    public static event Action<PairedSession>? Paired;

    /// <summary>What the welcome opens this page with: the terms version its tick agreed to (the iPad's <c>pairingTermsVersion</c>).</summary>
    public sealed record Ticked(string TermsVersion);

    /// <summary>The version this pairing was opened with, sent with its claim; null outside the welcome, and never a later tick's.</summary>
    string? terms;

    /// <summary>KIFF said the terms changed since the tick (409 <c>terms_outdated</c>): the welcome unticks its box and says why.</summary>
    public static event Action? TermsOutdated;

    /// <summary>A first sign-in with no ticked terms asked for a code: none is made, and the window opens where the tick is.</summary>
    public static event Action? SignInNeeded;

    public PairingPage()
    {
        InitializeComponent();
        // The QR beside the steps only where both fit: else under them, so the check code is never cut.
        SizeChanged += (_, e) =>
        {
            var beside = e.NewSize.Width >= BesideFrom;
            Grid.SetColumn(QrCard, beside ? 1 : 0);
            Grid.SetRow(QrCard, beside ? 0 : 1);
        };
        clock.Tick += (_, _) =>
        {
            if (offer is not null && offer.IsExpired(DateTimeOffset.UtcNow))
            {
                Show(PairingStep.Expired);
                // Its passkey was never registered: out of Windows' list. A new code makes another.
                ForgetPasskey();
            }
        };
        Unloaded += (_, _) =>
        {
            clock.Stop();
            cancel.Cancel();
            DropKey();
        };
    }

    /// <summary>Stops the pairing at once, not when the page has gone: no other claim is sent, and a session on its way is ended.</summary>
    public void StopClaim() => cancel.Cancel();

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

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        // "why": the card for a screenshot (--page pair-why), offline as every screenshot is.
        offline = e.Parameter is true or "why";
        terms = (e.Parameter as Ticked)?.TermsVersion;
        // First, why: the card says what the passkey is for, and its button asks Windows Hello. Never a prompt out of nowhere.
        if (e.Parameter is "why" || PairingScreen.AsksWhyFirst(App.Sessions.Kept(), WindowsHello.IsAvailable(), offline))
        {
            ShowWhy();
            return;
        }
        await ShowNewCodeAsync();
    }

    /// <summary>The card before Windows Hello: the illustration, why, and the button. Nothing else of the pairing yet.</summary>
    void ShowWhy()
    {
        var w = App.Words;
        var (title, body, go) = PairingScreen.PasskeyWhy(w);
        Heading.Text = w.Get("pair.title", ("device", PairingScreen.Device(w)));
        Steps.Visibility = CheckCard.Visibility = QrCard.Visibility = NewCode.Visibility = Visibility.Collapsed;
        Busy.IsActive = false;
        Status.Text = "";
        // An already-approved board, unchanged (board 6): no new drawing for this card.
        WhyArt.Child ??= Illustrations.NothingWaiting();
        (WhyTitle.Text, WhyBody.Text, WhyGo.Content) = (title, body, go);
        // Optional, said before Windows asks: the line and the way past it come together or not at all.
        var optional = PairingScreen.PasskeyOptional(w);
        WhyOptional.Text = optional?.Line ?? "";
        WhySkip.Content = optional?.Skip;
        WhyOptional.Visibility = WhySkip.Visibility = optional is null ? Visibility.Collapsed : Visibility.Visible;
        WhyCard.Visibility = Visibility.Visible;
    }

    /// <summary>The card's button: now Windows Hello asks, and the code follows.</summary>
    async void OnWhyGo(object sender, RoutedEventArgs e)
    {
        WhyCard.Visibility = Visibility.Collapsed;
        await ShowNewCodeAsync();
    }

    /// <summary>The card's other button: no passkey, so Windows asks nothing, and this PC is paired for the phone to approve.</summary>
    async void OnWhySkip(object sender, RoutedEventArgs e)
    {
        WhyCard.Visibility = Visibility.Collapsed;
        withPasskey = false;
        await ShowNewCodeAsync();
    }

    /// <summary>Whether a code offers this PC's own passkey: until the person chose to pair without one.</summary>
    bool withPasskey = true;

    async void OnNewCode(object sender, RoutedEventArgs e) => await ShowNewCodeAsync();

    async Task ShowNewCodeAsync()
    {
        cancel.Cancel();
        cancel = new CancellationTokenSource();
        var token = cancel.Token;
        NewCode.IsEnabled = false;
        var name = PairingScreen.DeviceName(App.Words, PairingScreen.ThisComputer());
        try
        {
            if (offline)
            {
                offer = PairingOffer.Create(PairingScreen.KeyWithNoPrivateHalf(), approvalPub: null, name, DateTimeOffset.UtcNow);
                await ShowQrAsync();
                return;
            }

            // Already paired (kept from an earlier launch): never the same key in a new QR, which KIFF would refuse.
            if (PairingScreen.Opening(App.Sessions.Kept()) == PairingStep.Added)
            {
                offer = null;
                Show(PairingStep.Added);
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
            MakePasskey? make = withPasskey && WindowsHello.IsAvailable()
                ? (challenge, c) => new WindowsHello(() => App.WindowHandle)
                    .CreateAsync(PairingAttempt.PasskeyUserId(deviceKey.PublicKeyDer), name, name, challenge, c)
                : null;
            (offer, var made) = await PairingAttempt.OfferAsync(deviceKey.PublicKeyDer, name, make, offered.Current,
                () => DateTimeOffset.UtcNow, Features.PairingPasskeyProof, token);
            // A new code that made another passkey leaves the one before unused: out of Windows' list.
            PairingAttempt.Discard(offered.Offer(made), WindowsHello.DeletePlatformCredential);
            if (token.IsCancellationRequested) return;
            await ShowQrAsync();

            var result = await PairingClaim.PollAsync(offer, deviceKey,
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
                    keyKept = true;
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
                if (!stays) return;
                Paired?.Invoke(session);
            }
            var step = PairingScreen.After(result.Status);
            // KIFF refused this key: the next code is a new key's, so the phone isn't refused again for the same one.
            if (step == PairingStep.Refused) DropKey();
            // A refusal says which, by KIFF's reason; a failure, KIFF's status.
            Show(step, step switch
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
            Show(PairingStep.Failed, e.Message); // no TPM, or it refused: Windows' own words
        }
        catch (HttpRequestException)
        {
            Show(PairingStep.Offline);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Show(PairingStep.Failed, SessionStore.Why(e)); // the session store refused
        }
        finally
        {
            NewCode.IsEnabled = true;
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

    async Task ShowQrAsync()
    {
        Qr.Source = await QrImageAsync(offer!.ToQrJson());
        Show(PairingStep.Waiting);
        clock.Start();
    }

    void Show(PairingStep step, string? why = null)
    {
        var lines = PairingScreen.Lines(App.Words, step, offer, why);
        Heading.Text = lines.Title;
        Steps.Text = lines.Steps ?? "";
        Steps.Visibility = Shown(lines.Steps);
        CheckLead.Text = lines.CheckLead ?? "";
        CheckCode.Text = lines.CheckCode ?? "";
        CheckCard.Visibility = Shown(lines.CheckCode);
        Status.Text = lines.Status;
        Busy.IsActive = step == PairingStep.Waiting;
        Busy.Visibility = step == PairingStep.Waiting ? Visibility.Visible : Visibility.Collapsed;
        NewCode.Content = lines.NewCode;
        NewCode.Visibility = Shown(lines.NewCode);
        // The QR's white card only with its code on it: while the key is made there's nothing to scan, so no empty square.
        if (!lines.ShowsQr || offer is null) Qr.Source = null;
        QrCard.Visibility = lines.ShowsQr && Qr.Source is not null ? Visibility.Visible : Visibility.Collapsed;
        if (step != PairingStep.Waiting)
        {
            clock.Stop();
            cancel.Cancel(); // an expired code stops its claim too
        }
    }

    static Visibility Shown(string? line) => line is null ? Visibility.Collapsed : Visibility.Visible;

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
