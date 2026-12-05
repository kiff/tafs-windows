using System.Text.Json;
using Tafs.Core.Connections;
using Tafs.Core.Contracts;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;

namespace Tafs.Core.Tests.Connections;

/// <summary>
/// Connect apps, one row per app (tafs' docs/api.md, "One row per app"), as Android's ConnectAppsOneRowTest: tafs cloud merges an
/// app's routes (our own registered app and the managed sign-in) into one row; this PC keeps one row per app across pages,
/// lists a connection made through any route under it, and reads the ways' <c>available</c> and <c>paired</c> as sent.
/// </summary>
[Part("connections")]
public class ConnectAppsOneRowTests
{
    static ConnectAppsList Contract() =>
        ConnectAppsScreen.Read(ContractFile.Answer(SharedFiles.Contract("connect-apps.json")).GetRawText());

    static ConnectApp App(string entry, string? app = null, string state = "available", string routes = "") =>
        ConnectAppsScreen.Read("{\"apps\":[{\"entry\":\"" + entry + "\",\"state\":\"" + state + "\""
            + (app is null ? "" : ",\"app\":\"" + app + "\"") + (routes.Length == 0 ? "" : ",\"routes\":[" + routes + "]") + "}]}").Apps[0];

    static PlanqueGrant G(string id, string entry, string status = "connected") =>
        new(id, status, "", "", new GrantRequest("https://mcp.example.com", "refunds-1", []), []) { Entry = entry };

    static BrowserWay Way(string json) => Assert.Single(BrowserWays.Ways(JsonDocument.Parse("{\"ways\":[" + json + "]}").RootElement));

    [Fact]
    public void The_contracts_rows_are_one_each_with_the_chosen_route_first()
    {
        var apps = Contract().Apps;
        Assert.NotEmpty(apps);
        Assert.Equal(apps.Count, apps.Select(a => a.Key).Distinct().Count());
        foreach (var a in apps)
        {
            Assert.Equal(a.App, a.Key);
            Assert.Equal(a.Entry, a.Route);
            Assert.Equal(a.Entry, a.Routes[0].Entry);
        }
        // Gmail: the managed sign-in chosen (its connection to sign in again), our own registered app beside it.
        var gmail = Assert.Single(apps, a => a.Key == "gmail");
        Assert.Equal(["connector:p:gmail", "gmail@1"], gmail.Entries);
        Assert.Equal(["g-gmail"], gmail.Grants);
        Assert.Equal(["managed", "own"], gmail.Routes.Select(r => r.Kind));
    }

    [Fact]
    public void The_contracts_ways_say_the_cloud_is_offered_and_nothing_of_an_unread_pairing()
    {
        var ways = Contract().Ways;
        var cloud = Assert.Single(ways, w => w.Way == "cloud");
        var chrome = Assert.Single(ways, w => w.Way == "chrome");
        Assert.True(cloud.Available);
        Assert.Null(cloud.NotOffered);
        // The contract's read had no grants proof, so tafs cloud leaves `paired` out: no pairing is offered on a guess.
        Assert.Null(chrome.Paired);
        Assert.False(chrome.UnpairedChrome);
    }

    [Fact]
    public void An_unpaired_Chrome_leads_to_pairing_one_and_nothing_else_does()
    {
        Assert.True(Way("""{"way":"chrome","paired":false,"words":{"title":"Chrome extension","line":"In your Chrome."}}""").UnpairedChrome);
        // Paired, unsaid (a tafs cloud before it), or not a boolean: no pairing.
        Assert.False(Way("""{"way":"chrome","paired":true,"words":{"title":"Chrome extension","line":"In your Chrome."}}""").UnpairedChrome);
        Assert.False(Way("""{"way":"chrome","words":{"title":"Chrome extension","line":"In your Chrome."}}""").UnpairedChrome);
        Assert.False(Way("""{"way":"chrome","paired":"false","words":{"title":"Chrome extension","line":"In your Chrome."}}""").UnpairedChrome);
        // `paired` on the cloud way means nothing.
        Assert.False(Way("""{"way":"cloud","paired":false,"words":{"title":"Cloud browser","line":"Works while your computer is off."}}""").UnpairedChrome);
    }

    [Fact]
    public void A_cloud_not_offered_says_tafs_clouds_reason_and_nothing_else_does()
    {
        const string Words = "\"words\":{\"title\":\"Cloud browser\",\"line\":\"Works while your computer is off.\",\"reason\":\"Not offered on this account yet\"}";
        Assert.Equal("Not offered on this account yet", Way("{\"way\":\"cloud\",\"available\":false," + Words + "}").NotOffered);
        // Offered, or unsaid: nothing in Connect's place.
        Assert.Null(Way("{\"way\":\"cloud\",\"available\":true," + Words + "}").NotOffered);
        Assert.Null(Way("{\"way\":\"cloud\"," + Words + "}").NotOffered);
        // No reason worth drawing: nothing.
        Assert.Null(Way("""{"way":"cloud","available":false,"words":{"title":"Cloud browser","line":"Works while your computer is off.","reason":"  "}}""").NotOffered);
        // Only the cloud way has `available`.
        Assert.Null(Way("{\"way\":\"chrome\",\"available\":false," + Words.Replace("Cloud browser", "Chrome extension") + "}").NotOffered);
    }

    [Fact]
    public void A_later_pages_row_for_an_app_takes_the_earlier_ones_place()
    {
        var shown = new ConnectAppsList([App("notion@1", "notion"), App("gmail@1", "gmail"), App("qonto@2", "qonto")], false, "c1");
        var page = new ConnectAppsList([App("connector:p:gmail", "gmail", state: "connected"), App("connector:p:slack", "slack"), App("connector:p:slack", "slack")], false, null);

        var merged = ConnectAppsScreen.More(shown, page).Apps;

        Assert.Equal(["notion", "gmail", "qonto", "slack"], merged.Select(a => a.Key));
        Assert.Equal("connector:p:gmail", merged[1].Entry);
        Assert.True(merged[1].Connected);
    }

    /// <summary>As the iPhone's: a direct connection the account holds keeps its row when a later page brings the app by its
    /// managed route alone, not connected; a later read that is the person's own takes the place. The row keeps both routes.</summary>
    [Fact]
    public void The_persons_own_row_stays_and_keeps_both_pages_routes()
    {
        var direct = App("stripe", "stripe", state: "connected", routes: """{"entry":"stripe","kind":"own","state":"connected","grant":"g_direct"}""") with { Grant = "g_direct" };
        var managedLater = App("connector:composio:stripe", "stripe", state: "connected",
            routes: """{"entry":"connector:composio:stripe","kind":"managed","state":"connected","grant":"g_managed"}""") with { Grant = "g_managed" };
        var offered = App("connector:composio:stripe", "stripe", routes: """{"entry":"connector:composio:stripe","kind":"managed"}""");

        var taken = Assert.Single(ConnectAppsScreen.Merged([direct], [managedLater]));
        Assert.Equal("connector:composio:stripe", taken.Entry);
        Assert.Equal(["connector:composio:stripe", "stripe"], taken.Routes.Select(r => r.Entry));
        Assert.Equal(["g_managed", "g_direct"], taken.Grants);

        var kept = Assert.Single(ConnectAppsScreen.Merged([direct], [offered]));
        Assert.Equal("stripe", kept.Entry);
        Assert.True(kept.Connected);
        Assert.Equal(["stripe", "connector:composio:stripe"], kept.Routes.Select(r => r.Entry));
        // Its connection through either route is still listed under the one row.
        Assert.Equal(["g1"], AppConnections.Of(kept, [G("g1", "connector:composio:stripe")]).Select(g => g.Id));
    }

    /// <summary>Rows sent without routes (a tafs cloud before them) still merge by entry, each keeping the other's as a route.</summary>
    [Fact]
    public void Rows_without_routes_merge_into_one_with_each_as_a_route()
    {
        var merged = Assert.Single(ConnectAppsScreen.Merged([App("gmail@1", "gmail", state: "connected") with { Grant = "g1" }], [App("connector:p:gmail", "gmail")]));
        Assert.Equal("gmail@1", merged.Entry);
        Assert.Equal([("gmail@1", "g1"), ("connector:p:gmail", (string?)null)], merged.Routes.Select(r => (r.Entry, r.Grant)));
    }

    [Fact]
    public void Rows_from_a_tafs_cloud_before_one_row_are_kept_by_entry()
    {
        var merged = ConnectAppsScreen.Merged([App("connector:p:gmail")], [App("connector:p:gmail"), App("gmail@1")]);
        Assert.Equal(["connector:p:gmail", "gmail@1"], merged.Select(a => a.Entry));
    }

    [Fact]
    public void A_connection_made_through_the_route_not_chosen_is_listed_under_the_row()
    {
        var row = App("connector:p:gmail", "gmail", state: "needs_reconnect", routes:
            """{"entry":"connector:p:gmail","kind":"managed","grant":"g-managed"},{"entry":"gmail@1","kind":"own","grant":"g-own"},{"kind":"own"}""");
        Assert.Equal(2, row.Routes.Count);
        var grants = new[] { G("g-managed", "connector:p:gmail"), G("g-own", "gmail@1"), G("g-old", "gmail@1", "disconnected"), G("g-other", "slack@1") };

        Assert.Equal(["g-managed", "g-own"], AppConnections.Of(row, grants).Select(g => g.Id));
        // By the other route's entry alone: a connection tafs cloud names no grant for.
        Assert.Equal(["g-new"], AppConnections.Of(row, [G("g-new", "gmail@1"), G("g-other", "slack@1")]).Select(g => g.Id));
        // By its grant alone too: planque may name no entry for it.
        Assert.Equal(["g-own"], AppConnections.Of(row, [G("g-own", "")]).Select(g => g.Id));
        Assert.True(AppConnections.Opens(row, [G("g-own", "gmail@1", "listed")]));
    }

    [Fact]
    public void A_route_is_read_leniently_with_its_fields()
    {
        var route = Assert.Single(App("gmail@1", "gmail", routes:
            """{"entry":"gmail@1","kind":"own","how":"key","state":"connected","name":"Gmail","subtitle":"Mail","words":"Set up","grant":"g1","login":true}""").Routes);
        Assert.Equal(new AppRoute("gmail@1", "own", "key", "connected", "Gmail", "Mail", "Set up", "g1", true), route);
        var bare = Assert.Single(App("gmail@1", routes: """{"entry":"gmail@1","login":"yes"}""").Routes);
        Assert.Equal(new AppRoute("gmail@1", "", "oauth", "available", "", null, null, null, false), bare);
    }
}
