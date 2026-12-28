using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// A tafs cloud taf's Activity, above its record, as the iPad's <c>TafActivityList</c> parts: its work (S17, the iPad's
/// <c>WorkPanel</c> and <c>HealthLines</c>) and its runs (S18, <c>RunsPanel</c>): when it runs next, and Run now.
/// </summary>
public sealed partial class TafPage
{
    TafWork? work;
    string? workWhy;
    /// <summary>Run now started no run: tafs cloud's words, as they are.</summary>
    string? runNowWords;
    bool runNowGoing;
    readonly HashSet<string> sendingAgain = [];

    /// <summary>
    /// Its work, read as the Activity shows, after a change, on Try again, and <paramref name="byItself"/> when a run of its began or
    /// ended; a failed read keeps the last. A list that was opened further, of its runs or of what it keeps, stays as it's being read: only a press begins it anew.
    /// </summary>
    async Task LoadWorkAsync(bool byItself = false)
    {
        if (!byItself || runPages.Count < 2) _ = LoadRunsAsync(all: runsAll, more: false);
        if (!byItself || !itemsFurther) _ = LoadItemsAsync();
        if (opening is not { CloudId: { } id, Read: { } read }) return;
        var answer = await read(TafWork.Path(id));
        if (opening?.CloudId != id) return;
        if (answer.Answer is { } a && TafWork.Read(a) is { } w) (work, workWhy) = (w, null);
        else workWhy = App.Words.Get("work.not_read", ("why", answer.Why ?? ""));
        ShowWork();
    }

    /// <summary>A step answered, or answering, or Windows Hello's state changed: its work drawn again, as it was read.</summary>
    internal void StepsChanged() => ShowWork();

    /// <summary>A Card unit's request dismissed, or its Dismiss going or refused: Setup drawn again, where they show.</summary>
    internal void CardUnitsChanged()
    {
        if (tab == TafTab.Setup) ShowSetup();
        ShowWork();
    }

    /// <summary>A step answered or ended from its page: its work read again, as the iPad's <c>YourStepCard(onTaf:)</c>.</summary>
    internal void StepAnswered() => _ = LoadWorkAsync();

    /// <summary>The work and the runs, drawn into the top of the Activity, for a taf tafs cloud runs; and the run or the case that's open, in the list's place.</summary>
    void ShowWork() => KeptFocus.Around(PageScroll, WorkHost, DrawWork);

    void DrawWork()
    {
        WorkHost.Children.Clear();
        if (opening?.CloudId is null) return;
        var w = App.Words;
        ShowOne(w);
        // What waits at its doors first, for whoever manages it, as the iPad's TafKnocksPanel.
        KnocksPanels(w);
        // A Card unit's requests before the work, as the iPad's Activity: the page's own, else Home's for this taf; then
        // tafs cloud's notice. Each with Coach and Dismiss where this person may.
        if (opening is { CardUnit: { } panel } o)
        {
            var last = CloudPages().Pages.LastOrDefault();
            foreach (var ask in last?.CardUnits ?? o.CardUnitsListed?.Invoke() ?? [])
                if (panel(ask) is { } drawn) WorkHost.Children.Add(drawn);
            if (last?.CardUnitsNotice is { } notice) WorkHost.Children.Add(Words(notice, 13, "TafsDimText"));
        }
        // What the taf made and keeps up to date, one generic card each, as the Mac's TafItemsPanel.
        ItemCards(w);
        if (work is not null || workWhy is not null) WorkHost.Children.Add(WorkPanel(w));
        WorkHost.Children.Add(RunsPanel(w));
        if (runPages.Count > 0 || runPagesWhy is not null) WorkHost.Children.Add(KeptRunsPanel(w));
    }

    /// <summary>The taf whose list was left for a run or a case, and how far down it was: Back returns there.</summary>
    (string Taf, double At)? listLeft;

    /// <summary>
    /// The run or the case that's open, in the list's place with Back, as the iPad's ("only it, with Back to the list"): whatever the
    /// list still reads or shows meanwhile stays behind it. It opens at its top, and Back returns to where the list was.
    /// </summary>
    void ShowOne(Tafs.Core.Words.WordBook w)
    {
        ActivityOne.Children.Clear();
        if (runOpen is { } run) ShowRun(w, run);
        else if (caseOpen is { } thread) ActivityOne.Children.Add(CaseThread(w, thread));
        else if (caseAsked is { } coming) CaseComing(w, coming);
        var (open, was) = (ActivityOne.Children.Count > 0, ActivityOne.Visibility == Visibility.Visible);
        if (open && !was) listLeft = opening?.CloudId is { } taf ? (taf, PageScroll.VerticalOffset) : null;
        ActivityOne.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        ActivityList.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        if (open == was || tab != TafTab.Activity) return;
        PageScroll.UpdateLayout();
        PageScroll.ChangeView(null, !open && listLeft is { } left && left.Taf == opening?.CloudId ? left.At : 0, null, disableAnimation: true);
    }

    /// <summary>
    /// What waits for the owner at the taf's doors, as the iPad's <c>TafKnocksPanel</c>: strangers' knocks (Do it, Pair them,
    /// Ignore) under an amber edge, then a paired sender's message kept from its knock, apart and calmly; why the doors couldn't
    /// be read or changed under them. The doors are read with the Activity, for whoever manages the taf.
    /// </summary>
    void KnocksPanels(Tafs.Core.Words.WordBook w)
    {
        if (opening?.Manages != true) return;
        // A door's mail threads first, as tafs cloud lists them. tafs cloud marks a knock a
        // case covers with that case, and a knock on a thread drawn here is left to it, so nothing shows twice.
        CasePanels(w);
        // Activity's record sections list the cases and the unknown senders: nothing twice.
        if (doors is null || RecordServed) return;
        var (waiting, paired) = DrawnDoors(doors).ActivityKnocks;
        if (waiting.Count > 0)
        {
            var eyebrow = new TextBlock { Text = w.Get("door.knocks_waiting"), Style = Look("TafsEyebrow") };
            var panel = Panel([eyebrow, .. waiting.Select(KnockCard)]);
            // The iPad's Panel(stroke: amber at 0.45), its eyebrow amber.
            if (Application.Current.Resources["TafsAmber"] is Microsoft.UI.Xaml.Media.SolidColorBrush amber)
            {
                eyebrow.Foreground = amber;
                (panel.BorderBrush, panel.BorderThickness) = (new Microsoft.UI.Xaml.Media.SolidColorBrush(amber.Color) { Opacity = 0.45 }, new Thickness(1));
            }
            AutomationProperties.SetAutomationId(panel, "activity.knocks-waiting");
            WorkHost.Children.Add(panel);
        }
        if (paired.Count > 0)
        {
            var panel = Panel([new TextBlock { Text = w.Get("door.paired"), Style = Look("TafsEyebrow") }, .. paired.Select(KnockCard)]);
            AutomationProperties.SetAutomationId(panel, "activity.knocks-paired");
            WorkHost.Children.Add(panel);
        }
        if (waiting.Count + paired.Count > 0 && doorsWhy is { } why) WorkHost.Children.Add(Words(why, 13, "TafsNoText"));
    }

    /// <summary>
    /// Where its work stands, as tafs cloud says it: its line (unless its health's first reason says it), its health's lines
    /// and fixes, its oldest waiting case (amber past the promise), Answer within for whoever manages it, then its requests
    /// and skipped firings, newest first: one needing the owner amber, a failed one red, a skipped one dim; a reply given up
    /// on offers Send again.
    /// </summary>
    Border WorkPanel(Tafs.Core.Words.WordBook w)
    {
        var inside = new StackPanel { Spacing = 8 };
        inside.Children.Add(Eyebrow("taf.its_work"));
        var health = work?.Health ?? opening?.Health;
        if (work?.Line is { Length: > 0 } line && health?.Repeats(line) != true) inside.Children.Add(Words(line, 15, "TafsInkText"));
        if (health is { NeedsAttention: true }) inside.Children.Add(HealthLines(health));
        if (work?.Oldest is { } oldest)
        {
            var o = Words(oldest.Words, 14, oldest.Late ? "TafsAmberWords" : "TafsSoftText");
            if (oldest.Late) o.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            AutomationProperties.SetAutomationId(o, "work.oldest-waiting");
            inside.Children.Add(o);
        }
        if (work is not null && opening?.Manages == true && opening.Change is not null) inside.Children.Add(PromiseRow(w, work.PromiseHours));
        foreach (var row in work?.Rows ?? [])
        {
            if (row.Skipped is { } s) inside.Children.Add(Words(s.Words, 13, "TafsDimText"));
            else if (row.Request is { } r) inside.Children.Add(RequestRow(w, r));
        }
        if (workWhy is { } why) inside.Children.Add(Words(why, 13, "TafsNoText"));
        return Panel(inside);
    }

    /// <summary>
    /// Its health, as the iPad's <c>HealthLines</c>: each reason in amber (red when failing), each with tafs cloud's fixes:
    /// Coach opened with its words in the box (for whoever manages it and may use Coach), or Plan &amp; usage for credits.
    /// </summary>
    StackPanel HealthLines(TafHealth health)
    {
        var lines = new StackPanel { Spacing = 8 };
        AutomationProperties.SetAutomationId(lines, "taf.health");
        for (var i = 0; i < health.Lines.Count; i++)
        {
            lines.Children.Add(Words(health.Lines[i], 14, health.Failing ? "TafsNoText" : "TafsAmberWords"));
            foreach (var fix in health.FixesFor(i))
            {
                Action? act = fix.Kind switch
                {
                    "coach" when opening?.Manages == true && opening.AskCoachWith is { } ask && fix.Say is { } say => () => ask(say),
                    "credits" when opening?.OpenUsage is { } usage => usage,
                    _ => null,
                };
                if (act is null) continue;
                var b = new Button { Content = fix.Words, Style = Look("TafsOutlineButton") };
                AutomationProperties.SetAutomationId(b, "taf.health.fix." + fix.Kind);
                b.Click += (_, _) => act();
                lines.Children.Add(b);
            }
        }
        return lines;
    }

    /// <summary>Answer within: the promise as tafs cloud keeps it, or Not set, and a menu of whole hours to change or clear it.</summary>
    StackPanel PromiseRow(Tafs.Core.Words.WordBook w, int? hours)
    {
        var row = new StackPanel { Spacing = 2 };
        var menu = new MenuFlyout();
        void Pick(int? h)
        {
            if (h == hours || opening is not { CloudId: { } id, Change: { } change }) return;
            _ = SetPromiseAsync(id, change, h);
        }
        var none = new MenuFlyoutItem { Text = w.Get("work.answer_within_none") };
        none.Click += (_, _) => Pick(null);
        menu.Items.Add(none);
        foreach (var h in TafWork.PromiseChoices)
        {
            var item = new MenuFlyoutItem { Text = TafWork.PromiseWords(w, h) };
            item.Click += (_, _) => Pick(h);
            menu.Items.Add(item);
        }
        var line = new Grid { ColumnSpacing = 8 };
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(Words(w.Get("work.answer_within"), 15, "TafsInkText"));
        var value = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        value.Children.Add(new TextBlock { Text = TafWork.PromiseWords(w, hours), FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Style = Look("TafsAmberWords") });
        value.Children.Add(new FontIcon { Glyph = "", FontSize = 11, Style = Look("TafsAmberIcon") });
        var pick = new Button { Content = value, Flyout = menu, Style = Look("TafsQuietButton"), MinHeight = 44 };
        AutomationProperties.SetName(pick, w.Get("work.answer_within") + ", " + TafWork.PromiseWords(w, hours));
        AutomationProperties.SetAutomationId(pick, "work.answer-within");
        Grid.SetColumn(pick, 1);
        line.Children.Add(pick);
        row.Children.Add(line);
        row.Children.Add(Words(w.Get("work.answer_within_line"), 12, "TafsDimText"));
        return row;
    }

    async Task SetPromiseAsync(string id, Func<HttpMethod, string, byte[]?, Task<CloudRead>> change, int? hours)
    {
        var sent = await change(HttpMethod.Put, TafWork.PromisePath(id), TafWork.PromiseBody(hours));
        if (sent.Answer is null) workWhy = App.Words.Get("work.answer_within_not_set", ("why", sent.Why ?? ""));
        await LoadWorkAsync();
    }

    /// <summary>One request: its line in its state's colour, what it used, where its result went, and Send again when given up on.</summary>
    StackPanel RequestRow(Tafs.Core.Words.WordBook w, WorkRequest r)
    {
        var row = new StackPanel { Spacing = 2 };
        // A step the taf handed its owner, answered here too, in place of its line: Home's, which carries the vendor's link
        // when tafs cloud vouched for it, else the request's own. Answered on this PC, the line again.
        if (r.Step is { } own && opening?.Steps is { } steps && !steps.Answered(own.Handoff))
        {
            var step = steps.Listed(own.Handoff) ?? own;
            row.Children.Add(StepCard.Build(step, onTaf: true, steps.CanAnswer(), steps.Answering(step.Handoff), steps.Hello(),
                why => StepCard.NotReady(why, steps.CheckHello), done => steps.Answer(step, done)));
            // Why the last answer to this step didn't go through, in red under it, as Needs you says it at its top.
            if (steps.Why(step.Handoff) is { } refused) row.Children.Add(Words(refused, 13, "TafsNoText"));
        }
        else row.Children.Add(Words(r.Line, 14, r.State == "needs_you" ? "TafsAmberWords" : r.State == "failed" ? "TafsNoText" : "TafsSoftText"));
        if (r.CreditsLine is { } used) row.Children.Add(Words(used, 12, "TafsDimText"));
        foreach (var d in r.Deliveries)
        {
            row.Children.Add(Words(d.Line, 12, d.SendAgain ? "TafsAmberWords" : "TafsDimText"));
            if (!d.SendAgain || opening?.Manages != true || opening.Change is not { } change || opening.CloudId is not { } id) continue;
            var sending = sendingAgain.Contains(r.Id);
            var again = new Button { Content = w.Get(sending ? "work.sending_again" : "work.send_again"), Style = Look("TafsOutlineButton"), IsEnabled = !sending,
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
            again.Click += async (_, _) =>
            {
                if (!sendingAgain.Add(r.Id)) return;
                ShowWork();
                var sent = await change(HttpMethod.Post, TafWork.SendAgainPath(id, r.Id, d.SendPlace), "{}"u8.ToArray());
                sendingAgain.Remove(r.Id);
                if (sent.Answer is null) workWhy = w.Get("work.not_sent_again", ("why", sent.Why ?? ""));
                await LoadWorkAsync();
            };
            row.Children.Add(again);
        }
        return row;
    }

    /// <summary>
    /// Its runs, as the iPad's <c>RunsPanel</c>: that it works from its chat (no schedule), or when it runs next (paused, said so)
    /// and Run now, "Starting a run…" until tafs cloud answers; a firing that started nothing says tafs cloud's words.
    /// </summary>
    Border RunsPanel(Tafs.Core.Words.WordBook w)
    {
        var inside = new StackPanel { Spacing = 8 };
        inside.Children.Add(Eyebrow("taf.runs"));
        var starts = opening?.Starts;
        if (starts?.Unscheduled == true)
        {
            inside.Children.Add(Words(w.Get("taf.works_from_chat"), 15, "TafsInkText"));
            return Panel(inside);
        }
        // tafs cloud's flagged work line (an app it uses signed out) in place of the next run, which would read as all's well.
        if (!paused && opening?.Head.Attention is { } attention) inside.Children.Add(Words(attention, 15, "TafsAmberWords"));
        else inside.Children.Add(Words(paused ? w.Get("taf.state.paused")
            : starts?.NextRunWords ?? (starts?.NextRun is { } next ? w.Get("taf.now.next_run", ("time", Tafs.Core.Coach.ChatTime.Deadline(next, DateTimeOffset.Now, TimeZoneInfo.Local, w)))
            : w.Get("taf.on_its_schedule")), 15, "TafsInkText"));
        if (opening?.Manages == true && opening.Change is { } change && opening.CloudId is { } id)
        {
            var run = new Button { Content = w.Get(runNowGoing ? "taf.starting_run" : "taf.run_now"), Style = Look("TafsOutlineButton"), IsEnabled = !runNowGoing,
                HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetAutomationId(run, "taf.run-now");
            run.Click += async (_, _) =>
            {
                if (runNowGoing) return;
                (runNowGoing, runNowWords) = (true, null);
                ShowWork();
                var sent = await change(HttpMethod.Post, "/v1/tafs/" + CloudRead.PathPart(id) + "/run", "{}"u8.ToArray());
                runNowGoing = false;
                runNowWords = sent.Answer is { } a ? TafRunNow.Words(a) : sent.Why;
                ShowWork();
                _ = LoadActivityAsync();
                _ = LoadWorkAsync();
                // Followed from here, whatever tab shows: its chat's read says when that run ends.
                chatFollow.Reset();
                _ = LoadChatAsync();
            };
            inside.Children.Add(run);
            if (runNowWords is { } said) inside.Children.Add(Words(said, 13, "TafsSoftText"));
        }
        return Panel(inside);
    }
}
