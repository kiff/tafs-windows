using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// A door's mail threads on a taf's Activity, one case each, as tafs cloud serves them (<see cref="DoorCases"/>): the rows above the
/// knocks, in tafs cloud's order, amber while one waits on the owner; a row opens its thread in their place. The thread draws the
/// messages as plain text, the taf's own reason under its label, the draft that would go, and only the buttons tafs cloud offers
/// now that this build knows. Send and Reply myself are signed with this PC's passkey behind Windows Hello, under tafs cloud's
/// prompt words, over the exact bytes sent; the others go unsigned. A PC that can't sign says they're approved on another device.
/// After any action, everything is read again. A failed read keeps the last list and says so: a knock a drawn case covers is left
/// out of the knocks (tafs cloud marks it with its case), so it would otherwise vanish with nothing said.
/// </summary>
public sealed partial class TafPage
{
    IReadOnlyList<CaseRow> cases = [];
    string? casesWhy;
    /// <summary>Whether the cases were asked for yet, read or not: until then a knock a case covers waits (<see cref="TafDoors.Beside"/>).</summary>
    bool casesAsked;
    CaseView? caseOpen;
    /// <summary>The case pressed, from the press on: its page says that it's being read, or why it couldn't be, until it's open.</summary>
    string? caseAsked;
    string? caseWhy;
    /// <summary>The owner's edit of the draft while Edit is open, else none.</summary>
    string? caseEditing;
    bool caseBusy;
    bool caseOnShown;
    /// <summary>Edit's box, kept while it's open so a redraw keeps its focus and caret; and Send, off while the edit is blank.</summary>
    TextBox? caseEditBox;
    Button? caseSend;

    /// <summary>The doors beside the threads drawn: a knock whose case is one of them is left to it, any other shown.</summary>
    TafDoors DrawnDoors(TafDoors d) => d.Beside(casesAsked ? cases.Select(c => c.Id) : null);

    /// <summary>The cases, read once after the doors, for whoever manages the taf; a failed read keeps the last list.</summary>
    async Task LoadCasesAsync()
    {
        if (opening is not { CloudId: { } id, Read: { } read, Manages: true } mine) return;
        var answer = await read(DoorCases.ListPath(id));
        if (opening != mine) return;
        if (answer.Answer is { } a && DoorCases.ReadList(a) is { } list) (cases, casesWhy) = (list, null);
        // A tafs cloud without the case route keeps no cases: nothing to say.
        else if (answer.Status == 404) (cases, casesWhy) = ([], null);
        else casesWhy = App.Words.Get("door.not_read");
        casesAsked = true;
        // A knock a drawn case covers is on its thread only, on Activity and on the doors' own screens.
        if (tab == TafTab.Setup && setupScreen is SetupScreen.StartsWhen or SetupScreen.Door) ShowSetup();
        ShowWork();
        // A thread opened as the page opens (a screenshot of it), once.
        if (mine.CaseOn is { } on && !caseOnShown)
        {
            caseOnShown = true;
            await OpenCaseAsync(on);
        }
    }

    /// <summary>One case read, to open it or after an action: one gone is closed; one that can't be read stays as it was, saying so.</summary>
    async Task ReadCaseAsync(string caseId, bool fresh)
    {
        if (opening is not { CloudId: { } id, Read: { } read } mine) return;
        var answer = await read(DoorCases.CasePath(id, caseId));
        if (opening != mine) return;
        if (answer.Answer is { } a && DoorCases.ReadCase(a) is { } c)
        {
            if (caseOpen?.Id != c.Id || fresh) caseEditing = null;
            caseOpen = c;
            if (fresh) caseWhy = null;
        }
        else if (answer.Status == 404) (caseAsked, caseOpen, caseEditing) = (null, null, null);
        else caseWhy ??= App.Words.Get("door.not_read");
        ShowWork();
    }

    async Task OpenCaseAsync(string caseId)
    {
        if (caseBusy) return;
        caseBusy = true;
        if (caseOpen?.Id != caseId) caseOpen = null;
        (caseAsked, caseWhy) = (caseId, null);
        ShowWork();
        try { await ReadCaseAsync(caseId, fresh: true); }
        finally { caseBusy = false; }
        ShowWork();
    }

    /// <summary>The 20 messages before the open case's are being read; the edge that reads them once scrolled into view.</summary>
    bool caseEarlierReading, caseScrollWatched;
    FrameworkElement? caseEarlierEdge;

    /// <summary>
    /// The 20 messages before the open case's, read with the <c>older</c> tafs cloud gave and joined above them; once at a time,
    /// and dropped if another case opened meanwhile. A read that fails says why and keeps the thread.
    /// </summary>
    async Task LoadEarlierAsync()
    {
        if (caseEarlierReading || caseOpen is not { Older: { } older } shown || opening is not { CloudId: { } id, Read: { } read } mine) return;
        caseEarlierReading = true;
        ShowWork();
        var answer = await read(DoorCases.CasePagePath(id, shown.Id, older));
        caseEarlierReading = false;
        if (opening != mine) return;
        if (answer.Answer is { } a && DoorCases.ReadCase(a) is { } earlier)
        {
            if (caseOpen is { } now && now.Id == shown.Id) caseOpen = now.WithEarlier(earlier);
        }
        else caseWhy = answer.Why ?? App.Words.Get("door.not_read");
        ShowWork();
    }

    /// <summary>
    /// A long thread opens on its newest 20; the 20 before are read once the person scrolls its top into view. Only a scroll reads
    /// them, never the thread being drawn.
    /// </summary>
    void EarlierIfInView()
    {
        if (caseEarlierReading || caseOpen?.Older is null || tab != TafTab.Activity || caseEarlierEdge is not { } edge || edge.XamlRoot is null) return;
        var y = edge.TransformToVisual(PageScroll).TransformPoint(new Windows.Foundation.Point(0, 0)).Y;
        if (y >= 0 && y < PageScroll.ViewportHeight) _ = LoadEarlierAsync();
    }

    void CloseCase()
    {
        (caseAsked, caseOpen, caseWhy, caseEditing, caseEarlierReading) = (null, null, null, null, false);
        ShowWork();
    }

    /// <summary>
    /// An action on the open case, one at a time: a signed one through Windows Hello naming tafs cloud's prompt, the rest unsigned. A
    /// closed Windows Hello sends nothing and says nothing. Then the case, the list and the doors are read again, whatever the answer:
    /// one refused because the case moved on (<c>action_not_offered</c>) shows where it is now.
    /// </summary>
    async Task ActOnCaseAsync(CaseView c, CaseAction action, byte[] body)
    {
        // Edit and Connect an app are the app's own: tafs cloud answers 400 to either, so neither is ever posted.
        if (caseBusy || DoorCases.AppOnly.Contains(action.Id) || opening is not { CloudId: { } id } mine) return;
        var path = DoorCases.ActionPath(id, c.Id);
        Func<Task<CloudRead?>> send;
        if (action.Signs)
        {
            // Nothing that signs goes unsigned, nor under words of the app's own.
            if (mine.DoorSigning is not { } signing || action.Prompt?.Trim() is not { Length: > 0 } prompt) return;
            send = () => signing.Send(HttpMethod.Post, path, body, prompt);
        }
        else
        {
            if (mine.Change is not { } change) return;
            send = async () => await change(HttpMethod.Post, path, body);
        }
        caseBusy = true;
        ShowWork();
        CloudRead? sent;
        try { sent = await send(); }
        finally { caseBusy = false; }
        if (opening != mine) return;
        if (sent is null)
        {
            ShowWork();
            return;
        }
        if (sent.Answer is null) caseWhy = sent.Why ?? App.Words.Get("error.ours");
        else (caseWhy, caseEditing) = (null, null);
        await ReadCaseAsync(c.Id, fresh: false);
        await LoadDoorsAsync();
    }

    /// <summary>The rows, then why the cases couldn't be read or changed.</summary>
    void CasePanels(Tafs.Core.Words.WordBook w)
    {
        // Listed in Activity's record sections instead.
        if (RecordServed) return;
        if (cases.Count > 0)
        {
            var panel = Panel([.. cases.Select(CaseRowButton)]);
            if (cases.Any(c => c.WaitsOnYou)) (panel.BorderBrush, panel.BorderThickness) = (Faint("TafsAmber", 0.45), new Thickness(1));
            AutomationProperties.SetAutomationId(panel, "activity.cases");
            WorkHost.Children.Add(panel);
        }
        if (casesWhy is { } why) WorkHost.Children.Add(Words(why, 13, "TafsNoText"));
    }

    /// <summary>A case that isn't open yet: Back, and that it's being read, or why it couldn't be, with Try again.</summary>
    void CaseComing(Tafs.Core.Words.WordBook w, string caseId)
    {
        var back = new Button { Content = w.Get("common.back"), Style = Look("TafsQuietButton") };
        back.Click += (_, _) => CloseCase();
        ActivityOne.Children.Add(back);
        if (caseWhy is not { } why)
        {
            ActivityOne.Children.Add(Words(w.Get("common.loading"), 14, "TafsDimText"));
            return;
        }
        ActivityOne.Children.Add(Words(why, 13, "TafsNoText"));
        var again = new Button { Content = w.Get("common.try_again"), Style = Look("TafsOutlineButton"), IsEnabled = !caseBusy };
        again.Click += (_, _) => _ = OpenCaseAsync(caseId);
        ActivityOne.Children.Add(again);
    }

    /// <summary>One thread's row: who wrote and the subject, as tafs cloud sends them; amber while it waits on the owner.</summary>
    Button CaseRowButton(CaseRow row)
    {
        var inside = new StackPanel { Spacing = 2 };
        var who = Written(row.Who, 14, "TafsInkText");
        (who.FontWeight, who.MaxLines, who.TextTrimming) = (Microsoft.UI.Text.FontWeights.SemiBold, 1, TextTrimming.CharacterEllipsis);
        inside.Children.Add(who);
        if (row.Subject is { } subject && !string.IsNullOrWhiteSpace(subject))
        {
            var s = Written(subject, 13, "TafsSoftText");
            (s.MaxLines, s.TextTrimming) = (1, TextTrimming.CharacterEllipsis);
            inside.Children.Add(s);
        }
        var b = new Button
        {
            Content = inside, Style = Look("TafsQuietButton"), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12), IsEnabled = !caseBusy,
            CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1),
            BorderBrush = row.WaitsOnYou ? Faint("TafsAmber", 0.45) : ChatViews.ThemeBrush(ActualTheme, "TafsLine"),
            Background = row.WaitsOnYou ? Faint("TafsAmber", 0.07) : ChatViews.ThemeBrush(ActualTheme, "TafsPanel"),
        };
        AutomationProperties.SetName(b, row.Subject is { Length: > 0 } named ? row.Who + ", " + named : row.Who);
        b.Click += (_, _) => _ = OpenCaseAsync(row.Id);
        return b;
    }

    /// <summary>
    /// The thread, as tafs cloud serves it: Back, who and the subject; each message as mail, plain; the taf's reason under its label
    /// (only one tafs cloud marks as the taf's); the draft, or the owner's edit of it; then the buttons this PC can take, and no others.
    /// </summary>
    Border CaseThread(Tafs.Core.Words.WordBook w, CaseView c)
    {
        var inside = new List<UIElement>();
        var back = new Button { Content = w.Get("common.back"), Style = Look("TafsQuietButton") };
        back.Click += (_, _) => CloseCase();
        inside.Add(back);
        // Its handle ("Case 12"), tafs cloud's, above who wrote.
        if (c.Handle is { } handle) inside.Add(Words(handle, 12, "TafsDimText"));
        var who = Written(c.Who, 16, "TafsInkText");
        who.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        inside.Add(who);
        if (c.Subject is { } subject && !string.IsNullOrWhiteSpace(subject)) inside.Add(Written(subject, 14, "TafsSoftText"));
        // A long thread: the 20 before are read as the person scrolls up to its top, with one quiet "Loading…" line.
        caseEarlierEdge = null;
        if (c.Older is not null)
        {
            if (!caseScrollWatched)
            {
                caseScrollWatched = true;
                PageScroll.ViewChanged += (_, _) => EarlierIfInView();
            }
            if (caseEarlierReading) inside.Add(Words(w.Get("common.loading"), 13, "TafsDimText"));
            else inside.Add(caseEarlierEdge = new Border { Height = 1 });
        }
        foreach (var m in c.Messages) inside.Add(CaseMessageCard(m));
        if (DoorCases.ReasonShown(c.Proposal) is { } reason)
        {
            var label = Words(reason.Label, 12, "TafsSoftText");
            label.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            inside.Add(Card(false, label, Words(reason.Text, 14, "TafsInkText")));
        }
        // Why tafs cloud held the reply, in its words, before the text and Send: one click would send what they name.
        foreach (var concern in DoorCases.ConcernsShown(w, c.Proposal))
        {
            var line = Words(concern, 13, "TafsAmberWords");
            line.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            AutomationProperties.SetAutomationId(line, "activity.case-concern");
            inside.Add(line);
        }
        var draft = c.Proposal?.Draft;
        if (draft is not null) inside.Add(DraftCard(draft));
        if (caseWhy is { } why) inside.Add(Words(why, 13, "TafsNoText"));
        caseSend = null;
        var drawn = DoorCases.Drawn(c.Actions, canSign: opening?.DoorSigning is not null, opensConnectApps: opening?.OpenConnectApps is not null);
        if (drawn.SignsElsewhere) inside.Add(Words(w.Get("approval.device_can_not_approve_approve"), 13, "TafsDimText"));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var action in drawn.Buttons)
            if (CaseButton(w, c, draft, action) is { } b) buttons.Children.Add(b);
        if (buttons.Children.Count > 0) inside.Add(buttons);
        if (caseBusy) inside.Add(new ProgressRing { IsActive = true, Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left });
        var panel = Panel([.. inside]);
        if (c.Status == "waiting_on_you") (panel.BorderBrush, panel.BorderThickness) = (Faint("TafsAmber", 0.45), new Thickness(1));
        AutomationProperties.SetAutomationId(panel, "activity.case");
        return panel;
    }

    /// <summary>A message: who, its text as kept (selectable, nothing in it a link), its attachments' names.</summary>
    Border CaseMessageCard(CaseMessage m)
    {
        var who = Written(m.Who, 13, m.Incoming ? "TafsInkText" : "TafsSoftText");
        (who.FontWeight, who.MaxLines, who.TextTrimming) = (Microsoft.UI.Text.FontWeights.SemiBold, 1, TextTrimming.CharacterEllipsis);
        var parts = new List<UIElement> { who };
        if (m.Text is { } text && !string.IsNullOrWhiteSpace(text))
        {
            var t = Written(text, 14, "TafsInkText");
            t.IsTextSelectionEnabled = true;
            parts.Add(t);
        }
        foreach (var name in m.AttachmentNames)
        {
            var a = Written(name, 12, "TafsDimText");
            (a.MaxLines, a.TextTrimming) = (1, TextTrimming.CharacterEllipsis);
            parts.Add(a);
        }
        // How many it had, never opened, as a knock says it.
        if (m.Attachments > 0) parts.Add(Words(App.Words.Count("door.knock.attachments", m.Attachments), 12, "TafsDimText"));
        return Card(!m.Incoming, [.. parts]);
    }

    /// <summary>The draft that would go, amber-edged; with Edit open, a box holding the owner's edit of it.</summary>
    Border DraftCard(CaseDraft draft)
    {
        var parts = new List<UIElement>();
        if (!string.IsNullOrWhiteSpace(draft.Subject)) parts.Add(Written(draft.Subject, 13, "TafsSoftText"));
        if (caseEditing is { } editing)
        {
            // The same box across redraws (a read finishing while the owner types), its focus given back.
            var box = caseEditBox;
            var focused = box is not null && box.FocusState != FocusState.Unfocused;
            if (box is null)
            {
                box = new TextBox { Text = editing, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 110,
                    TextReadingOrder = TextReadingOrder.DetectFromContent };
                AutomationProperties.SetName(box, draft.Subject);
                box.TextChanged += (_, _) =>
                {
                    if (caseEditBox != box) return;
                    // Its bare CR breaks as LF: a draft left alone is the draft.
                    caseEditing = DoorCases.Typed(box.Text);
                    if (caseSend is { } send) send.IsEnabled = !caseBusy && !string.IsNullOrWhiteSpace(caseEditing);
                };
                caseEditBox = box;
            }
            if (box.Parent is Microsoft.UI.Xaml.Controls.Panel old) old.Children.Remove(box);
            box.IsEnabled = !caseBusy;
            parts.Add(box);
            if (focused) DispatcherQueue.TryEnqueue(() => box.Focus(FocusState.Programmatic));
        }
        else
        {
            caseEditBox = null;
            var t = Written(draft.Text, 14, "TafsInkText");
            t.IsTextSelectionEnabled = true;
            parts.Add(t);
        }
        return new Border
        {
            Child = Stack(parts), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(12),
            BorderBrush = Faint("TafsAmber", 0.45), Background = Faint("TafsAmber", 0.07),
        };
    }

    /// <summary>
    /// One of tafs cloud's buttons, in its words: Send the draft as drawn or the owner's edit, Edit (and Cancel while editing), Reply
    /// myself, Do it with what the owner says, Connect an app (opens Connect apps, never posted), or one that's sent as it is. None for
    /// Send or Edit with no draft to send.
    /// </summary>
    Button? CaseButton(Tafs.Core.Words.WordBook w, CaseView c, CaseDraft? draft, CaseAction action)
    {
        if (action.Id is "send" or "edit" && draft is null) return null;
        var b = new Button
        {
            Content = action.Id == "edit" && caseEditing is not null ? w.Get("common.cancel") : action.Label,
            Style = Look(action.Id == "send" ? "TafsPrimary" : "TafsOutlineButton"), IsEnabled = !caseBusy,
        };
        AutomationProperties.SetAutomationId(b, "case." + action.Id);
        if (action.Id == "send")
        {
            caseSend = b;
            if (caseEditing is { } typed && string.IsNullOrWhiteSpace(typed)) b.IsEnabled = false;
        }
        b.Click += (_, _) =>
        {
            switch (action.Id)
            {
                case "send":
                    // Only the hash this PC made of the text it drew, or of the owner's edit: if tafs cloud's differs, nothing is signed.
                    if (caseEditing is { } edit && string.IsNullOrWhiteSpace(edit)) return;
                    if (DoorCases.SendBody(draft!, caseEditing) is { } sendBody) _ = ActOnCaseAsync(c, action, sendBody);
                    else _ = DraftMovedAsync(c.Id);
                    break;
                case "edit":
                    (caseEditBox, caseEditing) = (null, caseEditing is null ? draft!.Text : null);
                    ShowWork();
                    break;
                case "reply_myself":
                    _ = ReplyMyselfAsync(c, action);
                    break;
                case "do_it":
                    _ = CaseDoItAsync(c, action);
                    break;
                case "connect_app":
                    opening?.OpenConnectApps?.Invoke();
                    break;
                default:
                    _ = ActOnCaseAsync(c, action, DoorCases.Body(action.Id));
                    break;
            }
        };
        return b;
    }

    /// <summary>
    /// The draft this PC drew isn't the one tafs cloud hashed: nothing is signed, and the case is read again, its new draft shown.
    /// Only a draft that still doesn't match says so.
    /// </summary>
    async Task DraftMovedAsync(string caseId)
    {
        if (caseBusy) return;
        caseBusy = true;
        ShowWork();
        try { await ReadCaseAsync(caseId, fresh: true); }
        finally { caseBusy = false; }
        if (caseOpen?.Proposal?.Draft is { } d && !DoorCases.DrawnAsServed(d)) caseWhy = App.Words.Get("error.ours");
        ShowWork();
    }

    /// <summary>Reply myself: the owner's own words, then Windows Hello under tafs cloud's prompt.</summary>
    async Task ReplyMyselfAsync(CaseView c, CaseAction action)
    {
        var w = App.Words;
        var own = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 140 };
        AutomationProperties.SetName(own, action.Label);
        var ask = new ContentDialog
        {
            XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = action.Label, Content = own,
            PrimaryButtonText = action.Label, CloseButtonText = w.Get("common.cancel"), DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false,
        };
        own.TextChanged += (_, _) => ask.IsPrimaryButtonEnabled = own.Text.Trim().Length > 0;
        if (await ask.ShowAsync() != ContentDialogResult.Primary) return;
        if (DoorCases.ReplyMyselfBody(DoorCases.Typed(own.Text)) is { } body) await ActOnCaseAsync(c, action, body);
    }

    /// <summary>Do it on a thread: what the owner tells the taf to do, as a knock's Do it; their words are the instruction.</summary>
    async Task CaseDoItAsync(CaseView c, CaseAction action)
    {
        if (await AskDoItAsync(c.Who) is { } say) await ActOnCaseAsync(c, action, DoorCases.Body("do_it", say: say));
    }

    Border Card(bool calm, params UIElement[] parts) => new()
    {
        Child = Stack(parts), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(12),
        BorderBrush = ChatViews.ThemeBrush(ActualTheme, "TafsLine"), Background = calm ? ChatViews.ThemeBrush(ActualTheme, "TafsPanel") : null,
    };

    static StackPanel Stack(IEnumerable<UIElement> parts)
    {
        var s = new StackPanel { Spacing = 4 };
        foreach (var p in parts) s.Children.Add(p);
        return s;
    }
}
