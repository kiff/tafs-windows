using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// A setting's ⓘ sheet: tafs cloud's title, then each section's heading and text, as served. It only reads. The same view
/// opens as a dialog from the ⓘ and, for a screenshot (<c>--page taf-door-answers-sheet</c>), on a panel over the window.
/// </summary>
static class SettingSheet
{
    /// <summary>The sheet as a dialog over the window, closed with Done.</summary>
    public static async Task ShowAsync(XamlRoot root, ElementTheme theme, DoorSettingSheet sheet) =>
        await new ContentDialog
        {
            XamlRoot = root, RequestedTheme = theme, Title = sheet.Title,
            Content = new ScrollViewer { Content = Body(sheet), MaxHeight = 520 }, CloseButtonText = App.Words.Get("common.done"),
        }.ShowAsync();

    /// <summary>
    /// For a screenshot: the same title, sections and Done on a panel over the window, since a dialog opens in a popup layer
    /// the window's picture doesn't hold.
    /// </summary>
    public static UIElement Preview(DoorSettingSheet sheet, ElementTheme theme)
    {
        var title = Words(sheet.Title, 20, "TafsInkText");
        title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        var panel = new StackPanel { Spacing = 18 };
        panel.Children.Add(title);
        panel.Children.Add(Body(sheet));
        panel.Children.Add(new Button
        {
            Content = App.Words.Get("common.done"), HorizontalAlignment = HorizontalAlignment.Stretch, IsHitTestVisible = false, IsTabStop = false,
        });
        return new Grid
        {
            Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(0x66, 0, 0, 0)),
            Children =
            {
                new Border
                {
                    Width = 460, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Padding = new Thickness(24), CornerRadius = new CornerRadius(8), RequestedTheme = theme,
                    Background = ChatViews.ThemeBrush(theme, "TafsBackground"), Child = panel,
                },
            },
        };
    }

    /// <summary>Each section: its heading (a level-2 heading for a screen reader), then its text.</summary>
    static StackPanel Body(DoorSettingSheet sheet)
    {
        var body = new StackPanel { Spacing = 14 };
        foreach (var section in sheet.Sections)
        {
            var heading = Words(section.Heading, 14, "TafsInkText");
            heading.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
            var part = new StackPanel { Spacing = 4 };
            part.Children.Add(heading);
            part.Children.Add(Words(section.Text, 13, "TafsSoftText"));
            body.Children.Add(part);
        }
        return body;
    }

    static TextBlock Words(string text, double size, string style) =>
        new() { Text = App.Drawn(text), TextReadingOrder = App.ReadingOrder(text), FontSize = size, TextWrapping = TextWrapping.Wrap, Style = Look(style) };

    static Style Look(string key) => (Style)Application.Current.Resources[key];
}
