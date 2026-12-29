using System.Text.Json;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;

namespace Tafs.App;

/// <summary>
/// Needs you's hand-overs in planque's hosted browser (Home's <c>your_turns</c> and <c>held_sends</c>): a "Your turn" step, a held send, and a held send that couldn't be shown. Open asks
/// planque for the hand's view as this device and shows it over the window, as Sign in again does. A held send's view is
/// planque's own page: what would be sent, Don't send and Send it, and what happened, all in planque's words. Not now, and OK
/// on a notice, is planque's signed decline. Closing a view reads Home again.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>Home's "Your turn" steps, as tafs cloud last listed them.</summary>
    IReadOnlyList<YourTurn> yourTurns = [];

    /// <summary>Home's held sends and their notices, as tafs cloud last listed them.</summary>
    IReadOnlyList<HeldSend> heldSends = [];

    /// <summary>Why the last Open, Not now or OK didn't go through, by hand.</summary>
    readonly Dictionary<string, string> handProblem = [];

    /// <summary>The hands being asked about now: their buttons wait until planque answers.</summary>
    readonly HashSet<string> handBusy = [];

    /// <summary>A hand's key: its grant and its hand, as planque names them.</summary>
    static string HandKey(string grant, string hand) => grant + "|" + hand;

    /// <summary>Home's hand-overs read again, with each Home read.</summary>
    /// <summary>Each of the two by itself: one that couldn't be read keeps what stood, and never the other from being taken.</summary>
    void ReadHands(JsonElement home, bool turns, bool sends)
    {
        if (turns) yourTurns = YourTurns.Read(home);
        if (sends) heldSends = HeldSends.Read(home);
        ShowHands();
    }

    /// <summary>Drawn on Needs you when it shows. Open and Not now only once this PC can sign at planque.</summary>
    void ShowHands()
    {
        if (Pages.Content is NeedsYouPage page)
            page.ShowHands(yourTurns, heldSends, handProblem, handBusy, canAsk: !sample && planqueReady);
    }

    /// <summary>
    /// Open on a turn or a held send: planque's view of the hand, asked for fresh as this device, shown over the window. A
    /// hand that no longer waits leaves the list and Home is read again; any other reason is said on its row.
    /// </summary>
    async Task OpenHandAsync(string grant, string hand, bool send)
    {
        if (sample || App.Sessions.Kept() is not { } session || !planqueReady) return;
        var key = HandKey(grant, hand);
        if (!handBusy.Add(key)) return;
        var w = App.Words;
        handProblem.Remove(key);
        ShowHands();
        var reading = sessions;
        string? why = null;
        Uri? view = null;
        var gone = false;
        try
        {
            var answer = await PlanqueDevicePostAsync(session, HeldSendAsk.ViewPath(session.Tenant, grant, hand), HeldSendAsk.Empty);
            if (answer is not { } said) why = w.Get("error.no_device_name");
            else if (send)
            {
                var (held, isGone, heldWhy) = HeldSendAsk.ReadView(w, said.Status, said.Body);
                (view, gone, why) = (held?.View, isGone, heldWhy);
            }
            else
            {
                gone = YourTurns.Gone(said.Status);
                var (turn, turnWhy) = YourTurns.ReadView(w, said.Status, said.Body);
                (view, why) = (turn?.View, turnWhy);
            }
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            why = w.Get("error.offline");
        }
        // Windows Hello closed: nothing was sent, and nothing is said.
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or System.Runtime.InteropServices.COMException
            or InvalidOperationException)
        {
            why = w.Get("error.needs_confirmation_first");
        }
        if (reading != sessions) return;
        handBusy.Remove(key);
        if (gone)
        {
            await HandEndedAsync(grant, hand);
            return;
        }
        // No WebView2 Runtime on this PC: the view can't show, and it says so rather than open nothing.
        if (view is not null && !SiteSignInSheet.CanShow()) (view, why) = (null, w.Get("error.ours"));
        if (view is null)
        {
            if (why is not null) handProblem[key] = why;
            ShowHands();
            return;
        }
        ShowHands();
        if (await ShowSiteSignInAsync(new SiteSignInView(view, null)) || reading != sessions) return;
        handProblem[key] = w.Get("error.ours");
        ShowHands();
    }

    /// <summary>
    /// Not now on a turn or a held send, and OK on a notice: planque's signed decline. Its row leaves once planque answers, or
    /// says it no longer waits; a refusal keeps it and says why.
    /// </summary>
    async Task DeclineHandAsync(string grant, string hand)
    {
        if (sample || App.Sessions.Kept() is not { } session || !planqueReady) return;
        var key = HandKey(grant, hand);
        if (!handBusy.Add(key)) return;
        var w = App.Words;
        handProblem.Remove(key);
        ShowHands();
        var reading = sessions;
        string? why = null;
        var ended = false;
        try
        {
            // It only ends the hand: the device key alone, no approval window and no Windows Hello (HeldSendAsk.SignDeclineAsync).
            using var device = TpmKey.Open(session.KeyName);
            async Task<string?> LoadDevice()
            {
                var devices = await KiffReadAsync(session.AccessToken, PlanqueProof.DevicesPath);
                var id = devices.Answer is { } read ? PlanqueProof.ThisDevice(read) : null;
                if (reading == sessions) deviceId = id;
                return id;
            }
            var signature = await HeldSendAsk.SignDeclineAsync(session.Tenant, deviceId, LoadDevice, device,
                () => SigningTime.Next(DateTimeOffset.UtcNow), grant, hand);
            // Signed out while the TPM signed: nothing is sent for the account that's gone.
            if (reading != sessions) return;
            (int Status, string Body)? answer = signature is null ? null
                : await KiffHttp.PlanquePostAsync(new Uri(PlanqueProof.Api, HeldSendAsk.DeclinePath(session.Tenant, grant, hand)),
                    HeldSendAsk.Empty, signature, w.Language);
            if (answer is not { } said) why = w.Get("error.no_device_name");
            else if (said.Status is >= 200 and <= 299 || YourTurns.Gone(said.Status)) ended = true;
            else why = SiteSignIn.Read(w, said.Status, said.Body).Why;
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            why = w.Get("error.offline");
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or System.Runtime.InteropServices.COMException
            or InvalidOperationException)
        {
            why = w.Get("error.needs_confirmation_first");
        }
        if (reading != sessions) return;
        handBusy.Remove(key);
        if (ended)
        {
            await HandEndedAsync(grant, hand);
            return;
        }
        if (why is not null) handProblem[key] = why;
        ShowHands();
    }

    /// <summary>A hand that ended leaves its list at once, and Home is read again for the rest.</summary>
    async Task HandEndedAsync(string grant, string hand)
    {
        yourTurns = yourTurns.Where(t => t.Grant != grant || t.Hand != hand).ToList();
        heldSends = heldSends.Where(s => s.Grant != grant || s.Hand != hand).ToList();
        handProblem.Remove(HandKey(grant, hand));
        ShowHands();
        if (cloudRead is { } read) await ReadHomeAsync(read);
    }

    /// <summary>Signed out: no hand, problem or ask is kept for the next account.</summary>
    void ForgetHands()
    {
        yourTurns = [];
        heldSends = [];
        handProblem.Clear();
        handBusy.Clear();
    }
}
