using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Tafs.Core.Approvals;
using Tafs.Core.Coach;
using static Tafs.App.CoachPanel;

namespace Tafs.App;

/// <summary>What a taf may do, in KIFF's lines, wherever they're signed: a card in Coach's chat, and a version's sheet.</summary>
static class MayDoView
{
    /// <summary>
    /// What this taf may do for this job, as KIFF serves it on the draft (design/card-lines.md), drawn by the Apple frames'
    /// two columns (design/card-lines-apple-mockup, 5): Goes ahead and Asks you first, then Hands to you and Can't, each group
    /// only with a line, its dot and title in its tone; each line in KIFF's words on the panel, and under Details those KIFF folds
    /// (design/card-before-the-yes). In a panel too narrow for two, one column in the same order. Every word is KIFF's or the shared words.
    /// </summary>
    public static UIElement Section(MayDoShown m, OpenFolds folds, string draft, Func<string, Brush> brush, bool next = false, UIElement? kinds = null)
    {
        var section = new StackPanel { Spacing = 6 };
        AutomationProperties.SetAutomationId(section, "approval.may-do");
        if (next) section.Opacity = 0.6;
        var heading = Words(m.Heading, 17, "TafsInkText");
        heading.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level3);
        section.Children.Add(heading);
        StackPanel Column(IEnumerable<MayDoGroupShown> groups)
        {
            var column = new StackPanel { Spacing = 6 };
            foreach (var g in groups)
            {
                var tone = g.Group switch
                {
                    MayDoGroup.GoesAhead => ("TafsOk", "TafsOk"),
                    MayDoGroup.AsksFirst => ("TafsAmber", "TafsAmberText"),
                    MayDoGroup.HandsToYou => ("TafsBlue", "TafsBlue"),
                    _ => ("TafsNo", "TafsNo"),
                };
                column.Children.Add(GroupHead(g.Title, tone.Item1, tone.Item2, brush));
                foreach (var line in g.Lines)
                {
                    var said = new StackPanel { Spacing = 4 };
                    foreach (var part in line.Parts) said.Children.Add(Words(part, 14, "TafsInkText"));
                    var row = new Border { Child = said, Background = brush("TafsPanel"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 9, 12, 9) };
                    AutomationProperties.SetAutomationId(row, $"may-do.{MayDo.Id(g.Group)}.{line.Category}");
                    column.Children.Add(row);
                }
            }
            return column;
        }
        var left = Column(m.Groups.Where(g => g.Group is MayDoGroup.GoesAhead or MayDoGroup.AsksFirst));
        var right = Column(m.Groups.Where(g => g.Group is MayDoGroup.HandsToYou or MayDoGroup.Cant));
        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 0 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(left);
        grid.Children.Add(right);
        // Two columns from 520 wide; narrower, the right column goes under the left, in the same order.
        void Lay(double width)
        {
            var two = width >= 520 && right.Children.Count > 0 && left.Children.Count > 0;
            Grid.SetColumn(right, two ? 1 : 0);
            Grid.SetRow(right, two ? 0 : 1);
            Grid.SetColumnSpan(left, two ? 1 : 2);
            Grid.SetColumnSpan(right, two ? 1 : 2);
        }
        Lay(0);
        grid.SizeChanged += (_, e) => Lay(e.NewSize.Width);
        section.Children.Add(grid);
        if (m.Details.Count > 0 || kinds is not null)
        {
            var lines = new StackPanel { Spacing = 6 };
            foreach (var line in m.Details) lines.Children.Add(Words(line, 13, "TafsSoftText"));
            if (kinds is not null) lines.Children.Add(kinds);
            var details = ChatViews.Fold(folds, "may-do " + draft, App.Words.Get("common.details"), lines);
            details.Margin = new Thickness(0, 6, 0, 0);
            AutomationProperties.SetAutomationId(details, "may-do.details");
            section.Children.Add(details);
        }
        return section;
    }

    /// <summary>A group's title on a card, its dot and words in its tone: "Goes ahead", "Asks you first".</summary>
    public static StackPanel GroupHead(string words, string dot, string ink, Func<string, Brush> brush)
    {
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 8, 0, 0) };
        head.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 7, Height = 7, Fill = brush(dot), VerticalAlignment = VerticalAlignment.Center });
        var title = Words(words.ToUpper(new System.Globalization.CultureInfo(App.Words.Language)), 11, "TafsInkText");
        (title.Foreground, title.FontWeight) = (brush(ink), Microsoft.UI.Text.FontWeights.SemiBold);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level4);
        head.Children.Add(title);
        return head;
    }
}
