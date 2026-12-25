using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Approvals;
using Tafs.Core.NeedsYou;

namespace Tafs.App;

/// <summary>
/// Whether Windows Hello can confirm on this PC, the app's one value, as the iPad's <c>approvalReadiness</c>: asked at launch,
/// whenever the window comes back (Hello may have just been set up in Settings), and on Check again, which answers for every
/// gate at once.
/// </summary>
public static class HelloState
{
    /// <summary>As last asked; ready until asked, so nothing is gated before Windows answers.</summary>
    public static HelloReadiness Readiness { get; private set; } = HelloReadiness.Ready;

    /// <summary>Each gate draws itself again with the new value.</summary>
    public static event Action? Changed;

    /// <summary>
    /// Asks Windows (<c>UserConsentVerifier.CheckAvailabilityAsync</c>). A Windows that doesn't answer within a few seconds, or
    /// fails in any way, leaves the value as it was (Ready until asked): every approval then says what came of the prompt, as
    /// before. Nothing here can take the app down.
    /// </summary>
    public static async Task CheckAsync()
    {
        HelloReadiness now;
        try
        {
            var asked = Windows.Security.Credentials.UI.UserConsentVerifier.CheckAvailabilityAsync().AsTask();
            if (await Task.WhenAny(asked, Task.Delay(TimeSpan.FromSeconds(5))) != asked) return;
            now = await asked switch
            {
                Windows.Security.Credentials.UI.UserConsentVerifierAvailability.Available => HelloReadiness.Ready,
                Windows.Security.Credentials.UI.UserConsentVerifierAvailability.NotConfiguredForUser => HelloReadiness.NotSetUp,
                Windows.Security.Credentials.UI.UserConsentVerifierAvailability.DeviceBusy => HelloReadiness.Busy,
                _ => HelloReadiness.Unsupported,
            };
        }
        catch (Exception) { return; }
        // Only a change redraws the gates: the window is activated again each time Windows Hello's own prompt closes, in the
        // middle of the approval that asked for it, and nothing must move then.
        if (now == Readiness) return;
        Readiness = now;
        Changed?.Invoke();
    }

    /// <summary>A sign-out: ready again until asked for the next session.</summary>
    public static void Forget()
    {
        if (Readiness == HelloReadiness.Ready) return;
        Readiness = HelloReadiness.Ready;
        Changed?.Invoke();
    }
}

/// <summary>
/// An approval's button, or, while Windows Hello can't confirm here, why and what to do in its place, as the iPad's
/// <c>ApprovalGate</c> (a button where it stands) and <c>ApprovalNotice</c> (a dialog's own button, kept and turned off).
/// </summary>
public static class ApprovalGate
{
    /// <summary>Windows Hello's readiness or the internet changed.</summary>
    public static event Action? Changed
    {
        add { HelloState.Changed += value; Internet.Changed += value; }
        remove { HelloState.Changed -= value; Internet.Changed -= value; }
    }

    /// <summary>
    /// The button, or, while Hello isn't ready, <see cref="HelloGate.NotReady"/>'s line, Open Settings and Check again in its place. With no
    /// internet the button stays, off, over the line that says so: an approval never waits for it. It follows each change.
    /// </summary>
    /// <param name="hello">Windows Hello confirms this one; not one the phone is asked for.</param>
    /// <param name="why">Whether "Why?" stands under it: where Windows Hello confirms it, unless said.</param>
    /// <param name="around">What the button stands in, such as its row beside Decline: the line goes under it whole.</param>
    public static FrameworkElement Wrap(FrameworkElement approve, bool hello = true, Func<FrameworkElement, FrameworkElement>? around = null,
        bool? why = null)
    {
        var before = approve.Parent as Panel;
        var at = before?.Children.IndexOf(approve) ?? 0;
        before?.Children.RemoveAt(at);
        var host = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = approve.VerticalAlignment };
        var line = NoInternetLine();
        var asks = why ?? hello ? Why() : null;
        // A button that's hidden stays hidden: the gate only stands where the approval would show.
        void Draw()
        {
            var shown = approve.Visibility == Visibility.Visible;
            var offline = shown && !Internet.Here;
            host.Content = hello && shown && !offline && HelloGate.NotReady(App.Words, HelloState.Readiness) is { } notReady ? NotReadyView(notReady) : approve;
            host.IsEnabled = !offline;
            line.Visibility = offline ? Visibility.Visible : Visibility.Collapsed;
            if (asks is not null) asks.Visibility = shown && !offline && ReferenceEquals(host.Content, approve) ? Visibility.Visible : Visibility.Collapsed;
        }
        approve.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (_, _) => Draw());
        var whole = new StackPanel { Children = { around?.Invoke(host) ?? host, line } };
        if (asks is not null) whole.Children.Add(asks);
        // A button already laid out: the gate takes its place there, and the button moves into the gate.
        if (before is not null)
        {
            before.Children.Insert(at, whole);
            (whole.Margin, whole.HorizontalAlignment) = (approve.Margin, approve.HorizontalAlignment);
            Grid.SetRow(whole, Grid.GetRow(approve));
            Grid.SetColumn(whole, Grid.GetColumn(approve));
            Grid.SetColumnSpan(whole, Grid.GetColumnSpan(approve));
            approve.Margin = new Thickness(0);
        }
        Draw();
        void OnChanged() => host.DispatcherQueue?.TryEnqueue(Draw);
        Changed += OnChanged;
        host.Unloaded += (_, _) => Changed -= OnChanged;
        host.Loaded += (_, _) => { Changed -= OnChanged; Changed += OnChanged; Draw(); };
        return whole;
    }

    /// <summary>"Why?", beside an approval Windows Hello confirms here: the page about the yes again, over what they were doing.</summary>
    static HyperlinkButton Why()
    {
        var why = new HyperlinkButton { Content = App.Words.Get("welcome.why"), Padding = new Thickness(0, 6, 0, 6) };
        AutomationProperties.SetAutomationId(why, "approval.why");
        why.Click += (_, _) => _ = FirstPagesView.BeforeAsync(why.XamlRoot, why.ActualTheme, Tafs.Core.SignIn.FirstPages.Signer.Computer, why: true);
        return why;
    }

    static TextBlock NoInternetLine()
    {
        var line = new TextBlock { Text = App.Words.Get("chat.offline.approve"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0),
            Style = (Style)Application.Current.Resources["TafsSoftText"] };
        AutomationProperties.SetAutomationId(line, "approval.no-internet");
        return line;
    }

    /// <summary>Whether an approval can be asked now: the internet there, and Windows Hello ready, or not asked yet.</summary>
    public static bool Ready => Internet.Here && HelloGate.NotReady(App.Words, HelloState.Readiness) is null;

    /// <summary>Why an approval can't be asked now, and what to do; none when it can.</summary>
    public static UIElement? Stops() => !Internet.Here ? NoInternetLine()
        : HelloGate.NotReady(App.Words, HelloState.Readiness) is { } notReady ? NotReadyView(notReady) : null;

    /// <summary>
    /// A dialog whose primary button approves, as the iPad's <c>ApprovalNotice</c>: while Hello can't confirm, or there's no internet, the line and its
    /// buttons above the dialog's content, and the primary button off until a check finds it ready. The notice only ever turns
    /// the button off; it turns it back on only where it was the one that turned it off, so a dialog busy approving (its button
    /// off while it signs) is never turned back on by a check. A dialog that turns its button on and off itself passes its own
    /// <paramref name="redraw"/>, which reads <see cref="Ready"/> and its own busy state; it's called again with each change.
    /// </summary>
    public static void Notice(ContentDialog dialog, Action? redraw = null)
    {
        var notice = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        var content = new StackPanel { Spacing = 12, Children = { notice } };
        if (dialog.Content is UIElement before) content.Children.Add(before);
        var why = Why();
        content.Children.Add(why);
        dialog.Content = content;
        var offByNotice = false;
        void Draw()
        {
            var notReady = Stops();
            notice.Content = notReady;
            notice.Visibility = notReady is null ? Visibility.Collapsed : Visibility.Visible;
            why.Visibility = notReady is null ? Visibility.Visible : Visibility.Collapsed;
            if (redraw is not null) redraw();
            else if (notReady is not null && dialog.IsPrimaryButtonEnabled) (dialog.IsPrimaryButtonEnabled, offByNotice) = (false, true);
            else if (notReady is null && offByNotice) (dialog.IsPrimaryButtonEnabled, offByNotice) = (true, false);
        }
        Draw();
        void OnChanged() => dialog.DispatcherQueue?.TryEnqueue(Draw);
        Changed += OnChanged;
        dialog.Closed += (_, _) => Changed -= OnChanged;
    }

    /// <summary>
    /// Hello not ready, as the iPad's <c>ApprovalNotReady</c>: the line, then Open Settings (Windows' sign-in options) where
    /// setting Hello up is the way, and Check again unless this PC has no Hello it can use.
    /// </summary>
    public static UIElement NotReadyView(HelloNotReady notReady)
    {
        var w = App.Words;
        var box = new StackPanel { Spacing = 8 };
        var line = new TextBlock { Text = notReady.Line, FontSize = 14, TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["TafsInkText"] };
        AutomationProperties.SetAutomationId(line, "approvalNotReady");
        box.Children.Add(line);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (notReady.OpensSettings)
        {
            var open = new Button { Content = w.Get("voice.open_settings"), Style = (Style)Application.Current.Resources["TafsPrimary"] };
            open.Click += (_, _) => _ = Windows.System.Launcher.LaunchUriAsync(YourSteps.HelloSettings);
            buttons.Children.Add(open);
        }
        if (notReady.ChecksAgain)
        {
            var again = new Button { Content = w.Get("approval.check_again"), Style = (Style)Application.Current.Resources["TafsOutlineButton"] };
            again.Click += (_, _) => _ = HelloState.CheckAsync();
            buttons.Children.Add(again);
        }
        if (buttons.Children.Count > 0) box.Children.Add(buttons);
        return box;
    }
}
