using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// Activity as the record: its Cases and Unknown senders sections, as tafs cloud serves them (<see cref="RecordSection"/>),
/// above its work and runs, for whoever manages the taf. Each is a header and its rows under their day's title, and nothing
/// else: a row says what happened and when, in tafs cloud's words, and the whole row only opens where its item is (a case's
/// thread here, or the door's page in Setup, where a knock is answered). 20 at a time, the next read as the section's end
/// comes into view, with one quiet "Loading…" line; a page that can't be read says why with Try again and keeps what was
/// shown. A section tafs cloud doesn't serve yet, or one with no rows, isn't drawn.
/// </summary>
public sealed partial class TafPage
{
    sealed class SectionState
    {
        public RecordSection? Section;
        public string? Why;
        public bool Reading;
    }

    readonly Dictionary<SectionKind, SectionState> sections = [];

    /// <summary>A record section is served with rows: the cases and knocks are listed there, so the doors' panels draw only an open thread.</summary>
    bool RecordServed => sections.Values.Any(s => s.Section is { Entries.Count: > 0 });

    /// <summary>Both sections' first pages, read again.</summary>
    Task LoadSectionsAsync()
    {
        sections.Clear();
        ShowSections();
        return Task.WhenAll(Enum.GetValues<SectionKind>().Select(k => LoadSectionAsync(k, null)));
    }

    /// <summary>A page: the first, or the one after <paramref name="cursor"/>, joined to what's shown.</summary>
    async Task LoadSectionAsync(SectionKind kind, string? cursor)
    {
        if (opening is not { CloudId: { } id, Read: { } read, Manages: true } mine) return;
        var s = sections.TryGetValue(kind, out var had) ? had : sections[kind] = new SectionState();
        if (s.Reading) return;
        s.Reading = true;
        ShowSections();
        var answer = await read(RecordSection.Path(id, kind, cursor));
        if (opening != mine || !sections.TryGetValue(kind, out var now) || now != s) return;
        s.Reading = false;
        if (answer.Status == 404) (s.Section, s.Why) = (null, null);
        else if (answer.Answer is { } a && RecordSection.Read(kind, a) is { } page)
            (s.Section, s.Why) = (cursor is not null && s.Section is { } shown ? shown.Then(page) : page, null);
        else s.Why = answer.Why ?? App.Words.Get("error.ours");
        ShowSections();
        // The doors' panels step aside once a section lists their rows.
        ShowWork();
    }

    void ShowSections()
    {
        SectionsHost.Children.Clear();
        var w = App.Words;
        var culture = new System.Globalization.CultureInfo(w.Language);
        foreach (var kind in Enum.GetValues<SectionKind>())
        {
            if (!sections.TryGetValue(kind, out var s)) continue;
            if (s.Section is not { Entries.Count: > 0 } section)
            {
                // Nothing shown yet: a failed first read says why, with Try again.
                if (s.Why is { } first) SectionsHost.Children.Add(SectionFailed(kind, first, null));
                continue;
            }
            var header = new TextBlock { Text = section.Title.ToUpper(culture), Style = Look("TafsEyebrow"), Margin = new Thickness(0, 8, 0, 0) };
            AutomationProperties.SetHeadingLevel(header, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
            SectionsHost.Children.Add(header);
            foreach (var day in section.Days())
            {
                SectionsHost.Children.Add(Words(day.Title, 12, "TafsDimText"));
                var rows = new StackPanel { Spacing = 4 };
                foreach (var e in day.Entries) rows.Children.Add(SectionRow(e));
                SectionsHost.Children.Add(Panel(rows));
            }
            if (s.Reading)
            {
                // The next page, read: a quiet line, no spinner.
                var loading = Words(w.Get("common.loading"), 14, "TafsDimText");
                loading.Margin = new Thickness(0, 4, 0, 4);
                SectionsHost.Children.Add(loading);
            }
            else if (s.Why is { } why) SectionsHost.Children.Add(SectionFailed(kind, why, section.Next));
            else if (section.Next is { } next)
            {
                // The section's end: the next page is read once it comes into view, once for each cursor.
                var end = new Border { Height = 1 };
                end.EffectiveViewportChanged += (sender, e) =>
                {
                    if (e.EffectiveViewport.Height > 0 && e.BringIntoViewDistanceY <= 240 && sections.TryGetValue(kind, out var x)
                        && !x.Reading && x.Why is null && x.Section?.Next == next)
                        _ = LoadSectionAsync(kind, next);
                };
                SectionsHost.Children.Add(end);
            }
        }
        SectionsHost.Visibility = SectionsHost.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Why a page wasn't read, and Try again; what was shown stays.</summary>
    UIElement SectionFailed(SectionKind kind, string why, string? next)
    {
        var again = new Button { Content = App.Words.Get("common.try_again"), Style = Look("TafsQuietButton") };
        again.Click += (_, _) =>
        {
            if (sections.TryGetValue(kind, out var s)) s.Why = null;
            _ = LoadSectionAsync(kind, next);
        };
        return Panel(Words(why, 13, "TafsNoText"), again);
    }

    /// <summary>
    /// A row: its title (a case's handle, its subject beside it) and its time, then tafs cloud's line and where it came in,
    /// and for a case waiting on the person where its answer is, in amber. The whole row is the target; there's no button
    /// inside it.
    /// </summary>
    UIElement SectionRow(SectionEntry e)
    {
        var top = new Grid { ColumnSpacing = 8 };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = Words(e.Title, 15, "TafsInkText");
        title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        title.TextWrapping = TextWrapping.NoWrap;
        top.Children.Add(title);
        if (e.Subject is { } subject)
        {
            var about = Words(subject, 15, "TafsDimText");
            about.TextWrapping = TextWrapping.NoWrap;
            about.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetColumn(about, 1);
            top.Children.Add(about);
        }
        var time = Words(e.Time, 13, "TafsDimText");
        Grid.SetColumn(time, 2);
        top.Children.Add(time);
        var inside = new StackPanel { Spacing = 2 };
        inside.Children.Add(top);
        var second = string.Join(" · ", new[] { e.Line, e.SourceLine }.OfType<string>());
        if (second.Length > 0) inside.Children.Add(Words(second, 13, "TafsDimText"));
        if (e.Link is { } link)
        {
            var answer = Words(link, 13, "TafsDimText");
            answer.Foreground = ChatViews.ThemeBrush(ActualTheme, "TafsAmberText");
            answer.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            inside.Children.Add(answer);
        }
        var open = new Button
        {
            Content = inside, Style = Look("TafsQuietButton"), Padding = new Thickness(0, 6, 0, 6),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetName(open, string.Join(", ", new[] { e.Title, e.Subject, second.Length > 0 ? second : null, e.Time, e.Link }.OfType<string>()));
        // Only this taf's rows open here.
        if (e.Open.Taf != opening?.CloudId) open.IsEnabled = false;
        else if (e.Open.Screen == "case")
            open.Click += (_, _) =>
            {
                runOpen = null;
                _ = OpenCaseAsync(e.Open.Target);
            };
        else
            open.Click += (_, _) =>
            {
                (doorShown, setupScreen, tab) = (e.Open.Target, SetupScreen.Door, TafTab.Setup);
                ShowTab();
                _ = LoadDoorsAsync();
            };
        return open;
    }
}
