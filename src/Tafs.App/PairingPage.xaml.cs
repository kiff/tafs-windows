using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Tafs.Core.Approvals;
using Tafs.Core.Pairing;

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

    /// <summary>What the welcome opens this page with: the terms version its tick agreed to (the iPad's <c>pairingTermsVersion</c>).</summary>
    public sealed record Ticked(string TermsVersion);

    /// <summary>The pairing this page draws, one for each time it's opened.</summary>
    PairingRun? run;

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
        Unloaded += (_, _) => run?.End();
    }

    /// <summary>Stops the pairing at once, not when the page has gone: no other claim is sent, and a session on its way is ended.</summary>
    public void StopClaim() => run?.StopClaim();

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        // "why": the card for a screenshot (--page pair-why), offline as every screenshot is.
        var offline = e.Parameter is true or "why";
        run = new PairingRun(Show, offline, (e.Parameter as Ticked)?.TermsVersion);
        run.Making += making => NewCode.IsEnabled = !making;
        // First, why: the card says what the passkey is for, and its button asks Windows Hello. Never a prompt out of nowhere.
        if (e.Parameter is "why" || PairingScreen.AsksWhyFirst(App.Sessions.Kept(), WindowsHello.IsAvailable(), offline))
        {
            ShowWhy();
            return;
        }
        await run!.NewCodeAsync();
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
        await run!.NewCodeAsync();
    }

    /// <summary>The card's other button: no passkey, so Windows asks nothing, and this PC is paired for the phone to approve.</summary>
    async void OnWhySkip(object sender, RoutedEventArgs e)
    {
        WhyCard.Visibility = Visibility.Collapsed;
        run!.WithPasskey = false;
        await run!.NewCodeAsync();
    }

    async void OnNewCode(object sender, RoutedEventArgs e) => await run!.NewCodeAsync();

    void Show(PairingStep step, string? why)
    {
        var lines = PairingScreen.Lines(App.Words, step, run!.Offer, why);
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
        Qr.Source = lines.ShowsQr ? run.Qr : null;
        QrCard.Visibility = Qr.Source is not null ? Visibility.Visible : Visibility.Collapsed;
    }

    static Visibility Shown(string? line) => line is null ? Visibility.Collapsed : Visibility.Visible;
}
