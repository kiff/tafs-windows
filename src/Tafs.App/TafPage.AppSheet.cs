using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Connections;
using Tafs.Core.Taf;

namespace Tafs.App;

public sealed partial class TafPage
{
    /// <summary>Why the last Sign in again or Remove access from an app's sheet didn't go, by connection.</summary>
    readonly Dictionary<string, string> appSheetWhy = [];

    /// <summary>Why Disconnect on an unused connection didn't go, by connection: tafs cloud's words when it's in use now.</summary>
    readonly Dictionary<string, string> unusedRefused = [];

    /// <summary>Why Sign in again on a browser connection didn't open planque's view, by connection.</summary>
    readonly Dictionary<string, string> siteSignInWhy = [];

    /// <summary>The sites whose Why? is open, by connection and site.</summary>
    readonly HashSet<string> siteWhyOpen = [];

    /// <summary>
    /// A connected app on Setup's ring, opened (the iPad's <c>ConnectedAppSheet</c>), titled with its name:
    /// <list type="bullet">
    /// <item>its status in tafs cloud's words, amber when it's to sign in again, with Sign in again for whoever manages the taf;</item>
    /// <item>What it may do: each action's title, its limits and its step words;</item>
    /// <item>Workflow: its words with no saved workflow, then its steps on this connection;</item>
    /// <item>the last seven days, in tafs cloud's words;</item>
    /// <item>Other connections to the same app, each with its status and Remove access;</item>
    /// <item>for whoever manages the taf, Add actions with Coach and Remove access.</item>
    /// </list>
    /// Remove access asks first in the iPad's words, then planque ends it behind Windows Hello; Setup is read again.
    /// </summary>
    async Task ShowAppSheetAsync(SetupNode node)
    {
        if (opening is not { } o) return;
        var w = App.Words;
        var app = node.App;
        var manages = o.Manages;
        var body = new StackPanel { Spacing = 14 };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = app.Name, CloseButtonText = w.Get("common.done"),
            Content = new ScrollViewer { Content = body, MaxHeight = 520 },
        };

        var status = Words(app.StatusWords, 15, app.Reconnect ? "TafsAmberWords" : "TafsSoftText");
        body.Children.Add(status);
        if (app.Reconnect && manages && o.Connecting is { } connecting)
        {
            var again = new Button { Content = w.Get("connect.sign_in_again"), Style = Look("TafsOutlineButton") };
            AutomationProperties.SetAutomationId(again, "taf.app.signInAgain." + app.Id);
            again.Click += async (_, _) =>
            {
                dialog.Hide();
                var connect = new ConnectApp(app.Id) { Name = app.Name, Title = app.Name };
                if (await ConnectDialog.ShowAsync(XamlRoot, ActualTheme, connect, app.Id, connecting, again: true)) await LoadSetupAsync();
            };
            body.Children.Add(again);
        }
        else if (app.Reconnect && SignsInElsewhere is { } elsewhere) body.Children.Add(elsewhere);
        // Where an owner whose taf fails looks first (the iPad's gap 13): its last failed call, and how to fix the connection,
        // from planque's grant as this PC reads it.
        if (o.ConnectionOf is { } connectionOf && await connectionOf(app.Id) is { Grant: { } grant } found)
        {
            if (opening != o) return;
            if (found.LastFailed is { } failed) body.Children.Add(Words(failed, 13, "TafsNoText"));
            if (!app.Reconnect && manages && (grant.Connected || grant.NeedsReconnect))
            {
                if (grant.SignsInThroughProvider) body.Children.Add(Words(w.Get("connect.through_provider", ("vendor", grant.Vendor)), 13, "TafsSoftText"));
                else if (o.Connecting is { } fixing && (!grant.TakesKey || fixing.GiveKey is not null))
                {
                    var fix = new Button { Content = w.Get(grant.TakesKey ? "connect.replace_key" : "connect.sign_in_again"), Style = Look("TafsOutlineButton") };
                    AutomationProperties.SetAutomationId(fix, "taf.fix." + grant.Id);
                    fix.Click += async (_, _) =>
                    {
                        dialog.Hide();
                        var connect = new ConnectApp(grant.Id) { Name = app.Name, Title = app.Name };
                        var done = grant.TakesKey
                            ? await KeyDialog.ShowAsync(XamlRoot, ActualTheme, connect, grant.Id, fixing)
                            : await ConnectDialog.ShowAsync(XamlRoot, ActualTheme, connect, grant.Id, fixing, again: true);
                        if (done) await LoadSetupAsync();
                    };
                    body.Children.Add(fix);
                }
            }
        }
        // A connection no version uses and nothing waits on: tafs cloud's line, for whoever manages the taf; then why
        // Disconnect didn't go, for anyone.
        if (app.Unused is { } unused && manages)
        {
            var line = Words(unused.Words, 14, "TafsAmberWords");
            AutomationProperties.SetAutomationId(line, "connection-unused-" + app.Id);
            body.Children.Add(line);
        }
        if (unusedRefused.GetValueOrDefault(app.Id) is { } refused) body.Children.Add(Words(refused, 13, "TafsNoText"));
        if (appSheetWhy.GetValueOrDefault(app.Id) is { } why) body.Children.Add(Words(why, 13, "TafsNoText"));

        if (BrowsingSection(app, manages, dialog) is { } browsing) body.Children.Add(browsing);

        // What it may do.
        var may = new StackPanel { Spacing = 10 };
        may.Children.Add(EyebrowText(w.Get("taf.app.what_it_may_do")));
        foreach (var action in app.Actions)
        {
            var title = Words(action.Title, 16, "TafsInkText");
            title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            var one = new StackPanel { Spacing = 5 };
            one.Children.Add(title);
            foreach (var limit in action.Limits) one.Children.Add(Words(limit, 13, "TafsSoftText"));
            if (action.StepWords.Length > 0) one.Children.Add(Words(action.StepWords, 13, "TafsDimText"));
            may.Children.Add(one);
        }
        body.Children.Add(may);

        // Workflow, on this connection.
        var flow = new StackPanel { Spacing = 8 };
        flow.Children.Add(EyebrowText(w.Get("taf.workflow.title")));
        if (app.WorkflowWords is { Length: > 0 } words) flow.Children.Add(Words(words, 14, "TafsDimText"));
        foreach (var step in app.WorkflowSteps)
        {
            var n = step.Number.ToString(System.Globalization.CultureInfo.CurrentCulture);
            flow.Children.Add(Words(step.Words.Length == 0 ? $"{n} · {step.Label}" : $"{n} · {step.Label}\n{step.Words}", 14, "TafsInkText"));
        }
        if (flow.Children.Count > 1) body.Children.Add(flow);

        // The last seven days, in tafs cloud's words: it opens the Activity on this app (tafs cloud's query), as the iPad's,
        // off for an app with no actions. Only a query this page would send (ActivityPages.Plain) makes it a link, so a
        // selection never shows All apps over what is really every app.
        if (app.StatsWords.Length > 0)
        {
            if (app.ActivityQuery is { } query && ActivityPages.Plain(query) && opening?.CloudId is not null)
            {
                var week = new HyperlinkButton { Content = app.StatsWords, Padding = new Thickness(0), IsEnabled = app.Actions.Count > 0 };
                AutomationProperties.SetAutomationId(week, "taf.app.week." + app.Id);
                week.Click += (_, _) => { dialog.Hide(); ShowAppWeek(query); };
                body.Children.Add(week);
            }
            else body.Children.Add(Words(app.StatsWords, 14, "TafsSoftText"));
        }

        // Other sign-ins to the same app on this taf, each with its own Remove access.
        if (node.Others.Count > 0)
        {
            var others = new StackPanel { Spacing = 8 };
            others.Children.Add(EyebrowText(w.Get("connect.other_connections")));
            foreach (var other in node.Others)
            {
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(Words(other.StatusWords, 14, other.Reconnect ? "TafsAmberWords" : "TafsSoftText"));
                if (manages && o.EndConnection is not null)
                {
                    var remove = RemoveButton(w, other, dialog);
                    Grid.SetColumn(remove, 1);
                    row.Children.Add(remove);
                }
                others.Children.Add(row);
            }
            body.Children.Add(others);
        }

        if (manages)
        {
            var acts = new WrapRow();
            if (o.Improve is { } improve)
            {
                var add = new Button { Content = w.Get("taf.app.add_actions"), Style = Look("TafsOutlineButton") };
                add.Click += (_, _) => { dialog.Hide(); improve(); };
                acts.Children.Add(add);
            }
            if (o.EndConnection is not null)
                acts.Children.Add(app.Unused is { } offer && o.DisconnectCheck is not null ? DisconnectUnusedButton(w, app, offer, dialog) : RemoveButton(w, app, dialog));
            if (acts.Children.Count > 0) body.Children.Add(acts);
        }
        await dialog.ShowAsync();
    }

    /// <summary>
    /// How a browser connection uses websites (the iPad's <c>ConnectionBrowsingSection</c>): its way's title and line, each
    /// site with its sign-in's health, and Sign in again for whoever manages the taf. None when tafs cloud sends none of it.
    /// </summary>
    StackPanel? BrowsingSection(SetupConnection app, bool manages, ContentDialog dialog)
    {
        if (app.WayWords is null && app.Sites.Count == 0 && app.SiteSignIn is null) return null;
        var section = new StackPanel { Spacing = 10 };
        if (app.WayWords is { } way)
        {
            var head = new StackPanel { Spacing = 2 };
            var title = Words(way.Title, 15, "TafsInkText");
            title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            head.Children.Add(title);
            head.Children.Add(Words(way.Line, 13, "TafsSoftText"));
            section.Children.Add(head);
        }
        foreach (var site in app.Sites) section.Children.Add(SiteHealthRow(app, site));
        if (app.SiteSignIn is { } signIn && manages && opening?.SiteSignIn is { } open)
        {
            var again = new StackPanel { Spacing = 4 };
            if (signIn.Words is { } words) again.Children.Add(Words(words, 13, "TafsSoftText"));
            var button = new Button { Content = signIn.Title, Style = Look("TafsOutlineButton") };
            AutomationProperties.SetAutomationId(button, "taf.site.sign-in");
            button.Click += async (_, _) =>
            {
                // One dialog at a time, and the view goes over the window: the sheet closes first.
                dialog.Hide();
                siteSignInWhy.Remove(app.Id);
                if (await open(app.Id, "setup." + app.Id) is { } problem) siteSignInWhy[app.Id] = problem;
            };
            again.Children.Add(button);
            if (siteSignInWhy.GetValueOrDefault(app.Id) is { } why) again.Children.Add(Words(why, 13, "TafsNoText"));
            section.Children.Add(again);
        }
        return section;
    }

    /// <summary>
    /// One site of a browser connection (the iPad's <c>SiteHealthRow</c>): its initials and name, its sign-in's health line in
    /// its tone, and Why? when tafs cloud says why.
    /// </summary>
    FrameworkElement SiteHealthRow(SetupConnection app, SetupSite site)
    {
        var key = app.Id + "|" + site.Site;
        var row = new StackPanel { Spacing = 4 };
        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var initials = new Border
        {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(7), VerticalAlignment = VerticalAlignment.Center,
            Background = ChatViews.Themed("TafsSoftWash"),
            Child = new TextBlock
            {
                Text = site.Initials, FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Foreground = ChatViews.Themed("TafsSoft"),
            },
        };
        AutomationProperties.SetAccessibilityView(initials, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        top.Children.Add(initials);
        var words = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var name = Words(site.Site, 14, "TafsInkText");
        name.FontWeight = Microsoft.UI.Text.FontWeights.Medium;
        words.Children.Add(name);
        if (site.Health is { } health)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            var said = Words(health.Line, 12.5, "TafsSoftText");
            said.Foreground = ChatViews.Themed(health.Tone switch
            {
                SignInTone.Soon => "TafsAmberText",
                SignInTone.Stopped => "TafsNo",
                _ => "TafsSoft",
            });
            line.Children.Add(said);
            if (health.Why is { } why)
            {
                var info = new HyperlinkButton
                {
                    Padding = new Thickness(2, 0, 2, 0), MinWidth = 0, MinHeight = 0, VerticalAlignment = VerticalAlignment.Center,
                    Content = new FontIcon { Glyph = "\uE946", FontSize = 12 },
                    Foreground = ChatViews.Themed("TafsDim"),
                };
                AutomationProperties.SetName(info, why);
                info.Click += (_, _) =>
                {
                    if (!siteWhyOpen.Remove(key)) siteWhyOpen.Add(key);
                    ShowSiteWhy(row, why, siteWhyOpen.Contains(key));
                };
                line.Children.Add(info);
            }
            words.Children.Add(line);
        }
        top.Children.Add(words);
        row.Children.Add(top);
        if (site.Health?.Why is { } open && siteWhyOpen.Contains(key)) ShowSiteWhy(row, open, true);
        AutomationProperties.SetAutomationId(row, "taf.site." + site.Site);
        return row;
    }

    /// <summary>A site's Why? answer under its row, inset past its initials; taken away when it's closed.</summary>
    void ShowSiteWhy(StackPanel row, string why, bool open)
    {
        while (row.Children.Count > 1) row.Children.RemoveAt(row.Children.Count - 1);
        if (!open) return;
        var said = Words(why, 12.5, "TafsDimText");
        said.Margin = new Thickness(38, 0, 0, 0);
        row.Children.Add(said);
    }

    /// <summary>
    /// Disconnect on a connection tafs cloud offers as unused (the iPad's <c>disconnectUnused</c>): its own question in tafs
    /// cloud's words, then tafs cloud checks again that it's still unused. Still unused, planque ends it behind Windows Hello,
    /// as Remove access; in use now, nothing is ended and tafs cloud's words say why. Setup is read again either way.
    /// </summary>
    Button DisconnectUnusedButton(Tafs.Core.Words.WordBook w, SetupConnection connection, UnusedOffer offer, ContentDialog sheet)
    {
        var remove = new Button { Content = offer.Remove, Style = Look("TafsOutlineNo") };
        AutomationProperties.SetAutomationId(remove, "connection-disconnect-" + connection.Id);
        remove.Click += async (_, _) =>
        {
            if (opening is not { EndConnection: { } end, DisconnectCheck: { } check } mine) return;
            sheet.Hide();
            var ask = new ContentDialog
            {
                XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = offer.ConfirmTitle, Content = offer.ConfirmBody,
                PrimaryButtonText = offer.Remove, CloseButtonText = w.Get("common.cancel"), DefaultButton = ContentDialogButton.Close,
            };
            if (await ask.ShowAsync() != ContentDialogResult.Primary || opening != mine) return;
            unusedRefused.Remove(connection.Id);
            string? endWhy = null;
            var (_, refused) = await UnusedConnection.DisconnectAsync(w, () => check(connection.Id), async () =>
            {
                var (left, why, stopped) = await end([connection.Id], offer.ConfirmTitle);
                if (!stopped && left != 0) endWhy = why;
                return !stopped && left == 0;
            }, () => Task.CompletedTask);
            if (opening != mine) return;
            if (refused is not null) unusedRefused[connection.Id] = refused;
            if (endWhy is not null) appSheetWhy[connection.Id] = endWhy;
            else appSheetWhy.Remove(connection.Id);
            await LoadSetupAsync();
        };
        return remove;
    }

    /// <summary>
    /// Remove access to one connection, as the iPad's: "Remove access to Gmail?" and that its actions stop for this taf, then
    /// planque ends it behind Windows Hello (<see cref="TafOpening.EndConnection"/>); ended, Setup is read again.
    /// </summary>
    Button RemoveButton(Tafs.Core.Words.WordBook w, SetupConnection connection, ContentDialog sheet)
    {
        var remove = new Button { Content = w.Get("connect.disconnect_button"), Style = Look("TafsOutlineNo") };
        AutomationProperties.SetAutomationId(remove, "taf.app.remove." + connection.Id);
        remove.Click += async (_, _) =>
        {
            if (opening?.EndConnection is not { } end) return;
            sheet.Hide();
            var question = w.Get("connect.disconnect_app_question", ("app", connection.Name));
            var ask = new ContentDialog
            {
                XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = question, Content = w.Get("connect.disconnect_body"),
                PrimaryButtonText = w.Get("connect.disconnect_button"), CloseButtonText = w.Get("common.cancel"), DefaultButton = ContentDialogButton.Close,
            };
            if (await ask.ShowAsync() != ContentDialogResult.Primary) return;
            var mine = opening;
            var (left, why, stopped) = await end([connection.Id], question);
            if (stopped || opening != mine) return;
            if (left == 0) appSheetWhy.Remove(connection.Id);
            else if (why is not null) appSheetWhy[connection.Id] = why;
            await LoadSetupAsync();
        };
        return remove;
    }
}
