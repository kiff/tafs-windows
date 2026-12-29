using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Tafs.App;

/// <summary>
/// The keyboard's focus over a list that's drawn again. The button somebody stands on is made anew with its card, and Windows then hands
/// the focus to whatever comes next and scrolls there: it goes to the same button of the same card, and the page doesn't move for it.
/// </summary>
internal static class KeptFocus
{
    /// <summary>
    /// Draws <paramref name="card"/>'s content again. The button with the focus in it is known by its id, else by its words; where the card
    /// has none like it any more, the focus is where Windows put it.
    /// </summary>
    public static void Around(ScrollViewer page, FrameworkElement card, Action draw)
    {
        if (In(card) is not { } stood)
        {
            draw();
            return;
        }
        var (known, how) = (KnownBy(stood), stood.FocusState);
        page.BringIntoViewOnFocusChange = false;
        draw();
        page.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (!stood.IsLoaded && Find(card, known) is { IsEnabled: true } again) again.Focus(how);
            page.BringIntoViewOnFocusChange = true;
        });
    }

    /// <summary>
    /// The keyboard goes into <paramref name="part"/>, which took the place of what it stood on: to the control with <paramref name="id"/> where
    /// that's drawn, else to the first that takes it. Left alone it would fall to the window's first, the sidebar.
    /// </summary>
    public static void Into(FrameworkElement part, string? id = null) => part.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        ((id is null ? null : Named(part, id)) ?? FocusManager.FindFirstFocusableElement(part) as Control)?.Focus(FocusState.Programmatic));

    static Control? Named(DependencyObject under, string id)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(under); i++)
        {
            var child = VisualTreeHelper.GetChild(under, i);
            if (child is Control c && AutomationProperties.GetAutomationId(c) == id) return c;
            if (Named(child, id) is { } found) return found;
        }
        return null;
    }

    /// <summary>What has the focus in <paramref name="card"/>; none where it's elsewhere.</summary>
    public static Control? In(FrameworkElement card) =>
        card.XamlRoot is { } root && FocusManager.GetFocusedElement(root) is Control stood && Holds(card, stood) ? stood : null;

    /// <summary>Whether something that folds stands open in <paramref name="card"/>.</summary>
    public static bool Opened(DependencyObject card) =>
        card is Expander { IsExpanded: true } || Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(card)).Any(i => Opened(VisualTreeHelper.GetChild(card, i)));

    static (string Id, string Name) KnownBy(Control c) => (AutomationProperties.GetAutomationId(c), AutomationProperties.GetName(c));

    static bool Holds(DependencyObject card, DependencyObject? inside)
    {
        for (; inside is not null; inside = VisualTreeHelper.GetParent(inside))
            if (ReferenceEquals(inside, card)) return true;
        return false;
    }

    static Control? Find(DependencyObject under, (string Id, string Name) known)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(under); i++)
        {
            var child = VisualTreeHelper.GetChild(under, i);
            if (child is Control c && (known.Id.Length > 0 || known.Name.Length > 0) && KnownBy(c) == known) return c;
            if (Find(child, known) is { } found) return found;
        }
        return null;
    }
}
