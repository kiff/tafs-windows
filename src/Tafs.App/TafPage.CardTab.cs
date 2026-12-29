using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.App;

/// <summary>
/// The Card tab for a taf whose lines the server draws for its Cards in force (<see cref="CardsInForce"/>), as design/card-tab-three-ways, B:
/// the job and its hours; the band with what asks its person first and what's left of each limit; what goes ahead; and at the foot, small, what
/// it can't, its apps and who signed. Without those lines, the tab stands as before.
/// </summary>
public sealed partial class TafPage
{
    CardTab? cardTab;
    TextBlock? haltAnyTime;
    /// <summary>KIFF's sentence for why it has no lines, above the Cards as they were signed.</summary>
    string? cardUnread;
    /// <summary>The taf the lines are of, so that another's are never drawn.</summary>
    string? cardTabOf;
    bool cardTabReading;
    /// <summary>What goes ahead stands unfolded, on this taf, until another one opens.</summary>
    bool cardMore;

    /// <summary>From here the band and what goes ahead stand side by side; narrower, one under the other in the same order.</summary>
    const double CardTwoColumns = 760;

    CardTab? DrawnCardTab => cardTabOf is not null && cardTabOf == opening?.CloudId && !revoked ? cardTab : null;

    /// <summary>
    /// The lines read as the tab opens and as Home says something moved: what's left of a limit is only as true as its read. One that didn't
    /// come leaves what stands, and with nothing read yet, the tab as before.
    /// </summary>
    async Task ReadCardTabAsync()
    {
        if (opening is not { CloudId: { } id, CardsNow: { } read } || cardTabReading) return;
        cardTabReading = true;
        CloudRead answer;
        try { answer = await read(); }
        finally { cardTabReading = false; }
        if (opening?.CloudId != id || answer.Answer is not { } a) return;
        (cardTab, cardUnread, cardTabOf) = (CardsInForce.Read(App.Words, a), CardsInForce.Unread(a), id);
        if (tab == TafTab.Card && cardScreen == CardScreen.Main) ShowCards();
    }

    void AddCardTab(CardTab c)
    {
        var w = App.Words;
        CardPane.Children.Add(CardJob());

        var band = CardBand(c);
        var rest = new StackPanel { Spacing = 14 };
        if (c.Ahead is not null || c.More.Count > 0) rest.Children.Add(CardAhead(c));
        var foot = CardFoot(c);
        if (foot.Children.Count > 0)
        {
            if (rest.Children.Count > 0) rest.Children.Add(new Border { Height = 1, Background = ChatViews.Themed("TafsLine") });
            rest.Children.Add(foot);
        }
        if (opening is { Manages: true, Improve: { } improve })
        {
            var change = new Button { Content = w.Get("taf.change_with_coach"), Style = Look("TafsOutlineButton"), HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetAutomationId(change, "card.improve");
            change.Click += (_, _) => improve();
            rest.Children.Add(change);
        }

        var grid = new Grid { ColumnSpacing = 28, RowSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        band.VerticalAlignment = VerticalAlignment.Top;
        grid.Children.Add(band);
        grid.Children.Add(rest);
        void Lay(double width)
        {
            var two = width >= CardTwoColumns;
            Grid.SetColumn(rest, two ? 1 : 0);
            Grid.SetRow(rest, two ? 0 : 1);
            Grid.SetColumnSpan(band, two ? 1 : 2);
            Grid.SetColumnSpan(rest, two ? 1 : 2);
        }
        Lay(CardPane.ActualWidth);
        grid.SizeChanged += (_, e) => Lay(e.NewSize.Width);
        CardPane.Children.Add(grid);
    }

    /// <summary>What it's for, as its Card stands, then the hours it works at, on whose clock.</summary>
    StackPanel CardJob()
    {
        var job = new StackPanel { Spacing = 4 };
        if (opening?.Setup?.Job is { Length: > 0 } said)
        {
            var line = Words(said, 16, "TafsInkText");
            line.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            job.Children.Add(line);
        }
        foreach (var hours in knob?.Schedules.Select(s => s.Line).Where(l => l.Length > 0) ?? []) job.Children.Add(Words(hours, 14, "TafsSoftText"));
        if (opening?.TimeZoneWords is { } zone) job.Children.Add(Words(zone, 13, "TafsSoftText"));
        if (opening?.ScheduleTimeZoneWords is { } other) job.Children.Add(Words(other, 13, "TafsAmberWords"));
        return job;
    }

    /// <summary>Warm where something asks, calm where the server says that nothing does; with neither said, what's left stands in a calm one.</summary>
    Border CardBand(CardTab c)
    {
        var warm = c.Asks.Count > 0;
        var inside = new StackPanel { Spacing = 10 };
        foreach (var group in c.Asks)
        {
            inside.Children.Add(CardHead(group.Heading, "TafsAmberText"));
            foreach (var said in group.Lines) inside.Children.Add(CardLarge(said));
        }
        if (c.Nothing is { } nothing) inside.Children.Add(CardLarge(nothing));
        if (c.OnlyReads is { } reads) inside.Children.Add(Words(reads, 15, "TafsSoftText"));
        // Where nothing asks, what still stops it: only with Halt's own row under it, and until that row says it's halted (HaltRow).
        haltAnyTime = c.Nothing is not null && opening?.Halt is not null && !revoked ? Words(App.Words.Get("taf.halt_any_time_below"), 15, "TafsSoftText") : null;
        if (haltAnyTime is { } halts) inside.Children.Add(halts);
        foreach (var limit in c.Limits) inside.Children.Add(CardMeter(limit));
        foreach (var term in c.Terms) inside.Children.Add(Words(term, 13, "TafsSoftText"));
        var band = new Border
        {
            Child = inside, CornerRadius = new CornerRadius(18), Padding = new Thickness(18), BorderThickness = new Thickness(1),
            Background = ChatViews.Themed(warm ? "TafsAmberWash" : "TafsSoftWash"), BorderBrush = ChatViews.Themed(warm ? "TafsAmberEdge" : "TafsLine"),
            Visibility = inside.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed,
        };
        AutomationProperties.SetAutomationId(band, "card.band");
        return band;
    }

    /// <summary>The band where its lines couldn't be read: calm, and never "nothing asks".</summary>
    void AddCardUnread()
    {
        if (cardUnread is not { } said || cardTabOf != opening?.CloudId || revoked) return;
        var band = CardBand(new CardTab([], [said], null, null, [], null, [], null));
        AutomationProperties.SetAutomationId(band, "card.unread");
        CardPane.Children.Add(band);
    }

    /// <summary>What's left, in the server's words, over a bar that says the same to the eye alone.</summary>
    static Border CardMeter(LimitLeft limit)
    {
        var words = new TextBlock { Text = App.Drawn(limit.Words), FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Style = Look("TafsOkText") };
        var bar = new Grid { Height = 8 };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(limit.Part, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - limit.Part, GridUnitType.Star) });
        var track = new Border { CornerRadius = new CornerRadius(4), Background = ChatViews.Themed("TafsInkFaint") };
        Grid.SetColumnSpan(track, 2);
        bar.Children.Add(track);
        bar.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = ChatViews.Themed("TafsOk") });
        AutomationProperties.SetAccessibilityView(bar, AccessibilityView.Raw);
        var inside = new StackPanel { Spacing = 8, Children = { words, bar } };
        if (limit.Of is { } of) inside.Children.Add(Words(of, 13, "TafsSoftText"));
        var tile = new Border
        {
            Child = inside, CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 12, 14, 12),
            Background = ChatViews.Themed("TafsPanel"),
        };
        AutomationProperties.SetAutomationId(tile, "card.left");
        return tile;
    }

    /// <summary>What goes ahead, a plain list; past the first few, the rest is one press away, in its place.</summary>
    StackPanel CardAhead(CardTab c)
    {
        var w = App.Words;
        var list = new StackPanel { Spacing = 6 };
        if (c.Ahead is { } ahead)
        {
            list.Children.Add(CardHead(ahead.Heading, "TafsDim"));
            foreach (var said in ahead.Lines) list.Children.Add(CardBullet(said));
        }
        if (c.More.Count == 0) return list;
        if (cardMore)
        {
            foreach (var said in c.More) list.Children.Add(CardBullet(said));
            return list;
        }
        var folded = new TextBlock { Text = w.Count("card.more", c.More.Count), FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Style = Look("TafsAmberWords") };
        var more = new HyperlinkButton { Content = folded, Padding = new Thickness(0, 4, 0, 4) };
        AutomationProperties.SetName(more, folded.Text);
        AutomationProperties.SetAutomationId(more, "card.more");
        more.Click += (_, _) =>
        {
            cardMore = true;
            // The keyboard goes on to what comes after, and not back to the page's top: the lines themselves are only read.
            if (more.FocusState == FocusState.Keyboard)
                Microsoft.UI.Xaml.Input.FocusManager.TryMoveFocus(Microsoft.UI.Xaml.Input.FocusNavigationDirection.Next, new() { SearchRoot = XamlRoot.Content });
            list.Children.Remove(more);
            foreach (var said in c.More) list.Children.Add(CardBullet(said));
        };
        list.Children.Add(more);
        return list;
    }

    /// <summary>Small, at the foot: what it can't, the apps it's connected to, who issued its Cards and until when.</summary>
    StackPanel CardFoot(CardTab c)
    {
        var w = App.Words;
        var foot = new StackPanel { Spacing = 4 };
        if (c.Cant is { } cant)
            foreach (var said in cant.Lines) foot.Children.Add(Words(said, 13, "TafsSoftText"));
        if (setupRead.Page?.Connections.Select(a => a.Name).Where(n => n.Length > 0).Distinct().ToList() is { Count: > 0 } apps)
            foot.Children.Add(Words(w.Get("connect.connected_tools") + ": " + string.Join(", ", apps), 13, "TafsSoftText"));
        if (opening?.IssuedBy is { Length: > 0 } who && itsCards is { } cards && cards.Any(card => card.Active))
        {
            // The Cards in force alone: one that's over has its end behind it.
            var ends = cards.Where(card => card.Active).Select(card => card.Expires).OfType<DateTimeOffset>().Order().Select(at => w.Get("card.until_date",
                ("date", at.ToString("d MMM yyyy", Locale.Culture(w.Language))))).FirstOrDefault() ?? w.Get("card.no_end_date");
            foot.Children.Add(Words(w.Get("card.issued_by_named", ("who", who)) + " · " + ends, 13, "TafsSoftText"));
        }
        return foot;
    }

    static TextBlock CardHead(string said, string brush)
    {
        var head = new TextBlock { Text = App.Drawn(said).ToUpper(Locale.Culture(App.Words.Language)), Style = Look("TafsEyebrow"), Foreground = ChatViews.Themed(brush), TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetName(head, said);
        AutomationProperties.SetHeadingLevel(head, AutomationHeadingLevel.Level2);
        return head;
    }

    static TextBlock CardLarge(string said)
    {
        var line = Words(said, 18, "TafsInkText");
        line.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        return line;
    }

    static Grid CardBullet(string said)
    {
        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        var dot = Words("•", 14, "TafsSoftText");
        AutomationProperties.SetAccessibilityView(dot, AccessibilityView.Raw);
        var line = Words(said, 14, "TafsInkText");
        Grid.SetColumn(line, 1);
        row.Children.Add(dot);
        row.Children.Add(line);
        return row;
    }
}
