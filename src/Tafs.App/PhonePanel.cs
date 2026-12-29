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
        IReadOnlyList<Button>? Others = null)
    {
        /// <summary>The phone the person picked, kept on the ask before <see cref="Ask"/> sends it there. None: no other phone is offered.</summary>
        public Func<OtherPhone, bool>? Pick { get; init; }
    }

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
        var phones = OtherPhones(shown, acts.Ask is { } ask && acts.Pick is { } pick ? p => { if (pick(p)) ask(); } : null, acts.Theme);
        var last = acts.Others is { } others ? Row(null, others) : shown.Declinable && acts.Decline is { } decline ? Sized(decline) : null;
        if (phones is null && last is null) return said;
        var all = new StackPanel { Spacing = 10, Children = { said } };
        if (phones is not null) all.Children.Add(phones);
        if (last is not null) all.Children.Add(last);
        return all;
    }

    /// <summary>
    /// "Ask another phone", under a request that ran out: it opens the person's other phones, each by its name and the day it was added,
    /// a new one marked, in the order they came and none put forward. Their tap on one sends that same request there, and nothing else does.
    /// </summary>
    public static FrameworkElement? OtherPhones(AskShown shown, Action<OtherPhone>? send, ElementTheme theme)
    {
        if (shown.Others.Count == 0 || send is null || !Internet.Here) return null;
        var w = App.Words;
        var place = new StackPanel { Spacing = 8 };
        var open = Sized(new Button { Content = w.Get("approval.ask_another_phone"), Style = (Style)Application.Current.Resources["TafsOutlineButton"] });
        AutomationProperties.SetAutomationId(open, "approval.ask-another-phone");
        open.Click += (_, _) =>
        {
            place.Children.Clear();
            // The button's words stay in its place, with the keyboard on them: a second press there picks nobody's phone for them.
            var title = Text(w.Get("approval.ask_another_phone"), 15, ChatViews.ThemeBrush(theme, "TafsInk"));
            (title.FontWeight, title.Padding, title.IsTabStop) = (Microsoft.UI.Text.FontWeights.SemiBold, new Thickness(0, 14, 0, 6), true);
            AutomationProperties.SetHeadingLevel(title, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level3);
            place.Children.Add(title);
            foreach (var phone in shown.Others)
            {
                var name = Text(phone.Name, 15, ChatViews.ThemeBrush(theme, "TafsInk"));
                name.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                var added = w.Get("approval.phone_added", ("date", TimeZoneInfo.ConvertTime(phone.AddedAt, ChatViews.Zone).ToString("d MMM yyyy", Tafs.Core.Words.Locale.Culture(w.Language))));
                var words = new StackPanel { Spacing = 2, Children = { name, Text(added, 13, ChatViews.ThemeBrush(theme, "TafsSoft")) } };
                var row = new Grid { ColumnSpacing = 16 };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(words);
                var isNew = w.Get("knob.mark_new");
                if (phone.New)
                {
                    var mark = Text(isNew, 13, ChatViews.ThemeBrush(theme, "TafsAmberText"));
                    (mark.FontWeight, mark.VerticalAlignment) = (Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment.Center);
                    Grid.SetColumn(mark, 1);
                    row.Children.Add(mark);
                }
                var pick = new Button
                {
                    Content = row, Style = (Style)Application.Current.Resources["TafsOutlineButton"], MinHeight = Height, Padding = new Thickness(18, 10, 18, 10),
                    CornerRadius = new CornerRadius(13), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                };
                AutomationProperties.SetName(pick, string.Join(", ", new[] { phone.Name, added, phone.New ? isNew : null }.OfType<string>()));
                AutomationProperties.SetAutomationId(pick, "approval.other-phone");
                pick.Click += (_, _) => send(phone);
                place.Children.Add(pick);
            }
            title.Focus(FocusState.Programmatic);
        };
        place.Children.Add(open);
        return place;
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
