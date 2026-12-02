using System.Text.Json;
using Tafs.Core.Connections;
using Tafs.Core.Taf;

namespace Tafs.Core.Tests.Taf;

/// <summary>
/// Saved sign-ins and their health (docs/api.md, "Sign-in health"), and a taf's browser connection, as the iPad's
/// BrowserWaysTests read them: what tafs cloud sends is drawn in its words, and anything it doesn't send whole is left out.
/// </summary>
[Part("record")]
public class SavedSignInsTests
{
    static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    static SignInHealth? Health(string json) => BrowserWays.Health(Json(json));

    [Fact]
    public void Connect_apps_reads_each_saved_sign_in_on_its_own()
    {
        var list = ConnectAppsScreen.Read("""
            {"apps":[],
             "saved_sign_ins":[{"grant":"grt_1","site":"supplier-portal.example","used_by":["Month end"],"used_by_words":"used by Month end","health":{"state":"needs_you_soon","words":{"line":"Needs you by Tue 2 Dec","why":"The site set your saved sign-in to end on 2 Dec."}},"sign_in":{"title":"Sign in again","words":"Sign in to the site yourself."}},
                               {"grant":"grt_1","site":"books.example","health":{"state":"mystery","words":{"line":"Not checked"}}},
                               {"grant":"grt_2","site":"shop.example","health":{"state":"stopped"}},
                               {"site":"no-grant.example"},
                               {"grant":"grt_3","site":7},
                               {"grant":"grt_4","site":"  "}]}
            """);

        Assert.Equal(["supplier-portal.example", "books.example", "shop.example"], list.SavedSignIns.Select(s => s.Site));
        var soon = list.SavedSignIns[0];
        Assert.Equal(("grt_1|supplier-portal.example", "SP", "Sign in again"), (soon.Id, soon.Initials, soon.SignIn));
        Assert.Equal(["Month end"], soon.UsedBy);
        Assert.Equal((SignInTone.Soon, true), (soon.Health!.Tone, soon.Health.AsksToSignIn));
        Assert.Equal("The site set your saved sign-in to end on 2 Dec.", soon.Health.Why);
        Assert.Equal("Needs you by Tue 2 Dec · used by Month end", soon.StatusLine);
        // A state this app doesn't know reads as unknown, which warns of nothing.
        var books = list.SavedSignIns[1];
        Assert.Equal(("unknown", SignInTone.Plain, false, "BO"), (books.Health!.State, books.Health.Tone, books.Health.AsksToSignIn, books.Initials));
        Assert.Equal("Not checked", books.StatusLine);
        // Health with no words is none: the site stays, with nothing said about its sign-in.
        Assert.Null(list.SavedSignIns[2].Health);
        Assert.Null(list.SavedSignIns[2].SignIn);
        Assert.Null(list.SavedSignIns[2].StatusLine);
    }

    [Fact]
    public void A_connect_apps_page_without_saved_sign_ins_reads_as_before()
    {
        Assert.Empty(ConnectAppsScreen.Read("""{"apps":[]}""").SavedSignIns);
        Assert.Empty(ConnectAppsScreen.Read("""{"apps":[],"saved_sign_ins":{"not":"a list"}}""").SavedSignIns);
    }

    [Theory]
    [InlineData("""{"state":"needs_you_soon","words":{"line":"Soon"}}""", "needs_you_soon", SignInTone.Soon, true)]
    [InlineData("""{"state":"stopped","words":{"line":"Stopped"}}""", "stopped", SignInTone.Stopped, true)]
    [InlineData("""{"state":"signed_in","words":{"line":"Signed in"}}""", "signed_in", SignInTone.Plain, false)]
    [InlineData("""{"words":{"line":"Not checked"}}""", "unknown", SignInTone.Plain, false)]
    [InlineData("""{"state":7,"words":{"line":"Not checked"}}""", "unknown", SignInTone.Plain, false)]
    [InlineData("""{"state":"urgent","words":{"line":"Not checked"}}""", "unknown", SignInTone.Plain, false)]
    public void A_health_state_this_app_doesnt_know_reads_as_unknown(string json, string state, SignInTone tone, bool asks)
    {
        var health = Health(json)!;
        Assert.Equal((state, tone, asks), (health.State, health.Tone, health.AsksToSignIn));
    }

    [Theory]
    [InlineData("""{"state":"stopped"}""")]
    [InlineData("""{"state":"stopped","words":"Stopped"}""")]
    [InlineData("""{"state":"stopped","words":{"line":"  "}}""")]
    [InlineData("""{"state":"stopped","words":{"line":"\u202E \u2066"}}""")]
    [InlineData("""{"state":"stopped","words":{"why":"No line."}}""")]
    [InlineData("\"stopped\"")]
    public void Health_without_its_line_is_none(string json) => Assert.Null(Health(json));

    [Fact]
    public void A_blank_why_is_none_and_times_are_never_read()
    {
        var health = Health("""{"state":"signed_in","checked_at":"2026-11-28T07:00:00Z","needs_you_by":"x","words":{"line":"Signed in","why":" "}}""")!;
        Assert.Equal(new SignInHealth("signed_in", "Signed in", null), health);
    }

    [Theory]
    [InlineData("""["A", 3]""", new string[0])]
    [InlineData("""["A", "  ", "B"]""", new[] { "A", "B" })]
    [InlineData("\"A\"", new string[0])]
    public void Used_by_is_read_whole_as_the_iPad_reads_it(string usedBy, string[] names)
    {
        var list = ConnectAppsScreen.Read("""{"saved_sign_ins":[{"grant":"g","site":"s.example","used_by":""" + usedBy + "}]}");
        Assert.Equal(names, list.SavedSignIns.Single().UsedBy);
    }

    [Theory]
    [InlineData("""{"title":"Sign in again"}""", "Sign in again")]
    [InlineData("""{"title":" "}""", null)]
    [InlineData("""{"title":3}""", null)]
    [InlineData("\"Sign in again\"", null)]
    [InlineData("""{"words":"No title."}""", null)]
    public void Sign_in_again_is_its_title_only(string signIn, string? title)
    {
        var list = ConnectAppsScreen.Read("""{"saved_sign_ins":[{"grant":"g","site":"s.example","sign_in":""" + signIn + "}]}");
        Assert.Equal(title, list.SavedSignIns.Single().SignIn);
    }

    [Theory]
    [InlineData("supplier-portal.example", "SP")]
    [InlineData("books.example", "BO")]
    [InlineData("my_books.example.com", "MB")]
    [InlineData("a--b.example", "AB")]
    [InlineData(".example", "EX")]
    [InlineData("x", "X")]
    [InlineData("éclair.example", "ÉC")]
    public void A_sites_tile_is_its_first_two_letters(string site, string initials) => Assert.Equal(initials, BrowserWays.Initials(site));

    [Fact]
    public void A_status_line_says_the_health_then_who_uses_it()
    {
        var health = new SignInHealth("signed_in", "Signed in", null);
        Assert.Equal("Signed in · used by A", new SavedSignIn("g", "s", [], "used by A", health, null).StatusLine);
        Assert.Equal("Signed in", new SavedSignIn("g", "s", ["A"], null, health, null).StatusLine);
        Assert.Equal("used by A", new SavedSignIn("g", "s", [], "used by A", null, null).StatusLine);
        // The names alone are never drawn: tafs cloud's words say them.
        Assert.Null(new SavedSignIn("g", "s", ["A"], null, null, null).StatusLine);
    }

    const string Connection = """
        "name":"Browser","status":"connected","status_words":"Connected","reconnect":false,"action_count":0,"action_words":"",
        "actions":[],"workflow_steps":[],"running":false,"stats":{"words":"","activity_query":""}
        """;

    static SetupConnection Setup(string id, string extra) =>
        TafSetup.Read(Json("""{"connections":[{"id":""" + "\"" + id + "\"," + Connection + "," + extra + "}]}")).Connections.Single();

    [Fact]
    public void A_browser_connection_reads_its_way_sites_offer_and_sign_in()
    {
        var browser = Setup("grt_1", """
            "way":"cloud","way_words":{"title":"Cloud browser","line":"Works while your computer is off."},
            "sites":[{"site":"portal.example","health":{"state":"stopped","words":{"line":"Stopped working at 07:55","why":"The site asked to sign in again."}}},
                     {"health":{"state":"signed_in","words":{"line":"x"}}},
                     {"site":"books.example","health":{"state":"signed_in"}}],
            "unused":{"words":"No version of Month end uses this connection.","remove":"Disconnect","confirm":{"title":"Disconnect it?","body":"Its sign-in ends here."}},
            "site_sign_in":{"title":"Sign in again","words":"Sign in to the site yourself."}
            """);

        Assert.Equal(new WayWords("Cloud browser", "Works while your computer is off."), browser.WayWords);
        Assert.Equal(["portal.example", "books.example"], browser.Sites.Select(s => s.Site));
        Assert.Equal(SignInTone.Stopped, browser.Sites[0].Health!.Tone);
        Assert.Equal("The site asked to sign in again.", browser.Sites[0].Health!.Why);
        Assert.Null(browser.Sites[1].Health);
        Assert.Equal(new UnusedOffer("No version of Month end uses this connection.", "Disconnect", "Disconnect it?", "Its sign-in ends here."), browser.Unused);
        Assert.Equal(new SiteSignInAction("Sign in again", "Sign in to the site yourself."), browser.SiteSignIn);
    }

    [Fact]
    public void A_way_this_app_doesnt_know_shows_no_way_but_its_sites_still_read()
    {
        var old = Setup("grt_2", """
            "way":"tablet","way_words":{"title":"t","line":"l"},
            "sites":[{"site":"portal.example"}],
            "site_sign_in":{"title":"Sign in again"}
            """);

        Assert.Null(old.WayWords);
        Assert.Equal(["portal.example"], old.Sites.Select(s => s.Site));
        Assert.Equal(new SiteSignInAction("Sign in again", null), old.SiteSignIn);
    }

    [Theory]
    [InlineData("""{"words":"No version uses it.","remove":"Disconnect"}""")]
    [InlineData("""{"words":"No version uses it.","remove":"Disconnect","confirm":{"body":"No title."}}""")]
    [InlineData("""{"words":"No version uses it.","remove":"Disconnect","confirm":{"title":"Disconnect it?","body":3}}""")]
    [InlineData("""{"words":"No version uses it.","remove":" ","confirm":{"title":"Disconnect it?"}}""")]
    [InlineData("""{"remove":"Disconnect","confirm":{"title":"Disconnect it?"}}""")]
    [InlineData("\"unused\"")]
    public void An_unused_offer_without_every_word_is_none(string unused) =>
        Assert.Null(Setup("grt_3", "\"unused\":" + unused).Unused);

    [Fact]
    public void An_unused_offer_without_a_body_keeps_its_title()
    {
        var unused = Setup("grt_4", "\"unused\":" + """{"words":"w","remove":"Disconnect","confirm":{"title":"Disconnect it?","body":null}}""").Unused;
        Assert.Equal(new UnusedOffer("w", "Disconnect", "Disconnect it?", null), unused);
    }

    [Theory]
    [InlineData("\"way\":7,\"way_words\":{\"title\":\"t\",\"line\":\"l\"}")]
    [InlineData("\"sites\":{\"site\":\"portal.example\"}")]
    [InlineData("\"site_sign_in\":{\"words\":\"No title.\"}")]
    public void A_browser_field_that_doesnt_read_is_none_never_the_setup(string extra)
    {
        var connection = Setup("grt_5", extra);
        Assert.Equal("grt_5", connection.Id);
        Assert.Null(connection.WayWords);
        Assert.Empty(connection.Sites);
        Assert.Null(connection.SiteSignIn);
    }

    [Fact]
    public void More_apps_keeps_the_first_pages_saved_sign_ins()
    {
        var shown = ConnectAppsScreen.Read("""{"apps":[],"next_cursor":"c1","saved_sign_ins":[{"grant":"g","site":"s.example"}]}""");
        var page = ConnectAppsScreen.Read("""{"apps":[{"entry":"slack@1"}]}""");
        Assert.Equal(["s.example"], ConnectAppsScreen.More(shown, page).SavedSignIns.Select(s => s.Site));
    }
}
