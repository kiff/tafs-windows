using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Home;

namespace Tafs.App;

/// <summary>
/// Get tafs ready at the top of Home: tafs cloud's <c>GET /v1/ready</c>, read with the session as Home is, with each read of
/// Home's list and each time the Overview shows (so after a step's screen, it's read again on the way back). A read that fails
/// hides it. Each step's button opens where that step is done on this computer.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The checklist as last read; none hides it.</summary>
    ReadyList? readyList;

    /// <summary>The checklist read again; one that lands after another session began is dropped.</summary>
    async Task ReadReadyAsync(int reading)
    {
        if (cloudRead is not { } read) return;
        ReadyList? got;
        try { got = ReadyList.Of(await read(ReadyList.Path)); }
        catch (Exception) { got = null; }
        if (reading != sessions) return;
        readyList = got;
        if (Pages.Content is OverviewPage overview) overview.ShowReady(readyList);
    }

    /// <summary>A step's button, and the checklist read again when what it opened has closed.</summary>
    void ListenForReady()
    {
        OverviewPage.ReadyChosen += goes =>
        {
            switch (goes)
            {
                case ReadyGoes.Plans:
                    _ = OpenPlansFromReadyAsync();
                    break;
                case ReadyGoes.ConnectApps:
                    Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => i.Tag is Screen.ConnectApps);
                    break;
                case ReadyGoes.Coach:
                    OnNewTaf(this, new RoutedEventArgs());
                    break;
                case ReadyGoes.Card:
                    OnCoach(this, new RoutedEventArgs());
                    break;
                case ReadyGoes.Chrome:
                    if (ChromesCallsFor() is { } chromes) _ = ChromesThenReadyAsync(chromes);
                    break;
                case ReadyGoes.Pairing:
                    OpenPairing();
                    break;
            }
        };
        // Home shown, from the sidebar or back from a step's screen: read again, so a step done elsewhere is ticked.
        OverviewPage.ReadyWanted += () => _ = ReadReadyAsync(sessions);
        // Back from kiff.dev's upgrade page by its Open tafs: Choose a plan's offering, or Home's Get tafs ready, read again,
        // so the plan bought there shows, as KIFF says it. Also when the window was already in front, so no activation reads it.
        App.UpgradeReturned += () =>
        {
            if (Pages.Content is PlansPage plans) plans.CameBack();
            if (Pages.Content is OverviewPage) _ = ReadReadyAsync(sessions);
        };
        // Coach closed over the Overview: the job or the Card may be done now.
        CoachMode.Closed += () =>
        {
            if (Pages.Content is OverviewPage) _ = ReadReadyAsync(sessions);
        };
    }

    /// <summary>
    /// Get tafs ready's Choose: Choose a plan for whoever manages billing; anyone else goes to Plan &amp; usage, with Ask an admin,
    /// as on Linux. A press after another session began is dropped.
    /// </summary>
    async Task OpenPlansFromReadyAsync()
    {
        var reading = sessions;
        var manages = UsagePage.Calls is { } calls && await PlansPage.ManagesBillingAsync(calls);
        if (reading != sessions) return;
        if (manages) OpenBeside(typeof(PlansPage));
        else Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => i.Tag is Screen.Usage);
    }

    async Task ChromesThenReadyAsync(ChromesCalls chromes)
    {
        await ChromesDialog.ShowAsync(Root.XamlRoot, Root.ActualTheme, chromes);
        await ReadReadyAsync(sessions);
    }
}
