using System.Text.Json;
using Tafs.Core.Connections;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;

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

    /// <summary>A contract tafs cloud's tests wrote, at the pin: its <c>answer</c>.</summary>
    static JsonElement Contract(string name) =>
        JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract(name))).RootElement.GetProperty("answer").Clone();

    static string Text(JsonElement o, params string[] path) =>
        path.Aggregate(o, (e, name) => e.GetProperty(name)).GetString()!;

    /// <summary>Connect apps' sites go under the cloud browser's way; with none sent, after the ways (none), never dropped.</summary>
    [Fact]
    public void Saved_sign_ins_go_under_the_cloud_browsers_way()
    {
        static BrowserWay Way(string way) => new(way, way, "", [], null);
        Assert.Equal(0, BrowserWays.SignInsAfter([Way("cloud"), Way("chrome")]));
        Assert.Equal(1, BrowserWays.SignInsAfter([Way("chrome"), Way("cloud")]));
        Assert.Null(BrowserWays.SignInsAfter([Way("chrome")]));
        Assert.Null(BrowserWays.SignInsAfter([]));
        // The contract's ways, as tafs cloud sends them with its sites: the cloud browser first.
        Assert.Equal(0, BrowserWays.SignInsAfter(ConnectAppsScreen.Read(Contract("connect-apps-saved-sign-ins.json").GetRawText()).Ways));
    }

    /// <summary>Connect apps with <c>saved_sign_ins</c> as tafs cloud sends it (connect-apps-saved-sign-ins.json).</summary>
    [Fact]
    public void Connect_apps_reads_the_contracts_saved_sign_ins_in_tafs_clouds_words()
    {
        var answer = Contract("connect-apps-saved-sign-ins.json");
        var sent = answer.GetProperty("saved_sign_ins").EnumerateArray().ToList();
        var list = ConnectAppsScreen.Read(answer.GetRawText());

        Assert.Equal(["portal.example", "shop.example"], list.SavedSignIns.Select(s => s.Site));
        var (portal, shop) = (list.SavedSignIns[0], list.SavedSignIns[1]);
        Assert.Equal(("grt_cloud|portal.example", "grt_cloud", "PO"), (portal.Id, portal.Grant, portal.Initials));
        Assert.Equal(["Rae"], portal.UsedBy);
        Assert.Equal((SignInTone.Soon, true), (portal.Health!.Tone, portal.Health.AsksToSignIn));
        Assert.Equal(Text(sent[0], "health", "words", "why"), portal.Health.Why);
        Assert.Equal(Text(sent[0], "health", "words", "line") + " · " + Text(sent[0], "used_by_words"), portal.StatusLine);
        Assert.Equal("Needs you by Mon 30 Nov · used by Rae", portal.StatusLine);
        Assert.Equal(Text(sent[0], "sign_in", "title"), portal.SignIn);

        Assert.Equal(("grt_cloud|shop.example", "stopped", SignInTone.Stopped), (shop.Id, shop.Health!.State, shop.Health.Tone));
        Assert.Equal("Stopped working at 06:55 · used by Rae", shop.StatusLine);
        Assert.Equal(Text(sent[1], "health", "words", "why"), shop.Health.Why);
        // The ways come with them, both of the two this app knows.
        Assert.Equal(["cloud", "chrome"], list.Ways.Select(w => w.Way));
    }

    /// <summary>
    /// A taf's Setup with two browser connections (taf-setup-sign-in-health.json): tafs's browser, each site with its
    /// sign-in's health, and the owner's Chrome, whose sites carry none. Each connection's Sign in again is read as tafs
    /// cloud sends it, the Chrome's too.
    /// </summary>
    [Fact]
    public void A_tafs_setup_reads_the_contracts_two_browser_connections()
    {
        var answer = Contract("taf-setup-sign-in-health.json");
        var sent = answer.GetProperty("connections").EnumerateArray().ToDictionary(c => c.GetProperty("id").GetString()!);
        var setup = TafSetup.Read(answer).Connections.ToDictionary(c => c.Id);

        var cloud = setup["grt_cloud"];
        Assert.Equal(new WayWords(Text(sent["grt_cloud"], "way_words", "title"), Text(sent["grt_cloud"], "way_words", "line")), cloud.WayWords);
        Assert.Equal(new WayWords("Cloud browser", "Works while your computer is off."), cloud.WayWords);
        Assert.Equal(["portal.example", "shop.example"], cloud.Sites.Select(s => s.Site));
        Assert.Equal(new SignInHealth("needs_you_soon", "Needs you by Mon 30 Nov", Text(sent["grt_cloud"].GetProperty("sites")[0], "health", "words", "why")),
            cloud.Sites[0].Health);
        Assert.Equal((SignInTone.Stopped, "Stopped working at 06:55"), (cloud.Sites[1].Health!.Tone, cloud.Sites[1].Health!.Line));
        Assert.Equal(new SiteSignInAction(Text(sent["grt_cloud"], "site_sign_in", "title"), Text(sent["grt_cloud"], "site_sign_in", "words")), cloud.SiteSignIn);
        Assert.Null(cloud.Unused);

        var chrome = setup["grt_chrome"];
        Assert.Equal(new WayWords("Chrome extension", "Works in your Chrome, where you're signed in."), chrome.WayWords);
        Assert.Equal(["portal.example", "shop.example"], chrome.Sites.Select(s => s.Site));
        Assert.All(chrome.Sites, s => Assert.Null(s.Health));
        var chromeSignIn = sent["grt_chrome"].TryGetProperty("site_sign_in", out var signIn) && signIn.ValueKind == JsonValueKind.Object
            ? new SiteSignInAction(Text(signIn, "title"), signIn.TryGetProperty("words", out var words) ? words.GetString() : null) : null;
        Assert.Equal(chromeSignIn, chrome.SiteSignIn);
    }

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
