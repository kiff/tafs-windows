using Tafs.Core.Words;

namespace Tafs.Core.Connections;

/// <summary>
/// One way to connect an app, from its route: by a key or a sign-in, by our own registered app or a connection provider's, who keeps
/// it in tafs cloud's words, and whether its key goes with the person's own login at the vendor.
/// </summary>
public sealed record ConnectWay(string Entry, bool Key, bool Own, string? Holder = null, string? Subtitle = null, bool Login = false);

/// <summary>
/// The ways to connect an app, as the iPad's <c>ConnectWays</c>: tafs cloud's chosen route leads, then the others, in its order. A route
/// that isn't set up for anyone yet is left out; an app from a tafs cloud before <c>routes</c> has its own entry as its one way.
/// </summary>
public static class ConnectWays
{
    /// <summary>In tafs cloud's order, the one that leads first; none when there's nothing to offer.</summary>
    public static IReadOnlyList<ConnectWay> Of(ConnectApp app) =>
        app.Routes.Count == 0
            ? app.NeedsSetup ? [] : [new(app.Entry, app.TakesKey, !app.Entry.StartsWith("connector:", StringComparison.Ordinal))]
            : app.Routes.Where(r => r.State != "needs_setup")
                .Select(r => new ConnectWay(r.Entry, r.How == "key", r.Kind == "own", r.Holder, r.Subtitle, r.Login)).ToList();

    /// <summary>How it connects, then who keeps it, as an app's page says it ("Sign-in · Composio holds it").</summary>
    public static string Line(WordBook w, ConnectWay way) =>
        w.Get(way.Key ? "connect.v2.key" : "connect.custom.sign_in") + (way.Holder is { } holder ? " · " + holder : "");

    /// <summary>Another way's name: the app's key, its own server, or a sign-in to it through a connection provider.</summary>
    public static string Title(WordBook w, ConnectWay way, ConnectApp app) =>
        w.Get(way.Key ? "connect.v2.app_key" : way.Own ? "connect.v2.app_server" : "connect.v2.sign_in_to", ("app", app.DisplayName));

    /// <summary>Another way's button: Use a key, else Connect.</summary>
    public static string Button(WordBook w, ConnectWay way) => w.Get(way.Key ? "connect.v2.use_key" : "connect.apps.connect");

    /// <summary>The leading way's button: Sign in to the app, or Use a key.</summary>
    public static string Lead(WordBook w, ConnectWay way, ConnectApp app) =>
        way.Key ? w.Get("connect.v2.use_key") : w.Get("connect.v2.sign_in_to", ("app", app.DisplayName));

    /// <summary>The heading over the leading way.</summary>
    public static string LeadHeading(WordBook w, ConnectWay way) => w.Get(way.Key ? "connect.v2.key" : "connect.how.sign_in");
}

/// <summary>Connect apps' tabs: what the tafs use, where they browse, or both.</summary>
public enum ConnectTab { Apps, Browsers, All }

/// <summary>How Connect apps is laid out: one thing in each tab, and an app's page beside the list where there's room for both.</summary>
public static class ConnectLayout
{
    public static string Title(WordBook w, ConnectTab tab) =>
        w.Get(tab switch { ConnectTab.Browsers => "connect.v2.browsers", ConnectTab.All => "connect.apps.all", _ => "connect.v2.apps" });

    /// <summary>The line under the page's name: what the tab holds.</summary>
    public static string Line(WordBook w, ConnectTab tab) => w.Get(tab == ConnectTab.Browsers ? "connect.v2.browsers_subtitle" : "connect.v2.apps_subtitle");

    public static bool HasApps(ConnectTab tab) => tab != ConnectTab.Browsers;
    public static bool HasBrowsers(ConnectTab tab) => tab != ConnectTab.Apps;

    const double ListLeast = 340, ListMost = 460, PageLeast = 520;

    /// <summary>The list's width with a page beside it, a third of the window's; none where both don't fit, and then one stands in the other's place.</summary>
    public static double? ListBeside(double width) => width < ListLeast + PageLeast ? null : Math.Clamp(width / 3, ListLeast, ListMost);
}
