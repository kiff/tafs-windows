using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Coach;

namespace Tafs.App;

/// <summary>
/// Coach's tools still to give (P8), as the iPad's <c>CoachToolsRow</c> and <c>CoachToolsSheet</c>: one line over the box while
/// tafs cloud says they're to give, opening the step in tafs cloud's words (its title and intro, its groups, each tool and Coach's
/// Cards in KIFF's words under Details), then Give, under one Windows Hello, or Not now. Nothing once they're given.
/// </summary>
public sealed partial class CoachPanel
{
    /// <summary>Giving them as the step showed them (<see cref="CoachToolsGive.GiveAsync"/>), as this session.</summary>
    public Func<CoachTools, Task<ToolsGiven>>? GiveTools { get; set; }

    /// <summary>
    /// Asking the phone for Coach's tools batch while they're another device's to give (KIFF's ask, signed by this PC's device key),
    /// reading the ask again, and this PC's Cancel; none for a session that can't ask, which keeps the elsewhere line.
    /// </summary>
    public Func<byte[], Task<global::Tafs.Core.Kiff.Sent>>? AskPhoneTools { get; set; }
    public Func<global::Tafs.Core.Kiff.Asked, Task<global::Tafs.Core.Kiff.Checked>>? ReadToolsAsk { get; set; }
    public Func<global::Tafs.Core.Kiff.Asked, Task<global::Tafs.Core.Kiff.Checked>>? CancelToolsAsk { get; set; }

    /// <summary>Coach's tools as tafs cloud said with the last read of <c>/v1/setup</c>, which each conversation read makes.</summary>
    CoachTools? tools;

    /// <summary>What <c>/v1/setup</c> said of Coach's tools, read with the conversation.</summary>
    void ShowTools(System.Text.Json.JsonElement? setup)
    {
        if (setup is { } s) tools = CoachTools.Read(s);
        ShowToolsRow();
    }

    void ShowToolsRow()
    {
        // Another device's to give (tafs cloud's approves_here: false): the app's "approve on another device" line in the row's
        // place, which opens nothing and offers no Give here.
        // A session that may ask its phone asks for the batch instead (CoachTools.PhoneBatch): the step's own row then.
        var mayAsk = AskPhoneTools is not null;
        var elsewhere = tools?.ElsewhereLine(App.Words, mayAsk);
        var asks = mayAsk && tools?.PhoneBatch is not null;
        var row = elsewhere ?? (GiveTools is null && !asks ? null : tools?.Row(App.Words));
        ToolsRow.Content = row ?? "";
        ToolsRow.IsEnabled = elsewhere is null;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(ToolsRow, row ?? "");
        ToolsRow.Visibility = row is null ? Visibility.Collapsed : Visibility.Visible;
        // The box locks, or opens again, with what's still to give.
        ShowChatTools();
    }

    async void OnToolsRow(object sender, RoutedEventArgs e)
    {
        if (tools is { ToGive: true, ApprovesHere: false, PhoneBatch: { } batch } elsewhere && AskPhoneTools is { } ask)
        {
            await AskToolsAsync(elsewhere, batch, ask);
            return;
        }
        if (tools is not { ToGive: true, ApprovesHere: true } shown || GiveTools is not { } give) return;
        var w = App.Words;
        // Why it wasn't given, above the step: a refusal in KIFF's words, or that tafs cloud's pair changed and the step was redrawn.
        var why = Words("", 13, "TafsNoText");
        why.Visibility = Visibility.Collapsed;
        var scroll = new ScrollViewer { MaxHeight = 520 };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Content = scroll, DefaultButton = ContentDialogButton.Primary,
        };
        void Draw()
        {
            var step = shown.Step;
            dialog.Title = step?.Title is { Length: > 0 } t0 ? t0 : w.Get("coach.tools.title");
            dialog.PrimaryButtonText = GiveWords();
            dialog.CloseButtonText = step?.NotNow is { Length: > 0 } nn ? nn : w.Get("common.not_now");
            scroll.Content = StepBody(shown, why);
        }
        string GiveWords() => shown.Step?.Give is { Length: > 0 } gw ? gw : w.Get("coach.tools.give");
        Draw();
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            args.Cancel = true;
            var deferral = args.GetDeferral();
            (dialog.PrimaryButtonText, dialog.IsPrimaryButtonEnabled, why.Visibility) = (w.Get("coach.tools.giving"), false, Visibility.Collapsed);
            ToolsGiven given;
            try { given = await give(shown); }
            finally
            {
                (dialog.PrimaryButtonText, dialog.IsPrimaryButtonEnabled) = (GiveWords(), true);
                deferral.Complete();
            }
            if (given.Given) { dialog.Hide(); return; }
            // tafs cloud asks for something other than what was read: nothing was signed; this is drawn, and asked again.
            if (given.Changed is { ToGive: true } changed)
            {
                (shown, tools) = (changed, changed);
                Draw();
            }
            if (given.Why is { } said) (why.Text, why.Visibility) = (said, Visibility.Visible);
        };
        // Give asks Windows Hello: while it can't confirm here, why, above the step, and Give off.
        ApprovalGate.Notice(dialog);
        await dialog.ShowAsync();
        // Read again: the row goes once they're given.
        await LoadThreadAsync();
    }

    /// <summary>How often an open ask is read again: the phone's answer shows within this.</summary>
    static readonly TimeSpan ToolsAskReadEvery = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The step, asked of the phone (3.1): its Give sends KIFF the batch exactly as tafs cloud served it, signed by this PC's device
    /// key with nothing asked of the person, since the ask grants nothing. The phone signs and sends it itself, with its own draft
    /// for a pair. The step shows who it went to and the time left, with Cancel, then how it ended; approved, it closes and
    /// <c>/v1/setup</c> is read again.
    /// </summary>
    async Task AskToolsAsync(CoachTools shown, byte[] batch, Func<byte[], Task<global::Tafs.Core.Kiff.Sent>> ask)
    {
        var w = App.Words;
        var why = Words("", 13, "TafsNoText");
        why.Visibility = Visibility.Collapsed;
        var line = Words("", 13, "TafsInkText");
        var wait = Words("", 12, "TafsDimText");
        var scroll = new ScrollViewer { MaxHeight = 520 };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Content = scroll, DefaultButton = ContentDialogButton.Primary,
        };
        global::Tafs.Core.Kiff.HeldAsk? state = null;
        var open = true;
        string GiveWords() => shown.Step?.Give is { Length: > 0 } gw ? gw : w.Get("coach.tools.give");
        string NotNow() => shown.Step?.NotNow is { Length: > 0 } nn ? nn : w.Get("common.not_now");
        global::Tafs.Core.Kiff.AskShown Now() => global::Tafs.Core.Kiff.HeldAskScreen.Shown(w, state, DateTimeOffset.UtcNow, GiveWords());
        void Draw()
        {
            var now = Now();
            dialog.Title = shown.Step?.Title is { Length: > 0 } t0 ? t0 : w.Get("coach.tools.title");
            var body = StepBody(shown, why);
            PlaceAt(body, 1, line);
            PlaceAt(body, 2, wait);
            scroll.Content = body;
            (line.Text, line.Visibility) = (now.Line ?? "", now.Line is null ? Visibility.Collapsed : Visibility.Visible);
            (wait.Text, wait.Visibility) = (now.Wait ?? "", now.Wait is null ? Visibility.Collapsed : Visibility.Visible);
            dialog.PrimaryButtonText = now.AskAgain ? w.Get("approval.ask_again") : GiveWords();
            dialog.IsPrimaryButtonEnabled = (now.Asks || now.AskAgain) && !now.Busy;
            dialog.CloseButtonText = now.Cancel ? w.Get("common.cancel") : NotNow();
        }
        async Task WaitOnAsync(global::Tafs.Core.Kiff.Asked asked)
        {
            while (open && state?.Asked?.Id == asked.Id && !global::Tafs.Core.Kiff.Asks.IsOver(asked.Status)
                   && !global::Tafs.Core.Kiff.AskLines.PastGrace(asked, DateTimeOffset.UtcNow))
            {
                await Task.Delay(ToolsAskReadEvery);
                if (!open || state?.Asked?.Id != asked.Id || ReadToolsAsk is not { } read) return;
                var r = await read(asked);
                if (!open || state?.Asked?.Id != asked.Id) return;
                if (r is { Kind: global::Tafs.Core.Kiff.CheckedKind.Now, Asked: { } fresh })
                {
                    asked = fresh with { PhoneName = fresh.PhoneName.Length > 0 ? fresh.PhoneName : asked.PhoneName };
                    state = asked.Status == global::Tafs.Core.Kiff.AskStatus.Cancelled ? null : new(Asked: asked);
                }
                Draw();
                if (asked.Status == global::Tafs.Core.Kiff.AskStatus.Done)
                {
                    dialog.Hide();
                    return;
                }
            }
            if (open) Draw();
        }
        Draw();
        dialog.PrimaryButtonClick += async (sender, args) =>
        {
            args.Cancel = true;
            state = new(Sending: true);
            Draw();
            var sent = await ask(batch);
            if (!open)
            {
                // Closed while it was being sent: an ask that reached the phone is cancelled at once, never left to expire there.
                if (sent is { Kind: global::Tafs.Core.Kiff.SentKind.Asked, Asked: { } late } && CancelToolsAsk is { } cancelLate) _ = cancelLate(late);
                return;
            }
            switch (sent.Kind)
            {
                case global::Tafs.Core.Kiff.SentKind.Asked when sent.Asked is { } asked:
                    state = new(Asked: asked);
                    Draw();
                    await WaitOnAsync(asked);
                    return;
                case global::Tafs.Core.Kiff.SentKind.SignedOut:
                    dialog.Hide();
                    return;
                case global::Tafs.Core.Kiff.SentKind.Refused:
                    state = new(Refused: sent.Refused, RefusedPhone: sent.RefusedPhone);
                    break;
                case global::Tafs.Core.Kiff.SentKind.NotAsked:
                    state = null;
                    break;
                default:
                    state = new(Failed: true);
                    break;
            }
            Draw();
        };
        // Cancel while it's open: this PC's Cancel, as KIFF ends it (a miss); the step closes either way.
        dialog.CloseButtonClick += (_, _) =>
        {
            if (state?.Asked is { } asked && !global::Tafs.Core.Kiff.Asks.IsOver(asked.Status) && CancelToolsAsk is { } cancel) _ = cancel(asked);
        };
        await dialog.ShowAsync();
        open = false;
        // Read again: the row goes once they're given.
        await LoadThreadAsync();
    }

    /// <summary>
    /// Puts <paramref name="e"/> at <paramref name="index"/> in a freshly built body, taken out of the body it was in first: a
    /// XAML element has one parent, and inserting one that still has its last draw's body throws.
    /// </summary>
    static void PlaceAt(Panel body, int index, FrameworkElement e)
    {
        if (e.Parent is Panel before) before.Children.Remove(e);
        body.Children.Insert(index, e);
    }

    /// <summary>The step as tafs cloud words it: intro, groups, and under Details each tool and Coach's Cards in KIFF's words.</summary>
    static StackPanel StepBody(CoachTools shown, TextBlock why)
    {
        var w = App.Words;
        var step = shown.Step;
        var body = new StackPanel { Spacing = 10 };
        // The same line, moved from the step drawn before.
        if (why.Parent is Panel before) before.Children.Remove(why);
        body.Children.Add(why);
        if (step?.Intro is { Length: > 0 } intro) body.Children.Add(Words(intro, 15, "TafsInkText"));
        foreach (var g in step?.Groups ?? [])
        {
            if (g.Name.Length > 0) body.Children.Add(Words(g.Name, 14, "TafsInkText"));
            if (g.Line.Length > 0) body.Children.Add(Words(g.Line, 13, "TafsSoftText"));
        }
        var details = new StackPanel { Spacing = 6 };
        foreach (var g in step?.Groups ?? [])
            foreach (var t in g.Tools)
            {
                details.Children.Add(Words(t.Name, 13, "TafsInkText"));
                if (t.Does.Length > 0) details.Children.Add(Words(t.Does, 13, "TafsSoftText"));
                if (t.Why.Length > 0) details.Children.Add(Words(t.Why, 12, "TafsDimText"));
            }
        if (shown.Card is { } card)
        {
            if (card.CardTitle is { Length: > 0 } title) details.Children.Add(Words(title, 13, "TafsInkText"));
            foreach (var c in card.Cards)
            {
                if (c.Title.Length > 0) details.Children.Add(Words(c.Title, 13, "TafsInkText"));
                foreach (var line in c.Lines) details.Children.Add(Words(line, 12, "TafsSoftText"));
            }
        }
        if (details.Children.Count > 0)
            body.Children.Add(new Expander { Header = step?.Details is { Length: > 0 } d ? d : w.Get("common.details"), Content = details,
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left });
        return body;
    }
}
