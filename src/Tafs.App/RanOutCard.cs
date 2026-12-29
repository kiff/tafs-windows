using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.NeedsYou;

namespace Tafs.App;

/// <summary>
/// A taf's questions that ran out, as the window keeps them from Home: this taf's alone (<see cref="RanOuts.Of"/>), what a press on one came
/// to, whether one is being sent, and tafs cloud's word on one that was over already. Read each time the chat is drawn.
/// </summary>
public sealed record TafRanOut(Func<IReadOnlyList<RanOut>> Listed, Func<string, string?> Problem, Func<string, bool> Sending, Func<string?> Note);

/// <summary>
/// A question that ran out, as the drawing in force has it (design/a-question-that-ran-out-mockup, redrawn 29 December): in its taf's own
/// chat, for its week, and never in Needs you, since nothing waits on an answer to it. What was asked with its amount, the taf, what it said
/// it was for, that nothing was done, the two times under a line, and the two ways on.
/// </summary>
static class RanOutCard
{
    /// <summary>Do it now or Leave it, pressed on a card: the window sends it, and says on the card what came of it.</summary>
    public static event Action<RanOut, RanOutPress>? Chosen;

    public static Border View(RanOut r, string? problem, bool sending)
    {
        var w = App.Words;
        var said = RanOuts.Lines(w, r, DateTimeOffset.UtcNow, ChatViews.Zone);
        var lines = new StackPanel { Spacing = 10 };
        lines.Children.Add(Words(said.Label.ToUpper(Tafs.Core.Words.Locale.Culture(w.Language)), 12, "TafsAmberText", semibold: true));
        lines.Children.Add(Words(said.Title, 15, "TafsInk", semibold: true));
        lines.Children.Add(Words(said.TafName, 13, "TafsSoft", semibold: true));
        if (said.About is { } about)
        {
            // The taf's own words, drawn as the taf's.
            var its = Words(about, 14, "TafsSoft");
            its.FontStyle = Windows.UI.Text.FontStyle.Italic;
            lines.Children.Add(its);
        }
        lines.Children.Add(new Border { Child = Words(said.Nothing, 14, "TafsInk"), Background = ChatViews.Themed("TafsRaised"), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9, 12, 9) });
        lines.Children.Add(new Border { Height = 1, Background = ChatViews.Themed("TafsLine") });
        lines.Children.Add(Words(said.Times, 12, "TafsDim"));
        if (problem is not null) lines.Children.Add(Words(problem, 13, "TafsNo"));
        var row = new WrapRow { Spacing = 12 };
        Button Act(string text, string style, RanOutPress press, string id)
        {
            var b = new Button
            {
                Content = text, IsEnabled = !sending,
                Style = (Style)Application.Current.Resources[sending && style == "TafsPrimary" ? "TafsPrimaryOff" : style],
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, text);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(b, id);
            b.Click += (_, _) => Chosen?.Invoke(r, press);
            return PhonePanel.Sized(b);
        }
        row.Children.Add(Act(said.DoItNow, "TafsPrimary", RanOutPress.DoItNow, "chat.ran-out.do-it-now." + r.Id));
        row.Children.Add(Act(said.LeaveIt, "TafsOutlineButton", RanOutPress.LeaveIt, "chat.ran-out.leave-it." + r.Id));
        lines.Children.Add(row);
        var card = new Border
        {
            Background = ChatViews.Themed("TafsPanel"), BorderBrush = ChatViews.Themed("TafsLine"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(16), Child = lines,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(card, "chat.ran-out");
        return card;
    }

    static TextBlock Words(string text, double size, string brush, bool semibold = false) => new()
    {
        Text = App.Drawn(text), TextReadingOrder = App.ReadingOrder(text), FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = ChatViews.Themed(brush),
        FontWeight = semibold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
    };
}
