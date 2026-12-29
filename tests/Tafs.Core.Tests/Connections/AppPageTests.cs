using System.Text.Json;
using Tafs.Core.Connections;
using Tafs.Core.Contracts;
using Tafs.Core.Kiff;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Connections;

/// <summary>An app's own page: its tafs over their connections, those that need their person first, and what nobody finished at the end.</summary>
[Part("connections")]
public class AppPageTests
{
    static ConnectApp App(string fields, string entry = "connector:p:gmail") =>
        ConnectAppsScreen.Read($$$"""{"apps":[{"entry":"{{{entry}}}","app":"gmail","state":"needs_reconnect",{{{fields}}}}]}""").Apps[0];

    const string Four = """
        "needs":{"n":2,"words":"2 tafs need you to sign in"},
        "connections":[
         {"grant":"g1","taf":{"id":"t1","name":"Follow-ups"},"account":"sales@acme.example","route":{"entry":"e","how":"oauth","holder":"p","holder_words":"Composio holds it"},"health":{"status":"needs_reconnect","words":"Signed out on 27 Dec"},"needs_you":true},
         {"grant":"g2","taf":{"id":"t2","name":"Research"},"account":"ana@acme.example","route":{"entry":"e","how":"oauth"},"health":{"status":"needs_reconnect","words":"Signed out on 28 Dec"},"needs_you":true},
         {"grant":"g3","taf":{"id":"t3","name":"Inbox"},"account":"ana@acme.example","route":{"entry":"e","how":"key"},"health":{"status":"connected","words":"Working"},"since":"2026-12-02"},
         {"grant":"g4","taf":{"id":"t4","name":"Shopping"},"route":{"entry":"e","how":"oauth"},"health":{"status":"approved"}},
         {"grant":"g5","taf":{"id":"t1","name":"Follow-ups"},"account":"second@acme.example","route":{"entry":"e","how":"oauth"},"health":{"status":"connected"}}],
        "unfinished":[{"grant":"g4","taf":{"id":"t4","name":"Shopping"},"words":"Waiting for your approval"}]
        """;

    /// <summary>tafs cloud's order stands, a taf is one heading however many accounts it has, and nothing stands on the page twice.</summary>
    [Fact]
    public void Each_taf_stands_once_over_its_own_and_what_isnt_finished_stands_apart()
    {
        var app = App(Four);
        Assert.Equal(["Follow-ups: g1 g5", "Research: g2", "Inbox: g3"],
            AppPage.Tafs(app).Select(t => t.Name + ": " + string.Join(" ", t.Connections.Select(c => c.Grant))));
        Assert.Equal([new UnfinishedRequest("g4", "t4", "Shopping", "Waiting for your approval")], app.Unfinished);
        Assert.Equal(new AppNeeds(2, "2 tafs need you to sign in"), app.Needs);
    }

    [Fact]
    public void A_connection_says_its_account_who_keeps_it_and_where_it_stands()
    {
        var all = App(Four).Connections!;
        Assert.Equal(new AppConnection("g1", "t1", "Follow-ups") { Account = "sales@acme.example", Holder = "Composio holds it", Standing = "Signed out on 27 Dec", NeedsYou = true }, all[0]);
        Assert.Equal(new AppConnection("g3", "t3", "Inbox") { Account = "ana@acme.example", Key = true, Standing = "Working", Since = new(2026, 12, 2), Works = true }, all[2]);
    }

    /// <summary>Signed out isn't "needs you": one that somebody else manages comes with no mark, and asks this person nothing.</summary>
    [Fact]
    public void Only_tafs_cloud_says_that_a_person_is_needed()
    {
        var app = App("""
            "connections":[{"grant":"g1","taf":{"id":"t1","name":"Rae"},"health":{"status":"needs_reconnect","words":"Signed out"}},
             {"grant":"g2","taf":{"id":"t2","name":"Bo"},"needs_you":"true"}]
            """);
        Assert.All(app.Connections!, c => Assert.False(c.NeedsYou));
        Assert.Null(app.Needs);
    }

    /// <summary>No list was sent (this PC's signed read didn't come with it), and an empty one: two answers, never one.</summary>
    [Fact]
    public void Not_read_isnt_no_connection()
    {
        Assert.Null(App("\"title\":\"Gmail\"").Connections);
        Assert.Null(App("\"connections\":{}").Connections);
        Assert.Empty(App("\"connections\":[]").Connections!);
    }

    [Theory]
    [InlineData("""{"taf":{"id":"t1","name":"Rae"}}""")]
    [InlineData("""{"grant":"g1"}""")]
    [InlineData("""{"grant":"g1","taf":"Rae"}""")]
    [InlineData("""{"grant":"g1","taf":{"id":"t1","name":"  "}}""")]
    [InlineData("""{"grant":"g1","taf":{"name":"Rae"}}""")]
    [InlineData("\"g1\"")]
    public void What_names_no_taf_or_no_connection_is_left_out_alone(string bad)
    {
        var app = App($$$"""
            "connections":[{{{bad}}},{"grant":"g2","taf":{"id":"t2","name":"Bo"},"route":7,"health":"down","since":"soon"}],"unfinished":[{{{bad}}},{"grant":"g3","taf":{"id":"t2","name":"Bo"}}]
            """);
        Assert.Equal([new AppConnection("g2", "t2", "Bo")], app.Connections!);
        Assert.Equal([new UnfinishedRequest("g3", "t2", "Bo", null)], app.Unfinished);
    }

    [Theory]
    [InlineData("""{"n":2}""")]
    [InlineData("""{"n":0,"words":"0 tafs"}""")]
    [InlineData("""{"n":2,"words":"\u200b"}""")]
    [InlineData("""{"words":"2 tafs"}""")]
    [InlineData("2")]
    public void Needs_with_no_words_or_no_taf_says_nothing(string needs) => Assert.Null(App("\"needs\":" + needs).Needs);

    /// <summary>An app listed on two pages by two routes keeps the connections, the unfinished and the line of both.</summary>
    [Fact]
    public void Two_pages_of_the_list_make_one_page_of_the_app()
    {
        var second = App("""
            "connections":[{"grant":"g1","taf":{"id":"t9","name":"Late"}},{"grant":"g9","taf":{"id":"t9","name":"Late"}}],"unfinished":[{"grant":"g8","taf":{"id":"t9","name":"Late"}}]
            """, "gmail@1");
        var row = Assert.Single(ConnectAppsScreen.Merged([App(Four)], [second]));
        Assert.Equal(["g1", "g2", "g3", "g4", "g5", "g9"], row.Connections!.Select(c => c.Grant).Order());
        Assert.Equal(["g4", "g8"], row.Unfinished.Select(u => u.Grant).Order());
        Assert.Equal(2, row.Needs!.Count);
        Assert.Null(Assert.Single(ConnectAppsScreen.Merged([App("\"title\":\"Gmail\"")], [App("\"title\":\"Gmail\"", "gmail@1")])).Connections);
    }

    static PlanqueGrant Held(string id, string kind = "oauth", params GrantAction[] actions) =>
        new(id, "needs_reconnect", "", "", new GrantRequest("gmail", "ag_rae", [], Kind: kind), []) { Actions = actions.Length > 0 ? actions : null };

    static AppConnection Row(bool needsYou) => new("g1", "t1", "Rae") { NeedsYou = needsYou };

    /// <summary>Sign in again stands where its person is needed, on a PC that can; on another the row says that the phone does it.</summary>
    [Fact]
    public void Sign_in_again_stands_only_where_its_person_is_needed()
    {
        Assert.Equal(RowSignIn.AtVendor, AppPage.Acts(Row(true), Held("g1"), true, true).SignIn);
        Assert.Equal(RowSignIn.ByKey, AppPage.Acts(Row(true), Held("g1", "api_key"), true, true).SignIn);
        Assert.Equal(RowSignIn.OnThePhone, AppPage.Acts(Row(true), Held("g1"), true, false).SignIn);
        // Signed out by planque's word, and somebody else's to sign in by tafs cloud's: no button.
        Assert.Equal(RowSignIn.None, AppPage.Acts(Row(false), Held("g1"), true, true).SignIn);
        Assert.False(AppPage.Acts(Row(true), Held("g1", "api_key"), true, true).ReplaceKey);
        Assert.True(AppPage.Acts(Row(false), Held("g1", "api_key"), true, true).ReplaceKey);
        Assert.False(AppPage.Acts(Row(false), Held("g1"), true, true).ReplaceKey);
    }

    /// <summary>Leaving an app never needs a sign-in, nor a PC that approves; planque's own words for it are taken when it sent them.</summary>
    [Fact]
    public void Access_can_be_removed_from_every_row()
    {
        foreach (var needs in new[] { true, false })
            foreach (var here in new[] { true, false }) Assert.True(AppPage.Acts(Row(needs), Held("g1"), true, here).Ends);
        var remove = new GrantAction("remove", "Remove Gmail", "delete", "Rae's Gmail tools stop working.");
        Assert.Equal(remove, AppPage.Acts(Row(true), Held("g1", "oauth", new GrantAction("sign_in_again", "Sign in again", "approve", null), remove), true, true).Ending);
        Assert.Null(AppPage.Acts(Row(true), Held("g1"), true, true).Ending);
    }

    /// <summary>Nothing is offered to somebody who doesn't manage it, nor on one that this PC didn't read, or read as another.</summary>
    [Fact]
    public void A_row_that_isnt_theirs_or_wasnt_read_offers_nothing()
    {
        var nothing = new RowActs(RowSignIn.None, false, false, null);
        Assert.Equal(nothing, AppPage.Acts(Row(true), Held("g1"), false, true));
        Assert.Equal(nothing, AppPage.Acts(Row(true), null, true, true));
        Assert.Equal(nothing, AppPage.Acts(Row(true), Held("g2"), true, true));
    }

    static PlanqueGrant Read(string id, string agent, string status = "connected", string entry = "connector:p:gmail") =>
        new(id, status, "", "", new GrantRequest("gmail", agent, []), []) { Entry = entry, Account = agent + "@acme.example", StatusWords = status };

    static string Say(AppPageRows rows) => string.Join(" | ", string.Join(", ", rows.Tafs.Select(t => t.Name + " " + string.Join("+", t.Connections.Select(c => c.Grant)))),
        string.Join(", ", rows.Unfinished.Select(u => u.Taf + " " + u.Grant)), string.Join(", ", rows.Removed.Select(g => g.Id)), string.Join(", ", rows.Others.Select(g => g.Id)));

    /// <summary>What tafs cloud left out (a removed taf's, one that nobody here can name) still stands on the page, and nothing stands twice.</summary>
    [Fact]
    public void Every_connection_this_PC_read_stands_once()
    {
        PlanqueGrant[] read = [Read("g1", "a1"), Read("g2", "a2"), Read("g3", "a3"), Read("g4", "a4", "pending"), Read("g5", "a1"), Read("g6", "gone"), Read("g7", "who"),
            Read("g8", "a1", entry: "stripe@1"), Read("g9", "a1", "disconnected")];
        Assert.Equal("Follow-ups g1+g5, Research g2, Inbox g3 | Shopping g4 | g6 | g7", Say(AppPage.Rows(App(Four), read, _ => "never asked", ["gone"])));
        // Nothing read here: what tafs cloud sent stands all the same.
        Assert.Equal("Follow-ups g1+g5, Research g2, Inbox g3 | Shopping g4 |  | ", Say(AppPage.Rows(App(Four), [], _ => null, [])));
    }

    /// <summary>
    /// Attack: a connection that no taf keeps stands nameless, so nobody knows what to end. tafs cloud's <c>others</c> names it by who asked
    /// for it and says where it stands; one it doesn't name still stands, as read here; one that doesn't read is left out alone.
    /// </summary>
    [Fact]
    public void A_connection_no_taf_keeps_is_named_as_tafs_cloud_names_it()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract("connect-apps-removed.json")));
        var stripe = ConnectAppsScreen.Read(file.RootElement.GetProperty("answer").GetRawText()).Apps.Single(a => a.Entry == "stripe@3");
        Assert.Equal([new OtherConnection("g-coach-stripe", "Deposit links", "Waiting for your approval")], stripe.Others);
        var named = AppPage.Other(stripe, Read("g-coach-stripe", "setup-coach", "pending", "stripe@3"));
        Assert.Equal(("Deposit links", "Waiting for your approval"), (named.Taf, named.Standing));
        var nameless = AppPage.Other(stripe, Read("g-else", "who", "pending", "stripe@3"));
        Assert.Equal(("", "pending"), (nameless.Taf, nameless.Standing));
        Assert.Equal(["g"], App("\"others\":[{\"grant\":\"g\"},{\"used_by\":\"x\"},7,{\"grant\":\"g\",\"used_by\":\"twice\"}]").Others.Select(o => o.Grant));
    }

    /// <summary>With no list from tafs cloud the page is made of what this PC read, those signed out first, and says no less.</summary>
    [Fact]
    public void With_no_list_the_page_is_made_of_what_was_read_here()
    {
        PlanqueGrant[] read = [Read("g1", "Rae"), Read("g2", "Bo", "needs_reconnect"), Read("g3", "Rae", "pending"), Read("g4", "Rae", "approved"), Read("g5", "gone"), Read("g6", "who")];
        var rows = AppPage.Rows(App("\"title\":\"Gmail\""), read, g => g.Request.Agent is "gone" or "who" ? null : g.Request.Agent, ["gone"]);
        Assert.Equal("Bo g2, Rae g1 | Rae g3, Rae g4 | g5 | g6", Say(rows));
        Assert.Equal(new AppConnection("g2", "Bo", "Bo") { Account = "Bo@acme.example", Standing = "needs_reconnect", NeedsYou = true }, rows.Tafs[0].Connections[0]);
        // One that no taf here can name is signed in again from its own row as well, by whoever manages it.
        var other = AppPage.ReadHere(App("\"title\":\"Gmail\""), Read("g6", "who", "needs_reconnect"), "");
        Assert.Equal(RowSignIn.AtVendor, AppPage.Acts(other, Read("g6", "who", "needs_reconnect"), manages: true, signsInHere: true).SignIn);
        Assert.Contains("rows.Others.Select(g => Row(AppPage.Other(app, g), null))", RepoFiles.Read("src/Tafs.App/AppConnectionsPage.xaml.cs"));
        // An empty list is tafs cloud's word that there's none: nothing is worked out in its place.
        Assert.Equal(" |  |  | g1", Say(AppPage.Rows(App("\"connections\":[]"), [Read("g1", "Rae")], g => g.Request.Agent, [])));
    }

    /// <summary>
    /// Attack: an app was signed in elsewhere, or a Chrome paired from here, and the page that stands open says what was so before. Whatever
    /// reads the list hands the open page what it read, and the Chromes are read again once the window that pairs them is closed.
    /// </summary>
    [Fact]
    public void The_page_that_stands_open_takes_what_was_read()
    {
        var page = RepoFiles.Read("src/Tafs.App/ConnectAppsPage.xaml.cs").Replace("\r\n", "\n");
        Assert.Equal(2, page.Split("        Follow();\n        OpenFirst();").Length - 1);
        Assert.Contains("page.Take(OpeningOf(app, calls!))", page);
        Assert.Contains("screen.Take(ScreenOf(app, screen.IsFirst))", page);
        Assert.Contains("            await window();\n            await ReadChromesAsync();", page);
        // Opened for one more taf, the way to connect it isn't taken away as the connections come; and a page with none left isn't kept.
        Assert.Contains("case ConnectScreenPage { Untouched: true, IsFirst: true } when has: Open(app, picked); break;", page);
        Assert.Contains("case AppConnectionsPage { Idle: true }: Open(app, picked); break;", page);
        Assert.Contains("if (BrowserOf(key) is { } now) browser.Take(now);", page);
        Assert.Contains("if (busy is not null) return;", RepoFiles.Read("src/Tafs.App/BrowserPage.xaml.cs"));
        // By keyboard alone: into the page that took the list's place, and back to the row it was opened from.
        Assert.Contains("if (List.Visibility == Visibility.Collapsed) KeptFocus.Into(Page);", page);
        Assert.Contains("if (inPlace) KeptFocus.Into(List, row);", page);
        Assert.Contains("if (KeptFocus.In(Page) is not null) KeptFocus.Into(Page);\n        Page.Navigate(page, with);", page);
        // Never over something that's under way there.
        Assert.Contains("if (busy is not null) return;", RepoFiles.Read("src/Tafs.App/AppConnectionsPage.xaml.cs"));
        Assert.Contains("if (starting is not null) return;", RepoFiles.Read("src/Tafs.App/ConnectScreenPage.xaml.cs"));
    }

    static readonly WordBook English = WordBook.Load(SharedFiles.Strings, "en");

    /// <summary>The row says one thing: who needs you before who uses it, and how it connects only while nobody uses it.</summary>
    [Theory]
    [InlineData("""{"entry":"e","state":"needs_reconnect","used_by":[{"name":"Rae"},{"name":"Bo"}],"needs":{"n":2,"words":"2 tafs need you to sign in"}}""", "2 tafs need you to sign in", true)]
    [InlineData("""{"entry":"e","state":"connected","used_by":[{"name":"Rae"},{"name":"Bo"}],"needs":{"n":1,"words":"Rae needs you to sign in"}}""", "Rae needs you to sign in", true)]
    [InlineData("""{"entry":"e","state":"needs_reconnect","used_by":[{"name":"Rae"}]}""", "Sign in again", true)]
    [InlineData("""{"entry":"e","state":"connected","used_by":[{"name":"Rae"},{"name":"Bo"}]}""", "Used by Rae and Bo", false)]
    [InlineData("""{"entry":"e","state":"connected"}""", "Connected", false)]
    [InlineData("""{"entry":"e","state":"available","how":"oauth","line":"Sign in"}""", "Sign in", false)]
    [InlineData("""{"entry":"e","state":"available","how":"key"}""", "Key", false)]
    [InlineData("""{"entry":"e","state":"needs_setup","words":"We're setting this one up."}""", "We're setting this one up.", false)]
    public void A_row_says_one_thing(string app, string words, bool needsYou) =>
        Assert.Equal(new AppLine(words, needsYou), AppPage.RowLine(English, ConnectAppsScreen.Read("{\"apps\":[" + app + "]}").Apps[0]));

    /// <summary>A taf with two accounts is one taf, and how they connect is said once for all that connect the same way.</summary>
    [Fact]
    public void Its_page_counts_a_taf_once_and_says_each_way_once()
    {
        string One(string grant, string taf, string how, string holder) =>
            $$$"""{"grant":"{{{grant}}}","taf":{"id":"{{{taf}}}","name":"{{{taf}}}"},"route":{"how":"{{{how}}}","holder_words":"{{{holder}}}"}}""";
        var app = App("\"connections\":[" + string.Join(",", One("g1", "Rae", "oauth", "Composio holds it"), One("g2", "Rae", "oauth", "Composio holds it"),
            One("g3", "Bo", "key", "tafs keeps it encrypted")) + "]");
        Assert.Equal(new AppLine("Used by 2 tafs", false), AppPage.Head(English, app));
        Assert.Equal(["Sign-in · Composio holds it", "Key · tafs keeps it encrypted"], AppPage.Ways(English, app));
        Assert.Equal(new AppLine("2 tafs need you to sign in", true), AppPage.Head(English, App(Four)));
        Assert.Empty(AppPage.Ways(English, App("\"title\":\"Gmail\"")));
    }

    /// <summary>By tafs cloud's own sample: each site once, with its tafs and their own sign-in's health.</summary>
    [Fact]
    public void The_cloud_browsers_sites_are_read_as_tafs_cloud_sends_them()
    {
        var list = ConnectAppsScreen.Read(ContractFile.Answer(SharedFiles.Contract("connect-apps-saved-sign-ins.json")).GetRawText());
        // A site nobody could check says nothing of its health, and nobody needs to sign in there.
        Assert.Equal(["portal.example needs_you_soon Rae needs you to sign in", "shop.example stopped Rae needs you to sign in", "news.example - -"],
            list.CloudSites.Select(s => $"{s.Site} {Assert.Single(s.Tafs).Health?.State ?? "-"} {s.Needs?.Words ?? "-"}"));
        Assert.All(list.CloudSites, s => Assert.Equal(("Rae", "grt_cloud", "Rae"), (s.Tafs[0].Name, s.Tafs[0].Grant, s.TafsWords)));
        Assert.Equal(list.CloudSites, ConnectAppsScreen.More(list, ConnectAppsScreen.Read("""{"apps":[]}""")).CloudSites);
    }

    /// <summary>A site that nobody could check says nothing of a health, and one whose tafs can't be read isn't a site of nobody's.</summary>
    [Fact]
    public void A_site_with_nothing_to_say_says_nothing()
    {
        var list = ConnectAppsScreen.Read("""
            {"cloud_sites":[{"site":"a.example","tafs":[{"id":"t1","name":"Rae","grant":"g1"},{"id":"t2","name":"Bo"}],"tafs_words":"Rae"},{"site":"b.example","tafs":[]},{"tafs":[{"id":"t1","name":"Rae","grant":"g1"}]}]}
            """);
        var site = Assert.Single(list.CloudSites);
        Assert.Equal([new Tafs.Core.Taf.SiteTaf("t1", "Rae", "g1", null)], site.Tafs);
        Assert.Null(site.Needs);
    }
}
