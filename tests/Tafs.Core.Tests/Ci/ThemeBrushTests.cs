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
    public void A_page_drawing_themed_brushes_redraws_when_its_theme_changes(string file, string redraw) =>
        Assert.Contains(redraw, RepoFiles.Read(file));
}
