using System.Text.Json;
using Tafs.Core.Connections;
using Tafs.Core.Contracts;
using Tafs.Core.Kiff;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Connections;

/// <summary>The browsers' rows and pages in Connect apps: a paired Chrome with its tafs, and the cloud browser with each site once.</summary>
[Part("connections")]
public class BrowserPagesTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");
    static readonly ConnectAppsList Served = ConnectAppsScreen.Read(ContractFile.Answer(SharedFiles.Contract("connect-apps-saved-sign-ins.json")).GetRawText());

    static PairedChrome Chrome(string more = "") => Assert.Single(PlanqueChromes.Read(JsonDocument.Parse(
        $$$"""{"chromes":[{"chrome_id":"c1","name":"Work laptop","browser":"Chrome","os":"Windows"{{{more}}}}]}""").RootElement)!);

    static CloudSite Site(string site, string? needs, params string[] tafs) =>
        new(site, tafs.Select(t => new SiteTaf(t, t, "g-" + t, null)).ToList(), null, needs is null ? null : new(1, needs));

    /// <summary>Its tafs, each named once though it has two connections there; with none, what the Chrome says it is.</summary>
    [Fact]
    public void A_chromes_row_names_the_tafs_that_use_it()
    {
        Assert.Equal("Used by Rae and Bo", BrowserPages.ChromeLine(En, Chrome(""","connections":[{"grant":"g1","name":"Rae","sites":[]},{"grant":"g2","name":"Rae"},{"grant":"g3","name":"Bo"}]""")));
        Assert.Equal("Chrome on Windows", BrowserPages.ChromeLine(En, Chrome(""","connections":[]""")));
    }

    /// <summary>
    /// Attack: "only the sites its connection lists" under a Chrome that its Card limits, which isn't held to a list; or "any public site"
    /// where one of its tafs has a list, or where nobody said.
    /// </summary>
    [Theory]
    [InlineData(""","connections":[{"grant":"g1","name":"Rae","sites":["shop.example"]},{"grant":"g2","name":"Bo","sites":["help.example"]}]""", "connect.v2.chrome_card_line")]
    [InlineData(""","connections":[{"grant":"g1","name":"Rae","sites":["shop.example"]},{"grant":"g2","name":"Bo","sites":[]}]""", null)]
    [InlineData(""","connections":[{"grant":"g1","name":"Rae","sites":null},{"grant":"g2","name":"Bo","sites":[]}]""", "connect.v2.chrome_card_limits_line")]
    [InlineData(""","connections":[{"grant":"g1","name":"Rae","sites":null},{"grant":"g2","name":"Bo"}]""", null)]
    [InlineData(""","connections":[{"grant":"g1","name":"Rae","sites":[7]}]""", null)]
    [InlineData(""","connections":[{"grant":"g1","name":"Rae"}]""", null)]
    [InlineData(""","connections":[]""", null)]
    [InlineData("", null)]
    public void A_chromes_page_says_where_its_tafs_go_only_where_its_so_of_each(string more, string? says)
    {
        Assert.Equal(says is null ? null : En.Get(says), BrowserPages.ChromeSites(En, Chrome(more)));
        Assert.DoesNotContain("chrome_card_line", RepoFiles.Read("src/Tafs.App/BrowserPage.xaml.cs"));
    }

    /// <summary>The day it was paired where its person is; a time that isn't one is no day, and it says what it is.</summary>
    [Theory]
    [InlineData("\"2026-11-24T09:00:00.123456Z\"", "Paired 24 Nov")]
    [InlineData("\"2026-11-23T23:30:00Z\"", "Paired 24 Nov")]
    [InlineData("\"yesterday\"", "Chrome on Windows")]
    [InlineData("7", "Chrome on Windows")]
    public void Its_page_says_when_it_was_paired(string at, string said) =>
        Assert.Equal(said, BrowserPages.ChromeHead(En, Chrome(",\"paired_at\":" + at), TimeZoneInfo.CreateCustomTimeZone("one", TimeSpan.FromHours(1), "one", "one")));

    /// <summary>From tafs cloud's own sample: the site that needs its person speaks for the browser, each site says its own, and the sign-in is offered.</summary>
    [Fact]
    public void The_cloud_browser_says_who_needs_their_person_in_tafs_clouds_words()
    {
        var sites = BrowserPages.Sites(Served);
        Assert.Equal(["portal.example", "shop.example", "news.example"], sites.Select(s => s.Site));
        Assert.Equal(new AppLine("Rae needs you to sign in", true), BrowserPages.CloudLine(En, sites));
        Assert.Equal(new AppLine("Rae needs you to sign in", true), BrowserPages.SiteLine(En, sites[0]));
        Assert.Equal("Sign in to a site", Served.CloudSignIn);
        // One browser for each taf, though it opens two sites.
        Assert.Equal(["grt_cloud"], BrowserPages.Browsers(sites).Select(t => t.Grant));
        Assert.False(BrowserPages.AddsCloud(Served));
    }

    [Fact]
    public void With_nobody_needed_it_counts_the_sites_and_a_site_names_its_tafs()
    {
        IReadOnlyList<CloudSite> sites = [Site("a.example", null, "Rae", "Bo"), Site("b.example", null, "Rae")];
        Assert.Equal(new AppLine("2 sites", false), BrowserPages.CloudLine(En, sites));
        Assert.Equal(new AppLine("Used by Rae and Bo", false), BrowserPages.SiteLine(En, sites[0]));
        Assert.Equal(["g-Rae", "g-Bo"], BrowserPages.Browsers(sites).Select(t => t.Grant));
        Assert.Equal(new AppLine("Bo needs you", true), BrowserPages.CloudLine(En, [sites[0], Site("c.example", "Bo needs you", "Bo")]));
    }

    /// <summary>A tafs cloud that sends its sites the way before: each site once, and nothing that was in reach is lost.</summary>
    [Fact]
    public void Saved_sign_ins_alone_still_make_the_sites()
    {
        var list = ConnectAppsScreen.Read("""
            {"saved_sign_ins":[{"grant":"g1","site":"a.example","used_by":["Rae"],"health":{"state":"stopped","words":{"line":"Stopped"}},"sign_in":{"title":"Sign in"}},
             {"grant":"g2","site":"A.example","used_by":["Bo"]}]}
            """);
        var site = Assert.Single(BrowserPages.Sites(list));
        Assert.Equal([("Rae", "g1", "Stopped"), ("Bo", "g2", null)], site.Tafs.Select(t => (t.Name, t.Grant, t.Health?.Line)));
        Assert.Equal("Sign in", list.CloudSignIn);
    }

    /// <summary>Offered under Add only where nobody uses it yet and this account may: refused, or not sent, there's no button that does nothing.</summary>
    [Theory]
    [InlineData("""{"ways":[{"way":"cloud","available":true,"words":{"title":"C","line":"l"}}]}""", true)]
    [InlineData("""{"ways":[{"way":"cloud","available":false,"words":{"title":"C","line":"l"}}]}""", false)]
    [InlineData("""{"ways":[]}""", false)]
    public void The_cloud_browser_is_added_where_the_account_may(string answer, bool adds) => Assert.Equal(adds, BrowserPages.AddsCloud(ConnectAppsScreen.Read(answer)));
}
