using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Tafs.Core.Usage;
using Tafs.Core.Words;

namespace Tafs.App;

/// <summary>
/// Choose a plan (Change plan when KIFF marks the account's plan), the owner's single list on every app: KIFF's
/// <c>GET /v1/offering?channel=web</c> read as the session that reads KIFF's usage (<see cref="UsagePage.Calls"/>), each time it
/// opens, drawn as <see cref="PlansView"/> says. One column of full-width cards: the name and who it's for, the price and KIFF's
/// line after it ("a month, VAT included"), one filled "Get {plan} on kiff.dev" the same on every card that can be bought (and
/// in its place on any other card, why not: Current plan, KIFF's line, or the app's "Not available here right now."), then
/// what the plan adds to the one before ("Everything in {plan}, plus:"). No "Cancel anytime": the renewal line says how, once. Once under the cards: KIFF's renewal line, then Terms and Privacy; then the
/// packs. Only for whoever manages billing. A read that fails draws nothing. A Buy opens kiff.dev's upgrade page for the item,
/// signed in through KIFF's one-time link (else the plain page), one at a time. Read again when the window comes back to the
/// front, so the plan bought there shows.
/// </summary>
public sealed partial class PlansPage : Page, IReadsAgain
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
        Heading.Text = w.Get(view.HasCurrent ? "usage.change_plan" : "usage.choose_plan");
        Said.Text = said ?? "";
        Said.Visibility = Seen(said is not null);
        Cards.Children.Clear();
        for (var i = 0; i < view.Plans.Count; i++) Cards.Children.Add(PlanCardView(w, i));
        Renews.Text = view.Renews ?? "";
        Renews.Visibility = Seen(view.Renews is not null);
        Legal.Children.Clear();
        if (view.Plans.Count > 0)
        {
            Legal.Children.Add(LegalLink(w.Get("settings.terms"), Tafs.Core.SignIn.SignInScreen.Terms(w.Language), "plans.terms"));
            Legal.Children.Add(LegalLink(w.Get("settings.privacy_policy"), Tafs.Core.SignIn.SignInScreen.Privacy(w.Language), "plans.privacy"));
        }
        Legal.Visibility = Seen(view.Plans.Count > 0);
        ShowPacks(w);
        None.Text = view.None ?? "";
        None.Visibility = Seen(view.None is not null);
    }

    static HyperlinkButton LegalLink(string text, Uri uri, string id)
    {
        var link = new HyperlinkButton { Content = text, NavigateUri = uri, Padding = new Thickness(0), FontSize = 13 };
        AutomationProperties.SetAutomationId(link, id);
        return link;
    }

    /// <summary>
    /// A plan's card, full width: its name and who it's for; the price and KIFF's line after it; one filled Get {plan} on
    /// kiff.dev, the same on every card that can be bought, or in its place why not; then what the
    /// plan adds to the one before it.
    /// </summary>
    FrameworkElement PlanCardView(WordBook w, int index)
    {
        var card = view.Plans[index];
        var item = card.Item;
        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(Line(item.Name, 20, bold: true));
        if (item.Who is { } who) stack.Children.Add(Line(who, 14, soft: true));
        if (view.PriceOf(item) is { } price)
        {
            var amount = new StackPanel { Spacing = 2 };
            amount.Children.Add(new TextBlock
            {
                Text = price, FontSize = 28, TextWrapping = TextWrapping.NoWrap, Style = Look("TafsInkText"),
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            });
            if (view.PriceLine is { } perMonth) amount.Children.Add(Line(perMonth, 13, soft: true));
            stack.Children.Add(amount);
        }
        if (card.Buy is { } buying)
        {
            var buy = new Button
            {
                Content = PlansView.BuyLabel(w, item), Style = Look("TafsPrimary"),
                HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = !busy, Margin = new Thickness(0, 6, 0, 0),
            };
            AutomationProperties.SetName(buy, PlansView.BuyName(w, item));
            AutomationProperties.SetAutomationId(buy, "plans.buy." + item.Id);
            buy.Click += async (_, _) => await BuyAsync(buying);
            stack.Children.Add(buy);
        }
        else
        {
            // Why there's no Buy, in its place: never a disabled button, never a blank card. KIFF's line where it sent one.
            var why = card.Why switch
            {
                NoBuy.Current => w.Get("plans.current"),
                _ => card.WhyLine ?? w.Get("plans.not_available"),
            };
            var reason = Line(why, 14, bold: card.Why == NoBuy.Current, soft: card.Why != NoBuy.Current);
            reason.Margin = new Thickness(0, 6, 0, 0);
            AutomationProperties.SetAutomationId(reason, "plans.no-buy." + item.Id);
            stack.Children.Add(reason);
        }
        var (previous, adds) = view.Adds(index);
        if (adds.Count > 0)
        {
            // Never a heading over no lines.
            if (previous is not null) stack.Children.Add(Line(w.Get("plans.everything_in", ("plan", previous.Name)), 14, bold: true));
            foreach (var l in adds) stack.Children.Add(Tick(l));
        }
        return new Border { Style = Look("TafsCard"), Child = stack };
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

    /// <summary>The window came back to the front: the offering read again, so a plan bought on kiff.dev shows as the account's.</summary>
    internal void CameBack() => _ = LoadAsync();

    // A read that failed draws nothing, and isn't said, so it's read again whatever is here.
    void IReadsAgain.InternetBack() => CameBack();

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
        Text = App.Drawn(text), TextReadingOrder = App.ReadingOrder(text), FontSize = size, TextWrapping = TextWrapping.Wrap, Style = Look(soft ? "TafsSoftText" : "TafsInkText"),
        FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
    };
}
