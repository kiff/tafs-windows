using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Connections;
using Tafs.Core.Home;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// The apps that signed a taf out, on Needs you (Home's <c>reconnects</c>), as the iPad's <c>ReconnectCard</c>. Sign in again signs that
/// taf's own connection in again, from here and from the brief alike, and no press ends without a word.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>Home's signed-out apps, as tafs cloud last listed them.</summary>
    IReadOnlyList<Reconnect> reconnects = [];

    /// <summary>Why the last Sign in again didn't go through, by row.</summary>
    readonly Dictionary<string, string> reconnectProblem = [];

    /// <summary>The row being signed in again: one at a time.</summary>
    string? reconnecting;

    void ReadReconnects(JsonElement home)
    {
        reconnects = Reconnect.Read(home);
        ShowReconnects();
    }

    /// <summary>
    /// Drawn on Needs you when it shows. A PC that can't approve has the words, and where it's done in the button's place; one that can,
    /// whose person's rights aren't read yet, its button off until they are, and never that it can't.
    /// </summary>
    void ShowReconnects()
    {
        if (Pages.Content is NeedsYouPage page)
            page.ShowReconnects(reconnects, reconnectProblem, reconnecting, ready: ConnectingFor() is not null,
                signsHere: App.Sessions.Kept() is { PasskeyId: not null } session && HaltResume.MayResume(session));
    }

    /// <summary>The brief's own decision on one, by the id both carry: Needs you with its row, and its sign-in over it where this PC can.</summary>
    void OpenReconnect(string id)
    {
        if (reconnects.FirstOrDefault(r => r.Id == id) is { } r) _ = ReconnectAsync(r);
    }

    /// <summary>
    /// That taf's connection signed in again, over the same sheet as its Setup's. Connect apps opens where tafs cloud names no connection;
    /// one signed in elsewhere by now reads Home again, so its row goes; one that a provider holds says why it can't be done in place.
    /// </summary>
    async Task ReconnectAsync(Reconnect r)
    {
        if (reconnecting is not null || ConnectingFor() is not { } connecting) return;
        if (r.Grant is not { } id)
        {
            Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => i.Tag is Screen.ConnectApps);
            return;
        }
        var (w, reading) = (App.Words, sessions);
        reconnectProblem.Remove(r.Id);
        reconnecting = r.Id;
        ShowReconnects();
        var home = false;
        try
        {
            var (grant, _, why) = await connecting.Read(id);
            if (reading != sessions) return;
            if (grant is null) reconnectProblem[r.Id] = why ?? w.Get("error.ours");
            else if (grant.SignsInThroughProvider) reconnectProblem[r.Id] = w.Get("connect.through_provider", ("vendor", grant.Vendor));
            else if (!grant.NeedsReconnect) home = true;
            else
            {
                var (root, theme, app) = (Content.XamlRoot, ((FrameworkElement)Content).ActualTheme, new ConnectApp(id) { Name = r.Vendor, Title = r.Vendor });
                // An app joined by a key asks for the key again, as its connection's own page does.
                home = grant.TakesKey && connecting.GiveKey is not null ? await KeyDialog.ShowAsync(root, theme, app, id, connecting)
                    : await ConnectDialog.ShowAsync(root, theme, app, id, connecting, again: true);
            }
        }
        finally
        {
            if (reading == sessions)
            {
                reconnecting = null;
                ShowReconnects();
            }
        }
        if (home && reading == sessions && cloudRead is { } read) await ReadHomeAsync(read);
    }

    /// <summary>Signed out: no row or problem is kept for the next account.</summary>
    void ForgetReconnects()
    {
        (reconnects, reconnecting) = ([], null);
        reconnectProblem.Clear();
    }
}
