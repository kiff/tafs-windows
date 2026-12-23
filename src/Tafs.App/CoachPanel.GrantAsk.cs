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
    /// An act's ask as the session, by its path and body (<see cref="PhoneAsk"/>): planque's approve of a grant here, Coach's tools
    /// in their row. None for a session that can't ask, which keeps the gate line. <see cref="AskTenant"/> is the session's own
    /// account, the only one asked for.
    /// </summary>
    public Func<string, byte[], PhoneAskCalls>? AskPhone { get; set; }
    public string AskTenant { get; set; } = "";

    /// <summary>Adding this PC with a phone (<see cref="DoorAnswer.AddPhone"/>), where this session doesn't approve here; none otherwise.</summary>
    public Action? AddPhone { get; set; }

    /// <summary>"Add this Windows PC", under a line that says it can't approve: what makes the approval possible, one tap away.</summary>
    static Button AddPhoneButton(Action add)
    {
        var button = new Button { Content = global::Tafs.Core.Pairing.PairingScreen.ViewOnly(App.Words).Add, Style = (Style)Application.Current.Resources["TafsPrimary"] };
        AutomationProperties.SetAutomationId(button, "approval.add-phone");
        button.Click += (_, _) => add();
        return button;
    }

    /// <summary>Each card's ask, by the card's id: none before the first.</summary>
    readonly Dictionary<string, PhoneAsk> grantAsks = [];

    /// <summary>
    /// The ask's area in Approve's place, or none where this PC can't ask for this card: then the gate line stays. A card with an
    /// ask under way keeps its area while it's drawn again, even when the grant no longer reads as askable, so its end is shown.
    /// </summary>
    /// <param name="signCard">Asking for the taf's own Card, where that's what waits (<see cref="ApproveOnPhone"/>).</param>
    FrameworkElement? GrantAskArea(CoachThread thread, CoachCard c, PlanqueGrant? grant, Func<Task>? signCard = null)
    {
        var w = App.Words;
        var phoneAsk = grantAsks.GetValueOrDefault(c.Id);
        var asked = phoneAsk?.State;
        var ask = AskPhone is not null ? ApprovalCard.PhoneGrantAsk(thread, c, grant, AskTenant) : null;
        var send = ask is { } a ? () => AskGrantAsync(c.Id, a.Path, a.Body) : signCard;
        if (send is null && asked is null)
        {
            // Not added with a phone yet, so there's none to ask: the gate's line, and the way to add one. Not under a request no
            // phone approves either.
            if (AskPhone is not null || AddPhone is not { } first || !ApprovalCard.ApprovedHere(c, grant)) return null;
            var none = new StackPanel { Spacing = 6 };
            none.Children.Add(Words(ApprovalCard.GateLine(w, c, grant), 13, "TafsSoftText"));
            none.Children.Add(AddPhoneButton(first));
            return none;
        }
        var now = HeldAskScreen.Shown(w, asked, DateTimeOffset.UtcNow, w.Get("approval.approve"));
        var area = new StackPanel { Spacing = 6 };
        AutomationProperties.SetAutomationId(area, "approval.phone-ask");
        if (now.Line is { } line) area.Children.Add(Words(line, 13, "TafsInkText"));
        if (now.Wait is { } wait) area.Children.Add(Words(wait, 12, "TafsDimText"));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (now.Cancel && phoneAsk is not null)
        {
            var cancel = new Button { Content = w.Get("common.cancel"), Style = (Style)Application.Current.Resources["TafsOutlineButton"] };
            AutomationProperties.SetAutomationId(cancel, "approval.phone-ask-cancel");
            cancel.Click += (_, _) => _ = phoneAsk.CancelAsync();
            row.Children.Add(cancel);
        }
        // Approve, before any ask and after a cancelled one; Ask again after a decline or no answer. Only while the card is still
        // askable: a grant approved, replaced or changed since asks nothing.
        // Check again reads the ask that was sent, so it stands even then.
        if (now.CheckAgain) send ??= () => ReadAskAgainAsync(c.Id);
        if (send is not null && now.Button)
        {
            var on = !now.Busy && approving is null;
            var approve = new Button
            {
                Content = now.ButtonWords(w, w.Get("approval.approve")),
                Style = (Style)Application.Current.Resources[on ? "TafsPrimary" : "TafsPrimaryOff"], IsEnabled = on,
            };
            AutomationProperties.SetAutomationId(approve, "approval.phone-ask-send");
            approve.Click += (_, _) => _ = send();
            row.Children.Add(approve);
        }
        if (now.AddPhone && AddPhone is { } add) row.Children.Add(AddPhoneButton(add));
        if (row.Children.Count > 0) area.Children.Add(row);
        return area;
    }

    /// <summary>
    /// The ask sent, and waited on. Approved, the thread is read again, as the Mac's <c>settleGrantAsk</c>: a card still waiting on
    /// the person drops the ask's line, and one answered keeps it.
    /// </summary>
    async Task AskGrantAsync(string card, string path, byte[] body)
    {
        if (await AskOnCardAsync(card, path, body) != PhoneAskEnd.Approved) return;
        await LoadThreadAsync();
        SettleAsk(card);
    }

    /// <summary>An ask whose end couldn't be read, read again on a card that no longer asks for anything new.</summary>
    async Task ReadAskAgainAsync(string card)
    {
        if (grantAsks.GetValueOrDefault(card) is not { Unread: true } ask || await ask.AskAsync() != PhoneAskEnd.Approved) return;
        await LoadThreadAsync();
        SettleAsk(card);
    }

    /// <summary>One act asked of the phone from a card, its lines drawn there while it waits.</summary>
    async Task<PhoneAskEnd> AskOnCardAsync(string card, string path, byte[] body)
    {
        if (AskPhone is not { } calls || grantAsks.GetValueOrDefault(card) is { Waits: true }) return PhoneAskEnd.Dropped;
        // One whose end couldn't be read is read again, never sent twice.
        var act = PhoneAsk.ActOf(path, body);
        if (grantAsks.GetValueOrDefault(card) is { } before && before.ReadsAgain(act)) return await before.AskAsync();
        var gen = generation;
        PhoneAsk? ask = null;
        bool Here() => gen == generation && grantAsks.GetValueOrDefault(card) == ask;
        ask = new PhoneAsk(calls(path, body), Here, () => { if (Here()) Redraw(); }) { Act = act };
        grantAsks[card] = ask;
        return await ask.AskAsync();
    }

    /// <summary>An approved ask's line goes from a card that still waits on the person, so its next step can be asked.</summary>
    void SettleAsk(string card)
    {
        if (grantAsks.GetValueOrDefault(card)?.State?.Asked is not { Status: AskStatus.Done }
            || thread is not { } now || now.CardFor(card) is not { Card.Waits: "owner" } || now.AnswerTo(card) is not null) return;
        grantAsks.Remove(card);
        Redraw();
    }
}
