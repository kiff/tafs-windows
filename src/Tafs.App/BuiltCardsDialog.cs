using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Coach;

namespace Tafs.App;

/// <summary>
/// The Cards tafs cloud built from the agreed rules (<c>built_cards</c>), on their own screen before anything is signed: KIFF's
/// title, then each Card's title and lines, as KIFF's preview worded exactly the bytes this PC signs. Never tafs cloud's
/// relayed preview. Approve goes on to Windows Hello; Cancel, Escape or closing it signs and sends nothing.
/// </summary>
static class BuiltCardsDialog
{
    static Style Look(string key) => (Style)Application.Current.Resources[key];

    static TextBlock Line(string text, double size, string style) => new() { Text = App.Drawn(text), TextReadingOrder = App.ReadingOrder(text), FontSize = size, TextWrapping = TextWrapping.Wrap, Style = Look(style) };

    public static async Task<bool> ShowAsync(XamlRoot root, ElementTheme theme, string title, IReadOnlyList<CardWords> cards)
    {
        var w = App.Words;
        var body = new StackPanel { Spacing = 8, MinWidth = 420 };
        foreach (var card in cards)
        {
            if (card.Title.Length > 0) body.Children.Add(Line(card.Title, 14, "TafsInkText"));
            foreach (var line in card.Lines) body.Children.Add(Line(line, 13, "TafsSoftText"));
        }
        var dialog = new ContentDialog
        {
            XamlRoot = root, RequestedTheme = theme, Title = App.Drawn(title),
            Content = new ScrollViewer { Content = body, MaxHeight = 520 },
            PrimaryButtonText = w.Get("approval.approve"), CloseButtonText = w.Get("common.cancel"), DefaultButton = ContentDialogButton.Close,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
