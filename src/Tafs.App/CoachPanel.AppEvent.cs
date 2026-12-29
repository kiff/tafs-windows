using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Coach;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// Coach's app-event card (approvals in Coach), as Android's <c>AppEventCard</c>: once a version is live, one card for each app
/// event it still waits on, drawn from the live dial's stop the card names (<see cref="AppEventCard.Stop"/>), under the taf's own
/// name, never in Coach's words. Approve opens the same filters sheet as Setup (<see cref="EventApprovalDialog"/>) and is the
/// dial's own approval; once it went through, the card is answered approved. Not now answers it declined. A card whose version
/// isn't the live one any more says a newer dial replaced it and approves nothing.
/// </summary>
public sealed partial class CoachPanel
{
    /// <summary>
    /// The dial's approval of an app event for a taf (tafs cloud's id), for whoever manages it on a PC that signs, as its Setup
    /// has it; none for anyone else, who gets no Approve.
    /// </summary>
    public Func<string, Func<int, KnobItem, Task<KnobEventResult>>?>? EventApprover { get; set; }

    /// <summary>Whether this person manages the taf (tafs cloud's id), whatever this PC can approve.</summary>
    public Func<string, bool>? ManagesTaf { get; set; }

    /// <summary>The app-event card whose filters sheet is open, so no second sheet opens over it.</summary>
    string? approvingEvent;

    UIElement AppEvent(CoachThread thread, CoachCard c)
    {
        var w = App.Words;
        if (AppEventCard.Outcome(w, thread, c.Id) is { } outcome)
        {
            var approved = thread.AnswerTo(c.Id)?.Text == AppEventCard.Approved;
            return QuestionsCardView.Outcome(outcome, Brush, approved ? "" : "", approved ? "TafsOk" : "TafsDim");
        }
        var lines = new StackPanel { Spacing = 10 };
        // No taf named: nothing to draw it from, as a replaced one.
        if (c.TafId is not { } tafId)
        {
            lines.Children.Add(Words(w.Get("knob.replaced"), 14, "TafsDimText"));
            return Framed(lines, false);
        }
        var taf = Tafs?.Invoke().FirstOrDefault(t => t.Id == tafId);
        if (!knobCards.ContainsKey(tafId) && knobReading.Add(tafId)) _ = ReadKnobCardAsync(tafId);
        var knob = knobCards.TryGetValue(tafId, out var read) ? read : null;
        var stop = knob is null ? null : AppEventCard.Stop(knob, c);
        if (knob is null && knobFailed.TryGetValue(tafId, out var why))
        {
            lines.Children.Add(Words(w.Get("common.could_not_read_why", ("what", w.Get("setup.app_events")), ("why", why)), 13, "TafsNoText"));
            lines.Children.Add(KnobAgain(tafId));
        }
        else if (knob is null)
            lines.Children.Add(new ProgressRing { IsActive = true, Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left });
        else if (stop is null)
            lines.Children.Add(Words(w.Get("knob.replaced"), 14, "TafsDimText"));
        // Never approved without naming whose event it is: while Home isn't read yet, the ring; once it is, a taf not on
        // this PC's list approves nothing, as a replaced one.
        else if (taf is null && Tafs?.Invoke() is not { Count: > 0 })
            lines.Children.Add(new ProgressRing { IsActive = true, Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left });
        else if (taf is null)
            lines.Children.Add(Words(w.Get("knob.replaced"), 14, "TafsDimText"));
        else
        {
            var eyebrow = Words(stop.Label, 11, "TafsEyebrow");
            eyebrow.Foreground = Brush("TafsAmber");
            lines.Children.Add(eyebrow);
            // Which taf this wakes, by its own name: Coach names the taf by id, and the person sees whose event they approve.
            var name = Words(taf.Name, 16, "TafsInkText");
            name.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
            lines.Children.Add(name);
            if (stop.Words.Length > 0) lines.Children.Add(Words(stop.Words, 14, "TafsInkText"));
            // Approved already: as Setup says it.
            if (!KnobEvent.Asks(stop)) lines.Children.Add(Words(w.Get("setup.listening"), 13, "TafsOkText"));
            else
            {
                var shown = thread.CardFor(c.Id);
                var busy = approvingEvent is not null || (shown is not null && answered.Contains(shown.Ref));
                var buttons = new WrapRow();
                // Only for whoever manages the taf, on a PC that signs; where it doesn't, they read where it's done on the phone.
                if (EventApprover?.Invoke(tafId) is { } approve && knob!.Version is not null)
                {
                    var on = !busy && answer is not null;
                    var go = new Button
                    {
                        Content = w.Get("knob.approve_event"), Style = (Style)Application.Current.Resources[on ? "TafsPrimary" : "TafsPrimaryOff"],
                        IsEnabled = on, Padding = new Thickness(18, 8, 18, 8),
                    };
                    AutomationProperties.SetAutomationId(go, "coach.app_event.approve");
                    AutomationProperties.SetName(go, w.Get("knob.approve_event") + ", " + stop.Label);
                    go.Click += (_, _) => _ = ApproveEventAsync(thread, c, tafId, approve);
                    buttons.Children.Add(go);
                }
                else if (AppEventCard.OnPhone(w, ManagesTaf?.Invoke(tafId) == true, global::Tafs.Core.Kiff.HeldAskScreen.InCoach) is { } onPhone)
                    lines.Children.Add(Words(onPhone, 13, "TafsSoftText"));
                var notNow = new Button
                {
                    Content = w.Get("common.not_now"), Style = (Style)Application.Current.Resources["TafsOutlineButton"],
                    IsEnabled = !busy && answer is not null, Padding = new Thickness(18, 8, 18, 8),
                };
                AutomationProperties.SetAutomationId(notNow, "coach.app_event.not_now");
                notNow.Click += (_, _) => _ = AnswerAsync(thread, c.Id, AppEventCard.Declined);
                buttons.Children.Add(notNow);
                lines.Children.Add(buttons);
            }
        }
        if (notes.Of(thread, c.Id) is { } note) lines.Children.Add(Words(note, 13, "TafsNoText"));
        return Framed(lines, false);
    }

    /// <summary>
    /// Approve: the dial read again first, so the sheet shows the stop as tafs cloud has it now and approves the live version;
    /// moved on since the card was drawn (a newer version live, the stop gone or approved), the card draws that instead and no
    /// sheet opens. Then the filters sheet and the dial's own approval; the dial as the try left it is kept for the card. Once
    /// it went through, the card is answered approved, so Coach goes on.
    /// </summary>
    async Task ApproveEventAsync(CoachThread thread, CoachCard c, string taf, Func<int, KnobItem, Task<KnobEventResult>> approve)
    {
        if (Read is not { } readCloud) return;
        approvingEvent = c.Id;
        notes.Forget(thread, c.Id);
        Redraw();
        try
        {
            var got = await readCloud(TafKnob.Path(taf));
            if (got.Answer is not { } a || TafKnob.Read(a) is not { } fresh)
            {
                notes.Keep(thread, c.Id, App.Words.Get("common.could_not_read_why", ("what", App.Words.Get("setup.app_events")),
                    ("why", got.Why ?? App.Words.Get("error.ours"))));
                return;
            }
            knobCards[taf] = fresh;
            if (AppEventCard.Stop(fresh, c) is not { } stop || !KnobEvent.Asks(stop) || fresh.Version is not { } version) return;
            var outcome = await EventApprovalDialog.ShowAsync(XamlRoot, ActualTheme, stop, version, approve);
            if (outcome.Knob is { } kept) knobCards[taf] = kept;
            approvingEvent = null;
            if (outcome.Approved) await AnswerAsync(thread, c.Id, AppEventCard.Approved);
        }
        finally
        {
            approvingEvent = null;
            Redraw();
        }
    }
}
