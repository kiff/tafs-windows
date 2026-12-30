using System.Text.RegularExpressions;

namespace Tafs.Core.Tests.Ci;

/// <summary>
/// A line that says itself as it changes (a live setting) is set on the text it says. A panel or a border has no automation
/// peer, so a screen reader never hears what's set on one: Coach's live line at work, and the no-internet line of Coach's
/// panel and of a taf's chat, carried theirs on a StackPanel and a Border, and nothing was read out.
/// </summary>
[Part("ci")]
public class LiveLinesTests
{
    static readonly Regex Peerless = new(@"^new\s+(?:StackPanel|Grid|Canvas|RelativePanel|Border)\b");
    static readonly Regex InCode = new(@"AutomationProperties\.SetLiveSetting\((\w+),");
    static readonly Regex InMarkup = new(@"<(StackPanel|Grid|Canvas|RelativePanel|Border)\b[^>]*AutomationProperties\.LiveSetting=", RegexOptions.Singleline);

    /// <summary>Where a file sets a live setting on a panel or a border, in code or in its markup.</summary>
    internal static IEnumerable<string> OnPanels(string name, string text)
    {
        if (name.EndsWith(".xaml"))
        {
            foreach (Match m in InMarkup.Matches(text))
                // The element opened last before the setting: the one it's on.
                if (!Regex.IsMatch(m.Value[1..], @"<\w")) yield return $"{name}:{text[..m.Index].Count(c => c == '\n') + 1}";
            yield break;
        }
        foreach (Match m in InCode.Matches(text))
        {
            // What the name was made as last, above the call: a file can use one name for a panel in one view and a line in another.
            var made = Regex.Matches(text[..m.Index], $@"\b{Regex.Escape(m.Groups[1].Value)}\s*=(?!=)\s*(.*)").LastOrDefault();
            if (made is not null && Peerless.IsMatch(made.Groups[1].Value)) yield return $"{name}:{text[..m.Index].Count(c => c == '\n') + 1}";
        }
    }

    [Fact]
    public void Every_live_setting_is_on_the_text_it_says()
    {
        var app = Path.Combine(RepoFiles.Root, "src", "Tafs.App");
        var found = Directory.EnumerateFiles(app, "*.*", SearchOption.TopDirectoryOnly)
            .Where(f => f.EndsWith(".xaml") || f.EndsWith(".cs"))
            .SelectMany(f => OnPanels(Path.GetFileName(f), File.ReadAllText(f)))
            .ToList();
        Assert.True(found.Count == 0, "live settings on a panel or a border, which no screen reader hears: " + string.Join(", ", found));
    }

    [Fact]
    public void A_live_setting_on_a_panel_is_found_in_code_and_in_markup()
    {
        Assert.Single(OnPanels("A.cs", "var row = new StackPanel();\nAutomationProperties.SetLiveSetting(row, Polite);"));
        Assert.Empty(OnPanels("A.cs", "var row = new StackPanel();\nvar said = Words(x);\nAutomationProperties.SetLiveSetting(said, Polite);"));
        // One name, a panel in one view and a line in the next: what it was made as last, above the call, counts.
        Assert.Empty(OnPanels("A.cs", "var said = new StackPanel();\n}\nvoid B() {\nvar said = Words(x);\nAutomationProperties.SetLiveSetting(said, Polite);"));
        Assert.Single(OnPanels("A.cs", "var said = Words(x);\n}\nvoid B() {\nvar said = new Border();\nAutomationProperties.SetLiveSetting(said, Polite);"));
        Assert.Single(OnPanels("A.xaml", "<Border x:Name=\"N\"\n  AutomationProperties.LiveSetting=\"Polite\">\n  <TextBlock />\n</Border>"));
        Assert.Empty(OnPanels("A.xaml", "<Border x:Name=\"N\">\n  <TextBlock AutomationProperties.LiveSetting=\"Polite\" />\n</Border>"));
    }
}
