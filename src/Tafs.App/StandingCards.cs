using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.NeedsYou;

namespace Tafs.App;

/// <summary>
/// Cards on a page that's read again while somebody reads it, for Needs you and Your brief alike: each in a frame of its own that stays
/// from read to read (<see cref="KeptRows"/>), and the page holds on to the one that's being read when others come or go above it.
/// </summary>
internal static class StandingCards
{
    /// <summary>The page holds the card somebody reads (<see cref="ReadersPlace"/>); its ScrollViewer needs a VerticalAnchorRatio.</summary>
    public static void HoldTheOneRead(ScrollViewer page) => page.AnchorRequested += (_, e) => e.Anchor = Read(page, e.AnchorCandidates) ?? e.Anchor;

    /// <summary>A section's cards as they are now: what's in a frame is drawn anew, and the frame stays.</summary>
    public static void Show(ScrollViewer page, StackPanel section, IReadOnlyList<(string Key, UIElement Card)> cards) =>
        KeptRows.Show(section.Children, cards, f => (string)((Border)f).Tag, c => c.Key,
            c => new Border { Tag = c.Key, Child = c.Card, CanBeScrollAnchor = true }, (f, c) => KeptFocus.Around(page, (Border)f, () => ((Border)f).Child = c.Card),
            (from, to) => section.Children.Move((uint)from, (uint)to));

    static UIElement? Read(ScrollViewer page, IList<UIElement> cards)
    {
        var seen = cards.OfType<FrameworkElement>().ToList();
        var stand = seen.Select(card => new CardInSight(card.TransformToVisual(page).TransformPoint(default).Y, card.ActualHeight,
            () => KeptFocus.In(card) is not null, () => KeptFocus.Opened(card))).ToList();
        return ReadersPlace.Holds(stand, page.ViewportHeight) is { } at ? seen[at] : null;
    }
}
