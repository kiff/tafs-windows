using System.Text.Json;
using Tafs.Core.Connections;
using Tafs.Core.Contracts;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;

namespace Tafs.Core.Tests.Taf;

[Part("connections")]
public class BrowserWaysTests
{
    static Browsing? Read(string browsing) => BrowserWays.Read(JsonDocument.Parse("{\"browsing\":" + browsing + "}").RootElement);

    const string Way = """
        "sites":["portal.example.com"],"way":"cloud",
        "way_words":{"title":"Cloud browser","line":"Works while your computer is off."},
        "why":"Coach chose the cloud browser: it runs at night."
        """;

    const string Switch = """
        "switch":{"words":{"button":"Use my Chrome instead"},"ask":"Switch this taf to my Chrome."}
        """;

    const string Refused = """
        "refused":{"words":"portal.example.com refused the cloud browser.","sites":["portal.example.com"]}
        """;

    [Fact]
    public void Connect_apps_lists_the_two_ways_in_tafs_clouds_words()
    {
        var list = ConnectAppsScreen.Read(ContractFile.Answer(SharedFiles.Contract("connect-apps.json")).GetRawText());

        Assert.Equal(["cloud", "chrome"], list.Ways.Select(w => w.Way));
        var cloud = list.Ways[0];
        Assert.Equal(("Cloud browser", "Works while your computer is off.", null), (cloud.Title, cloud.Line, cloud.Status));
        Assert.Equal(2, cloud.Facts.Count);
    }

    [Fact]
    public void A_way_this_app_doesnt_know_or_without_its_words_is_left_out()
    {
        var ways = BrowserWays.Ways(JsonDocument.Parse("""
            {"ways":[
              {"way":"robot","words":{"title":"Robot","line":"New."}},
              {"way":"cloud","words":{"title":"Cloud browser"}},
              {"way":"chrome","words":{"title":"Chrome extension","line":"In your Chrome.","facts":["One",2,""],"status":"2 sign-ins saved"}}
            ]}
            """).RootElement);

        var chrome = Assert.Single(ways);
        Assert.Equal(("chrome", "2 sign-ins saved"), (chrome.Way, chrome.Status));
        Assert.Equal(["One"], chrome.Facts);
    }

    [Fact]
    public void A_setup_with_its_way_and_a_switch_offers_the_switch()
    {
        var browsing = Read("{" + Way + "," + Switch + "}")!;

        Assert.Equal(("cloud", "Cloud browser", "Works while your computer is off."), (browsing.Way, browsing.Title, browsing.Line));
        Assert.Equal(["portal.example.com"], browsing.Sites);
        Assert.Equal("Coach chose the cloud browser: it runs at night.", browsing.Why);
        Assert.Equal(new BrowsingSwitch("Use my Chrome instead", "Switch this taf to my Chrome."), browsing.Switch);
        Assert.Null(browsing.Refused);
    }

    [Fact]
    public void A_refused_route_shows_tafs_clouds_line_and_no_switch()
    {
        var browsing = Read("{" + Way + "," + Refused + "}")!;

        Assert.Equal("portal.example.com refused the cloud browser.", browsing.Refused!.Words);
        Assert.Equal(["portal.example.com"], browsing.Refused.Sites);
        Assert.Null(browsing.Switch);
    }

    [Fact]
    public void A_refusal_sent_with_a_switch_drops_the_switch()
    {
        var browsing = Read("{" + Way + "," + Switch + "," + Refused + "}")!;

        Assert.NotNull(browsing.Refused);
        Assert.Null(browsing.Switch);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"words\":\"\"}")]
    [InlineData("\"refused\"")]
    [InlineData("true")]
    public void A_refusal_in_any_shape_fails_closed_even_with_no_words_to_draw(string refused)
    {
        var browsing = Read("{" + Way + "," + Switch + ",\"refused\":" + refused + "}")!;

        Assert.Null(browsing.Refused);
        Assert.Null(browsing.Switch);
    }

    [Fact]
    public void A_null_refusal_is_no_refusal()
    {
        Assert.NotNull(Read("{" + Way + "," + Switch + ",\"refused\":null}")!.Switch);
    }

    [Theory]
    [InlineData("""{"way":"robot","way_words":{"title":"Robot","line":"New."}}""")]
    [InlineData("""{"way":"cloud","way_words":{"title":"Cloud browser"}}""")]
    [InlineData("""{"way":"cloud"}""")]
    [InlineData("\"cloud\"")]
    public void A_setup_with_no_way_this_app_knows_or_no_way_words_shows_nothing(string browsing)
    {
        Assert.Null(Read(browsing));
    }

    [Fact]
    public void Direction_marks_are_taken_out_of_tafs_clouds_words()
    {
        var browsing = Read("""
            {"way":"chrome","way_words":{"title":"\u202EChrome","line":"In your Chrome.\u2069"}}
            """)!;

        Assert.Equal(("Chrome", "In your Chrome."), (browsing.Title, browsing.Line));
        Assert.Null(BrowserWays.Shown("\u2066\u2069"));
    }
}
