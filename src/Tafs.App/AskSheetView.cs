using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Tafs.Core.Protect;

namespace Tafs.App;

/// <summary>
/// A held step's ask, as tafs cloud serves it (the protect-the-job design's J3 and J4, and past the job): "Should it do this
/// step?", the act in words, the request as it would go behind See what it sends, the new-recipient line, and the answers
/// served, in the order served, each with its line under it. An answer served as signed is signed by this device (Windows
/// Hello) by whoever handles <see cref="Answered"/>. Everything drawn is <see cref="AskSheet"/>'s: this view decides nothing.
/// </summary>
public sealed partial class AskSheetView : UserControl
{
    /// <summary>An answer was pressed: its id, and whether this device signs it.</summary>
    public event Action<SheetAnswer>? Answered;

    public AskSheetView(AskSheet sheet, Func<string, Brush> themed)
    {
        var column = new StackPanel { Spacing = 10, MaxWidth = 560, Padding = new Thickness(20, 16, 20, 20) };
        AutomationProperties.SetAutomationId(column, "protect.ask");
        if (sheet.Heading is { } heading)
        {
            var title = new TextBlock
            {
                Text = App.Drawn(heading), TextReadingOrder = App.ReadingOrder(heading), FontSize = 17, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = themed("TafsInk"),
                TextWrapping = TextWrapping.Wrap,
            };
            AutomationProperties.SetHeadingLevel(title, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
            column.Children.Add(title);
        }
        column.Children.Add(Line(sheet.Line, themed("TafsInk"), 14, "protect.ask.line"));
        if (sheet.Step is { } step) column.Children.Add(Line(step, themed("TafsDim"), 13, "protect.ask.step"));

        if (sheet.SeeSent is { } seeSent)
        {
            // The request as it would go, drawn open: where it goes, then each field with its whole value.
            var sent = new StackPanel { Spacing = 6 };
            sent.Children.Add(Line(sheet.SentTo, themed("TafsDim"), 12.5, "protect.ask.sent_to"));
            foreach (var field in sheet.Sent)
            {
                sent.Children.Add(new TextBlock { Text = App.Drawn(field.Name), TextReadingOrder = App.ReadingOrder(field.Name), FontSize = 12, Foreground = themed("TafsDim"), TextWrapping = TextWrapping.Wrap });
                sent.Children.Add(new TextBlock { Text = App.Drawn(field.Value), TextReadingOrder = App.ReadingOrder(field.Value), FontSize = 13.5, Foreground = themed("TafsInk"), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true });
            }
            var expander = new Expander
            {
                Header = seeSent, IsExpanded = true, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = sent,
            };
            AutomationProperties.SetAutomationId(expander, "protect.ask.see_sent");
            column.Children.Add(expander);
        }
        if (sheet.SentNote is { } note) column.Children.Add(Line(note, themed("TafsDim"), 12, "protect.ask.sent_as_shown"));
        if (sheet.Recipient is { } recipient) column.Children.Add(Line(recipient, themed("TafsInk"), 13, "protect.ask.new_recipient"));

        foreach (var answer in sheet.Answers)
        {
            var label = new StackPanel { Spacing = 2 };
            label.Children.Add(new TextBlock { Text = App.Drawn(answer.Label), TextReadingOrder = App.ReadingOrder(answer.Label), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            if (answer.Hint is { } hint)
                label.Children.Add(new TextBlock { Text = App.Drawn(hint), TextReadingOrder = App.ReadingOrder(hint), FontSize = 12, Opacity = 0.8, TextWrapping = TextWrapping.Wrap });
            var button = new Button
            {
                Content = label, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(12, 8, 12, 8),
            };
            // The first signed answer is drawn as the main one; an unsigned one never is.
            if (answer == sheet.Answers.FirstOrDefault(a => a.Signed)
                && Application.Current.Resources.TryGetValue("AccentButtonStyle", out var accent) && accent is Style style)
                button.Style = style;
            AutomationProperties.SetAutomationId(button, "protect.ask." + answer.Id);
            AutomationProperties.SetName(button, answer.Hint is null ? answer.Label : answer.Label + ". " + answer.Hint);
            button.Click += (_, _) => Answered?.Invoke(answer);
            column.Children.Add(button);
        }
        Content = new Border
        {
            Background = themed("TafsPanel"), BorderBrush = themed("TafsLine"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Child = column,
        };
    }

    static TextBlock Line(string text, Brush ink, double size, string id)
    {
        var line = new TextBlock { Text = App.Drawn(text), TextReadingOrder = App.ReadingOrder(text), FontSize = size, Foreground = ink, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(line, id);
        return line;
    }
}
