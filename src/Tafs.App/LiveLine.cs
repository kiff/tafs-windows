using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace Tafs.App;

/// <summary>
/// A line that says itself as it changes, to a screen reader. A live setting alone says how to read it, not that it changed,
/// and a line just made isn't known to a reader yet; so each time it's shown or its words change, the line's own automation
/// peer raises a notification that carries its words. Only a text or an info bar can be one: a panel or a border has no
/// peer. Every live line in the app is marked here, and nowhere else.
/// </summary>
static class LiveLine
{
    /// <summary>A line made with its words, said as it appears, and again whenever they change.</summary>
    public static TextBlock Say(TextBlock line, AutomationLiveSetting how = AutomationLiveSetting.Polite) =>
        Mark(line, how, onShown: true, shownBy: null, () => line.Text, TextBlock.TextProperty);

    /// <summary>
    /// A line that stands in its page, said whenever its words change or it's shown: by itself, or by
    /// <paramref name="shownBy"/>, the panel around it that opens and closes.
    /// </summary>
    public static TextBlock Watch(TextBlock line, AutomationLiveSetting how = AutomationLiveSetting.Polite, FrameworkElement? shownBy = null) =>
        Mark(line, how, onShown: false, shownBy, () => line.Text, TextBlock.TextProperty);

    /// <summary>A bar that stands in its window, said whenever it opens or its words change.</summary>
    public static InfoBar Watch(InfoBar bar, AutomationLiveSetting how = AutomationLiveSetting.Polite) =>
        Mark(bar, how, onShown: false, shownBy: null, () => string.Join(". ", new[] { bar.Title, bar.Message }.Where(s => !string.IsNullOrWhiteSpace(s))),
            InfoBar.IsOpenProperty, InfoBar.TitleProperty, InfoBar.MessageProperty);

    static T Mark<T>(T element, AutomationLiveSetting how, bool onShown, FrameworkElement? shownBy, Func<string> words, params DependencyProperty[] says)
        where T : FrameworkElement
    {
        AutomationProperties.SetLiveSetting(element, how);
        void Changed() => Raise(element, shownBy, how, words());
        if (onShown) element.Loaded += (_, _) => Changed();
        element.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (_, _) => Changed());
        shownBy?.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (_, _) => Changed());
        foreach (var said in says) element.RegisterPropertyChangedCallback(said, (_, _) => Changed());
        return element;
    }

    // Only what's on the screen, with words. A newer change of the same line takes the place of one not said yet, so a line
    // that moves on fast is heard where it stands.
    static void Raise(FrameworkElement element, FrameworkElement? shownBy, AutomationLiveSetting how, string words)
    {
        if (!Heard(element.IsLoaded, element.Visibility, shownBy?.Visibility, element is InfoBar { IsOpen: false }, words)) return;
        var peer = FrameworkElementAutomationPeer.FromElement(element) ?? FrameworkElementAutomationPeer.CreatePeerForElement(element);
        peer?.RaiseNotificationEvent(AutomationNotificationKind.Other,
            how == AutomationLiveSetting.Assertive ? AutomationNotificationProcessing.ImportantMostRecent : AutomationNotificationProcessing.MostRecent,
            words, "tafs.live-line." + (AutomationProperties.GetAutomationId(element) is { Length: > 0 } id ? id : element.GetHashCode().ToString()));
    }

    /// <summary>Whether a change is said: the line is drawn, it and the panel showing it are visible, and it has words.</summary>
    static bool Heard(bool loaded, Visibility line, Visibility? panel, bool closed, string words) =>
        loaded && line == Visibility.Visible && panel is null or Visibility.Visible && !closed && !string.IsNullOrWhiteSpace(words);
}
