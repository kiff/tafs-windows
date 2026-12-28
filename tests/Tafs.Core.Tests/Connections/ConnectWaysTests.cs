using Tafs.Core.Connections;
using Tafs.Core.Contracts;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Connections;

/// <summary>The ways to connect an app, from tafs cloud's own sample, and how the page is laid out.</summary>
[Part("connections")]
public class ConnectWaysTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");
    static readonly IReadOnlyList<ConnectApp> Served = ConnectAppsScreen.Read(ContractFile.Answer(SharedFiles.Contract("connect-apps.json")).GetRawText()).Apps;
    static ConnectApp App(string name) => Served.Single(a => a.DisplayName == name);

    static string Say(ConnectApp app) => string.Join(" | ", ConnectWays.Of(app).Select((way, i) => i == 0
        ? $"{ConnectWays.LeadHeading(En, way)}: {ConnectWays.Lead(En, way, app)} ({ConnectWays.Line(En, way)})"
        : $"{ConnectWays.Title(En, way, app)}: {ConnectWays.Button(En, way)} ({ConnectWays.Line(En, way)})"));

    [Theory]
    [InlineData("Gmail", "Sign in: Sign in to Gmail (Sign-in) | Gmail's server: Connect (Sign-in · tafs keeps it encrypted)")]
    [InlineData("GitHub", "Key: Use a key (Key · tafs keeps it encrypted)")]
    [InlineData("Typeform", "Sign in: Sign in to Typeform (Sign-in)")]
    // Set up for nobody yet: no way is offered, and no button that does nothing.
    [InlineData("Example CRM", "")]
    public void Each_way_that_tafs_cloud_sent_says_how_it_connects_and_who_keeps_it(string name, string said) => Assert.Equal(said, Say(App(name)));

    /// <summary>From a tafs cloud with no routes, the app's own entry is its one way.</summary>
    [Fact]
    public void With_no_routes_the_app_has_its_own_way()
    {
        Assert.Equal([new ConnectWay("connector:p:x", false, false)], ConnectWays.Of(new ConnectApp("connector:p:x")));
        Assert.Equal([new ConnectWay("x@1", true, true)], ConnectWays.Of(new ConnectApp("x@1") { Method = "key" }));
        Assert.Empty(ConnectWays.Of(new ConnectApp("x@1") { State = "needs_setup" }));
    }

    /// <summary>A second way that takes a key is the app's key, and the way that leads keeps its place.</summary>
    [Fact]
    public void A_key_beside_a_sign_in_is_an_other_way()
    {
        var app = new ConnectApp("connector:p:x") { Title = "X", Routes = [new("connector:p:x", "managed", "oauth", "available", "X", null, null, null, false),
            new("x@1", "own", "key", "available", "X", null, null, null, true)] };
        Assert.Equal("Sign in: Sign in to X (Sign-in) | X key: Use a key (Key)", Say(app));
        Assert.True(ConnectWays.Of(app)[1].Login);
    }

    [Fact]
    public void Each_tab_holds_one_thing_and_All_holds_both()
    {
        string Tab(ConnectTab t) => $"{ConnectLayout.Title(En, t)}: {ConnectLayout.Line(En, t)} {(ConnectLayout.HasApps(t) ? "apps" : "")}{(ConnectLayout.HasBrowsers(t) ? "browsers" : "")}";
        Assert.Equal("Apps: What your tafs can use. apps", Tab(ConnectTab.Apps));
        Assert.Equal("Browsers: Where your tafs browse. browsers", Tab(ConnectTab.Browsers));
        Assert.Equal("All: What your tafs can use. appsbrowsers", Tab(ConnectTab.All));
    }

    /// <summary>A third of the window for the list, between its least and its most; where a page has no room beside it, one stands for the other.</summary>
    [Theory]
    [InlineData(500, null)]
    [InlineData(859, null)]
    [InlineData(860, 340.0)]
    [InlineData(1200, 400.0)]
    [InlineData(2200, 460.0)]
    public void The_page_stands_beside_the_list_where_both_fit(double width, double? list) => Assert.Equal(list, ConnectLayout.ListBeside(width));
}
