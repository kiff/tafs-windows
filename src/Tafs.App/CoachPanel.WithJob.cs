using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Approvals;

namespace Tafs.App;

/// <summary>
/// Coach's own tools on a new job's card (design/coachs-tools-with-the-job): the job's own lines first, then this one line, and each tool
/// with its limit folded under it, in the card's own two groups. Every word of a tool is KIFF's.
/// </summary>
public sealed partial class CoachPanel
{
    UIElement WithJobSection(CoachWithJob coach, string draft)
    {
        var w = App.Words;
        var section = new StackPanel { Spacing = 6, Margin = new Thickness(0, 10, 0, 0) };
        AutomationProperties.SetAutomationId(section, "approval.coach-tools");
        section.Children.Add(Said(Words(coach.Line, 14, "TafsInkText")));
        var tools = new StackPanel { Spacing = 6 };
        foreach (var (key, dot, ink, lines) in new[] { ("may_do.goes_ahead", "TafsOk", "TafsOk", coach.GoesAhead), ("may_do.asks_first", "TafsAmber", "TafsAmberText", coach.AsksFirst) })
        {
            if (lines.Count == 0) continue;
            tools.Children.Add(MayDoView.GroupHead(w.Get(key), dot, ink, Brush));
            foreach (var tool in lines)
            {
                var name = Words(tool.Name, 14, "TafsInkText");
                name.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                var said = Said(name, Words(tool.Does, 14, "TafsInkText"));
                if (tool.Limit is { } limit) ((StackPanel)said.Child).Children.Add(Words(limit, 13, "TafsSoftText"));
                tools.Children.Add(said);
            }
        }
        var fold = ChatViews.Fold(folds, "coach-tools " + draft, coach.Each, tools, HorizontalAlignment.Stretch);
        AutomationProperties.SetAutomationId(fold, "approval.coach-tools.each");
        section.Children.Add(fold);
        return section;

        Border Said(params UIElement[] parts)
        {
            var inside = new StackPanel { Spacing = 2 };
            foreach (var part in parts) inside.Children.Add(part);
            return new Border { Child = inside, Background = Brush("TafsPanel"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 9, 12, 9) };
        }
    }
}
