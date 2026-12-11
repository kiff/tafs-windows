using System.Text.RegularExpressions;

namespace Tafs.Core.Tests.Ci;

/// <summary>
/// A brush that Theme.xaml gives a light and a dark value is taken in the drawing page's theme (<c>ChatViews.ThemeBrush</c> or a
/// page's own <c>ThemeBrush</c>), never by <c>Application.Current.Resources[key]</c>, which answers in the app's theme: a dark page
/// over a light Windows drew those parts light. The pages that draw them redraw on <c>ActualThemeChanged</c>. The app builds only
/// on Windows, so its source is read here.
/// </summary>
[Part("ci")]
public class ThemeBrushTests
{
    static IReadOnlySet<string> ThemedKeys()
    {
        var theme = RepoFiles.Read("src/Tafs.App/Theme.xaml");
        return Regex.Matches(theme, "<SolidColorBrush x:Key=\"(Tafs[A-Za-z]+)\"").Select(m => m.Groups[1].Value)
            .GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
    }

    [Fact]
    public void No_page_takes_a_themed_brush_in_the_apps_theme()
    {
        var themed = ThemedKeys();
        Assert.Contains("TafsDim", themed);
        Assert.DoesNotContain("TafsAmber", themed);
        var found = new List<string>();
        foreach (var file in Directory.GetFiles(Path.Combine(RepoFiles.Root, "src", "Tafs.App"), "*.cs"))
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"Application\.Current\.Resources\[""(Tafs[A-Za-z]+)""\]"))
                if (themed.Contains(m.Groups[1].Value))
                    found.Add($"{Path.GetFileName(file)}: {m.Groups[1].Value}");
        Assert.Empty(found);
    }

    [Theory]
    [InlineData("src/Tafs.App/AccountPage.xaml.cs", "ActualThemeChanged += (_, _) => Show();")]
    [InlineData("src/Tafs.App/OverviewPage.xaml.cs", "ActualThemeChanged += (_, _) => DrawReady();")]
    [InlineData("src/Tafs.App/DevicesPage.xaml.cs", "if (shownDevices is { } d) Show(d);")]
    [InlineData("src/Tafs.App/DevicesPage.xaml.cs", "if (shownPasskeys is { } p) ShowPasskeys(p);")]
    // A taf's chat: its answers and the voice's words were dark ink on a dark page until it drew again.
    [InlineData("src/Tafs.App/TafPage.xaml.cs", "if (tab == TafTab.Chat) ShowChat();")]
    // An item open over a taf's page: its sheet stayed light on a dark page.
    [InlineData("src/Tafs.App/TafPage.xaml.cs", "if (openCard is { } open) OpenItem(open);")]
    [InlineData("src/Tafs.App/FilesPage.xaml.cs", "ActualThemeChanged += (_, _) => { ShowList(); ShowDetail(); };")]
    [InlineData("src/Tafs.App/CalendarPage.xaml.cs", "ActualThemeChanged += (_, _) => Show();")]
    [InlineData("src/Tafs.App/UsagePage.xaml.cs", "ActualThemeChanged += (_, _) => ShowKiff();")]
    public void A_page_drawing_themed_brushes_redraws_when_its_theme_changes(string file, string redraw) =>
        Assert.Contains(redraw, RepoFiles.Read(file));

    /// <summary>
    /// A page that draws in its own theme (<c>ThemeBrush(ActualTheme, …)</c>) redraws when that theme changes, in one of its
    /// files: Files, Calendar and Usage didn't, and a dark screenshot drew Files' panels light under light ink.
    /// </summary>
    [Fact]
    public void Every_page_drawing_in_its_own_theme_redraws_when_it_changes()
    {
        var files = Directory.GetFiles(Path.Combine(RepoFiles.Root, "src", "Tafs.App"), "*.cs");
        static string Page(string file) => Path.GetFileName(file).Split('.')[0];
        var redraws = files.Where(f => File.ReadAllText(f).Contains("ActualThemeChanged +=")).Select(Page).ToHashSet();
        var drawing = files.Where(f => Regex.IsMatch(File.ReadAllText(f), @"ThemeBrush\(\s*ActualTheme\b")).Select(Page).Distinct().ToList();
        Assert.Contains("TafPage", drawing);
        Assert.Empty(drawing.Where(p => !redraws.Contains(p)));
    }

    /// <summary>
    /// A taf's whole Activity draws again, not only its item cards: a door's threads drew light panels on a dark page when the
    /// taf had no items.
    /// </summary>
    [Fact]
    public void A_taf_draws_its_whole_activity_again_when_its_theme_changes() =>
        Assert.Contains("ActualThemeChanged += (_, _) =>\n        {\n            ShowWork();",
            RepoFiles.Read("src/Tafs.App/TafPage.xaml.cs").Replace("\r\n", "\n"));

    /// <summary>
    /// A taf's page draws again the tab that's shown: its Card tab (the Versions' badge) and Setup tab (a door's knocks, a door
    /// from another application) kept their old theme.
    /// </summary>
    [Theory]
    [InlineData("if (tab == TafTab.Chat) ShowChat();")]
    [InlineData("if (tab == TafTab.Card) ShowCards();")]
    [InlineData("if (tab == TafTab.Setup) ShowSetup();")]
    public void A_taf_draws_the_tab_shown_again_when_its_theme_changes(string redraw)
    {
        var code = RepoFiles.Read("src/Tafs.App/TafPage.xaml.cs").Replace("\r\n", "\n");
        var at = code.IndexOf("ActualThemeChanged += (_, _) =>", StringComparison.Ordinal);
        Assert.True(at >= 0);
        Assert.Contains(redraw, code[at..code.IndexOf("\n        };", at, StringComparison.Ordinal)]);
    }

    static string Body(string file, string signature)
    {
        var code = RepoFiles.Read(file).Replace("\r\n", "\n");
        var at = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(at >= 0, signature);
        return code[at..code.IndexOf("\n    }\n", at, StringComparison.Ordinal)];
    }

    /// <summary>A redraw only helps if the page draws in the theme it now has, and still holds what it drew.</summary>
    [Theory]
    [InlineData("src/Tafs.App/AccountPage.xaml.cs", "    void Show()\n", "rowTheme = ActualTheme;")]
    [InlineData("src/Tafs.App/DevicesPage.xaml.cs", "void Show(IReadOnlyList<Device> devices)", "shownDevices = devices;")]
    [InlineData("src/Tafs.App/DevicesPage.xaml.cs", "void ShowPasskeys(IReadOnlyList<AccountPasskey> passkeys)", "shownPasskeys = passkeys;")]
    [InlineData("src/Tafs.App/TafPage.Items.cs", "    void OpenItem(ItemCard card)\n", "itemsTheme = ActualTheme;")]
    [InlineData("src/Tafs.App/TafPage.Items.cs", "    void OpenItem(ItemCard card)\n", "openCard = card;")]
    public void A_redraw_takes_the_pages_theme_and_keeps_what_it_drew(string file, string signature, string line) =>
        Assert.Contains(line, Body(file, signature));

    [Fact]
    public void No_themed_brush_is_taken_in_a_fixed_theme()
    {
        var found = new List<string>();
        foreach (var file in Directory.GetFiles(Path.Combine(RepoFiles.Root, "src", "Tafs.App"), "*.cs"))
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"ThemeBrush\(\s*(Microsoft\.UI\.Xaml\.)?ElementTheme\.[A-Za-z]+"))
                found.Add($"{Path.GetFileName(file)}: {m.Value}");
        Assert.Empty(found);
    }
}
