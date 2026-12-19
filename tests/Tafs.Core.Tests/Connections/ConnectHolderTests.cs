using Tafs.Core.Connections;

namespace Tafs.Core.Tests.Connections;

/// <summary>
/// Who keeps a connection's sign-in or key (2.8, custody served): tafs cloud's <c>connections[].route.holder_words</c>, drawn
/// under the connection as the iPad's <c>holderLine</c>, by grant, visible, and nothing where tafs cloud names nobody.
/// </summary>
[Part("connections")]
public class ConnectHolderTests
{
    static ConnectApp App(string connections, string entry = "connector:composio:gmail", string app = "gmail") =>
        ConnectAppsScreen.Read("{\"apps\":[{\"entry\":\"" + entry + "\",\"app\":\"" + app + "\",\"state\":\"connected\",\"connections\":["
            + connections + "]}]}").Apps[0];

    static string Conn(string grant, string route) =>
        "{\"grant\":\"" + grant + "\",\"taf\":{\"id\":\"t1\",\"name\":\"Rae\"},\"route\":" + route + ",\"health\":{\"status\":\"connected\"}}";

    [Fact]
    public void EachConnectionSaysWhoKeepsItInTafsCloudsWords()
    {
        var app = App(Conn("g1", "{\"entry\":\"connector:composio:gmail\",\"how\":\"oauth\",\"holder\":\"composio\",\"holder_words\":\"Composio holds it\"}")
            + "," + Conn("g2", "{\"entry\":\"gmail@1\",\"how\":\"oauth\",\"holder\":\"tafs\",\"holder_words\":\"tafs keeps it encrypted\"}"));
        Assert.Equal("Composio holds it", AppConnections.Holder(app, "g1"));
        Assert.Equal("tafs keeps it encrypted", AppConnections.Holder(app, "g2"));
        Assert.Null(AppConnections.Holder(app, "g3"));
    }

    /// <summary>Never a guess: no words, words that draw nothing, or a holder named without words, say nothing.</summary>
    [Fact]
    public void NobodyNamedSaysNothing()
    {
        var app = App(string.Join(",",
            Conn("none", "{\"entry\":\"e\",\"holder\":\"composio\"}"),
            Conn("blank", "{\"entry\":\"e\",\"holder_words\":\"  \"}"),
            Conn("hidden", "{\"entry\":\"e\",\"holder_words\":\"\\u200b\\u2066\\u2069\"}"),
            Conn("number", "{\"entry\":\"e\",\"holder_words\":7}"),
            Conn("noroute", "\"composio\""),
            "{\"taf\":{\"id\":\"t1\"},\"route\":{\"holder_words\":\"Composio holds it\"}}"));
        Assert.Empty(app.Holders);
        Assert.Empty(App("").Holders);
        Assert.Empty(ConnectAppsScreen.Read("{\"apps\":[{\"entry\":\"x\"}]}").Apps[0].Holders);
    }

    /// <summary>Drawn visible: no direction characters, controls as spaces, trimmed. The first a grant is named with stands.</summary>
    [Fact]
    public void TheWordsAreDrawnVisibleAndTheFirstStands()
    {
        var app = App(Conn("g1", "{\"entry\":\"e\",\"holder_words\":\" \\u202eComposio\\nholds it \"}")
            + "," + Conn("g1", "{\"entry\":\"e\",\"holder_words\":\"Someone else\"}"));
        Assert.Equal("Composio holds it", AppConnections.Holder(app, "g1"));
    }

    /// <summary>Across pages, the row keeps every connection's holder both pages named.</summary>
    [Fact]
    public void APageMergedKeepsBothPagesHolders()
    {
        var first = App(Conn("g1", "{\"entry\":\"connector:composio:gmail\",\"holder_words\":\"Composio holds it\"}"));
        var second = App(Conn("g2", "{\"entry\":\"gmail@1\",\"holder_words\":\"tafs keeps it encrypted\"}"), entry: "gmail@1");
        var row = Assert.Single(ConnectAppsScreen.Merged([first], [second]));
        Assert.Equal("Composio holds it", AppConnections.Holder(row, "g1"));
        Assert.Equal("tafs keeps it encrypted", AppConnections.Holder(row, "g2"));
    }

    /// <summary>Both of a connection's rows draw it, under the name and before its status, as the iPad's.</summary>
    [Fact]
    public void BothRowsDrawIt()
    {
        var page = File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", "AppConnectionsPage.xaml.cs"));
        Assert.Equal(2, page.Split("AddHolder(lines, ").Length - 1);
        Assert.Contains("AutomationProperties.SetAutomationId(said, \"connect.holder.\" + g.Id);", page);
        var row = page.IndexOf("AddHolder(lines, opening.App, g);", StringComparison.Ordinal);
        Assert.True(row > 0 && row < page.IndexOf("if (g.StatusWords is { Length: > 0 } status)", row, StringComparison.Ordinal));
        var planque = page.IndexOf("AddHolder(lines, app, g);", StringComparison.Ordinal);
        Assert.True(planque > 0 && planque < page.IndexOf("if (g.Health is { } health)", planque, StringComparison.Ordinal));
    }
}
