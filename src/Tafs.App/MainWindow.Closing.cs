using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Tafs.App;

/// <summary>
/// A message written with no internet waits in the running app alone (<see cref="Tafs.Core.Coach.ChatBoxes"/>), so an app that closes loses
/// it. Closing asks once, only while something waits, whatever chat it's in, and so does another language, which starts tafs again.
/// Nothing waits: tafs closes as it always did.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>What ends the app, each with its own words: the question, the answer that stays, and the one that goes.</summary>
    enum Leaving { Close, Language }

    static (string Question, string Stay, string Go) WordsFor(Leaving why) => why == Leaving.Close
        ? ("chat.offline.close_waiting", "chat.offline.keep_open", "chat.offline.close_anyway")
        : ("chat.offline.language_waiting", "chat.offline.keep_language", "chat.offline.change_anyway");

    /// <summary>The question on screen, or none. A second press on the window's X while it stands asks nothing new.</summary>
    Task<bool>? closingAsked;

    /// <summary>They said Close anyway: the window goes, and nothing is asked on its way out.</summary>
    bool closesAnyway;

    /// <summary>Once, from the constructor.</summary>
    void AskBeforeClosing() => AppWindow.Closing += async (_, e) =>
    {
        if (closesAnyway || !App.Boxes.Waits) return;
        // Windows takes the answer as this returns, so the window stays, and closes by itself on Close anyway.
        e.Cancel = true;
        if (closingAsked is not null || !await MayLeaveAsync(Leaving.Close)) return;
        closesAnyway = true;
        Close();
    };

    /// <summary>True when nothing waits for the internet, or the person goes on anyway. Asked before anything that ends the app.</summary>
    async Task<bool> MayLeaveAsync(Leaving why)
    {
        if (!App.Boxes.Waits) return true;
        try { return await (closingAsked ??= AskLeavingAsync(WordsFor(why))); }
        finally { closingAsked = null; }
    }

    /// <summary>A layer over the window, and not a dialog: tafs may be closed while a dialog is open, and Windows shows one at a time.</summary>
    Task<bool> AskLeavingAsync((string Question, string Stay, string Go) words)
    {
        // Closed from the taskbar while it was minimized: the question is seen.
        if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized } minimized) minimized.Restore();
        Activate();
        var w = App.Words;
        var theme = Root.ActualTheme;
        var root = Root.XamlRoot;
        var before = FocusManager.GetFocusedElement(root) as Control;
        var ended = new TaskCompletionSource<bool>();
        var said = new TextBlock
        {
            Text = w.Get(words.Question), FontSize = 16, TextWrapping = TextWrapping.Wrap, Foreground = ChatViews.ThemeBrush(theme, "TafsInk"),
        };
        var keep = new Button { Content = w.Get(words.Stay), Style = (Style)Application.Current.Resources["TafsPrimary"], Padding = new Thickness(18, 8, 18, 8) };
        AutomationProperties.SetAutomationId(keep, "closing.keep");
        var close = new Button { Content = w.Get(words.Go), Style = (Style)Application.Current.Resources["TafsOutlineButton"], Padding = new Thickness(18, 8, 18, 8) };
        AutomationProperties.SetAutomationId(close, "closing.close");
        var panel = new StackPanel
        {
            Spacing = 20, MaxWidth = 420,
            Children = { said, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { keep, close } } },
        };
        var layer = new Grid
        {
            RequestedTheme = theme, FlowDirection = App.Direction, TabFocusNavigation = KeyboardNavigationMode.Cycle, Padding = new Thickness(24),
            Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(0x99, 0, 0, 0)), Children = { FirstPagesView.Framed(theme, panel) },
        };
        AutomationProperties.SetName(layer, said.Text);
        var popup = new Popup { XamlRoot = root, Child = layer };
        void Sized() => (layer.Width, layer.Height) = (root.Size.Width, root.Size.Height);
        void OnRoot(XamlRoot sender, XamlRootChangedEventArgs args) => Sized();
        void End(bool closes)
        {
            if (!popup.IsOpen) return;
            root.Changed -= OnRoot;
            popup.IsOpen = false;
            if (!closes) before?.Focus(FocusState.Programmatic);
            ended.SetResult(closes);
        }
        keep.Click += (_, _) => End(false);
        close.Click += (_, _) => End(true);
        // Enter on the way in keeps it open, and so does Escape.
        keep.Loaded += (_, _) => keep.Focus(FocusState.Programmatic);
        layer.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Escape) { e.Handled = true; End(false); } };
        root.Changed += OnRoot;
        Sized();
        popup.IsOpen = true;
        return ended.Task;
    }
}
