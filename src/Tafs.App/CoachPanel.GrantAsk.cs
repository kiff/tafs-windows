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
    public Func<AskService, string, byte[], PhoneAskCalls>? AskPhone { get; set; }
    public string AskTenant { get; set; } = "";

    /// <summary>Adding this PC with a phone (<see cref="DoorAnswer.AddPhone"/>), where this session doesn't approve here; none otherwise.</summary>
    /// <remarks>The card that waits, where one does, and its conversation: it goes on once the phone is added (<see cref="GoOnWith"/>).</remarks>
    public Action<string?, string?>? AddPhone { get; set; }

    /// <summary>planque's list as last read, and the cards it speaks for.</summary>
    readonly GrantReads grantReads = new();

    /// <summary>Since when each card has been drawn unread, by its conversation and the card: read, it goes.</summary>
    readonly KeptByCard<DateTimeOffset?> unreadSince = new();

    /// <summary>Draws once more when a card has been unread for as long as it may say that it's being read.</summary>
    DispatcherTimer? unreadClock;

    /// <summary>Another account: what was read for the last one goes, and since when it wasn't.</summary>
    void ForgetReads()
    {
        grantReads.Forget();
        ReadAnew();
    }

    /// <summary>Another conversation, or Try again: every card's reading is counted from now. The account's list, once read, stays.</summary>
    void ReadAnew()
    {
        grantReads.ForgetFailure();
        draftErrors.Clear();
        ForgetUnreadWords();
        unreadSince.Clear();
        unreadClock?.Stop();
    }

    /// <summary>Where the card's reading stands (<see cref="ApprovalCard.Reading"/>), counted from when it was first drawn unread.</summary>
    CardRead ReadOf(CoachCard c, PlanqueGrant? grant)
    {
        var now = DateTimeOffset.UtcNow;
        var since = unreadSince.Of(thread, c.Id) ?? now;
        var read = ApprovalCard.Reading(c, grant, c.Draft is { } id ? drafts.GetValueOrDefault(id) : null, grantReads.Failed, DraftWhy(c) is not null, now - since);
        if (read == CardRead.Read) unreadSince.Forget(thread, c.Id);
        else unreadSince.Keep(thread, c.Id, since);
        if (read == CardRead.Reading && unreadClock is not { IsEnabled: true })
        {
            unreadClock = new DispatcherTimer { Interval = ApprovalCard.ReadsFor - (now - since) + TimeSpan.FromMilliseconds(200) };
            var clock = unreadClock;
            clock.Tick += (_, _) => { clock.Stop(); Redraw(); };
            clock.Start();
        }
        return read;
    }

    /// <summary>Why the draft that <paramref name="c"/> names isn't here, as its last read ended: none while none failed.</summary>
    string? DraftWhy(CoachCard c) => c.Draft is { } id && !drafts.ContainsKey(id) ? draftErrors.GetValueOrDefault(id) : null;

    /// <summary>
    /// That the card is being read; or that it couldn't be, with why where a read said it, and Try again, which reads all of it once
    /// more: the chat, planque's list, KIFF's draft and its words.
    /// </summary>
    StackPanel ReadLine(CardRead read, string? why = null)
    {
        var w = App.Words;
        var box = new StackPanel { Spacing = 6 };
        if (read != CardRead.NotRead)
        {
            box.Children.Add(Words(w.Get("connect.reading_request"), 14, "TafsDimText"));
            return box;
        }
        AutomationProperties.SetAutomationId(box, "approval.card-not-read");
        box.Children.Add(Words(w.Get("connect.approve_not_read", ("why", why ?? "")).TrimEnd(), 14, "TafsNoText"));
        var again = new HyperlinkButton
        {
            Content = w.Get("common.try_again"), FontSize = 14, Padding = new Thickness(0), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = Brush("TafsBlue"),
        };
        AutomationProperties.SetAutomationId(again, "approval.card-try-again");
        again.Click += async (_, _) =>
        {
            again.IsEnabled = false;
            var gen = generation;
            ReadAnew();
            Redraw();
            await LoadThreadAsync();
            if (gen == generation && thread is { } now) await ReadApprovalsAsync(now, gen);
        };
        box.Children.Add(again);
        return box;
    }

    /// <summary>Each card's ask, by its conversation and the card: none before the first.</summary>
    readonly KeptByCard<PhoneAsk> grantAsks = new();

    /// <summary>
    /// What stands in the buttons' place where this PC doesn't approve the card (<see cref="PhonePanel"/>), or none where it can't be
    /// asked for here either: then the gate line stays. A card with an ask under way keeps its panel while it's drawn again, even when
    /// the grant no longer reads as askable, so its end is shown.
    /// </summary>
    /// <param name="signCard">Asking for the taf's own Card, where that's what waits (<see cref="ApproveOnPhone"/>).</param>
    /// <param name="signs">That the taf's own Card is what waits, though it can't be asked for yet: its button stands, off.</param>
    FrameworkElement? GrantAskArea(CoachThread thread, CoachCard c, PlanqueGrant? grant, Button? decline = null, Func<Task>? signCard = null, bool signs = false)
    {
        var w = App.Words;
        // A yes that then failed isn't said as given: the chat's answer counts, and the card can be answered again.
        if (thread.AnswerTo(c.Id) is { Failed: true } && grantAsks.Of(thread, c.Id)?.State?.Asked is { Status: AskStatus.Done }) grantAsks.Forget(thread, c.Id);
        var phoneAsk = grantAsks.Of(thread, c.Id);
        var asked = phoneAsk?.State;
        Action? adds = AddPhone is { } add ? () => add(GoesOnAs(thread, c.Id), session) : null;
        AskShown Now() => HeldAskScreen.Shown(w, asked, DateTimeOffset.UtcNow, HeldAskScreen.InCoach, ChatViews.Zone, cardInChat: true);
        PhonePanel.Acts Acts(Func<Task>? send) => new(Now, send is null || approving.Holds(thread.CardRef(c.Id)) ? null : () => _ = send(),
            phoneAsk is null ? null : () => _ = phoneAsk.CancelAsync(), adds, decline, ActualTheme) { SendOn = phoneAsk is null || send is null ? null : p => _ = phoneAsk.SendOnAsync(p, send) };
        // Not known yet, so nothing is said of who can approve it, and nothing is asked: the card says where its reading stands
        // (ReadLine), and the button waits.
        if (asked is null && ReadOf(c, grant) != CardRead.Read) return PhonePanel.Draw(AskShown.NotYet, Acts(null));
        var ask = AskPhone is not null ? ApprovalCard.PhoneGrantAsk(thread, c, grant, AskTenant) : null;
        var send = ask is { } a ? () => AskGrantAsync(thread, c.Id, a.Path, a.Body) : signCard;
        if (send is null && asked is null)
        {
            if (AskPhone is not null) return signs ? PhonePanel.Draw(AskShown.NotYet, Acts(null)) : null;
            // Not added with a phone yet, so there's none to ask: the same button adds one. Not under a request no phone approves either.
            return AddPhone is null || !ApprovalCard.ApprovedHere(c, grant) ? null : PhonePanel.Draw(AskShown.NoPhoneYet, Acts(null));
        }
        if (send is not null && asked is null && global::Tafs.Core.SignIn.WaitedYes.GoesOnNow(goesOn, thread.CardRef(c.Id), DateTimeOffset.UtcNow))
        {
            // Once, and after this card is drawn: what's sent draws it again.
            goesOn = null;
            var (asks, gen, mine) = (send, generation, conversationGen);
            DispatcherQueue.TryEnqueue(async () =>
            {
                if (gen != generation || mine != conversationGen || !IsOpen) return;
                goingOn = true;
                try { await asks(); }
                finally { goingOn = false; }
            });
        }
        var now = Now();
        // Its request is with the phone: only now is it said to be there.
        if (wentOn is { } on && on.Card == thread.CardRef(c.Id) && now.Cancel)
        {
            wentOn = null;
            if (ApprovalCard.Named(w, c, grant) is { } named) on.Told(named);
        }
        // Check again reads the ask that was sent, so it stands even on a card that no longer asks for anything new; the other
        // buttons only while the card is still askable: a grant approved, replaced or changed since asks nothing.
        if (now.CheckAgain) send ??= () => ReadAskAgainAsync(thread, c.Id);
        return PhonePanel.Draw(now, Acts(send));
    }

    /// <summary>
    /// The card to ask the phone for by itself, by its <see cref="ShownCard.Ref"/>, and since when: once it's read whole and can be asked,
    /// within a minute (<see cref="global::Tafs.Core.SignIn.WaitedYes.GoesOnFor"/>). None once its conversation is left or Coach is closed.
    /// </summary>
    (string Card, DateTimeOffset Added)? goesOn;

    /// <summary>The ask that's beginning is what waited, going on by itself.</summary>
    bool goingOn;

    /// <summary>The card whose own page was read and answered with Approve: what goes on by itself doesn't show it again.</summary>
    string? cardPageRead;

    /// <summary>
    /// The card as what waits while a phone is added, or none where the person chose what one of its tools does: the choice ends with this
    /// session, so its conversation opens and they choose again, and no Card goes to the phone without what they said of it.
    /// </summary>
    string? GoesOnAs(CoachThread from, string card) =>
        from.CardFor(card)?.Card.Draft is { } own && drafts.TryGetValue(own, out var draft) && kindPicks.For(draft).Count > 0 ? null : from.CardRef(card);

    /// <summary>Who is told, once, that the phone was asked for that card, by the name it has on screen.</summary>
    (string Card, Action<string> Told)? wentOn;

    /// <summary>
    /// A phone was added for <paramref name="card"/>, which waited for one: its conversation opens, and the phone is asked for it as if its
    /// button were pressed, once. A card that turns out answered, changed or not askable is asked for nothing.
    /// </summary>
    public void GoOnWith(string conversation, string card, Action<string> told)
    {
        OpenOn(conversation);
        goesOn = (card, DateTimeOffset.UtcNow);
        wentOn = (card, told);
    }

    /// <summary>
    /// The ask sent, and waited on. Approved, the thread is read again, as the Mac's <c>settleGrantAsk</c>: a card still waiting on
    /// the person drops the ask's line, and one answered keeps it.
    /// </summary>
    async Task AskGrantAsync(CoachThread from, string card, string path, byte[] body)
    {
        if (await AskOnCardAsync(from, card, AskService.Planque, path, body) is not (PhoneAskEnd.Approved or PhoneAskEnd.Unclear)) return;
        await LoadThreadAsync();
        SettleAsk(card);
    }

    /// <summary>An ask whose end couldn't be read, read again on a card that no longer asks for anything new.</summary>
    async Task ReadAskAgainAsync(CoachThread from, string card)
    {
        if (grantAsks.Of(from, card) is not { Unread: true } ask || await ask.AskAsync() is not (PhoneAskEnd.Approved or PhoneAskEnd.Unclear)) return;
        await LoadThreadAsync();
        SettleAsk(card);
    }

    /// <summary>One act asked of the phone from a card, its lines drawn there while it waits.</summary>
    async Task<PhoneAskEnd> AskOnCardAsync(CoachThread from, string card, AskService service, string path, byte[] body)
    {
        if (AskPhone is not { } calls || grantAsks.Of(from, card) is { Waits: true }) return PhoneAskEnd.Dropped;
        // One whose end couldn't be read is read again, never sent twice.
        var act = PhoneAsk.ActOf(path, body);
        if (grantAsks.Of(from, card) is { } before)
        {
            if (before.ReadsAgain(act) || before.GoesOn(act)) return await before.AskAsync();
            // Picked for what the card asked then: drawn as it is now, and asked anew by its person.
            if (before.Outrun(act))
            {
                grantAsks.Forget(from, card);
                Redraw();
                return PhoneAskEnd.Dropped;
            }
        }
        var (gen, mine) = (generation, conversationGen);
        PhoneAsk? ask = null;
        bool Here() => gen == generation && grantAsks.Of(from, card) == ask;
        ask = new PhoneAsk(calls(service, path, body), Here, () => { if (Here()) Redraw(); }) { Act = act, Last = service == AskService.Kiff };
        grantAsks.Keep(from, card, ask);
        var end = await ask.AskAsync();
        // No phone to ask, on a PC that can't sign either: the guide that adds one opens at once, over the card that waits.
        if (Here() && mine == conversationGen && !HelloHere.IsAvailable()
            && HeldAskScreen.Shown(App.Words, ask.State, DateTimeOffset.UtcNow, HeldAskScreen.InCoach, ChatViews.Zone, cardInChat: true).AddPhone)
            AddPhone?.Invoke(GoesOnAs(from, card), session);
        return end;
    }

    /// <summary>
    /// An approved ask's line goes from a card that still waits on the person, so its next step can be asked. The last yes has none: it
    /// stays said until the chat has it, read at the quick pace meanwhile, or for <see cref="PhoneAsk.StaysSaid"/>.
    /// </summary>
    void SettleAsk(string card)
    {
        if (grantAsks.Of(thread, card)?.State?.Asked is not { Status: AskStatus.Done }
            || thread is not { } now || now.CardFor(card) is not { Card.Waits: "owner" } || now.AnswerTo(card) is not null) return;
        if (grantAsks.Of(now, card)!.StandsFor is { } left)
        {
            coachFollow.Reset();
            Follow();
            _ = SettleLaterAsync(card, left);
            return;
        }
        grantAsks.Forget(now, card);
        Redraw();
    }

    async Task SettleLaterAsync(string card, TimeSpan left)
    {
        var (gen, mine) = (generation, conversationGen);
        await Task.Delay(left);
        if (gen == generation && mine == conversationGen) SettleAsk(card);
    }
}
