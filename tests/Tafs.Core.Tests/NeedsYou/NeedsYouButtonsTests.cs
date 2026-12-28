using System.Text.RegularExpressions;
using Tafs.Core.Tests.Ci;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>A request's buttons as drawn: each as wide as its words, together at the start, however wide the card.</summary>
[Part("approvals")]
public class NeedsYouButtonsTests
{
    static string Read(string file) => RepoFiles.Read("src/Tafs.App/" + file).Replace("\r\n", "\n");

    static string Method(string source, string signature)
    {
        var at = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(at >= 0, signature);
        return source[at..source.IndexOf("\n    }\n", at, StringComparison.Ordinal)];
    }

    [Fact]
    public void A_cards_button_is_as_wide_as_its_words()
    {
        var page = Read("NeedsYouPage.xaml.cs");
        Assert.Contains("return PhonePanel.Sized(b);", Method(page, "static Button Button(string text, string style, bool sending)"));
        // No card on the page stretches one again: only a reply's own row, which is pressed whole, takes the width.
        Assert.Equal("Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,",
            Assert.Single(Regex.Matches(page, @".*HorizontalAlignment\.Stretch.*")).Value.Trim());
        var sized = Method(Read("PhonePanel.cs"), "public static Button Sized(Button b)");
        Assert.Contains("new Thickness(24, 8, 24, 8)", sized);
        Assert.Contains("(HorizontalAlignment.Left, VerticalAlignment.Center)", sized);
    }

    /// <summary>A held call's answers are one row, the yes first and Refuse last; while the phone is asked they stand under its panel.</summary>
    [Fact]
    public void A_held_calls_answers_stand_together_with_refuse_last()
    {
        var answers = Method(Read("NeedsYouPage.xaml.cs"), "static UIElement HeldAnswersView(WordBook w, HeldCall call)");
        Assert.EndsWith("others.Add(refuse);\n        panel.Children.Add(yes?.Invoke() ?? PhonePanel.Row(null, others));\n        return panel;", answers);
        var panel = Read("PhonePanel.cs");
        Assert.Contains("hello: false, host => Row(host, beside))", panel);
        Assert.Contains("if (acts.Others is { } others) return new StackPanel { Spacing = 10, Children = { said, Row(null, others) } };", panel);
        Assert.Contains("foreach (var other in others) row.Children.Add(Sized(other));", panel);
    }

    /// <summary>What a taf handed over in its browser: Open first, then Not now, as on every other card.</summary>
    [Fact]
    public void Your_turn_opens_first()
    {
        var page = Read("NeedsYouPage.xaml.cs");
        var (open, no) = (page.IndexOf("row.Children.Add(yes);", StringComparison.Ordinal), page.IndexOf("row.Children.Add(no);", StringComparison.Ordinal));
        Assert.True(open >= 0 && open < no, $"{open}, {no}");
    }

    /// <summary>A list that's only drawn is no stop for the Tab key.</summary>
    [Fact]
    public void Tab_does_not_stop_on_a_drawn_list() => Assert.Matches(
        @"<Style TargetType=""ItemsControl"">\s*<Setter Property=""IsTabStop"" Value=""False"" />\s*</Style>", Read("Theme.xaml"));
}
