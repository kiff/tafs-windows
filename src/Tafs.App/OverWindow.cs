using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Tafs.App;

/// <summary>
/// A page over whatever the window shows, dialogs too: a layer of its own and no dialog, since what opens it is often one, and Windows
/// shows one at a time. It keeps the keyboard inside, follows the window's size, and gives the keyboard back as it closes.
/// </summary>
sealed class OverWindow
{
    readonly XamlRoot root;
    readonly Popup popup;
    readonly Grid layer;
    readonly UIElement? before;

    /// <param name="escaped">Escape was pressed: the page's own way back.</param>
    public OverWindow(XamlRoot root, ElementTheme theme, UIElement view, Action escaped)
    {
        this.root = root;
        before = FocusManager.GetFocusedElement(root) as UIElement;
        layer = new Grid
        {
            RequestedTheme = theme, FlowDirection = App.Direction, TabFocusNavigation = KeyboardNavigationMode.Cycle, Padding = new Thickness(24),
            Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(0x99, 0, 0, 0)), Children = { FirstPagesView.Framed(theme, view) },
        };
        layer.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Escape) { e.Handled = true; escaped(); } };
        popup = new Popup { XamlRoot = root, Child = layer };
        root.Changed += OnRoot;
        Sized();
        popup.IsOpen = true;
    }

    void Sized() => (layer.Width, layer.Height) = (root.Size.Width, root.Size.Height);
    void OnRoot(XamlRoot sender, XamlRootChangedEventArgs args) => Sized();

    /// <summary>Closed, and the keyboard back where it was; false when it was closed already.</summary>
    public bool Close()
    {
        if (!popup.IsOpen) return false;
        root.Changed -= OnRoot;
        popup.IsOpen = false;
        before?.Focus(FocusState.Programmatic);
        return true;
    }
}
