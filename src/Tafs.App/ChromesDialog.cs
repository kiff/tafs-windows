using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Kiff;

namespace Tafs.App;

/// <summary>
/// Account › Chrome's calls, as this device: the list (its status, planque's answer, and whether an admin turned pictures off
/// for every Chrome), Unpair (why it didn't go through, or none), and pictures of pages: the pairer's off for their Chrome, an
/// admin's off for every Chrome (each: why it didn't go through, or none; and whether kept pictures are still being deleted),
/// and the person's capabilities as KIFF gave them. Turning pictures on is never here: that's the phone's.
/// </summary>
sealed record ChromesCalls(Func<Task<(int Status, IReadOnlyList<PairedChrome>? Chromes, string? Why, bool PicturesOff)>> Load,
    Func<PairedChrome, Task<string?>> Remove,
    Func<PairedChrome, PlanqueChromes.PictureLines, Task<(string? Why, bool Deleting)>> PicturesOff,
    Func<PlanqueChromes.PictureLines, Task<(string? Why, bool Deleting)>> PicturesOffAll,
    Func<IReadOnlyList<string>?> Capabilities);

/// <summary>
/// Account › Chrome (docs/chrome.md), as the iPad's <c>ChromesView</c>: the Chromes paired to the account, each with what it
/// says it is and Unpair behind its confirm (planque deletes its key at once; the extension wipes itself at its next connect);
/// the footer; Pair a Chrome, which stays on the phone (it binds the approval key the extension later trusts), so here it says
/// to pair from a device that can approve; and the profile note.
/// </summary>
static class ChromesDialog
{
    static Style Look(string key) => (Style)Application.Current.Resources[key];

    static TextBlock Line(string text, double size, string style) => new() { Text = App.Drawn(text), TextReadingOrder = App.ReadingOrder(text), FontSize = size, TextWrapping = TextWrapping.Wrap, Style = Look(style) };

    public static async Task ShowAsync(XamlRoot root, ElementTheme theme, ChromesCalls calls)
    {
        var w = App.Words;
        var body = new StackPanel { Spacing = 12, MinWidth = 420 };
        var dialog = new ContentDialog
        {
            XamlRoot = root, RequestedTheme = theme, Title = w.Get("chrome.title"),
            Content = new ScrollViewer { Content = body, MaxHeight = 520 }, CloseButtonText = w.Get("common.done"),
        };
        string? said = null;
        string? pairSaid = null;
        var deleting = false;

        async Task Draw()
        {
            body.Children.Clear();
            body.Children.Add(new ProgressRing { IsActive = true, Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left });
            var (_, chromes, why, picturesOff) = await calls.Load();
            body.Children.Clear();
            if ((said ?? (why is null ? null : w.Get("chrome.not_loaded", ("why", why)))) is { } line) body.Children.Add(Line(line, 14, "TafsNoText"));
            if (chromes is { Count: 0 }) body.Children.Add(Line(w.Get("chrome.none"), 15, "TafsDimText"));
            // Pictures of pages, once its words are pinned and a Chrome is paired: never half a section.
            var lines = PlanqueChromes.Lines(w);
            var pictures = lines is not null && PlanqueChromes.DrawsSection(chromes ?? [], lines) ? lines : null;
            if (pictures is not null && deleting) body.Children.Add(Line(pictures.Deleting, 13, "TafsDimText"));
            foreach (var chrome in chromes ?? [])
            {
                var row = new Grid { ColumnSpacing = 12 };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var words = new StackPanel { Spacing = 2 };
                var name = Line(chrome.Name, 15, "TafsInkText");
                name.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                words.Children.Add(name);
                if (PlanqueChromes.Says(w, chrome) is { } says) words.Children.Add(Line(says, 13, "TafsDimText"));
                // What it's used for, as planque lists its live connections ("Your Chrome" 4): planque decides, never this PC.
                if (PlanqueChromes.UsedFor(w, chrome) is { } used) words.Children.Add(Line(used, 13, "TafsSoftText"));
                // Its pictures switch, on the pairer's own Chrome alone. It only goes off here: an off switch is greyed, with why.
                if (pictures is not null && PlanqueChromes.SwitchFor(chrome, picturesOff) is { } sw)
                {
                    var toggle = new ToggleSwitch { Header = pictures.ThisChrome, IsOn = sw.On, IsEnabled = sw.MayTurnOff };
                    AutomationProperties.SetName(toggle, pictures.ThisChrome);
                    toggle.Toggled += async (_, _) =>
                    {
                        if (toggle.IsOn) return; // never on from this computer: an off switch is greyed
                        toggle.IsEnabled = false;
                        (said, var still) = await calls.PicturesOff(chrome, pictures);
                        deleting = said is null && still;
                        await Draw();
                    };
                    words.Children.Add(toggle);
                    words.Children.Add(Line(pictures.ThisChromeNote, 12, "TafsDimText"));
                    if (PlanqueChromes.GreyedReason(sw, picturesOff, pictures) is { } greyed) words.Children.Add(Line(greyed, 12, "TafsDimText"));
                }
                row.Children.Add(words);
                var unpair = new HyperlinkButton { Content = w.Get("chrome.remove"), Foreground = ChatViews.ThemeBrush(theme, "TafsNo"), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetName(unpair, w.Get("chrome.remove_named", ("name", chrome.Name)));
                unpair.Click += (_, _) =>
                {
                    // Asked first, inside the same dialog: Windows shows one ContentDialog at a time.
                    var ask = new StackPanel { Spacing = 10 };
                    ask.Children.Add(Line(w.Get("chrome.remove_named", ("name", chrome.Name)), 15, "TafsInkText"));
                    // What it ends with it, before it asks ("Your Chrome" 3): planque ends each connection that runs in it.
                    if (PlanqueChromes.UnpairEnds(w, chrome) is { } ends) ask.Children.Add(Line(ends, 13, "TafsNoText"));
                    var yes = new Button { Content = w.Get("chrome.remove"), Style = Look("TafsOutlineNo") };
                    var no = new Button { Content = w.Get("common.cancel"), Style = Look("TafsOutlineButton") };
                    ask.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { yes, no } });
                    var index = body.Children.IndexOf(row);
                    body.Children[index] = ask;
                    no.Click += (_, _) => body.Children[body.Children.IndexOf(ask)] = row;
                    yes.Click += async (_, _) =>
                    {
                        yes.IsEnabled = no.IsEnabled = false;
                        said = await calls.Remove(chrome);
                        await Draw();
                    };
                };
                Grid.SetColumn(unpair, 1);
                row.Children.Add(unpair);
                body.Children.Add(row);
            }
            // An admin's off, said once: under the person's own Chrome's switch when there is one, else here.
            if (pictures is not null && picturesOff && !(chromes ?? []).Any(c => c.Yours)) body.Children.Add(Line(pictures.AdminOff, 13, "TafsDimText"));
            // An admin's off for every Chrome, asked first in place, as Unpair is: it deletes every Chrome's kept pictures.
            if (pictures is not null && PlanqueChromes.OffersOffAll(calls.Capabilities(), picturesOff))
            {
                var offAll = new HyperlinkButton { Content = pictures.OffAll, Foreground = ChatViews.ThemeBrush(theme, "TafsNo") };
                AutomationProperties.SetAutomationId(offAll, "chrome.pictures_off_all");
                var allRow = new StackPanel { Spacing = 2, Children = { offAll, Line(pictures.OffAllNote, 12, "TafsDimText") } };
                offAll.Click += (_, _) =>
                {
                    var ask = new StackPanel { Spacing = 10 };
                    ask.Children.Add(Line(pictures.OffAll, 15, "TafsInkText"));
                    ask.Children.Add(Line(pictures.OffAllNote, 13, "TafsNoText"));
                    var yes = new Button { Content = pictures.OffAll, Style = Look("TafsOutlineNo") };
                    var no = new Button { Content = w.Get("common.cancel"), Style = Look("TafsOutlineButton") };
                    ask.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { yes, no } });
                    body.Children[body.Children.IndexOf(allRow)] = ask;
                    no.Click += (_, _) => body.Children[body.Children.IndexOf(ask)] = allRow;
                    yes.Click += async (_, _) =>
                    {
                        yes.IsEnabled = no.IsEnabled = false;
                        (said, var still) = await calls.PicturesOffAll(pictures);
                        deleting = said is null && still;
                        await Draw();
                    };
                };
                body.Children.Add(allRow);
            }
            body.Children.Add(Line(w.Get("chrome.footer"), 12, "TafsDimText"));
            var pair = new Button { Content = w.Get("chrome.pair"), Style = Look("TafsOutlineButton") };
            AutomationProperties.SetAutomationId(pair, "chrome.pair");
            pair.Click += (_, _) =>
            {
                // Pairing binds the approval key the extension trusts later: on the phone, so this says where to go.
                pairSaid = PlanqueChromes.PairLine(w);
                _ = Draw();
            };
            body.Children.Add(pair);
            if (pairSaid is { } p) body.Children.Add(Line(p, 13, "TafsAmberWords"));
            body.Children.Add(Line(w.Get("chrome.profile_note"), 12, "TafsDimText"));
        }

        _ = Draw();
        await dialog.ShowAsync();
    }
}
