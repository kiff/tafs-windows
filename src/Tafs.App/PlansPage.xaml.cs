using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;
using Tafs.Core.Usage;
using Tafs.Core.Words;

namespace Tafs.App;

/// <summary>
/// Choose a plan, the desktop's wide view: KIFF's <c>GET /v1/offering?channel=web</c> read as the session that reads KIFF's usage
/// (<see cref="UsagePage.Calls"/>), each time it opens, drawn as <see cref="PlansView"/> says. The plans side by side: name and
/// badge, who it's for, the price and KIFF's line after it ("a month, VAT included"), the credits' line and KIFF's bar, the price per 1,000, What you
/// get; the account's plan marked; the featured one outlined, with the only filled button; its Buy ("Get {plan} on kiff.dev") only where KIFF says
/// <c>buy</c>, and only for whoever manages billing. A read that fails draws nothing. A Buy opens kiff.dev's upgrade page for the item, signed in
/// through KIFF's one-time link (else the plain page), one at a time. Read again when the window comes back to the front, so
/// the plan bought there shows.
/// </summary>
public sealed partial class PlansPage : Page
{
    PlansView view = PlansView.Nothing;
    bool busy;
    string? said;

    public PlansPage() => InitializeComponent();

    static Style Look(string key) => (Style)Application.Current.Resources[key];
    static Visibility Seen(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

    void OnBack(object sender, RoutedEventArgs e)
    {
        if (Frame.CanGoBack) Frame.GoBack();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        var w = App.Words;
        BackButton.Content = "‹ " + w.Get("common.back");
        BackButton.Visibility = Seen(Frame.CanGoBack);
        Heading.Text = w.Get("usage.choose_plan");
        CompareButton.Content = w.Get("plans.compare");
        Show();
        _ = LoadAsync();
    }

    /// <summary>
    /// KIFF's offering, read again, with whether this person manages billing; a read that fails draws nothing, and isn't said.
    /// For someone who doesn't manage billing it draws nothing and offers no Buy (only they can change the plan: billing.manage), as on Linux.
    /// </summary>
    async Task LoadAsync()
    {
        if (UsagePage.Calls is not { } calls) return;
        var read = ReadOfferingAsync(calls);
        var manages = ManagesBillingAsync(calls);
        await Task.WhenAll(read, manages);
        if (!ReferenceEquals(UsagePage.Calls, calls)) return;
        view = PlansView.Of(read.Result, manages.Result);
        Show();
    }

    static async Task<Offering?> ReadOfferingAsync(UsageCalls calls)
    {
        try { return Offering.Of(await calls.Kiff(Offering.Path)); }
        catch (Exception) { return null; }
    }

    /// <summary>Whether this person manages billing; a check that fails counts as not, so no Buy shows.</summary>
    internal static async Task<bool> ManagesBillingAsync(UsageCalls calls)
    {
        try { return await calls.ManagesBilling(); }
        catch (Exception) { return false; }
    }

    void Show()
    {
        var w = App.Words;
        Said.Text = said ?? "";
        Said.Visibility = Seen(said is not null);
        Cards.Children.Clear();
        Cards.ColumnDefinitions.Clear();
        for (var i = 0; i < view.Plans.Count; i++)
        {
            Cards.ColumnDefinitions.Add(new ColumnDefinition());
            var card = PlanCardView(w, view.Plans[i]);
            Grid.SetColumn(card, i);
            Cards.Children.Add(card);
        }
        CompareButton.Visibility = Seen(view.Plans.Count > 1);
        if (view.Plans.Count <= 1) CompareTable.Visibility = Visibility.Collapsed;
        NoBuy.Text = view.NoBuy ?? "";
        NoBuy.Visibility = Seen(view.NoBuy is not null);
        Renews.Text = view.Renews ?? "";
        Renews.Visibility = Seen(view.Renews is not null);
        ShowPacks(w);
        None.Text = view.None ?? "";
        None.Visibility = Seen(view.None is not null);
        if (CompareTable.Visibility == Visibility.Visible) ShowCompare();
    }

    /// <summary>A plan's card, as the iPad's side by side.</summary>
    FrameworkElement PlanCardView(WordBook w, PlanCard card)
    {
        var item = card.Item;
        var stack = new StackPanel { Spacing = 10 };
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        title.Children.Add(Line(item.Name, 20, bold: true));
        if (item.Badge is { } badge)
            title.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 2, 8, 2), VerticalAlignment = VerticalAlignment.Center,
                BorderBrush = (Brush)Application.Current.Resources["TafsAmber"], BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = badge, FontSize = 12, Style = Look("TafsAmberWords") },
            });
        stack.Children.Add(title);
        if (item.Current) stack.Children.Add(Line(w.Get("plans.current"), 13, bold: true, soft: true));
        if (item.Who is { } who) stack.Children.Add(Line(who, 14, soft: true));
        if (item.Price is { } price)
        {
            var amount = new StackPanel { Spacing = 2 };
            amount.Children.Add(Line(price.Text, 28, bold: true));
            if (view.PriceLine is { } perMonth) amount.Children.Add(Line(perMonth, 13, soft: true));
            stack.Children.Add(amount);
        }
        if (item.Line is { } credits) stack.Children.Add(Line(credits, 15, bold: true));
        if (item.BarPct is { } pct) stack.Children.Add(Bar(pct));
        if (PlansView.PerThousand(w, item.Price) is { } per) stack.Children.Add(Line(per, 13, soft: true));
        if (item.Included.Count > 0)
        {
            stack.Children.Add(new TextBlock { Text = w.Get("plans.what_you_get"), Style = Look("TafsEyebrow") });
            foreach (var l in item.Included) stack.Children.Add(Tick(l));
        }
        if (card.Buy is { } buying)
        {
            var buy = new Button
            {
                Content = PlansView.BuyLabel(w, item), Style = Look(card.Featured ? "TafsPrimary" : "TafsOutlineButton"),
                HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = !busy, Margin = new Thickness(0, 6, 0, 0),
            };
            AutomationProperties.SetName(buy, PlansView.BuyName(w, item));
            AutomationProperties.SetAutomationId(buy, "plans.buy." + item.Id);
            buy.Click += async (_, _) => await BuyAsync(buying);
            stack.Children.Add(buy);
        }
        var border = new Border { Style = Look("TafsCard"), Child = stack };
        // The featured plan is outlined.
        if (card.Featured)
        {
            border.BorderBrush = (Brush)Application.Current.Resources["TafsBrand"];
            border.BorderThickness = new Thickness(2);
        }
        return border;
    }

    /// <summary>KIFF's bar, drawn to its <c>bar_pct</c>, never worked out here.</summary>
    static Grid Bar(int pct)
    {
        var bar = new Grid { Height = 5 };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(pct, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100 - pct, GridUnitType.Star) });
        var track = new Rectangle { RadiusX = 2.5, RadiusY = 2.5, Fill = (Brush)Application.Current.Resources["TafsLine"] };
        Grid.SetColumnSpan(track, 2);
        bar.Children.Add(track);
        bar.Children.Add(new Rectangle { RadiusX = 2.5, RadiusY = 2.5, Fill = (Brush)Application.Current.Resources["TafsOk"] });
        return bar;
    }

    static Grid Tick(string text)
    {
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(new FontIcon { Glyph = "", FontSize = 12, Style = Look("TafsOkIcon"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 0, 0) });
        var line = Line(text, 14);
        Grid.SetColumn(line, 1);
        row.Children.Add(line);
        return row;
    }

    /// <summary>The packs, under their title and line, each with its Get {pack} on kiff.dev where KIFF says <c>buy</c>.</summary>
    void ShowPacks(WordBook w)
    {
        Packs.Children.Clear();
        if (view.Packs.Count == 0) return;
        if (view.PacksTitle is { } title) Packs.Children.Add(Line(title, 20, bold: true));
        if (view.PacksSub is { } sub) Packs.Children.Add(Line(sub, 14, soft: true));
        foreach (var pack in view.Packs)
        {
            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var words = new StackPanel { Spacing = 2 };
            words.Children.Add(Line(pack.Item.Name, 15, bold: true));
            if (pack.Item.Price is { } amount) words.Children.Add(Line(amount.Text, 15));
            if (PlansView.PerThousand(w, pack.Item.Price) is { } per) words.Children.Add(Line(per, 13, soft: true));
            row.Children.Add(words);
            if (pack.Buy is { } buying)
            {
                var buy = new Button { Content = PlansView.BuyLabel(w, pack.Item), Style = Look("TafsOutlineButton"), IsEnabled = !busy, VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(buy, pack.Item.Name);
                AutomationProperties.SetAutomationId(buy, "plans.buy." + pack.Item.Id);
                buy.Click += async (_, _) => await BuyAsync(buying);
                Grid.SetColumn(buy, 1);
                row.Children.Add(buy);
            }
            Packs.Children.Add(new Border { Style = Look("TafsCard"), Child = row });
        }
    }

    /// <summary>Compare plans: opens the table of every plan's What you get lines under the cards, and closes it again.</summary>
    void OnCompare(object sender, RoutedEventArgs e)
    {
        CompareTable.Visibility = Seen(CompareTable.Visibility != Visibility.Visible);
        if (CompareTable.Visibility != Visibility.Visible) return;
        ShowCompare();
        CompareTable.StartBringIntoView();
    }

    void ShowCompare()
    {
        var table = new Grid { ColumnSpacing = 12, RowSpacing = 8 };
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        foreach (var _ in view.Plans) table.ColumnDefinitions.Add(new ColumnDefinition());
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var i = 0; i < view.Plans.Count; i++)
        {
            var name = Line(view.Plans[i].Item.Name, 14, bold: true);
            Grid.SetColumn(name, i + 1);
            table.Children.Add(name);
        }
        var rows = view.Compare();
        for (var r = 0; r < rows.Count; r++)
        {
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var line = Line(rows[r].Line, 14);
            Grid.SetRow(line, r + 1);
            table.Children.Add(line);
            for (var i = 0; i < rows[r].Has.Count; i++)
            {
                if (!rows[r].Has[i]) continue;
                var tick = new FontIcon { Glyph = "", FontSize = 12, Style = Look("TafsOkIcon"), HorizontalAlignment = HorizontalAlignment.Left };
                Grid.SetRow(tick, r + 1);
                Grid.SetColumn(tick, i + 1);
                table.Children.Add(tick);
            }
        }
        CompareTable.Child = table;
    }

    /// <summary>The window came back to the front: the offering read again, so a plan bought on kiff.dev shows as the account's.</summary>
    internal void CameBack() => _ = LoadAsync();

    /// <summary>
    /// A Buy, one at a time (a second press while one is out is ignored): KIFF's one-time link to kiff.dev's upgrade page opens
    /// in the browser, only when it is that page; with no link to ask for, the plain page; else KIFF's words, or the app's line
    /// for why, under the title, and nothing opens. An answer that lands after the session changed, or after Choose a plan was
    /// left, is dropped and opens nothing.
    /// </summary>
    async Task BuyAsync(BuyItem item)
    {
        if (busy || UsagePage.Calls is not { } calls) return;
        (busy, said) = (true, null);
        Show();
        var (status, body) = await calls.KiffSend(UpgradeLink.Path, item.Body());
        var answer = UpgradeLink.Read(App.Words, item, status, body, OperatingSystem.IsWindows());
        busy = false;
        // An answer that lands after another session began, or after Choose a plan was left, opens nothing.
        if (!ReferenceEquals(UsagePage.Calls, calls) || !ReferenceEquals(Frame?.Content, this)) return;
        if (answer.Url is { } url) _ = Windows.System.Launcher.LaunchUriAsync(url);
        said = answer.Said;
        Show();
    }

    static TextBlock Line(string text, double size, bool bold = false, bool soft = false) => new()
    {
        Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Style = Look(soft ? "TafsSoftText" : "TafsInkText"),
        FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
    };
}
