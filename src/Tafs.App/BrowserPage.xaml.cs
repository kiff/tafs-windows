using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Tafs.Core.Connections;
using Tafs.Core.Home;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// What a browser's page opens with: a paired Chrome, or with none the cloud browser's way and sites; this PC's connections, and what a press
/// does. <paramref name="Again"/> reads the list and the Chromes again, and says what this page draws now; none for a Chrome that's gone.
/// </summary>
sealed record BrowserOpening(PairedChrome? Chrome, BrowserWay? Cloud, IReadOnlyList<CloudSite> Sites, bool SignsIn, IReadOnlyList<PlanqueGrant> Grants,
    ConnectionsCalls? Calls, Func<PairedChrome, Task<string?>>? Unpair, Action? PairAnother, Func<string, Task<string?>>? SignIn, Action<string>? Watch,
    Func<Task<BrowserOpening?>> Again, Action Back);

/// <summary>
/// A browser's own page in Connect apps, as drawn: a paired Chrome with its tafs, each with Remove access, then Unpair and Pair another; or the
/// cloud browser with each site once, its tafs under it, and a taf's own Sign in again where its sign-in needs its person.
/// </summary>
public sealed partial class BrowserPage : Page, IBesideAList
{
    BrowserOpening? opening;
    /// <summary>What's under way, one at a time; and why the last one didn't go through.</summary>
    string? busy;
    string? problem;

    public BrowserPage()
    {
        InitializeComponent();
        ActualThemeChanged += (_, _) => Show();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        opening = e.Parameter as BrowserOpening;
        BackButton.Content = "‹ " + App.Words.Get("common.back");
        Show();
    }

    /// <summary>Nothing is under way here.</summary>
    internal bool Idle => busy is null;

    /// <summary>What was read since it opened: drawn, unless something is under way here, which reads again when it's done.</summary>
    internal void Take(BrowserOpening now)
    {
        if (busy is not null) return;
        opening = now;
        KeptFocus.Around(Scroller, Body, Show);
    }

    void OnBack(object sender, RoutedEventArgs e) => opening?.Back();

    public void Alone(bool alone) => BackButton.Visibility = alone ? Visibility.Visible : Visibility.Collapsed;

    void Show()
    {
        if (opening is not { } o) return;
        Body.Children.Clear();
        if (o.Chrome is { } chrome) ShowChrome(o, chrome);
        else ShowCloud(o);
        if (problem is { } why)
        {
            var said = Words(why, 14, "TafsNo");
            AutomationProperties.SetLiveSetting(said, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
            AutomationProperties.SetAutomationId(said, "connect.browser.problem");
            Body.Children.Add(said);
        }
    }

    void ShowChrome(BrowserOpening o, PairedChrome chrome)
    {
        var w = App.Words;
        Heading.Text = App.Drawn(chrome.Name);
        Under(BrowserPages.ChromeHead(w, chrome, TimeZoneInfo.Local));
        if (chrome.Connections is { Count: > 0 } uses)
        {
            Head(Sidebar.Eyebrow(w, "connect.v2.its_tafs"));
            Body.Children.Add(Card(uses.Select(use =>
            {
                var lines = Lines(use.Name, use.Sites.Count > 0 ? string.Join(", ", use.Sites) : null, "TafsSoft");
                var held = o.Grants.FirstOrDefault(g => g.Id == use.Grant);
                // Ended only by whoever manages the taf's Card, and only one that this PC read.
                return held is null || o.Calls is not { Manages: true } calls ? (UIElement)lines : AppConnectionsPage.Beside(lines,
                    [Pressed(w.Get(busy == use.Grant ? "connect.disconnecting" : "connect.disconnect_button"), "TafsOutlineNo", "connect.disconnect." + use.Grant, use.Name,
                        () => EndAsync(calls, held, use.Name))]);
            })));
        }
        if (BrowserPages.ChromeSites(w, chrome) is { } where) Body.Children.Add(Words(where, 14, "TafsSoft"));
        List<Button> below = [];
        if (o.PairAnother is { } pair) below.Add(Pressed(w.Get("connect.v2.pair_another_chrome"), "TafsOutlineButton", "connect.chrome.pair-another", null, () => { pair(); return Task.CompletedTask; }));
        if (o.Unpair is { } unpair) below.Add(Pressed(w.Get("connect.v2.unpair_chrome"), "TafsOutlineNo", "connect.chrome.unpair", chrome.Name, () => UnpairAsync(unpair, chrome)));
        if (below.Count > 0) Body.Children.Add(PhonePanel.Row(null, below));
    }

    void ShowCloud(BrowserOpening o)
    {
        var w = App.Words;
        Heading.Text = App.Drawn(o.Cloud?.Title ?? w.Get("connect.v2.cloud_browser"));
        Under(o.Cloud?.Line ?? w.Get("connect.v2.cloud_browser_body"));
        if (o.Sites.Count > 0)
        {
            Head(Sidebar.Eyebrow(w, "connect.v2.sites"));
            Body.Children.Add(Card(o.Sites.Select(site =>
            {
                var said = BrowserPages.SiteLine(w, site);
                var rows = new StackPanel { Spacing = 10 };
                rows.Children.Add(Lines(site.Site, said.Words, said.NeedsYou ? "TafsNo" : "TafsSoft"));
                foreach (var taf in site.Tafs) if (TafRow(o, site, taf) is { } row) rows.Children.Add(row);
                return (UIElement)rows;
            })));
        }
        // Watch the run, once for each taf's browser, whatever sites it opens: nothing else leads to it.
        if (o.Watch is { } watch && BrowserPages.Browsers(o.Sites) is { Count: > 0 } tafs)
        {
            Head(Sidebar.Eyebrow(w, "connect.v2.its_tafs"));
            Body.Children.Add(Card(tafs.Select(taf => AppConnectionsPage.Beside(Lines(taf.Name, null, "TafsSoft"),
                [Pressed(w.Get("watch_run.open"), "TafsOutlineButton", "connect.browser.watch." + taf.Grant, taf.Name, () => { watch(taf.Grant); return Task.CompletedTask; })]))));
        }
        foreach (var fact in o.Cloud?.Facts ?? []) Body.Children.Add(Words(fact, 13, "TafsDim"));
        if (o.Cloud?.NotOffered is { } reason) Body.Children.Add(Words(reason, 14, "TafsSoft"));
    }

    /// <summary>
    /// A taf at a site: its sign-in's health with why, and its own Sign in again where it needs its person. None for one with nothing to say:
    /// the site's line names it.
    /// </summary>
    FrameworkElement? TafRow(BrowserOpening o, CloudSite site, SiteTaf taf)
    {
        if (taf.Health is not { } health) return null;
        var w = App.Words;
        var lines = Lines(taf.Name, health.Line, health.Tone switch { SignInTone.Stopped => "TafsNo", SignInTone.Soon => "TafsAmberText", _ => "TafsSoft" });
        if (health.Why is { } why) lines.Children.Add(Words(why, 12, "TafsDim"));
        return new Border
        {
            Margin = new Thickness(24, 0, 0, 0),
            Child = AppConnectionsPage.Beside(lines, o.SignsIn && health.AsksToSignIn && o.SignIn is { } again
                ? [Pressed(w.Get(busy == taf.Grant + site.Site ? "common.loading" : "connect.sign_in_again"), "TafsOutlineButton", "connect.site.sign-in." + site.Site, taf.Name + ", " + site.Site,
                    () => SignInAsync(again, taf.Grant, site.Site))] : []),
        };
    }

    async Task EndAsync(ConnectionsCalls calls, PlanqueGrant g, string taf)
    {
        if (busy is not null) return;
        var action = AppConnections.KnownActions(g).FirstOrDefault(AppConnections.Removes);
        if (await EndConnection.AskAsync(XamlRoot, ActualTheme, calls, g, taf, action) is not { } title) return;
        await Under(g.Id, async () => (await calls.End([g.Id], title)) is { Left: > 0 } left ? left.Why : null);
    }

    async Task UnpairAsync(Func<PairedChrome, Task<string?>> unpair, PairedChrome chrome)
    {
        if (busy is not null) return;
        var w = App.Words;
        // What it ends is said before it asks: the connections that run in this Chrome.
        var ask = new ContentDialog
        {
            XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = w.Get("chrome.remove_named", ("name", chrome.Name)),
            Content = new TextBlock { Text = PlanqueChromes.UnpairEnds(w, chrome) ?? w.Get("extension.unpair_confirm"), TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = w.Get("chrome.remove"), CloseButtonText = w.Get("common.cancel"), DefaultButton = ContentDialogButton.Close,
        };
        if (await ask.ShowAsync() == ContentDialogResult.Primary) await Under(chrome.Id, () => unpair(chrome));
    }

    /// <summary>planque's live view opens over the app, and what it came to is read when it closes.</summary>
    async Task SignInAsync(Func<string, Task<string?>> signIn, string grant, string site)
    {
        if (busy is not null) return;
        (busy, problem) = (grant + site, null);
        Show();
        problem = await signIn(grant);
        busy = null;
        Show();
    }

    /// <summary>One press at a time: gone through, everything's read again; else why it didn't, here.</summary>
    async Task Under(string id, Func<Task<string?>> act)
    {
        if (opening is not { } o) return;
        (busy, problem) = (id, null);
        Show();
        problem = await act();
        // Under way until what it changed is read: the button that did it isn't live again over what's gone.
        var now = problem is null ? await o.Again() : null;
        busy = null;
        if (now is not null) opening = now;
        KeptFocus.Around(Scroller, Body, Show);
    }

    void Under(string words) => (Line.Text, Line.Visibility) = (App.Drawn(words), words.Length == 0 ? Visibility.Collapsed : Visibility.Visible);

    void Head(string words) => Body.Children.Add(new TextBlock { Text = words, Style = (Style)Application.Current.Resources["TafsEyebrow"], Margin = new Thickness(0, 10, 0, 0) });

    Border Card(IEnumerable<UIElement> rows)
    {
        var all = new StackPanel();
        foreach (var row in rows)
            all.Children.Add(new Border { Child = row, Padding = new Thickness(16, 12, 16, 12), BorderBrush = Look("TafsLine"), BorderThickness = new Thickness(0, all.Children.Count > 0 ? 1 : 0, 0, 0) });
        return new() { Child = all, CornerRadius = new CornerRadius(18), BorderBrush = Look("TafsLine"), BorderThickness = new Thickness(1) };
    }

    StackPanel Lines(string name, string? line, string ink)
    {
        var lines = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        lines.Children.Add(Words(name, 16, "TafsInk", semibold: true));
        if (line is { Length: > 0 }) lines.Children.Add(Words(line, 13, ink));
        return lines;
    }

    Button Pressed(string word, string style, string id, string? of, Func<Task> press)
    {
        var b = PhonePanel.Sized(new Button { Content = word, IsEnabled = busy is null, Style = (Style)Application.Current.Resources[style] });
        AutomationProperties.SetAutomationId(b, id);
        if (of is not null) AutomationProperties.SetName(b, word + ": " + of);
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
