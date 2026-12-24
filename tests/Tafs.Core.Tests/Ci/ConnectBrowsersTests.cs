namespace Tafs.Core.Tests.Ci;

/// <summary>
/// Connect apps' Browsers section, as the Connect apps mockup groups it and Linux draws it: its heading and line, the two ways,
/// and each saved sign-in set in under the cloud browser's way, before Yours. The page draws it in code
/// (<c>ConnectAppsPage.ShowBrowsers</c>), so its source is read here; CI's <c>connect-browsers</c> screenshots show it.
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

    [Fact]
    public void Browsers_comes_first_with_its_heading_and_line_then_yours()
    {
        var title = Xaml.IndexOf("x:Name=\"BrowsersTitle\"", StringComparison.Ordinal);
        var line = Xaml.IndexOf("x:Name=\"BrowsersLine\"", StringComparison.Ordinal);
        var ways = Xaml.IndexOf("x:Name=\"WaysPanel\"", StringComparison.Ordinal);
        var yours = Xaml.IndexOf("x:Name=\"YoursTitle\"", StringComparison.Ordinal);
        Assert.True(title >= 0 && title < line && line < ways && ways < yours, "Browsers' heading, its line, its panel, then Yours");
        // No second panel of sites: they're in the browsers' panel.
        Assert.DoesNotContain("x:Name=\"SavedPanel\"", Xaml);
        Assert.Contains("BrowsersTitle.Text = w.Get(\"connect.v2.browsers\");", Code);
        Assert.Contains("BrowsersLine.Text = w.Get(\"connect.v2.browsers_subtitle\");", Code);
    }

    [Fact]
    public void Each_saved_sign_in_sits_once_under_the_cloud_browser_set_in_and_none_is_dropped()
    {
        var show = Body(Code, "void ShowBrowsers()");
        // The sites go in the ways' panel, under the cloud way, or after the ways when none was sent.
        Assert.Contains("var after = Tafs.Core.Taf.BrowserWays.SignInsAfter(ways);", show);
        Assert.Contains("foreach (var sign in saved) Ways.Children.Add(SavedSignInRow(sign));", show);
        var row = show.IndexOf("Ways.Children.Add(row);", StringComparison.Ordinal);
        var under = show.IndexOf("if (after == i) SignedIn();", StringComparison.Ordinal);
        var loopEnd = show.IndexOf("if (after is null) SignedIn();", StringComparison.Ordinal);
        Assert.True(row >= 0 && row < under && under < loopEnd, "each sign-in under its way, then after the ways when no cloud way came");
        Assert.Equal(2, show.Split("SignedIn();").Length - 1);
        // Browsers shows for a way or a site alone.
        Assert.Contains("BrowsersTitle.Visibility = BrowsersLine.Visibility = WaysPanel.Visibility = Seen(ways.Count > 0 || saved.Count > 0);", show);
        // Set in under its browser, as Linux's 40.
        var sign = Body(Code, "FrameworkElement SavedSignInRow(Tafs.Core.Taf.SavedSignIn sign)");
        Assert.Contains("row.Margin = new Thickness(40, 0, 0, 0);\n        return row;", sign.Replace("\r\n", "\n"));
        // Every redraw is the whole section, so a site is never drawn twice or left behind.
        Assert.DoesNotContain("ShowSavedSignIns", Code);
        Assert.DoesNotContain("ShowWays", Code);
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
