using Tafs.Core.Connections;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Connections;

[Part("connections")]
public class ConnectAppsScreenTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    public static IEnumerable<object[]> Shipped() => WordBook.Shipped(SharedFiles.Strings).Select(l => new object[] { l });

    [Fact]
    public void The_sample_reads_as_the_iPad_s_two_yours_and_four_to_discover()
    {
        var list = ConnectAppsScreen.Sample();
        var (yours, discover) = ConnectAppsScreen.Split(list.Apps);
        Assert.Equal(["Gmail", "Zendesk"], yours.Select(a => a.DisplayName));
        Assert.Equal(["Google Sheets", "Slack", "Pipedrive", "HubSpot"], discover.Select(a => a.DisplayName));
        Assert.True(list.ByKey);
    }

    [Fact]
    public void How_it_connects_is_method_where_sent_else_how()
    {
        var list = ConnectAppsScreen.Read("""
            {"apps":[{"entry":"a","how":"oauth","method":"key"},{"entry":"b","how":"key"},{"entry":"c"}]}
            """);
        Assert.Equal([true, true, false], list.Apps.Select(a => a.TakesKey));
    }

    [Fact]
    public void A_connection_made_under_a_taf_that_does_not_need_the_app_is_read_leniently()
    {
        var app = ConnectAppsScreen.Read("""
            {"apps":[{"entry":"stripe","misplaced":[{"grant":"g1","taf":"t2","name":"Bookings"},{"taf":"t3"},7,{"grant":"g4"}]}]}
            """).Apps[0];
        Assert.Equal([new MisplacedGrant("g1", "t2", "Bookings"), new MisplacedGrant("g4", "", "")], app.Misplaced);
        Assert.Empty(ConnectAppsScreen.Read("""{"apps":[{"entry":"a"}]}""").Apps[0].Misplaced);
        Assert.Empty(ConnectAppsScreen.Read("""{"apps":[{"entry":"a","misplaced":{}}]}""").Apps[0].Misplaced);
        Assert.Equal("Made for Bookings, which doesn't use Stripe.", En.Get("connect.misplaced", ("taf", "Bookings"), ("app", "Stripe")));
    }

    [Fact]
    public void Reconnect_setup_and_signed_in()
    {
        var list = ConnectAppsScreen.Read("""
            {"apps":[
             {"entry":"x","name":"X","state":"needs_reconnect","used_by":[{"taf":"t1","name":"Refunds"}]},
             {"entry":"y","name":"Y","state":"needs_setup","words":"  Not set up yet  "},
             {"entry":"z","name":"Z","state":"signed_in"}
            ]}
            """);
        var (x, y, z) = (list.Apps[0], list.Apps[1], list.Apps[2]);
        Assert.True(z.Yours);
        Assert.False(y.Yours);
    }

    [Fact]
    public void An_app_under_Yours_isn_t_under_Discover_in_another_form()
    {
        var list = ConnectAppsScreen.Read("""
            {"apps":[
             {"entry":"connector:composio:stripe","vendor":"Stripe","state":"connected"},
             {"entry":"stripe@3","vendor":"Stripe"},
             {"entry":"google_sheets@2","vendor":"Google Sheets"},
             {"entry":"qonto@1","vendor":"Qonto"}
            ]}
            """);
        var (yours, discover) = ConnectAppsScreen.Split(list.Apps);
        Assert.Equal(["connector:composio:stripe"], yours.Select(a => a.Entry));
        Assert.Equal(["google_sheets@2", "qonto@1"], discover.Select(a => a.Entry));
        Assert.Equal(["googlesheets"], ConnectAppsScreen.Keys(list.Apps[2]));
    }

    [Fact]
    public void A_bad_entry_is_left_out_never_the_list()
    {
        var list = ConnectAppsScreen.Read("""
            {"apps":[{"name":"no entry"},7,{"entry":"   "},{"entry":"ok","name":"  ","title":"Ok title","used_by":"Refunds"}],"next_cursor":"c2"}
            """);
        var app = Assert.Single(list.Apps);
        Assert.Equal("Ok title", app.DisplayName);
        Assert.Null(app.UsedBy);
        Assert.Equal("c2", list.NextCursor);
        Assert.False(list.ByKey);
    }

    [Theory]
    [MemberData(nameof(Shipped))]
    public void Every_line_is_filled_in_every_shipped_language(string language)
    {
        var w = WordBook.Load(SharedFiles.Strings, language);
        var lines = ConnectAppsScreen.Sample().Apps.SelectMany(a =>
        {
            var ways = ConnectWays.Of(a);
            return ways.SelectMany(way => new[] { ConnectWays.Line(w, way), ConnectWays.Title(w, way, a), ConnectWays.Button(w, way), ConnectWays.Lead(w, way, a) })
                .Append(AppPage.RowLine(w, a).Words);
        }).Concat(new[] { "connect.apps.title", "connect.apps.yours", "connect.apps.discover", "connect.apps.not_listed" }.Select(k => w.Get(k)))
            .Concat(Enum.GetValues<ConnectTab>().SelectMany(t => new[] { ConnectLayout.Title(w, t), ConnectLayout.Line(w, t) }));
        Assert.All(lines.OfType<string>(), l => Assert.DoesNotContain("{", l));
    }

    /// <summary>
    /// The owner's Ask Coach: a new conversation with its first message in the input, naming the app, never sent.
    /// </summary>
    [Fact]
    public void Ask_Coach_writes_its_first_message_for_the_app()
    {
        var app = ConnectAppsScreen.Read("""{"apps": [{"entry": "stripe", "title": "Stripe"}]}""").Apps[0];
        Assert.Equal("Help me connect Stripe for a taf.", ConnectAppsScreen.AskCoachFirstMessage(En, app));
    }

    /// <summary>As the iPad's connectApps: what was typed, then a next page's catalog and cursor, each escaped whole.</summary>
    [Fact]
    public void A_page_is_read_with_its_search_catalog_and_cursor()
    {
        Assert.Equal("/v1/connect/apps", ConnectAppsScreen.Path());
        Assert.Equal("/v1/connect/apps", ConnectAppsScreen.Path(" \t "));
        Assert.Equal("/v1/connect/apps?q=google%20sheets", ConnectAppsScreen.Path("  google sheets "));
        Assert.Equal("/v1/connect/apps?q=a%26b&provider=composio&cursor=x%2By%2Fz%3D", ConnectAppsScreen.Path("a&b", "composio", "x+y/z="));
    }

    /// <summary>As the iPad's loadMoreConnectApps: the next page under those shown, no app twice, Coach's offer kept.</summary>
    [Fact]
    public void More_apps_adds_the_next_page_without_repeats()
    {
        var shown = ConnectAppsScreen.Read("""{"apps": [{"entry": "stripe@3", "title": "Stripe"}], "by_key": true, "next_cursor": "c1", "provider": "composio"}""");
        var page = ConnectAppsScreen.Read("""{"apps": [{"entry": "stripe@3", "title": "Stripe"}, {"entry": "slack@1", "title": "Slack", "logo": "/v1/logos/0123456789abcdef0123456789abcdef"}]}""");

        var merged = ConnectAppsScreen.More(shown, page);

        Assert.Equal(["stripe@3", "slack@1"], merged.Apps.Select(a => a.Entry));
        Assert.True(merged.ByKey);
        Assert.Null(merged.NextCursor);
        Assert.Equal(("c1", "composio"), (shown.NextCursor, shown.Provider));
        Assert.Equal("/v1/logos/0123456789abcdef0123456789abcdef", merged.Apps[1].Logo);
    }

    /// <summary>As the iPad's loadMoreConnectApps: the two ways and the removed tafs stay as the first page read them.</summary>
    [Fact]
    public void More_apps_keeps_the_first_pages_ways_and_removed_tafs()
    {
        var shown = ConnectAppsScreen.Read("""
            {"apps": [{"entry": "stripe@3"}], "next_cursor": "c1",
             "ways": [{"way": "cloud", "words": {"title": "Cloud browser", "line": "Works while your computer is off."}}],
             "removed_tafs": [{"agent": "old", "name": "Old", "grants": []}]}
            """);
        var page = ConnectAppsScreen.Read("""{"apps": [{"entry": "slack@1"}]}""");

        var merged = ConnectAppsScreen.More(shown, page);

        Assert.Equal(["cloud"], merged.Ways.Select(w => w.Way));
        Assert.Same(shown.RemovedTafs, merged.RemovedTafs);
        Assert.Equal(["stripe@3", "slack@1"], merged.Apps.Select(a => a.Entry));
    }

    /// <summary>As the iPad's logoURL: only tafs cloud's own logos, by a 32-character lowercase hex key.</summary>
    [Theory]
    [InlineData("/v1/logos/0123456789abcdef0123456789abcdef", "https://cloud.tafs.kiff.dev/v1/logos/0123456789abcdef0123456789abcdef")]
    [InlineData("/v1/logos/0123456789ABCDEF0123456789abcdef", null)]
    [InlineData("/v1/logos/0123", null)]
    [InlineData("https://evil.example/v1/logos/0123456789abcdef0123456789abcdef", null)]
    [InlineData("/v1/logos/0123456789abcdef0123456789abcdef/..", null)]
    [InlineData(null, null)]
    public void A_logo_comes_only_from_tafs_cloud(string? path, string? url) => Assert.Equal(url, ConnectAppsScreen.LogoUrl(path)?.AbsoluteUri);

}
