using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// What the taf is handling: one line at the top of its chat, the words tafs cloud serves whole ("Handling 11 · 2 need you"),
/// none when nothing is open; a tap opens the whole list in the chat's place, with Back. Its groups are tafs cloud's (Needs
/// you, Today, This week, Earlier), newest first, and the rest of Earlier comes as the list is scrolled to its end. A row opens
/// its case, or the run, on Activity.
/// </summary>
public sealed partial class TafPage
{
    /// <summary>The taf-handling screenshot: the list opened once the chat's line is drawn.</summary>
    public static bool OpenHandlingShot { get; set; }

    /// <summary>Whether the list shows in the chat's place.</summary>
    bool handlingOpen;
    HandlingList? handling;
    string? handlingWhy;
    bool handlingReading;
    bool handlingScrollWatched;

    /// <summary>The chat's line: the served words, marked when something needs the person. None in a trial.</summary>
    UIElement? HandlingLine()
    {
        if (opening?.InTrial is not null || chat?.Handling is not { } h) return null;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (h.NeedsYou)
            row.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center,
                Fill = ChatViews.ThemeBrush(ActualTheme, "TafsAmber"),
            });
        row.Children.Add(Words(h.Line, 14, "TafsInkText"));
        row.Children.Add(new FontIcon { Glyph = "", FontSize = 11, MirroredWhenRightToLeft = true, VerticalAlignment = VerticalAlignment.Center });
        var open = new Button { Content = row, Style = Look("TafsQuietButton"), Margin = new Thickness(0, 0, 0, 8) };
        AutomationProperties.SetAutomationId(open, "chat.handling");
        AutomationProperties.SetName(open, h.Line);
        open.Click += (_, _) => OpenHandling();
        // A screenshot's list opened once its line is drawn (taf-handling), as a click on it.
        if (OpenHandlingShot)
        {
            OpenHandlingShot = false;
            DispatcherQueue.TryEnqueue(() => OpenHandling());
        }
        return open;
    }

    void OpenHandling()
    {
        (handlingOpen, handling, handlingWhy) = (true, null, null);
        WatchHandlingScroll();
        ShowChat();
        PageScroll.ChangeView(null, 0, null, disableAnimation: true);
        _ = LoadHandlingAsync(null);
    }

    void CloseHandling()
    {
        (handlingOpen, handling, handlingWhy, handlingReading) = (false, null, null, false);
        ShowChat();
        _ = LoadChatAsync();
    }

    /// <summary>A page of the list: the first, or the one after <paramref name="cursor"/>, joined to what is shown.</summary>
    async Task LoadHandlingAsync(string? cursor)
    {
        if (handlingReading || opening is not { CloudId: { } id, Read: { } read } mine) return;
        handlingReading = true;
        if (tab == TafTab.Chat) ShowChat();
        CloudRead answer;
        try { answer = await read(HandlingList.Path(id, cursor)); }
        catch (Exception) { answer = new CloudRead(null); }
        handlingReading = false;
        // A list since closed, or a page since opened on another taf, drops the answer.
        if (opening != mine || !handlingOpen) return;
        if (answer.Answer is { } a && HandlingList.Read(a) is { } page)
            (handling, handlingWhy) = (cursor is not null && handling is { } shown ? shown.Then(page) : page, null);
        else handlingWhy = answer.Why ?? App.Words.Get("kiff.kiff_did_not_answer_expected");
        if (tab == TafTab.Chat) ShowChat();
        MoreIfAtEnd();
    }

    /// <summary>The rest of Earlier as the list is scrolled near its end; watched once for the page.</summary>
    void WatchHandlingScroll()
    {
        if (handlingScrollWatched) return;
        handlingScrollWatched = true;
        PageScroll.ViewChanged += (_, _) => MoreIfAtEnd();
    }

    /// <summary>
    /// The next page when the list's end is in view, and none is being read or failed. Also after each page lands, laid out
    /// first, so a page that doesn't fill the window brings the next.
    /// </summary>
    void MoreIfAtEnd()
    {
        if (!handlingOpen || tab != TafTab.Chat || handlingReading || handlingWhy is not null || handling?.Next is not { } next) return;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (!handlingOpen || handling?.Next != next) return;
            if (PageScroll.ScrollableHeight - PageScroll.VerticalOffset < 240) _ = LoadHandlingAsync(next);
        });
    }

    /// <summary>The list in the chat's place: Back to the chat, its title, tafs cloud's groups and rows, and why a read failed.</summary>
    void ShowHandling()
    {
        var w = App.Words;
        var back = new HyperlinkButton { Padding = new Thickness(0) };
        var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        label.Children.Add(new FontIcon { Glyph = "", MirroredWhenRightToLeft = true, FontSize = 12 });
        label.Children.Add(new TextBlock { Text = w.Get("taf.section.chat") });
        back.Content = label;
        AutomationProperties.SetName(back, w.Get("common.back"));
        AutomationProperties.SetAutomationId(back, "chat.handling.back");
        back.Click += (_, _) => CloseHandling();
        ChatPane.Children.Add(back);
        var title = Words(w.Get("chat.handling.title"), 22, "TafsInkText");
        title.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        ChatPane.Children.Add(title);
        var culture = new System.Globalization.CultureInfo(w.Language);
        foreach (var group in handling?.Groups ?? [])
        {
            var eyebrow = new TextBlock { Text = group.Title.ToUpper(culture), Style = Look("TafsEyebrow"), Margin = new Thickness(0, 12, 0, 0) };
            AutomationProperties.SetHeadingLevel(eyebrow, AutomationHeadingLevel.Level2);
            ChatPane.Children.Add(eyebrow);
            var rows = new StackPanel { Spacing = 4 };
            foreach (var item in group.Items) rows.Children.Add(HandlingRow(w, item));
            ChatPane.Children.Add(Panel(rows));
        }
        // The next page, read: a quiet line in the list's place, as the mockup (no spinner).
        if (handlingReading)
        {
            var loading = Words(w.Get("common.loading"), 14, "TafsDimText");
            loading.Margin = new Thickness(0, 12, 0, 12);
            ChatPane.Children.Add(loading);
        }
        else if (handlingWhy is { } why)
        {
            var again = new Button { Content = w.Get("common.try_again"), Style = Look("TafsQuietButton") };
            again.Click += (_, _) =>
            {
                handlingWhy = null;
                _ = LoadHandlingAsync(handling?.Next);
            };
            ChatPane.Children.Add(Panel(Words(why, 14, "TafsDimText"), again));
        }
    }

    /// <summary>
    /// A row: its title ("From email", "A scheduled run") over tafs cloud's line; a tap opens it on Activity, or, for a run waiting
    /// on the person, Needs you at its hold's card, where its answer is.
    /// </summary>
    UIElement HandlingRow(Tafs.Core.Words.WordBook w, HandlingItem item)
    {
        var inside = new StackPanel { Spacing = 2 };
        var heading = item.Title(w);
        if (heading is not null) inside.Children.Add(Words(heading, 12, "TafsDimText"));
        inside.Children.Add(Words(item.Line, 15, "TafsInkText"));
        var open = new Button
        {
            Content = inside, Style = Look("TafsQuietButton"), Padding = new Thickness(0, 6, 0, 6),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetName(open, heading is null ? item.Line : $"{heading}, {item.Line}");
        // Only this taf's rows open here.
        if (item.Open.Taf != opening?.CloudId) open.IsEnabled = false;
        else if (item.Open.Screen == "needs_you")
        {
            if (opening?.OpenNeedsYou is { } needsYou) open.Click += (_, _) => needsYou(item.Open.Hold);
            else open.IsEnabled = false;
        }
        else
            open.Click += (_, _) =>
            {
                tab = TafTab.Activity;
                ShowTab();
                if (item.Open is { Screen: "case", Case: { } caseId })
                {
                    runOpen = null;
                    _ = OpenCaseAsync(caseId);
                }
                else if (item.Open.Run is { } run)
                {
                    (caseAsked, caseOpen, caseWhy, caseEditing) = (null, null, null, null);
                    OpenRun(run);
                }
            };
        return open;
    }
}
