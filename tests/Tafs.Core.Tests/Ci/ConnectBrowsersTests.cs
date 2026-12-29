namespace Tafs.Core.Tests.Ci;

/// <summary>
/// Connect apps' tabs and what stands beside the list, which the page draws in code (<c>ConnectAppsPage</c>), so its source is read here;
/// CI's <c>connect-browsers</c> screenshots show it.
/// </summary>
[Part("ci")]
public class ConnectBrowsersTests
{
    static readonly string Code = RepoFiles.Read("src/Tafs.App/ConnectAppsPage.xaml.cs");
    static readonly string Xaml = RepoFiles.Read("src/Tafs.App/ConnectAppsPage.xaml");

    static string Body(string code, string signature)
    {
        var at = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(at >= 0, signature);
        var open = code.IndexOf('{', at);
        var depth = 0;
        for (var i = open; i < code.Length; i++)
        {
            if (code[i] == '{') depth++;
            else if (code[i] == '}' && --depth == 0) return code[open..(i + 1)];
        }
        throw new InvalidOperationException(signature);
    }

    /// <summary>Each tab holds one thing: the apps stand in theirs, the browsers in theirs, and All has both, each under its heading.</summary>
    [Fact]
    public void Each_tab_shows_its_own_part()
    {
        var browsers = Xaml.IndexOf("x:Name=\"Browsers\"", StringComparison.Ordinal);
        var apps = Xaml.IndexOf("x:Name=\"Apps\"", StringComparison.Ordinal);
        Assert.True(browsers >= 0 && browsers < apps);
        Assert.Contains("ConnectTab tab = ConnectTab.Apps;", Code);
        var tabs = Body(Code, "void ShowTabs()");
        Assert.Contains("Apps.Visibility = Seen(ConnectLayout.HasApps(tab));", tabs);
        Assert.Contains("ShowBrowsers();", tabs);
        Assert.Contains("HeadingLine.Text = ConnectLayout.Line(w, tab);", tabs);
    }

    /// <summary>The live view of a run is reached from the cloud browser's page alone: it can't go with a redraw.</summary>
    [Fact]
    public void Watch_the_run_stays_in_reach()
    {
        Assert.Contains("watch(taf.Grant)", RepoFiles.Read("src/Tafs.App/BrowserPage.xaml.cs"));
        Assert.Contains("opening?.SignIn, opening?.Watch,", Body(Code, "BrowserOpening? BrowserOf(string key)"));
        Assert.Contains("Watch = sample ? null : grant => OpenRunWatch(grant),", RepoFiles.Read("src/Tafs.App/MainWindow.xaml.cs"));
    }

    /// <summary>A Chrome that was unpaired meanwhile has no page any more, and a list of Chromes that didn't come isn't "no Chrome".</summary>
    [Fact]
    public void A_chrome_thats_gone_has_no_page_and_an_unread_list_says_nothing()
    {
        Assert.Contains("if (chrome is null && key != Cloud) return null;", Body(Code, "BrowserOpening? BrowserOf(string key)"));
        Assert.Contains("else if (browser.Idle) Close();", Body(Code, "void Follow()"));
        Assert.Contains("if (opening != mine || read is null) return;", Body(Code, "async Task ReadChromesAsync()"));
    }

    /// <summary>The list and the account's connections are on their way together, and each is drawn as it comes: neither waits for the other.</summary>
    [Fact]
    public void Its_list_and_the_connections_are_asked_for_at_once()
    {
        var read = Body(Code, "async Task ReadAsync(string q)");
        int At(string what) => read.IndexOf(what, StringComparison.Ordinal) is >= 0 and var at ? at : throw new Xunit.Sdk.XunitException(what);
        Assert.True(At("var connections = ReadGrantsAsync(mine);") < At("var answer = await read("));
        Assert.True(At("Show(ConnectAppsScreen.Read(json.GetRawText()));") < At("await connections;"));
        Assert.DoesNotContain("await calls.Grants()", read);
        Assert.Contains("(grants, grantsRead) = (read, true);", Body(Code, "async Task ReadGrantsAsync(int mine)"));
        Assert.Contains("if (shown is not null) Show(shown);", Body(Code, "async Task ReadGrantsAsync(int mine)"));
    }

    [Fact]
    public void Its_card_takes_every_brush_from_the_theme_it_shows_and_is_drawn_again_when_it_changes()
    {
        // The app-level entry is the default theme's: in dark it drew dark ink on the dark card (connect-browsers-*-dark.png).
        Assert.DoesNotContain("Media.Brush)Application.Current.Resources", Code);
        Assert.DoesNotContain("(Brush)Application.Current.Resources", Code);
        Assert.Contains("Microsoft.UI.Xaml.Media.Brush Look(string key) => ChatViews.ThemeBrush(ActualTheme, key);", Code);
        Assert.Contains("Foreground = Look(ink),", Code);
        Assert.Contains("ActualThemeChanged += (_, _) => ShowBrowsers();", Body(Code, "public ConnectAppsPage()"));
    }
}
