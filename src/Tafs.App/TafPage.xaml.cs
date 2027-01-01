using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Tafs.Core.Home;
using Tafs.Core.Record;
using Tafs.Core.Taf;
using Tafs.Core.Voice;

namespace Tafs.App;

/// <summary>
/// What a taf's page opens with: its head, its Card bar (none without a Card), its Activity for a filter, its Setup (none
/// yet from tafs cloud), and the tab it opens on. tafs cloud's comes in its own change; until then, the iPad's sample.
/// </summary>
/// A taf tafs cloud runs has its id there and the read its Activity comes through.
public sealed record TafOpening(TafHead Head, CardBarLine? Card, Func<string, ActivityPage> Activity, SetupOpening? Setup = null,
    TafTab OpensOn = TafTab.Activity, IReadOnlyList<TafCard>? Cards = null, string IssuedBy = "", string? CloudId = null,
    Func<string, Task<CloudRead>>? Read = null, Func<string, string?, Task<CloudRead>>? ReadWithProof = null,
    Func<Task<string?>>? SetupProof = null, bool Revoked = false, IReadOnlyList<Tafs.Core.Coach.ChatMessage>? SampleChat = null,
    TafHalt? Halt = null, Func<string, byte[], Task<CloudRead>>? Send = null, bool Manages = false, TafStream? Stream = null,
    TafResumeStream? ResumeStream = null,
    TafRemove? Remove = null, Func<HttpMethod, string, byte[]?, Task<CloudRead>>? Change = null, TafStarts? Starts = null,
    bool Paused = false, string? Email = null, string? TimeZone = null, Action? AskCoach = null, SetupScreen SetupOn = SetupScreen.Main,
    TafHealth? Health = null, Action<string>? AskCoachWith = null, Action? OpenUsage = null, Func<bool>? MayUseCoach = null, Action? OpenConnectApps = null,
    CardScreen CardOn = CardScreen.Main, bool CreditsPrevious = false, TafHoldInstall? HoldInstall = null, TafTrying? Trying = null, TafInTrial? InTrial = null,
    TafInstalling? Installing = null, Func<int, KnobItem, Task<KnobEventResult>>? ApproveEvent = null, TafSharing? Share = null,
    Action<string>? AskCoachAbout = null, Func<Task<string?>>? Revoke = null, bool RevokeNeedsApprover = false, string? TimeZoneWords = null, string? ScheduleTimeZoneWords = null,
    Func<IReadOnlyList<Tafs.Core.NeedsYou.HeldCall>>? Held = null, TafSteps? Steps = null, TafFiles? Files = null, TafDoorSigning? DoorSigning = null,
    string? DoorOn = null, TafSlackDoor? SlackDoor = null, ConnectAppsConnecting? Connecting = null,
    Func<CardUnitException, Border?>? CardUnit = null, TafNextStep? Next = null,
    Func<IReadOnlyList<string>, string, Task<(int Left, string? Why, bool Stopped)>>? EndConnection = null,
    Func<IReadOnlyList<CardUnitException>>? CardUnitsListed = null,
    Func<string, Task<(Tafs.Core.Kiff.PlanqueGrant? Grant, string? LastFailed)>>? ConnectionOf = null,
    Func<int, Task>? AnswerHeldInstall = null, string? CaseOn = null, TafTalk? Talk = null, TafRanOut? RanOut = null)
{
    /// <summary>
    /// Coach, improving this taf (the iPad's <c>improveTaf</c>), for someone who may use Coach as KIFF says when it's drawn:
    /// KIFF's answer can come after the page opened, so it's asked each time, never kept from the opening.
    /// </summary>
    public Action? Improve => MayUseCoach?.Invoke() == true ? AskCoach : null;

    /// <summary>
    /// Sign in again on a browser connection (its grant, and where its problem is kept): planque's live view, over the
    /// window. Why it didn't open, else none. With none, it isn't offered.
    /// </summary>
    public Func<string, string, Task<string?>>? SiteSignIn { get; init; }

    /// <summary>tafs cloud's check that a connection (its grant) is still unused, before Disconnect ends it.</summary>
    public Func<string, Task<CloudRead>>? DisconnectCheck { get; init; }

    /// <summary>
    /// Needs you, from a running list's run waiting on the person: at its hold's card when tafs cloud names one, else at the top.
    /// Its answer is there; Activity is a record with no buttons.
    /// </summary>
    public Action<string?>? OpenNeedsYou { get; init; }

    /// <summary>What it may do by all its Cards in force, as the server draws it now, with what's left of each limit. None: the Card tab as before.</summary>
    public Func<Task<CloudRead>>? CardsNow { get; init; }
}

/// <summary>
/// Your step on a taf's page, as the iPad's <c>request(_:)</c>: a request's step answered there too, in place of its line,
/// with Home's step when listed (it carries the vendor's link tafs cloud vouched for), else the request's own. Read as it's
/// drawn, so an answer elsewhere, Windows Hello's state and an answer going show at once.
/// </summary>
/// <param name="Listed">Home's step for a hand-off, if listed.</param>
/// <param name="Answered">Answered or ended on this PC: the request's line again.</param>
/// <param name="CanAnswer">Whether this PC answers steps (the device key, and someone who answers the account's holds).</param>
/// <param name="Answering">An answer going for this hand-off: Done and Skip off.</param>
/// <param name="Answer">Done (true) or Skip (false), through Needs you's own answering.</param>
/// <param name="CheckHello">Check again, when Windows Hello wasn't ready.</param>
/// <param name="Why">Why the last answer didn't go through (Needs you's own line), drawn under the step it was for.</param>
public sealed record TafSteps(Func<string, Tafs.Core.NeedsYou.YourStep?> Listed, Func<string, bool> Answered, Func<bool> CanAnswer,
    Func<string, bool> Answering, Func<Tafs.Core.NeedsYou.HelloReadiness> Hello, Action<Tafs.Core.NeedsYou.YourStep, bool> Answer, Action CheckHello,
    Func<string, string?> Why);

/// <summary>
/// A taf's files, as the iPad's <c>TafFilesEntry</c>: the account's list read for its count (none while it's read or when the
/// read fails), and Files opened on this taf.
/// </summary>
public sealed record TafFiles(Func<Task<IReadOnlyList<Tafs.Core.Files.DeliveredFile>?>> Load, Action Open);

/// <summary>
/// A door "From another application"'s signed changes (docs/doors.md), for whoever manages the taf on a PC that approves with its
/// passkey, as Remove for good: one Windows Hello naming the act, its assertion over the method, path and these exact bytes,
/// then the change sent with it. <c>Send</c> answers null when Windows Hello was closed (nothing sent); <c>Cloud</c> is tafs
/// cloud's address, for the door's endpoint.
/// </summary>
public sealed record TafDoorSigning(Func<HttpMethod, string, byte[], string, Task<CloudRead?>> Send, Uri Cloud)
{
    /// <summary>That the phone signs these, on a PC that doesn't approve.</summary>
    public bool OnPhone { get; init; }
}

/// <summary>
/// Remove for good, for whoever manages the taf on a PC that signs with its passkey: what goes with it, in tafs cloud's words,
/// for the confirmation, and the removal itself (<see cref="TafRemoval.RemoveAsync"/>).
/// </summary>
public sealed record TafRemove(Func<Task<string?>> Goes, Func<Task<RemovalResult>> Run);

/// <summary>A POST to tafs cloud whose answer streams: its status, its body when refused, and the open answer when not.</summary>
public delegate Task<(int Status, string Body, System.Net.Http.HttpResponseMessage? Open)> TafStream(string path, byte[] body, CancellationToken cancel);

/// <summary>A run's stream opened again (a GET to tafs cloud's stream host), as the iPad's <c>resumeRun</c>.</summary>
public delegate Task<(int Status, string Body, System.Net.Http.HttpResponseMessage? Open)> TafResumeStream(string path, CancellationToken cancel);

/// <summary>
/// Coach's held install, opened from Needs you (the iPad's <c>beginCoachInstall</c> and <c>useVersion(approving:)</c>): version
/// <paramref name="N"/> installed on this page once its versions are read, with what's in the way stopped, its Card read first
/// when it brings one; <paramref name="AfterLive"/> answers the hold, only once the version is live.
/// </summary>
public sealed record TafHoldInstall(int N, Func<Task> AfterLive);

/// <summary>A taf's halt row, for whoever manages the taf: how its halt is read, and what opens its screen.</summary>
public sealed record TafHalt(Func<Task<Halt?>> Read, Action Open);

/// <summary>The sample's Setup, as taf-setup.png: its job and the notes it keeps.</summary>
public sealed record SetupOpening(string Job, IReadOnlyList<MemoryNote> Notes);

/// <summary>One day of a taf's Activity, as drawn: tafs cloud sends a day going on from the page before with no title.</summary>
public sealed record TafDayView(string Title, IReadOnlyList<TafLineView> Lines) { public Visibility HasTitle => Title.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }

/// <summary>
/// A line's next step on a tafs cloud taf (the iPad's <c>NextStepRow</c>): whether it's a button for this person, and what it
/// does, with the line's title and detail as Coach's words when tafs cloud sends none.
/// </summary>
public sealed record TafNextStep(Func<NextStep, bool> Offered, Func<NextStep, string, Task> Do);

/// <summary>One line of a taf's Activity, as drawn: its dot, what it was, its time, the words under it, and any money it moved.</summary>
public sealed record TafLineView(string Title, string Time, string Detail, string Amount, Visibility HasAmount,
    Visibility IsDone, Visibility IsWaiting, Visibility IsRefused, RecordEntry? Evidence = null)
{
    /// <summary>A line as drawn; with tafs cloud's call, its receipt opens on a click (<see cref="ReportPayment.Evidence"/>).</summary>
    public static TafLineView Of(ActivityLine l, TafHead? taf = null, Func<NextStep, bool>? offered = null)
    {
        static Visibility Seen(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
        var dot = RecordScreen.DotOf(l.Kind);
        var button = l.Next is { } next && offered?.Invoke(next) == true;
        return new(l.Title, l.Time, l.Detail, l.Amount ?? "", Seen(l.Amount is not null),
            Seen(dot == Dot.Went), Seen(dot == Dot.Waiting), Seen(dot == Dot.Stopped), taf is null ? null : ReportPayment.Evidence(l, taf.Name, taf.Colour))
        {
            Next = l.Next, NextWords = l.Next?.Words ?? "", NextButton = Seen(button), NextLine = Seen(l.Next is not null && !button),
            Fallback = $"{l.Title}: {l.Detail}",
        };
    }

    /// <summary>tafs cloud's next step under the line: an outlined button for whoever may take it, else its words, 13 soft.</summary>
    public NextStep? Next { get; init; }
    public string NextWords { get; init; } = "";
    public Visibility NextButton { get; init; } = Visibility.Collapsed;
    public Visibility NextLine { get; init; } = Visibility.Collapsed;
    /// <summary>Coach's first words when tafs cloud's Ask Coach sends none: the line's title and detail, as the iPad's.</summary>
    public string Fallback { get; init; } = "";

    /// <summary>Whether a click opens its receipt.</summary>
    public bool Opens => Evidence is not null;
}

/// <summary>A taf's page, on its Chat, its Activity, its Card or its Setup.</summary>
public sealed partial class TafPage : Page
{
    TafOpening? opening;

    /// <summary>The taf on screen, for Coach's start switch: its tafs cloud id and name; none for a sample taf or a trial.</summary>
    internal (string Id, string Name)? OnScreen => opening is { CloudId: { } id, InTrial: null } o ? (id, o.Head.Name) : null;
    /// <summary>What's unfolded on this page.</summary>
    readonly Tafs.Core.Coach.OpenFolds folds = new();

    string filter = "all";
    /// <summary>tafs cloud's Activity, one set of pages a filter, as the iPad keeps them by taf and filter.</summary>
    readonly Dictionary<string, ActivityPages> cloudPages = [];
    /// <summary>tafs cloud's Setup for this taf, as last read.</summary>
    SetupRead setupRead = new();

    /// <summary>
    /// Each taf's Setup as last read in this session, by its id: opened again, its page draws at once and is read again
    /// underneath. Another session starts from nothing (<see cref="setupsFor"/> is that session's read).
    /// </summary>
    static readonly Tafs.Core.Kiff.SessionScoped<string, SetupRead> setups = new();

    /// <summary>Signed out: every taf's Setup kept goes, connections included.</summary>
    public static void ForgetSetups() => setups.Forget();
    /// <summary>Its thread, as tafs cloud last answered it, and why the last read didn't come (the iPad's chatErrors).</summary>
    Tafs.Core.Coach.CoachThread? chat;
    string? chatError;

    /// <summary>What the last read of this taf's thread came to: the clock's next one draws the chat only when it says something else.</summary>
    ChatRead chatRead;

    /// <summary>How many reads in a row of this taf's thread didn't come (<see cref="ChatFollow.AfterMissed"/>).</summary>
    int chatMissed;
    TafTab tab;
    List<MemoryNote> notes = [];
    bool paused;
    bool revoked;
    /// <summary>
    /// Its Cards as Home last read them: the page opens with them, and a version's yes changes them while it's open. Beside
    /// <c>opening</c>, which an install under way holds to and which never changes under it.
    /// </summary>
    IReadOnlyList<TafCard>? itsCards;
    string? front;

    public TafPage()
    {
        InitializeComponent();
        LiveLine.Watch(CallBarStatus);
        LiveLine.Watch(NoInternetText, shownBy: NoInternet);
        LiveLine.Watch(CallStatus);
        LiveLine.Watch(CallOutputLine, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Assertive);
        // The Activity (item cards, a door's threads and knocks, the runs) and the chat take their colours from the page's theme
        // as they're drawn, so a page that turns dark after it drew (a dark screenshot, or Account's Appearance) draws them
        // again, never a light panel or dark ink on a dark page. An item open over the page opens again in the new theme.
        ActualThemeChanged += (_, _) =>
        {
            ShowWork();
            if (openCard is { } open) OpenItem(open);
            if (tab == TafTab.Chat) ShowChat();
            if (tab == TafTab.Card) ShowCards();
            if (tab == TafTab.Setup) ShowSetup();
        };
        // A resize can take the side column in or out.
        TabBody.SizeChanged += (_, _) => ShowSide(redraw: false);
        // Refreshing, as the iPad's pull to refresh on a taf: F5 or Ctrl+R reads the tab shown again, here before Home's own keys.
        foreach (var (key, modifiers) in new[] { (Windows.System.VirtualKey.F5, Windows.System.VirtualKeyModifiers.None),
                     (Windows.System.VirtualKey.R, Windows.System.VirtualKeyModifiers.Control) })
        {
            var refresh = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = key, Modifiers = modifiers };
            refresh.Invoked += (_, a) =>
            {
                a.Handled = true;
                Refresh();
            };
            KeyboardAccelerators.Add(refresh);
        }
        // The thread read again while Chat or Activity shows: fast while it moves, then slower, then seldom (ChatFollow). Activity
        // hears from it that a run began or ended. Minimised, it waits; the next tick after reads.
        chatClock = new DispatcherTimer { Interval = ChatFollow.Fast };
        chatClock.Tick += (_, _) =>
        {
            if (!ChatFollow.ReadsFor(tab)) { chatClock.Stop(); return; }
            if (MainWindow.Hidden) return;
            _ = LoadChatAsync(byClock: true);
        };
        Unloaded += (_, _) =>
        {
            chatClock.Stop();
            // A run picked back up stops streaming here once the page is gone.
            resumeCancel?.Cancel();
            // So does a result being read aloud.
            ReadAloud.Stop();
            // And Talk: a start on its way opens nothing, and a call is hung up.
            LeaveTalk();
        };
    }

    void ShowBar(string hero, string under)
    {
        (CardHero.Text, CardUnder.Text) = (hero, under);
        AutomationProperties.SetName(CardBar, $"{hero}, {under}");
    }

    /// <summary>Home was read again: this taf's Cards as they are now, when they say something else.</summary>
    internal void HomeRead(Tafs.Core.Home.HomeTaf taf)
    {
        if (OnScreen?.Id == taf.Id) _ = ReadWaitingVersionsAsync();
        // What's left of its limits moves with each run, whatever else Home says of it.
        if (OnScreen?.Id == taf.Id && tab == TafTab.Card) _ = ReadCardTabAsync();
        if (OnScreen?.Id != taf.Id || (revoked == taf.Revoked && TafCard.Same(itsCards, taf.Cards))) return;
        (revoked, itsCards) = (taf.Revoked, taf.Cards);
        if (taf.Cards.FirstOrDefault()?.Bar(App.Words, taf.Cards.Count) is { } bar) ShowBar(bar.Hero, bar.Under);
        ShowState();
        if (tab == TafTab.Card) ShowCards();
        else ShowSide();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) => LeaveBox();

    /// <summary>Its questions that ran out changed, or a press on one did: the chat that shows them is drawn again.</summary>
    internal void RanOutChanged()
    {
        if (tab == TafTab.Chat && !handlingOpen) ShowChat();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        // The last taf's stream picked back up ends here, and its result being read aloud.
        resumeCancel?.Cancel();
        ReadAloud.Stop();
        // Another taf: nothing of the last one's is pinned.
        Unpin();
        opening = e.Parameter as TafOpening;
        ResetTalk();
        // Another taf opens on its chat's thread, never the last one's list.
        (handlingOpen, handling, handlingWhy, handlingReading) = (false, null, null, false);
        if (opening is null) return;
        OpenBox(opening);
        // A read that isn't answered is noted, so what it's for comes back by itself with the internet (ReadAgain).
        (missed, sessionRead) = (new MissedReads(), opening.Read);
        if (opening.Read is { } read)
            opening = opening with { Read = missed.Noting(read), ReadWithProof = opening.ReadWithProof is { } proven ? missed.Noting(proven) : null };
        var head = opening.Head;
        var colour = RecordLineView.Colour(head.Colour);
        Avatar.Background = colour;
        Initial.Text = head.Initial;
        NameText.Text = App.Drawn(head.Name);
        NameText.TextReadingOrder = App.ReadingOrder(head.Name);
        ShowShare();
        // Its live version in the head, for whoever manages it, read now.
        ShowVersionLine();
        _ = ShowFilesLinkAsync();
        if (opening is { CloudId: not null, Manages: true, InTrial: null }) _ = LoadVersionsAsync();
        StateText.Text = head.State;
        WaitingText.Text = head.State;
        PausedText.Text = App.Words.Get("taf.state.paused");
        StoppedText.Text = App.Words.Get("taf.state.stopped");
        notes = [.. opening.Setup?.Notes ?? []];
        // A taf whose Card KIFF revoked opens revoked, as the iPad's taf.card.revoked: its Cards say Revoked and fade.
        (revoked, itsCards) = (opening.Revoked, opening.Cards);
        if (cardTabOf != opening.CloudId) (cardTab, cardUnread, cardTabOf, cardMore) = (null, null, null, false);
        // Paused, as Home says: its chip, and Resume every start on Setup › Starts when.
        paused = opening.Paused;
        liveResults = opening.Starts?.Results;
        tab = Built(opening.OpensOn) ? opening.OpensOn : TafTab.Activity;
        // A trial: its own chat only, under its bar where the tabs are.
        if (opening.InTrial is not null)
        {
            tab = TafTab.Chat;
            TabsTrack.Visibility = Visibility.Collapsed;
            TrialBar.Visibility = Visibility.Visible;
            ShowTrialBar();
            ShowState();
            ShowTab();
            _ = LoadChatAsync();
            return;
        }

        if (opening.Card is { } card)
        {
            SmallCard.Background = colour;
            ShowBar(card.Hero, card.Under);
            AutomationProperties.SetHelpText(CardBar, App.Words.Get("taf.shows_cards"));
        }
        ShowState();
        ShowTab();
        ActivityTryAgain.Content = App.Words.Get("common.try_again");
        // Opened for one case (a reply that waits, in Needs you): read first, and said from the press on; the list is read behind it.
        if (opening is { CaseOn: { } on, Manages: true }) _ = OpenCaseAsync(on);
        Show();
        _ = LoadActivityAsync();
        _ = LoadSetupAsync();
        // Its work and its runs, above its record, for a taf tafs cloud runs.
        ShowWork();
        _ = LoadWorkAsync();
        // Its doors, for the knocks on Activity (for whoever manages it).
        _ = LoadDoorsAsync();
        // Activity's record sections (for whoever manages it).
        _ = LoadSectionsAsync();
        if (ChatFollow.ReadsFor(tab)) _ = LoadChatAsync();
        // A door's own screen, opened on that door (a screenshot of it).
        if (opening.DoorOn is { } doorOn) doorShown = doorOn;
        if (opening.SetupOn != SetupScreen.Main) OpenSetupScreen(opening.SetupOn);
        if (opening.CardOn != CardScreen.Main) OpenCardScreen(opening.CardOn);
    }

    /// <summary>
    /// Its thread, read each time the Chat shows, as the iPad's <c>.task(id: tafID)</c> on its chat: a sample taf's is its
    /// greeting, kept here. A read that doesn't come keeps the thread there was and says why under it.
    /// </summary>
    async Task LoadChatAsync(bool byClock = false)
    {
        if (opening is not { CloudId: { } id, Read: { } read } mine) return;
        // Its answer kept as it came, for tafs cloud's per-taf voice flag beside the messages (Talk).
        JsonElement? answered = null;
        var (thread, error) = await TafChat.LoadAsync(App.Words, id, async path => { var r = await read(path); answered ??= r.Answer; return r; },
            mine.InTrial is null ? null : TafTrials.ConversationPath(id));
        // An answer for a page since opened on another taf is dropped. A sign-out leaves for the sign-in page, and a taf's
        // page is never brought back from history, so an answer landing after it reaches a page nobody sees.
        if (opening != mine) return;
        var was = chatRead with { Error = chatError, Sent = sent.Count };
        var runMoved = mine.InTrial is null && ChatFollow.RunMoved(chat, thread);
        if (thread is not null)
        {
            chat = thread;
            // What the person sent stays on screen until the thread has it, as the iPad's SentMessages.merge.
            sent = TafChatSend.Merge(thread.Messages, sent, thread.Steering, DateTimeOffset.UtcNow).Waiting.ToList();
        }
        chatError = error;
        // A read that didn't come keeps the thread there was, and what it was.
        chatRead = new(thread is null ? chatRead.Answer : answered?.GetRawText(), error, sent.Count, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, ChatViews.Zone).DateTime));
        chatMissed = thread is null ? chatMissed + 1 : 0;
        chatReadAt = DateTimeOffset.UtcNow;
        // Read afresh each time: no answer, no Talk.
        voice = answered is { } conversation ? TafVoice.Read(conversation) : null;
        _ = LoadVoiceAsync();
        // A run at work that nothing streams here: picked back up, as the iPad's resumeChat (once per run).
        if (thread?.WorkingRun is { } run && thread.Working is { } session) _ = ResumeAsync(run, session);
        // While a run of its works, or a message waits for the thread, read again, as the iPad's chat does as it works.
        // Each read says how long until the next: fast while it moves, slower when quiet, none after half an hour (ChatFollow).
        // A run no chat started that works or waits has its result card still to come: read again for it too.
        var awaited = thread?.Working is not null || sent.Count > 0 || ChatFollow.Unanswered(chat, DateTimeOffset.UtcNow) || (mine.InTrial is null && TafResults.ToCome(chat?.Results ?? []));
        if (ChatFollow.AfterMissed(chatMissed, Internet.Here) is { } soon)
        {
            chatClock.Interval = soon;
            chatClock.Start();
        }
        else if (awaited || thread is not null)
        {
            chatClock.Interval = chatFollow.Wait(awaited, ChatFollow.Signature(chat, sent.Count), DateTimeOffset.UtcNow, Random.Shared.NextDouble());
            chatClock.Start();
        }
        else
        {
            chatFollow.Reset();
            chatClock.Stop();
        }
        if (tab == TafTab.Chat && ChatFollow.Draws(byClock, was, chatRead)) ShowChat();
        // The chat is read whatever tab shows, and nothing else tells this page that a run began or ended.
        if (runMoved) _ = LoadWorkAsync(byItself: true);
    }

    /// <summary>
    /// The answer at work, as the iPad's <c>LiveWork</c>: the live line on top with its spinner, the steps under it (a failed
    /// one in red with why), and the words as they come.
    /// </summary>
    StackPanel LiveBlock(LiveAnswer answer, Func<string, Microsoft.UI.Xaml.Media.Brush> brush)
    {
        var block = ChatViews.LiveWork(answer, brush);
        if (answer.Text.Length > 0) block.Children.Add(Steady(answer.Text));
        return block;
    }

    /// <summary>How much of the answer being written shows (-1: none yet), its text, and the host that draws it now.</summary>
    int steadyShown = -1;
    string steadyText = "";
    Border? steadyHost;
    DispatcherTimer? steadyClock;

    /// <summary>
    /// The answer streaming in, as the iPad's <c>SteadyMarkdown</c>: Markdown, with what it's in the middle of closed so no symbol
    /// shows on the way (<see cref="Tafs.Core.Words.Markdown.Healed"/>), at an even pace rather than in the bursts it arrives in. The first words
    /// show at once; each new piece goes on from where the last stopped, catching up within a few frames (every 16 ms, at least two
    /// characters, else a sixth of what's left). With Windows' animations off, all of it at once.
    /// </summary>
    Border Steady(string text)
    {
        // Another answer (shorter than what showed): it starts again.
        if (text.Length < steadyShown) steadyShown = -1;
        steadyText = text;
        if (steadyShown < 0 || !new Windows.UI.ViewManagement.UISettings().AnimationsEnabled) steadyShown = text.Length;
        // A taf's answer still being written: its links ask, as every link in a taf's answer.
        steadyHost = new Border { Child = MarkdownView.Build(Tafs.Core.Words.Markdown.Healed(text[..steadyShown]), 16, SteadyBrush, Tafs.Core.Coach.LinkFrom.TafAnswer) };
        if (steadyShown < text.Length)
        {
            if (steadyClock is null)
            {
                steadyClock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
                steadyClock.Tick += (_, _) => SteadyStep();
            }
            steadyClock.Start();
        }
        return steadyHost;
    }

    void SteadyStep()
    {
        var left = steadyText.Length - steadyShown;
        if (left <= 0 || steadyHost is null)
        {
            steadyClock?.Stop();
            return;
        }
        steadyShown += Math.Max(2, (left + 5) / 6);
        steadyShown = Math.Min(steadyShown, steadyText.Length);
        steadyHost.Child = MarkdownView.Build(Tafs.Core.Words.Markdown.Healed(steadyText[..steadyShown]), 16, SteadyBrush, Tafs.Core.Coach.LinkFrom.TafAnswer);
    }

    Microsoft.UI.Xaml.Media.Brush SteadyBrush(string key) => ChatViews.ThemeBrush(ActualTheme, key);

    /// <summary>The answer ended, or another run began: the next one's first words show at once.</summary>
    void SteadyDone()
    {
        steadyClock?.Stop();
        (steadyShown, steadyText, steadyHost) = (-1, "", null);
    }

    /// <summary>Messages sent here that the thread doesn't have yet, shown after it.</summary>
    List<Tafs.Core.Coach.ChatMessage> sent = [];
    bool sending;
    /// <summary>Why the last message or Stop didn't go through, under the thread; "You stopped Refunds." once stopped.</summary>
    string? chatNote;
    bool chatNoteIsError;

    /// <summary>The failed run whose Try again was pressed: pressed once, it sends once, and the button goes for that run.</summary>
    string? failedRetried;

    /// <summary>
    /// Try again under a failed run's line (tafs cloud's <c>retry</c>), as Android's <c>retryFailed</c>: the person's words for
    /// that run go again as a new message, once; not tried, the words go back in the box, as any message's do.
    /// </summary>
    async void RetryFailed(Tafs.Core.Coach.FailedRetry again)
    {
        if (failedRetried == again.Run) return;
        failedRetried = again.Run;
        var from = Box;
        PinNext(again.Text);
        if (await SendTextAsync(again.Text) is null)
        {
            Unpin();
            from.GiveBack(again.Text);
        }
    }
    DispatcherTimer chatClock = null!;
    readonly ChatFollow chatFollow = new();

    /// <summary>
    /// The window came back: its open chat is read once (<see cref="ChatFollow.ReadsOnReturn"/>), and followed again from there. Where
    /// something is known to have <paramref name="changed"/> on another device, it's read however short ago the last read was.
    /// </summary>
    internal void CameBack(bool changed = false)
    {
        if (!ChatFollow.ReadsFor(tab) || !changed && !ChatFollow.ReadsOnReturn(chatReadAt, DateTimeOffset.UtcNow)) return;
        chatFollow.Reset();
        // Nobody pressed anything: a chat that says what it said stays as it stands, with what its person selected in it.
        _ = LoadChatAsync(byClock: true);
    }

    DateTimeOffset? chatReadAt;

    /// <summary>
    /// The composer under the thread, for a taf tafs cloud runs and someone signed in: "Message Refunds", Send, and Stop
    /// while a run of its works for someone who manages it. A message being sent turns Send off, as the iPad's one at a time.
    /// </summary>
    void ShowComposer()
    {
        var w = App.Words;
        var writable = opening is { CloudId: not null, Send: not null };
        Composer.Visibility = tab == TafTab.Chat && writable && !handlingOpen ? Visibility.Visible : Visibility.Collapsed;
        if (!writable) return;
        var name = opening!.Head.Name;
        var working = chat?.Working is not null || live is { Ended: false };
        // While it works, as the iPad's: "Write the next message" in the box, and Send says where it goes.
        Draft.PlaceholderText = working ? w.Get("chat.write_next") : w.Get("chat.message_taf", ("taf", name));
        AutomationProperties.SetName(Draft, Draft.PlaceholderText);
        ShowTray();
        // A trial's chat takes words only.
        AttachButton.Visibility = opening.InTrial is null ? Visibility.Visible : Visibility.Collapsed;
        ShowTalk();
    }

    void OnDraftChanged(object sender, TextChangedEventArgs e)
    {
        KeepWords();
        ShowSend();
    }

    /// <summary>What's written now waits for the internet: there's none, or something written before it still waits.</summary>
    bool Waits => opening is { CloudId: not null, Send: not null } && (!Internet.Here || Box.Waiting.Count > 0);

    /// <summary>The internet went or came back: the line, and what may be pressed.</summary>
    void ShowInternet()
    {
        if (opening is null || !boxShown) return;
        ChatViews.ShowNoInternet(NoInternet, NoInternetText, Box);
        ShowSend();
        ShowChat();
        ReadAgain();
    }

    /// <summary>
    /// The internet is back: when something here couldn't be read, all of it is read again, the tabs not on screen too, and nobody has
    /// to open the taf again. What somebody is typing on the page is never drawn over: it's read once they leave that box.
    /// </summary>
    internal void ReadAgain()
    {
        if (opening is not { } mine || !boxShown) return;
        if (Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(XamlRoot) is TextBox typing && typing != Draft && OnThisPage(typing))
        {
            typing.LostFocus -= OnTyped;
            typing.LostFocus += OnTyped;
            return;
        }
        if (!missed.Again(Internet.Here)) return;
        chatMissed = 0;
        foreach (var each in mine.InTrial is null ? Enum.GetValues<TafTab>() : [TafTab.Chat]) _ = ReadTabAsync(each);
    }

    /// <summary>Whether it's a box of this page, and not Coach's or a dialog's beside it.</summary>
    bool OnThisPage(DependencyObject? box)
    {
        while (box is not null && box != this) box = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(box);
        return box is not null;
    }

    void OnTyped(object sender, RoutedEventArgs e)
    {
        ((TextBox)sender).LostFocus -= OnTyped;
        ReadAgain();
    }

    /// <summary>What the page's reads missed, and the session's own read, which its Setup is kept under (<see cref="setups"/>).</summary>
    MissedReads missed = new();
    Func<string, Task<CloudRead>>? sessionRead;

    /// <summary>What waited here went: the taf's answer is read as after any message.</summary>
    async void OnWaitingWent(Tafs.Core.Coach.ChatBox box)
    {
        if (boxShown && box == Box) await LoadChatAsync();
    }

    /// <summary>Stop was pressed, and isn't answered yet.</summary>
    bool stopping;

    /// <summary>
    /// The box's round button (<see cref="ComposerSend"/>): Send says where the words go while the taf works; held while a file
    /// goes up, or a message is on its way with no run yet to take the next. Stop is for someone who manages the taf.
    /// </summary>
    void ShowSend()
    {
        if (opening is not { } mine) return;
        var w = App.Words;
        var working = chat?.Working is not null || live is { Ended: false };
        var waits = Waits;
        ComposerButton.Show(SendButton, StopButton,
            ComposerSend.Of(Draft.Text, (waits ? Box.Files.All.Count : ReadyFiles().Count) > 0, !waits && (FilesHoldSend || sending && SteerRun() is null), working, mine.Manages, stopping),
            waits ? w.Get("common.send") : FilesHoldSend ? w.Get("chat.send_once_files_up") : working && !sending ? w.Get("chat.send_while_works", ("taf", mine.Head.Name)) : w.Get("common.send"),
            w.Get("chat.stop"));
    }

    /// <summary>Enter sends; Shift+Enter is a new line.</summary>
    void OnDraftKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        // Enter sends; Shift+Enter is a new line (seen before the box takes the Enter).
        if (ChatViews.SendsOnEnter(e)) { e.Handled = true; OnSend(sender, e); }
    }

    /// <summary>
    /// Send, as the iPad's <c>sendChat</c>: checked first (nothing to send says nothing; too long says so), shown at once,
    /// then sent. Not taken, it stays in the thread as not sent, with why, Edit and Retry (<see cref="Unsent"/>).
    /// </summary>
    /// <summary>
    /// A message's menu, as the iPad's <c>askAgain</c>: Send again (its words only; files picked for the next message stay in
    /// the tray, so with files there its words wait in the box), Edit and send (its words in the box), and Copy.
    /// </summary>
    MenuFlyout AskAgain(string text)
    {
        var w = App.Words;
        var again = new MenuFlyoutItem { Text = w.Get("chat.send_again"), Icon = new SymbolIcon(Symbol.Refresh) };
        again.Click += (_, _) =>
        {
            Write(text);
            if (ReadyFiles().Count == 0 && !FilesHoldSend) OnSend(again, new RoutedEventArgs());
            else Draft.Focus(FocusState.Programmatic);
        };
        var edit = new MenuFlyoutItem { Text = w.Get("chat.edit_and_send"), Icon = new SymbolIcon(Symbol.Edit) };
        edit.Click += (_, _) =>
        {
            Write(text);
            Draft.SelectionStart = text.Length;
            Draft.Focus(FocusState.Programmatic);
        };
        var copy = new MenuFlyoutItem { Text = w.Get("common.copy"), Icon = new SymbolIcon(Symbol.Copy) };
        copy.Click += (_, _) =>
        {
            var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
            data.SetText(text);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
        };
        return new MenuFlyout { Items = { again, edit, copy } };
    }

    async void OnSend(object sender, RoutedEventArgs e)
    {
        // With no internet, or behind a message that waits for it, this one waits too, with its files, up or not.
        var waits = Waits;
        // Send waits while a file is going up or couldn't; a message may be words, files, or both.
        if (FilesHoldSend && !waits) return;
        var (text, why) = TafChatSend.Check(App.Words, Draft.Text, App.MessageLimit);
        if (text is null && Draft.Text.Trim().Length == 0 && (waits ? Box.Files.All.Count : ReadyFiles().Count) > 0) (text, why) = ("", null);
        if (text is null)
        {
            (chatNote, chatNoteIsError) = (why, why is not null);
            ShowChat();
            return;
        }
        if (waits)
        {
            Write("");
            Box.Wait(text, TafChatSend.NewMessageId());
            ShowBox();
            return;
        }
        // Out of the box at once, as it shows in the thread, and to the top; not tried at all, back in the box it left, before what's
        // been written there since, and nothing pinned.
        var from = Box;
        Write("");
        PinNext(text);
        // Edited and sent as it was, it's the message sent before, under its id.
        var files = ReadyFiles();
        var before = from.Before.Take(text, files);
        if (await SendTextAsync(text, before) is null)
        {
            from.Before.Keep(text, before, files);
            Unpin();
            from.GiveBack(text);
        }
    }

    /// <summary>
    /// A message to the taf: null when it wasn't tried (already sending, or nothing to send it to); true once sent; false
    /// when tafs cloud didn't take it, and the thread keeps it as not sent.
    /// </summary>
    /// <param name="messageId">The id it was sent under before (Retry); none for a new message, which gets its own.</param>
    async Task<bool?> SendTextAsync(string text, string? messageId = null)
    {
        // However it's sent (Send, Retry, Try again): never without a file that's above the box.
        if (FilesHoldSend)
        {
            (chatNote, chatNoteIsError) = (App.Words.Get("chat.send_once_files_up"), false);
            ShowChat();
            return null;
        }
        // One id for this message wherever it goes: the stream, the plain send in its place, a steer, and Retry.
        var mid = messageId ?? TafChatSend.NewMessageId();
        // Under the taf's open question, when it's the last thing the taf drew, words alone answer it: on the plain route, with
        // the question named, never as a steer or on the stream, whatever the thread says is at work. A trial's chat has none.
        var answers = text.Trim().Length > 0 && ReadyFiles().Count == 0 && opening is { InTrial: null } && chat is { } drawn
            ? Tafs.Core.Taf.TafQuestion.AnsweredBy(drawn, opening.RanOut?.Listed().Select(r => r.EndedAt),
                heldWaits: (opening.Held?.Invoke() ?? []).Count > 0) : null;
        // While it works, words alone go to the run at work, once (P34, the iPad's submitChat); files go on their own after.
        if (answers is null && text.Trim().Length > 0 && ReadyFiles().Count == 0 && SteerRun() is { } run) return await SteerAsync(run, text, mid);
        if (sending || opening is not { CloudId: { } id, Send: { } send } mine) return null;
        // The box it leaves: what the answer says is said there, whatever is on screen by then.
        var from = Box;
        var w = App.Words;
        var pending = TafChatSend.Pending(text, chat?.Messages ?? [], DateTimeOffset.UtcNow);
        sent.Add(pending);
        // The box is the Send button's to clear: Retry leaves what's being typed there alone, as the iPad's submitChat.
        (sending, chatNote) = (true, null);
        // The files ready in the tray go with it, out of the tray as it leaves; not taken, they're back.
        var files = ReadyFiles();
        var going = from.Files.Take(files);
        ShowChat();
        // A trial's message goes to its own chat, words only, never the live taf's.
        // A trial's chat is its own route, which takes no id.
        var refused = mine.InTrial is not null ? await TafChatSend.SendAsync(w, id, text, send, path: TafTrials.MessagesPath(id))
            : answers is not null ? await TafChatSend.SendAsync(w, id, text, send, files, messageId: mid, answers: answers)
            : mine.Stream is { } stream ? await StreamAsync(w, id, text, stream, send, mine, files, mid)
            : await TafChatSend.SendAsync(w, id, text, send, files, messageId: mid);
        // The internet went while it was on its way: it waits for it, under the id it went under, since it may have landed.
        var again = refused is { Status: 0 } && mine.InTrial is null && !await Internet.SureAsync();
        if (again) from.Now.WaitAgain(text, mid, going);
        else if (refused is not null) from.Files.PutBack(going);
        if (!again && refused is { Consent: false }) from.Now.Unsent.Add(UnsentMessage.After(text, refused, DateTimeOffset.UtcNow, mine.InTrial is null ? mid : null, files));
        if (opening != mine)
        {
            from.Tell();
            return refused is null ? true : refused.Consent ? null : false;
        }
        (sending, live) = (false, null);
        if (refused is { Consent: true })
        {
            // Refused for want of the AI-data consent: its screen says why, and the words go back in the box, with no Not sent
            // row, to send once it's allowed, as the iPad's.
            sent.Remove(pending);
            ShowChat();
            return null;
        }
        if (refused is not null)
        {
            sent.Remove(pending);
            ShowChat();
            from.Tell();
            return false;
        }
        from.Tell();
        await LoadChatAsync();
        return true;
    }

    /// <summary>Retry, as the iPad's <c>retryChat</c>: sent again once; not tried at all, it goes back in its place.</summary>
    async void RetryUnsent(UnsentMessage m)
    {
        if (sending) return;
        var from = Box;
        (from.Unsent, var at) = Unsent.Take(from.Unsent, m.Id);
        // Under the id it was sent under: if the first send reached tafs cloud after all, it's that message, not a second.
        if (await SendTextAsync(m.Text, m.IdWith(ReadyFiles())) is null) from.Now.Unsent = Unsent.PutBack(from.Now.Unsent, m, at);
        ShowChat();
        from.Tell();
    }

    /// <summary>
    /// The run a message written now goes to: the answer streaming here, else the thread's run at work. None for a trial's
    /// chat, or while the message that starts the run is still on its way (no run yet: it stays in the box).
    /// </summary>
    string? SteerRun() => opening is { InTrial: null, CloudId: not null, Send: not null } && (live?.Run ?? chat?.WorkingRun) is { Length: > 0 } run
        && (sending || chat?.WorkingRun is not null) ? run : null;

    /// <summary>
    /// Words to the run at work, as the iPad's <c>submitChat</c>: taken, or kept by tafs cloud (sent at once, or held until
    /// the taf is done), then the thread is read again, which shows where they are. More than tafs cloud holds: its words, and
    /// they stay in the box. Not reached: kept in the thread as not sent, with Retry; never sent again on its own.
    /// </summary>
    async Task<bool?> SteerAsync(string run, string text, string? messageId = null)
    {
        if (opening is not { CloudId: { } id, Send: { } send } mine) return null;
        var from = Box;
        var w = App.Words;
        chatNote = null;
        var steered = await TafSteer.SteerAsync(w, id, run, text, send, messageId);
        if (steered is Steered.Refused { Why.Consent: false } not) from.Now.Unsent.Add(UnsentMessage.After(text, not.Why, DateTimeOffset.UtcNow, messageId));
        if (opening != mine)
        {
            from.Tell();
            return steered switch { Steered.Full or Steered.Refused { Why.Consent: true } => null, Steered.Refused => false, _ => true };
        }
        switch (steered)
        {
            case Steered.Full full:
                (chatNote, chatNoteIsError) = (full.Why, true);
                ShowChat();
                return null;
            case Steered.Refused { Why.Consent: true }:
                ShowChat();
                return null;
            case Steered.Refused:
                ShowChat();
                from.Tell();
                return false;
            default:
                // Shown where the thread puts it once read: untaken under the run, or held for after.
                if (steered is Steered.Taken) steeredNow.Add(new SteerMessage(text, DateTimeOffset.UtcNow));
                ShowChat();
                await LoadChatAsync();
                return true;
        }
    }

    /// <summary>What this page wrote to the run that the thread doesn't show yet: shown at once, as the iPad's.</summary>
    readonly List<SteerMessage> steeredNow = [];

    /// <summary>
    /// What the thread says of messages written while it works (the iPad's steering rows): each the run hasn't read, on the
    /// right, with "Refunds reads this at its next step" (or "…when it carries on"); what waits until it's done, with "Waits
    /// until it's done, then goes as your next message"; what a stopped run never read, with tafs cloud's why.
    /// </summary>
    void AddSteering(Func<string, Microsoft.UI.Xaml.Media.Brush> brush)
    {
        var steering = chat?.Steering;
        // Shown at once until the thread has it: then the thread's own.
        // Gone too once the run has read it: the thread then holds it as the person's own message, written at or after it.
        steeredNow.RemoveAll(s => steering?.Untaken.Any(u => u.Text == s.Text) == true || chat?.WorkingRun is null && !sending
            || chat?.Messages.Any(m => m.From == Tafs.Core.Coach.ChatFrom.Owner && m.Text == s.Text && m.At >= s.At - TimeSpan.FromSeconds(5)) == true);
        foreach (var row in TafSteer.Rows(App.Words, opening?.Head.Name ?? "", steering, steeredNow))
            ChatPane.Children.Add(Own(ChatViews.UnreadBubble(row, brush), row.Text));
    }

    /// <summary>Edit, as the iPad's <c>editUnsentChat</c>: out of the thread, its words in the box to change.</summary>
    void EditUnsent(UnsentMessage m)
    {
        Box.Unsent = Unsent.Take(Box.Unsent, m.Id).Left;
        Write(m.Text);
        Box.Before.Keep(m.Text, m.MessageId, m.Files);
        Draft.Focus(FocusState.Programmatic);
        Draft.SelectionStart = Draft.Text.Length;
        ShowChat();
    }

    void DeleteUnsent(UnsentMessage m)
    {
        Box.Unsent = Unsent.Take(Box.Unsent, m.Id).Left;
        ShowChat();
    }

    /// <summary>The answer as it comes, drawn under the sent message until the thread has it; none when nothing streams.</summary>
    LiveAnswer? live;

    /// <summary>
    /// The message sent with its answer streamed (<c>/messages/stream</c>), as the iPad's send: each event drawn as it comes,
    /// then the thread read again. The stream not opening (not reached) sends it plainly, as the iPad's; a refusal is said,
    /// never sent again. A stream that breaks leaves the rest to the thread.
    /// </summary>
    async Task<Refusal?> StreamAsync(Tafs.Core.Words.WordBook w, string id, string text, TafStream stream,
        Func<string, byte[], Task<CloudRead>> send, TafOpening mine, IReadOnlyList<string>? files = null, string? messageId = null)
    {
        // Not reached, or no stream route: the plain send in its place, under the same id, so it's acted on once.
        var (opened, refused) = await TafChatStream.OpenAsync(w, id, text, files, messageId, (path, body) => stream(path, body, CancellationToken.None), send);
        if (opened is not { } open) return refused;
        using (open)
        {
            live = LiveAnswer.Start;
            ShowChat();
            try
            {
                using var reader = new StreamReader(await open.Content.ReadAsStreamAsync());
                await foreach (var e in ServerSentEvents.ReadAsync(reader))
                {
                    if (opening != mine) return null;
                    live = live.Apply(e);
                    // The run read a message written meanwhile: the thread has it.
                    if (e.Name == "taken") _ = LoadChatAsync();
                    if (tab == TafTab.Chat) ShowChat();
                    if (live.Ended) break;
                }
            }
            catch (Exception e) when (e is IOException or System.Net.Http.HttpRequestException) { }
        }
        // How it ended, in the words the run stopped with: KIFF's or the AI provider's, whole, as the apps show them.
        // tafs cloud sends words only with a stop code (kiff/agents' words for people), so their presence is the signal.
        if (live is { EndWords: { } why }) (chatNote, chatNoteIsError) = (why, true);
        return null;
    }

    /// <summary>The runs picked back up on this page, each once.</summary>
    readonly HashSet<string> resumed = [];

    /// <summary>Ends the stream picked back up when the page closes or opens another taf.</summary>
    CancellationTokenSource? resumeCancel;

    /// <summary>
    /// A run of the person's that tafs cloud says is at work, with nothing streaming it here (opened after it began, or after a
    /// relaunch), picked back up, as the iPad's <c>resumeChat</c>: its stream opened again from its first step
    /// (<see cref="TafChatStream.ResumePath"/>), drawn as the live answer under the person's last message, then the thread read
    /// again once it ends. Each run once; never a trial's chat, nor while a message of this page's is on its way. A refusal or a
    /// stream that doesn't open says nothing: the thread is read again as before.
    /// </summary>
    async Task ResumeAsync(string run, string session)
    {
        if (opening is not { InTrial: null, CloudId: { } id, ResumeStream: { } resume } mine || live is not null || sending
            || !resumed.Add(run)) return;
        resumeCancel?.Cancel();
        var cancel = resumeCancel = new CancellationTokenSource();
        (int Status, string Body, System.Net.Http.HttpResponseMessage? Open) answer;
        try { answer = await resume(TafChatStream.ResumePath(id, run), cancel.Token); }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or OperationCanceledException) { return; }
        if (answer.Open is not { } open) return;
        using (open)
        // Closing the page, or another taf opening on it, closes the stream: the read below ends at once.
        using (cancel.Token.Register(open.Dispose))
        {
            if (opening != mine || live is not null || sending) return;
            live = LiveAnswer.Start with { Run = run, Session = session };
            if (tab == TafTab.Chat) ShowChat();
            try
            {
                using var reader = new StreamReader(await open.Content.ReadAsStreamAsync());
                await foreach (var e in ServerSentEvents.ReadAsync(reader))
                {
                    if (opening != mine) return;
                    live = live.Apply(e);
                    if (e.Name == "taken") _ = LoadChatAsync();
                    if (tab == TafTab.Chat) ShowChat();
                    if (live.Ended) break;
                }
            }
            catch (Exception e) when (e is IOException or System.Net.Http.HttpRequestException or ObjectDisposedException or OperationCanceledException) { }
        }
        if (opening != mine || cancel.IsCancellationRequested) return;
        if (live is { EndWords: { } why }) (chatNote, chatNoteIsError) = (why, true);
        live = null;
        await LoadChatAsync();
    }

    /// <summary>Stop, as the iPad's <c>stopChat</c>: the run at work is cancelled; "You stopped Refunds.", or why not.</summary>
    async void OnStop(object sender, RoutedEventArgs e)
    {
        if (opening is not { CloudId: { } id, Send: { } send, Manages: true } mine || (live?.Session ?? chat?.Working) is not { } session) return;
        stopping = true;
        ShowSend();
        var why = await TafChatSend.StopAsync(App.Words, id, session, send);
        stopping = false;
        if (opening != mine) return;
        ShowSend();
        (chatNote, chatNoteIsError) = why is null ? (App.Words.Get("chat.you_stopped", ("taf", mine.Head.Name)), false) : (why, true);
        await LoadChatAsync();
    }

    /// <summary>
    /// The thread, as the iPad's <c>TafChatView.thread</c>: a time between parts an hour apart; the person's words on the right
    /// in a brand bubble, the files sent with them above, "Answered the card above" under an answer; the taf's full width, with
    /// "Worked for 12 s" above them, which opens its steps, where its result went above and what it did under, and a refused
    /// connection's lines; a run's start as a line. A message through a door has its stamp: over it, where it came from;
    /// under the taf's answer, how it went back. With nothing in it, what the chat is for; a read that didn't come, why, in red.
    /// </summary>
    /// <summary>
    /// A taf's answer's menu, as Coach's and the iPad's <c>reportable</c>: Report this answer, opening the report. It goes to
    /// tafs cloud against this taf (a trial's answers too), with the message's session, as the iPad's <c>reportAnswer</c>.
    /// </summary>
    MenuFlyout ReportMenu(Tafs.Core.Coach.ChatMessage m)
    {
        var w = App.Words;
        var item = new MenuFlyoutItem { Text = w.Get("report.menu"), Icon = new FontIcon { Glyph = "" } };
        item.Click += async (_, _) =>
        {
            if (opening?.CloudId is not { } taf || opening.Send is not { } send) return;
            await new ReportAnswerDialog(XamlRoot, (reason, note) =>
                Tafs.Core.Coach.AnswerReport.SendAsync(w, async (path, body) => await send(path, body), taf, m, reason, note)).ShowAsync();
        };
        return new MenuFlyout { Items = { item } };
    }

    void ShowChat()
    {
        var w = App.Words;
        // The latest message in view, as the iPad's thread opens at its end: once the thread is laid out, unless the person
        // had scrolled up to read.
        var atEnd = PageScroll.VerticalOffset >= PageScroll.ScrollableHeight - 24;
        ChatPane.Children.Clear();
        // What it's handling, opened from the line: the list in the thread's place, with no composer under it.
        if (handlingOpen)
        {
            ShowHandling();
            ShowComposer();
            return;
        }
        if (HandlingLine() is { } handlingLine) ChatPane.Children.Add(handlingLine);
        Microsoft.UI.Xaml.Media.Brush Brush(string key) => ChatViews.ThemeBrush(ActualTheme, key);
        IReadOnlyList<Tafs.Core.Coach.ThreadItem> items = chat is { } thread ? TafChat.Items(thread)
            : (opening?.SampleChat ?? []).Select(m => new Tafs.Core.Coach.ThreadItem(m, null)).ToList();
        // What the person sent that the thread doesn't have yet, after it, in the order sent.
        if (sent.Count > 0) items = [.. items, .. sent.Select(m => new Tafs.Core.Coach.ThreadItem(m, null))];
        // Before a trial's first message, what it is and what to try.
        if (items.Count == 0 && Box.Unsent.Count == 0 && opening?.InTrial is { } trial) AddTrialGuide(trial);
        // A chat that holds only result cards isn't empty.
        else if (items.Count == 0 && Box.Unsent.Count == 0 && (opening?.InTrial is not null || (chat?.Results.Count ?? 0) == 0))
        {
            var empty = CoachPanel.Words(TafChat.Empty(w, opening?.Head.Name), 14, "TafsDimText", HorizontalAlignment.Center);
            empty.Margin = new Thickness(0, 30, 0, 30);
            ChatPane.Children.Add(empty);
        }
        // The taf's cards among its messages by time, as the iPad's chat items: its cards for Coach, and a run's loop card
        // ("Still reading"); not in a trial's chat.
        var asks = new Queue<(DateTimeOffset At, Func<UIElement> View, bool Dated)>(opening?.InTrial is null
            ? (chat?.AskCoach ?? []).Select(a => (a.At, (Func<UIElement>)(() => AskCoachCardView(a)), false))
                .Concat((chat?.LoopCards ?? []).Select(l => (l.At, (Func<UIElement>)(() => LoopCardView(l)), false)))
                // The taf's own question for the person (ask_owner), where it was asked.
                .Concat((chat is { } asked ? Tafs.Core.Taf.TafQuestion.Of(asked) : []).Select(q => (q.FirstAt, (Func<UIElement>)(() => QuestionView(q)), false)))
                // What a run no person's chat started found: its result card, at the run's start, in place by its id. A
                // timetable's runs often fall on days with no message, so a card starts its day as a message does.
                .Concat((chat?.Results ?? []).Select(r => (r.At, (Func<UIElement>)(() => ResultCardView(r, Brush)), true)))
                // Its questions that ran out, where each ran out, for their week: in its own chat, never in Needs you (RanOutCard).
                .Concat((opening?.RanOut is { } ranOut ? ranOut.Listed() : []).Select(r => (r.EndedAt,
                    (Func<UIElement>)(() => RanOutCard.View(r, opening!.RanOut!.Problem(r.Id), opening.RanOut.Sending(r.Id))), true))).OrderBy(c => c.Item1)
            : []);
        // A header where a day starts, in the account's zone: Today, Yesterday, or the date; once a day.
        DateTime? shownDay = null;
        void StartsDay(DateTimeOffset at)
        {
            var day = TimeZoneInfo.ConvertTime(at, ChatViews.Zone).Date;
            if (day == shownDay) return;
            ChatPane.Children.Add(ChatViews.DayHeader(w, at, Brush));
            shownDay = day;
        }
        void Queued()
        {
            var card = asks.Dequeue();
            if (card.Dated) StartsDay(card.At);
            ChatPane.Children.Add(card.View());
        }
        shownMessages = [.. items.Select(i => i.Message).OfType<Tafs.Core.Coach.ChatMessage>()];
        for (var i = 0; i < items.Count; i++)
        {
            while (asks.Count > 0 && asks.Peek().At <= items[i].At) Queued();
            StartsDay(items[i].At);
            var m = items[i].Message!;
            // A call's turn: the person's in their bubble, the voice's full width under its own name, never the taf's; each
            // marked as said in a call, as plain text with no menu, report or pin (docs/voice.md, "A call's turns in the chat").
            if (TafChat.Said(w, m) is { } spokenLines)
            {
                var turn = new StackPanel { Spacing = 4 };
                var voice = m.From == Tafs.Core.Coach.ChatFrom.Voice;
                turn.Children.Add(ChatViews.SaidMark(spokenLines.By, spokenLines.Mark, voice, Brush));
                turn.Children.Add(voice ? ChatViews.VoiceWords(m.Text, Brush) : ChatViews.OwnerBubble(m.Text, Brush));
                turn.Children.Add(ChatViews.SentTime(w, m.At, own: !voice, Brush));
                if (!voice)
                {
                    turn.HorizontalAlignment = HorizontalAlignment.Right;
                    turn.Margin = new Thickness(48, 0, 0, 0);
                }
                ChatPane.Children.Add(turn);
                continue;
            }
            if (m is { From: Tafs.Core.Coach.ChatFrom.Owner, Kickoff: false })
            {
                var said = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(48, 0, 0, 0) };
                // Through a door, someone else's words: where they came from, over them.
                if (m.Door is { } door) said.Children.Add(ChatViews.DoorStamp(door, fromOwner: true, Brush));
                // Each opens again, full size, in Windows' own app for its kind.
                if (m.Files is { } files) said.Children.Add(ChatViews.MessageFiles(files, Brush, file => _ = OpenFileAsync(file), Photos()));
                if (m.Text.Length > 0) said.Children.Add(ChatViews.OwnerBubble(m.Text, Brush));
                // Written while a card waited: these words were its answer. Not a door's.
                if (m is { Answers: not null, Door: null }) said.Children.Add(ChatViews.AnsweredCardLine());
                // The person's own words, again, as the iPad's askAgain: Send again, Edit and send, Copy. Not someone else's (a door's).
                if (m.Door is null && m.Text.Length > 0 && opening?.Send is not null) said.ContextFlyout = AskAgain(m.Text);
                // When it was sent, small, under it.
                if (said.Children.Count > 0) said.Children.Add(ChatViews.SentTime(w, m.At, own: true, Brush));
                if (said.Children.Count > 0) ChatPane.Children.Add(Own(said, m.Text));
                continue;
            }
            var lines = new StackPanel { Spacing = 6 };
            // What it did before writing it, folded.
            if (m is { From: Tafs.Core.Coach.ChatFrom.Taf, Work: { } work })
                lines.Children.Add(ChatViews.WorkSummary(TafChat.WorkRows(w, work), work.Ms, Brush, folds, "work " + items[i].Id));
            // Where the run's result went: tafs cloud's line, above the taf's words; none on a run's start.
            if (m.RunLines.Above is { } delivered) lines.Children.Add(ChatViews.RunLine(delivered));
            if (m.Kickoff) lines.Children.Add(ChatViews.Kickoff(m));
            else
            {
                // The taf's words as Markdown, as the iPad's MarkdownText: no symbol shows as written.
                var text = MarkdownView.Build(m.Text, 16, Brush, m.PageTurn ? Tafs.Core.Coach.LinkFrom.TafPageTurn : Tafs.Core.Coach.LinkFrom.TafAnswer);
                // Its answers can be reported, as Coach's (the iPad's reportable, for a taf's chat and a trial's).
                if (Tafs.Core.Coach.AnswerReport.Can(m, kiff: opening?.Send is not null && opening.CloudId is not null)) text.ContextFlyout = ReportMenu(m);
                lines.Children.Add(text);
                // Its answer to a door's message: how it went back, under it.
                if (m.Door is { } door) lines.Children.Add(ChatViews.DoorStamp(door, fromOwner: false, Brush));
            }
            // What the run did, counted from the record: tafs cloud's line, under them.
            if (m.RunLines.Under is { } counted) lines.Children.Add(ChatViews.RunLine(counted));
            // A connection its work asked for that was refused: tafs cloud's lines, never folded.
            if (m.RefusedLines is { } refused) lines.Children.Add(ChatViews.RefusedLines(refused, Brush));
            // When it was sent, small, under it; a run's start keeps its own line.
            if (!m.Kickoff) lines.Children.Add(ChatViews.SentTime(w, m.At, own: false, Brush));
            ChatPane.Children.Add(lines);
        }
        while (asks.Count > 0) Queued();
        // Written while it works: what the run hasn't read, what waits for after, what a stopped run never read.
        AddSteering(Brush);
        // What was written with no internet: it goes by itself once it's back.
        foreach (var m in Box.Waiting)
            ChatPane.Children.Add(Own(ChatViews.WaitingBubble(w, m, Brush, Box.Going(m.Id), () => { if (Box.DontSend(m.Id)) ShowSend(); }), m.Text));
        ChatViews.ShowNoInternet(NoInternet, NoInternetText, Box);
        // What tafs cloud didn't take, after the thread, where it was written.
        foreach (var m in Box.Unsent)
            ChatPane.Children.Add(Own(ChatViews.UnsentBubble(w, m, Brush, sending, () => RetryUnsent(m), () => EditUnsent(m), () => DeleteUnsent(m),
                // Refused for a halt: Resume opens the Halt screen that resumes it, the account's or this taf's.
                Unsent.ResumesWith(m, inTafChat: true) switch
                {
                    HaltScreen.Account => () => ChatViews.ChooseResume(null, ""),
                    HaltScreen.Taf when opening?.CloudId is { } taf => () => ChatViews.ChooseResume(taf, opening.Head.Name),
                    _ => null,
                }), m.Text));
        if (chatError is { } why)
        {
            var error = CoachPanel.Words(why, 13, "TafsSoftText");
            error.Foreground = Brush("TafsNo");
            ChatPane.Children.Add(error);
        }
        // A run that ended without an answer: tafs cloud's words, last; Try again only when tafs cloud says it's safe, once. Not
        // while a run is followed live, nor twice when the live end already said the same words.
        if (chat?.Failed is { } failed && live is null && chatNote != failed.Words)
            ChatPane.Children.Add(ChatViews.FailedLine(App.Words, failed,
                Tafs.Core.Coach.FailedRetry.Of(failed, chat.Messages, failedRetried, sending || chat.Working is not null), Brush, RetryFailed));
        // A run that ended done with no answer while a call wasn't sent or its outcome isn't known: tafs cloud's words as they are,
        // last, in the soft colour. Not beside a failed line, while the taf is at work, a message sends, or a run is followed live.
        if (chat is not null && Tafs.Core.Coach.RunEnded.Shown(chat, sending || live is not null) is { } ended && chatNote != ended)
            ChatPane.Children.Add(ChatViews.EndedLine(ended, Brush));
        // A switch stopped a task that waited on the owner: tafs cloud's words, and Retry on its message when it's loaded.
        if (switchStopped is { } stopped)
        {
            var said = new StackPanel { Spacing = 6 };
            var words = CoachPanel.Words(stopped.Words, 13, "TafsSoftText");
            words.Foreground = Brush("TafsNo");
            said.Children.Add(words);
            if (chat is { } shown && TafSwitch.RetryText(shown.Messages, stopped.Runs) is { } again)
            {
                var retry = new Button { Content = App.Words.Get("chat.retry"), Style = (Style)Application.Current.Resources["TafsOutlineButton"] };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(retry, "chat.switch-stopped.retry");
                retry.Click += (_, _) => _ = RetryStoppedAsync(again);
                said.Children.Add(retry);
            }
            ChatPane.Children.Add(said);
        }
        if (live is { } answer && !answer.Ended) ChatPane.Children.Add(LiveBlock(answer, Brush));
        else SteadyDone();
        // tafs cloud's word on a question that ran out and was over already, after a press on it here.
        if (opening?.RanOut?.Note() is { } over) ChatPane.Children.Add(CoachPanel.Words(over, 13, "TafsSoftText"));
        if (chatNote is { } note)
        {
            var line = CoachPanel.Words(note, 13, "TafsSoftText");
            if (chatNoteIsError) line.Foreground = Brush("TafsNo");
            ChatPane.Children.Add(line);
        }
        // What was just sent at the top, the answer growing under it; else the latest message in view, as the iPad's thread
        // opens at its end, once laid out, unless the person had scrolled up to read.
        // After a call, at its newest whatever the scroll was (Tafs.Core.Taf.CallLanding). Taken on every draw, a pin's too,
        // so a call's end never waits for a later draw after the person has scrolled up.
        var land = landing.Take(atEnd);
        if (!PinSent() && land) DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
            () => PageScroll.ChangeView(null, PageScroll.ScrollableHeight, null, disableAnimation: true));
        ShowComposer();
    }

    /// <summary>Loop cards answered here, by id: they show as answered at once, until the thread's words for it come.</summary>
    readonly HashSet<string> loopTaken = [];

    /// <summary>The taf's questions a choice was sent for here, by their ref, until the thread says how they were answered.</summary>
    readonly HashSet<string> questionTaken = [];

    /// <summary>
    /// A run's result card: where it came from and when, its kind and title, then its body by kind. Every
    /// word may be a stranger's (an email's sender), so each is a plain <see cref="TextBlock"/>: nothing made clickable, no
    /// markup drawn, nothing it names loaded. A done run with neither a result nor an answer draws nothing.
    /// </summary>
    UIElement ResultCardView(RunResult result, Func<string, Microsoft.UI.Xaml.Media.Brush> brush)
    {
        var w = App.Words;
        if (TafResults.Lines(w, result, Tafs.Core.Coach.ChatTime.Time(result.At, ChatViews.Zone, w, ChatViews.TwentyFour)) is not { } lines)
            return new StackPanel();
        TextBlock Said(string text, double size, string style)
        {
            var t = Words(text, size, style);
            t.IsTextSelectionEnabled = true;
            return t;
        }
        var parts = new List<UIElement>();
        if (lines.Head is { } head)
        {
            var h = Words(head, 12, "TafsDimText");
            h.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            parts.Add(h);
        }
        if (lines.Title is { } title)
        {
            var t = Said(title, 15, "TafsInkText");
            t.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            parts.Add(t);
        }
        switch (lines.Body)
        {
            case ResultBody.Note note:
                parts.Add(Words(note.Words, 14, "TafsSoftText"));
                break;
            case ResultBody.Answer answer:
                parts.Add(Said(answer.Text, 14, "TafsInkText"));
                break;
            case ResultBody.Summary summary:
                if (summary.Text is { } text) parts.Add(Said(text, 14, "TafsInkText"));
                if (summary.Fields.Count > 0)
                {
                    var g = new Grid { ColumnSpacing = 16, RowSpacing = 6 };
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    for (var i = 0; i < summary.Fields.Count; i++)
                    {
                        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        var label = Words(summary.Fields[i].Label, 13, "TafsDimText");
                        Grid.SetRow(label, i);
                        g.Children.Add(label);
                        var value = Said(summary.Fields[i].Value, 14, "TafsInkText");
                        Grid.SetRow(value, i);
                        Grid.SetColumn(value, 1);
                        g.Children.Add(value);
                    }
                    parts.Add(g);
                }
                break;
            case ResultBody.List list:
            {
                var g = new Grid { ColumnSpacing = 12, RowSpacing = 6 };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                for (var i = 0; i < list.Items.Count; i++)
                {
                    g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var n = Words((i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), 13, "TafsDimText");
                    n.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                    Grid.SetRow(n, i);
                    g.Children.Add(n);
                    var item = Said(list.Items[i], 14, "TafsInkText");
                    Grid.SetRow(item, i);
                    Grid.SetColumn(item, 1);
                    g.Children.Add(item);
                }
                parts.Add(g);
                break;
            }
            // Its columns in full; a wide one scrolls sideways. Each cell on one line, a long one cut and whole in its tooltip.
            case ResultBody.Table table:
            {
                var g = new Grid { ColumnSpacing = 16, RowSpacing = 6 };
                for (var c = 0; c < table.Columns.Count; c++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                for (var r = 0; r <= table.Rows.Count; r++) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (var c = 0; c < table.Columns.Count; c++)
                {
                    var column = Words(table.Columns[c], 13, "TafsDimText");
                    column.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                    column.TextWrapping = TextWrapping.NoWrap;
                    Grid.SetColumn(column, c);
                    g.Children.Add(column);
                }
                for (var r = 0; r < table.Rows.Count; r++)
                    for (var c = 0; c < table.Rows[r].Count; c++)
                    {
                        var cell = Said(table.Rows[r][c], 14, "TafsInkText");
                        cell.TextWrapping = TextWrapping.NoWrap;
                        cell.TextTrimming = TextTrimming.CharacterEllipsis;
                        cell.MaxWidth = 320;
                        ToolTipService.SetToolTip(cell, new TextBlock { Text = table.Rows[r][c], TextWrapping = TextWrapping.Wrap });
                        Grid.SetRow(cell, r + 1);
                        Grid.SetColumn(cell, c);
                        g.Children.Add(cell);
                    }
                parts.Add(new ScrollViewer
                {
                    Content = g, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollMode = ScrollMode.Auto,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollMode = ScrollMode.Disabled,
                });
                break;
            }
            // Its file is in Files, for everyone on the account: Files opens on this taf, where it's opened, saved or shared.
            case ResultBody.FileOf file:
            {
                parts.Add(Words(file.Short, 14, "TafsSoftText"));
                var line = Said(file.Line, 13, "TafsInkText");
                line.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                parts.Add(line);
                if (opening is { Files: { } files, CloudId: not null })
                {
                    var open = new Button { Content = w.Get("files.title"), Style = Look("TafsOutlineButton") };
                    open.Click += (_, _) => files.Open();
                    parts.Add(open);
                }
                break;
            }
        }
        // ▶ reads it aloud in the app's language: the short line, then a list's items, never a table cell by cell nor a file.
        // "Want more?" comes once it has been read, when the taf wrote more.
        if (lines.ReadAloud is { } aloud && ReadAloud.Available)
        {
            var row = new WrapRow();
            var play = new Button { Content = new SymbolIcon(Symbol.Play), Style = Look("TafsOutlineButton") };
            ToolTipService.SetToolTip(play, aloud.Words);
            AutomationProperties.SetName(play, aloud.Words);
            row.Children.Add(play);
            Button? more = null;
            if (lines.More is { } rest)
            {
                more = new Button { Content = rest.Words, Style = Look("TafsOutlineButton"), Visibility = Visibility.Collapsed };
                more.Click += (_, _) => _ = ReadAloud.SayAsync([rest.Text], w.Language);
                row.Children.Add(more);
            }
            play.Click += (_, _) =>
            {
                if (more is not null) more.Visibility = Visibility.Visible;
                _ = ReadAloud.SayAsync(aloud.Lines, w.Language);
            };
            parts.Add(row);
        }
        var card = Panel([.. parts]);
        AutomationProperties.SetName(card, lines.Label);
        AutomationProperties.SetAutomationId(card, "chat." + lines.Id);
        var from = new TextBlock { Text = lines.From, FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = brush("TafsDim") };
        return new StackPanel { Spacing = 6, Children = { from, card } };
    }

    /// <summary>
    /// A run's loop card, as the iPad's <c>LoopCardView</c>: tafs cloud's words as sent, its title, its line, and its answers
    /// (the first primary, Read on; then Stop here). Once answered, or tapped here, it says how and offers nothing more.
    /// </summary>
    UIElement LoopCardView(Tafs.Core.Coach.LoopCard card)
    {
        var parts = new List<UIElement>();
        if (card.Title.Length > 0)
        {
            var title = Words(card.Title, 15, "TafsInkText");
            title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            parts.Add(title);
        }
        if (card.Text.Length > 0) parts.Add(Words(card.Text, 14, "TafsSoftText"));
        if (card.Answered is { } answered)
        {
            if (answered.Length > 0) parts.Add(Words(answered, 13, "TafsDimText"));
        }
        else
            foreach (var (option, i) in card.Options.Select((o, i) => (o, i)))
            {
                var b = new Button
                {
                    Content = option.Label, Style = Look(i == 0 ? "TafsPrimary" : "TafsOutlineButton"), HorizontalAlignment = HorizontalAlignment.Stretch,
                    IsEnabled = !loopTaken.Contains(card.Id) && opening?.Send is not null,
                };
                AutomationProperties.SetAutomationId(b, $"chat.loop.{i}");
                var value = option.Value;
                b.Click += (_, _) => _ = AnswerLoopAsync(card, value);
                parts.Add(b);
            }
        return Panel([.. parts]);
    }

    /// <summary>
    /// The owner's answer to a loop card, as Android's <c>answerTafCard</c> and the iPad's <c>answerLoopCard</c>: the option's
    /// value to the taf's own route with the card's chat; the run that waited on it goes on, and the thread is read again, so
    /// it's picked back up and followed to its end. A card that no longer waits (409) is read again; any other failure says
    /// why under the chat and the card can be answered again.
    /// </summary>
    async Task AnswerLoopAsync(Tafs.Core.Coach.LoopCard card, string value)
    {
        if (opening is not { CloudId: { } id, Send: { } send } mine || loopTaken.Contains(card.Id) || card.Answer(id, value) is not { } request) return;
        loopTaken.Add(card.Id);
        chatError = null;
        ShowChat();
        var answer = await send(request.Path, request.Body);
        if (opening != mine) return;
        if (answer.Answer is { } taken)
        {
            // The run goes on: it's followed again, even if it was followed before it paused on the card (the iPad's
            // resumedRuns.remove(run)); without its run named, any run at work is picked back up.
            if (taken.ValueKind == System.Text.Json.JsonValueKind.Object && taken.TryGetProperty("run", out var r) && r.ValueKind == System.Text.Json.JsonValueKind.String) resumed.Remove(r.GetString()!);
            else resumed.Clear();
            chatFollow.Reset();
        }
        else
        {
            loopTaken.Remove(card.Id);
            if (answer.Status != 409) chatError = App.Words.Get("common.didnt_go_through", ("what", card.Title.Length > 0 ? card.Title : card.Text),
                ("why", answer.Why ?? App.Words.Get("error.ours")));
        }
        await LoadChatAsync();
    }

    /// <summary>
    /// The taf's own question (<c>ask_owner</c>), as Android's <c>AskOwnerCard</c>: on the panel with an amber edge, its title, its
    /// words, and one outlined button per choice in the taf's own labels. With no choices it's the question alone: a message
    /// typed in this chat answers it. Answered, it says how and offers nothing more. It's words, never an approval.
    /// </summary>
    UIElement QuestionView(Tafs.Core.Coach.ShownCard q)
    {
        var parts = new List<UIElement>();
        if (q.Card.Title?.Trim() is { Length: > 0 } t)
        {
            var title = Words(t, 15, "TafsInkText");
            title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            parts.Add(title);
        }
        if (q.Card.Text?.Trim() is { Length: > 0 } text)
        {
            var words = Words(text, 14, "TafsInkText");
            words.IsTextSelectionEnabled = true;
            parts.Add(words);
        }
        if (Tafs.Core.Taf.TafQuestion.Answered(q) is { } answered)
        {
            if (answered.Length > 0) parts.Add(Words(answered, 13, "TafsDimText"));
        }
        else
            foreach (var (choice, i) in Tafs.Core.Taf.TafQuestion.Choices(q).Select((c, i) => (c, i)))
            {
                var b = new Button
                {
                    Content = choice.Label, Style = Look("TafsOutlineButton"), HorizontalAlignment = HorizontalAlignment.Stretch,
                    IsEnabled = !questionTaken.Contains(q.Ref) && opening?.Send is not null,
                };
                AutomationProperties.SetAutomationId(b, $"chat.question.{q.Card.Id}.{i}");
                var value = choice.Value;
                b.Click += (_, _) => _ = AnswerQuestionAsync(q, value);
                parts.Add(b);
            }
        // As Android's: the panel with the amber edge, since the run waits on the person.
        var panel = Panel([.. parts]);
        panel.BorderBrush = ChatViews.Themed("TafsAmberEdge");
        AutomationProperties.SetAutomationId(panel, "chat.question." + q.Card.Id);
        return panel;
    }

    /// <summary>
    /// A choice on the taf's question, as Android's <c>answerCard</c>: its value to the taf's own route with the question's own
    /// chat; the run that waited goes on, and the thread is read again, so it's followed to its end. A question that no longer
    /// waits (409) is read again; any other failure says why under the chat, and it can be answered again.
    /// </summary>
    async Task AnswerQuestionAsync(Tafs.Core.Coach.ShownCard q, string value)
    {
        if (opening is not { CloudId: { } id, Send: { } send } mine || questionTaken.Contains(q.Ref)
            || Tafs.Core.Taf.TafQuestion.Answer(id, q, value) is not { } request) return;
        questionTaken.Add(q.Ref);
        chatError = null;
        ShowChat();
        var answer = await send(request.Path, request.Body);
        if (opening != mine) return;
        if (answer.Answer is { } taken)
        {
            if (taken.ValueKind == System.Text.Json.JsonValueKind.Object && taken.TryGetProperty("run", out var r) && r.ValueKind == System.Text.Json.JsonValueKind.String) resumed.Remove(r.GetString()!);
            else resumed.Clear();
            chatFollow.Reset();
        }
        else
        {
            questionTaken.Remove(q.Ref);
            if (answer.Status != 409) chatError = App.Words.Get("common.didnt_go_through", ("what", q.Card.Text ?? ""),
                ("why", answer.Why ?? App.Words.Get("error.ours")));
        }
        await LoadChatAsync();
    }

    /// <summary>
    /// A taf's card for Coach, as the iPad's <c>AskCoachCardView</c>: its words, 15, on a panel; Ask Coach, outlined, only for
    /// whoever manages the taf and may use Coach, which opens Coach improving this taf with the words in its box, nothing sent.
    /// </summary>
    UIElement AskCoachCardView(Tafs.Core.Coach.AskCoachCard card)
    {
        var words = Words(card.Text, 15, "TafsInkText");
        words.IsTextSelectionEnabled = true;
        if (opening is not { Manages: true, AskCoachAbout: { } ask } || opening.MayUseCoach?.Invoke() != true) return Panel(words);
        var button = new Button { Content = App.Words.Get("coach.ask"), Style = Look("TafsOutlineButton"), HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetAutomationId(button, "chat.askCoach." + card.Id);
        button.Click += (_, _) => ask(card.Text);
        return Panel(words, button);
    }

    /// <summary>Its Setup, read as the page opens and on Try again, as the iPad's <c>.task(id: tafID)</c> on its page.</summary>
    async Task LoadSetupAsync()
    {
        if (opening is not { CloudId: { } id, Read: { } read }) return;
        var kept = setups.Get(sessionRead!, id, () => new SetupRead());
        setupRead = kept;
        if (tab == TafTab.Setup && kept.Page is not null) ShowSetup();
        // Drawn as soon as the quick read lands; the connections when planque's signed read does.
        await kept.LoadAsync(id, opening.ReadWithProof ?? ((path, _) => read(path)), opening.SetupProof,
            () => { if (tab == TafTab.Setup && opening?.CloudId == id) ShowSetup(); });
        if (tab == TafTab.Setup && opening?.CloudId == id) ShowSetup();
        // The row to its versions says which one is live, in the words of this read.
        if (tab == TafTab.Card && cardScreen == CardScreen.Main && opening?.CloudId == id) ShowCards();
    }

    /// <summary>
    /// The pages for the filter and selection, as the iPad's <c>activityKey(id, filter, selection)</c>. The selection is tafs
    /// cloud's own query for one app's week (<c>activity_query</c>), given from its sheet on Setup's ring; none is all apps.
    /// </summary>
    string selection = "";

    ActivityPages CloudPages() => cloudPages.TryGetValue($"{filter}:{selection}", out var p) ? p : cloudPages[$"{filter}:{selection}"] = new();

    /// <summary>
    /// One app's week, from its sheet (the iPad's <c>activitySelection = query; section = 1</c>): the Activity, read for tafs cloud's
    /// query, with All apps above it to go back to every app.
    /// </summary>
    void ShowAppWeek(string query)
    {
        // Never a selection the read wouldn't send: All apps then stands only over one app's week.
        if (!ActivityPages.Plain(query)) return;
        selection = query;
        tab = TafTab.Activity;
        ShowTab();
        _ = LoadActivityAsync();
    }

    /// <summary>All apps, while one app's week is shown (the iPad's <c>Words.Taf.Activity.allApps</c>): the selection cleared.</summary>
    Button AllAppsChip()
    {
        var all = new Button { Content = App.Words.Get("taf.activity.all_apps"), FontSize = 13, Style = Look("TafsChip") };
        AutomationProperties.SetAutomationId(all, "taf.activity.allApps");
        all.Click += (_, _) =>
        {
            selection = "";
            Show();
            _ = LoadActivityAsync();
        };
        return all;
    }

    /// <summary>
    /// The filter's newest page, or with <paramref name="more"/> its next, drawn as the read starts and once it's in, as the
    /// iPad's <c>loadActivityPage</c> for the filter chosen. A sample taf has none to read.
    /// </summary>
    async Task LoadActivityAsync(bool more = false)
    {
        if (opening is not { CloudId: { } id, Read: { } read }) return;
        var pages = CloudPages();
        var loading = pages.LoadAsync(id, filter, read, more, selection);
        Show();
        await loading;
        Show();
        // The page's Card-unit requests are drawn with the work, above the record.
        if (opening?.CloudId == id) ShowWork();
    }

    /// <summary>
    /// The tab shown, read again, as the iPad's <c>.refreshable</c>: Activity's newest page and the taf's work and runs
    /// (<c>loadActivityPage</c>, <c>loadRunPage</c>); the chat's thread; Setup and its screen shown; the Card's versions or usage.
    /// A held key repeats: a refresh while the last one still reads is ignored, so it stays one read of the tab per press.
    /// </summary>
    async void Refresh()
    {
        if (refreshing) return;
        refreshing = true;
        try
        {
            await ReadTabAsync(tab);
        }
        // An async void handler: a read that fails unexpectedly leaves the page as it was, never the dispatcher. Each load
        // already says why it couldn't read on the page itself.
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException or InvalidOperationException
            or System.Text.Json.JsonException) { }
        finally { refreshing = false; }
    }

    /// <summary>All that a tab reads, with the screen opened in it.</summary>
    Task ReadTabAsync(TafTab which) => which switch
    {
        TafTab.Activity => Task.WhenAll(LoadActivityAsync(), LoadWorkAsync(), LoadDoorsAsync(), LoadSectionsAsync()),
        TafTab.Chat => handlingOpen ? LoadHandlingAsync(null) : LoadChatAsync(),
        TafTab.Setup => Task.WhenAll(LoadSetupAsync(), ReadSetupScreenAsync(setupScreen)),
        TafTab.Card => cardScreen == CardScreen.Usage ? LoadCreditsAsync(more: false) : opening?.Manages == true ? LoadVersionsAsync() : Task.CompletedTask,
        _ => Task.CompletedTask,
    };

    /// <summary>A refresh is reading: another press waits for it (<see cref="Refresh"/>).</summary>
    bool refreshing;

    /// <summary>Try again: the next page when some are in, else the newest, as the iPad's.</summary>
    void OnActivityTryAgain(object sender, RoutedEventArgs e) => _ = LoadActivityAsync(more: CloudPages().Pages.Count > 0);

    /// <summary>The next page is read once its ring comes into view, once for each cursor, as the iPad's <c>.task(id: cursor)</c>.</summary>
    async void OnActivityLoadingSeen(FrameworkElement sender, EffectiveViewportChangedEventArgs e)
    {
        var inView = e.EffectiveViewport.Height > 0 && e.BringIntoViewDistanceY <= 0;
        if (!inView || opening is not { CloudId: { } id, Read: { } read }) return;
        var seen = CloudPages().SeenAsync(id, filter, read, selection);
        Show();
        await seen;
        Show();
    }

    /// <summary>
    /// The tabs, the chosen one filled, and its pane: each tab the taf has opens (<see cref="Built"/>), and one it hasn't is
    /// shown off, so the page keeps the iPad's tabs. The Card bar is above the Chat and the Activity, as the iPad's.
    /// </summary>
    void ShowTab()
    {
        var w = App.Words;
        Tabs.Children.Clear();
        Tabs.ColumnDefinitions.Clear();
        AutomationProperties.SetName(Tabs, TafScreen.TabsName(w));
        var tabs = TafScreen.Tabs(w);
        for (var i = 0; i < tabs.Count; i++)
        {
            var (each, title) = tabs[i];
            Tabs.ColumnDefinitions.Add(new ColumnDefinition());
            var b = new ChoiceButton { Content = title, Chosen = each == tab, Style = Look(each == tab ? "TafsSegmentChosen" : "TafsSegment") };
            if (Built(each))
                b.Click += (_, _) =>
                {
                    tab = each;
                    ShowTab();
                    if (ChatFollow.ReadsFor(each)) _ = LoadChatAsync();
                };
            else
            {
                b.IsEnabled = false;
                b.Opacity = 0.45;
            }
            Grid.SetColumn(b, i);
            Tabs.Children.Add(b);
        }
        ActivityPane.Visibility = tab == TafTab.Activity ? Visibility.Visible : Visibility.Collapsed;
        SetupPane.Visibility = tab == TafTab.Setup ? Visibility.Visible : Visibility.Collapsed;
        CardPane.Visibility = tab == TafTab.Card ? Visibility.Visible : Visibility.Collapsed;
        ChatPane.Visibility = tab == TafTab.Chat ? Visibility.Visible : Visibility.Collapsed;
        ShowComposer();
        // Over the Chat and the Activity, as the iPad's (section < 2).
        // The Card bar above the chat or the activity, or at a wide width the side column beside them; never a pushed screen's bar.
        if (tab is TafTab.Chat or TafTab.Activity) ShowSubBar(null);
        else ShowSide();
        if (tab == TafTab.Setup) ShowSetup();
        if (tab == TafTab.Card)
        {
            ShowCards();
            _ = ReadCardTabAsync();
            if (knob is null && opening?.CloudId is not null) _ = LoadKnobAsync();
            if (setupRead.Page is null) _ = LoadSetupAsync();
        }
        if (tab == TafTab.Chat) ShowChat();
    }

    /// <summary>
    /// Setup, as taf-setup.png: the job; Starts when and Results go to, shown and off until their screens are built; what
    /// it remembers, each note with Forget; and Pause.
    /// </summary>
    void ShowSetup()
    {
        if (opening?.Setup is not { } setup) return;
        var w = App.Words;
        SetupPane.Children.Clear();
        // Setup itself: the taf's head and tabs; a screen pushed from it sets its own bar.
        if (setupScreen == SetupScreen.Main && tab == TafTab.Setup) ShowSubBar(null);
        if (opening.CloudId is not null)
        {
            if (setupScreen == SetupScreen.StartsWhen) ShowStartsWhen();
            else if (setupScreen == SetupScreen.ResultsGoTo) ShowResultsGoTo();
            else if (setupScreen == SetupScreen.Door) ShowDoor();
            else if (setupScreen == SetupScreen.Memory) ShowMemory();
            else ShowCloudSetup(setup);
            return;
        }
        SetupPane.Children.Add(Panel(Eyebrow("setup.job"), Words(setup.Job, 15, "TafsInkText")));
        foreach (var (key, glyph) in new[] { ("setup.starts_when", ""), ("setup.results_go_to", "") })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            row.Children.Add(new FontIcon { Glyph = glyph, FontSize = 15, Style = Look("TafsAmberIcon") });
            row.Children.Add(new TextBlock { Text = w.Get(key), FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Style = Look("TafsAmberWords") });
            var link = Panel(row);
            link.Opacity = 0.45;
            SetupPane.Children.Add(link);
        }

        var memory = new StackPanel { Spacing = 12 };
        memory.Children.Add(Eyebrow("taf.memory.title"));
        if (notes.Count == 0) memory.Children.Add(Words(w.Get("taf.memory.empty"), 14, "TafsSoftText"));
        foreach (var note in notes)
        {
            var line = new Grid { ColumnSpacing = 10 };
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var said = new StackPanel { Spacing = 3 };
            said.Children.Add(Words(note.Content, 15, "TafsInkText"));
            said.Children.Add(Words(TafSetup.NoteLine(note, TimeZoneInfo.Local), 12, "TafsSoftText"));
            var forget = new Button { Content = w.Get("taf.memory.forget"), Style = Look("TafsQuietButton"), VerticalAlignment = VerticalAlignment.Top };
            AutomationProperties.SetName(forget, w.Get("taf.memory.forget_label", ("note", note.Content)));
            forget.Click += async (_, _) => await ForgetAsync(note);
            Grid.SetColumn(forget, 1);
            line.Children.Add(said);
            line.Children.Add(forget);
            memory.Children.Add(line);
        }
        memory.Children.Add(Words(w.Get("taf.memory.explains"), 12, "TafsSoftText"));
        SetupPane.Children.Add(Panel(memory));

        var pause = new Button { Content = w.Get(paused ? "taf.resume" : "taf.pause"), Style = Look("TafsOutlineButton"), HorizontalAlignment = HorizontalAlignment.Stretch };
        pause.Click += (_, _) =>
        {
            paused = !paused;
            ShowState();
            ShowSetup();
        };
        // Once its Card is revoked, nothing of it runs: nothing to pause.
        if (!revoked) SetupPane.Children.Add(pause);
    }

    /// <summary>
    /// A taf from tafs cloud's Setup, as the iPad's <c>TafDetailView.setup</c> in its order: the Card-unit exceptions, its job,
    /// its connected apps around it with its workflow, and what it remembers. What acts (Coach, signing, signing in again,
    /// See all, Remove) comes with its own change.
    /// </summary>
    void ShowCloudSetup(SetupOpening setup)
    {
        var page = setupRead.Page;
        foreach (var ask in page?.CardUnitExceptions ?? [])
        {
            // With Coach and Dismiss where this person may (the iPad's CardUnitExceptionPanel); one dismissed here is gone.
            if (opening?.CardUnit is { } panel)
            {
                if (panel(ask) is { } drawn) SetupPane.Children.Add(drawn);
                continue;
            }
            var title = Words(ask.Title, 16, "TafsInkText");
            title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            SetupPane.Children.Add(Panel(title, Words(ask.Words, 14, "TafsSoftText"), Words(ask.History, 12, "TafsDimText")));
        }
        // Its own Connect again, first after the asks: that same connection signed in again here.
        AddConnectAgain(page);
        // Its job, and Improve in Coach for whoever manages it, as the iPad's: Coach starts on improving this taf.
        var job = Panel(Eyebrow("setup.job"), Words(setup.Job, 15, "TafsInkText"));
        if (opening?.Manages == true && opening.Improve is { } improve)
        {
            var link = new HyperlinkButton { Content = App.Words.Get("setup.improve_in_coach"), Padding = new Thickness(0), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(link, "setup.improve");
            link.Click += (_, _) => improve();
            ((StackPanel)job.Child).Children.Add(link);
        }
        SetupPane.Children.Add(job);
        AddSetupLinks();

        // ConnectedToolsRing: why its connections couldn't be read, with Try again; a read going; else the ring and workflow.
        var tools = new StackPanel { Spacing = 10 };
        tools.Children.Add(Eyebrow("connect.connected_tools"));
        if (!setupRead.ConnectionsPending && (setupRead.Error ?? page?.ConnectionsError) is { } error)
        {
            tools.Children.Add(Words(error, 13, "TafsNoText"));
            var again = new Button { Content = App.Words.Get("common.try_again") };
            again.Click += (_, _) => _ = LoadSetupAsync();
            tools.Children.Add(again);
        }
        // Reading: the whole page, or its connections while planque's signed read is on its way.
        if ((page is null && setupRead.Error is null) || (setupRead.ConnectionsPending && page?.Connections.Count == 0))
            tools.Children.Add(new ProgressRing { IsActive = true, Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Left });
        if (page is not null)
        {
            tools.Children.Add(Ring(TafSetup.Nodes(page.Connections), setup.Job));
            tools.Children.Add(Workflow(page.Workflow));
        }
        SetupPane.Children.Add(Panel(tools));
        if (page?.Browsing is { } browsing) SetupPane.Children.Add(BrowsingPanel(browsing));

        // MemorySummaryPanel: how many notes and the latest, once read.
        var memory = new StackPanel { Spacing = 6 };
        memory.Children.Add(Eyebrow("taf.memory.title"));
        if (page?.Memory is { } m)
        {
            var count = Words(m.Title, 15, "TafsInkText");
            count.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            memory.Children.Add(count);
            if (m.Latest is { } latest)
            {
                var line = Words(latest, 14, "TafsSoftText");
                line.MaxLines = 2;
                line.TextTrimming = TextTrimming.CharacterEllipsis;
                memory.Children.Add(line);
            }
            // Every note, each with Forget, on its own screen, as the iPad's See all.
            var all = new HyperlinkButton { Content = App.Words.Get("taf.memory.see_all"), Padding = new Thickness(0) };
            AutomationProperties.SetAutomationId(all, "setup.memory.see-all");
            all.Click += (_, _) => OpenSetupScreen(SetupScreen.Memory);
            memory.Children.Add(all);
        }
        else memory.Children.Add(new ProgressRing { IsActive = true, Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Left });
        SetupPane.Children.Add(Panel(memory));

        // Remove for good, last on Setup, in red, as the iPad's: what goes with it first, then Windows Hello. A revoked taf too.
        if (opening?.Remove is { } remove) SetupPane.Children.Add(RemoveButton(remove));
    }

    /// <summary>
    /// The iPad's ring, 280 high: each app on a circle around the taf, joined to it by a dashed line, its name and its
    /// actions' words; a running one with a green arc and its words green. The taf in the middle shows its job.
    /// </summary>
    Canvas Ring(IReadOnlyList<SetupNode> nodes, string job)
    {
        var canvas = new Canvas { Height = 280 };
        canvas.SizeChanged += (_, e) => DrawRing(canvas, nodes, job, e.NewSize.Width);
        return canvas;
    }

    void DrawRing(Canvas canvas, IReadOnlyList<SetupNode> nodes, string job, double width)
    {
        canvas.Children.Clear();
        if (opening is null || width <= 0) return;
        var head = opening.Head;
        var (cx, cy) = (width / 2, 140.0);
        var radius = Math.Min(width, 280) / 2 - 36;
        var line = new Microsoft.UI.Xaml.Media.SolidColorBrush(ThemeColour("TafsLine"));
        var ok = new Microsoft.UI.Xaml.Media.SolidColorBrush(ThemeColour("TafsOk"));
        for (var i = 0; i < nodes.Count; i++)
        {
            var app = nodes[i].App;
            var angle = -Math.PI / 2 + i * 2 * Math.PI / Math.Max(nodes.Count, 1);
            var (x, y) = (cx + Math.Cos(angle) * radius, cy + Math.Sin(angle) * radius);
            canvas.Children.Add(new Microsoft.UI.Xaml.Shapes.Line
            {
                X1 = cx, Y1 = cy, X2 = x, Y2 = y, Stroke = line, StrokeThickness = 1,
                StrokeDashArray = new Microsoft.UI.Xaml.Media.DoubleCollection { 4, 4 },
            });
            if (app.Running)
            {
                // A tenth of the circle, from the app round, as the iPad's trimmed circle turned to its angle.
                var end = angle + 0.2 * Math.PI;
                var arc = new Microsoft.UI.Xaml.Media.PathFigure { StartPoint = new(x, y) };
                arc.Segments.Add(new Microsoft.UI.Xaml.Media.ArcSegment
                {
                    Point = new(cx + Math.Cos(end) * radius, cy + Math.Sin(end) * radius), Size = new(radius, radius),
                    SweepDirection = Microsoft.UI.Xaml.Media.SweepDirection.Clockwise,
                });
                var geometry = new Microsoft.UI.Xaml.Media.PathGeometry();
                geometry.Figures.Add(arc);
                canvas.Children.Add(new Microsoft.UI.Xaml.Shapes.Path
                {
                    Data = geometry, Stroke = ok, StrokeThickness = 3,
                    StrokeStartLineCap = Microsoft.UI.Xaml.Media.PenLineCap.Round, StrokeEndLineCap = Microsoft.UI.Xaml.Media.PenLineCap.Round,
                });
            }
            var name = new TextBlock { Text = App.Drawn(app.Name), TextReadingOrder = App.ReadingOrder(app.Name), FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, MaxLines = 2,
                TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Style = Look("TafsInkText") };
            var words = new TextBlock { Text = app.ActionWords, FontSize = 11, MaxLines = 2, TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center, Style = Look("TafsSoftText") };
            if (app.Running) words.Foreground = ok;
            var box = new StackPanel { Spacing = 4, Width = 78 };
            box.Children.Add(name);
            box.Children.Add(words);
            // It opens its sheet (the iPad's ConnectedAppSheet): what it may do, its workflow, its week and its connections.
            var node = new Button { Content = box, Padding = new Thickness(5), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(0),
                Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(ThemeColour("TafsPanel")) };
            AutomationProperties.SetName(node, $"{app.Name}, {app.ActionWords}");
            var opened = nodes[i];
            node.Click += (_, _) => _ = ShowAppSheetAsync(opened);
            node.Loaded += (_, _) =>
            {
                Canvas.SetLeft(node, x - node.ActualWidth / 2);
                Canvas.SetTop(node, y - node.ActualHeight / 2);
            };
            canvas.Children.Add(node);
        }
        var w = App.Words;
        var taf = new Button
        {
            Width = 54, Height = 54, Padding = new Thickness(0), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(0),
            Background = RecordLineView.Colour(head.Colour),
            Content = new TextBlock { Text = head.Initial, FontSize = 27, FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.White) },
        };
        AutomationProperties.SetName(taf, w.Get("taf.job_label", ("taf", head.Name)));
        taf.Click += async (_, _) => await new ContentDialog
        {
            XamlRoot = XamlRoot, Title = head.Name, Content = job, CloseButtonText = w.Get("common.done"), RequestedTheme = ActualTheme,
        }.ShowAsync();
        Canvas.SetLeft(taf, cx - 27);
        Canvas.SetTop(taf, cy - 27);
        canvas.Children.Add(taf);
    }

    /// <summary>
    /// The workflow, folded as the iPad's DisclosureGroup: its title and summary, then each step's number (green while it
    /// runs), label, words and app.
    /// </summary>
    Expander Workflow(SetupWorkflow workflow)
    {
        var header = new StackPanel { Spacing = 2 };
        header.Children.Add(Words(workflow.Title, 17, "TafsInkText")); // the DisclosureGroup label's default body size
        header.Children.Add(Words(workflow.Summary, 13, "TafsSoftText"));
        var steps = new StackPanel { Spacing = 8 };
        foreach (var step in workflow.Steps)
        {
            var row = new Grid { ColumnSpacing = 10 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var number = new TextBlock { Text = step.Number.ToString(System.Globalization.CultureInfo.CurrentCulture), FontSize = 15, Style = Look("TafsSoftText") };
            if (step.Running) number.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(ThemeColour("TafsOk"));
            row.Children.Add(number);
            var said = new StackPanel { Spacing = 4 };
            var label = Words(step.Label, 15, "TafsInkText");
            label.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            said.Children.Add(label);
            if (step.Words.Length > 0) said.Children.Add(Words(step.Words, 13, "TafsSoftText"));
            if (step.App is { } app) said.Children.Add(Words(app, 12, "TafsAmberText"));
            Grid.SetColumn(said, 1);
            row.Children.Add(said);
            steps.Children.Add(row);
        }
        return ChatViews.Fold(folds, "workflow", header, steps, HorizontalAlignment.Stretch);
    }

    /// <summary>Forget asks first, as the iPad's: it can't be undone. The sample's note goes from this page.</summary>
    async Task ForgetAsync(MemoryNote note)
    {
        var w = App.Words;
        var ask = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = w.Get("taf.memory.forget_title"),
            Content = w.Get("taf.memory.forget_body", ("note", note.Content)),
            PrimaryButtonText = w.Get("taf.memory.forget"),
            CloseButtonText = w.Get("common.cancel"),
            DefaultButton = ContentDialogButton.Close,
            RequestedTheme = ActualTheme,
        };
        if (await ask.ShowAsync() != ContentDialogResult.Primary) return;
        notes.Remove(note);
        ShowSetup();
    }

    /// <summary>
    /// Activity is always built; Setup when the taf has it; the Card with Cards, or a halt row; Chat, as the iPad's
    /// <c>canChat</c>, for a sample taf and for one tafs cloud runs.
    /// </summary>
    bool Built(TafTab each) => each switch
    {
        _ when opening?.InTrial is not null => each == TafTab.Chat,
        TafTab.Activity => true,
        TafTab.Chat => opening is { CloudId: not null, Read: not null } || opening?.SampleChat is not null,
        TafTab.Setup => opening?.Setup is not null,
        TafTab.Card => itsCards is { Count: > 0 } || opening?.Halt is not null,
        _ => false,
    };

    /// <summary>
    /// The Cards stacked, the front one in full and each behind it as a band; a band brings its Card to the front, then
    /// <paramref name="redraw"/> draws it again. As the iPad's <c>CardStack</c>, on the Card tab and in the side column.
    /// </summary>
    Grid CardStack(IReadOnlyList<TafCard> cards, Action redraw)
    {
        var w = App.Words;
        var shown = cards.FirstOrDefault(c => c.Id == front) ?? cards[0];
        var ordered = cards.Where(c => c.Id != shown.Id).Reverse().Append(shown).ToList();
        var stack = new Grid { Width = CardWidth, HorizontalAlignment = HorizontalAlignment.Center };
        for (var i = 0; i < ordered.Count; i++)
        {
            var card = ordered[i];
            var depth = ordered.Count - 1 - i;
            var face = new Button { Style = Look("TafsBox"), Margin = new Thickness(0, i * Edge, 0, 0), VerticalAlignment = VerticalAlignment.Top,
                Content = Face(card, depth) };
            AutomationProperties.SetName(face, depth == 0 ? card.Spoken(w, opening?.IssuedBy ?? "", revoked) : w.Get("taf.show_card", ("title", card.Title)));
            face.Click += (_, _) => { front = card.Id; redraw(); };
            // Each Card casts the iPad's shadow up onto the one behind (black at 16%, radius 4, 2 up), so the bands read apart.
            if (i > 0) stack.Children.Add(CastShadow(i * Edge));
            stack.Children.Add(face);
        }
        return stack;
    }

    /// <summary>The iPad's side column: 360 wide, shown only while the chat keeps 430 beside it (an iPhone's width).</summary>
    const double SideWidth = 360, ChatAtLeast = 430;

    /// <summary>How wide the page must be for the side column, where a taf's held calls are answered.</summary>
    public const double SideFitsAt = SideWidth + 32 + ChatAtLeast;

    /// <summary>Whether the side column showed when it was last drawn, so a resize redraws it only when that changes.</summary>
    bool? sideShown;

    /// <summary>
    /// At a wide width, beside the chat or the activity, as the iPad's <c>sideColumn</c> (TafDetailView): the CARD heading, the
    /// Cards stacked, and All of the Card, which opens the Card tab; the Card bar above then goes. Narrower, the Card bar stays
    /// and there's no side column. Never in a trial, which has its own bar.
    /// </summary>
    void ShowSide(bool redraw = true)
    {
        var bar = tab is TafTab.Chat or TafTab.Activity && opening?.Card is not null;
        // Its held calls, as the window holds them now.
        var held = opening?.Held?.Invoke() ?? [];
        var wide = tab is TafTab.Chat or TafTab.Activity && opening is { InTrial: null } && (itsCards is { Count: > 0 } || held.Count > 0)
            && TabBody.ActualWidth - SideWidth - 32 >= ChatAtLeast;
        CardBar.Visibility = bar && !wide ? Visibility.Visible : Visibility.Collapsed;
        SideScroll.Visibility = wide ? Visibility.Visible : Visibility.Collapsed;
        if (!redraw && sideShown == wide) return;
        sideShown = wide;
        SidePane.Children.Clear();
        if (!wide) return;
        var w = App.Words;
        // Its held calls first, under NEEDS YOU, each on the card Needs you draws, with its answers, as the iPad's.
        if (held.Count > 0)
        {
            var eyebrow = new TextBlock { Text = Tafs.Core.Home.Sidebar.Eyebrow(w, "needs_you.title"), Style = Look("TafsEyebrow") };
            eyebrow.Foreground = ChatViews.Themed("TafsAmber");
            SidePane.Children.Add(eyebrow);
            var now = DateTimeOffset.UtcNow;
            sideHeld.Show(w, held, now);
            var calls = sideCalls ??= new ItemsControl
            {
                ItemTemplate = (DataTemplate)Application.Current.Resources["HeldCallCard"],
                ItemsSource = sideHeld,
                ItemsPanel = (ItemsPanelTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(
                    "<ItemsPanelTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><StackPanel Spacing='12' /></ItemsPanelTemplate>"),
            };
            AutomationProperties.SetAutomationId(calls, "side.held");
            SidePane.Children.Add(calls);
        }
        if (itsCards is not { Count: > 0 } cards) return;
        SidePane.Children.Add(new TextBlock
        {
            Text = w.Count("card.heading", cards.Count).ToUpper(Tafs.Core.Words.Locale.Culture(w.Language)),
            Style = Look("TafsEyebrow"),
        });
        SidePane.Children.Add(CardStack(cards, () => ShowSide()));
        var all = new Button { Content = w.Count("card.all_of", cards.Count), Style = Look("TafsOutlineButton"), HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetAutomationId(all, "side.allOfTheCard");
        all.Click += (_, _) => OnCardBar(all, new RoutedEventArgs());
        SidePane.Children.Add(all);
    }

    /// <summary>Its held calls changed (answered, new, or out of time): the side column drawn again.</summary>
    internal void ShowHeldBeside() => ShowSide();

    // The held calls' cards beside the chat, the same ones from read to read: an open Details stays open there too.
    readonly HeldCallViews sideHeld = [];
    ItemsControl? sideCalls;

    void OnCardBar(object sender, RoutedEventArgs e)
    {
        if (!Built(TafTab.Card)) return;
        tab = TafTab.Card;
        ShowTab();
    }

    /// <summary>The head's chip: Working in green, Waiting amber, Paused soft, Stopped red once its Card is revoked.</summary>
    void ShowState()
    {
        var waiting = opening?.Head.Waiting == true;
        // A trial says it isn't live in its bar, never the live taf's state.
        if (opening?.InTrial is not null)
        {
            WorkingChip.Visibility = WaitingChip.Visibility = PausedChip.Visibility = StoppedChip.Visibility = Visibility.Collapsed;
            return;
        }
        // A flagged work line (an app it uses signed out) is its status: no Working or Ready chip of its own, said in its runs.
        var flagged = opening?.Head.Attention is not null;
        WorkingChip.Visibility = !paused && !revoked && !waiting && !flagged ? Visibility.Visible : Visibility.Collapsed;
        WaitingChip.Visibility = !paused && !revoked && waiting ? Visibility.Visible : Visibility.Collapsed;
        PausedChip.Visibility = paused && !revoked ? Visibility.Visible : Visibility.Collapsed;
        StoppedChip.Visibility = revoked ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// A Card behind the front one shows this much of its top edge, as in a wallet: 2 more than the iPad's 26, so its
    /// 12 mono name isn't cut at its foot in Segoe's line height.
    /// </summary>
    const double Edge = 28;

    /// <summary>
    /// The Card tab, as taf-card.png: its Cards stacked as in a wallet, the one in front whole and each behind a band of
    /// its top edge, a shade darker the further back (the furthest on top). A tap brings one to the front. Under them, every
    /// rule of the front Card with its limits, then Revoke.
    /// </summary>
    void ShowCards()
    {
        // Its versions or its usage, each on a screen of its own with Back.
        if (ShowCardScreen()) return;
        if (tab == TafTab.Card) ShowSubBar(null);
        if (DrawnCardTab is { } drawn)
        {
            CardPane.Children.Clear();
            AddCardTab(drawn);
            var inForce = (itsCards ?? []).Where(card => card.Active).ToList();
            foreach (var card in inForce) AddCardNotes(card, inForce.Count > 1);
            EndCards(revokes: itsCards is { Count: > 0 });
            return;
        }
        if (opening is null || itsCards is not { Count: > 0 } cards)
        {
            // A tafs cloud taf's Cards aren't drawn here yet: its halt row still is, for whoever manages it, and its rows.
            CardPane.Children.Clear();
            AddCardUnread();
            EndCards(revokes: false);
            return;
        }
        var w = App.Words;
        CardPane.Children.Clear();
        AddCardUnread();
        var shown = cards.FirstOrDefault(c => c.Id == front) ?? cards[0];
        // Whose clock its times are in, then what to do when its schedule runs on another, as the iPad's card(_:).
        if (opening.TimeZoneWords is { } zone) CardPane.Children.Add(Words(zone, 13, "TafsSoftText"));
        if (opening.ScheduleTimeZoneWords is { } other) CardPane.Children.Add(Words(other, 13, "TafsAmberWords"));
        CardPane.Children.Add(CardStack(cards, ShowCards));

        // The front Card in KIFF's own words, as it was signed, one block for each Card it shows; without them, its rules in the app's.
        var lines = new StackPanel { Spacing = 12 };
        foreach (var block in shown.Signed ?? [])
        {
            var one = new StackPanel { Spacing = 4 };
            foreach (var said in block) one.Children.Add(Words(said, 14, "TafsInkText"));
            lines.Children.Add(one);
        }
        foreach (var rule in shown.Signed is null ? shown.Rules : [])
        {
            var line = new Grid { ColumnSpacing = 16 };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            var name = new StackPanel { Spacing = 2 };
            name.Children.Add(new TextBlock { Text = rule.Label, FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Style = Look("TafsInkText") });
            name.Children.Add(Words(rule.OutsideWords(w), 12, "TafsDimText"));
            var limits = Words(rule.Summary(w), 13, rule.Never ? "TafsNoText" : "TafsInkText");
            limits.FontFamily = Monospace.Face;
            limits.TextAlignment = TextAlignment.Right;
            Grid.SetColumn(limits, 1);
            line.Children.Add(name);
            line.Children.Add(limits);
            lines.Children.Add(line);
        }
        if (lines.Children.Count > 0) CardPane.Children.Add(Panel(lines));
        AddCardNotes(shown, named: false);
        EndCards(revokes: true);
    }

    /// <summary>What a Card says beside its rules: its totals for each item, how its tools are counted, a refusal still counted, a total with no currency.</summary>
    /// <param name="named">Whether its row says which Card it is: where several stand under one another.</param>
    void AddCardNotes(TafCard shown, bool named)
    {
        var w = App.Words;
        // Its totals for each item apart ("1 call in any 7 days for each invoice id"), as tafs cloud says them.
        foreach (var each in shown.EachItem ?? []) CardPane.Children.Add(Words(each, 14, "TafsInkText"));
        // How KIFF counts each of its tools, as the owner approved it: its own screen, as the iPad's CountedView.
        if (shown.Counted is { Count: > 0 })
        {
            var counted = CardRow(w.Get("card.how_counted"), named ? shown.Title : null, "\uE8FD", "card-counted", CardScreen.Counted);
            // The one it's under, of several: its screen draws the Card in front.
            counted.Click += (_, _) => { front = shown.Id; if (cardScreen == CardScreen.Counted) ShowCards(); };
            CardPane.Children.Add(counted);
        }
        // A vendor's refusal still counts against its totals, in KIFF's words: a live, active Card only (TafCard.PendingLines).
        foreach (var pending in shown.PendingLines) CardPane.Children.Add(Words(pending, 13, "TafsSoftText"));
        // Its total has no currency because a tool it grants isn't connected any more: KIFF's words, and for whoever manages
        // the taf and may use Coach, Reconnect it in Coach (a new conversation on this taf, as Improve in Coach).
        if (shown.UnitWords is { } unitWords)
        {
            var unit = new StackPanel { Spacing = 4 };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(unit, "card-unit-words");
            unit.Children.Add(Words(unitWords, 13, "TafsSoftText"));
            if (opening is { Manages: true, Improve: { } improve })
            {
                var reconnect = new HyperlinkButton { Content = w.Get("connect.reconnect_in_coach"), Padding = new Thickness(0), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(reconnect, "card-reconnect");
                reconnect.Click += (_, _) => improve();
                unit.Children.Add(reconnect);
            }
            CardPane.Children.Add(unit);
        }
    }

    /// <summary>What ends the tab however its Cards are drawn: Halt, its versions and usage, then Revoke where it has Cards.</summary>
    void EndCards(bool revokes)
    {
        var w = App.Words;
        // A revoked taf can't be halted. Remove for good is on Setup, as the iPad's.
        if (revoked && revokes) return;
        // Halting is a job of its own too, for whoever manages the taf: its row opens its screen (the iPad's HaltRow).
        if (opening?.Halt is { } halt && !revoked) CardPane.Children.Add(HaltRow(halt));
        // "Changes to how it runs" and Usage, as the iPad's, for whoever manages it.
        AddCardRows();
        if (!revokes) return;
        // Revoke, for whoever manages it: on a live taf, KIFF revokes its Cards; a view-only session says where it's done.
        if (opening?.CloudId is not null && opening.Revoke is null)
        {
            if (opening.RevokeNeedsApprover) CardPane.Children.Add(Words(w.Get("taf.revoke_needs_approver"), 13, "TafsSoftText"));
            return;
        }
        if (revokeWhy is { } why) CardPane.Children.Add(Words(why, 13, "TafsNoText"));
        var revoke = new Button { Content = w.Get("taf.revoke"), Style = Look("TafsOutlineNo"), HorizontalAlignment = HorizontalAlignment.Stretch };
        revoke.Click += async (_, _) => await RevokeAsync();
        CardPane.Children.Add(revoke);
    }

    /// <summary>
    /// The row that opens the taf's halt, with where it stands (the iPad's <c>HaltRow</c>, framed): the hand in red, "Halt",
    /// "Stop it until you resume" or its state in red, and the caret. The whole row opens it.
    /// </summary>
    /// <summary>Done, for the window: the taf is gone, so Home is read again and the Overview opens.</summary>
    public static event Action? Removed;

    /// <summary>
    /// "Remove Rae", outlined in red, as the iPad's: its confirmation names what goes ("Remove Rae for good?", what always
    /// goes, then tafs cloud's words for its apps), Remove asks Windows Hello, and what came of it is said in its own
    /// dialog. Off while it goes.
    /// </summary>
    Button RemoveButton(TafRemove remove)
    {
        var w = App.Words;
        var name = opening!.Head.Name;
        var button = new Button
        {
            Content = w.Get("setup.remove_for_good"), Style = Look("TafsOutlineNo"), HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(button, "taf.remove");
        // Narrator names the taf it removes: "Remove Refunds".
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, w.Get("taf.remove_named", ("taf", name)));
        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            try
            {
                var goes = await remove.Goes();
                var ask = new ContentDialog
                {
                    XamlRoot = XamlRoot, Title = w.Get("taf.remove_title", ("taf", name)),
                    Content = new TextBlock { Text = TafRemoval.ConfirmText(w, goes), TextWrapping = TextWrapping.Wrap },
                    PrimaryButtonText = w.Get("taf.remove.button"), CloseButtonText = w.Get("common.cancel"), DefaultButton = ContentDialogButton.Close,
                };
                ApprovalGate.Notice(ask);
                if (await ask.ShowAsync() != ContentDialogResult.Primary) return;
                var result = await remove.Run();
                if (result.Words is { } said)
                    await new ContentDialog { XamlRoot = XamlRoot, Content = said, CloseButtonText = w.Get("common.ok") }.ShowAsync();
                if (result.Done) Removed?.Invoke();
            }
            catch (System.Runtime.InteropServices.COMException) { }
            finally { button.IsEnabled = true; }
        };
        return button;
    }

    Button HaltRow(TafHalt halt)
    {
        var w = App.Words;
        // Its state only once it's read: until then, and where it can't be, the row says what it opens and nothing more.
        var line = Words("", 13, "TafsDimText");
        line.Visibility = Visibility.Collapsed;
        var title = new TextBlock { Text = w.Get("taf.halt.title"), FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Style = Look("TafsInkText") };
        var words = new StackPanel { Spacing = 2, Children = { title, line } };
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var hand = new FontIcon { Glyph = ((char)0xE7E8).ToString(), FontSize = 16 };
        hand.Foreground = ChatViews.Themed("TafsNo");
        var caret = new FontIcon { Glyph = ((char)0xE76C).ToString(), FontSize = 12, MirroredWhenRightToLeft = true };
        Grid.SetColumn(words, 1);
        Grid.SetColumn(caret, 2);
        row.Children.Add(hand);
        row.Children.Add(words);
        row.Children.Add(caret);
        var button = new Button { Style = Look("TafsBox"), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(16), Content = row };
        AutomationProperties.SetName(button, title.Text);
        button.Click += (_, _) => halt.Open();
        _ = ShowHaltAsync();
        return button;

        async Task ShowHaltAsync()
        {
            if (await halt.Read() is not { } h) return;
            line.Visibility = Visibility.Visible;
            line.Text = Tafs.Core.Taf.Halt.RowLine(w, h);
            if (h.State != Tafs.Core.Taf.HaltState.Running)
            {
                line.Style = Look("TafsNoText");
                if (haltAnyTime is { } said) said.Visibility = Visibility.Collapsed;
            }
            AutomationProperties.SetName(button, $"{title.Text}. {line.Text}");
        }
    }

    /// <summary>
    /// The shadow a Card casts up onto the Card behind it, as the iPad's (black at 16%, radius 4, offset 2 up): a soft
    /// 6-high band over its top edge, inside its rounded corners. A gradient, so it shows in the screenshots too.
    /// </summary>
    static Microsoft.UI.Xaml.Shapes.Rectangle CastShadow(double top) => new()
    {
        Height = 6, Margin = new Thickness(10, top - 6, 10, 0), VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
        Fill = new Microsoft.UI.Xaml.Media.LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0.5, 0), EndPoint = new Windows.Foundation.Point(0.5, 1),
            GradientStops =
            {
                new Microsoft.UI.Xaml.Media.GradientStop { Color = Microsoft.UI.ColorHelper.FromArgb(0, 0, 0, 0), Offset = 0 },
                new Microsoft.UI.Xaml.Media.GradientStop { Color = Microsoft.UI.ColorHelper.FromArgb(0x29, 0, 0, 0), Offset = 1 },
            },
        },
    };

    /// <summary>A payment card's proportions, 85.6 by 54 mm, at most 300 wide, as the iPad's.</summary>
    const double CardWidth = 300;

    /// <summary>
    /// A Card's face: its name and environment pill, its figure and the words under it, its facts, who issued it and until
    /// when, in white on the taf's colour (a Card scoped to a test environment in grey), with the iPad's ring at its corner.
    /// </summary>
    Border Face(TafCard card, int depth) =>
        CardFace(card, depth, opening?.IssuedBy ?? "", opening?.Head.Colour ?? 0, revoked, ThemeColour("TafsDim"));

    /// <summary>The face itself, for any Card: who issued it, its taf's colour, whether it's revoked, and the theme's dim for a test Card. The onboarding cards draw it too.</summary>
    internal static Border CardFace(TafCard card, int depth, string issuedBy, int colour, bool revoked, Windows.UI.Color dim)
    {
        var w = App.Words;
        var white = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.White);
        TextBlock Text(string text, double size, double opacity = 1, bool mono = false, bool bold = false)
        {
            var t = new TextBlock { Text = text, FontSize = size, Opacity = opacity, Foreground = white, TextTrimming = TextTrimming.CharacterEllipsis,
                FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal };
            if (mono) t.FontFamily = Monospace.Face;
            return t;
        }
        var inside = new Grid { Padding = new Thickness(16), RowSpacing = 6 };
        foreach (var height in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            inside.RowDefinitions.Add(new RowDefinition { Height = height });

        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.Children.Add(Text(card.Title, 12, mono: true, bold: true));
        if (card.EnvironmentLabel is { } env)
        {
            var pill = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 2, 6, 2),
                Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
                Child = Text(env, 10, mono: true, bold: true) };
            Grid.SetColumn(pill, 1);
            top.Children.Add(pill);
        }
        inside.Children.Add(top);

        var middle = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Bottom };
        if (card.Hero(w) is { } hero)
        {
            var figure = Text(hero.Figure, 34, bold: true);
            figure.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
            middle.Children.Add(figure);
            var words = Text(hero.Words, 12, 0.9);
            words.FontWeight = Microsoft.UI.Text.FontWeights.Medium;
            middle.Children.Add(words);
        }
        Grid.SetRow(middle, 1);
        inside.Children.Add(middle);

        var facts = new StackPanel { Spacing = 2 };
        // A long fact shrinks to fit, to 80% at most as the iPad's minimumScaleFactor(0.8), and past that ends in "…".
        foreach (var fact in card.Facts(w))
        {
            var line = Text(fact, 11, 0.92, mono: true);
            line.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            var room = CardWidth - 32;
            if (line.DesiredSize.Width > room) line.FontSize = Math.Max(11 * 0.8, Math.Floor(11 * room / line.DesiredSize.Width * 10) / 10);
            facts.Children.Add(line);
        }
        if (card.Rules.Count == 0) facts.Children.Add(Text(w.Get("card.no_actions_short"), 12, mono: true));
        Grid.SetRow(facts, 2);
        inside.Children.Add(facts);

        var bottom = new Grid();
        bottom.ColumnDefinitions.Add(new ColumnDefinition());
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var issued = new StackPanel { Spacing = 1 };
        issued.Children.Add(Text(w.Get("card.issued_by"), 10, 0.75));
        issued.Children.Add(Text(issuedBy, 12, bold: true));
        var ends = new StackPanel { Spacing = 1, HorizontalAlignment = HorizontalAlignment.Right };
        // A Card with no end says so, never a far-off date.
        var endWord = revoked ? "card.revoked" : !card.Active ? "card.ended" : card.Expires is null ? "card.ends" : "card.until";
        ends.Children.Add(Text(w.Get(endWord), 10, 0.75));
        ends.Children.Add(Text(card.Expires?.ToString("d MMM yyyy", Tafs.Core.Words.Locale.Culture(w.Language))
            ?? w.Get("card.no_end_date"), 12, bold: true));
        foreach (var t in ends.Children.OfType<TextBlock>()) t.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(ends, 1);
        bottom.Children.Add(issued);
        bottom.Children.Add(ends);
        Grid.SetRow(bottom, 3);
        inside.Children.Add(bottom);

        var layers = new Grid();
        layers.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 130, Height = 130, Margin = new Thickness(0, -45, -35, 0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Stroke = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)) });
        layers.Children.Add(inside);
        // Each Card behind a shade darker, so Cards of the same colour read apart.
        var shade = depth <= 0 ? 0 : Math.Min(0.12 + 0.08 * (depth - 1), 0.32);
        if (shade > 0) layers.Children.Add(new Border { Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb((byte)(shade * 255), 0, 0, 0)) });

        // A Card scoped to another environment in the theme's dim, as the iPad's Theme.dim.
        var fill = card.Live ? RecordLineView.Colour(colour) : new Microsoft.UI.Xaml.Media.SolidColorBrush(dim);
        if (revoked || !card.Active) fill.Opacity = 0.4;
        return new Border { Width = CardWidth, Height = Math.Round(CardWidth * 54 / 85.6), CornerRadius = new CornerRadius(18), Background = fill, Child = layers };
    }

    /// <summary>
    /// Revoke asks first, as the iPad's ("Revoke Refunds' Card?"), with Cancel the default. It reaches nothing yet: the Card
    /// tab is only the sample's, and on this page the sample's taf stops (its chip says Stopped, its Cards fade). The real
    /// Revoke comes in its own change.
    /// </summary>
    async Task RevokeAsync()
    {
        var w = App.Words;
        var ask = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = w.Get("taf.revoke_title", ("taf", opening?.Head.Name ?? "")),
            Content = w.Get("taf.revoke_body"),
            PrimaryButtonText = w.Get("taf.revoke_and_stop"),
            CloseButtonText = w.Get("common.cancel"),
            DefaultButton = ContentDialogButton.Close,
            RequestedTheme = ActualTheme,
        };
        if (await ask.ShowAsync() != ContentDialogResult.Primary) return;
        // A live taf: KIFF revokes its Cards first; one it doesn't stops it, said on the Card tab, and nothing looks revoked.
        if (opening?.Revoke is { } live)
        {
            var mine = opening;
            revokeWhy = null;
            var why = await live();
            if (opening != mine) return;
            if (why is not null)
            {
                revokeWhy = why;
                ShowCards();
                return;
            }
        }
        revoked = true;
        ShowState();
        ShowCards();
    }

    /// <summary>Why KIFF didn't revoke its Card, on the Card tab; none once it did, or before Revoke.</summary>
    string? revokeWhy;

    /// <summary>
    /// A theme colour in this page's theme. Theme.xaml's dictionaries are merged into the app's, so they're looked for
    /// there, not in the app's own (empty) theme dictionaries. A colour code looks up never follows the window's theme.
    /// </summary>
    Windows.UI.Color ThemeColour(string key)
    {
        var theme = ActualTheme == ElementTheme.Dark ? "Dark" : "Light";
        foreach (var merged in Application.Current.Resources.MergedDictionaries.Prepend(Application.Current.Resources))
            if (merged.ThemeDictionaries.TryGetValue(theme, out var found) && found is ResourceDictionary d
                && d.TryGetValue(key, out var brush) && brush is Microsoft.UI.Xaml.Media.SolidColorBrush b)
                return b.Color;
        return Microsoft.UI.Colors.Gray;
    }

    TextBlock Eyebrow(string key) => new() { Text = Sidebar.Eyebrow(App.Words, key), Style = Look("TafsEyebrow") };

    static TextBlock Words(string text, double size, string style) =>
        new() { Text = App.Drawn(text), TextReadingOrder = App.ReadingOrder(text), FontSize = size, TextWrapping = TextWrapping.Wrap, Style = Look(style) };

    /// <summary>
    /// What a person wrote or will send (a sender, a mail's subject and body, a held draft), in its own direction
    /// (<c>DetectFromContent</c>) rather than the layout's: under Arabic, an English draft keeps its full stop where it was
    /// written, as the iPad's <c>Text</c> draws it, so a draft reads as it would go.
    /// </summary>
    static TextBlock Written(string text, double size, string style)
    {
        var t = Words(text, size, style);
        t.TextReadingOrder = TextReadingOrder.DetectFromContent;
        return t;
    }

    /// <summary>
    /// How the taf uses websites, all in tafs cloud's words (the iPad's <c>BrowsingPanel</c>): its way's title and line,
    /// Coach's reason; then, on a route a site refused, that line and those sites in the button's place, or else the
    /// other way's button for whoever manages it, which writes its ask in Coach's box.
    /// </summary>
    Border BrowsingPanel(Browsing browsing)
    {
        var title = Words(browsing.Title, 15, "TafsInkText");
        title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        var inside = new List<UIElement> { title, Words(browsing.Line, 13, "TafsSoftText") };
        if (browsing.Why is { } why) inside.Add(Words(why, 13, "TafsDimText"));
        if (browsing.Refused is { } refused)
        {
            // tafs cloud's line, as sent, in the switch's place: no button, nothing to ask Coach.
            inside.Add(Words(refused.Words, 13, "TafsInkText"));
            if (refused.Sites.Count > 0) inside.Add(Words(string.Join(", ", refused.Sites), 13, "TafsSoftText"));
        }
        else if (browsing.Switch is { } change && opening is { Manages: true, AskCoachWith: { } ask })
        {
            var button = new Button { Content = change.Button, Style = Look("TafsOutlineButton") };
            AutomationProperties.SetAutomationId(button, "taf.browsing.switch");
            button.Click += (_, _) => ask(change.Ask);
            inside.Add(button);
        }
        return Panel(inside.ToArray());
    }

    static Border Panel(params UIElement[] children)
    {
        var inside = new StackPanel { Spacing = 8 };
        foreach (var c in children) inside.Children.Add(c);
        return new Border { Style = Look("TafsCard"), Child = inside };
    }

    /// <summary>Draws the filters, the chosen one inverted, and the days it leaves.</summary>
    void Show()
    {
        if (opening is null) return;
        var w = App.Words;
        if (opening.CloudId is not null)
        {
            ShowCloud();
            return;
        }
        var page = opening.Activity(filter);
        FilterChips.Children.Clear();
        foreach (var f in page.Filters) FilterChips.Children.Add(Chip(f, f.Id == page.Filter));

        Days.ItemsSource = page.Groups.Select(g => new TafDayView(g.Title, g.Lines.Select(l => TafLineView.Of(l, opening?.Head, opening?.Next?.Offered)).ToList())).ToList();
        Empty.Text = TafActivity.Empty(w, page.Filter);
        Empty.Visibility = page.Groups.Count == 0 && page.EndWords is null ? Visibility.Visible : Visibility.Collapsed;
        EndWords.Text = page.EndWords ?? "";
        EndWords.Visibility = page.EndWords is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// tafs cloud's Activity, as the iPad's: the first page's filters, every page's days, then what ends them: why a read
    /// failed with Try again, the next page's ring, a read going, tafs cloud's end words, or "Nothing here.".
    /// </summary>
    void ShowCloud()
    {
        var pages = CloudPages();
        FilterChips.Children.Clear();
        foreach (var f in pages.Filters) FilterChips.Children.Add(Chip(f, f.Id == filter));
        if (selection.Length > 0) FilterChips.Children.Add(AllAppsChip());
        Days.ItemsSource = pages.Groups.Select(g => new TafDayView(g.Title, g.Lines.Select(l => TafLineView.Of(l, opening?.Head, opening?.Next?.Offered)).ToList())).ToList();
        Empty.Visibility = Visibility.Collapsed;
        var end = pages.End(App.Words);
        EndWords.Text = end.Words ?? "";
        EndWords.Visibility = end.Kind is ActivityEndKind.EndWords or ActivityEndKind.NothingHere ? Visibility.Visible : Visibility.Collapsed;
        var ring = end.Kind is ActivityEndKind.Loading or ActivityEndKind.More;
        ActivityLoading.IsActive = ring;
        ActivityLoading.Visibility = ring ? Visibility.Visible : Visibility.Collapsed;
        ActivityError.Text = end.Words ?? "";
        ActivityFailed.Visibility = end.Kind == ActivityEndKind.Error ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>A line's receipt, for a call tafs cloud sent with it; a line without one opens nothing.</summary>
    async void OnLine(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RecordEntry entry }) await ReceiptSheet.ShowAsync(XamlRoot, ActualTheme, entry);
    }

    /// <summary>A filter chip, as the Record's: 13, in a capsule; the chosen one inverts.</summary>
    Button Chip(ActivityFilter f, bool chosen)
    {
        var chip = new ChoiceButton { Content = f.Title, FontSize = 13, Chosen = chosen, Style = Look(chosen ? "TafsChipChosen" : "TafsChip") };
        AutomationProperties.SetName(chip, f.Title);
        // A cloud taf reads the filter's newest page when the filter changes, as the iPad's .task(id: filter).
        chip.Click += (_, _) =>
        {
            if (f.Id == filter) return;
            filter = f.Id;
            Show();
            _ = LoadActivityAsync();
        };
        return chip;
    }

    static Style Look(string key) => (Style)Application.Current.Resources[key];
}
