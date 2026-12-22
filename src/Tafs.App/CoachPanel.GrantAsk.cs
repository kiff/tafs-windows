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

    /// <summary>Each card's ask, by the card's id: none before the first.</summary>
    readonly Dictionary<string, PhoneAsk> grantAsks = [];

    /// <summary>
    /// The ask's area in Approve's place, or none where this PC can't ask for this card: then the gate line stays. A card with an
    /// ask under way keeps its area while it's drawn again, even when the grant no longer reads as askable, so its end is shown.
    /// </summary>
    FrameworkElement? GrantAskArea(CoachThread thread, CoachCard c, PlanqueGrant? grant)
    {
        var w = App.Words;
        var phoneAsk = grantAsks.GetValueOrDefault(c.Id);
        var asked = phoneAsk?.State;
        var ask = AskPhone is not null ? ApprovalCard.PhoneGrantAsk(thread, c, grant, AskTenant) : null;
        if (ask is null && asked is null) return null;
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

    /// <summary>
    /// The ask sent, and waited on. Approved, the thread is read again, as the Mac's <c>settleGrantAsk</c>: a card still waiting on
    /// the person drops the ask's line, and one answered keeps it.
    /// </summary>
    async Task AskGrantAsync(string card, string path, byte[] body)
    {
        if (AskPhone is not { } calls || grantAsks.GetValueOrDefault(card) is { Waits: true }) return;
        var gen = generation;
        PhoneAsk? ask = null;
        bool Here() => gen == generation && grantAsks.GetValueOrDefault(card) == ask;
        ask = new PhoneAsk(calls(path, body), Here, () => { if (Here()) Redraw(); });
        grantAsks[card] = ask;
        if (await ask.AskAsync() != PhoneAskEnd.Approved) return;
        await LoadThreadAsync();
        if (!Here() || thread is not { } now || now.CardFor(card) is not { Card.Waits: "owner" } || now.AnswerTo(card) is not null) return;
        grantAsks.Remove(card);
        Redraw();
    }
}
