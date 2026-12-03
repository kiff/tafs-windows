using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Tafs.Core.Home;
using Tafs.Core.Words;

namespace Tafs.App;

/// <summary>
/// Get tafs ready at the top of Home, as tafs cloud's <c>GET /v1/ready</c> says (<see cref="ReadyList"/>): "3 of 5 done" with a
/// bar over the steps that aren't optional, each step with its title, why and button (or what's done), the optional ones behind
/// Show, and Hide, which this PC keeps. Each step is ticked from the server's state, never a local flag.
/// </summary>
public sealed partial class OverviewPage
{
    /// <summary>A step's button: the window opens where that step is done, and reads the checklist again when it's back.</summary>
    public static event Action<ReadyGoes>? ReadyChosen;

    /// <summary>The Overview has shown: the window reads the checklist again.</summary>
    public static event Action? ReadyWanted;

    /// <summary>The checklist as last read; none hides it.</summary>
    ReadyList? ready;

    /// <summary>The optional steps are shown.</summary>
    bool optionalShown;

    /// <summary>Where this PC keeps that the checklist was hidden.</summary>
    static readonly string HiddenFile =
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "tafs", "ready-hidden");

    static bool Hidden()
    {
        try { return File.Exists(HiddenFile); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    static void Hide()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(HiddenFile)!);
            File.WriteAllText(HiddenFile, "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The checklist read again (none when the read failed, which hides it), and drawn.</summary>
    internal void ShowReady(ReadyList? read)
    {
        ready = read;
        DrawReady();
    }

    void DrawReady()
    {
        var w = App.Words;
        if (ready is not { } list || !list.Shows(Hidden()))
        {
            Ready.Visibility = Visibility.Collapsed;
            Ready.Child = null;
            return;
        }
        var stack = new StackPanel { Spacing = 12 };
        var head = new Grid { ColumnSpacing = 12 };
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new StackPanel { Spacing = 2 };
        var heading = Text(NewLines.Get(w, "ready.title"), 17, bold: true);
        AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        title.Children.Add(heading);
        title.Children.Add(Text(list.Progress(w), 13, soft: true));
        head.Children.Add(title);
        var hide = new Button { Content = NewLines.Get(w, "ready.hide"), Style = Look("TafsQuietButton"), VerticalAlignment = VerticalAlignment.Top };
        AutomationProperties.SetAutomationId(hide, "home.ready.hide");
        hide.Click += (_, _) =>
        {
            Hide();
            DrawReady();
        };
        Grid.SetColumn(hide, 1);
        head.Children.Add(hide);
        stack.Children.Add(head);
        stack.Children.Add(Progress(list.Fraction));
        foreach (var step in list.Counted) stack.Children.Add(Step(ReadyList.Line(w, step)));
        if (list.Optionals.Count > 0)
        {
            var more = new Grid { ColumnSpacing = 12 };
            more.ColumnDefinitions.Add(new ColumnDefinition());
            more.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            more.Children.Add(Text(NewLines.Get(w, "ready.optional"), 14, soft: true));
            if (!optionalShown)
            {
                var show = new Button { Content = NewLines.Get(w, "ready.show"), Style = Look("TafsQuietButton"), VerticalAlignment = VerticalAlignment.Center };
                AutomationProperties.SetAutomationId(show, "home.ready.show");
                show.Click += (_, _) =>
                {
                    optionalShown = true;
                    DrawReady();
                };
                Grid.SetColumn(show, 1);
                more.Children.Add(show);
            }
            stack.Children.Add(more);
            if (optionalShown) foreach (var step in list.Optionals) stack.Children.Add(Step(ReadyList.Line(w, step)));
        }
        stack.Children.Add(Text(NewLines.Get(w, "ready.leaves"), 12, soft: true));
        Ready.Child = stack;
        Ready.Visibility = Visibility.Visible;
    }

    /// <summary>The bar: the line colour, with what's done in green over it.</summary>
    static Grid Progress(double fraction)
    {
        var bar = new Grid { Height = 5 };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fraction, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - fraction, GridUnitType.Star) });
        var track = new Rectangle { RadiusX = 2.5, RadiusY = 2.5, Fill = (Brush)Application.Current.Resources["TafsLine"] };
        Grid.SetColumnSpan(track, 2);
        bar.Children.Add(track);
        bar.Children.Add(new Rectangle { RadiusX = 2.5, RadiusY = 2.5, Fill = (Brush)Application.Current.Resources["TafsOk"] });
        return bar;
    }

    /// <summary>A step: done ticked, to do (unknown too) an open circle; its title and why; its button, or the line in its place.</summary>
    static Grid Step(ReadyLine line)
    {
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var mark = line.Step.Done
            ? (FrameworkElement)new FontIcon { Glyph = "", FontSize = 14, Style = Look("TafsOkIcon") }
            : new Ellipse { Width = 14, Height = 14, StrokeThickness = 1.5, Stroke = (Brush)Application.Current.Resources["TafsDim"] };
        mark.VerticalAlignment = VerticalAlignment.Top;
        mark.Margin = new Thickness(0, 3, 0, 0);
        row.Children.Add(mark);
        var words = new StackPanel { Spacing = 2 };
        words.Children.Add(Text(line.Title, 15, bold: !line.Step.Done, soft: line.Step.Done));
        if (line.Why is { } why && !line.Step.Done) words.Children.Add(Text(why, 13, soft: true));
        if (line.InPlace is { } inPlace) words.Children.Add(Text(inPlace, 13));
        Grid.SetColumn(words, 1);
        row.Children.Add(words);
        if (line.Button is { } button)
        {
            var go = new Button { Content = button, Style = Look("TafsOutlineButton"), MinHeight = 36, Padding = new Thickness(14, 4, 14, 4), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetHelpText(go, line.Title);
            AutomationProperties.SetAutomationId(go, "home.ready." + line.Step.Id);
            var goes = line.Goes;
            go.Click += (_, _) => ReadyChosen?.Invoke(goes);
            Grid.SetColumn(go, 2);
            row.Children.Add(go);
        }
        AutomationProperties.SetName(row, line.Title);
        return row;
    }

    static TextBlock Text(string text, double size, bool bold = false, bool soft = false) => new()
    {
        Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Style = Look(soft ? "TafsSoftText" : "TafsInkText"),
        FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
    };
}
