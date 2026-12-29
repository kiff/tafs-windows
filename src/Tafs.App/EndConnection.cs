using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Connections;
using Tafs.Core.Kiff;

namespace Tafs.App;

/// <summary>
/// Ending a connection, from an app's page and a browser's alike: asked first, naming the one taf it ends and what stops, then Windows Hello
/// in the same words, then planque, signed by this device.
/// </summary>
static class EndConnection
{
    /// <summary>
    /// The question; none when the person kept it. <paramref name="action"/> is planque's own ending where it sent one, asked in its words;
    /// else Remove access, or Cancel for a sign-in that waits.
    /// </summary>
    public static async Task<string?> AskAsync(XamlRoot root, ElementTheme theme, ConnectionsCalls calls, PlanqueGrant g, string? taf, GrantAction? action)
    {
        var w = App.Words;
        var cancel = action is null && AppConnections.Cancellable(g);
        var alsoStops = calls.AlsoStops?.Invoke(g) ?? [];
        var title = action?.Words ?? (cancel ? AppConnections.CancelTitle(w, g) : AppConnections.DisconnectTitle(w, g.Vendor, taf, alsoStops));
        var says = action is not null ? action.Stops
            : cancel ? w.Get("connect.cancel_sign_in.body", ("vendor", g.Vendor)) : AppConnections.DisconnectMessage(w, g.Vendor, taf, alsoStops, g.TakesKey);
        var ask = new ContentDialog
        {
            XamlRoot = root, RequestedTheme = theme, Title = title,
            Content = says is null ? null : new TextBlock { Text = says, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = action?.Words ?? (cancel ? AppConnections.CancelWord(w, g) : w.Get("connect.disconnect_button")),
            CloseButtonText = cancel ? w.Get("connect.cancel_sign_in.keep_waiting") : w.Get("common.cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        return await ask.ShowAsync() == ContentDialogResult.Primary ? title : null;
    }
}
