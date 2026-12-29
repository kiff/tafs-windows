using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Tafs.Core.Connections;
using Tafs.Core.Kiff;

namespace Tafs.App;

/// <summary>A page that stands beside its list, or, in a narrow window, in its place, and then has a Back.</summary>
interface IBesideAList
{
    void Alone(bool alone);
}

/// <summary>What an app's connections open with: the app, tafs cloud's removed tafs, this PC's read of the grants, and how to read again.</summary>
public sealed record AppConnectionsOpening(ConnectApp App, IReadOnlyList<RemovedTaf> Removed, IReadOnlyList<PlanqueGrant> Grants, bool Reads,
    ConnectionsCalls Calls, Func<Task<(ConnectApp? App, IReadOnlyList<PlanqueGrant> Grants, IReadOnlyList<RemovedTaf> Removed)>> ReadAgain,
    ConnectAppsConnecting? Connecting, Action Back, Action? ConnectAnother = null);

/// <summary>
/// An app's own page (kiff/tafs' Connect apps as drawn): who needs their person under its name; each taf over its own connections, those
/// signed out first, each with its own Sign in again and with Remove access always; what nobody finished; the connections of removed tafs
/// and of any this PC can't name; how they connect, once; and Connect for another taf. What stands is <see cref="AppPage.Rows"/>'s, and
/// what a row offers <see cref="AppPage.Acts"/>'s.
/// </summary>
public sealed partial class AppConnectionsPage : Page, IBesideAList
{
    AppConnectionsOpening? opening;
    IReadOnlyList<PlanqueGrant> grants = [];
    IReadOnlyList<RemovedTaf> removed = [];
    /// <summary>The connection being ended, or Clear (its ids joined), one at a time; why the last one wasn't, or how Clear went.</summary>
    string? busy;
    string? note;
    bool noteIsError;
    /// <summary>The app as it was last read: an ending or a sign-in reads it again.</summary>
    ConnectApp app = new("");

    public AppConnectionsPage()
    {
        InitializeComponent();
        ActualThemeChanged += (_, _) => Show();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        opening = e.Parameter as AppConnectionsOpening;
        if (opening is null) return;
        (app, grants, removed) = (opening.App, opening.Grants, opening.Removed);
        BackButton.Content = "‹ " + App.Words.Get("common.back");
        Show();
    }

    /// <summary>Nothing is under way here.</summary>
    internal bool Idle => busy is null;

    /// <summary>What was read since it opened: drawn, unless something is under way here, which reads again when it's done.</summary>
    internal void Take(AppConnectionsOpening now)
    {
        if (busy is not null) return;
        (opening, app, grants, removed) = (now, now.App, now.Grants, now.Removed);
        KeptFocus.Around(Scroller, Body, Show);
    }

    void OnBack(object sender, RoutedEventArgs e) => opening?.Back();

    /// <summary>In the list's place, it leads back to it; beside it, there's nowhere to go back to.</summary>
    public void Alone(bool alone) => BackButton.Visibility = alone ? Visibility.Visible : Visibility.Collapsed;

    void Show()
    {
        if (opening is not { } o) return;
        var w = App.Words;
        Body.Children.Clear();
        Heading.Text = App.Drawn(app.DisplayName);
        var logo = ConnectAppsScreen.LogoUrl(app.Logo);
        if (logo is not null && (Logo.Source as Microsoft.UI.Xaml.Media.Imaging.BitmapImage)?.UriSource != logo) Logo.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(logo);
        Logo.Visibility = logo is null ? Visibility.Collapsed : Visibility.Visible;
        var head = AppPage.Head(w, app);
        (Line.Text, Line.Foreground) = (App.Drawn(head.Words), Look(head.NeedsYou ? "TafsNo" : "TafsSoft"));
        var listed = AppConnections.RemovedListed(removed);
        var rows = AppPage.Rows(app, grants, o.Calls.TafOf, removed.Select(t => t.Agent).ToHashSet());
        // This PC hasn't read the account's connections: it says so, rather than an empty list.
        if (!o.Reads) Body.Children.Add(Words(w.Get("connect.start_connected_tools_first", ("device", w.Get("device.windows"))), 15, "TafsSoft"));
        foreach (var taf in rows.Tafs)
        {
            var name = Words(taf.Name, 17, "TafsInk", semibold: true);
            name.Margin = new Thickness(0, 10, 0, 0);
            AutomationProperties.SetHeadingLevel(name, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
            Body.Children.Add(name);
            Section("", taf.Connections.Select(c => Row(c, taf.Name)));
        }
        if (rows.Unfinished.Count > 0) Section(Tafs.Core.Home.Sidebar.Eyebrow(w, "connect.v2.not_finished"), rows.Unfinished.Select(UnfinishedRow));
        if (rows.Removed.Count > 0)
        {
            var gone = rows.Removed.Select(g => RemovedRow(g, listed.TryGetValue(g.Id, out var r) ? r.UsedBy.Select(u => u.Name).ToList() : null)).ToList();
            // Only one tafs cloud lists with nobody using it is cleared; not listed means no Clear.
            var clearable = rows.Removed.Where(g => listed.TryGetValue(g.Id, out var r) && r.UsedBy.Count == 0).Select(g => g.Id).ToList();
            if (o.Calls.Manages && clearable.Count > 0)
                gone.Add(Pressed(busy == "clear" ? w.Get("connect.apps.clearing") : w.Get("connect.clear_removed.button"), "TafsOutlineNo", "connect.clear-removed",
                    app.DisplayName, () => ClearAsync(clearable)));
            Section(Tafs.Core.Home.Sidebar.Eyebrow(w, "connect.from_removed"), gone);
        }
        if (rows.Others.Count > 0)
            Section(Tafs.Core.Home.Sidebar.Eyebrow(w, "connect.other_connections"), rows.Others.Select(g => Row(AppPage.ReadHere(app, g, ""), null)));
        // How they connect, once for them all; and the app for one more taf.
        foreach (var way in AppPage.Ways(w, app))
        {
            var said = Words(way, 13, "TafsSoft");
            AutomationProperties.SetAutomationId(said, "connect.way-kept");
            Body.Children.Add(said);
        }
        if (o.ConnectAnother is { } another)
            Body.Children.Add(Pressed("+ " + w.Get("connect.v2.connect_for_another", ("app", app.DisplayName)), "TafsOutlineButton", "connect.another", null, () => { another(); return Task.CompletedTask; }));
        if (note is { } n) Body.Children.Add(Words(n, 13, noteIsError ? "TafsNo" : "TafsInk"));
    }

    /// <summary>A button of this page: as wide as its words, off while something is under way, named with what it's for.</summary>
    Button Pressed(string word, string style, string id, string? of, Func<Task> press)
    {
        var b = PhonePanel.Sized(new Button { Content = word, IsEnabled = busy is null, Style = (Style)Application.Current.Resources[style] });
        AutomationProperties.SetAutomationId(b, id);
        if (of is not null) AutomationProperties.SetName(b, $"{word}: {of}");
        b.Click += (_, _) => _ = press();
        return b;
    }

    void Section(string title, IEnumerable<UIElement> rows)
    {
        if (title.Length > 0) Body.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.Resources["TafsEyebrow"], Margin = new Thickness(0, 8, 0, 0) });
        var panel = new StackPanel { Spacing = 0 };
        var first = true;
        foreach (var row in rows)
        {
            panel.Children.Add(new Border
            {
                Child = row, Padding = new Thickness(16, 12, 16, 12), BorderBrush = Look("TafsLine"),
                BorderThickness = new Thickness(0, first ? 0 : 1, 0, 0),
            });
            first = false;
        }
        Body.Children.Add(new Border { Child = panel, CornerRadius = new CornerRadius(18), Background = Look("TafsPanel"), BorderBrush = Look("TafsLine"), BorderThickness = new Thickness(1) });
    }

    /// <summary>
    /// A connection: its account, where it stands with the day it was made, and what this PC knows besides (the other tafs whose Card draws
    /// on it, the Chrome it runs in, the files it reaches, a taf that doesn't need it). Beside them what it offers (<see cref="AppPage.Acts"/>).
    /// </summary>
    UIElement Row(AppConnection c, string? taf)
    {
        var w = App.Words;
        var o = opening!;
        var held = grants.FirstOrDefault(g => g.Id == c.Grant);
        var acts = AppPage.Acts(c, held, o.Calls.Manages, o.Connecting is not null);
        var account = c.Account ?? held?.Title ?? app.DisplayName;
        var lines = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(Words(account, 16, "TafsInk", semibold: true));
        var standing = c.Standing ?? (c.NeedsYou ? w.Get("connect.v2.signed_out") : null);
        var since = c.NeedsYou ? null : AppPage.Since(w, c);
        if (standing is not null || since is not null)
        {
            // Where it stands in its colour, then since when in the soft one, on one line.
            var said = Words(standing ?? since!, 13, standing is null ? "TafsSoft" : c.NeedsYou ? "TafsNo" : c.Works ? "TafsOk" : "TafsSoft");
            if (standing is not null && since is not null)
                said.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = App.Drawn(" · " + since), Foreground = Look("TafsSoft") });
            AutomationProperties.SetAutomationId(said, "connect.standing." + c.Grant);
            lines.Children.Add(said);
        }
        if (held is not null)
        {
            // The other tafs whose Card draws on its tools: removing it stops them too.
            if (AppConnections.AlsoOn(w, o.Calls.AlsoStops?.Invoke(held) ?? []) is { } also) lines.Children.Add(Words(also, 13, "TafsSoft"));
            if (AppConnections.HeldIn(w, held) is { } chrome) lines.Children.Add(Words(chrome, 13, "TafsSoft"));
            AddPicked(lines, held);
        }
        // Made under a taf that doesn't need the app (tafs cloud's misplaced): said, so it can be removed.
        if (app.Misplaced.FirstOrDefault(m => m.Grant == c.Grant) is { } wrong)
        {
            var said = Words(w.Get("connect.misplaced", ("taf", wrong.Name), ("app", app.DisplayName)), 13, "TafsAmberText");
            AutomationProperties.SetAutomationId(said, "connect.misplaced." + c.Grant);
            lines.Children.Add(said);
        }
        // On a PC that can't approve: where it's done, in the row, and no button that does nothing.
        if (acts.SignIn == RowSignIn.OnThePhone)
        {
            var elsewhere = Words(w.Get("approval.device_can_not_approve_phone"), 13, "TafsSoft");
            AutomationProperties.SetAutomationId(elsewhere, "connect-again-elsewhere");
            lines.Children.Add(elsewhere);
        }
        var buttons = new List<Button>();
        if (held is not null && acts.SignIn is RowSignIn.AtVendor or RowSignIn.ByKey)
            buttons.Add(Pressed(w.Get(acts.SignIn == RowSignIn.ByKey ? "connect.replace_key" : "connect.sign_in_again"), "TafsInkButton", "connect.fix." + c.Grant, account,
                () => FixAsync(held!, acts.SignIn == RowSignIn.ByKey)));
        if (held is not null && acts.ReplaceKey)
            buttons.Add(Pressed(w.Get("connect.replace_key"), "TafsOutlineButton", "connect.fix." + c.Grant, account, () => FixAsync(held, key: true)));
        if (held is not null && acts.Ends)
            buttons.Add(Pressed(busy == c.Grant ? w.Get("connect.disconnecting") : w.Get("connect.disconnect_button"), "TafsOutlineNo", "connect.disconnect." + c.Grant, account,
                () => EndAsync(held, taf, acts.Ending)));
        return Beside(lines, buttons);
    }

    /// <summary>What nobody finished: the taf it was for and where it stands, with Go on and Remove, for whoever manages the Card.</summary>
    UIElement UnfinishedRow(UnfinishedRequest u)
    {
        var w = App.Words;
        var o = opening!;
        var held = grants.FirstOrDefault(g => g.Id == u.Grant);
        var lines = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(Words(w.Get("connect.v2.unfinished_for", ("taf", u.Taf)), 16, "TafsInk", semibold: true));
        if (u.Words is { } said) lines.Children.Add(Words(said, 13, "TafsSoft"));
        var buttons = new List<Button>();
        if (held is not null && o.Calls.Manages)
        {
            if (o.Connecting is not null) buttons.Add(Pressed(w.Get("connect.v2.go_on"), "TafsOutlineButton", "connect.go-on." + u.Grant, u.Taf, () => GoOnAsync(held)));
            buttons.Add(Pressed(busy == u.Grant ? w.Get("connect.disconnecting") : w.Get("connect.v2.remove"), "TafsOutlineNo", "connect.disconnect." + u.Grant, u.Taf, () => EndAsync(held, u.Taf)));
        }
        return Beside(lines, buttons);
    }

    /// <summary>A row's words with its buttons at its end, and under them in a narrow window (<see cref="PhonePanel.Row"/>).</summary>
    internal static UIElement Beside(StackPanel lines, List<Button> buttons, double from = AppPage.ButtonsBesideFrom)
    {
        if (buttons.Count == 0) return lines;
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        row.Children.Add(lines);
        var pair = PhonePanel.Row(null, buttons);
        row.Children.Add(pair);
        void Place(double width)
        {
            var wide = width >= from;
            Grid.SetColumnSpan(lines, wide ? 1 : 2);
            (int column, int line, int span) = wide ? (1, 0, 1) : (0, 1, 2);
            Grid.SetColumn(pair, column);
            Grid.SetRow(pair, line);
            Grid.SetColumnSpan(pair, span);
            row.RowSpacing = wide ? 0 : 10;
        }
        Place(from);
        row.SizeChanged += (_, e) => Place(e.NewSize.Width);
        return row;
    }

    /// <summary>A removed taf's connection: what it is, the removed taf by the name planque keeps, its status, and who keeps it.</summary>
    UIElement RemovedRow(PlanqueGrant g, IReadOnlyList<string>? usedBy)
    {
        var lines = new StackPanel { Spacing = 2, MinHeight = 44 };
        lines.Children.Add(Words(g.Title ?? app.DisplayName, 16, "TafsInk", semibold: true));
        if (g.AgentName is { } name && name.Trim().Length > 0) lines.Children.Add(Words(name, 13, "TafsSoft"));
        if (g.StatusWords is { Length: > 0 } status) lines.Children.Add(Words(status, 13, "TafsDim"));
        if (usedBy is not null && AppConnections.KeptBy(App.Words, usedBy) is { } kept) lines.Children.Add(Words(kept, 13, "TafsSoft"));
        return lines;
    }

    /// <summary>
    /// Remove access, or Cancel for a sign-in that waits: asked first, naming the one taf it ends; then Windows Hello in the
    /// same words, then planque, signed by this device. Then the connections and Connect apps are read again.
    /// </summary>
    async Task EndAsync(PlanqueGrant g, string? taf, GrantAction? action = null)
    {
        if (opening is not { } o || busy is not null) return;
        if (await EndConnection.AskAsync(XamlRoot, ActualTheme, o.Calls, g, taf, action) is not { } title) return;
        (busy, note) = (g.Id, null);
        Show();
        var (left, why, stopped) = await o.Calls.End([g.Id], title);
        if (stopped) return;
        await AfterAsync(left == 0 ? null : why, isError: true);
    }

    /// <summary>
    /// Sign in again: the connecting sheet over this connection, showing what's approved (its words and KIFF's for its profile)
    /// before Windows Hello, so nothing planque added since is approved unseen; then the same approval as connecting (a
    /// connected one signed in again in place; planque's <c>connect-fresh</c> where it asks for a new sign-in) and the vendor's
    /// page. Replace the key: the key sheet over this connection. Connected, the connections and the list are read again;
    /// otherwise the sheet said why.
    /// </summary>
    async Task FixAsync(PlanqueGrant g, bool key) => await SignInAsync(g, key, again: true);

    /// <summary>Go on with a request that nobody finished: the same sheet as connecting, with what's asked shown first; by a key, the key sheet.</summary>
    async Task GoOnAsync(PlanqueGrant g) => await SignInAsync(g, g.TakesKey, again: false);

    /// <summary>
    /// For an app that reaches only the files the owner picks, as the iPhone's row: the files it reaches, by title on one line,
    /// and, for whoever manages Cards on a connected one, Choose which files it reaches.
    /// </summary>
    void AddPicked(StackPanel lines, PlanqueGrant g)
    {
        if (!g.PicksFiles) return;
        var w = App.Words;
        var reaches = Words(w.Get("connect.picked.reaches", ("files", PlanqueGrant.ShownTitles(g.Picked!))), 13, "TafsSoft");
        AutomationProperties.SetAutomationId(reaches, "connect.picked." + g.Id);
        lines.Children.Add(reaches);
        if (!opening!.Calls.Manages || !g.Connected || opening.Connecting?.ChangePicked is null) return;
        var word = w.Get(busy == g.Id ? "connect.picked.changing" : "connect.picked.change");
        var change = new Button
        {
            Content = word, IsEnabled = busy is null, Padding = new Thickness(0, 2, 0, 2), Margin = new Thickness(0, 2, 0, 0),
            Style = (Style)Application.Current.Resources["TafsQuietButton"], FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        };
        AutomationProperties.SetAutomationId(change, "connect.picked.change." + g.Id);
        AutomationProperties.SetName(change, $"{w.Get("connect.picked.change")}: {g.Title ?? app.DisplayName}");
        change.Click += (_, _) => _ = ChangePickedAsync(g);
        lines.Children.Add(change);
    }

    /// <summary>
    /// Changes which files a connection reaches (<see cref="ConnectFlow.ChangePickedAsync"/>): planque's picker page opens in the
    /// browser, and the owner says Done here once they've picked (Cancel, nothing changes); then a Windows Hello names the files
    /// picked. Until then the old files stay. Its link carries a one-use key and is never written anywhere.
    /// </summary>
    async Task ChangePickedAsync(PlanqueGrant g)
    {
        if (opening is not { Connecting.ChangePicked: { } changePicked } || busy is not null) return;
        var w = App.Words;
        (busy, note) = (g.Id, null);
        Show();
        var why = await changePicked(g.Id, async link =>
        {
            if (!await Windows.System.Launcher.LaunchUriAsync(link)) return false;
            var picking = new ContentDialog
            {
                XamlRoot = XamlRoot, Title = w.Get("connect.picked.changing"), RequestedTheme = ActualTheme,
                Content = new TextBlock { Text = App.Drawn(w.Get("connect.picked.change")), TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = w.Get("common.done"), CloseButtonText = w.Get("common.cancel"), DefaultButton = ContentDialogButton.Primary,
            };
            return await picking.ShowAsync() == ContentDialogResult.Primary;
        });
        await AfterAsync(why, isError: why is not null);
    }

    async Task SignInAsync(PlanqueGrant g, bool key, bool again)
    {
        if (opening is not { Connecting: { } connecting } || busy is not null) return;
        var connected = key
            ? connecting.GiveKey is not null && await KeyDialog.ShowAsync(XamlRoot, ActualTheme, app, g.Id, connecting)
            : await ConnectDialog.ShowAsync(XamlRoot, ActualTheme, app, g.Id, connecting, again);
        if (connected)
        {
            (busy, note) = (g.Id, null);
            Show();
            await AfterAsync(null, isError: false);
        }
    }

    /// <summary>Clear, as the iPad's: asked first, then one Windows Hello for all of them; one a live Card uses was kept by tafs cloud's word.</summary>
    async Task ClearAsync(IReadOnlyList<string> ids)
    {
        if (opening is not { } o || busy is not null) return;
        var w = App.Words;
        var plan = AppConnections.ClearPlan(ids, grants, AppConnections.RemovedListed(removed));
        if (plan.Ending.Count == 0) return;
        var title = w.Count("connect.clear_removed.title", plan.Ending.Count);
        var ask = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = title, RequestedTheme = ActualTheme,
            Content = new TextBlock { Text = w.Get("connect.clear_removed.body"), TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = w.Get("connect.clear_removed.clear"), CloseButtonText = w.Get("common.cancel"), DefaultButton = ContentDialogButton.Close,
        };
        if (await ask.ShowAsync() != ContentDialogResult.Primary) return;
        (busy, note) = ("clear", null);
        Show();
        var (left, why, stopped) = await o.Calls.End(plan.Ending.Select(g => g.Id).ToList(), title);
        if (stopped) return;
        var keptFor = plan.KeptFor.SelectMany(k => k).Select(k => k.Name).ToList();
        // Not confirmed: nothing was cleared, and it says so.
        var said = left == plan.Ending.Count && why == w.Get("common.not_done_unconfirmed") ? why
            : AppConnections.Cleared(w, plan.Ending.Count - left, plan.KeptFor.Count, keptFor, left);
        await AfterAsync(said, isError: left > 0);
    }

    async Task AfterAsync(string? said, bool isError)
    {
        if (opening is not { } o) return;
        var (readApp, readGrants, readRemoved) = await o.ReadAgain();
        // One that isn't in the list any more keeps its name, with what's read of it now.
        app = readApp ?? app with { Connections = null, Unfinished = [], Needs = null };
        (grants, removed, busy, note, noteIsError) = (readGrants, readRemoved, null, said, isError);
        Show();
    }

    TextBlock Words(string text, double size, string brush, bool semibold = false) => new()
    {
        Text = App.Drawn(text), TextReadingOrder = App.ReadingOrder(text), FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = Look(brush),
        FontWeight = semibold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
    };

    Brush Look(string key) => ChatViews.ThemeBrush(ActualTheme, key);
}
