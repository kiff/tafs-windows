using System.ComponentModel;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Tafs.Core.Connections;

namespace Tafs.App;

/// <summary>The table's four widths, shared by every row of a page so the columns line up (the iPad's ConnectColumns).</summary>
public sealed class ConnectColumnsView : INotifyPropertyChanged
{
    public GridLength App { get; private set; } = new(1, GridUnitType.Star);
    public GridLength How { get; private set; } = new(150);
    public GridLength Whose { get; private set; } = new(130);
    public GridLength Status { get; private set; } = new(230);
    /// <summary>The table, or, too narrow for its columns, each row as its name over one line (the iPad's compact rows).</summary>
    public Visibility Table { get; private set; } = Visibility.Visible;
    public Visibility Narrow { get; private set; } = Visibility.Collapsed;

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Fit(double width)
    {
        var w = ConnectAppsScreen.Widths(width);
        (App, How, Whose, Status) = (new(w[0]), new(w[1]), new(w[2]), new(w[3]));
        var narrow = ConnectAppsScreen.Narrow(width);
        (Table, Narrow) = (narrow ? Visibility.Collapsed : Visibility.Visible, narrow ? Visibility.Visible : Visibility.Collapsed);
        PropertyChanged?.Invoke(this, new(null)); // all of them
    }
}

/// <summary>One row of the table as drawn: the column names, or an app.</summary>
public sealed class ConnectRowView
{
    public required ConnectColumnsView Columns { get; init; }
    public Thickness Divider { get; init; }
    /// <summary>The first app under the column names: its line over it only while the table shows them.</summary>
    public Visibility UnderHeader { get; init; } = Visibility.Collapsed;
    public Visibility IsHeader { get; init; } = Visibility.Collapsed;
    public Visibility IsApp { get; init; } = Visibility.Visible;
    public string HeadApp { get; init; } = "";
    public string HeadHow { get; init; } = "";
    public string HeadWhose { get; init; } = "";
    public string HeadStatus { get; init; } = "";
    public string Name { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string How { get; init; } = "";
    public string Whose { get; init; } = "";
    public string Status { get; init; } = "";
    public string UsedBy { get; init; } = "";
    public string Setup { get; init; } = "";
    /// <summary>A narrow row's one line under the name (<see cref="ConnectRow.Second"/>), amber for an app to sign in to again.</summary>
    public string Second { get; init; } = "";
    public Visibility SecondDim { get; init; } = Visibility.Visible;
    public Visibility SecondAmber { get; init; } = Visibility.Collapsed;
    public string Button { get; init; } = "";
    /// <summary>An app that needs setting up has its name in the soft colour, as on the iPad.</summary>
    public Visibility NameInk { get; init; } = Visibility.Visible;
    public Visibility NameSoft { get; init; } = Visibility.Collapsed;
    public Visibility HasUsedBy { get; init; } = Visibility.Collapsed;
    public Visibility HasSetup { get; init; } = Visibility.Collapsed;
    public double MinHeight { get; init; } = 52;
    public Visibility IsConnected { get; init; } = Visibility.Collapsed;
    public Visibility IsReconnect { get; init; } = Visibility.Collapsed;
    public Visibility HasButton { get; init; } = Visibility.Collapsed;
    /// <summary>The table's button beside the Status words, or under them when both are there (<see cref="ConnectAppsScreen.ButtonUnder"/>).</summary>
    public Visibility ButtonBeside { get; init; } = Visibility.Collapsed;
    public Visibility ButtonUnder { get; init; } = Visibility.Collapsed;
    /// <summary>Connect works: on a PC that approves, for an app connected by its sign-in, with a taf that needs it.</summary>
    public bool CanConnect { get; init; }
    public string ConnectName { get; init; } = "";
    public Microsoft.UI.Xaml.Media.ImageSource? Logo { get; init; }
    public Visibility HasLogo { get; init; } = Visibility.Collapsed;
    /// <summary>Its connections open (<see cref="AppConnections.Opens"/>), named "Your Stripe connections".</summary>
    public Visibility Opens { get; init; } = Visibility.Collapsed;
    public string OpensName { get; init; } = "";
    public ConnectApp? App { get; init; }
}

/// <summary>
/// An app's connections, from Connect apps (the iPad's <c>AppConnectionsView</c>): this PC's signed read of planque's grants,
/// the taf each was made for by its agent, whether this person manages Cards (who may end one), and the ending itself:
/// Windows Hello in the question's words, then planque's DELETE for each, signed by this device.
/// </summary>
public sealed record ConnectionsCalls(Func<Task<IReadOnlyList<Tafs.Core.Kiff.PlanqueGrant>?>> Grants, Func<Tafs.Core.Kiff.PlanqueGrant, string?> TafOf,
    bool Manages, Func<IReadOnlyList<string>, string, Task<(int Left, string? Why, bool Stopped)>> End,
    Func<Tafs.Core.Kiff.PlanqueGrant, IReadOnlyList<string>>? AlsoStops = null);

/// <summary>
/// How Connect apps opens: the iPad's sample list for a screenshot, or tafs cloud's read as the session with this PC's
/// signed grants read (the proof, as Setup sends it); with neither, only its title.
/// </summary>
public sealed record ConnectAppsOpening(ConnectAppsList? Sample, Func<string, string?, Task<Tafs.Core.Taf.CloudRead>>? Read, Func<Task<string?>>? Proof,
    ConnectionsCalls? Connections = null, bool OpenFirst = false, Action? Back = null, ConnectAppsConnecting? Connecting = null,
    ConnectAppsConnecting? SigningAgain = null)
{
    /// <summary>
    /// Sign in again on a saved sign-in (its grant): planque's live view, opened over the app. The problem when it didn't
    /// open, else none. With none, Sign in again isn't offered.
    /// </summary>
    public Func<string, Task<string?>>? SignIn { get; init; }

    /// <summary>
    /// Watch the run on a saved sign-in (its grant): its hosted browser run, view only, over the app. With none, Watch the run
    /// isn't offered.
    /// </summary>
    public Action<string>? Watch { get; init; }

    /// <summary>
    /// Whether Account offers Chrome: only once planque lists the account's Chromes (its switch decides, never the app). With
    /// none, or false, the Chrome way's card offers no pairing.
    /// </summary>
    public Func<Task<bool>>? ChromesOffered { get; init; }

    /// <summary>No Chrome paired (tafs cloud's <c>paired: false</c>): Account › Chrome, to pair one. Pairing is the person's own touch.</summary>
    public Action? PairChrome { get; init; }
}

/// <summary>
/// Connect apps: tafs cloud's list read as the session, searched as the person types, More apps for its next page; or the
/// iPad's sample. Connect stays dimmed until connecting is ported.
/// </summary>
public sealed partial class ConnectAppsPage : Page, IReadsAgain
{
    readonly ConnectColumnsView columns = new();
    ConnectAppsOpening? opening;
    ConnectAppsList? shown;
    /// <summary>The search shown, for its next page; only the newest read may replace the list, as the iPad's connectAppsRequest.</summary>
    string query = "";
    int request;
    CancellationTokenSource? typing;

    public static event Action? AskCoachChosen;
    /// <summary>
    /// Ask Coach on an app no taf needs: a new conversation, so Coach sets one up from a clean start, with its first message
    /// written in the input for the person to send or edit (the owner's test).
    /// </summary>
    public static event Action<string>? AskCoachAnew;

    public ConnectAppsPage()
    {
        InitializeComponent();
        // The Browsers card is drawn in code with the theme's brushes (Look): drawn again when the theme changes.
        ActualThemeChanged += (_, _) => ShowBrowsers();
    }

    void OnBackToAccount(object sender, RoutedEventArgs e) => opening?.Back?.Invoke();

    /// <summary>Each sign-out moves it on: the kept page then starts from nothing, even on Back, never with the last account's apps.</summary>
    static int forgotten;
    int seen;

    /// <summary>Signed out: the list kept in the cached page goes with the account.</summary>
    public static void Forget() => forgotten++;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        var w = App.Words;
        Heading.Text = w.Get("connect.apps.title");
        YoursTitle.Text = w.Get("connect.apps.yours");
        DiscoverTitle.Text = w.Get("connect.apps.discover");
        BrowsersTitle.Text = w.Get("connect.v2.browsers");
        BrowsersLine.Text = w.Get("connect.v2.browsers_subtitle");
        AskCoach.Content = w.Get("connect.apps.not_listed");
        More.Content = w.Get("connect.more_apps");
        Search.PlaceholderText = w.Get("connect.apps.search");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Search, w.Get("connect.apps.search"));
        // Kept in memory (the page is cached): back from an app's connections, the list is as it was, never read again
        // from the top; an ending there reads it itself.
        if (e.NavigationMode == NavigationMode.Back && shown is not null && seen == forgotten) return;
        var before = opening;
        opening = e.Parameter as ConnectAppsOpening;
        // From Account: Back to it.
        BackToAccount.Content = "‹ " + w.Get("common.back");
        BackToAccount.Visibility = opening?.Back is null ? Visibility.Collapsed : Visibility.Visible;
        // Opened again in the same session: the list kept shows at once, and is read again quietly over it. Another
        // session, or the sample, starts from nothing: one account's apps never show for another.
        var same = before?.Read is not null && ReferenceEquals(before.Read, opening?.Read) && shown is not null && query.Length == 0 && seen == forgotten;
        seen = forgotten;
        if (!same)
        {
            (grants, grantsRead, query, chromesOffered) = ([], false, "", false);
            Search.Text = "";
            Show(opening?.Sample);
        }
        if (opening?.Read is not null)
        {
            SearchRow.Visibility = Visibility.Visible;
            _ = ReadAsync("");
        }
        _ = ReadChromesOfferedAsync();
    }

    /// <summary>Whether Chromes are offered on this account, as Account reads it, for the Chrome way's "Pair a Chrome".</summary>
    bool chromesOffered;

    async Task ReadChromesOfferedAsync()
    {
        if (opening?.ChromesOffered is not { } offered || opening.PairChrome is null) return;
        var mine = opening;
        var on = await offered();
        if (opening != mine || on == chromesOffered) return;
        chromesOffered = on;
        ShowBrowsers();
    }

    /// <summary>
    /// The first page for what was typed, as the iPad's <c>loadConnectApps</c>: a new search empties the list while it's read;
    /// the proof goes with it, so tafs cloud can say which removed tafs' connections may be cleared. A read that fails says so.
    /// tafs cloud's list and planque's connections are asked for at once, and each is drawn when it comes: neither waits for the other.
    /// </summary>
    async Task ReadAsync(string q)
    {
        if (opening?.Read is not { } read) return;
        var mine = ++request;
        if (q != query || shown is null)
        {
            Show(null);
            Reading.Visibility = Visibility.Visible;
        }
        query = q;
        var proof = opening.Proof is { } signed ? await signed() : null;
        if (mine != request) return;
        var connections = ReadGrantsAsync(mine);
        var answer = await read(ConnectAppsScreen.Path(q), proof);
        if (mine != request) return;
        Reading.Visibility = Visibility.Collapsed;
        if (answer.Answer is { } json) Show(ConnectAppsScreen.Read(json.GetRawText()));
        else Problem.Text = App.Words.Get("connect.apps_not_read", ("why", answer.Why ?? ""));
        Problem.Visibility = Seen(answer.Answer is null);
        // Whoever reads again after an ending gets both.
        await connections;
        // For a screenshot (--page connect-connections): the first app whose connections open.
        if (mine == request && opening is { OpenFirst: true, Connections: { } calls } && shown?.Apps.FirstOrDefault(a => AppConnections.Opens(a, grants)) is { } first)
            DispatcherQueue.TryEnqueue(() => Open(first, calls));
    }

    /// <summary>The account's connections, as this PC reads them, so a row opens its connections where it has any.</summary>
    async Task ReadGrantsAsync(int mine)
    {
        if (opening?.Connections is not { } calls || await calls.Grants() is not { } read || mine != request) return;
        (grants, grantsRead) = (read, true);
        // Before tafs cloud's list there's no row to draw yet; it's drawn with these when it comes.
        if (shown is not null) Show(shown);
    }

    /// <summary>The account's connections, as this PC last read them; none until read, or without the read.</summary>
    IReadOnlyList<Tafs.Core.Kiff.PlanqueGrant> grants = [];
    bool grantsRead;

    /// <summary>An app's connections, in this frame, with Back, as the iPad's NavigationLink.</summary>
    void OnOpenConnections(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ConnectRowView { App: { } app } && opening?.Connections is { } calls) Open(app, calls);
    }

    /// <summary>Whether this app's Sign in again opens its connections (<see cref="AppConnections.OpensToSignIn"/>).</summary>
    bool OpensToSignIn(ConnectApp app) => opening?.Connections is { } calls &&
        AppConnections.OpensToSignIn(app, grants, calls.Manages, (shown?.RemovedTafs ?? []).Select(t => t.Agent).ToHashSet());

    /// <summary>
    /// Connect, as the iPad's: "Which taf is this for?" among the tafs that need the app (asked only when there's more than one),
    /// tafs cloud starts the connection for it, then its approval sheet. Connected, the list is read again. Sign in again opens the app's
    /// connections instead, the signed-out ones first, each with its own button (<see cref="AppConnections.OpensToSignIn"/>).
    /// </summary>
    async void OnConnect(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ConnectRowView { App: { } signedOut } && opening?.Connections is { } calls && OpensToSignIn(signedOut))
        {
            Open(signedOut, calls);
            return;
        }
        if ((sender as FrameworkElement)?.DataContext is not ConnectRowView { App: { } app } || opening?.Connecting is not { } connecting) return;
        var w = App.Words;
        var tafs = ConnectAppsScreen.ConnectableTafs(connecting.Tafs, app);
        if (ConnectAppsScreen.Route(app, tafs) == ConnectRoute.AskCoach)
        {
            AskCoachAnew?.Invoke(ConnectAppsScreen.AskCoachFirstMessage(w, app));
            return;
        }
        if (tafs.Count == 0) return;
        var taf = tafs[0].Id;
        if (tafs.Count > 1)
        {
            var choices = new RadioButtons { SelectedIndex = 0 };
            foreach (var (_, name) in tafs) choices.Items.Add(name);
            var which = new ContentDialog
            {
                XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = w.Get("connect.which_taf"), Content = choices,
                PrimaryButtonText = w.Get("connect.apps.connect"), CloseButtonText = w.Get("common.cancel"), DefaultButton = ContentDialogButton.Primary,
            };
            if (await which.ShowAsync() != ContentDialogResult.Primary || choices.SelectedIndex < 0) return;
            taf = tafs[choices.SelectedIndex].Id;
        }
        Problem.Visibility = Visibility.Collapsed;
        var (started, why) = await connecting.Start(app, taf);
        if (started is not { } start)
        {
            if (why is not null) (Problem.Text, Problem.Visibility) = (why, Visibility.Visible);
            return;
        }
        // A key-based app: its own sheet, in tafs cloud's words, with Paste.
        var connected = start.NeedsKey
            ? connecting.GiveKey is not null && await KeyDialog.ShowAsync(XamlRoot, ActualTheme, app, start.Grant, connecting)
            : await ConnectDialog.ShowAsync(XamlRoot, ActualTheme, app, start.Grant, connecting);
        if (connected) await ReadAsync(query);
    }

    void Open(ConnectApp app, ConnectionsCalls calls)
    {
        if (shown is { } list)
            Frame.Navigate(typeof(AppConnectionsPage), new AppConnectionsOpening(app, list.RemovedTafs, grants, grantsRead, calls, async () =>
            {
                // Ended or signed in again: the connections and the list are read again, as the iPad's disconnect does.
                await ReadAsync(query);
                return (grants, shown?.RemovedTafs ?? []);
            }, opening?.SigningAgain));
    }

    /// <summary>More apps, as the iPad's <c>loadMoreConnectApps</c>: the same search's next page, added only if nothing changed meanwhile.</summary>
    async void OnMore(object sender, RoutedEventArgs e)
    {
        if (opening?.Read is not { } read || shown is not { NextCursor: { } cursor } before) return;
        var (mine, q) = (request, query);
        More.Content = App.Words.Get("common.loading");
        More.IsEnabled = false;
        // A fresh signed grants read with it, as the iPad's: planque takes each once, and with it the next page's apps say
        // which tafs need them by their Cards too, and which connections were made under a taf that doesn't.
        var proof = opening.Proof is { } signed ? await signed() : null;
        var answer = await read(ConnectAppsScreen.Path(q, before.Provider, cursor), proof);
        More.Content = App.Words.Get("connect.more_apps");
        More.IsEnabled = true;
        if (mine != request || q != query || shown?.NextCursor != cursor) return;
        if (answer.Answer is { } json) Show(ConnectAppsScreen.More(before, ConnectAppsScreen.Read(json.GetRawText())));
        else Problem.Text = App.Words.Get("connect.more_apps_could_not_listed", ("why", answer.Why ?? ""));
        Problem.Visibility = Seen(answer.Answer is null);
    }

    /// <summary>As the person types, a moment after the last key, as the iPad's .task(id: query): 0.3 s, at once when it's emptied.</summary>
    async void OnSearch(object sender, TextChangedEventArgs e)
    {
        typing?.Cancel();
        typing = new CancellationTokenSource();
        var token = typing.Token;
        var q = Search.Text;
        try { if (q.Length > 0) await Task.Delay(300, token); }
        catch (TaskCanceledException) { return; }
        await ReadAsync(q);
    }

    void Show(ConnectAppsList? list)
    {
        var w = App.Words;
        shown = list;
        var (yours, discover) = list is null ? ([], []) : ConnectAppsScreen.Split(list.Apps);
        // The column names head the first table shown, as on the iPad.
        Yours.ItemsSource = Rows(yours, header: true);
        Discover.ItemsSource = Rows(discover, header: yours.Count == 0);
        YoursTitle.Visibility = YoursPanel.Visibility = Seen(yours.Count > 0);
        DiscoverTitle.Visibility = DiscoverPanel.Visibility = Seen(discover.Count > 0);
        WhyThroughCoach.Text = w.Get("connect.apps.why_through_coach");
        WhyThroughCoach.Visibility = Seen(ConnectAppsScreen.SaysWhyThroughCoach(discover.Count, Search.Text));
        MakeOneText.Text = w.Get("connect.apps_connect_taf_make_one");
        MakeOne.Visibility = Seen(ConnectAppsScreen.SaysMakeATaf(discover.Count, connectableTafs: opening?.Connecting?.Tafs.Count ?? 0));
        AskCoachPanel.Visibility = Seen(list?.ByKey == true);
        MorePanel.Visibility = Seen(list?.NextCursor is not null);
        ShowBrowsers();
    }

    /// <summary>Why Sign in again didn't open, by saved sign-in, shown under its row until it's asked again.</summary>
    readonly Dictionary<string, string> signInProblem = [];

    /// <summary>Why? opened, by saved sign-in.</summary>
    readonly HashSet<string> whyOpen = [];

    /// <summary>
    /// A saved sign-in (the iPad's <c>SavedSignInRow</c>), set in under its browser's way: the site's initials and name, its
    /// health line and who uses it, toned by the health, Why? when tafs cloud says why, and Sign in again when tafs cloud
    /// offers it, in the accent when the sign-in needs the person.
    /// </summary>
    FrameworkElement SavedSignInRow(Tafs.Core.Taf.SavedSignIn sign)
    {
        var row = new StackPanel { Spacing = 6 };
        var top = new Grid { ColumnSpacing = 10 };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var initials = new Border
        {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(7), VerticalAlignment = VerticalAlignment.Center,
            Background = Look("TafsSoftWash"),
            Child = new TextBlock
            {
                Text = sign.Initials, FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Foreground = Look("TafsSoft"),
            },
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(initials, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        top.Children.Add(initials);

        var words = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var site = Text(sign.Site, 14, "TafsInk");
        site.FontWeight = Microsoft.UI.Text.FontWeights.Medium;
        words.Children.Add(site);
        if (sign.StatusLine is { } status)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            var health = Text(status, 12.5, sign.Health?.Tone switch
            {
                Tafs.Core.Taf.SignInTone.Soon => "TafsAmberText",
                Tafs.Core.Taf.SignInTone.Stopped => "TafsNo",
                _ => "TafsSoft",
            });
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(health, "connect.site.health");
            line.Children.Add(health);
            if (sign.Health?.Why is { } why)
            {
                var info = new HyperlinkButton
                {
                    Padding = new Thickness(2, 0, 2, 0), MinWidth = 0, MinHeight = 0, VerticalAlignment = VerticalAlignment.Center,
                    Content = new FontIcon { Glyph = "\uE946", FontSize = 12 },
                    Foreground = Look("TafsDim"),
                };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(info, why);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(info, "connect.site.why");
                info.Click += (_, _) =>
                {
                    if (!whyOpen.Remove(sign.Id)) whyOpen.Add(sign.Id);
                    ShowBrowsers();
                };
                line.Children.Add(info);
            }
            words.Children.Add(line);
        }
        Grid.SetColumn(words, 1);
        top.Children.Add(words);

        // Its buttons, at the row's end: Watch the run, then Sign in again.
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(actions, 2);
        top.Children.Add(actions);
        // Watch the run: a saved sign-in is a hosted browser connection's, and planque answers its owner alone.
        if (opening?.Watch is { } watch)
        {
            var watching = new HyperlinkButton { Content = App.Words.Get("watch_run.open"), VerticalAlignment = VerticalAlignment.Center };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(watching, "connect.site.watch");
            watching.Click += (_, _) => watch(sign.Grant);
            actions.Children.Add(watching);
        }
        if (sign.SignIn is { } title && opening?.SignIn is { } signIn)
        {
            var button = new Button { Content = title, VerticalAlignment = VerticalAlignment.Center };
            if (sign.Health?.AsksToSignIn == true) button.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
            else button.Style = (Style)Application.Current.Resources["TafsOutlineButton"];
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(button, "connect.site.sign-in");
            button.Click += async (_, _) =>
            {
                button.IsEnabled = false;
                signInProblem.Remove(sign.Id);
                var problem = await signIn(sign.Grant);
                if (problem is not null) signInProblem[sign.Id] = problem;
                ShowBrowsers();
            };
            actions.Children.Add(button);
        }
        row.Children.Add(top);

        if (whyOpen.Contains(sign.Id) && sign.Health?.Why is { } open)
        {
            var whyText = Text(open, 12.5, "TafsDim");
            whyText.Margin = new Thickness(38, 0, 0, 0);
            row.Children.Add(whyText);
        }
        if (signInProblem.TryGetValue(sign.Id, out var said))
        {
            var problemText = Text(said, 12.5, "TafsNo");
            problemText.Margin = new Thickness(38, 0, 0, 0);
            row.Children.Add(problemText);
        }
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(row, "connect.saved-sign-in");
        row.Margin = new Thickness(40, 0, 0, 0);
        return row;
    }

    /// <summary>Reads the list again as it's searched now: after the live sign-in view closes, its health may have changed.</summary>
    internal Task ReadAgainAsync() => ReadAsync(query);

    void IReadsAgain.InternetBack()
    {
        if (Problem.Visibility == Visibility.Visible) _ = ReadAgainAsync();
    }

    /// <summary>
    /// Browsers (the Connect apps mockup's first section): where tafs browse, then the two ways (the iPad's
    /// <c>BrowserWayRow</c>), each with its title, its state on this account when tafs cloud has one, its line, and its facts,
    /// and each saved sign-in set in under the cloud browser's way (<see cref="Tafs.Core.Taf.BrowserWays.SignInsAfter"/>). The cloud browser not offered on this account says tafs cloud's reason, where Connect
    /// would be; with no Chrome paired, the Chrome way offers "Pair a Chrome" (Account › Chrome), only where Chromes are offered.
    /// </summary>
    void ShowBrowsers()
    {
        var ways = shown?.Ways ?? [];
        var saved = shown?.SavedSignIns ?? [];
        Ways.Children.Clear();
        // Each saved sign-in once, under the cloud browser's way; with no cloud way sent, after the ways, never dropped.
        var after = Tafs.Core.Taf.BrowserWays.SignInsAfter(ways);
        void SignedIn()
        {
            foreach (var sign in saved) Ways.Children.Add(SavedSignInRow(sign));
        }
        for (var i = 0; i < ways.Count; i++)
        {
            var way = ways[i];
            var row = new StackPanel { Spacing = 4 };
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            head.Children.Add(Text(way.Title, 15, "TafsInk", semibold: true));
            if (way.Status is { } status)
                head.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 2, 8, 2), VerticalAlignment = VerticalAlignment.Center,
                    Background = Look("TafsSoftWash"),
                    Child = Text(status, 11, "TafsSoft", semibold: true),
                });
            row.Children.Add(head);
            row.Children.Add(Text(way.Line, 13, "TafsSoft"));
            foreach (var fact in way.Facts) row.Children.Add(Text("· " + fact, 12, "TafsDim"));
            if (way.NotOffered is { } reason)
            {
                var said = Text(reason, 13, "TafsSoft", semibold: true);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(said, "connect.way.reason." + way.Way);
                row.Children.Add(said);
            }
            if (way.UnpairedChrome && chromesOffered && opening?.PairChrome is { } pair)
            {
                var button = new Button
                {
                    Content = App.Words.Get("chrome.pair"), Margin = new Thickness(0, 4, 0, 0),
                    Style = (Style)Application.Current.Resources["TafsOutlineButton"],
                };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(button, "connect.way.pair_chrome");
                button.Click += (_, _) => pair();
                row.Children.Add(button);
            }
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(row, "connect.way." + way.Way);
            Ways.Children.Add(row);
            if (after == i) SignedIn();
        }
        if (after is null) SignedIn();
        // Browsers whenever tafs cloud sends a way or a saved sign-in.
        BrowsersTitle.Visibility = BrowsersLine.Visibility = WaysPanel.Visibility = Seen(ways.Count > 0 || saved.Count > 0);
    }

    /// <summary>
    /// A brush of the page's theme as it shows (Light or Dark, the window's choice): the app-level entry is the default theme's,
    /// which in dark drew dark ink on the dark card. The cards are drawn again when the theme changes.
    /// </summary>
    Microsoft.UI.Xaml.Media.Brush Look(string key) => ChatViews.ThemeBrush(ActualTheme, key);

    TextBlock Text(string text, double size, string ink, bool semibold = false) => new()
    {
        Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap,
        Foreground = Look(ink),
        FontWeight = semibold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
    };

    static Visibility Seen(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

    List<ConnectRowView> Rows(IReadOnlyList<ConnectApp> apps, bool header)
    {
        var w = App.Words;
        var rows = new List<ConnectRowView>();
        if (header && apps.Count > 0)
            rows.Add(new ConnectRowView
            {
                Columns = columns, IsHeader = Visibility.Visible, IsApp = Visibility.Collapsed, MinHeight = 0,
                HeadApp = w.Get("connect.apps.column_app"), HeadHow = w.Get("connect.apps.column_how"),
                HeadWhose = w.Get("connect.apps.column_whose"), HeadStatus = w.Get("connect.apps.column_status"),
            });
        foreach (var app in apps)
        {
            var said = ConnectAppsScreen.Row(w, app);
            var route = opening?.Connecting is { } c ? ConnectAppsScreen.Route(app, ConnectAppsScreen.ConnectableTafs(c.Tafs, app)) : ConnectRoute.NoTaf;
            // No taf needs it: Ask Coach, which sets one up.
            var toSignIn = OpensToSignIn(app);
            var button = ConnectAppsScreen.Button(w, app) is { } b && route == ConnectRoute.AskCoach && !toSignIn ? w.Get("coach.ask") : ConnectAppsScreen.Button(w, app);
            rows.Add(new ConnectRowView
            {
                Columns = columns,
                Divider = new Thickness(0, rows.Count > 0 && !(header && rows.Count == 1) ? 1 : 0, 0, 0),
                UnderHeader = Seen(header && rows.Count == 1),
                Name = app.DisplayName, Subtitle = app.Subtitle ?? "",
                How = said.How, Whose = said.Whose ?? "",
                Status = said.Setup is null ? said.Status ?? "" : "", Setup = said.Setup ?? "", HasSetup = Seen(!string.IsNullOrEmpty(said.Setup)),
                NameInk = Seen(!ConnectAppsScreen.NameIsSoft(app)), NameSoft = Seen(ConnectAppsScreen.NameIsSoft(app)),
                IsConnected = Seen(app.Connected && said.Setup is null), IsReconnect = Seen(app.NeedsReconnect && said.Setup is null),
                UsedBy = said.Setup is null ? said.UsedBy ?? "" : "", HasUsedBy = Seen(said.Setup is null && said.UsedBy is not null),
                Second = said.Second, SecondDim = Seen(!app.NeedsReconnect), SecondAmber = Seen(app.NeedsReconnect),
                Button = button ?? "", HasButton = Seen(button is not null),
                ButtonBeside = Seen(button is not null && !ConnectAppsScreen.ButtonUnder(said.Status, said.Setup, button)),
                ButtonUnder = Seen(ConnectAppsScreen.ButtonUnder(said.Status, said.Setup, button)),
                // Connecting by a key comes with its own change; by a sign-in, for a taf that needs the app.
                CanConnect = toSignIn || route == ConnectRoute.AskCoach || (route == ConnectRoute.Ask && (!app.TakesKey || opening?.Connecting?.GiveKey is not null)),
                ConnectName = (button ?? "") + ", " + app.DisplayName,
                Logo = ConnectAppsScreen.LogoUrl(app.Logo) is { } logo ? new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(logo) : null,
                HasLogo = Seen(ConnectAppsScreen.LogoUrl(app.Logo) is not null),
                Opens = Seen(opening?.Connections is not null && AppConnections.Opens(app, grants)),
                OpensName = w.Get("connect.apps.your_connections", ("app", app.DisplayName)),
                App = app,
            });
        }
        return rows;
    }

    void OnPanelSized(object sender, SizeChangedEventArgs e)
    {
        var border = (Border)sender;
        columns.Fit(e.NewSize.Width - border.Padding.Left - border.Padding.Right);
    }

    void OnAskCoach(object sender, RoutedEventArgs e) => AskCoachChosen?.Invoke();
}
