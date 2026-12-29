using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Tafs.Core.Connections;
using Tafs.Core.Home;

namespace Tafs.App;

/// <summary>
/// What the way to connect an app opens with: the tafs that can have it, whether this PC approves and gives keys, and how a connection is
/// started (why it wasn't, or none).
/// </summary>
/// <param name="First">Opened for an app with no connection yet; else from the app's own page, for one more taf.</param>
sealed record ConnectScreenOpening(ConnectApp App, bool First, IReadOnlyList<(string Id, string Name)> Tafs, bool ApprovesHere, bool GivesKeys,
    Func<ConnectWay, string, Task<string?>> Start, Action AskCoach, Action Back);

/// <summary>
/// Connect an app (the iPad's <c>ConnectScreen</c>): For first, then the way that leads, then the other ways. Nothing is picked under For,
/// even with one taf, and every way waits for it: a connection is for the taf its person picks, never a guess.
/// </summary>
public sealed partial class ConnectScreenPage : Page, IBesideAList
{
    ConnectScreenOpening? opening;
    string? taf;
    /// <summary>The way being started, one at a time; and why the last one wasn't.</summary>
    string? starting;
    string? problem;

    public ConnectScreenPage()
    {
        InitializeComponent();
        ActualThemeChanged += (_, _) => Show();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        opening = e.Parameter as ConnectScreenOpening;
        BackButton.Content = "‹ " + App.Words.Get("common.back");
        Show();
    }

    internal bool IsFirst => opening?.First == true;

    /// <summary>Nothing was picked or begun here yet.</summary>
    internal bool Untouched => taf is null && starting is null;

    /// <summary>What was read since it opened: the tafs that can have it and its ways, with what the person picked kept where it's still there.</summary>
    internal void Take(ConnectScreenOpening now)
    {
        if (starting is not null) return;
        opening = now;
        if (now.Tafs.All(t => t.Id != taf)) taf = null;
        KeptFocus.Around(Scroller, Body, Show);
    }

    void OnBack(object sender, RoutedEventArgs e) => opening?.Back();

    public void Alone(bool alone) => BackButton.Visibility = alone ? Visibility.Visible : Visibility.Collapsed;

    void Show()
    {
        if (opening is not { } o) return;
        var (w, app) = (App.Words, o.App);
        Heading.Text = App.Drawn(w.Get("connect.prompt.connect_app", ("vendor", app.DisplayName)));
        var logo = ConnectAppsScreen.LogoUrl(app.Logo);
        if (logo is not null && Logo.Source is null) Logo.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(logo);
        Logo.Visibility = logo is null ? Visibility.Collapsed : Visibility.Visible;
        Body.Children.Clear();
        var ways = ConnectWays.Of(app);
        // Set up for nobody yet: tafs cloud's words for it, and no way that would do nothing.
        Line.Text = App.Drawn(ways.Count == 0 ? app.SetupWords ?? "" : o.ApprovesHere && o.Tafs.Count > 0 ? w.Get("connect.v2.pick_taf") : app.Subtitle ?? "");
        Line.Visibility = Line.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (ways.Count == 0) return;
        // On a PC that can't approve: where it's done, and no button that does nothing.
        if (!o.ApprovesHere)
        {
            Body.Children.Add(Words(w.Get("approval.device_can_not_approve_phone"), 15, "TafsSoft"));
            return;
        }
        Head(Sidebar.Eyebrow(w, "connect.v2.for"));
        if (o.Tafs.Count == 0)
        {
            // No taf needs it: Coach sets one up, never a guess.
            Body.Children.Add(Words(w.Get("connect.apps_connect_taf_make_one"), 15, "TafsSoft"));
            Body.Children.Add(Pressed(w.Get("coach.ask"), "TafsOutlineButton", "connect.screen.ask-coach", true, () => { o.AskCoach(); return Task.CompletedTask; }));
            return;
        }
        var tafs = new WrapRow { Spacing = 10 };
        foreach (var (id, name) in o.Tafs)
        {
            var choice = new ChoiceButton
            {
                Content = (id == taf ? "✓ " : "") + App.Drawn(name), Chosen = id == taf, FontSize = 15, Padding = new Thickness(14, 9, 14, 9), IsEnabled = starting is null,
                Style = (Style)Application.Current.Resources[id == taf ? "TafsChipChosen" : "TafsChip"],
            };
            AutomationProperties.SetName(choice, name);
            AutomationProperties.SetAutomationId(choice, "connect.screen.taf." + id);
            choice.Click += (_, _) =>
            {
                taf = taf == id ? null : id;
                Show();
            };
            tafs.Children.Add(choice);
        }
        // Another taf for it: Coach sets one up, with the app named.
        var another = new Button { Content = "+ " + w.Get("connect.v2.new_taf"), FontSize = 15, Padding = new Thickness(14, 9, 14, 9), Style = (Style)Application.Current.Resources["TafsChip"] };
        AutomationProperties.SetAutomationId(another, "connect.screen.new-taf");
        another.Click += (_, _) => o.AskCoach();
        tafs.Children.Add(another);
        Body.Children.Add(tafs);

        var lead = ways[0];
        Head(ConnectWays.LeadHeading(w, lead).ToUpper(Tafs.Core.Words.Locale.Culture(w.Language)));
        var card = new StackPanel { Spacing = 12 };
        var on = Starts(lead);
        var sign = Pressed(starting == lead.Entry ? w.Get("common.loading") : ConnectWays.Lead(w, lead, app), on ? "TafsPrimary" : "TafsPrimaryOff", "connect.screen.sign-in", on, () => StartAsync(lead));
        sign.HorizontalAlignment = HorizontalAlignment.Stretch;
        card.Children.Add(sign);
        card.Children.Add(Words(ConnectWays.Line(w, lead), 14, "TafsSoft"));
        Body.Children.Add(Card(card));

        if (ways.Count > 1)
        {
            Head(Sidebar.Eyebrow(w, "connect.v2.other_ways"));
            var others = new StackPanel();
            foreach (var way in ways.Skip(1))
            {
                var words = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
                words.Children.Add(Words(ConnectWays.Title(w, way, app), 16, "TafsInk", semibold: true));
                words.Children.Add(Words(ConnectWays.Line(w, way) + (way.Subtitle is { } more ? " · " + more : ""), 13, "TafsSoft"));
                var button = Pressed(starting == way.Entry ? w.Get("common.loading") : ConnectWays.Button(w, way), "TafsOutlineButton", "connect.screen.way." + way.Entry, Starts(way), () => StartAsync(way));
                AutomationProperties.SetName(button, ConnectWays.Button(w, way) + ": " + ConnectWays.Title(w, way, app));
                others.Children.Add(new Border
                {
                    Child = AppConnectionsPage.Beside(words, [button]), Padding = new Thickness(0, 12, 0, 12),
                    BorderBrush = Look("TafsLine"), BorderThickness = new Thickness(0, others.Children.Count > 0 ? 1 : 0, 0, 0),
                });
            }
            Body.Children.Add(Card(others, new Thickness(16, 0, 16, 0)));
        }
        if (problem is { } why)
        {
            var said = Words(why, 14, "TafsNo");
            AutomationProperties.SetAutomationId(said, "connect.screen.problem");
            AutomationProperties.SetLiveSetting(said, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
            Body.Children.Add(said);
        }
    }

    /// <summary>A way can be pressed once a taf is picked, one at a time, and a key only where this PC can give one.</summary>
    bool Starts(ConnectWay way) => taf is not null && starting is null && (!way.Key || opening?.GivesKeys == true);

    async Task StartAsync(ConnectWay way)
    {
        if (opening is not { } o || taf is not { } mine || starting is not null) return;
        (starting, problem) = (way.Entry, null);
        Show();
        try { problem = await o.Start(way, mine); }
        finally { starting = null; }
        // Connected, the app's own page took this one's place.
        if (ReferenceEquals(opening, o)) Show();
    }

    void Head(string words) => Body.Children.Add(new TextBlock { Text = words, Style = (Style)Application.Current.Resources["TafsEyebrow"], Margin = new Thickness(0, 10, 0, 0) });

    Border Card(UIElement child, Thickness? padding = null) => new()
    {
        Child = child, Padding = padding ?? new Thickness(16), CornerRadius = new CornerRadius(18), BorderBrush = Look("TafsLine"), BorderThickness = new Thickness(1),
    };

    static Button Pressed(string word, string style, string id, bool on, Func<Task> press)
    {
        var b = PhonePanel.Sized(new Button { Content = word, IsEnabled = on, Style = (Style)Application.Current.Resources[style] });
        AutomationProperties.SetAutomationId(b, id);
        b.Click += (_, _) => _ = press();
        return b;
    }

    Brush Look(string key) => ChatViews.ThemeBrush(ActualTheme, key);

    TextBlock Words(string text, double size, string brush, bool semibold = false) => new()
    {
        Text = App.Drawn(text), TextReadingOrder = App.ReadingOrder(text), FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = Look(brush),
        FontWeight = semibold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
    };
}
