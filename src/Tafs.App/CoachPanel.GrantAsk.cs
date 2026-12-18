using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Coach;
using Tafs.Core.Kiff;

namespace Tafs.App;

/// <summary>
/// A connection's approval card asked of the phone (3.1), as the Mac's <c>PhoneAskArea</c> on its Setup approval card: where this PC
/// doesn't approve the card, Approve sends KIFF planque's approve of the card's grant (<see cref="ApprovalCard.PhoneGrantAsk"/>),
/// signed by this PC's device key with nothing asked of the person, since the ask grants nothing. The phone reads the grant itself,
/// shows it and signs only the same bytes. While it waits, the card says who it went to and the time left, with Cancel; once it's
/// over, how it ended, and Ask again after a decline or no answer. Approved, the thread is read again and the card shows the answer.
/// </summary>
public sealed partial class CoachPanel
{
    /// <summary>
    /// Asking the phone for planque's approve of a grant (its path and JCS body), reading the ask again, and this PC's Cancel; none for
    /// a session that can't ask, which keeps the gate line. <see cref="AskTenant"/> is the session's own account, the only one asked for.
    /// </summary>
    public Func<string, byte[], Task<Sent>>? AskPhoneGrant { get; set; }
    public Func<Asked, Task<Checked>>? ReadGrantAsk { get; set; }
    public Func<Asked, Task<Checked>>? CancelGrantAsk { get; set; }
    public string AskTenant { get; set; } = "";

    /// <summary>Each card's ask as last read, by the card's id: none before the first, and none again once it's cancelled.</summary>
    readonly Dictionary<string, HeldAsk> grantAsks = [];

    /// <summary>How often an open grant ask is read again: the phone's answer shows within this, and the time left with it.</summary>
    static readonly TimeSpan GrantAskReadEvery = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The ask's area in Approve's place, or none where this PC can't ask for this card: then the gate line stays. A card with an
    /// ask under way keeps its area while it's drawn again, even when the grant no longer reads as askable, so its end is shown.
    /// </summary>
    FrameworkElement? GrantAskArea(CoachThread thread, CoachCard c, PlanqueGrant? grant)
    {
        var w = App.Words;
        var asked = grantAsks.GetValueOrDefault(c.Id);
        var ask = AskPhoneGrant is not null ? ApprovalCard.PhoneGrantAsk(thread, c, grant, AskTenant) : null;
        if (ask is null && asked is null) return null;
        var now = HeldAskScreen.Shown(w, asked, DateTimeOffset.UtcNow, w.Get("approval.approve"));
        var area = new StackPanel { Spacing = 6 };
        AutomationProperties.SetAutomationId(area, "approval.phone-ask");
        if (now.Line is { } line) area.Children.Add(Words(line, 13, "TafsInkText"));
        if (now.Wait is { } wait) area.Children.Add(Words(wait, 12, "TafsDimText"));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (now.Cancel && CancelGrantAsk is not null && asked?.Asked is { } open)
        {
            var cancel = new Button { Content = w.Get("common.cancel"), Style = (Style)Application.Current.Resources["TafsOutlineButton"] };
            AutomationProperties.SetAutomationId(cancel, "approval.phone-ask-cancel");
            cancel.Click += (_, _) => _ = CancelGrantAskAsync(c.Id, open);
            row.Children.Add(cancel);
        }
        // Approve, before any ask and after a cancelled one; Ask again after a decline or no answer. Only while the card is still
        // askable: a grant approved, replaced or changed since asks nothing.
        if (ask is { } a && (now.Asks || now.AskAgain))
        {
            var on = !now.Busy && approving is null;
            var approve = new Button
            {
                Content = w.Get(now.AskAgain ? "approval.ask_again" : "approval.approve"),
                Style = (Style)Application.Current.Resources[on ? "TafsPrimary" : "TafsPrimaryOff"], IsEnabled = on,
            };
            AutomationProperties.SetAutomationId(approve, "approval.phone-ask-send");
            approve.Click += (_, _) => _ = AskGrantAsync(c.Id, a.Path, a.Body);
            row.Children.Add(approve);
        }
        if (row.Children.Count > 0) area.Children.Add(row);
        return area;
    }

    /// <summary>The ask sent, then read again until it's over; a sign-out on the way drops what comes back.</summary>
    async Task AskGrantAsync(string card, string path, byte[] body)
    {
        if (AskPhoneGrant is not { } send) return;
        var gen = generation;
        grantAsks[card] = new(Sending: true);
        Redraw();
        Sent sent;
        try { sent = await send(path, body); }
        catch (Exception) { sent = new(SentKind.Failed); }
        if (gen != generation)
        {
            // Signed out while it was being sent: an ask that reached the phone is cancelled at once, never left to expire there.
            if (sent is { Kind: SentKind.Asked, Asked: { } late } && CancelGrantAsk is { } cancelLate) _ = cancelLate(late);
            return;
        }
        switch (sent.Kind)
        {
            case SentKind.Asked when sent.Asked is { } asked:
                grantAsks[card] = new(Asked: asked);
                Redraw();
                await WaitOnGrantAskAsync(card, asked, gen);
                return;
            case SentKind.SignedOut:
                grantAsks.Remove(card);
                return;
            case SentKind.Refused:
                grantAsks[card] = new(Refused: sent.Refused, RefusedPhone: sent.RefusedPhone);
                break;
            case SentKind.NotAsked:
                grantAsks.Remove(card);
                break;
            default:
                grantAsks[card] = new(Failed: true);
                break;
        }
        Redraw();
    }

    /// <summary>
    /// The open ask read again every few seconds while it's this card's and not over: the card shows each read; approved, the thread
    /// is read again, so the card shows the phone's answer.
    /// </summary>
    async Task WaitOnGrantAskAsync(string card, Asked asked, int gen)
    {
        bool Current() => gen == generation && grantAsks.GetValueOrDefault(card)?.Asked?.Id == asked.Id;
        while (Current() && !Asks.IsOver(asked.Status) && !AskLines.PastGrace(asked, DateTimeOffset.UtcNow))
        {
            await Task.Delay(GrantAskReadEvery);
            if (!Current() || ReadGrantAsk is not { } read) return;
            Checked r;
            try { r = await read(asked); }
            catch (Exception) { r = new(CheckedKind.Failed); }
            if (!Current()) return;
            if (r is { Kind: CheckedKind.Now, Asked: { } fresh })
            {
                asked = fresh with { PhoneName = fresh.PhoneName.Length > 0 ? fresh.PhoneName : asked.PhoneName };
                if (asked.Status == AskStatus.Cancelled) grantAsks.Remove(card);
                else grantAsks[card] = new(Asked: asked);
            }
            if (asked.Status == AskStatus.Done)
            {
                // As the Mac's settleGrantAsk: the thread read again; a card still waiting on the person drops the ask's line, and
                // one answered keeps it.
                await LoadThreadAsync();
                if (Current() && thread is { } now && now.CardFor(card) is { Card.Waits: "owner" } && now.AnswerTo(card) is null)
                {
                    grantAsks.Remove(card);
                    Redraw();
                }
                return;
            }
            Redraw();
        }
        if (gen == generation) Redraw();
    }

    /// <summary>This PC's Cancel, as KIFF ends it (a miss): the card shows Approve again once KIFF says it's cancelled.</summary>
    async Task CancelGrantAskAsync(string card, Asked asked)
    {
        if (CancelGrantAsk is not { } cancel) return;
        var gen = generation;
        Checked done;
        try { done = await cancel(asked); }
        catch (Exception) { done = new(CheckedKind.Failed); }
        if (gen != generation || grantAsks.GetValueOrDefault(card)?.Asked?.Id != asked.Id) return;
        if (done is { Kind: CheckedKind.Now, Asked: { } fresh })
        {
            if (fresh.Status == AskStatus.Cancelled) grantAsks.Remove(card);
            else grantAsks[card] = new(Asked: fresh with { PhoneName = fresh.PhoneName.Length > 0 ? fresh.PhoneName : asked.PhoneName });
        }
        Redraw();
    }
}
