using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Missions;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// Your brief, as the iPad's (Missions design v2.1): read with Home's list from tafs cloud's <c>GET /v1/brief</c>; once it
/// has something in it, it takes Needs you's place in the sidebar under tafs cloud's name for it ("Your brief"), and Needs
/// you stays one click away under it. A 404 or a brief with nothing in it keeps Needs you as today, and a page that's open is
/// never swapped for the other while it's read (<see cref="BriefPlace"/>).
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>The brief as last read; none keeps Needs you.</summary>
    Brief? brief;

    /// <summary>Held calls that are over, which a read of the brief may still name.</summary>
    readonly CallsOver callsOver = new();

    /// <summary>The label the brief is narrowed to; none is All.</summary>
    string? briefLabel;

    /// <summary>Labels chosen so far: an answer for one that was chosen before another is dropped.</summary>
    int briefChoices;

    /// <summary>Needs you was opened from the brief, or was open as it came: its row shows Needs you until another screen is chosen.</summary>
    bool needsYouUnderBrief;

    /// <summary>KIFF lets this person use Coach: the next move's Start opens it.</summary>
    bool mayUseCoach;

    /// <summary>The brief, with each read of Home's list; one that lands after another session began is dropped.</summary>
    async Task ReadBriefAsync(Func<string, Task<CloudRead>> read, int reading)
    {
        var label = briefLabel;
        var answer = await read(Brief.Path(label));
        // Another label was chosen meanwhile, and its own read has the brief.
        if (reading != sessions || label != briefLabel) return;
        if (BriefPlace.RanEmpty(label, answer))
        {
            briefLabel = null;
            await ReadBriefAsync(read, reading);
            return;
        }
        ShowBrief(BriefPlace.After(brief, answer));
    }

    /// <summary>The brief as it is now: on its row, and on its page while that's open.</summary>
    void ShowBrief(Brief? now)
    {
        brief = BriefPlace.Without(now, callsOver.Ids);
        if (needsYouRow is { } row) ShowCount(row, App.Words, NeedsYouTitle);
        if (!ReferenceEquals(Nav.SelectedItem, needsYouRow)) return;
        var open = Pages.Content is BriefPage ? BriefPlace.Open.Brief : Pages.Content is NeedsYouPage ? BriefPlace.Open.NeedsYou : BriefPlace.Open.Other;
        switch (BriefPlace.On(open, brief is not null))
        {
            case BriefPlace.Then.NeedsYouUnderIt: needsYouUnderBrief = true; break;
            case BriefPlace.Then.NeedsYou: ShowNeedsYou(); break;
        }
        if (Pages.Content is BriefPage page && brief is { } b) page.Take(BriefOpeningOf(b));
    }

    /// <summary>
    /// KIFF's held calls, read again: one that's over, answered on the phone, here or run out, leaves an open brief at once. Whether any is.
    /// </summary>
    bool HeldCallsInBrief(IReadOnlyList<HeldCall> now)
    {
        var over = callsOver.Read(now.Select(h => h.KiffId), heldUnread);
        if (brief is not null) ShowBrief(brief);
        return over.Count > 0;
    }

    /// <summary>The sidebar row's name: tafs cloud's for the brief once there is one, else Needs you.</summary>
    string NeedsYouTitle => brief is { Words.Tab.Length: > 0 } b ? b.Words.Tab : needsYouTitle;

    /// <summary>The row chosen: the brief when there is one, else Needs you, as the iPad's tab.</summary>
    void ShowNeedsYouOrBrief()
    {
        if (brief is { } b && !needsYouUnderBrief) Pages.Navigate(typeof(BriefPage), BriefOpeningOf(b));
        else ShowNeedsYou();
    }

    /// <summary>Needs you, its steps and unproven calls, and the hold asked for, as before the brief.</summary>
    void ShowNeedsYou()
    {
        Pages.Navigate(typeof(NeedsYouPage), new NeedsYouPage.Opened(held, heldUnread, HeldAsRead));
        if (Pages.Content is NeedsYouPage page)
        {
            page.ShowUnproven(unproven, rights.AnswersHolds);
            page.Show(held, heldUnread, HeldAsRead);
        }
        ShowNeedsYouOrder();
        ShowSteps();
        ShowCoachWaiting();
        ShowSignInNeeds();
        ShowReconnects();
        ShowRanOut();
        ShowHands();
        ShowRefusals();
        ShowRepliesWaiting();
        ShowCardUnits();
        ShowHeldReplies();
        ShowAlertsCard();
        _ = ReadUnprovenAsync(sessions);
        ShowRequestedHold();
    }

    BriefOpening BriefOpeningOf(Brief b)
    {
        var w = App.Words;
        // What Needs you holds that the brief doesn't show, matched item by item: its held calls and steps by their refs,
        // and every unproven call, which the brief can't carry.
        var items = held.Where(h => h.KiffId is not null).Select(h => $"hold:{h.KiffId}").Concat(listedSteps.Select(s => $"step:{s.Handoff}")).ToList();
        var beyond = Brief.NeedsYouBeyond(items, unproven.Count, b.Decisions, NeedsYouShown());
        return new BriefOpening(b, briefLabel, beyond > 0 ? w.Count("needs_you.count", beyond) : null,
            Filter: async label =>
            {
                if (cloudRead is not { } read) return null;
                var (reading, choice) = (sessions, ++briefChoices);
                var answer = (await read(Brief.Path(label))).Answer;
                if (reading != sessions || choice != briefChoices || answer is not { } json || Brief.Read(json) is not { } sent) return null;
                var narrowed = BriefPlace.Without(sent, callsOver.Ids)!;
                (briefLabel, brief) = (label, narrowed);
                return narrowed;
            },
            Answer: OpenDecision,
            Later: async d =>
            {
                if (cloudSend is not { } send) return w.Get("error.offline");
                var r = await send(Brief.LaterPath(d.Id), "{}"u8.ToArray());
                return r.Answer is not null ? null : r.Why ?? w.Get("error.ours");
            },
            Log: async mission =>
                cloudRead is { } read && (await read(MissionLog.Path(mission))).Answer is { } json ? MissionLog.Read(w, json) : null,
            // Start opens Coach for someone who may use it, with the move's words in its box, as the iPad's startNextMove.
            StartMove: mayUseCoach ? move => CoachMode.Write(move.Words, newConversation: false) : null,
            OpenNeedsYou: () =>
            {
                needsYouUnderBrief = true;
                ShowNeedsYou();
            },
            TafOf: id => home?.Tafs.FirstOrDefault(t => t.Id == id) is { } taf ? (taf.Name, taf.Colour) : null);
    }

    /// <summary>
    /// A decision's answer, as the iPad's: it opens where that decision is answered, with nothing chosen and nothing signed
    /// here. A held call on its own card in Needs you, a step in Needs you, a taf whose checks fail on its page, an app that signed a
    /// taf out at that taf's own sign-in.
    /// </summary>
    void OpenDecision(BriefDecision decision)
    {
        var to = Brief.Destination(decision);
        if (to.Goes == BriefGoes.Taf && to.Id is { } taf && home?.Tafs.Any(t => t.Id == taf) == true)
        {
            // Selected in the sidebar when it's listed there, as the iPad's; else its page alone.
            if (Nav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => i.Tag is TafRow r && r.Key == taf) is { } row) Nav.SelectedItem = row;
            else Pages.Navigate(typeof(TafPage), OpenTaf(App.Words, taf));
            return;
        }
        if (to.Goes == BriefGoes.Hold) requestedHold = to.Id;
        needsYouUnderBrief = true;
        ShowNeedsYou();
        if (to.Goes == BriefGoes.Reconnect && to.Id is { } signedOut) OpenReconnect(signedOut);
    }
}
