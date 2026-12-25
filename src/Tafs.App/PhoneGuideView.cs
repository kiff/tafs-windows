using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Tafs.Core.Pairing;
using Tafs.Core.SignIn;
using Tafs.Core.Voice;

namespace Tafs.App;

/// <summary>
/// The guide for somebody whose PC can't take the yes that's wanted: over what they were approving, it says why, adds their phone, and
/// what waited goes on. Its steps and words are the shared flow's (<see cref="PhoneGuide"/>); the pairing is the one the page that adds
/// this PC draws (<see cref="PairingRun"/>). Here is only how Windows draws them.
/// </summary>
sealed class PhoneGuideView
{
    readonly ElementTheme theme;
    readonly IReadOnlyList<PhoneGuide.Step> steps;
    readonly bool offline;
    readonly TaskCompletionSource ended = new();
    readonly HyperlinkButton back = new() { Content = App.Words.Get("common.back") }, leave = new() { HorizontalAlignment = HorizontalAlignment.Right };
    readonly Button go = new() { HorizontalAlignment = HorizontalAlignment.Stretch, Style = (Style)Application.Current.Resources["TafsPrimary"] };
    readonly Border page = new();
    readonly ScrollViewer scroll;
    readonly Grid column;
    OverWindow? over;
    PairingRun? run;
    PhoneGuide.Step at;
    /// <summary>What waited, once the phone was asked for it, by its own name.</summary>
    string? wentOn;

    /// <param name="yesReadJustNow">They come from the page about the yes, which the first step would say again.</param>
    /// <param name="offline">For a screenshot: a code nobody can claim, and KIFF isn't asked.</param>
    PhoneGuideView(ElementTheme theme, bool yesReadJustNow, bool offline = false)
    {
        (this.theme, this.offline) = (theme, offline);
        steps = PhoneGuide.Steps(PhoneGuide.Device.PhoneSigns, yesReadJustNow);
        at = steps[0];
        AutomationProperties.SetAutomationId(back, "guide.back");
        AutomationProperties.SetAutomationId(leave, "guide.later");
        AutomationProperties.SetAutomationId(go, "guide.go");
        // The step scrolls and its button stays under it.
        scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = page };
        column = new Grid { RowSpacing = 16, Width = FirstPagesView.Wide, RowDefinitions = { new() { Height = GridLength.Auto }, new(), new() { Height = GridLength.Auto } } };
        Grid.SetRow(scroll, 1);
        Grid.SetRow(go, 2);
        foreach (var part in new FrameworkElement[] { new Grid { Children = { back, leave } }, scroll, go }) column.Children.Add(part);
        back.Click += (_, _) => { if (run?.Landed != true && at.Back is { } to) To(steps.First(s => s.Id == to)); };
        leave.Click += (_, _) => Leave();
        go.Click += (_, _) => { if (at.Waits is not null) _ = run?.NewCodeAsync(); else Next(); };
        go.Loaded += (_, _) => go.Focus(FocusState.Programmatic);
    }

    /// <summary>The guide, over the window.</summary>
    public static PhoneGuideView Open(XamlRoot root, ElementTheme theme, bool yesReadJustNow)
    {
        var view = new PhoneGuideView(theme, yesReadJustNow);
        view.To(view.at);
        view.over = new OverWindow(root, theme, view.column, view.Leave);
        return view;
    }

    /// <summary>It has closed, by its last button or left before.</summary>
    public Task Ended => ended.Task;

    /// <summary>A phone was added, and the session it gave is in use: what waited can go on, while the last step shows.</summary>
    public event Action? PhoneAdded;

    /// <summary>The phone was asked for what waited: the last step says so by its name, and never before.</summary>
    public void WentOn(string what)
    {
        wentOn = what;
        if (at == steps[^1]) page.Child = Drawn(at, Picture(at));
    }

    /// <summary>
    /// Left before its end, by a button or Escape, or since the session it was opened on ended. Not once the phone said yes: that session
    /// is this PC's now, and the step that says so comes by itself. Closed there, what waited would go to a phone somebody had backed
    /// out of asking, or a phone would be added and nobody told.
    /// </summary>
    public void Leave()
    {
        if (run?.Landed != true) End();
    }

    /// <summary>For a screenshot (<c>--page guide-1</c> to 4): a step on a panel over the window.</summary>
    public static UIElement Preview(int number, ElementTheme theme)
    {
        var view = new PhoneGuideView(theme, yesReadJustNow: false, offline: true);
        view.To(view.steps[number - 1]);
        return new Grid { Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(0x66, 0, 0, 0)), Children = { FirstPagesView.Framed(theme, view.column) } };
    }

    void End()
    {
        run?.End();
        if (over?.Close() == true) ended.SetResult();
    }

    void Next()
    {
        if (at == steps[^1]) End();
        else To(steps[steps.ToList().IndexOf(at) + 1]);
    }

    void To(PhoneGuide.Step step)
    {
        var w = App.Words;
        at = step;
        // A code is made only for the step that shows it, and none stays open behind another.
        run?.End();
        run = null;
        back.Visibility = step.Back is { } to && steps.Any(s => s.Id == to) ? Visibility.Visible : Visibility.Collapsed;
        leave.Visibility = step.Leave is null ? Visibility.Collapsed : Visibility.Visible;
        if (step.Leave?.Words is { } later) leave.Content = w.Get(later);
        go.Visibility = step.Go is null ? Visibility.Collapsed : Visibility.Visible;
        if (step.Go?.Words is { } words) go.Content = w.Get(words);
        // The keyboard is on the step's own button; on the step that waits, which has none, on the way out, since a hidden button drops it.
        (step.Go is null ? (Control)leave : go).Focus(FocusState.Programmatic);
        scroll.ChangeView(null, 0, null, disableAnimation: true);
        if (step.Waits is null) { page.Child = Drawn(step, Picture(step)); return; }
        run = new PairingRun(Paired, offline);
        run.Making += making => go.IsEnabled = !making;
        page.Child = Drawn(step, new ProgressRing { IsActive = true, Width = 32, Height = 32, HorizontalAlignment = HorizontalAlignment.Center });
        _ = run.NewCodeAsync();
    }

    /// <summary>Where the pairing stands, on its step: the code to scan and to compare; why there's none, with the button for another; or on.</summary>
    void Paired(PairingStep step, string? why)
    {
        if (at.Waits is null || run is null) return;
        if (step == PairingStep.Added) { Next(); PhoneAdded?.Invoke(); return; }
        var lines = PairingScreen.Lines(App.Words, step, run.Offer, why);
        go.Visibility = lines.NewCode is null ? Visibility.Collapsed : Visibility.Visible;
        go.IsEnabled = true;
        if (lines.NewCode is { } another) go.Content = another;
        if (step != PairingStep.Waiting) { page.Child = Drawn(at, null, lines.Status); return; }
        var code = new Border
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.White), CornerRadius = new CornerRadius(12), Padding = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Center,
            Child = new Image { Width = 220, Height = 220, Source = run.Qr },
        };
        AutomationProperties.SetAutomationId(code, "guide.code");
        page.Child = Drawn(at, code, checkCode: lines.CheckCode);
    }

    UIElement Picture(PhoneGuide.Step step) => step.Picture switch
    {
        "fingerprint" => FirstPagesView.Fingerprint(FirstPages.Signer.Phone),
        "computer_and_phone" => ComputerAndPhone(),
        _ => new MascotView(200, 220, MascotState.Success) { HorizontalAlignment = HorizontalAlignment.Center },
    };

    /// <summary>This PC, and the phone that will say yes.</summary>
    StackPanel ComputerAndPhone()
    {
        FontIcon icon(string glyph, double size, string colour) => new() { Glyph = glyph, FontSize = size, Foreground = Brush(colour), VerticalAlignment = VerticalAlignment.Center };
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 24, HorizontalAlignment = HorizontalAlignment.Center,
            Children = { icon("\uE7F8", 96, "TafsSoft"), icon("\uE72A", 28, "TafsAmber"), icon("\uE8EA", 84, "TafsAmber") },
        };
    }

    Brush Brush(string key) => ChatViews.ThemeBrush(theme, key);

    TextBlock Line(string said, double size, string colour) => new()
    {
        Text = App.Drawn(said), TextReadingOrder = App.ReadingOrder(said), FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = Brush(colour),
    };

    /// <param name="stopped">Why no code is shown, in place of the lines about scanning one.</param>
    UIElement Drawn(PhoneGuide.Step step, UIElement? picture, string? stopped = null, string? checkCode = null)
    {
        var w = App.Words;
        var drawn = new StackPanel { Spacing = 12, Width = FirstPagesView.Wide };
        if (picture is not null)
        {
            var ground = new Border
            {
                CornerRadius = new CornerRadius(20), Padding = new Thickness(20), MinHeight = 244,
                Background = new SolidColorBrush(FirstPagesView.Ground(step.Picture, theme == ElementTheme.Dark)),
                Child = new Grid { VerticalAlignment = VerticalAlignment.Center, Children = { picture } },
            };
            AutomationProperties.SetAccessibilityView(ground, AccessibilityView.Raw);
            drawn.Children.Add(ground);
        }
        var title = Line(w.Get(step.Title), 26, "TafsInk");
        title.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        drawn.Children.Add(title);
        foreach (var body in step.Lines(PhoneGuide.Device.PhoneSigns)) drawn.Children.Add(Line(w.Get(body), 15, "TafsSoft"));
        if (step.Waited is { } on && wentOn is not null)
        {
            var goes = Line(w.Get(on.Words, (on.With, wentOn)), 15, "TafsInk");
            AutomationProperties.SetAutomationId(goes, "guide.goes-on");
            AutomationProperties.SetLiveSetting(goes, AutomationLiveSetting.Polite);
            drawn.Children.Add(goes);
        }
        if (stopped is not null)
        {
            var why = Line(stopped, 15, "TafsInk");
            AutomationProperties.SetLiveSetting(why, AutomationLiveSetting.Polite);
            drawn.Children.Add(why);
            return drawn;
        }
        var number = 0;
        foreach (var line in step.List ?? [])
        {
            var row = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() } };
            var count = Line($"{++number}.", 15, "TafsAmberText");
            var said = Line(line.Said(w), 15, "TafsInk");
            Grid.SetColumn(said, 1);
            row.Children.Add(count);
            row.Children.Add(said);
            drawn.Children.Add(row);
        }
        if (step.Check is { } check && checkCode is not null)
        {
            var code = Line(checkCode, 28, "TafsInk");
            (code.FontWeight, code.FontFamily, code.CharacterSpacing) = (Microsoft.UI.Text.FontWeights.SemiBold, new FontFamily("Consolas"), 220);
            AutomationProperties.SetAutomationId(code, "guide.check-code");
            drawn.Children.Add(new Border
            {
                Style = (Style)Application.Current.Resources["TafsCard"],
                Child = new StackPanel { Spacing = 4, Children = { Line(w.Get(check.Words, [.. check.With.Select(d => (d, PairingScreen.Device(w)))]), 14, "TafsSoft"), code } },
            });
        }
        if (step.Waits?.Words is { } waits && checkCode is not null)
            drawn.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 10,
                Children = { new ProgressRing { IsActive = true, Width = 18, Height = 18, Foreground = Brush("TafsAmber") }, Line(w.Get(waits), 15, "TafsInk") },
            });
        return drawn;
    }
}
