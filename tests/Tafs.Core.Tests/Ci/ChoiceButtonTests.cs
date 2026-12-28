using System.Text.RegularExpressions;

namespace Tafs.Core.Tests.Ci;

/// <summary>
/// Of several choices, the one that stands is said to a screen reader by Windows' own pattern (the app's ChoiceButton), and Narrator has the
/// word for it in its own language. A status of ours is read out as it's written: "selected", in English, whatever the person's language.
/// </summary>
[Part("ci")]
public partial class ChoiceButtonTests
{
    [GeneratedRegex("""Tafs(Segment|Chip|Day)Chosen"|"TafsMonth" \+""")]
    private static partial Regex DrawnAsChosen();

    [GeneratedRegex("""\bChosen = """)]
    private static partial Regex SaidAsChosen();

    static IEnumerable<(string File, string Text)> App(string pattern) =>
        Directory.EnumerateFiles(Path.Combine(RepoFiles.Root, "src", "Tafs.App"), pattern, SearchOption.TopDirectoryOnly)
            .Select(f => (Path.GetFileName(f), File.ReadAllText(f)));

    [Fact]
    public void No_page_says_a_state_in_a_word_of_its_own() =>
        Assert.Empty(App("*.cs").Concat(App("*.xaml")).Where(f => f.Text.Contains("ItemStatus", StringComparison.Ordinal)).Select(f => f.File));

    [Fact]
    public void Whatever_is_drawn_as_the_one_chosen_says_so()
    {
        var drawn = App("*.cs").Select(f => (f.File, Drawn: DrawnAsChosen().Count(f.Text), Said: SaidAsChosen().Count(f.Text))).Where(f => f.Drawn > 0).ToList();
        Assert.Contains(drawn, f => f.File == "CalendarPage.xaml.cs" && f.Drawn == 3);
        Assert.Empty(drawn.Where(f => f.Said < f.Drawn).Select(f => f.File));
    }
}
