using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Tafs.Core.Kiff;

namespace Tafs.App;

/// <summary>
/// The one place that draws what a person presses on a card, and what stands there while their phone is asked: Approve and Decline
/// side by side at one height; after the tap, one panel in the buttons' place, as high as they were, that says where to go, how
/// long is left and how it ended, with the one thing to do next at its end. Coach's cards, its tools and Needs you all draw this,
/// from <see cref="AskShown"/>.
/// </summary>
static class PhonePanel
{
    /// <summary>The height of the buttons' row and of the panel, so that nothing on the card moves when one takes the other's place.</summary>
    const double Height = 72, Button = 48;

    /// <summary>What a card offers around its ask. None of <see cref="Ask"/>: nothing here can be sent, and the button is off.</summary>
    /// <param name="Now">Its lines read again each second, for the time left.</param>
    /// <param name="Decline">The card's own Decline: beside Approve, and under the panel once its ask is over (<see cref="AskShown.Declinable"/>).</param>
    /// <param name="Others">A held call's other answers, Refuse last: beside Approve, and under the panel for as long as it stands.</param>
    public sealed record Acts(Func<AskShown> Now, Action? Ask, Action? Cancel, Action? AddPhone, Button? Decline, ElementTheme Theme,
        IReadOnlyList<Button>? Others = null);

    public static FrameworkElement Draw(AskShown shown, Acts acts)
    {
        if (shown.Line is null)
            return acts.Others is { } beside ? ApprovalGate.Wrap(Yes(Approve(shown, acts)), hello: false, host => Row(host, beside)) : Buttons(Approve(shown, acts), acts.Decline);
        var w = App.Words;
        var (words, id, act) = shown switch
        {
            { Cancel: true } => (w.Get("common.cancel"), "approval.phone-ask-cancel", acts.Cancel),
            { AddPhone: true } => (Tafs.Core.Pairing.PairingScreen.ViewOnly(w).Add, "approval.add-phone", acts.AddPhone),
            { Button: true } => (shown.ButtonWords(w), "approval.phone-ask-send", shown.Busy || !Internet.Here ? null : acts.Ask),
            _ => ("", "", null),
        };
        var link = act is null ? null : Link(words, id, act, acts.Theme);
        var said = Said(shown, acts.Now, acts.Theme, link);
        if (acts.Others is { } others) return new StackPanel { Spacing = 10, Children = { said, Row(null, others) } };
        if (!shown.Declinable || acts.Decline is not { } decline) return said;
        return new StackPanel { Spacing = 10, Children = { said, Sized(decline) } };
    }

    /// <summary>
    /// The buttons' row, for a card this PC approves itself and one it asks the phone for alike. Where both don't fit beside each
    /// other, the second goes under the first with its words whole: "Decline" is never past the panel's edge.
    /// </summary>
    /// <param name="hello">Windows Hello confirms it here, so "Why?" stands under it.</param>
    public static FrameworkElement Buttons(Button? approve, Button? decline, bool hello = false)
    {
        Button[] others = decline is null ? [] : [decline];
        return approve is null ? Row(null, others, Height) : ApprovalGate.Wrap(Yes(approve), hello: false, host => Row(host, others, Height), why: hello);
    }

    /// <summary>Buttons together at the row's start, each as wide as its words; what doesn't fit goes under them.</summary>
    /// <param name="least">How high it is at the least: the panel's height where the panel alone takes its place.</param>
    public static FrameworkElement Row(FrameworkElement? first, IEnumerable<Button> others, double least = 0)
    {
        var row = new WrapRow { Spacing = 12, MinHeight = least };
        if (first is not null) row.Children.Add(first);
        foreach (var other in others) row.Children.Add(Sized(other));
        return row;
    }

    /// <summary>The yes itself: 132 across at the least, so a short word is no small target.</summary>
    public static Button Yes(Button approve)
    {
        approve.MinWidth = 132;
        return Sized(approve);
    }

    /// <summary>A card's button, as drawn (design/card-on-a-computer): as wide as its words with 24 clear on each side, whatever the card's width.</summary>
    public static Button Sized(Button b)
    {
        (b.MinHeight, b.CornerRadius, b.Padding) = (Button, new CornerRadius(14), new Thickness(24, 8, 24, 8));
        (b.HorizontalAlignment, b.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Center);
        return b;
    }

    static Button Approve(AskShown shown, Acts acts)
    {
        var press = shown.AddPhone ? acts.AddPhone : acts.Ask;
        var on = press is not null && !shown.Busy;
        var approve = new Button
        {
            Content = shown.ButtonWords(App.Words), IsEnabled = on,
            Style = (Style)Application.Current.Resources[on ? "TafsPrimary" : "TafsPrimaryOff"],
        };
        AutomationProperties.SetAutomationId(approve, "approval.phone-ask-send");
        if (press is not null) approve.Click += (_, _) => press();
        return approve;
    }

    /// <summary>The panel alone: what the ask says, in its colour, with <paramref name="link"/> at its end.</summary>
    public static Border Said(AskShown shown, Func<AskShown> again, ElementTheme theme, Button? link = null)
    {
        Brush Brush(string key) => ChatViews.ThemeBrush(theme, key);
        var inside = new Grid { VerticalAlignment = VerticalAlignment.Center };
        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            inside.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        var (wash, edge) = shown.Approved ? ("TafsOkWash", "TafsOkLine") : shown.Cancel ? ("TafsCoachPanel", "TafsBlueLine") : ("TafsAmberWash", "TafsAmberEdge");
        // A phone while it waits, a tick once approved: beside the words, which say it for whoever can't see them.
        if (shown.Approved || shown.Cancel)
        {
            FrameworkElement mark = shown.Approved
                ? new Border
                {
                    Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = Brush("TafsOk"),
                    Child = new FontIcon { Glyph = "\uE73E", FontSize = 15, Foreground = Brush("TafsPanel") },
                }
                : new FontIcon { Glyph = "\uE8EA", FontSize = 28, Foreground = Brush("TafsBlue") };
            mark.Margin = new Thickness(0, 0, 16, 0);
            AutomationProperties.SetAccessibilityView(mark, AccessibilityView.Raw);
            inside.Children.Add(mark);
        }
        var words = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var line = Text(shown.Line ?? "", 15, Brush("TafsInk"));
        line.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        AutomationProperties.SetLiveSetting(line, AutomationLiveSetting.Polite);
        AutomationProperties.SetAutomationId(line, "approval.phone-ask-line");
        words.Children.Add(line);
        if (shown.Wait is { } wait)
        {
            var left = Text(wait, 13, Brush("TafsSoft"));
            AutomationProperties.SetAutomationId(left, "approval.ask-wait-left");
            words.Children.Add(left);
            // Each second, while it's on the screen: the time left to the ask's own end, never this PC's count.
            var tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            tick.Tick += (_, _) =>
            {
                if (again().Wait is { } now) left.Text = App.Drawn(now);
                else
                {
                    // Its time is over and nothing else is known yet: no last second left standing.
                    tick.Stop();
                    left.Visibility = Visibility.Collapsed;
                }
            };
            left.Loaded += (_, _) => tick.Start();
            left.Unloaded += (_, _) => tick.Stop();
        }
        Grid.SetColumn(words, 1);
        inside.Children.Add(words);
        if (link is not null)
        {
            link.Margin = new Thickness(16, 0, 0, 0);
            Grid.SetColumn(link, 2);
            inside.Children.Add(link);
        }
        var panel = new Border
        {
            Child = inside, MinHeight = Height, Padding = new Thickness(18, 10, 18, 10), CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(1),
            Background = Brush(wash), BorderBrush = Brush(edge),
        };
        AutomationProperties.SetAutomationId(panel, "approval.phone-ask");
        return panel;
    }

    static Button Link(string words, string id, Action act, ElementTheme theme)
    {
        var link = new Button
        {
            Content = words, Style = (Style)Application.Current.Resources["TafsBox"], Foreground = ChatViews.ThemeBrush(theme, "TafsBlue"), FontSize = 15,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, MinHeight = 44, Padding = new Thickness(10, 6, 10, 6), CornerRadius = new CornerRadius(10),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetAutomationId(link, id);
        link.Click += (_, _) => act();
        return link;
    }

    static TextBlock Text(string words, double size, Brush brush) =>
        new() { Text = App.Drawn(words), TextReadingOrder = App.ReadingOrder(words), FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = brush };
}
