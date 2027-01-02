using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Tafs.Core.Approvals;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.App;

/// <summary>
/// Install this version, for whoever manages a tafs cloud taf, on a PC whose passkey signs or that asks a phone (the iPad's <c>prepareSwitch</c>,
/// <c>VersionCardSheet</c> and <c>useVersion</c>): the switch begun, the Card it waits for read, the install, and Not now. The install is
/// told whether the page that asked is still open: a phone is asked for nothing more once it's left.
/// </summary>
public sealed record TafInstalling(Func<int, bool, bool, Task<SwitchBegun>> Begin, Func<string, Task<(AgentDraft? Draft, string? Why)>> Card,
    Func<int, AgentDraft?, Func<bool>, Task<SwitchResult>> Install, Func<Task<string?>> Cancel)
{
    /// <summary>
    /// On a PC that approves nothing: the version asked of the phone (<see cref="TafSwitch.AskAsync"/>) in place of <see cref="Begin"/>,
    /// from a card in Coach's chat, which has its lines on it.
    /// </summary>
    public Func<int, Task<(VersionSwitch? Waits, string? Why)>>? AskPhone { get; init; }

    /// <summary>
    /// On that same PC, from the list of versions: what the yes would be for, read before anybody is asked (<see cref="TafSwitch.ReadyAsync"/>).
    /// <see cref="Install"/> then asks the phone (<see cref="TafSwitch.InstallByPhoneAsync"/>).
    /// </summary>
    public Func<int, Task<(bool Ready, AgentDraft? Card, string? Why)>>? Ready { get; init; }

    /// <summary>Decline on a change's card (<see cref="ChangeDecline"/>).</summary>
    public required Func<int, Task<ChangeDeclined>> Decline { get; init; }
}

public sealed partial class TafPage
{
    /// <summary>Why the last install didn't go, under the versions.</summary>
    string? installWhy;
    /// <summary>A version whose Card KIFF said moved on since it was drafted: "Draft its Card again".</summary>
    int? staleVersion;
    /// <summary>A version a run of the taf is in the way of: "Stop it and install".</summary>
    int? blockedVersion;
    /// <summary>The version installing now: one switch at a time.</summary>
    int? installing;
    /// <summary>A version being turned down: its answer is on its way, and nothing else is pressed meanwhile.</summary>
    bool declining;

    /// <summary>Decline, beside Install, for a change that still waits; an older version is a way back, and has none.</summary>
    Button? DeclineButton(TafVersion v) =>
        opening?.Installing is null || versions?.Waits(v.N) != true ? null : ChangeNo.Button(v.N, installing is null && !declining, () => DeclineVersionAsync(v.N));

    /// <summary>
    /// Home was read, and Versions stands open with a change that waits: its yes or its no may have been given elsewhere, so they're read
    /// again. Drawn anew only where one ended, so what's being read stays; one that can't be read keeps what stands there.
    /// </summary>
    async Task ReadWaitingVersionsAsync()
    {
        if (tab != TafTab.Card || cardScreen != CardScreen.Versions || installing is not null || declining || opening is not { CloudId: { } id, Read: { } read }) return;
        var since = (await read(TafVersions.Path(id))).Answer is { } a ? TafVersions.Read(a) : null;
        if (opening?.CloudId != id || installing is not null || declining || since is null || versions?.EndedIn(since) != true) return;
        versions = since;
        ShowVersionLine();
        if (tab == TafTab.Card && cardScreen == CardScreen.Versions) ShowCards();
    }

    /// <summary>The no goes to tafs cloud, and the row says what came of it from that answer; then the versions are read again.</summary>
    async Task DeclineVersionAsync(int n)
    {
        if (installing is not null || declining || opening is not { Installing: { } calls, CloudId: { } id }) return;
        (declining, installWhy) = (true, null);
        ShowCards();
        ChangeDeclined said;
        try { said = await calls.Decline(n); }
        finally { declining = false; }
        if (opening?.CloudId != id) return;
        installWhy = said.Why;
        if (said.Words is { } words) versions = versions?.TurnedDown(n, words);
        if (tab == TafTab.Card && cardScreen == CardScreen.Versions) ShowCards();
        await LoadVersionsAsync();
    }

    /// <summary>
    /// Install this version, under a version that isn't live, as the iPad's row: off while another switch is under way or a
    /// trial is open (Install ends a trial), and "Installing…" while it goes.
    /// </summary>
    Button? InstallButton(WordBook w, TafVersion v)
    {
        if (v.Live || v.Declined || opening?.Installing is null) return null;
        var install = new Button
        {
            Content = w.Get(installing == v.N ? "version.installing" : "version.install_this"), Style = Look("TafsOutlineButton"),
            IsEnabled = installing is null && !declining && openTrial is null && (versions?.Switching is null || versions.Switching == v.N),
        };
        AutomationProperties.SetName(install, w.Get("version.install_this") + ", " + w.Get("version.number", ("version", v.N.ToString(CultureInfo.InvariantCulture))));
        install.Click += (_, _) => _ = UseVersionAsync(v);
        return install;
    }

    /// <summary>
    /// Under the versions: a switch under way ("Installing version 3", that the taf doesn't run until it's done, Finish and
    /// Cancel), Draft its Card again, Stop it and install, and why the last install didn't go.
    /// </summary>
    void AddInstallState(WordBook w, StackPanel inside)
    {
        if (opening?.Installing is not { } calls || versions is not { } list) return;
        if (list.Switching is { } n && list.Versions.FirstOrDefault(x => x.N == n) is { } under)
        {
            inside.Children.Add(Words(w.Get("version.doesnt_run_until"), 13, "TafsSoftText"));
            var row = new WrapRow();
            var finish = new Button { Content = w.Get(installing == n ? "version.installing" : "version.finish"), Style = Look("TafsOutlineButton"), IsEnabled = installing is null };
            finish.Click += (_, _) => _ = UseVersionAsync(under);
            var cancel = new Button { Content = w.Get("common.cancel"), Style = Look("TafsOutlineNo"), IsEnabled = installing is null };
            cancel.Click += async (_, _) =>
            {
                installWhy = await calls.Cancel();
                await LoadVersionsAsync();
            };
            row.Children.Add(finish);
            row.Children.Add(cancel);
            inside.Children.Add(row);
        }
        if (staleVersion is { } stale && list.Versions.FirstOrDefault(x => x.N == stale) is { } again)
        {
            var redraft = new Button { Content = w.Get("version.redraft"), Style = Look("TafsOutlineButton"), IsEnabled = installing is null };
            redraft.Click += (_, _) => _ = UseVersionAsync(again, redraft: true);
            inside.Children.Add(redraft);
        }
        if (blockedVersion is { } blocked && list.Versions.FirstOrDefault(x => x.N == blocked) is { } waiting)
        {
            // One step: what's in the way stops (a held call withdrawn, nothing sent), then the install begins.
            var stop = new Button { Content = w.Get("version.stop_and_install"), Style = Look("TafsOutlineButton"), IsEnabled = installing is null };
            stop.Click += (_, _) => _ = UseVersionAsync(waiting, stopBlocking: true);
            inside.Children.Add(stop);
        }
        // What the last switch stopped while it waited on the owner, on a line of its own: an install or a Cancel after it
        // doesn't wipe it, and the next switch clears it.
        if (switchStopped is { } stopped) inside.Children.Add(Words(stopped.Words, 13, "TafsNoText"));
        if (installWhy is { } why) inside.Children.Add(Words(why, 13, "TafsNoText"));
    }

    /// <summary>
    /// Install this version, as the iPad's <c>use</c>: the switch begins (from here the taf doesn't run); with a Card, it's read
    /// before Windows Hello; without, one Windows Hello makes it live. Done, the versions and the dial are read again.
    /// </summary>
    async Task UseVersionAsync(TafVersion v, bool redraft = false, bool stopBlocking = false)
    {
        if (installing is not null || opening?.Installing is not { } calls) return;
        var mine = opening;
        // Each switch starts clean: an earlier one's stop (and its Retry) never shows for this one.
        (installing, installWhy, switchStopped) = (v.N, null, null);
        ShowVersionsAgain();
        try
        {
            // Asked of a phone: what the yes is for is read here first, and nobody is asked for anything before its button.
            if (calls.Ready is { } read)
            {
                var (ready, card, why) = await read(v.N);
                if (opening != mine) return;
                installWhy = why;
                if (!ready) return;
                // Nothing left to sign, on a version that brings a Card: it has its yes already, and it's what goes live, so it's shown.
                if (card is null && v.Draft is { Length: > 0 } own)
                {
                    (card, installWhy) = await calls.Card(own);
                    if (opening != mine || card is null) return;
                }
                installing = null;
                // Finish comes here too, on a version whose switch is under way: a Not now there drops it, so the taf runs again.
                await ReadVersionCardAsync(v, null, card, begun: versions?.Switching == v.N);
                return;
            }
            var begun = await calls.Begin(v.N, redraft, stopBlocking);
            if (opening != mine) return;
            if (begun.Switch is not { } sw)
            {
                (installWhy, blockedVersion) = (begun.Why, begun.Blocked ? v.N : null);
                return;
            }
            (staleVersion, blockedVersion) = (null, null);
            // What the switch stopped while it waited on the owner's answer, in tafs cloud's words: said here, and in the chat
            // with Retry on that task's message (one click, never by itself).
            if (begun.StoppedWords is { } stoppedWords)
            {
                switchStopped = (stoppedWords, begun.Stopped);
                if (tab == TafTab.Chat) ShowChat();
            }
            if (sw.Draft is null) Settle(await calls.Install(v.N, null, () => opening == mine && IsLoaded), v);
            else
            {
                installing = null;
                await ReadVersionCardAsync(v, sw.Draft, null);
            }
        }
        finally
        {
            // Coach's held install answers only the install it began: cancelled or refused, it isn't kept for a later one.
            if (holdAfterLive?.N == v.N) holdAfterLive = null;
            if (opening == mine)
            {
                installing = null;
                await LoadVersionsAsync();
                // The Card's row says which version is live, from the Setup read.
                _ = LoadSetupAsync();
                if (knob is not null) await LoadKnobAsync();
            }
        }
    }

    /// <summary>What the last switch stopped (tafs cloud's words, and the tasks), for the chat's Retry; none once it's sent or gone.</summary>
    (string Words, IReadOnlyList<StoppedRun> Runs)? switchStopped;

    /// <summary>Retry, for a task the switch stopped: its message sent again as a new one, once, on the owner's click.</summary>
    async Task RetryStoppedAsync(string text)
    {
        // Once: a second click, queued before the chat redrew without the button, finds it already sent.
        if (switchStopped is null) return;
        switchStopped = null;
        ShowChat();
        await SendTextAsync(text);
    }

    /// <summary>What an install came to: live, the Card shown again, Draft its Card again, or why.</summary>
    void Settle(SwitchResult result, TafVersion v)
    {
        if (result.Stale) staleVersion = v.N;
        installWhy = result.Why;
        // Coach's held install: the hold is approved only now that its version is live, and only for that version.
        if (result.Live && holdAfterLive is { } after && holdAfterLive.Value.N == v.N)
        {
            holdAfterLive = null;
            _ = after.Then();
        }
        // Installed from here, not from Needs you: Coach's held install of this same version is answered too, so it never waits
        // in Needs you for a version that's live (the iPad's useVersion fold-in, Android's tafs#2867).
        else if (result.Live) _ = opening?.AnswerHeldInstall?.Invoke(v.N);
    }

    /// <summary>Coach's held install's answer, waiting for its version to go live.</summary>
    (int N, Func<Task> Then)? holdAfterLive;
    bool holdInstallStarted;

    /// <summary>
    /// Coach's held install, once the versions are read (<see cref="TafHoldInstall"/>): its version installed as Install this
    /// version does, with what's in the way stopped (the iPad's <c>stopBlocking: approving != nil</c>), once per opening.
    /// </summary>
    void StartHoldInstall()
    {
        if (holdInstallStarted || opening?.HoldInstall is not { } hold || versions?.Versions.FirstOrDefault(x => x.N == hold.N) is not { } v) return;
        holdInstallStarted = true;
        holdAfterLive = (hold.N, hold.AfterLive);
        _ = UseVersionAsync(v, stopBlocking: true);
    }

    /// <summary>
    /// The Card a version brings, as the owner reads it before Windows Hello (the iPad's <c>VersionCardSheet</c>): "Version 3:
    /// what changed", each Card's lines, and that the taf doesn't run while it switches. Install this version signs exactly what
    /// was shown; Cancel drops the switch, and the taf runs as it was. A Card that changed meanwhile opens again, to read anew.
    /// </summary>
    async Task ReadVersionCardAsync(TafVersion v, string? draftId, AgentDraft? read, bool begun = true)
    {
        if (opening?.Installing is not { } calls) return;
        var w = App.Words;
        var n = v.N.ToString(CultureInfo.InvariantCulture);
        var (draft, why) = draftId is null || read is not null ? (read, null) : await calls.Card(draftId);
        // It brings no Card: what goes live is the version alone.
        var plain = draftId is null && draft is null;
        var body = new StackPanel { Spacing = 10 };
        var head = Words(v.Note is { Length: > 0 } note ? w.Get("version.number_note", ("version", n), ("note", note)) : w.Get("version.number", ("version", n)), 17, "TafsInkText");
        head.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        body.Children.Add(head);
        // A draft that connects an app takes its one yes only where Coach's card would: every app named, and on the phone.
        var noYes = draft is { Cards: not null } drawn ? TafSwitch.NoYesOnSheet(w, drawn, calls.AskPhone is not null) : null;
        if (draft is { Cards: not null })
        {
            body.Children.Add(DraftCards(draft, w));
            if (noYes is not null) body.Children.Add(Words(noYes, 13, "TafsNoText"));
            // Asked of the phone, no Windows Hello is named.
            var removes = draft.Retires is { Count: > 0 };
            body.Children.Add(Words(calls.AskPhone is not null ? w.Get(removes ? "version.card_note.removes" : "version.card_note.issues")
                : w.Get(removes ? "version.card_note.removes_biometry" : "version.card_note.issues_biometry",
                    ("biometry", Tafs.Core.Coach.CoachScreen.Biometry)), 12, "TafsSoftText"));
        }
        else if (plain) body.Children.Add(Words(w.Get("version.intro"), 14, "TafsInkText"));
        else body.Children.Add(Words(why ?? w.Get("version.card_unreadable"), 13, "TafsNoText"));
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, RequestedTheme = ActualTheme, Title = plain ? w.Get("version.install_title", ("version", n)) : w.Get("card.its_card"),
            Content = new ScrollViewer { Content = body, MaxHeight = 480 },
            PrimaryButtonText = w.Get("version.install_this"), CloseButtonText = w.Get("common.cancel"),
            DefaultButton = ContentDialogButton.Close, IsPrimaryButtonEnabled = plain || draft?.Cards is not null && noYes is null,
        };
        if (calls.AskPhone is null) ApprovalGate.Notice(dialog);
        var mine = opening;
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            // Not now: the switch it began is dropped, and the taf runs as it was. Read before a phone was asked, there's none to drop.
            if (begun) installWhy = await calls.Cancel();
            return;
        }
        if (opening != mine) return;
        installing = v.N;
        ShowVersionsAgain();
        // Exactly the draft shown, by its id and version.
        var result = await calls.Install(v.N, draft, () => opening == mine && IsLoaded);
        if (opening != mine) return;
        installing = null;
        Settle(result, v);
        // The terms changed between the screen and the click: shown again, to read anew.
        if (result.Changed is { } fresh) await ReadVersionCardAsync(v, draftId, fresh);
    }

    void ShowVersionsAgain()
    {
        if (tab == TafTab.Card && cardScreen == CardScreen.Versions) ShowCards();
        if (tab == TafTab.Setup && setupScreen != SetupScreen.Main) ShowSetup();
    }

    /// <summary>
    /// Make it live, on the dial's waiting version, as the iPad's <c>KnobPendingPanel.confirm</c>: the versions and the dial read
    /// again, then the same install as Versions', to that version. Not offered on a PC that can't sign it.
    /// </summary>
    Button? MakeLiveButton(WordBook w, KnobPending pending)
    {
        if (opening?.Installing is null) return null;
        var live = new Button
        {
            // Asked of the phone, no Windows Hello is named.
            Content = installing is null && opening.Installing.AskPhone is not null ? w.Get("version.install_this")
                : installing is null ? w.Count("knob.make_live", pending.Changes, ("biometry", Tafs.Core.Coach.CoachScreen.Biometry)) : w.Get("common.confirming"),
            Style = Look("TafsPrimary"), IsEnabled = installing is null, HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetAutomationId(live, "setup.makeLive");
        live.Click += async (_, _) =>
        {
            await LoadVersionsAsync();
            await LoadKnobAsync();
            if (knob?.Pending?.Version != pending.Version || versions?.Versions.FirstOrDefault(v => v.N == pending.Version) is not { } version) return;
            await UseVersionAsync(version);
        };
        return live;
    }
}
