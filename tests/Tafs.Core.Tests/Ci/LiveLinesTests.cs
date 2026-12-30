using System.Text.RegularExpressions;

namespace Tafs.Core.Tests.Ci;

/// <summary>
/// Every line that says itself as it changes is marked through <c>LiveLine</c>, the one place that tells a screen reader it
/// changed. A live setting set anywhere else says how to read a line and never that it changed, so nothing was heard: the
/// app set it on twenty lines, and raised nothing for any of them. <c>LiveLine</c> takes a text or an info bar alone, so a
/// panel or a border, which has no automation peer, can't be marked at all.
/// </summary>
[Part("ci")]
public class LiveLinesTests
{
    static readonly Regex Set = new(@"AutomationProperties\.(?:SetLiveSetting\(|LiveSetting\s*=)");

    /// <summary>Where a file sets a live setting itself, in code or in markup, by line.</summary>
    internal static IEnumerable<string> SetAside(string name, string text)
    {
        if (name == "LiveLine.cs") yield break;
        foreach (Match m in Set.Matches(text)) yield return $"{name}:{text[..m.Index].Count(c => c == '\n') + 1}";
    }

    [Fact]
    public void Every_live_line_is_marked_where_its_change_is_said()
    {
        var app = Path.Combine(RepoFiles.Root, "src", "Tafs.App");
        var found = Directory.EnumerateFiles(app, "*.*", SearchOption.TopDirectoryOnly)
            .Where(f => f.EndsWith(".xaml") || f.EndsWith(".cs"))
            .SelectMany(f => SetAside(Path.GetFileName(f), File.ReadAllText(f)))
            .ToList();
        Assert.True(found.Count == 0, "live settings set apart from LiveLine, whose change no screen reader is told of: " + string.Join(", ", found));
        var live = File.ReadAllText(Path.Combine(app, "LiveLine.cs"));
        Assert.Contains("RaiseNotificationEvent", live);
        // What's said, and when, is the core's rule, each condition tested there (LiveLineRuleTests).
        Assert.Contains("if (!LiveLineRule.Heard(", live);
    }

    [Fact]
    public void A_live_setting_set_apart_is_found_in_code_and_in_markup()
    {
        Assert.Single(SetAside("A.cs", "var said = Words(x);\nAutomationProperties.SetLiveSetting(said, Polite);"));
        Assert.Single(SetAside("A.xaml", "<TextBlock x:Name=\"N\"\n  AutomationProperties.LiveSetting=\"Polite\" />"));
        Assert.Empty(SetAside("A.cs", "var said = LiveLine.Say(Words(x));"));
        Assert.Empty(SetAside("LiveLine.cs", "AutomationProperties.SetLiveSetting(element, how);"));
    }
}
