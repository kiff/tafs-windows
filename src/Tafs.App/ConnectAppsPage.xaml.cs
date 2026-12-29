using System.ComponentModel;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Tafs.Core.Connections;
using Tafs.Core.Kiff;

namespace Tafs.App;

/// <summary>An app's or a browser's row as drawn: one thing to press, with its one line.</summary>
public sealed class ConnectRowView : INotifyPropertyChanged
{
    bool chosen;

    /// <summary>What it opens, by a key of its own: an app's, a Chrome's or the cloud browser's.</summary>
    public required string Key { get; init; }
    public required Action Press { get; init; }
    public Thickness Divider { get; init; }
    public string Name { get; init; } = "";
    public string Line { get; init; } = "";
    /// <summary>The whole row as Narrator says it.</summary>
    public string Said => Line.Length == 0 ? Name : Name + ", " + Line;
    public string Id => "connect.row." + Key;
    public string Initials { get; init; } = "";
    public Visibility LineSoft { get; init; }
    public Visibility LineNeeds { get; init; }
    public Microsoft.UI.Xaml.Media.ImageSource? Logo { get; init; }
    public Visibility HasLogo => Logo is null ? Visibility.Collapsed : Visibility.Visible;
    public Visibility NoLogo => Logo is null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ChosenShown => chosen ? Visibility.Visible : Visibility.Collapsed;

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Choose(bool on)
    {
        if (chosen == on) return;
        chosen = on;
        PropertyChanged?.Invoke(this, new(nameof(ChosenShown)));
    }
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

    /// <summary>The account's paired Chromes and unpairing one, as this PC reads them; none over the sample or signed out.</summary>
    internal ChromesCalls? Chromes { get; init; }

    /// <summary>For a screenshot: the first app that nobody has connected, in place of the first they have.</summary>
    public bool OpensNew { get; init; }

    /// <summary>The tab it opens on: Apps, but for a screenshot of another.</summary>
    public ConnectTab Tab { get; init; }

    /// <summary>No Chrome paired (tafs cloud's <c>paired: false</c>): Account › Chrome, to pair one. Pairing is the person's own touch.</summary>
    public Func<Task>? PairChrome { get; init; }
}

/// <summary>
/// Connect apps: tafs cloud's list read as the session, searched as the person types, More apps for its next page; or the
/// iPad's sample. A row opens the app's page beside the list, or the way to connect it where nobody has.
/// </summary>
public sealed partial class ConnectAppsPage : Page, IReadsAgain
{
    ConnectTab tab = ConnectTab.Apps;
    /// <summary>The app whose page is open, by its key, and whether the person opened it: one opened for them never stands in the list's place.</summary>
    string? chosen;
    bool picked;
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
        YoursTitle.Text = Tafs.Core.Home.Sidebar.Eyebrow(w, "connect.apps.yours");
        DiscoverTitle.Text = Tafs.Core.Home.Sidebar.Eyebrow(w, "connect.apps.discover");
        AddTitle.Text = Tafs.Core.Home.Sidebar.Eyebrow(w, "door.add_short");
        Add.Content = "+ " + w.Get("door.add_short");
        AddApp.Text = w.Get("connect.connect_an_app");
        AddChrome.Text = w.Get("chrome.pair");
        Pick.Text = w.Get("connect.v2.pick");
        NoneFound.Text = w.Get("connect.apps.none");
        AskCoach.Content = w.Get("connect.apps.not_listed");
        More.Content = w.Get("connect.more_apps");
        Search.PlaceholderText = w.Get("connect.apps.search");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Search, w.Get("connect.apps.search"));
        ShowTabs();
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
            (grants, grantsRead, query, chromes) = ([], false, "", null);
            Search.Text = "";
            tab = opening?.Tab ?? ConnectTab.Apps;
            ShowTabs();
            Close();
            Show(opening?.Sample);
        }
        if (opening?.Read is not null)
        {
            Search.Visibility = Visibility.Visible;
            _ = ReadAsync("");
        }
        _ = ReadChromesAsync();
    }

    /// <summary>The account's paired Chromes, as planque lists them; none until read, or where Chromes aren't offered on this account.</summary>
    IReadOnlyList<PairedChrome>? chromes;

    async Task ReadChromesAsync()
    {
        if (opening?.Chromes is not { } calls) return;
        var mine = opening;
        var (_, read, _, _) = await calls.Load();
        // Unread, what was read before stays: a list that didn't come isn't "no Chrome".
        if (opening != mine || read is null) return;
        chromes = read;
        ShowBrowsers();
        Follow();
        OpenFirst();
        Mark();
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
        if (mine == request && opening is { OpenFirst: true } && shown?.Apps.FirstOrDefault(a => AppPage.Has(a, grants) != opening.OpensNew) is { } first)
            DispatcherQueue.TryEnqueue(() => Open(first, byPerson: true));
    }

    /// <summary>The account's connections, as this PC reads them, so a row opens its connections where it has any.</summary>
    async Task ReadGrantsAsync(int mine)
    {
        if (opening?.Connections is not { } calls || await calls.Grants() is not { } read || mine != request) return;
        (grants, grantsRead) = (read, true);
        // Before tafs cloud's list there's no row to draw yet; it's drawn with these when it comes.
        if (shown is not null) Show(shown);
    }

    /// <summary>
    /// The page that stands open takes what was just read, wherever that came from: the list, the connections, the Chromes, a sign-in done
    /// elsewhere. One with something under way isn't touched: it reads again by itself when that's done. An app that the list doesn't have
    /// now, as while somebody searches for another, keeps its page as it stands.
    /// </summary>
    void Follow()
    {
        if (chosen is not { } key) return;
        if (IsBrowser(key))
        {
            if (Page.Content is not BrowserPage browser) return;
            if (BrowserOf(key) is { } now) browser.Take(now);
            // Unpaired meanwhile, there's no page of it any more.
            else if (browser.Idle) Close();
            return;
        }
        if (shown?.Apps.FirstOrDefault(a => a.Key == key) is not { } app) return;
        var calls = opening?.Connections;
        var has = calls is not null && AppPage.Has(app, grants);
        switch (Page.Content)
        {
            case AppConnectionsPage page when has: page.Take(OpeningOf(app, calls!)); break;
            // Its last connection went elsewhere: the way to connect it, as its row says.
            case AppConnectionsPage { Idle: true }: Open(app, picked); break;
            // It has its first connection by now: its own page. Opened from there, for one more taf, it stays.
            case ConnectScreenPage { Untouched: true, IsFirst: true } when has: Open(app, picked); break;
            case ConnectScreenPage screen: screen.Take(ScreenOf(app, screen.IsFirst)); break;
        }
    }

    /// <summary>The account's connections, as this PC last read them; none until read, or without the read.</summary>
    IReadOnlyList<Tafs.Core.Kiff.PlanqueGrant> grants = [];
    bool grantsRead;

    void OnRow(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ConnectRowView row) return;
        row.Press();
        // In the list's place, its page takes the keyboard: the row that had it is gone from the screen, and it would fall to the sidebar.
        if (List.Visibility == Visibility.Collapsed) KeptFocus.Into(Page);
    }

    /// <summary>
    /// The app's own page where it has a connection or a request nobody finished, else the way to connect it. It stands beside the list, or,
    /// too narrow for both and opened by the person, in its place.
    /// </summary>
    void Open(ConnectApp app, bool byPerson)
    {
        (chosen, picked) = (app.Key, byPerson);
        Mark();
        if (opening?.Connections is { } calls && AppPage.Has(app, grants))
            Turn(typeof(AppConnectionsPage), OpeningOf(app, calls));
        else Turn(typeof(ConnectScreenPage), ScreenOf(app, first: true));
        Fit();
    }

    AppConnectionsOpening OpeningOf(ConnectApp app, ConnectionsCalls calls) => new(app, shown?.RemovedTafs ?? [], grants, grantsRead, calls, async () =>
    {
        // Ended or signed in again: the connections and the list are read again, as the iPad's disconnect does.
        await ReadAsync(query);
        return (shown?.Apps.FirstOrDefault(a => a.Key == app.Key), grants, shown?.RemovedTafs ?? []);
    }, opening?.SigningAgain, Close, ConnectsAnother(app) ? () => Turn(typeof(ConnectScreenPage), ScreenOf(app, first: false)) : null);

    /// <summary>Whether an app's page offers to connect it for one more taf: on a PC that approves, where a taf can have it and there's a way to.</summary>
    bool ConnectsAnother(ConnectApp app) => opening?.Connecting is { } c && ConnectWays.Of(app).Count > 0 && ConnectAppsScreen.ConnectableTafs(c.Tafs, app).Count > 0;

    /// <summary>The way to connect an app: its taf first, then the sign-in or the key (<see cref="ConnectScreenPage"/>).</summary>
    ConnectScreenOpening ScreenOf(ConnectApp app, bool first) => new(app, first,
        opening?.Connecting is { } c ? ConnectAppsScreen.ConnectableTafs(c.Tafs, app) : [], ApprovesHere: opening?.SigningAgain is not null,
        GivesKeys: opening?.Connecting?.GiveKey is not null, (way, taf) => StartAsync(app, way, taf),
        () => AskCoachAnew?.Invoke(ConnectAppsScreen.AskCoachFirstMessage(App.Words, app)), Close);

    /// <summary>
    /// tafs cloud starts the connection by this way for this taf, then its approval or its key's sheet. Connected, the list is read again and the
    /// app's page opens; else why it isn't, none when the person closed it.
    /// </summary>
    async Task<string?> StartAsync(ConnectApp app, ConnectWay way, string taf)
    {
        if (opening?.Connecting is not { } connecting) return null;
        // A key that acts as its person at the vendor: their login there first.
        string? login = null;
        if (way.Login && (login = await LoginDialog.AskAsync(XamlRoot, ActualTheme, app.DisplayName)) is null) return null;
        var (started, why) = await connecting.Start(app with { Entry = way.Entry }, taf, login);
        if (started is not { } start) return why;
        // A key-based app: its own sheet, in tafs cloud's words, with Paste.
        var connected = start.NeedsKey
            ? connecting.GiveKey is not null && await KeyDialog.ShowAsync(XamlRoot, ActualTheme, app, start.Grant, connecting)
            : await ConnectDialog.ShowAsync(XamlRoot, ActualTheme, app, start.Grant, connecting);
        if (!connected) return null;
        await ReadAsync(query);
        if (chosen == app.Key && shown?.Apps.FirstOrDefault(a => a.Key == app.Key) is { } now) Open(now, byPerson: true);
        return null;
    }

    /// <summary>One page at a time beside the list: where it goes back to is the list, so none is kept.</summary>
    void Turn(Type page, object with)
    {
        // The page that's left had the keyboard: the one that comes in its place has it.
        if (KeptFocus.In(Page) is not null) KeptFocus.Into(Page);
        Page.Navigate(page, with);
        Page.BackStack.Clear();
        Pick.Visibility = Visibility.Collapsed;
    }

    /// <summary>Back to the list, with nothing chosen.</summary>
    void Close()
    {
        // Back to where its person was: the row of the page that's left.
        var row = new[] { YourBrowsers, Yours, Discover }.SelectMany(l => l.ItemsSource as IEnumerable<ConnectRowView> ?? []).FirstOrDefault(r => r.Key == chosen)?.Id;
        var inPlace = List.Visibility == Visibility.Collapsed;
        (chosen, picked) = (null, false);
        Page.Content = null;
        Page.BackStack.Clear();
        Pick.Visibility = Visibility.Visible;
        Mark();
        Fit();
        if (inPlace) KeptFocus.Into(List, row);
    }

    /// <summary>The chosen app's row is marked while its page stands beside the list.</summary>
    void Mark()
    {
        foreach (var row in new[] { YourBrowsers, Yours, Discover }.SelectMany(l => l.ItemsSource as IEnumerable<ConnectRowView> ?? [])) row.Choose(row.Key == chosen);
    }

    void OnSized(object sender, SizeChangedEventArgs e)
    {
        OpenFirst();
        Fit();
    }

    /// <summary>The list and the page beside each other where both fit; else the list, or the page that the person opened, with its Back.</summary>
    void Fit()
    {
        if (ActualWidth <= 0) return;
        var beside = ConnectLayout.ListBeside(ActualWidth);
        var page = beside is null && chosen is not null && picked;
        ListColumn.Width = beside is { } wide ? new GridLength(wide) : new GridLength(page ? 0 : 1, GridUnitType.Star);
        SideColumn.Width = new GridLength(beside is not null || page ? 1 : 0, GridUnitType.Star);
        List.Visibility = Seen(!page);
        Side.Visibility = Seen(beside is not null || page);
        (Page.Content as IBesideAList)?.Alone(page);
    }

    void ShowTabs()
    {
        var w = App.Words;
        HeadingLine.Text = ConnectLayout.Line(w, tab);
        Tabs.Children.Clear();
        Tabs.ColumnDefinitions.Clear();
        foreach (var t in Enum.GetValues<ConnectTab>())
        {
            Tabs.ColumnDefinitions.Add(new ColumnDefinition());
            var segment = new ChoiceButton { Content = ConnectLayout.Title(w, t), Chosen = t == tab, HorizontalAlignment = HorizontalAlignment.Stretch, Style = (Style)Application.Current.Resources[t == tab ? "TafsSegmentChosen" : "TafsSegment"] };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(segment, "connect.tab." + t.ToString().ToLowerInvariant());
            segment.Click += (_, _) =>
            {
                if (tab == t) return;
                tab = t;
                ShowTabs();
                OpenFirst();
                Mark();
            };
            Grid.SetColumn(segment, Tabs.Children.Count);
            Tabs.Children.Add(segment);
        }
        Apps.Visibility = Seen(ConnectLayout.HasApps(tab));
        // Theirs, in the browsers' own tab; beside the apps, under All, what they are.
        BrowsersTitle.Text = Tafs.Core.Home.Sidebar.Eyebrow(w, tab == ConnectTab.All ? "connect.v2.browsers" : "connect.apps.yours");
        ShowBrowsers();
    }

    /// <summary>Connect an app: the apps, with the search ready to type in.</summary>
    void OnAddApp(object sender, RoutedEventArgs e)
    {
        if (tab == ConnectTab.Browsers) tab = ConnectTab.Apps;
        ShowTabs();
        if (picked && ConnectLayout.ListBeside(ActualWidth) is null) Close();
        Search.Focus(FocusState.Programmatic);
    }

    void OnAddChrome(object sender, RoutedEventArgs e) => PairChrome();

    /// <summary>Account › Chrome over this page, where one is paired or unpaired: the Chromes are read again once it's closed.</summary>
    void PairChrome()
    {
        if (opening?.PairChrome is { } pair) _ = Paired(pair);
        async Task Paired(Func<Task> window)
        {
            await window();
            await ReadChromesAsync();
        }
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
        shown = list;
        var (yours, discover) = list is null ? ([], []) : ConnectAppsScreen.Split(list.Apps);
        Yours.ItemsSource = Rows(yours);
        Discover.ItemsSource = Rows(discover);
        YoursPart.Visibility = Seen(yours.Count > 0);
        DiscoverPanel.Visibility = Seen(discover.Count > 0);
        NoneFound.Visibility = Seen(list is { Apps.Count: 0 } && !string.IsNullOrWhiteSpace(query));
        AskCoach.Visibility = Seen(list?.ByKey == true);
        More.Visibility = Seen(list?.NextCursor is not null);
        ShowBrowsers();
        Follow();
        OpenFirst();
        Mark();
    }

    /// <summary>
    /// With room for a page beside the list, one of the tab's own is open: the one that was chosen where the tab has it, else the first of
    /// theirs, which are those that need their person. In a narrow window nothing opens by itself.
    /// </summary>
    void OpenFirst()
    {
        if (ConnectLayout.ListBeside(ActualWidth) is null || shown is null) return;
        var browser = chosen is { } open && IsBrowser(open);
        if (chosen is not null && (browser ? ConnectLayout.HasBrowsers(tab) : ConnectLayout.HasApps(tab))) return;
        if (ConnectLayout.HasApps(tab) && grantsRead && ConnectAppsScreen.Split(shown.Apps).Yours is { Count: > 0 } yours) Open(yours[0], byPerson: false);
        else if (ConnectLayout.HasBrowsers(tab) && YourBrowsers.ItemsSource is List<ConnectRowView> { Count: > 0 } theirs) OpenBrowser(theirs[0].Key, byPerson: false);
        else if (chosen is not null) Close();
    }

    /// <summary>The cloud browser's page, by the list's key for it.</summary>
    const string Cloud = "browser:cloud";

    static string KeyOf(PairedChrome chrome) => "browser:chrome:" + chrome.Id;

    static bool IsBrowser(string key) => key.StartsWith("browser:", StringComparison.Ordinal);

    /// <summary>A browser's page, beside the list or in its place, as an app's.</summary>
    void OpenBrowser(string key, bool byPerson = true)
    {
        if (BrowserOf(key) is not { } browser)
        {
            Close();
            return;
        }
        (chosen, picked) = (key, byPerson);
        Mark();
        Turn(typeof(BrowserPage), browser);
        Fit();
    }

    /// <summary>What a browser's page draws, as it was last read; none for a Chrome that isn't paired any more.</summary>
    BrowserOpening? BrowserOf(string key)
    {
        var chrome = chromes?.FirstOrDefault(c => KeyOf(c) == key);
        if (chrome is null && key != Cloud) return null;
        return new BrowserOpening(chrome, chrome is null ? shown?.Ways.FirstOrDefault(way => way.Way == "cloud") : null,
            chrome is null && shown is { } list ? BrowserPages.Sites(list) : [], SignsIn: shown?.CloudSignIn is not null, grants, opening?.Connections,
            opening?.Chromes?.Remove, chromes is null || opening?.PairChrome is null ? null : PairChrome, opening?.SignIn, opening?.Watch,
            Again: async () =>
            {
                await ReadAgainAsync();
                var now = BrowserOf(key);
                if (now is null && chosen == key) Close();
                return now;
            }, Close);
    }

    /// <summary>Reads it all again as it's searched now, after what may have changed it: the live sign-in view closed, a connection ended, a Chrome unpaired.</summary>
    internal Task ReadAgainAsync() => Task.WhenAll(ReadAsync(query), ReadChromesAsync());

    void IReadsAgain.InternetBack()
    {
        if (Problem.Visibility == Visibility.Visible) _ = ReadAgainAsync();
    }

    /// <summary>
    /// Where tafs browse: each paired Chrome and, once a taf opens a site in it, the cloud browser, each a row; and under Add what they don't have
    /// yet: the cloud browser, which Coach sets a taf up in, and a first Chrome where Chromes are offered.
    /// </summary>
    void ShowBrowsers()
    {
        var w = App.Words;
        var sites = shown is { } list ? BrowserPages.Sites(list) : [];
        var cloud = shown?.Ways.FirstOrDefault(way => way.Way == "cloud");
        var rows = new List<ConnectRowView>();
        void Row(string key, string name, AppLine line) => rows.Add(new ConnectRowView
        {
            Key = key, Press = () => OpenBrowser(key), Divider = new Thickness(0, rows.Count > 0 ? 1 : 0, 0, 0), Name = App.Drawn(name), Line = App.Drawn(line.Words),
            Initials = Letter(name), LineSoft = Seen(!line.NeedsYou && line.Words.Length > 0), LineNeeds = Seen(line.NeedsYou),
        });
        foreach (var chrome in chromes ?? []) Row(KeyOf(chrome), chrome.Name, new(BrowserPages.ChromeLine(w, chrome), false));
        if (sites.Count > 0) Row(Cloud, cloud?.Title ?? w.Get("connect.v2.cloud_browser"), BrowserPages.CloudLine(w, sites));
        YourBrowsers.ItemsSource = rows;
        YourBrowsersPart.Visibility = Seen(rows.Count > 0);

        AddWays.Children.Clear();
        void Way(string name, string line, Button? button)
        {
            var lines = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { Text(name, 16, "TafsInk", semibold: true), Text(line, 13, "TafsSoft") } };
            AddWays.Children.Add(new Border
            {
                Child = AppConnectionsPage.Beside(lines, button is null ? [] : [button], from: 240), Padding = new Thickness(14, 12, 14, 12),
                BorderBrush = Look("TafsLine"), BorderThickness = new Thickness(0, AddWays.Children.Count > 0 ? 1 : 0, 0, 0),
            });
        }
        Button Press(string word, string id, Action press)
        {
            var b = PhonePanel.Sized(new Button { Content = word, Style = (Style)Application.Current.Resources["TafsOutlineButton"] });
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(b, id);
            b.Click += (_, _) => press();
            return b;
        }
        // The cloud browser where nobody uses it yet; not offered on this account, tafs cloud's reason, and no button that does nothing.
        if (shown is { } all && BrowserPages.AddsCloud(all))
            Way(cloud!.Title, w.Get("connect.v2.cloud_browser_body"), Press(w.Get("connect.v2.use_it"), "connect.browser.use-cloud", () => AskCoachChosen?.Invoke()));
        else if (cloud?.NotOffered is { } reason) Way(cloud.Title, reason, null);
        if (chromes is { Count: 0 } && opening?.PairChrome is not null) Way(w.Get("chrome.title"), w.Get("chrome.none"), Press(w.Get("chrome.pair"), "connect.browser.pair-chrome", PairChrome));
        AddPart.Visibility = Seen(AddWays.Children.Count > 0);
        AddChrome.Visibility = Seen(chromes is not null && opening?.PairChrome is not null);
        Browsers.Visibility = Seen(ConnectLayout.HasBrowsers(tab) && (rows.Count > 0 || AddWays.Children.Count > 0));
        // Drawn anew, the rows take the mark of the page that's open again.
        Mark();
    }

    /// <summary>A tile's letter, for one with no logo: the name's first.</summary>
    static string Letter(string name) => System.Globalization.StringInfo.GetNextTextElement(name.Trim()).ToUpperInvariant();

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

    List<ConnectRowView> Rows(IReadOnlyList<ConnectApp> apps) => apps.Select((app, i) =>
    {
        var line = AppPage.RowLine(App.Words, app);
        return new ConnectRowView
        {
            Key = app.Key, Press = () => Open(app, byPerson: true), Divider = new Thickness(0, i > 0 ? 1 : 0, 0, 0), Name = App.Drawn(app.DisplayName), Line = App.Drawn(line.Words),
            Initials = Letter(app.DisplayName), LineSoft = Seen(!line.NeedsYou && line.Words.Length > 0), LineNeeds = Seen(line.NeedsYou),
            Logo = ConnectAppsScreen.LogoUrl(app.Logo) is { } logo ? new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(logo) : null,
        };
    }).ToList();

    void OnAskCoach(object sender, RoutedEventArgs e) => AskCoachChosen?.Invoke();
}
