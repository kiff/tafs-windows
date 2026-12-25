using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Tafs.Core.SignIn;
using Tafs.Core.Voice;

namespace Tafs.App;

/// <summary>
/// The first two screens after signing in ("Hi, I'm a taf", "Coach gets me ready"), once per person (tafs cloud's welcome),
/// and again from How tafs works. The pages, their order and their words are the shared flow's (<see cref="FirstPages"/>);
/// here is only how Windows draws them.
/// </summary>
static class FirstPagesView
{
    /// <summary>"Talk to Coach" on the last page, opened again from How tafs works: the window opens Coach.</summary>
    public static event Action? CoachChosen;

    /// <summary>
    /// Right after a sign-in, the whole window over the app: <paramref name="left"/> once they're left, by the last button or
    /// Skip, which both lead to Coach. In the window and not a dialog, since Windows shows one dialog at a time and a sign-in
    /// may have another to ask.
    /// </summary>
    public static UIElement Whole(ElementTheme theme, Action left) => new Grid
    {
        Background = ChatViews.ThemeBrush(theme, "TafsBackground"), RequestedTheme = theme,
        Children =
        {
            new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(24),
                Child = Pages(theme, null, _ => left(), out _),
            },
        },
    };

    /// <summary>The pages again, from How tafs works, from the one called <paramref name="start"/>. Skip and Escape close them.</summary>
    public static async Task AgainAsync(XamlRoot root, ElementTheme theme, string? start = null)
    {
        var talks = false;
        var dialog = new ContentDialog { XamlRoot = root, RequestedTheme = theme };
        dialog.Content = Pages(theme, start, talk => { talks = talk; dialog.Hide(); }, out var go);
        // A dialog gives the keyboard to its first button as it opens, which is Skip: Enter goes on, as in the window.
        dialog.Opened += (_, _) => go.Focus(FocusState.Programmatic);
        await dialog.ShowAsync();
        if (talks) CoachChosen?.Invoke();
    }

    /// <summary>How the pages before a yes were left: on to it, to Coach to change something, or back with nothing approved.</summary>
    public enum Left { Approve, Coach, Back }

    /// <summary>
    /// The pages before a yes, over whatever is asking for it: the taf's <paramref name="own"/> Card when it's their first, then
    /// the page about the yes when it isn't read. Not now and Escape go back. A layer of its own and no dialog, since the yes
    /// is often asked from one, and Windows shows one at a time.
    /// </summary>
    /// <param name="why">Opened by "Why?": the page about the yes with Back alone, no button that approves, and nothing recorded.</param>
    public static Task<Left> BeforeAsync(XamlRoot root, ElementTheme theme, FirstPages.Signer signer, Func<UIElement>? own = null, bool yesRead = false,
        bool why = false)
    {
        var w = App.Words;
        var pages = (own is null ? [] : FirstPages.At(FirstPages.When.FirstCard)).Concat(yesRead ? [] : FirstPages.At(FirstPages.When.FirstYes)).ToList();
        if (pages.Count == 0) return Task.FromResult(Left.Approve);
        var at = pages[0];
        var ended = new TaskCompletionSource<Left>();
        var before = FocusManager.GetFocusedElement(root) as UIElement;
        var back = new HyperlinkButton { Content = w.Get("common.back") };
        AutomationProperties.SetAutomationId(back, "first_yes.back");
        var leave = new HyperlinkButton { HorizontalAlignment = HorizontalAlignment.Right };
        AutomationProperties.SetAutomationId(leave, "first_yes.leave");
        var page = new Border();
        var go = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Style = Look("TafsPrimary"), Visibility = why ? Visibility.Collapsed : Visibility.Visible };
        AutomationProperties.SetAutomationId(go, "first_yes.go");
        var other = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Style = Look("TafsOutlineButton") };
        AutomationProperties.SetAutomationId(other, "first_yes.other");
        // The page scrolls and its buttons stay under it, however long a Card is.
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = page };
        var column = new Grid { RowSpacing = 16, Width = Wide, RowDefinitions = { new() { Height = GridLength.Auto }, new(), new() { Height = GridLength.Auto } } };
        var top = new Grid { Children = { back, leave } };
        var foot = new StackPanel { Spacing = 10, Children = { go, other } };
        Grid.SetRow(scroll, 1);
        Grid.SetRow(foot, 2);
        foreach (var part in new FrameworkElement[] { top, scroll, foot }) column.Children.Add(part);
        var layer = new Grid
        {
            RequestedTheme = theme, FlowDirection = App.Direction, TabFocusNavigation = KeyboardNavigationMode.Cycle, Padding = new Thickness(24),
            Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(0x99, 0, 0, 0)), Children = { Framed(theme, column) },
        };
        var popup = new Popup { XamlRoot = root, Child = layer };

        void Show()
        {
            page.Child = Drawn(at, signer, theme, at.When == FirstPages.When.FirstCard ? own!() : null);
            scroll.ChangeView(null, 0, null, disableAnimation: true);
            back.Visibility = !why && at.Back is { } to && pages.Any(p => p.Id == to) ? Visibility.Visible : Visibility.Collapsed;
            leave.Content = why ? w.Get("common.back") : Words(at.Leave);
            // Its own words are the approval's, which comes next with its button; the page's goes on to it.
            go.Content = at.Go.Words is null ? w.Get("common.continue") : Words(at.Go);
            other.Visibility = at.Other is null ? Visibility.Collapsed : Visibility.Visible;
            if (at.Other is { } second) other.Content = Words(second);
        }
        void Follow(string to)
        {
            if (pages.FirstOrDefault(p => p.Id == to) is { } next) { at = next; Show(); }
            else End(to switch { FirstPages.Approve => Left.Approve, FirstPages.Coach => Left.Coach, _ => Left.Back });
        }
        void Sized() => (layer.Width, layer.Height) = (root.Size.Width, root.Size.Height);
        void OnRoot(XamlRoot sender, XamlRootChangedEventArgs args) => Sized();
        void End(Left left)
        {
            if (!popup.IsOpen) return;
            root.Changed -= OnRoot;
            popup.IsOpen = false;
            // The answer last: where it takes the keyboard, as to Coach's box, isn't undone here.
            before?.Focus(FocusState.Programmatic);
            ended.SetResult(left);
        }
        back.Click += (_, _) => { if (at.Back is { } to) Follow(to); };
        leave.Click += (_, _) => Follow(at.Leave.To);
        go.Click += (_, _) => Follow(at.Go.Leads(yesRead));
        other.Click += (_, _) => { if (at.Other is { } second) Follow(second.To); };
        (why ? (Control)leave : go).Loaded += (c, _) => ((Control)c).Focus(FocusState.Programmatic);
        layer.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Escape) { e.Handled = true; End(Left.Back); } };
        root.Changed += OnRoot;
        Show();
        Sized();
        popup.IsOpen = true;
        return ended.Task;
    }

    /// <summary>A page on its own ground, in the middle of what's behind it.</summary>
    internal static Border Framed(ElementTheme theme, UIElement view) => new()
    {
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(24),
        CornerRadius = new CornerRadius(8), Background = ChatViews.ThemeBrush(theme, "TafsBackground"), RequestedTheme = theme, Child = view,
    };

    /// <summary>
    /// For a screenshot (<c>--page cards-1</c>, 2 or 3): a page on a panel over the window, since a dialog opens in a popup
    /// layer the window's picture doesn't hold. The third is the page about the yes, in the words for Windows Hello.
    /// </summary>
    public static UIElement Preview(int number, ElementTheme theme)
    {
        var first = FirstPages.At(FirstPages.When.SignedIn);
        var view = number <= first.Count ? Pages(theme, first[number - 1].Id, _ => { }, out _)
            : Drawn(FirstPages.At(FirstPages.When.FirstYes)[0], FirstPages.Signer.Computer, theme);
        return new Grid
        {
            Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(0x66, 0, 0, 0)),
            Children = { Framed(theme, view) },
        };
    }

    /// <param name="leave">They're left: true by the last page's own button, false by Skip.</param>
    static UIElement Pages(ElementTheme theme, string? start, Action<bool> leave, out Button on)
    {
        var w = App.Words;
        var pages = FirstPages.At(FirstPages.When.SignedIn);
        var at = pages.FirstOrDefault(p => p.Id == start) ?? pages[0];

        var back = new HyperlinkButton { Content = w.Get("common.back") };
        AutomationProperties.SetAutomationId(back, "first_pages.back");
        var skip = new HyperlinkButton { HorizontalAlignment = HorizontalAlignment.Right };
        AutomationProperties.SetAutomationId(skip, "onboarding.skip");
        var page = new Border();
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetAccessibilityView(dots, AccessibilityView.Raw);
        var go = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Style = Look("TafsPrimary") };
        AutomationProperties.SetAutomationId(go, "onboarding.next");
        on = go;

        void Show()
        {
            // These pages say the same whatever will sign.
            page.Child = Drawn(at, FirstPages.Signer.Phone, theme);
            back.Visibility = at.Back is null ? Visibility.Collapsed : Visibility.Visible;
            skip.Content = Words(at.Leave);
            go.Content = Words(at.Go);
            dots.Children.Clear();
            foreach (var p in pages)
                dots.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse
                {
                    Width = 8, Height = 8, Fill = ChatViews.ThemeBrush(theme, p == at ? "TafsAmber" : "TafsDim"), Opacity = p == at ? 1 : 0.4,
                });
        }
        // A button leads to another of these pages, or out of them, to Coach.
        void Follow(string to, bool talk)
        {
            if (pages.FirstOrDefault(p => p.Id == to) is { } next) { at = next; Show(); }
            else leave(talk);
        }
        back.Click += (_, _) => { if (at.Back is { } to) Follow(to, talk: false); };
        skip.Click += (_, _) => Follow(at.Leave.To, talk: false);
        go.Click += (_, _) => Follow(at.Go.To, talk: true);
        go.Loaded += (_, _) => go.Focus(FocusState.Programmatic);

        var column = new StackPanel { Spacing = 16, Width = Wide };
        column.Children.Add(new Grid { Children = { back, skip } });
        column.Children.Add(page);
        column.Children.Add(dots);
        column.Children.Add(go);
        Show();
        // A short window scrolls the page, and its button is still reached.
        return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = column };
    }

    const double Wide = 440;

    static string Words(FirstPages.Button b) => b.Words is null ? "" : App.Words.Get(b.Words);

    /// <summary>
    /// A page: its picture on its own ground, or the taf's <paramref name="own"/> Card there, its title, its paragraphs and its
    /// note, in the words for what will sign.
    /// </summary>
    static UIElement Drawn(FirstPages.Page p, FirstPages.Signer signer, ElementTheme theme, UIElement? own = null)
    {
        var w = App.Words;
        Brush brush(string key) => ChatViews.ThemeBrush(theme, key);
        TextBlock line(string key, double size, string colour) =>
            new() { Text = App.Drawn(w.Get(key)), TextReadingOrder = App.ReadingOrder(w.Get(key)), FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = brush(colour) };

        UIElement picture = own ?? (p.Chat is { } chat ? Chat(chat, line, brush)
            : p.When == FirstPages.When.FirstYes ? Fingerprint(signer)
            // The taf at its happiest, as the approved picture has it.
            : new MascotView(200, 220, MascotState.Success) { HorizontalAlignment = HorizontalAlignment.Center });
        var ground = new Border
        {
            CornerRadius = new CornerRadius(20), Padding = new Thickness(20), MinHeight = own is null ? 260 : 0,
            Background = new SolidColorBrush(Ground(p.Picture, theme == ElementTheme.Dark)),
            Child = new Grid { VerticalAlignment = VerticalAlignment.Center, Children = { picture } },
        };
        // The Card and what the example chat says are part of the page; the mascot and the fingerprint are pictures.
        if (own is null && p.Chat is null) AutomationProperties.SetAccessibilityView(ground, AccessibilityView.Raw);

        var words = p.Words(signer);
        var title = line(words.Title, 26, "TafsInk");
        title.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        var column = new StackPanel { Spacing = 12, Width = Wide };
        column.Children.Add(ground);
        column.Children.Add(title);
        foreach (var body in words.Body) column.Children.Add(line(body, 15, "TafsSoft"));
        if (words.Note is { } note)
        {
            var said = line(note.Title, 14, "TafsOk");
            said.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            column.Children.Add(new Border { Style = Look("TafsCard"), Child = new StackPanel { Spacing = 4, Children = { said, line(note.Body, 14, "TafsInk") } } });
        }
        return column;
    }

    /// <summary>The example chat: the person's lines at the end, Coach's at the start under its name.</summary>
    static StackPanel Chat(IReadOnlyList<FirstPages.Said> chat, Func<string, double, string, TextBlock> line, Func<string, Brush> brush)
    {
        var lines = new StackPanel { Spacing = 10 };
        foreach (var s in chat)
        {
            var coach = s.From == "coach";
            var words = line(s.Words, 15, "TafsInk");
            var inside = new StackPanel { Spacing = 2 };
            if (coach)
            {
                var name = line("coach.title", 12, "TafsAmberText");
                name.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                inside.Children.Add(name);
            }
            else words.Foreground = new SolidColorBrush(Microsoft.UI.Colors.White);
            inside.Children.Add(words);
            lines.Children.Add(new Border
            {
                CornerRadius = coach ? new CornerRadius(16, 16, 16, 4) : new CornerRadius(16, 16, 4, 16), Padding = new Thickness(14, 10, 14, 10),
                MaxWidth = 310, HorizontalAlignment = coach ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                Background = coach ? brush("TafsPanel") : new SolidColorBrush(Blue), Child = inside,
            });
        }
        return lines;
    }

    /// <summary>What gives the yes, on a white disc: a fingerprint, or a key.</summary>
    static Border Fingerprint(FirstPages.Signer signer) => new()
    {
        Width = 150, Height = 150, CornerRadius = new CornerRadius(75), HorizontalAlignment = HorizontalAlignment.Center,
        Background = new SolidColorBrush(Microsoft.UI.Colors.White),
        Child = new FontIcon
        {
            Glyph = signer == FirstPages.Signer.Key ? "\uE8D7" : "\uE928", FontSize = 72, Foreground = new SolidColorBrush(Amber),
        },
    };

    // The approved picture's own colours, the same in every app.
    static readonly Windows.UI.Color Blue = Microsoft.UI.ColorHelper.FromArgb(0xFF, 0x2A, 0x62, 0xF5), Amber = Microsoft.UI.ColorHelper.FromArgb(0xFF, 0xB3, 0x55, 0x00);

    /// <summary>A picture's ground: solid in light as the picture was approved, a tint of the same colour over the dark window.</summary>
    static Windows.UI.Color Ground(string picture, bool dark) => (picture, dark) switch
    {
        ("chat", false) => Microsoft.UI.ColorHelper.FromArgb(0xFF, 0xE2, 0xEA, 0xFD),
        ("chat", true) => Microsoft.UI.ColorHelper.FromArgb(0x2E, 0x2A, 0x62, 0xF5),
        ("fingerprint", false) => Microsoft.UI.ColorHelper.FromArgb(0xFF, 0xFC, 0xE1, 0xE8),
        ("fingerprint", true) => Microsoft.UI.ColorHelper.FromArgb(0x29, 0xFF, 0x4F, 0x7B),
        (_, false) => Microsoft.UI.ColorHelper.FromArgb(0xFF, 0xFE, 0xE8, 0xD0),
        _ => Microsoft.UI.ColorHelper.FromArgb(0x2E, 0xFF, 0x8A, 0x1F),
    };

    static Style Look(string key) => (Style)Application.Current.Resources[key];
}
