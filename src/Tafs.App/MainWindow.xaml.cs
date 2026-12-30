using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Tafs.Core.Account;
using Tafs.Core.Approvals;
using Tafs.Core.Calendar;
using Tafs.Core.Connections;
using Tafs.Core.Home;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.Record;
using Tafs.Core.Taf;
using Tafs.Core.Usage;
using Tafs.Core.Pairing;
using Windows.Graphics;
using Windows.Graphics.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Storage.Streams;

namespace Tafs.App;

public sealed partial class MainWindow : Window
{
    /// <summary>A laptop's window: the size the PR screenshots are taken at (else it opens sized to the screen).</summary>

    /// <summary>The held calls Needs you shows: KIFF's, read with each refresh of Home's list, or the iPad's samples.</summary>
    IReadOnlyList<HeldCall> held;
    /// <summary>KIFF's held calls this app couldn't read, left out of Needs you and counted there (<c>needs_you.held_unread</c>).</summary>
    int heldUnread;
    /// <summary>Whether KIFF's holds were read this session: until then, a held Record line is taken to still wait.</summary>
    bool heldRead;
    /// <summary>Why KIFF's holds couldn't be read the last time they were asked for, Home's own failed read included; none when they were.</summary>
    string? heldWhy;
    /// <summary>What Needs you may say of the held calls: "Nothing is waiting." only once they were read.</summary>
    HeldList HeldAsRead => new(heldRead || sampleHeld, heldWhy ?? unprovenWhy);
    /// <summary>Why "Did this happen?" couldn't be read the last time: a payment that waits for its person's word is something waiting too.</summary>
    string? unprovenWhy;
    /// <summary>Holds answered on this PC this session: their Record lines aren't "no longer waiting" while KIFF catches up.</summary>
    readonly List<HeldCall> answeredHere = [];
    /// <summary>tafs' own events in the Record as last read, kept when a read fails.</summary>
    IReadOnlyList<RecordEntry> recordEvents = [];

    /// <summary>The Record was read in this session; and why its last read didn't come, said on its page until one does.</summary>
    bool recordRead;
    string? recordWhy;

    /// <summary>"Did this happen?": KIFF's money calls it can't prove, read when Needs you opens.</summary>
    IReadOnlyList<Unproven> unproven = [];

    /// <summary>
    /// What the person may do on the account, for everything here that asks: who answers held calls, who manages Cards, and "Allow this
    /// from now on", which waits for <c>holds.allow</c>.
    /// </summary>
    Tafs.Core.Account.Rights rights = Tafs.Core.Account.Rights.NotRead;
    /// <summary>When they were last read this session (<see cref="HeldWatch.ReadsMe"/>).</summary>
    DateTimeOffset? meReadAt;
    readonly Dictionary<string, string> lastingRefusals = [];
    readonly HashSet<string> sendingHolds = [];

    /// <summary>
    /// Your step, as the iPad's <c>yourSteps</c>: Home's, less those answered here that it still lists; those being answered;
    /// and why the last answer didn't go through (the iPad's <c>lastError</c>).
    /// </summary>
    IReadOnlyList<YourStep> listedSteps = [];
    IReadOnlyList<YourStep> steps = [];
    readonly HashSet<string> answeredSteps = [];
    readonly HashSet<string> answeringSteps = [];
    /// <summary>
    /// Why the last answer to a step didn't go through, with the step it was for, so a taf's page draws it under that step only.
    /// Its own, never Needs you's shared line, which a held call's refusal also sets.
    /// </summary>
    (string Handoff, string Why)? stepRefusal;
    string? needsYouError;

    /// <summary>A screenshot's samples: they stay, and KIFF isn't read for them.</summary>
    readonly bool sampleHeld;

    /// <summary>Needs you's row and its title, for its count; the NEEDS YOU section's rows, drawn again with each read.</summary>
    NavigationViewItem? needsYouRow;
    string needsYouTitle = "";
    readonly List<object> heldRows = [];

    /// <summary>The holds this session has read, so only one held since the last read is notified; none before the first read.</summary>
    HashSet<string>? notified;

    /// <summary>
    /// The hold a clicked notification named, kept until Needs you shows its card, as the iPad's <c>requestedHold</c>: a
    /// click that started tafs, or a hold not read yet, lands on it once it's listed.
    /// </summary>
    string? requestedHold;

    /// <summary>
    /// KIFF's held calls read again every minute while a session is in use: the iPad hears of a new hold by push, which
    /// Windows doesn't have yet, so this is how a notification comes while tafs is open.
    /// </summary>
    readonly DispatcherTimer heldClock = new() { Interval = TimeSpan.FromMinutes(1) };

    /// <summary>When Home was last asked for, so a window that comes back reads it again only after a while (HeldWatch.ReadsHome).</summary>
    DateTimeOffset? homeAskedAt;

    /// <summary>The session's reader Home was last asked through, whether or not it answered.</summary>
    Func<string, Task<CloudRead>>? homeAskedBy;

    /// <summary>When the window was minimised, if it is: past ten minutes the minute's read stops (<see cref="HoldToast.Reads"/>).</summary>
    DateTimeOffset? minimisedSince;

    /// <summary>
    /// The window is out of view, minimised or hidden: the threads it follows wait for it to come back (<see cref="ChatFollow"/>),
    /// and a call ends (<see cref="Tafs.Core.Voice.CallLock"/>).
    /// </summary>
    internal static bool Hidden { get; private set; }

    /// <summary>Told when <see cref="Hidden"/> changes, on the window's thread.</summary>
    internal static event Action? HiddenChanged;

    /// <summary>The Record's lines: KIFF's activity once Home is read as the session, else none, or the iPad's sample.</summary>
    IReadOnlyList<RecordEntry> record;
    /// <summary>How this window reads KIFF for the Record: as the session, or a stand-in file for a screenshot; none signed out.</summary>
    Func<string, Task<CloudRead>>? kiffRead;
    /// <summary>The KIFF account signed in to (<c>GET /v1/me</c>): its name, the person's email and its time zone, once read.</summary>
    Tafs.Core.Account.KiffAccount? kiffAccount;

    /// <summary>
    /// The KIFF account, read once a session starts, as the iPad's <c>model.kiffAccount</c>: the email under Account in the
    /// sidebar, and the account's rows in Account. A read that fails leaves Account's title alone; one for an earlier session is
    /// dropped.
    /// </summary>
    async Task ReadKiffAccountAsync(int reading)
    {
        if (kiffRead is not { } read) return;
        var answer = (await read(Tafs.Core.Coach.CoachAccess.MePath)).Answer;
        if (reading != sessions || answer is not { } me) return;
        kiffAccount = Tafs.Core.Account.KiffAccount.Read(me);
        ShowKiffAccount();
    }

    /// <summary>Under Account at the sidebar's foot: the person's email, else the account's name; nothing until it's read.</summary>
    void ShowKiffAccount()
    {
        AccountName.Text = kiffAccount?.SidebarLine ?? "";
        AccountName.Visibility = kiffAccount is null ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetName(AccountButton, Sidebar.Foot(App.Words, kiffAccount?.Name).AccountLabel + (kiffAccount?.Email is { } email ? ", " + email : ""));
        if (Pages.Content is AccountPage page) page.ShowAccount(kiffAccount);
    }
    /// <summary>The Overview's lines: tafs cloud's once Home is read, else none, or the sample's.</summary>
    IReadOnlyList<OverviewRow> overviewRows;
    /// <summary>Home's answer from tafs cloud, for a taf's page; none until it's read.</summary>
    HomeAnswer? home;
    /// <summary>The session that <see cref="home"/> was read in, by its count: another one's is never what stood before.</summary>
    int homeOf = -1;
    /// <summary>The last Home couldn't read all of itself (<see cref="HomeUnread.Partly"/>).</summary>
    bool homePartly;
    /// <summary>Where that list stands: until it's read, no screen says that there are no tafs.</summary>
    TafsList tafsList = TafsList.Read;
    /// <summary>How this window reads tafs cloud (as the session, or the contracts for a screenshot); none until Home is read.</summary>
    Func<string, Task<CloudRead>>? cloudRead;
    /// <summary>Coach's agent in KIFF (<c>GET /v1/setup</c>'s <c>kiff_agent</c>), once a held install needed it; none until then.</summary>
    string? coachAgent;
    /// <summary>When Coach's agent was last read, so it's read again at most once in 15 minutes.</summary>
    DateTimeOffset? coachAgentReadAt;

    /// <summary>When Home's list answered for each agent it had no taf for (<see cref="HeldWatch.ReadsHomeFor"/>).</summary>
    readonly Dictionary<string, DateTimeOffset> namesAnswered = [];
    /// <summary>The agents Home is to be read for, as of the last read of the held calls.</summary>
    IReadOnlyList<string> namesAsked = [];
    /// <summary>The same read with planque's proof, and the proof for a taf's Setup: the session's, none for a screenshot.</summary>
    Func<string, string?, Task<CloudRead>>? cloudReadWithProof;
    Func<Task<string?>>? setupProof;
    /// <summary>This device's id in KIFF, as the iPad's <c>deviceID</c>: read from KIFF before the first proof, and kept once found.</summary>
    string? deviceId;
    readonly bool sample;
    readonly UsageReads usage;
    readonly ConnectAppsList? connectApps;

    /// <summary>The view the Calendar opens on: Week; Day or Month for `--page calendar` or `calendar-month`.</summary>
    CalendarMode calendarOpensOn = CalendarMode.Week;

    /// <param name="page">A screen to open first: "pair" for Add this computer, "needs-you", "needs-you-refusal" (with --home), "record", "calendar" (Day), "calendar-week", "calendar-month", "usage", "connect-apps", "account", "coach", or "taf" / "taf-setup" / "taf-card" (the sample's Refunds on its Activity, Setup or Card, with --sample). Otherwise the Overview.</param>
    /// <param name="viewOnly">The session can't approve yet: show the View only notice above every screen.</param>
    /// <param name="sample">Show the iPad's sample held calls and Record: for screenshots.</param>
    /// <param name="homeFile">Home's list from a contract file (contracts/home.json) in place of tafs cloud: for screenshots.</param>
    /// <param name="newVersion">A release tag (v1.0.2) the sidebar says is out, read from nowhere: for screenshots.</param>
    public MainWindow(string? screenshot, string? theme, string? page, bool viewOnly, bool sample = false, string? homeFile = null,
        string? newVersion = null, string? size = null)
    {
        InitializeComponent();
        // Right to left for Arabic and Hebrew: every panel, list and row mirrors, as SwiftUI does on the iPad.
        Root.FlowDirection = App.Direction;
        // What this PC's passkey approves, said over the whole window while Windows Hello is up (NamedHello).
        var approving = new InfoBar
        {
            Severity = InfoBarSeverity.Informational, IsClosable = false, IsOpen = false, Margin = new Thickness(24, 16, 24, 0),
            VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 640,
        };
        LiveLine.Watch(approving, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Assertive);
        Grid.SetRowSpan(approving, 99);
        Grid.SetColumnSpan(approving, 99);
        Canvas.SetZIndex(approving, 100);
        Root.Children.Add(approving);
        NamedHello.Saying += line => DispatcherQueue.TryEnqueue(() =>
        {
            approving.Message = line ?? "";
            approving.IsOpen = line is not null;
        });
        // The mascot in the title bar and the taskbar, as the exe's own icon.
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "tafs.ico"));
        // Back at the front: Your tafs' order settles again, as the iPad's when the app comes back.
        Activated += OnFrontChanged;
        Activated += OnReturned;
        // The approval window kept open while the person uses tafs, and closed when the screen locks.
        KeepWindowWhileUsed();
        AskBeforeClosing();
        AccountPage.MayStartAgain = () => MayLeaveAsync(Leaving.Language);
        // --theme for CI's screenshots, else the one chosen in Account last time, else the system's.
        Root.RequestedTheme = Element(ThemeChoices.AtLaunch(theme, screenshot is not null, () => ThemeChoices.Read(ThemeFile)));
        // What code draws takes its colours from the window's theme as it shows, kept as it changes. Set here too, not only once
        // the window has loaded: a page drawn before that (Needs you from --home) takes the theme it will show in.
        ChatViews.WindowTheme = Root.RequestedTheme is ElementTheme.Default
            ? Application.Current.RequestedTheme == ApplicationTheme.Dark ? ElementTheme.Dark : ElementTheme.Light
            : Root.RequestedTheme;
        Root.ActualThemeChanged += (_, _) => ChatViews.WindowTheme = Root.ActualTheme;
        Root.Loaded += (_, _) => ChatViews.WindowTheme = Root.ActualTheme;
        this.sample = sample;
        var w = App.Words;
        Title = w.Get("app.name");
        if (screenshot is not null) { var (width, height) = Tafs.Core.Ci.ScreenSize.Parse(size); AppWindow.Resize(new SizeInt32(width, height)); }
        else WindowMinimum.Open(this);

        Brand.Text = w.Get("app.name");
        AutomationProperties.SetName(BrandItem, w.Get("home.overview.title"));
        held = sample ? NeedsYouScreen.Sample(w, DateTimeOffset.UtcNow) : [];
        sampleHeld = sample;
        if (sample) rights = Tafs.Core.Account.Rights.Sample;
        record = sample ? RecordScreen.Sample(w, DateTimeOffset.UtcNow) : [];
        usage = sample ? new(UsageScreen.SampleBalance(w), UsageScreen.SampleCredits(w), UsageScreen.SampleCredits(w, previous: true)) : new(null, null, null);
        connectApps = sample ? ConnectAppsScreen.Sample() : null;
        overviewRows = sample ? OverviewScreen.SampleRows(w, DateTimeOffset.UtcNow) : [];
        var at = Nav.MenuItems.IndexOf(BrandItem) + 1;
        foreach (var item in Sidebar.Screens(w))
        {
            var row = new NavigationViewItem
            {
                Content = item.Title,
                Tag = item.Screen,
                Icon = new FontIcon { Glyph = item.Glyph, Style = (Style)Application.Current.Resources["TafsSidebarIcon"] },
                Style = (Style)Application.Current.Resources["TafsSidebarItem"],
            };
            if (item.Screen == Screen.NeedsYou)
            {
                (needsYouRow, needsYouTitle) = (row, item.Title);
                ShowCount(row, w, item.Title);
            }
            Nav.MenuItems.Insert(at++, row);
        }
        AddHeldCalls(w);
        YourTafs.Content = Sidebar.Eyebrow(w, "home.your_tafs");
        // The tafs list comes from tafs cloud in its own change; until then none, or the sample's.
        var yourTafs = sample ? Sidebar.SampleYourTafs(w, DateTimeOffset.UtcNow) : [];
        AddYourTafs(yourTafs);
        NoTafs.Content = Sidebar.NoTafs(w);
        NoTafs.Visibility = yourTafs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var foot = Sidebar.Foot(w);
        CoachText.Text = foot.Coach;
        AutomationProperties.SetName(CoachButton, w.Get("coach.coach_mode"));
        AccountTitle.Text = foot.Account;
        AutomationProperties.SetName(AccountButton, foot.AccountLabel);
        // A new version: GitHub read only by the person's own window, never a screenshot's, the samples' or a file's.
        StartNewVersion(reads: screenshot is null && !sample && homeFile is null, shown: newVersion);

        var notice = PairingScreen.ViewOnly(w);
        ViewOnly.Title = notice.Title;
        ViewOnly.Message = notice.Lead;
        AddThisDevice.Content = notice.Add;
        // A kept session says how this PC approves: the notice shows exactly when it's view.
        ViewOnly.IsOpen = viewOnly || (screenshot is null && App.Sessions.Kept() is { } viewKept && viewKept.Mode.IsViewOnly());

        NeedsYouPage.AddThisDeviceChosen += OpenPairing;
        NeedsYouPage.AddPhoneChosen += AddPhoneForYes;
        NeedsYouPage.StepAnswerChosen += (step, done) => _ = AnswerStepAsync(step, done, fromNeedsYou: true);
        NeedsYouPage.HelloCheckChosen += () => _ = CheckHelloAsync();
        // Your step draws again with each answer from Windows, as every approval's gate does.
        // What was picked or written with no internet goes by itself once it's back.
        Internet.Changed += OnInternet;
        Tafs.Core.Account.Busy.Ours.Over += () => DispatcherQueue.TryEnqueue(ReadWhatWasnt);
        var asked = Environment.GetCommandLineArgs();
        var off = Array.IndexOf(asked, "--no-internet");
        Internet.Start(DispatcherQueue, off < 0 ? null
            : TimeSpan.FromSeconds(off + 1 < asked.Length && int.TryParse(asked[off + 1], out var seconds) ? seconds : 24 * 60 * 60));
        HelloState.Changed += () => DispatcherQueue.TryEnqueue(() => { if (Pages.Content is NeedsYouPage or TafPage) ShowSteps(); });
        NeedsYouPage.HeldAnswerChosen += (call, answer) => _ = AnswerHeldAsync(call, answer, fromNeedsYou: true);
        // This PC can't approve: the phone asked instead, and Cancel on that ask.
        NeedsYouPage.AskPhoneChosen += call => _ = AskPhoneAsync(call);
        NeedsYouPage.AskCancelChosen += call => _ = CancelAskAsync(call);
        NeedsYouPage.AllowChosen += call => _ = OpenAllowAsync(call);
        NeedsYouPage.InstallChosen += call => _ = InstallFromHoldAsync(call);
        // "Change the limit in Coach mode": Coach improving the call's taf, as the iPad's improveTaf.
        NeedsYouPage.ChangeLimitChosen += call =>
        {
            if (mayUseCoach && HomeTafOf(call) is { } taf && Manages(taf)) CoachMode.Improve(taf.Id, taf.Name);
        };
        Toasts.HoldChosen += hold => DispatcherQueue.TryEnqueue(() => OpenHold(hold));
        heldClock.Tick += (_, _) =>
        {
            // Each wait jittered, so windows don't read KIFF in step (HeldWatch).
            heldClock.Interval = HeldWatch.Wait(Random.Shared.NextDouble());
            if (!HoldToast.Reads(minimisedSince, DateTimeOffset.UtcNow)) return;
            if (HeldWatch.ReadsHomeAgain(unreachable is not null, retryingRefresh)) ReadHomeWhereItWasnt();
            if (home is { } listed && kiffRead is not null) _ = ReadHeldAsync(listed, sessions, timed: true);
            // One that couldn't read all of itself is asked for again, whether or not anything changed since.
            if (inFront && homePartly && unreachable is null && homesAsked == 0 && cloudRead is { } partly) _ = ReadHomeAsync(partly);
            else if (inFront && homeMark.Asks) _ = ReadChangedAsync();
        };
        // Minimised for more than ten minutes, the minute's read stops; the window coming back reads once.
        AppWindow.Changed += (window, change) =>
        {
            var minimised = window.Presenter is Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized };
            var now = DateTimeOffset.UtcNow;
            // Minimised or hidden, the threads followed in the window wait (ChatFollow): nobody sees them. A call ends.
            var hidden = Tafs.Core.Voice.CallLock.OutOfView(minimised, window.IsVisible);
            var was = Hidden;
            Hidden = hidden;
            if (was != hidden) HiddenChanged?.Invoke();
            if (minimised && minimisedSince is null) minimisedSince = now;
            else if (!minimised && minimisedSince is { } since)
            {
                minimisedSince = null;
                if (!HoldToast.Reads(since, now) && home is { } listed && kiffRead is not null) _ = ReadHeldAsync(listed, sessions);
            }
        };
        // F5 on Needs you: Home and KIFF's held calls read again, as the iPad's pull-to-refresh.
        NeedsYouPage.RefreshChosen += () =>
        {
            // The reader last asked, so a session whose first read failed can try again too.
            if ((cloudRead ?? homeAskedBy) is not { } read) return;
            _ = ReadHomeAsync(read);
            // Did this happen? read again too, as the iPad's refresh then loadUnproven.
            _ = ReadUnprovenAsync(sessions);
        };
        ConnectAppsPage.AskCoachChosen += () => OnCoach(this, new RoutedEventArgs());
        ConnectAppsPage.AskCoachAnew += first => { if (mayUseCoach) CoachMode.Write(first, newConversation: true); else OnCoach(this, new RoutedEventArgs()); };
        // Focus goes back to the sidebar's Coach when Coach mode has gone.
        CoachMode.Closed += () => CoachButton.Focus(FocusState.Programmatic);
        // The chat open in Coach isn't listed as waiting; closed, it is again.
        // Coach's start switch offers to improve the taf whose page shows.
        CoachMode.TafOnScreen = () => Pages.Content is TafPage tafShown ? tafShown.OnScreen : null;
        // Coach's drafted door card approves for a taf this person manages, on a PC whose passkey signs, as its Doors do.
        CoachMode.DoorSigning = id => home?.Tafs.FirstOrDefault(t => t.Id == id) is { } doorTaf ? DoorSigningFor(doorTaf) : null;
        // A change's card carries its yes only for whoever installs a version: manages the taf, on a PC that approves or asks a phone.
        CoachMode.Installing = id => home?.Tafs.FirstOrDefault(t => t.Id == id) is { } knobTaf ? InstallingFor(knobTaf) : null;
        CoachMode.ChangeLive += (taf, n) => _ = AnswerHeldInstallAsync(taf, n);
        // Coach's app-event card approves for a taf this person manages, on a PC that signs, as its Setup does.
        CoachMode.ManagesTaf = id => home?.Tafs.FirstOrDefault(t => t.Id == id) is { } its && Manages(its);
        // Coach's ask_taf hands into a taf's chat only for somebody who may send there: KIFF's use, which tafs cloud asks of a message.
        CoachMode.UsesTaf = id => home?.Tafs.FirstOrDefault(t => t.Id == id) is { } used && Uses(used);
        CoachMode.EventApprover = id => home?.Tafs.FirstOrDefault(t => t.Id == id) is { } eventTaf ? EventFor(eventTaf) : null;
        // The watch's days and times in the account's zone, as KIFF has it.
        CoachMode.AccountTimeZone = () => kiffAccount?.TimeZone;
        // A chat's days and times are the account's zone, as the phones'.
        ChatViews.AccountZone = () => kiffAccount?.TimeZone;
        CoachMode.Closed += ShowCoachWaiting;
        NeedsYouPage.CoachWaitingOpenChosen += OpenCoachWaiting;
        NeedsYouPage.CoachChatsChosen += OpenCoachChats;
        NeedsYouPage.SetAsideChosen += session => _ = SetAsideAsync(session);
        NeedsYouPage.PutOffChosen += need => _ = PutOffAsync(need);
        RanOutCard.Chosen += (r, press) => _ = PressRanOutAsync(r, press);
        NeedsYouPage.SignInChosen += need => _ = OpenSiteSignInAsync(need.Grant, need.Id);
        NeedsYouPage.ReconnectChosen += r => _ = ReconnectAsync(r);
        NeedsYouPage.HandOpenChosen += (grant, hand, send) => _ = OpenHandAsync(grant, hand, send);
        NeedsYouPage.HandDeclineChosen += (grant, hand) => _ = DeclineHandAsync(grant, hand);
        NeedsYouPage.RefusalChosen += AskCoachAbout;
        NeedsYouPage.ReplyWaitingChosen += OpenReplyWaiting;
        // F5 or Ctrl+R reads Home again, as the iPad's pull to refresh.
        ListenForRefresh();
        // A payment reported from a receipt halts its taf: Home is read again to show it.
        ReceiptSheet.Reported += () => { if (cloudRead is { } read) _ = ReadHomeAsync(read); };
        OverviewPage.TafChosen += key => OpenBeside(typeof(TafPage), OpenTaf(w, key));
        // A result card in Coach: its taf, or Plan & usage, with Coach closed, as the iPad's beside its sidebar.
        CoachMode.Tafs = () => home?.Tafs ?? [];
        CoachMode.HomeRead = () => home is not null;
        // A taf's row in Plan & usage's Credits: its Card › Usage, in that period, as the iPad's TafCreditsView.
        UsagePage.TafCreditsChosen += (key, previous) =>
            OpenBeside(typeof(TafPage), OpenTaf(w, key, TafTab.Card) with { CardOn = CardScreen.Usage, CreditsPrevious = previous });
        CoachMode.TafChosen += key =>
        {
            CoachMode.Close();
            OpenBeside(typeof(TafPage), OpenTaf(w, key));
        };
        // Coach's ask_taf: the person's words in that taf's own box, ahead of what's typed there, and its chat open; nothing is sent.
        CoachMode.TafChosenWith += (key, words) =>
        {
            App.Boxes.Open(Tafs.Core.Coach.ChatPlace.WithTaf(key, trial: false)).PutAhead(words);
            CoachMode.Close();
            OpenBeside(typeof(TafPage), OpenTaf(w, key, TafTab.Chat));
        };
        // An improvement's new version: its taf's Card › Versions, where Try it and Install are.
        CoachMode.VersionsChosen += key =>
        {
            CoachMode.Close();
            OpenBeside(typeof(TafPage), OpenTaf(w, key, TafTab.Card) with { CardOn = CardScreen.Versions });
        };
        CoachMode.HomeWanted += () =>
        {
            if (cloudRead is { } read) _ = ReadHomeAsync(read);
        };
        CoachMode.PlanChosen += () =>
        {
            CoachMode.Close();
            Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => i.Tag is Screen.Usage);
        };
        // An unsent bubble refused for a halt: Resume opens Halt's screen, the account's or the taf's.
        ChatViews.ResumeChosen += (taf, name) => OpenHalt(taf, name);
        // A taf removed for good: Home again, and the Overview, since its page has nothing left to show.
        TafPage.Removed += () =>
        {
            if (cloudRead is { } read) _ = ReadHomeAsync(read);
            Nav.SelectedItem = BrandItem;
        };
        // A taf being set up's row selects nothing: it opens Coach where its setup stopped, when it can.
        Nav.ItemInvoked += (_, a) => { if (a.InvokedItemContainer?.Tag is SettingUpRow row) OnSettingUpInvoked(row); };
        // A turn refused for want of the AI-data consent, from any route: its screen, wherever the person tried.
        CloudRead.ConsentRequired += consent => DispatcherQueue.TryEnqueue(() => _ = AskConsentAsync(consent));
        OverviewPage.NeedsYouChosen += () => Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => i.Tag is Screen.NeedsYou);
        // A held call on the Overview opens its taf, as the sidebar's does.
        OverviewPage.HeldChosen += OpenHeld;
        // The first Home: Ask Coach starts a new taf (the iPad's startNewTaf), How tafs works opens the first pages again.
        OverviewPage.AskCoachChosen += () => OnNewTaf(this, new RoutedEventArgs());
        OverviewPage.HowItWorksChosen += () => _ = FirstPagesView.AgainAsync(Root.XamlRoot, Root.ActualTheme);
        FirstPagesView.CoachChosen += () => CoachMode.Open(toBox: true);
        CoachMode.FirstCard = FirstCardAsync;
        NamedHello.First = () => YesFirstAsync(Tafs.Core.SignIn.FirstPages.Signer.Computer);
        // Plan & usage's Choose a plan: the wide view of what kiff.dev sells.
        UsagePage.PlansChosen += () => OpenBeside(typeof(PlansPage));
        // Get tafs ready's steps, and the checklist read again as Home shows.
        ListenForReady();
        AppSignInFlow.SignedIn += session =>
        {
            ViewOnly.IsOpen = session.Mode.IsViewOnly();
            Nav.SelectedItem = BrandItem;
            Celebrate(App.Sessions.Kept());
        };
        // Paired with a key in the TPM: this PC approves, with its own passkey or the account's.
        PairingRun.Paired += session =>
        {
            PhoneHere.Added();
            ViewOnly.IsOpen = session.Mode.IsViewOnly();
            Celebrate(App.Sessions.Kept());
        };
        this.screenshot = screenshot;

        // A taf's work on the Calendar opens its page, when it's on Home.
        CalendarPage.Opener = taf => home?.Tafs.Any(t => t.Id == taf) == true
            ? () => OpenBeside(typeof(TafPage), OpenTaf(App.Words, taf, TafTab.Activity))
            : null;
        AccountPage.ThemeChosen += chosen =>
        {
            Root.RequestedTheme = chosen;
            if (screenshot is null) Keep(chosen);
        };
        AccountPage.SignInChosen += SignIn;
        // The phone's code refused for a first sign-in with no ticked terms: the window that asks for the tick opens.
        PairingRun.SignInNeeded += SignIn;
        // The choices only for a KIFF account, as the iPad's mode == .kiff: never over the sample.
        AccountPage.AlertsChosen += () => OpenBeside(typeof(AlertsPage), new AlertsOpening(sample ? null : App.Sessions.Kept()?.Tenant));
        AccountPage.DevicesChosen += () => OpenBeside(typeof(DevicesPage), new DevicesOpening(kiffRead, DevicesSigning()));
        // Connect apps and Plan & usage from Account, as the iPad's People & apps and Plan rows: the sidebar's screens.
        // From Account, Connect apps has Back to it; from the sidebar, none.
        AccountPage.ConnectAppsChosen += () =>
        {
            connectAppsFromAccount = true;
            Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => i.Tag is Screen.ConnectApps);
        };
        AccountPage.CloseChosen += CloseAccount;
        AccountPage.UsageChosen += () => Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => i.Tag is Screen.Usage);
        // Files from Account, as the iPad's People & apps row: every file the account's tafs delivered.
        AccountPage.BuyingChosen += () => OpenBeside(typeof(BuyingPage));
        AccountPage.FilesChosen += () => { if (FilesOpeningFor(null) is { } files) OpenBeside(typeof(FilesPage), files); };
        // Account › Chrome: the Chromes paired to the account, read and unpaired as this device.
        AccountPage.ChromeChosen += () => { if (ChromesCallsFor() is { } chromes) _ = ChromesDialog.ShowAsync(Root.XamlRoot, Root.ActualTheme, chromes); };
        AccountPage.PeopleChosen += () => OpenBeside(typeof(PeoplePage), new PeopleOpening(kiffRead,
            agent => home?.Tafs.FirstOrDefault(t => t.Agent == agent)?.Name, PeopleChangeFor(),
            Tafs.Core.Account.PeopleChanges.MayManagePeople(kiffAccount?.Capabilities),
            App.Sessions.Kept() is { PasskeyId: not null } kept && HaltResume.MayResume(kept)));
        AccountPage.AddThisDeviceChosen += OpenPairing;
        // As the iPad's sign-out (its forgetSession): everything read as the last session goes, and nothing reads as anyone.
        AccountPage.SignedOut += () =>
        {
            ViewOnly.IsOpen = false;
            requestedHold = null;
            ForgetSession();
            // Signed out: the whole window is signing in again, as the iPad's.
            ShowGate(typeof(SignedOutPage));
        };
        AccountPage.ClearSampleChosen += LeaveSample;

        // The Record's search from record-search.json (and a case from record-case.json) beside the Home file, given before
        // the Record opens; --page record-search opens it with a search typed, for a screenshot. Export receipts from a
        // receipts-export.json beside it; the stand-in sees every taf, so the row shows.
        if (homeFile is not null)
        {
            RecordPage.Read = path => Task.FromResult(ContractRead(App.Words, homeFile, path));
            // Plan & usage from usage-balance.json, usage-credits.json and kiff-usage.json beside the Home file, and what kiff.dev
            // sells, for Choose a plan, from kiff-offering.json there (KIFF's offering; none without it); with usage-admin, as
            // someone who manages billing. Asking, raising and declining say they didn't reach; a Buy says KIFF is down and opens nothing.
            var usageBeside = Path.GetDirectoryName(Path.GetFullPath(homeFile))!;
            CloudRead Beside(string name) => File.Exists(Path.Combine(usageBeside, name))
                ? CloudRead.Of(Tafs.Core.Contracts.ContractFile.Answer(Path.Combine(usageBeside, name))) : CloudRead.Unreached(App.Words);
            UsagePage.Calls = new UsageCalls(
                path => Task.FromResult(Beside(path.StartsWith("/v1/usage/balance", StringComparison.Ordinal) ? "usage-balance.json" : "usage-credits.json")),
                path => Task.FromResult(Beside(path == Offering.Path ? "kiff-offering.json" : "kiff-usage.json")),
                (_, _) => Task.FromResult(CloudRead.Unreached(App.Words)),
                (_, _) => Task.FromResult<DeviceSent?>(new DeviceSent(DeviceSentKind.Sent)), null,
                () => Task.FromResult(page == "usage-admin"),
                (_, _) => Task.FromResult((503, "")));
            // The Calendar from calendar.json beside the Home file, as tafs cloud answers it.
            CalendarPage.Read = path => Task.FromResult(ContractRead(App.Words, homeFile, path));
            if (page == "record-search") RecordPage.Typed = "42";
            var export = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(homeFile))!, "receipts-export.json");
            RecordPage.ReadBytes = _ => Task.FromResult<(byte[]?, string?)>(File.Exists(export) ? (File.ReadAllBytes(export), null) : (null, CloudRead.Unreached(App.Words).Why));
            standInSeesEveryTaf = true;
        }

        // The first screens over the app, for a screenshot: the two after a sign-in, then the one about the yes; and the guide that adds a phone.
        if (page is "cards-1" or "cards-2" or "cards-3" or "guide-1" or "guide-2" or "guide-3" or "guide-4")
        {
            var drawn = Root.RequestedTheme == ElementTheme.Default ? Root.ActualTheme : Root.RequestedTheme;
            var preview = page.StartsWith("guide-", StringComparison.Ordinal) ? PhoneGuideView.Preview(page[^1] - '0', drawn) : FirstPagesView.Preview(page[^1] - '0', drawn);
            Grid.SetRowSpan((FrameworkElement)preview, 99);
            Grid.SetColumnSpan((FrameworkElement)preview, 99);
            Root.Children.Add(preview);
        }
        // The first Home, for a screenshot: the Overview with no taf and no recipes, for someone who may use Coach, in the
        // app's own lines (tafs cloud's line stands in its place when it sends one).
        firstHomeShot = page == "first-home";
        if (firstHomeShot && Pages.Content is OverviewPage firstHomeOverview) firstHomeOverview.ShowFirstHome(FirstHomeLines());
        // Coach's first start for a screenshot: Start's screen is the Card step, from setup-start.json.
        coachStartShown = page == "coach-start";
        // Download my data's row for a screenshot (account-data-*): its state from data-export.json beside the Home file.
        dataExportShown = homeFile is not null && page?.StartsWith("account-data-", StringComparison.Ordinal) == true
            ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(homeFile))!, "data-export.json") : null;
        if (page == "pair") OpenPairing();
        else if (page == "pair-why") OpenBeside(typeof(PairingPage), "why");
        else if (page == "account" || dataExportShown is not null) OnAccount(this, new RoutedEventArgs());
        else if (page is "calendar" or "calendar-week" or "calendar-month")
        {
            // The reference set's two Calendar screenshots: Day, and Week (what the Calendar opens on).
            calendarOpensOn = page switch { "calendar" => CalendarMode.Day, "calendar-month" => CalendarMode.Month, _ => CalendarMode.Week };
            Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => i.Tag is Screen.Calendar);
        }
        else if (page is "usage" or "usage-admin") Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => i.Tag is Screen.Usage);
        else if (page is "coach" or "coach-chats" or "coach-wide" or "coach-start" or "coach-talks-first")
        {
            // Over the Overview, which stays in view beside it; with coach-chats, on Previous conversations; with coach-wide,
            // full screen, so "Taking shape" shows beside the conversation.
            Nav.SelectedItem = BrandItem;
            CoachMode.Open(animate: false);
            if (page == "coach-chats") CoachMode.ShowPreviousChats();
            if (page == "coach-wide") CoachMode.Widen();
        }
        else if (page is "gallery" or "gallery-job" or "new-taf") galleryAsked = page;
        else if (page == "connect-apps") Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => i.Tag is Screen.ConnectApps);
        else if (page is "record" or "record-search") Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => i.Tag is Screen.Record);
        else if (page is "needs-you" or "needs-you-refusal") Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => i.Tag is Screen.NeedsYou);
        else if (page is "taf" or "taf-setup" or "taf-card" or "taf-chat" && sample)
            OpenBeside(typeof(TafPage), SampleTaf(w, page switch
            {
                "taf-setup" => TafTab.Setup, "taf-card" => TafTab.Card, "taf-chat" => TafTab.Chat, _ => TafTab.Activity,
            }));
        else Nav.SelectedItem = BrandItem;
        if (screenshot is not null) Root.Loaded += async (_, _) => await SaveAndQuitAsync(screenshot);
        // From files, every read is done before the window first draws, so the screenshot has them.
        if (homeFile is not null)
        {
            // The Record from a stand-in for KIFF's activity beside the Home contract (kiff-activity.json), if there is one.
            var activity = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(homeFile))!, "kiff-activity.json");
            // What's held, from a stand-in for KIFF's list beside it (kiff-held.json), read anew each time; nothing where there's none, as KIFF's own
            // empty list.
            var heldFile = Path.Combine(Path.GetDirectoryName(activity)!, "kiff-held.json");
            var none = System.Text.Json.JsonDocument.Parse("{\"exceptions\": []}").RootElement.Clone();
            // A taf's Cards in force, from kiff-card-lines.json beside it, as KIFF draws them.
            var inForce = Path.Combine(Path.GetDirectoryName(activity)!, "kiff-card-lines.json");
            kiffRead = path => Task.FromResult(path.Contains("/card-lines?", StringComparison.Ordinal)
                ? File.Exists(inForce) ? CloudRead.Of(Tafs.Core.Contracts.ContractFile.Answer(inForce)) : CloudRead.Unreached(w)
                : path == KiffHeld.Path ? CloudRead.Of(File.Exists(heldFile) ? Tafs.Core.Contracts.ContractFile.Answer(heldFile) : none) : File.Exists(activity) ? CloudRead.Of(Tafs.Core.Contracts.ContractFile.Answer(activity)) : CloudRead.Unreached(w));
            // And a line's receipt from kiff-receipt.json, as KIFF writes it.
            var receipt = Path.Combine(Path.GetDirectoryName(activity)!, "kiff-receipt.json");
            ReceiptSheet.Read = _ => Task.FromResult<(byte[]?, string?)>(File.Exists(receipt) ? (File.ReadAllBytes(receipt), null) : (null, CloudRead.Unreached(w).Why));
            // Needs you's refusal card (needs-you-refusal) is drawn for someone who may use Coach, as its button opens Coach.
            if (page == "needs-you-refusal") mayUseCoach = true;
            _ = ReadHomeAsync(path => Task.FromResult(ContractRead(w, homeFile, path)));
            // An approval card's grants and draft from stand-ins beside it, if there are any: planque-grants.json, as planque
            // writes it, and kiff-draft.json. Given before Coach's read, which reads them as it draws.
            var beside = Path.GetDirectoryName(Path.GetFullPath(homeFile))!;
            CoachMode.Grants = () => Task.FromResult(File.Exists(Path.Combine(beside, "planque-grants.json"))
                ? Tafs.Core.Kiff.PlanqueGrants.Read(File.ReadAllBytes(Path.Combine(beside, "planque-grants.json"))) : null);
            // With no kiff-draft.json, the draft isn't reached, and its card says so.
            CoachMode.Drafts = _ => Task.FromResult(Tafs.Core.Approvals.KiffDrafts.Read(w, File.Exists(Path.Combine(beside, "kiff-draft.json"))
                ? CloudRead.Of(Tafs.Core.Contracts.ContractFile.Answer(Path.Combine(beside, "kiff-draft.json"))) : CloudRead.Unreached(w)));
            // The contracts' tafs cloud is tafs.test: its Coach server is the one their batch connects. Given before the read, which draws at once.
            CoachMode.Mcp = Tafs.Core.Coach.CoachStart.Mcp(new Uri("https://tafs.test/"));
            // No KIFF here: the contract's own words for Coach's Cards stand in for this PC's preview of its draft, as its other
            // KIFF reads stand in.
            CoachMode.CheckStep = step => Task.FromResult(step.Draft is { } d && Tafs.Core.Coach.SignCheck.Canonical(d.Body) is { } c
                ? new Tafs.Core.Coach.SignCheck.Checked(c, d.CardTitle, d.Cards) : null);
            // Coach talking first (coach-talks-first): the box before Coach is there, as for a session that approves. Its Send
            // signs nothing here: the start reads as changed, and the panel reads the files again.
            // Its box shows only with a way to answer, as a session has: here a send reaches nothing.
            if (page == "coach-talks-first")
            {
                CoachMode.TalkFirst = () => Task.FromResult(new Tafs.Core.Coach.StartResult(Tafs.Core.Coach.StartOutcome.Changed));
                CoachMode.Answer = (_, _) => Task.FromResult(CloudRead.Unreached(w));
            }
            CoachMode.Read = path => Task.FromResult(ContractRead(w, homeFile, path));
            // The first taf's page, its Activity from taf-activity.json beside the Home contract, its Chat from taf-conversation.json.
            // taf-item-opened: the first item of taf-items.json beside it opened once drawn (the typed items mockup's frame 3).
            if (page == "taf-item-opened") TafPage.OpenItemShot = "invoice:INV-2026-118";
            // taf-handling: what it's handling, from taf-handling.json beside the Home file, opened over the chat once its line is drawn.
            if (page == "taf-handling") TafPage.OpenHandlingShot = true;
            if (page is "taf" or "taf-item-opened" or "taf-setup" or "taf-chat" or "taf-handling" or "taf-talk" or "taf-talk-consent" or "taf-talk-call"
                    or "taf-talk-call-small" or "taf-talk-call-muted" && home?.Tafs.FirstOrDefault() is { } first)
                OpenBeside(typeof(TafPage), OpenTaf(w, first.Id, page switch { "taf-setup" => TafTab.Setup, "taf" or "taf-item-opened" => TafTab.Activity, _ => TafTab.Chat }) with
                {
                    // Its composer as a session draws it; a send says it didn't reach, as offline.
                    Send = (_, _) => Task.FromResult(CloudRead.Unreached(w)),
                    // Talk (voice F) from voice-call.json beside the Home file: on the chat, consent A asked, or the call.
                    Talk = page.StartsWith("taf-talk", StringComparison.Ordinal) ? TalkFromFiles(homeFile, page switch
                    {
                        "taf-talk-consent" => TalkScreen.Consent, "taf-talk-call" => TalkScreen.Call,
                        "taf-talk-call-small" => TalkScreen.CallSmall, "taf-talk-call-muted" => TalkScreen.CallMuted, _ => TalkScreen.Chat,
                    }) : null,
                });
            // Its Card, as KIFF draws its lines (kiff-card-lines.json), for whoever manages it.
            if (page == "taf-card" && home?.Tafs.FirstOrDefault() is { } itsCard)
            {
                mayUseCoach = true;
                OpenBeside(typeof(TafPage), OpenTaf(w, itsCard.Id, TafTab.Card) with { Manages = true });
            }
            // Files, the account's, from files-list.json and files-file.json beside the Home file: the list beside its first file.
            if (page == "files")
                OpenBeside(typeof(FilesPage), new FilesOpening(null, path => Task.FromResult(ContractRead(w, homeFile, path)), null, null,
                    _ => Task.FromResult<byte[]?>(null)));
            // Setup › Starts when or Results go to, its dial from taf-knob.json beside the Home file, as whoever manages the taf.
            // The Card tab's versions or usage, from taf-versions.json or taf-credits.json beside the Home file, as whoever manages the taf.
            if (page is "taf-versions" or "taf-usage" && home?.Tafs.FirstOrDefault() is { } carded)
                OpenBeside(typeof(TafPage), OpenTaf(w, carded.Id, TafTab.Card) with
                {
                    Manages = true, CardOn = page == "taf-versions" ? CardScreen.Versions : CardScreen.Usage,
                });
            // taf-starts-pause-sheet: Starts when with Pause every start's ⓘ sheet open over it, as tafs cloud serves it.
            if (page is "taf-starts" or "taf-starts-pause-sheet" or "taf-results" && home?.Tafs.FirstOrDefault() is { } shown)
            {
                OpenBeside(typeof(TafPage), OpenTaf(w, shown.Id, TafTab.Setup) with
                {
                    Manages = true, SetupOn = page == "taf-results" ? SetupScreen.ResultsGoTo : SetupScreen.StartsWhen,
                });
                if (page == "taf-starts-pause-sheet"
                    && ContractRead(w, homeFile, TafKnob.Path(shown.Id)).Answer is { } knobRead
                    && TafKnob.Read(knobRead)?.PauseSheet is { } pauseSheet)
                {
                    var preview = SettingSheet.Preview(pauseSheet, Root.RequestedTheme == ElementTheme.Default ? Root.ActualTheme : Root.RequestedTheme);
                    Grid.SetRowSpan((FrameworkElement)preview, 99);
                    Grid.SetColumnSpan((FrameworkElement)preview, 99);
                    Root.Children.Add(preview);
                }
            }
            // A door "From another application", from doors-api.json beside the Home file, as whoever manages the taf on a PC
            // whose passkey signs: its keys, New key and Revoke drawn; a signed change says it didn't reach, as offline.
            if (page == "taf-api-door" && home?.Tafs.FirstOrDefault() is { } doored)
                OpenBeside(typeof(TafPage), OpenTaf(w, doored.Id, TafTab.Setup) with
                {
                    Manages = true, SetupOn = SetupScreen.Door, DoorOn = "door_ord7",
                    DoorSigning = new TafDoorSigning((_, _, _, _) => Task.FromResult<CloudRead?>(CloudRead.Unreached(w)), HomeList.Api),
                });
            // The same door on a PC that doesn't approve: a press opens the window that asks its phone, waiting on it, or (-done-there)
            // refused with KIFF's word that the phone does it. Nothing is sent.
            if (page is "taf-api-door-phone" or "taf-api-door-done-there" or "taf-api-door-other-phones" && home?.Tafs.FirstOrDefault() is { } phoned)
            {
                var waiting = new Asked("ask_sample", AskStatus.Open, DateTimeOffset.UtcNow.AddMinutes(5).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture), "Pixel 9");
                var calls = new PhoneAskCalls(
                    () => Task.FromResult(page != "taf-api-door-done-there" ? new Sent(SentKind.Asked, waiting) : new Sent(SentKind.Refused, Refused: AskRefused.NotAskable, GoOn: GoOn.OnPhone)),
                    // -other-phones: it ran out, and two more phones of its person's are there to pick from, one of them new.
                    now => Task.FromResult(new Checked(CheckedKind.Now, page == "taf-api-door-other-phones" ? now with { Status = AskStatus.Expired, Others = SampleOtherPhones } : now)),
                    now => Task.FromResult(new Checked(CheckedKind.Now, now with { Status = AskStatus.Cancelled })))
                {
                    SendOn = (_, _) => Task.FromResult(new Sent(SentKind.Failed)),
                };
                OpenBeside(typeof(TafPage), OpenTaf(w, phoned.Id, TafTab.Setup) with
                {
                    Manages = true, SetupOn = SetupScreen.Door, DoorOn = "door_ord7",
                    DoorSigning = new TafDoorSigning((_, _, _, act) => AskedOfPhoneAsync(calls, act, HeldAskScreen.InHome), HomeList.Api) { OnPhone = true },
                });
            }
            // An email door's two answer settings, from doors-api.json beside the Home file (tests/fixtures/taf-door-answers), as
            // whoever manages the taf on a PC with no passkey: the one that's on can be turned off, the one that's off is the phone's.
            // taf-door-answers-sheet: the same, with Answers any proven address's ⓘ sheet open over it, as tafs cloud serves it.
            if (page is "taf-door-answers" or "taf-door-answers-sheet" && home?.Tafs.FirstOrDefault() is { } answering)
            {
                OpenBeside(typeof(TafPage), OpenTaf(w, answering.Id, TafTab.Setup) with
                {
                    Manages = true, SetupOn = SetupScreen.Door, DoorOn = "door_email",
                });
                if (page == "taf-door-answers-sheet"
                    && ContractRead(w, homeFile, TafDoors.Path(answering.Id)).Answer is { } doorsRead
                    && TafDoors.Read(doorsRead)?.Doors.FirstOrDefault(d => d.Id == "door_email") is { } emailDoor
                    && TafDoors.AnswerSettings(emailDoor).FirstOrDefault(s => s.Which == DoorAnswers.ProvenSenders)?.Sheet is { } sheet)
                {
                    var preview = SettingSheet.Preview(sheet, Root.RequestedTheme == ElementTheme.Default ? Root.ActualTheme : Root.RequestedTheme);
                    Grid.SetRowSpan((FrameworkElement)preview, 99);
                    Grid.SetColumnSpan((FrameworkElement)preview, 99);
                    Root.Children.Add(preview);
                }
            }
            // A door's mail threads on the Activity, from cases-list.json beside the Home file, as whoever manages the taf; taf-case
            // with Ben's thread open (door-case.json) on a PC whose passkey signs: Send, Edit and Reply myself drawn.
            // taf-record: Activity as the record, its Cases and Unknown senders sections from taf-sections-*.json beside the Home file.
            if (page is "taf-cases" or "taf-case" or "taf-record" && home?.Tafs.FirstOrDefault() is { } cased)
                OpenBeside(typeof(TafPage), OpenTaf(w, cased.Id, TafTab.Activity) with
                {
                    Manages = true, CaseOn = page == "taf-case" ? "c-9YSA1C_y5N-sTHfXp4-xw8" : null,
                    DoorSigning = new TafDoorSigning((_, _, _, _) => Task.FromResult<CloudRead?>(CloudRead.Unreached(w)), HomeList.Api),
                });
            // Connect apps from connect-apps.json beside the Home contract, as tafs cloud's list.
            // With planque-grants.json beside it, the account's connections too, ended with nothing confirmed.
            if (page is "connect-apps" or "connect-connections" or "connect-browsers" or "connect-new")
            {
                var grantsFile = Path.Combine(beside, "planque-grants.json");
                var calls = File.Exists(grantsFile) ? new ConnectionsCalls(
                    () => Task.FromResult(PlanqueGrants.Read(File.ReadAllBytes(grantsFile))),
                    g => home?.Tafs.FirstOrDefault(t => t.Agent == g.Request.Agent)?.Name, Manages: true,
                    (ids, _) => Task.FromResult((ids.Count, (string?)w.Get("common.not_done_unconfirmed"), false))) : null;
                // Its sign-ins and connecting too, each ending with nothing confirmed: the buttons stand as they do on a PC that approves.
                var connecting = calls is null ? null : new ConnectAppsConnecting((home?.Tafs ?? []).Select(t => (t.Id, t.Name)).ToList(),
                    (_, _, _) => Task.FromResult<((string Grant, bool NeedsKey)?, string?)>((null, w.Get("common.not_done_unconfirmed"))),
                    _ => Task.FromResult<(PlanqueGrant?, ProfileWords?, string?)>((null, null, w.Get("common.not_done_unconfirmed"))),
                    (_, _, _, _, _) => Task.FromResult(new ConnectResult(false, Why: w.Get("common.not_done_unconfirmed"))));
                Pages.Navigate(typeof(ConnectAppsPage), new ConnectAppsOpening(null, (path, _) => Task.FromResult(ContractRead(w, homeFile, path)), null,
                    calls, OpenFirst: page is "connect-connections" or "connect-new", Connecting: connecting, SigningAgain: connecting)
                {
                    // planque's Chromes from chromes.json beside the Home file; with none, none are offered.
                    Chromes = File.Exists(Path.Combine(beside, "chromes.json")) ? new(
                        () => Task.FromResult((200, PlanqueChromes.Read(System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(beside, "chromes.json"))).RootElement), (string?)null, false)),
                        _ => Task.FromResult<string?>(w.Get("common.not_done_unconfirmed")), (_, _) => Task.FromResult(((string?)null, false)), _ => Task.FromResult(((string?)null, false)), () => null) : null,
                    PairChrome = () => Task.CompletedTask, SignIn = _ => Task.FromResult<string?>(w.Get("common.not_done_unconfirmed")), Watch = _ => { },
                    OpensNew = page == "connect-new", Tab = page == "connect-browsers" ? ConnectTab.Browsers : ConnectTab.Apps,
                });
            }
        }
        else if (screenshot is null && !sample && App.Sessions.Kept() is { } session)
        {
            // Coach's thread comes through the same read, as the session; a screenshot never reads it.
            Root.Loaded += (_, _) => UseSession(session);
        }
        // No session, and not the sample: the whole window signs in (the owner's approved mockup), not the app with nothing in
        // it. A screenshot of it with --page signed-out.
        if (Tafs.Core.SignIn.SignedOut.AtLaunch(page, screenshot is not null, sample, App.Sessions.Kept() is not null) == Tafs.Core.SignIn.Opening.SignedOut)
            ShowGate(typeof(SignedOutPage));
    }

    /// <summary>The whole window, over the app: signed out, or the first pages.</summary>
    void ShowGate(Type page)
    {
        CoachMode.Close();
        Gated(true);
        Gate.Navigate(page);
        Gate.BackStack.Clear();
    }

    void HideGate()
    {
        Gated(false);
        Gate.Content = null;
    }

    /// <summary>
    /// What stands over the whole app, the sign-in or the first pages, or the app itself: never both. Covered and still there,
    /// the app was read out by Narrator, and reached with the keyboard, behind a page that hides it.
    /// </summary>
    void Gated(bool up)
    {
        Gate.Visibility = up ? Visibility.Visible : Visibility.Collapsed;
        Nav.Visibility = up ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Either way of signing in: the session taken, then the first pages, only when tafs cloud says this person hasn't seen
    /// them (<see cref="Tafs.Core.SignIn.Welcome"/>); never over the sample. Its read is sent first, before the session's other
    /// reads, so the pages never wait behind them. Without them, the app, on its Overview.
    /// </summary>
    async void Celebrate(KeptSession? kept)
    {
        // No session kept (the keyring refused): the app, as before, with no welcome to ask about.
        if (kept is null)
        {
            HideGate();
            return;
        }
        var asked = sample ? null : CloudReadAsync(kept.AccessToken, Tafs.Core.SignIn.Welcome.Path);
        // Held from before the session's own reads, so nothing of theirs is asked over the pages.
        var pages = new TaskCompletionSource();
        firstPagesLeft = pages.Task;
        UseSession(kept);
        if (asked is null)
        {
            pages.SetResult();
            return;
        }
        var taken = sessions;
        // At most Welcome.Wait on the sign-in screen; a read that timed out or came later draws none.
        CloudRead? read = null;
        try { if (await Task.WhenAny(asked, Task.Delay(Tafs.Core.SignIn.Welcome.Wait)) == asked) read = await asked; }
        catch (TaskCanceledException) { }
        switch (Tafs.Core.SignIn.Welcome.Decide(read, sameSession: taken == sessions))
        {
            case Tafs.Core.SignIn.Welcome.Next.Celebrate:
                CoachMode.Close();
                Gated(true);
                Gate.Content = FirstPagesView.Whole(Root.ActualTheme, () =>
                {
                    // Left, by either button: tafs cloud records it, so no later sign-in, here or on another device, shows
                    // them again; a POST that fails only means they may show once more. Then Coach's box.
                    HideGate();
                    Nav.SelectedItem = BrandItem;
                    _ = CloudSendAsync(kept.AccessToken, Tafs.Core.SignIn.Welcome.Path, Tafs.Core.SignIn.Welcome.SeenBody);
                    CoachMode.Open(toBox: true);
                    pages.TrySetResult();
                });
                break;
            case Tafs.Core.SignIn.Welcome.Next.App:
                HideGate();
                pages.SetResult();
                break;
            default: pages.SetResult(); break;
        }
    }

    /// <summary>Done unless the first pages are up, or still being decided: what a sign-in asks waits for it.</summary>
    Task firstPagesLeft = Task.CompletedTask;

    /// <summary>
    /// Home's list, once the window is up: the Overview's lines and Your tafs, then each taf's Last result from its runs.
    /// An answer that can't be read leaves what it would fill as it was, and with no list read yet the line says that it
    /// couldn't be. A screenshot never reads tafs cloud.
    /// </summary>
    async Task ReadHomeAsync(Func<string, Task<CloudRead>> read)
    {
        var w = App.Words;
        var reading = sessions;
        homeAskedAt = DateTimeOffset.UtcNow;
        homeAskedBy = read;
        var names = namesAsked;
        // Answered after another session began: it's the last session's, so it's dropped, as the iPad's accountGeneration.
        homesAsked++;
        CloudRead homeRead;
        try { homeRead = await read(HomeList.Path); }
        finally { homesAsked--; }
        if (reading != sessions) return;
        // A session KIFF no longer accepts (401: revoked, expired, or left by an older build): forgotten, and sign-in shows,
        // as the iPad's signed-out answer. Try again could never help it.
        if (homeRead.Status == 401)
        {
            await SessionRefusedAsync();
            return;
        }
        if (homeRead.Answer is not { } answer)
        {
            // Said quietly at the sidebar's foot, and read again a moment later (the iPad's refreshFailed).
            HomeReadFailed(read, homeRead);
            HeldNotRead(homeRead);
            RecordNotRead(homeRead.Why ?? w.Get("error.ours"));
            return;
        }
        HomeReadWent();
        foreach (var agent in names) namesAnswered[agent] = DateTimeOffset.UtcNow;
        cloudRead = read;
        homeMark.Took(answer);
        // What it couldn't read keeps what stood before, in this session alone; with nothing before it, what it did read stands.
        var unread = HomeUnread.Read(answer);
        var before = homeOf == sessions ? home : null;
        homeOf = sessions;
        bool Came(string part) => before is null || !unread.Names(part);
        var now = HomeList.Read(w, answer, TimeZoneInfo.Local);
        (NeedsYouPage.HomeUnread, homePartly) = (unread.OfNeedsYou(now.Tafs), unread.Partly(now.Tafs));
        ShowHome(unread.Over(now, before));
        // The plan at the sidebar's foot, only when it needs the person; and which tafs' connections were signed out.
        _ = ReadFootBalanceAsync(read, reading);
        _ = ReadSignedOutAsync(reading);
        // Home's steps; a list that can't be read leaves them as they were.
        if (Came("your_steps") && YourSteps.Read(answer) is { } listedNow) listedSteps = listedNow;
        ShowSteps();
        // A Card unit's requests, on Needs you and on their taf's Setup.
        TakeCardUnits(answer);
        // The tafs with a knock at their doors, on Needs you.
        ShowHeldReplies();
        // Coach's chats waiting on the person, with Home's count of all that waits; with none, this app counts what it lists.
        homeNeedsYou = NeedsYouTotal.Read(answer);
        // Needs you's one order, newest first; Home leaves it out while a part couldn't be read, and the kinds then stand as before.
        needsYouOrder = NeedsYouOrder.Read(answer);
        ShowNeedsYouOrder();
        if (Came("coach_waiting")) ReadCoachWaiting(answer);
        // A saved sign-in a taf needs the person for, on Needs you.
        if (Came("sign_ins")) ReadSignInNeeds(answer);
        // An app that signed a taf out, on Needs you.
        if (Came("reconnects")) ReadReconnects(answer);
        // The questions that ran out in the last week, on Needs you.
        ReadRanOut(answer, unread.Names("ran_out"));
        // What a taf handed the person in planque's hosted browser, on Needs you.
        ReadHands(answer, Came("your_turns"), Came("held_sends"));
        // A fill and click refused because it's closed on its Card, on Needs you.
        if (Came("refusals")) ReadRefusals(answer);
        // A run waiting on its taf's question, on Needs you.
        if (Came("replies_waiting")) ReadRepliesWaiting(answer);
        ShowHaltAll();
        OpenHaltAgain();
        _ = ReadGalleryAsync(read, reading);
        _ = ReadHomeRecipesAsync(read, reading);
        // Who manages each taf and the account's capabilities, read with the list as the iPad's refreshAccess, then every
        // taf's halt, now that tafs cloud can be read: whatever order KIFF's reads land in.
        if (App.Sessions.Kept()?.AccessToken is { } bearer) _ = AllowCoachAsync(bearer);
        var listed = home!;
        _ = ReadRecordAsync(listed, reading);
        _ = ReadHeldAsync(listed, reading, withHome: true);
        _ = ReadBriefAsync(read, reading);
        _ = ReadReadyAsync(reading);
        _ = ReadUsedByAsync(listed, reading);
    }

    /// <summary>The Record's read didn't come: with none read in this session, its page says why, never that there's nothing yet.</summary>
    void RecordNotRead(string why)
    {
        recordWhy = why;
        if (!recordRead && Pages.Content is RecordPage page) page.ShowEntries(record);
    }

    /// <summary>
    /// The Record from KIFF's activity, with each refresh of Home's list, as the iPad's <c>refresh</c>: the calls of the tafs
    /// on <paramref name="listed"/>, by each taf's agent in KIFF. A read that fails, or that KIFF answers in a way it can't
    /// read, leaves the Record as it was, as the iPad's does, and with none read yet its page says why; one that lands after
    /// another session began is dropped.
    /// </summary>
    async Task ReadRecordAsync(HomeAnswer listed, int reading)
    {
        if (kiffRead is not { } read) return;
        var answer = await read(KiffActivity.Path);
        if (reading != sessions) return;
        var w = App.Words;
        if (answer.Answer is not { } json || KiffActivity.Read(json) is not { } calls)
        {
            RecordNotRead(answer.Why ?? w.Get("error.ours"));
            return;
        }
        (recordRead, recordWhy) = (true, null);
        var tafs = listed.Tafs.Where(t => t.Agent is not null).GroupBy(t => t.Agent!).ToDictionary(g => g.Key, g => (g.First().Name, g.First().Colour));
        var lines = KiffActivity.Lines(w, calls, agent => tafs.TryGetValue(agent, out var taf) ? taf : null);
        // Drawn first, as the iPad's: what each line acted on and tafs' own events come after, and it's drawn again.
        record = TafsEvents.With(lines, recordEvents);
        if (Pages.Content is RecordPage drawn) drawn.ShowEntries(record);
        if (cloudRead is { } cloud && !sample)
        {
            // What each line acted on (kiff/tafs#167): the call refs of each taf with a line KIFF hashed a resource for, read
            // together, kept only where the value's hash is KIFF's. Best effort: a taf whose calls can't be read stays unnamed.
            var cloudIds = listed.Tafs.Where(t => t.Agent is not null).GroupBy(t => t.Agent!).ToDictionary(g => g.Key, g => g.First().Id);
            var named = lines.Where(RecordNaming.Unnamed).Select(e => e.Call!.ActorId).OfType<string>().Distinct()
                .Select(agent => cloudIds.GetValueOrDefault(agent)).OfType<string>().Distinct()
                .Select(id => cloud(RecordNaming.CallsPath(id))).ToList();
            var happened = cloud(TafsEvents.Path);
            var reads = await Task.WhenAll(named);
            if (reading != sessions) return;
            var refs = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var r in reads) if (r.Answer is { } a && RecordNaming.Refs(a) is { } found) foreach (var (key, value) in found) refs[key] = value;
            if (refs.Count > 0) lines = RecordNaming.Named(lines, refs);
            // What happened in tafs itself sits beside KIFF's calls (kiff/tafs#236, items 15 and 19); a read that fails keeps the last.
            var events = await happened;
            if (reading != sessions) return;
            if (events.Answer is { } h && TafsEvents.Read(h) is { } said)
                recordEvents = TafsEvents.Lines(w, said, listed.Tafs.Select(t => (t.Id, t.Name, t.Colour)).ToList());
        }
        record = TafsEvents.With(lines, recordEvents);
        if (Pages.Content is RecordPage page) page.ShowEntries(record);
        // The taf used last is known now: Your tafs' order can say so.
        ShowYourTafs();
    }

    /// <summary>
    /// Needs you from KIFF's held calls, with each refresh of Home's list, as the iPad's <c>refresh</c> and <c>show</c>: a
    /// plain read as the session, each hold under its taf by its agent. A read that fails, or that KIFF answers in a way it
    /// can't read, leaves the calls as they were and says so on Needs you; one that lands after another session began is dropped.
    /// </summary>
    async Task ReadHeldAsync(HomeAnswer listed, int reading, bool timed = false, bool withHome = false)
    {
        if (kiffRead is not { } read || sampleHeld) return;
        // Who answers, and who manages Cards, as the iPad's mayAnswerHolds and canManageCards: KIFF's capabilities on /v1/me.
        // The minute's own read uses those already read, and reads them again only every 15 minutes (HeldWatch.ReadsMe).
        var unread = HeldWatch.ReadsMe(timed, meReadAt, DateTimeOffset.UtcNow) ? await ReadRightsAsync(read, reading) : null;
        if (reading != sessions) return;
        var answeredBefore = answeredHere.Count;
        var asked = await read(KiffHeld.Path);
        if (reading != sessions) return;
        // Each hold on its own: one this app can't read is left out and counted, never the list.
        if (asked.Answer is not { } json || KiffHeld.ReadEach(json) is not { } each)
        {
            HeldNotRead(asked);
            return;
        }
        // Without the person's rights, the calls stand with no answers, and the page says why, with Try again.
        heldWhy = rights.IsRead ? null : unread ?? App.Words.Get("error.ours");
        // One answered here while this read was on its way is over, though KIFF said it's held as it was asked.
        var holds = HeldWatch.StillHeld(each.Holds, answeredHere.Skip(answeredBefore).Select(h => h.KiffId));
        heldUnread = each.Unread;
        var tafs = listed.Tafs.Where(t => t.Agent is not null).GroupBy(t => t.Agent!).ToDictionary(g => g.Key, g => (g.First().Name, g.First().Colour));
        // Coach's agent in KIFF (GET /v1/setup's kiff_agent), as Android's: read when a call is held under an
        // agent that's neither Coach's as known nor a listed taf's (Coach started again included), at most once in 15 minutes,
        // so a hold that stays never reads it each minute. Only Coach's install is answered from its card or by a live version.
        if (KiffHeld.NeedsCoachAgent(holds, coachAgent, tafs.ContainsKey) && cloudRead is { } cloud
            && (coachAgentReadAt is not { } readAt || DateTimeOffset.UtcNow - readAt >= TimeSpan.FromMinutes(15)))
        {
            var setup = (await cloud(Tafs.Core.Coach.CoachStart.SetupPath)).Answer;
            if (reading != sessions) return;
            // Only an answer counts: one that didn't come is asked for with the next minute's read.
            if (setup is not null) coachAgentReadAt = DateTimeOffset.UtcNow;
            if (setup is { } s && Tafs.Core.Coach.CoachStart.AgentOf(s) is { } agent) coachAgent = agent;
        }
        // A call of a taf this list hasn't, made on another device since: it takes no yes, and the list is read again for its name, which
        // draws the calls again.
        namesAsked = HeldWatch.ReadsHomeFor(KiffHeld.Unnamed(holds, coachAgent, tafs.ContainsKey), namesAnswered, DateTimeOffset.UtcNow);
        var again = namesAsked.Count > 0;
        // One that failed is tried again by itself already.
        if (again && unreachable is null && cloudRead is { } readAgain) _ = ReadHomeAsync(readAgain);
        var calls = KiffHeld.Calls(App.Words, holds, agent => tafs.TryGetValue(agent, out var taf) ? taf : null, coachAgent, reading: again);
        // KIFF's holds read: a held Record line KIFF no longer holds may now say so (the iPad's isWaiting).
        heldRead = true;
        var came = HeldWatch.Came(held.Select(h => h.KiffId), calls.Select(h => h.KiffId));
        var over = ShowHeld(calls);
        // KIFF answers again: "Did this happen?" is read too, where it couldn't be, and nobody has to press Try again.
        if (unprovenWhy is not null) _ = ReadUnprovenAsync(reading);
        // One that's over, answered on the phone say, and one that has come: its taf goes on, or waits, and Home says so of it, of what waits
        // and of the brief. Where this read came with Home's own, only for one that came after Home had answered.
        var homeIsOlder = withHome ? came && HeldWatch.HomeMissed(holds.Select(h => h.Subject), listed.Tafs) : over || came;
        if (homeIsOlder && !again && cloudRead is { } goesOn) _ = ReadHomeAsync(goesOn);
        // A taf with a call waiting comes first.
        ShowYourTafs();
        // A hold KIFF has held since the last read gets its notification, as the iPad's hold alert, only for someone who
        // answers held calls (canAnswerHolds) and turned alerts on for this account (Account › Alerts); one no longer held
        // loses its notification (removeAlerts(forHold:)).
        Toasts.Remove(HoldToast.Gone(notified, calls));
        var alerts = Alerts.Prefs;
        if (rights.AnswersHolds && App.Sessions.Kept()?.Tenant is { } tenant && alerts.IsOn(tenant))
            foreach (var fresh in HoldToast.New(notified, calls, DateTimeOffset.UtcNow))
                if (HoldToast.Lines(App.Words, fresh, TimeZoneInfo.Local, Toasts.Locked()) is { } lines) Toasts.Show(lines, alerts.Sound);
        notified = calls.Where(c => c.KiffId is not null).Select(c => c.KiffId!).ToHashSet();
    }

    /// <summary>
    /// What this person may do on the account, from <c>GET /v1/me</c>. A read that fails keeps what was read before, and the next look
    /// reads again.
    /// </summary>
    /// <returns>Why they weren't read; null when they were.</returns>
    async Task<string?> ReadRightsAsync(Func<string, Task<CloudRead>> read, int reading)
    {
        var me = await read(Tafs.Core.Coach.CoachAccess.MePath);
        if (reading != sessions || KeepRights(me.Answer)) return null;
        return me.Why ?? App.Words.Get("error.ours");
    }

    /// <summary>The rights in KIFF's answer, kept for this session; an answer that isn't the account's leaves them as they were.</summary>
    bool KeepRights(System.Text.Json.JsonElement? answer)
    {
        if (Tafs.Core.Account.Rights.Of(answer) is not { } said) return false;
        var first = !rights.IsRead;
        (rights, meReadAt) = (said, DateTimeOffset.UtcNow);
        // What was drawn without them is drawn again: a step's answers, Dismiss and the alerts card.
        if (first)
        {
            ShowSteps();
            ShowCardUnits();
            ShowAlertsCard();
        }
        return true;
    }

    /// <summary>The held calls weren't read: those read before stay, and Needs you says so.</summary>
    void HeldNotRead(CloudRead failed)
    {
        if (sampleHeld) return;
        heldWhy = failed.Why ?? App.Words.Get("error.ours");
        ShowHeld(held);
    }

    /// <summary>
    /// A hold's notification was clicked, as the iPad's <c>PushDelegate.open</c>: the window comes forward, and Needs you
    /// opens with that hold's card in view. A hold no longer held just opens Needs you.
    /// </summary>
    internal void OpenHold(string hold)
    {
        requestedHold = hold;
        Activate();
        // The hold's card is in Needs you, under the brief when there is one.
        needsYouUnderBrief = true;
        if (needsYouRow is { } row)
        {
            if (ReferenceEquals(Nav.SelectedItem, row) && Pages.Content is not NeedsYouPage) ShowNeedsYou();
            Nav.SelectedItem = row;
        }
        ShowRequestedHold();
        // Not listed yet: KIFF is read again, as the iPad's onHoldAlert. Before sign-in, the first read brings it.
        if (requestedHold is not null && home is { } listed && kiffRead is not null) _ = ReadHeldAsync(listed, sessions);
    }

    /// <summary>Needs you from a taf's running list: at the hold's card when one is named, else at its top, under the brief.</summary>
    internal void OpenNeedsYouAt(string? hold)
    {
        if (hold is not null)
        {
            OpenHold(hold);
            return;
        }
        needsYouUnderBrief = true;
        if (needsYouRow is { } row)
        {
            if (ReferenceEquals(Nav.SelectedItem, row) && Pages.Content is not NeedsYouPage) ShowNeedsYou();
            Nav.SelectedItem = row;
        }
    }

    /// <summary>The requested hold's card brought into view, once Needs you lists it; then it's forgotten.</summary>
    void ShowRequestedHold()
    {
        if (requestedHold is { } hold && Pages.Content is NeedsYouPage page && page.ShowHold(hold)) requestedHold = null;
    }

    /// <summary>
    /// "Did this happen?" read from KIFF when Needs you opens, as the iPad's <c>loadUnproven</c>: only for someone who answers
    /// held calls (KIFF's <c>holds.answer</c>, from <c>GET /v1/me</c>), a plain read as the session. A read that fails keeps
    /// the list; one that lands after another session began is dropped.
    /// </summary>
    async Task ReadUnprovenAsync(int reading)
    {
        if (kiffRead is not { } read || sampleHeld) return;
        // Read into locals first: an answer from an earlier session never replaces this one's, as the iPad's accountGeneration.
        var unread = await ReadRightsAsync(read, reading);
        if (reading != sessions) return;
        ShowHeld(held);
        var said = rights.AnswersHolds ? await read(DidThisHappen.Path) : null;
        if (reading != sessions) return;
        if (said?.Answer is { } json && DidThisHappen.Read(json) is { } calls) (unproven, unprovenWhy) = (calls, null);
        else if (said is null) unprovenWhy = rights.IsRead ? null : unread ?? App.Words.Get("error.ours");
        else unprovenWhy = said.Why ?? App.Words.Get("error.ours");
        ShowHeld(held);
        if (Pages.Content is NeedsYouPage page) page.ShowUnproven(unproven, rights.AnswersHolds);
        if (reading == sessions) ShowSteps();
        // Dismiss follows whether this person answers the account's holds, as KIFF says once read.
        if (reading == sessions) ShowCardUnits();
        // Whether this person answers holds is now known: the alerts card follows it.
        if (reading == sessions) ShowAlertsCard();
    }

    /// <summary>How this PC answers the held calls now: none signed out or for the sample.</summary>
    HeldAnswering HeldAnsweringNow()
    {
        if (sampleHeld || App.Sessions.Kept() is not { } session) return HeldAnswering.None;
        var hasKey = TpmKey.Exists(session.KeyName);
        return new(rights.IsRead ? rights.AnswersHolds : null, call => HeldAnswers.CanAnswer(call, session.Tenant, hasKey), HeldAnswers.Approves(session.Mode, session.PasskeyId),
            rights.ManagesCards, lastingRefusals, sendingHolds, call => HoldAllow.Offers(call, rights.Listed, rights.ManagesCards, TafOf(call)),
            call => mayUseCoach && HomeTafOf(call) is { } taf && Manages(taf),
            // The phone asked instead, only while this PC can't approve and its session may ask (KIFF's approved_by phone).
            Tafs.Core.Kiff.Asks.MayAsk(session) && hasKey
                ? (Func<HeldCall, Tafs.Core.Kiff.HeldAsk?>)(call => call.KiffId is { } id && heldAsks.TryGetValue(id, out var ask) ? ask.State : null)
                : null, session.Mode.AsksPhone()) { SendOn = SendOnAsync };
    }

    /// <summary>The held call's taf on Home, by its agent; none for one no taf has.</summary>
    Tafs.Core.Home.HomeTaf? HomeTafOf(HeldCall call) => call.Agent is { } agent ? home?.Tafs.FirstOrDefault(t => t.Agent == agent) : null;

    /// <summary>The held call's taf in tafs cloud, by its agent, as the iPad's <c>cloudTaf(for:)</c>: none for one no taf has.</summary>
    string? TafOf(HeldCall call) =>
        call.Agent is { } agent ? home?.Tafs.FirstOrDefault(t => t.Agent == agent)?.Id : null;

    /// <summary>
    /// "Allow this from now on" on a held call, as the iPad's <c>openAllow</c>, <c>loadAllow</c> and <c>confirmAllow</c>: tafs
    /// cloud's offer made on the tap, KIFF's draft read by this PC, and one Windows Hello, this PC's passkey asserting the
    /// draft's confirm itself (with the held call when the switch is on). A sign-out meanwhile closes the sheet; taken, Needs
    /// you and Home read again.
    /// </summary>
    async Task OpenAllowAsync(HeldCall call)
    {
        var w = App.Words;
        if (sampleHeld || App.Sessions.Kept() is not { } session || call.KiffId is null) return;
        var reading = sessions;
        var bearer = session.AccessToken;
        var taf = TafOf(call);
        var callWent = false;
        var calls = new AllowCalls(
            async round =>
            {
                if (taf is null) return (null, w.Get("needs_you.answer_not_taken"), false);
                var (read, why) = await HoldAllow.ReadAsync(w, taf, call, round,
                    async (path, body) =>
                    {
                        try { return await CloudSendAsync(bearer, path, body); }
                        catch (TaskCanceledException) { return CloudRead.Unreached(w); }
                    },
                    async path =>
                    {
                        // KIFF's draft; its refusal in the app's plain words (a 401 is signed out), as the iPad's kiff.draft(id:) and PlainError.
                        try
                        {
                            var (status, answer) = await KiffHttp.GetAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, path), bearer, w.Language);
                            return status is >= 200 and <= 299 ? Answered(w, status, answer)
                                : new CloudRead(null, Tafs.Core.Kiff.KiffErrors.Words(w, status), status);
                        }
                        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException) { return CloudRead.Unreached(w); }
                    },
                    () => reading == sessions);
                return (read, why, reading != sessions);
            },
            async (sheet, body) =>
            {
                var confirmed = await HoldAllow.ConfirmAsync(w, sheet.Draft!.Id, body,
                    (path, signed) =>
                    {
                        using var _ = HelloAct.Naming(w.Get("needs_you.allow_title"));
                        return HoldAllow.SignConfirmAsync(session,
                            session.PasskeyId is { } id ? new PasskeyApprover(new NamedHello(), KiffSigning.FromBase64Url(id), Features.WindowsPasskeyApprovals) : null,
                            path, signed, SigningTime.Next(DateTimeOffset.UtcNow));
                    },
                    (path, signed, signature) => KiffHttp.PostAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, path), signed, bearer, w.Language, signature: signature),
                    () => reading == sessions, SessionStore.Why);
                // The Card changed, and with the switch on the call went: Needs you and Home read again.
                if (confirmed.Done && cloudRead is { } again) _ = ReadHomeAsync(again);
                if (confirmed.Done && HoldAllow.SendsHeld(body)) callWent = true;
                return confirmed;
            },
            HeldAnswers.Approves(session.Mode, session.PasskeyId), session.Mode.AsksPhone(), OpenPairing);
        await AllowDialog.ShowAsync(Root.XamlRoot, Root.ActualTheme, call, calls);
        // The call went with the Card: the run that paused on it goes on now, and from Needs you back to the chat that asked,
        // as after Approve once. Once the sheet has closed, so nothing moves under it.
        if (callWent && reading == sessions && taf is not null && call.KiffId is { } hold)
            await GoOnAsync(bearer, taf, hold, call.Summary, fromNeedsYou: true, reading);
    }

    /// <summary>
    /// An answer to a held call, as the iPad's <c>answer(_:with:)</c>: approving once or extra room with a fresh Windows Hello
    /// passkey assertion over KIFF's <c>kiff.answer.v1</c>; refusing, with a next step or not, confirmed with Windows Hello and
    /// signed by the session's device key. Taken, the call leaves Needs you and Home is read again; not taken, why shows
    /// at the top and a lasting refusal stays with the call. A sign-out meanwhile ends it quietly.
    /// </summary>
    async Task AnswerHeldAsync(HeldCall call, HeldAnswer answer, bool installed = false, bool fromNeedsYou = false)
    {
        var w = App.Words;
        if (App.Sessions.Kept() is not { } session || sampleHeld || call.KiffId is not { } id || sendingHolds.Contains(id)) return;
        if (!held.Any(h => h.KiffId == id)) return;
        if (!HeldAnswers.CanAnswer(call, session.Tenant, TpmKey.Exists(session.KeyName)))
        {
            needsYouError = w.Get(TpmKey.Exists(session.KeyName) ? "needs_you.answer_in_kiff" : "needs_you.sign_in_again_to_answer");
            ShowSteps();
            return;
        }
        var reading = sessions;
        var bearer = session.AccessToken;
        sendingHolds.Add(id);
        needsYouError = null;
        ShowHeld(held);
        ShowSteps();
        var hello = new NamedHello();
        var credential = session.PasskeyId is { } passkeyId ? KiffSigning.FromBase64Url(passkeyId) : null;
        // Windows Hello names the call: its taf and what it asks, as Needs you shows it.
        using var named = HelloAct.Naming(call.Taf + " · " + call.Summary);
        var answered = await HeldAnswers.AnswerAsync(w, call, answer, session.Tenant, session.Mode, session.PasskeyId,
            // The device key's answer asks for the person first, as the iPad's signer.sign(message, reason:).
            ConfirmStepAsync,
            message => credential is null
                ? Task.FromException<System.Text.Json.Nodes.JsonObject>(new PasskeyRefusedException("this PC has no passkey"))
                : HeldAnswers.PasskeyAsync(message, credential,
                    clientData => hello.GetAssertionAsync(PasskeyApprover.RpId, credential, clientData, CancellationToken.None)),
            async message =>
            {
                using var key = TpmKey.Open(session.KeyName);
                return Convert.ToBase64String(await key.SignDerAsync(message));
            },
            async (path, body) =>
            {
                try { return await KiffHttp.PostAsync(path, body, bearer: bearer); }
                catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException) { return (0, ""); }
            },
            () => SigningTime.Next(DateTimeOffset.UtcNow), () => reading == sessions, installed);
        if (answered.Stopped || reading != sessions) return;
        sendingHolds.Remove(id);
        if (answered.Taken)
        {
            // Answered here: its Record line isn't "nothing sent" while KIFF's record catches up (the iPad's withDecisions).
            answeredHere.AddRange(held.Where(h => h.KiffId == id));
            ShowHeld(held.Where(h => h.KiffId != id).ToList());
            // Home read again at once, so every count that included the call drops with it within a round trip, not after
            // the run's "go on" below: the count stays tafs cloud's, and the app never subtracts from it.
            var reread = cloudRead is { } read ? ReadHomeAsync(read) : Task.CompletedTask;
            // The paused run asked to go on now, as the iPad's continueHeld (kiff/tafs#206), by its taf's id in tafs cloud: a run
            // that had already ended says so on Needs you, in tafs cloud's words; one KIFF's alert already continued says nothing
            // (HeldContinue).
            if (call.Agent is { } agent && home?.Tafs.FirstOrDefault(t => t.Agent == agent) is { } taf)
            {
                await GoOnAsync(bearer, taf.Id, id, call.Summary, fromNeedsYou, reading);
                if (reading != sessions) return;
            }
            await reread;
            return;
        }
        needsYouError = answered.Why;
        if (answered.Lasting is { } code) lastingRefusals[id] = code;
        ShowHeld(held);
        ShowSteps();
    }

    /// <summary>
    /// The paused run asked to go on now, as the iPad's continueHeld (kiff/tafs#206), by its taf's id in tafs cloud: a run that
    /// had already ended says so on Needs you, in tafs cloud's words; one KIFF's alert already continued says nothing
    /// (HeldContinue). Gone on, from Needs you, back to the chat that asked when tafs cloud names it, on the call's own taf.
    /// </summary>
    async Task GoOnAsync(string bearer, string taf, string hold, string summary, bool fromNeedsYou, int reading)
    {
        var went = await CloudSendAsync(bearer, HeldContinue.Path(taf, hold), "{}"u8.ToArray());
        if (reading != sessions) return;
        if (HeldContinue.Said(App.Words, summary, went) is { } said)
        {
            needsYouError = said;
            ShowSteps();
        }
        else if (fromNeedsYou && HeldContinue.BackTo(went, taf) is { } chat) BackToChat(chat);
    }

    /// <summary>
    /// Back to the chat that asked, once an answer given on Needs you went, as the iPad: the taf's page on its chat. Only while
    /// Needs you is still shown (someone who moved on during the round trip stays where they went), and only for a taf Home
    /// lists, never the sample's.
    /// </summary>
    void BackToChat(string taf)
    {
        if (Pages.Content is NeedsYouPage && home?.Tafs.Any(t => t.Id == taf) == true) OpenBeside(typeof(TafPage), OpenTaf(App.Words, taf));
    }

    /// <summary>The alerts card on Needs you, for this account while its alerts are off here (<see cref="AlertsScreen.Offers"/>).</summary>
    void ShowAlertsCard()
    {
        if (Pages.Content is not NeedsYouPage page) return;
        var session = App.Sessions.Kept();
        var offers = session is not null && AlertsScreen.Offers(!sampleHeld, TpmKey.Exists(session.KeyName), rights.AnswersHolds,
            Alerts.Prefs.IsOn(session.Tenant) && Toasts.Allowed);
        page.ShowAlertsCard(offers ? session!.Tenant : null);
    }

    /// <summary>Whether this PC can answer a step: the session's device key, and someone who answers the account's holds.</summary>
    bool CanAnswerSteps(KeptSession? session) =>
        YourSteps.CanAnswer(session is not null && !sampleHeld, rights.AnswersHolds, session?.Tenant, session is not null && TpmKey.Exists(session.KeyName));

    /// <summary>
    /// Files on tafs cloud as this session (docs/files.md), the account's or one taf's, in KIFF mode only: none signed out or
    /// over the sample. Delete now is tafs cloud's change as this session.
    /// </summary>
    FilesOpening? FilesOpeningFor(string? taf) =>
        sample || cloudRead is not { } read ? null : new(taf, read, cloudChange, kiffAccount?.TimeZone, FetchFileAsync);

    /// <summary>
    /// A file's bytes from the URL tafs cloud gives for a minute, as the iPad's ephemeral session: nothing cached on disk, no
    /// bearer sent (the URL carries its own signature), at most what a sent file may weigh; none on any failure.
    /// </summary>
    static async Task<byte[]?> FetchFileAsync(Uri url)
    {
        return await Tafs.Core.Files.DeliveredFiles.ReadBareAsync(FileFetch, url, Tafs.Core.Coach.Attachments.MostDownloaded);
    }

    /// <summary>
    /// A picture preview's bytes from the URL tafs cloud's answer gives for a minute, read as a file is (nothing cached, no bearer,
    /// no redirect), but never more than a picture may weigh (<see cref="Tafs.Core.Taf.TafItems.PreviewMostBytes"/>); none on any
    /// failure, so its words stand for it.
    /// </summary>
    static async Task<byte[]?> FetchPictureAsync(Uri url)
    {
        return await Tafs.Core.Files.DeliveredFiles.ReadBareAsync(FileFetch, url, Tafs.Core.Taf.TafItems.PreviewMostBytes);
    }

    static readonly HttpClient FileFetch = new(Tafs.Core.Account.AppBuild.Handler(new SocketsHttpHandler { AllowAutoRedirect = false })) { Timeout = TimeSpan.FromSeconds(60) };

    /// <summary>
    /// Your step on a taf's page, as the iPad's <c>canAnswer(step:)</c> and <c>yourStep(_:)</c>: Home's step when listed, answered
    /// through <see cref="AnswerStepAsync"/>; Windows Hello asked about once a step shows, as on Needs you.
    /// </summary>
    TafSteps TafStepsFor() => new(
        handoff => listedSteps.FirstOrDefault(s => s.Handoff == handoff),
        answeredSteps.Contains,
        () =>
        {
            if (!helloChecked) _ = CheckHelloAsync();
            return CanAnswerSteps(App.Sessions.Kept());
        },
        answeringSteps.Contains,
        () => HelloState.Readiness,
        (step, done) => _ = AnswerStepAsync(step, done),
        () => _ = CheckHelloAsync(),
        handoff => stepRefusal is { } refused && refused.Handoff == handoff ? refused.Why : null);

    /// <summary>The steps drawn again on Needs you when open, or on a taf's page, as the iPad's <c>showSteps</c>.</summary>
    void ShowSteps()
    {
        if (Pages.Content is TafPage tafPage) tafPage.StepsChanged();
        steps = YourSteps.Shown(listedSteps, answeredSteps);
        if (Pages.Content is NeedsYouPage page)
        {
            page.ShowSteps(steps, CanAnswerSteps(App.Sessions.Kept()), answeringSteps, HelloState.Readiness);
            page.ShowError(needsYouError);
            // Asked once there's a step this PC answers, and again on Check again: never before it's needed.
            if (steps.Count > 0 && !helloChecked) _ = CheckHelloAsync();
        }
    }

    bool helloChecked;

    /// <summary>
    /// Asks Windows whether Hello can confirm here (<see cref="HelloState.CheckAsync"/>), as the iPad's <c>ApprovalReadiness</c>
    /// reads LocalAuthentication; every approval's gate and Your step follow it.
    /// </summary>
    async Task CheckHelloAsync()
    {
        helloChecked = true;
        await HelloState.CheckAsync();
    }

    /// <summary>
    /// Done or Skip on a step, as the iPad's <c>answerYourStep</c>: the hand-off read from KIFF, confirmed with Windows Hello in
    /// tafs cloud's words, signed with the session's device key over <c>kiff.handoff.v1</c>, and posted. Answered or ended, it
    /// leaves the list; answered, Home is read again. Not answered, it stays with why. A sign-out meanwhile ends it quietly.
    /// </summary>
    async Task AnswerStepAsync(YourStep step, bool done, bool fromNeedsYou = false)
    {
        var w = App.Words;
        var session = App.Sessions.Kept();
        if (session is null || sampleHeld || answeringSteps.Contains(step.Handoff) || answeredSteps.Contains(step.Handoff)) return;
        if (!CanAnswerSteps(session))
        {
            needsYouError = w.Get(TpmKey.Exists(session.KeyName) ? "needs_you.answer_in_kiff" : "needs_you.sign_in_again_to_answer");
            stepRefusal = (step.Handoff, needsYouError);
            ShowSteps();
            return;
        }
        var reading = sessions;
        var bearer = session.AccessToken;
        answeringSteps.Add(step.Handoff);
        needsYouError = null;
        ShowSteps();
        var (outcome, why) = await YourSteps.AnswerAsync(w, step, done, session.Tenant,
            async path =>
            {
                try { return await KiffHttp.GetAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, path), bearer, w.Language); }
                catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException) { return (0, ""); }
            },
            ConfirmStepAsync,
            async message =>
            {
                using var key = TpmKey.Open(session.KeyName);
                return Convert.ToBase64String(await key.SignDerAsync(message));
            },
            async (path, body) =>
            {
                try { return await KiffHttp.PostAsync(path, body, bearer: bearer); }
                catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException) { return (0, ""); }
            },
            () => SigningTime.Next(DateTimeOffset.UtcNow), () => reading == sessions);
        if (outcome == StepAnswered.Stopped || reading != sessions) return;
        answeringSteps.Remove(step.Handoff);
        needsYouError = why;
        stepRefusal = why is null ? null : (step.Handoff, why);
        if (outcome is StepAnswered.Answered or StepAnswered.Ended) answeredSteps.Add(step.Handoff);
        ShowSteps();
        // On a taf's page, its work read again, as the iPad's onTaf: the request's line comes back as tafs cloud now says it.
        if (outcome is StepAnswered.Answered or StepAnswered.Ended && Pages.Content is TafPage tafPage) tafPage.StepAnswered();
        // Answered on Needs you: back to the chat that asked, when Home named it (the step's session).
        if (outcome == StepAnswered.Answered && fromNeedsYou && YourSteps.AskedIn(step) is { } asked) BackToChat(asked);
        // The lists read again, as the iPad's refresh once KIFF took the answer, and for a step that ended meanwhile too:
        // it leaves the list, so Home's count follows it at once.
        if (outcome is StepAnswered.Answered or StepAnswered.Ended && cloudRead is { } read) await ReadHomeAsync(read);
    }

    /// <summary>
    /// The person's confirmation before the device key signs, as the iPad's <c>deviceOwnerAuthentication</c>: Windows Hello
    /// (a face, a fingerprint or the PIN) over this window, with the prompt. Closed is cancelled; Hello not set up, or
    /// anything else, isn't confirmed.
    /// </summary>
    /// <summary>
    /// Raise the limit and Decline, the device key's alone, as <see cref="DeviceSigning"/>: the request made once, at a new
    /// <c>signed_at</c>, then Windows Hello's passkey (named for the act) over it, checked against the passkey's public key kept
    /// at pairing, then this session's TPM key, then KIFF. None for a session that can't: no passkey kept with its public key,
    /// or no TPM key (it was paired before the key was kept, or signs in another way); its page says to approve elsewhere.
    /// </summary>
    static Func<string, Func<string, string, DeviceSignedRequest?>, Task<DeviceSent?>>? DeviceSigner(KeptSession session, Func<bool> current)
    {
        if (session.Mode != ApprovalMode.Passkey || session.PasskeyId is not { } id || session.PasskeyKey is not { } spki || !TpmKey.Exists(session.KeyName))
            return null;
        return async (act, build) =>
        {
            if (build(session.Tenant, SigningTime.Next(DateTimeOffset.UtcNow)) is not { } request) return null;
            using var named = HelloAct.Naming(act);
            return await DeviceSigning.SendAsync(request, new NamedHello(), KiffSigning.FromBase64Url(id), KiffSigning.FromBase64Url(spki),
                async message =>
                {
                    using var key = TpmKey.Open(session.KeyName);
                    return await key.SignDerAsync(message);
                },
                (r, header) => KiffHttp.SignedChangeAsync(new HttpMethod(r.Method), new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, r.Path), r.Body,
                    session.AccessToken, App.Words.Language, ("KIFF-Device-Signature", header)),
                () => DateTimeOffset.UtcNow, current);
        };
    }

    /// <summary>
    /// Decline on a PC with no passkey: it turns a request down and gives nothing, so KIFF takes this session's device key alone.
    /// Asked by Windows Hello where this PC has it, else by the sheet's own Decline. None where <see cref="DeviceSigner"/> signs, or with no key.
    /// </summary>
    static Func<string, Func<string, string, DeviceSignedRequest?>, Task<DeviceSent?>>? DeclineSigner(KeptSession session, Func<bool> current) =>
        HeldAnswers.Approves(session.Mode, session.PasskeyId) || !TpmKey.Exists(session.KeyName) ? null
        : (act, build) => DeviceSigning.DeclineAsync(act, ConfirmHere(session, SaidInItsSheet), () => build(session.Tenant, SigningTime.Next(DateTimeOffset.UtcNow)),
            async message =>
            {
                using var key = TpmKey.Open(session.KeyName);
                return await key.SignDerAsync(message);
            },
            (r, header) => KiffHttp.SignedChangeAsync(new HttpMethod(r.Method), new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, r.Path), r.Body,
                session.AccessToken, App.Words.Language, ("KIFF-Device-Signature", header)), current);

    /// <summary>
    /// Asked before this session's device key signs an act by itself (<see cref="DeviceConfirm"/>): Windows Hello, or, on a PC with
    /// none and a session that approves nothing here, the act's own words with Continue and Cancel, Cancel the one Enter presses.
    /// </summary>
    /// <param name="inWords">How the act's words are asked: a question of its own, or, where the act's own sheet is open and its button was
    /// just pressed, that sheet's answer (<see cref="SaidInItsSheet"/>): a window shows one question at a time.</param>
    static Func<string, Task<StepConfirmed>> ConfirmHere(KeptSession session, Func<string, Task<StepConfirmed>> inWords) => async prompt =>
    {
        await HelloState.CheckAsync();
        return await DeviceConfirm.AskAsync(HeldAnswers.Approves(session.Mode, session.PasskeyId), HelloState.Readiness, prompt, ConfirmStepAsync, inWords);
    };

    /// <summary>The words of an act whose own sheet is open and has just had its button pressed: said there, and answered.</summary>
    static Task<StepConfirmed> SaidInItsSheet(string prompt) => Task.FromResult(StepConfirmed.Yes);

    async Task<StepConfirmed> ConfirmInWordsAsync(string prompt)
    {
        if (Content?.XamlRoot is not { } root) return StepConfirmed.Failed;
        var ask = new ContentDialog
        {
            XamlRoot = root, Title = prompt, PrimaryButtonText = App.Words.Get("common.continue"), CloseButtonText = App.Words.Get("common.cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        try { return await ask.ShowAsync() == ContentDialogResult.Primary ? StepConfirmed.Yes : StepConfirmed.Cancelled; }
        catch (System.Runtime.InteropServices.COMException) { return StepConfirmed.Failed; } // another question is open: nothing was asked
    }

    static async Task<StepConfirmed> ConfirmStepAsync(string prompt)
    {
        if (NamedHello.First is { } first && !await first()) return StepConfirmed.Cancelled;
        try
        {
            var result = await Windows.Security.Credentials.UI.UserConsentVerifierInterop.RequestVerificationForWindowAsync(App.WindowHandle, prompt);
            return result switch
            {
                Windows.Security.Credentials.UI.UserConsentVerificationResult.Verified => StepConfirmed.Yes,
                Windows.Security.Credentials.UI.UserConsentVerificationResult.Canceled => StepConfirmed.Cancelled,
                _ => StepConfirmed.Failed,
            };
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            return StepConfirmed.Failed;
        }
    }

    /// <summary>Reads KIFF's held calls again just after the next of them ends, so it leaves then and not at the minute's read.</summary>
    Microsoft.UI.Dispatching.DispatcherQueueTimer? heldEnd;

    /// <summary>The held calls drawn again: NEEDS YOU in the sidebar, Needs you's count, and Needs you or the Overview when open.</summary>
    bool ShowHeld(IReadOnlyList<HeldCall> calls)
    {
        var w = App.Words;
        // What KIFF holds, as it lists it: one past its time leaves when KIFF stops listing it, read again just after its end (NextEnd).
        var now = DateTimeOffset.UtcNow;
        held = calls;
        heldEnd ??= DispatcherQueue.CreateTimer();
        heldEnd.Stop();
        if (NeedsYouScreen.NextEnd(held, now) is { } end)
        {
            heldEnd.Interval = end - now;
            heldEnd.IsRepeating = false;
            heldEnd.Tick -= HeldEnded;
            heldEnd.Tick += HeldEnded;
            heldEnd.Start();
        }
        var over = HeldCallsInBrief(calls);
        if (Pages.Content is RecordPage recordShown) recordShown.ShowEntries(record);
        NeedsYouPage.Answering = HeldAnsweringNow();
        AddHeldCalls(w);
        if (needsYouRow is { } row) ShowCount(row, w, NeedsYouTitle);
        if (Pages.Content is NeedsYouPage page) page.Show(held, heldUnread, HeldAsRead);
        ShowRequestedHold();
        if (Pages.Content is OverviewPage overview) overview.ShowHeld(held, NeedsYouRest());
        if (Pages.Content is TafPage tafPage) tafPage.ShowHeldBeside();
        return over;
    }

    void HeldEnded(Microsoft.UI.Dispatching.DispatcherQueueTimer timer, object _)
    {
        if (home is { } listed && kiffRead is not null) _ = ReadHeldAsync(listed, sessions, timed: true);
    }

    /// <summary>
    /// A read from tafs cloud as the session: its answer on a 2xx, else why not in the person's words, as the iPad's
    /// <c>TafsCloud.send</c>. Bodies are never logged.
    /// </summary>
    static async Task<CloudRead> CloudReadAsync(string bearer, string path, string? proof = null) =>
        await ReadAsync(new Uri(HomeList.Api, path), bearer, proof);

    /// <summary>A read of tafs cloud as the session, answered as <see cref="CloudRead"/>.</summary>
    static async Task<CloudRead> ReadAsync(Uri url, string bearer, string? proof = null)
    {
        var w = App.Words;
        int status;
        string body;
        try { (status, body) = await KiffHttp.GetAsync(url, bearer, w.Language, deviceSignature: proof); }
        catch (System.Net.Http.HttpRequestException) { return CloudRead.Unreached(w); }
        return Answered(w, status, body);
    }

    /// <summary>Which session Home and Coach read as: each sign-in moves it on, so a read that lands after it is dropped.</summary>
    /// <summary>
    /// Which tafs this person manages, by agent (KIFF's <c>GET /v1/me/access</c>). None until read, which shows no halt of a taf's.
    /// </summary>
    IReadOnlyDictionary<string, bool>? manage;

    /// <summary>Which tafs, by agent, this person may use, so their chat is theirs to send in (Coach's ask_taf).</summary>
    IReadOnlyDictionary<string, bool>? uses;

    /// <summary>Every taf's halt, as last read, and its row in the sidebar (the iPad's <c>haltAllRow</c>).</summary>
    Halt accountHalt = Halt.Running;
    NavigationViewItem? haltAllRow;

    /// <summary>A halt sent to tafs cloud as the session: none signed out.</summary>
    Func<string, Task<CloudRead>>? haltSend;
    /// <summary>A POST to tafs cloud as the session, with its body: writing to a taf and Stop.</summary>
    Func<string, byte[], Task<CloudRead>>? cloudSend;
    /// <summary>A POST to tafs cloud as the session whose answer streams: a message to a taf.</summary>
    TafStream? cloudStream;
    TafResumeStream? cloudResume;
    /// <summary>A change to a taf as the session (Setup's dial: a follow-up removed, every start paused, tafs' places set); none signed out.</summary>
    Func<HttpMethod, string, byte[]?, Task<CloudRead>>? cloudChange;

    /// <summary>
    /// A post to tafs cloud as the session, its status and body as they came (Talk's, whose refusals it reads itself); cancelled
    /// by its token (a call's start, at <c>VoiceStart.Within</c>), which reads as not reached.
    /// </summary>
    Func<string, string, CancellationToken, Task<(int Status, string Body)>>? cloudPost;

    int sessions;

    /// <summary>
    /// As the iPad's <c>AppModel.useSession</c>, at launch with a kept session and after each sign-in or pairing: Home and
    /// Coach read (and Coach answers) as this session from now on. What the last one read goes first: Home's list, the
    /// pages' reads (with Setup's proof, signed with this session's key), this device's id, Coach's thread and whether it may
    /// answer. Each sign-in and pairing keeps its session before it says so, so this reads the one just kept.
    /// </summary>
    void UseSession(KeptSession session)
    {
        var bearer = session.AccessToken;
        ForgetSession();
        cloudReadWithProof = (path, proof) => CloudReadAsync(bearer, path, proof);
        setupProof = () => SetupProofAsync(session);
        kiffRead = path => KiffReadAsync(bearer, path);
        _ = ReadKiffAccountAsync(sessions);
        // Plan & usage as the session: tafs cloud's balance and credits, KIFF's usage, asking and withdrawing; raising the limit
        // and declining are signed by this session's TPM key after Windows Hello's passkey (DeviceSigner), and declining on a PC with
        // no passkey by that key alone (DeclineSigner); billing.manage as KIFF says.
        var usageFor = sessions;
        UsagePage.Calls = new UsageCalls(
            path => CloudReadAsync(bearer, path),
            path => KiffReadAsync(bearer, path),
            async (path, body) =>
            {
                try { var (status, answer) = await KiffHttp.PostAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, path), body, bearer, App.Words.Language); return Answered(App.Words, status, answer); }
                catch (System.Net.Http.HttpRequestException) { return CloudRead.Unreached(App.Words); }
            },
            DeviceSigner(session, () => usageFor == sessions), DeclineSigner(session, () => usageFor == sessions),
            async () => Tafs.Core.Coach.CoachAccess.Capabilities((await KiffReadAsync(bearer, Tafs.Core.Coach.CoachAccess.MePath)).Answer)?.Contains("billing.manage") == true,
            async (path, body) =>
            {
                try { return await KiffHttp.PostAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, path), body, bearer, App.Words.Language); }
                catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException) { return (0, ""); }
            });
        ReceiptSheet.Read = path => KiffBytesAsync(bearer, path);
        // The pictures a paired Chrome kept before a step (the iPad's ChromeShotView): planque's safe routes, signed by this PC's
        // device key, no session token; none signed out.
        if (App.Sessions.Kept() is { } shotsFor)
        {
            ReceiptSheet.Shots = async operation =>
            {
                var (status, body) = await PlanqueDeviceSendAsync(shotsFor, HttpMethod.Get, Tafs.Core.Kiff.ChromeShots.ListPath(shotsFor.Tenant, operation));
                return Tafs.Core.Kiff.ChromeShots.ReadList(status, body);
            };
            ReceiptSheet.Shot = async step =>
            {
                var (status, body) = await PlanqueDeviceSendAsync(shotsFor, HttpMethod.Get, Tafs.Core.Kiff.ChromeShots.ShotPath(shotsFor.Tenant, step));
                return Tafs.Core.Kiff.ChromeShots.Read(status, body, step);
            };
        }
        // Report this payment, as the session: no signature and no Windows Hello, since it only takes authority away.
        ReceiptSheet.SendReport = async path => ReportPayment.Took((await CloudSendAsync(bearer, path, ReportPayment.Body)).Answer);
        // The Record's search, across the person's tafs, as the session.
        RecordPage.Read = path => CloudReadAsync(bearer, path);
        // The Calendar's work to come, as the session; a taf's work opens the taf when it's on Home.
        CalendarPage.Read = path => CloudReadAsync(bearer, path);
        // Settings → Buying, as the session: tafs cloud's profile and what it may name (its places, with whether the account is
        // a company's), and from KIFF whether this person manages billing, which tafs cloud checks again.
        BuyingPage.Read = path => CloudReadAsync(bearer, path);
        BuyingPage.Put = (path, body) => CloudChangeAsync(bearer, HttpMethod.Put, path, body);
        BuyingPage.Me = () => KiffReadAsync(bearer, Tafs.Core.Coach.CoachAccess.MePath);
        // Export receipts: tafs cloud's answer as it came, so KIFF's receipts are exactly as issued.
        RecordPage.ReadBytes = path => CloudBytesAsync(bearer, path);
        TafPage.ThumbBytes = path => CloudBytesAsync(bearer, path);
        TafPage.PreviewBytes = path => CloudBytesAsync(bearer, path);
        TafPage.PreviewFetch = FetchPictureAsync;
        // A held line's words in the Record: "no longer waiting · nothing sent" once KIFF's holds say it isn't held any more.
        RecordPage.Held = () => heldRead ? [.. held, .. answeredHere] : null;
        RecordPage.WasRead = () => (recordRead, recordWhy);
        // The Record's taf chips: every taf of the account's, as the iPad's.
        RecordPage.AccountTafs = () => home?.Tafs.Select(t => (t.Name, t.Colour)).ToList();
        // Given before Coach's read, which reads them as it draws its approvals.
        CoachMode.Grants = () => GrantsAsync(session);
        // Approve on Coach's approval cards: only a passkey session that knows its passkey signs; any other keeps the gate.
        // Given with the answers, once this person may use Coach (AllowCoachAsync).
        CoachMode.Approves = Tafs.Core.Coach.CoachStart.MayStart(session);
        CoachMode.Drafts = async id => Tafs.Core.Approvals.KiffDrafts.Read(App.Words, await KiffReadAsync(bearer,
            Tafs.Core.Coach.CoachStart.MayStart(session) ? Tafs.Core.Approvals.KiffDrafts.WithCoachPath(id) : Tafs.Core.Approvals.KiffDrafts.Path(id)));
        // Start's screen draws Coach's Cards as this PC's own preview words them, and offers only that start to sign.
        CoachMode.CheckStep = step => Tafs.Core.Coach.SignCheck.StepAsync(step, (draft, connect) => PreviewAsync(bearer, draft, connect));
        CoachMode.DraftAt = async path => Tafs.Core.Approvals.KiffDrafts.Read(App.Words, await KiffReadAsync(bearer, path));
        CoachMode.KiffAt = path => KiffReadAsync(bearer, path);
        // Coach's conversation carries this PC's planque proof, read-only and signed with no prompt, so tafs cloud marks its
        // approval and sign-in cards with wider, as the iPad's and the Mac's thread reads. No proof, it reads unmarked.
        CoachMode.Read = async path =>
        {
            string? proof = null;
            if (Tafs.Core.Coach.CoachChat.SignsRead(path))
                try { proof = await SetupProofAsync(session); }
                catch (System.Security.Cryptography.CryptographicException) { }
            return await CloudReadAsync(bearer, path, proof);
        };
        haltSend = path => CloudSendAsync(bearer, path, "{}"u8.ToArray());
        cloudSend = (path, body) => CloudSendAsync(bearer, path, body);
        cloudChange = (method, path, body) => CloudChangeAsync(bearer, method, path, body);
        cloudPost = async (path, body, cancel) =>
        {
            try { return await KiffHttp.PostAsync(new Uri(HomeList.Api, path), System.Text.Encoding.UTF8.GetBytes(body), bearer, App.Words.Language, cancel); }
            catch (System.Net.Http.HttpRequestException) { return (0, ""); }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { return (0, ""); }
        };
        // Streamed answers come from tafs cloud's streaming function, as the iPad's streamURL: its main host has no such route.
        cloudStream = (path, body, cancel) => KiffHttp.PostStreamAsync(new Uri(Tafs.Core.Kiff.KeptSessions.TafsCloudStream, path), body, bearer, App.Words.Language, cancel);
        // A run at work picked back up: the same stream host, as the session.
        cloudResume = (path, cancel) => KiffHttp.GetStreamAsync(new Uri(Tafs.Core.Kiff.KeptSessions.TafsCloudStream, path), bearer, App.Words.Language, cancel);
        // Start, as the iPad's: off for a session that can't approve. A key session may still start Coach talking first, with
        // no Windows Hello, when tafs cloud's start is exactly that (CoachStart.TalkFirstAsync); its Start stays behind the gate.
        CoachMode.StartCoach = Tafs.Core.Coach.CoachStart.MayStart(session) ? shown => StartCoachAsync(session, shown) : null;
        // Coach talking first, from Send in its box: only the talks-first way, never Start's Windows Hello. Any session, a view
        // session too (talking to Coach is no act): tafs cloud offers it to a view session only while it can open the claim KIFF
        // seals for it, and the box shows only when it's served (CoachPanel's talksFirst).
        CoachMode.TalkFirst = () => StartCoachAsync(session, talksFirstOnly: true);
        // Coach's tools still to give, given from its row (P8): only a session that signs with this PC's passkey.
        CoachMode.GiveTools = Tafs.Core.Coach.CoachStart.MayStart(session) ? shown => GiveToolsAsync(session, shown) : null;
        // Coach's tools another device's to give, and a connection's approval card this PC doesn't approve: a session that may ask
        // its phone asks for them (3.1), signed by its TPM key.
        var mayAsk = Tafs.Core.Kiff.Asks.MayAsk(session) && TpmKey.Exists(session.KeyName);
        CoachMode.AskPhone = mayAsk ? (service, path, body) => AskCalls(session, service, "POST", path, body) : null;
        CoachMode.AskTenant = mayAsk ? session.Tenant : "";
        // Where this PC doesn't approve and has no phone to ask, Approve offers to add it with one.
        CoachMode.AddPhone = HeldAnswers.Approves(session.Mode, session.PasskeyId) ? null : (card, conversation) => _ = AddPhoneAsync(session, card, conversation);
        // Signed in but can't approve: the iPad's gate line where Start would be.
        CoachMode.StartGate = !Tafs.Core.Coach.CoachStart.MayStart(session);
        // Reporting one of Coach's answers, as the iPad's reportAnswer: one answered after another session began is none.
        var reporting = sessions;
        CoachMode.Report = async (path, body) => await CloudSendAsync(bearer, path, body) is var r && reporting == sessions ? r : null;
        _ = ReadHomeAsync(path => CloudReadAsync(bearer, path));
        _ = ReadConsentAsync(path => CloudReadAsync(bearer, path), sessions);
        heldClock.Start();
        _ = AllowCoachAsync(bearer);
    }

    /// <summary>
    /// As the iPad's <c>forgetSession</c>, at sign-out and before each new session: what the last session read goes
    /// (Home's list, on the Overview and under Your tafs; the pages' reads and Setup's proof; this device's id; the Record's
    /// KIFF read and lines; Coach's thread, what was answered and whether it may answer), and a read it started that lands
    /// later is dropped. Until a
    /// session is used, nothing reads as anyone.
    /// </summary>
    /// <summary>
    /// The kept session refused by KIFF: it goes, as Sign out's does (KIFF told, the store and its TPM key cleared, a store that
    /// refuses left as it is), and the window signs in again.
    /// </summary>
    async Task SessionRefusedAsync()
    {
        try { await App.Sessions.SignOutAsync(SessionEnd.Refused); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        ViewOnly.IsOpen = false;
        requestedHold = null;
        ForgetSession();
        ShowGate(typeof(SignedOutPage));
    }

    void ForgetSession()
    {
        sessions++;
        // What's still streaming for the last session (Download my data's Save) stops with it.
        var ended = sessionEnds;
        sessionEnds = new();
        ended.Cancel();
        // So does adding this PC with the phone, started on that session: without it, it would be a first sign-in with no tick.
        (Pages.Content as PairingPage)?.StopClaim();
        phoneGuide?.Leave();
        haltAgain = null;
        readyList = null;
        // The pages' in-memory caches go with the account: every taf's Setup, the Connect apps list, and what Back would reopen.
        TafPage.ForgetSetups();
        ConnectAppsPage.Forget();
        Pages.BackStack.Clear();
        consentPutOff = false;
        // A Discard of the last session's says nothing more, and its Cards left are the next account's to read.
        discarding.Clear();
        discardLeft.Clear();
        // The next session asks Windows Hello again before its first step.
        helloChecked = false;
        HelloState.Forget();
        // The last account's alert target, never handed to the next one's tafs cloud.
        pendingAlerts = null;
        // The last export's files too, as the iPad's removeOpenedFiles: a person's chats never stay on this PC after them.
        ChatsExport.Remove(ChatsExport.Folder);
        // The files opened again from a chat: a person's own, never left on this PC after them.
        ChatsExport.Remove(AttachTray.Folder);
        // And the pictures this session read, with the one opened over the window.
        ChatPhotoViews.Forget();
        ChatsExport.Remove(Tafs.Core.Record.ReceiptsExport.Folder);
        // A file opened from Files, as the iPad's FileCopy: never kept on this PC past its screen or its account.
        FileCopies.RemoveAll();
        cloudRead = null;
        cloudReadWithProof = null;
        cloudPost = null;
        setupProof = null;
        deviceId = null;
        // The last session's window, never renewed or closed as the next one's (its key is gone with it).
        windowKeeper = null;
        kiffRead = null;
        homeAskedBy = null;
        kiffAccount = null;
        ShowKiffAccount();
        ReceiptSheet.Read = null;
        ReceiptSheet.SendReport = null;
        ReceiptSheet.Shots = null;
        ReceiptSheet.Shot = null;
        RecordPage.Read = null;
        UsagePage.Calls = null;
        ForgetFoot();
        CalendarPage.Read = null;
        RecordPage.ReadBytes = null;
        TafPage.ThumbBytes = null;
        TafPage.PreviewBytes = null;
        RecordPage.Held = null;
        RecordPage.AccountTafs = null;
        RecordPage.WasRead = null;
        record = [];
        recordEvents = [];
        (recordRead, recordWhy) = (false, null);
        heldRead = false;
        (heldWhy, unprovenWhy) = (null, null);
        heldUnread = 0;
        answeredHere.Clear();
        if (Pages.Content is RecordPage page)
        {
            page.ShowEntries(record);
            // The last account's search, its results and any case on its way go with it.
            page.ClearSearch();
            // The last account's export, on its way or said, goes with it.
            page.ClearExport();
        }
        if (!sampleHeld) ShowHeld([]);
        unproven = [];
        ForgetOrder();
        // The gallery is the account's: its rows go, and Coach's list with them.
        gallery = null;
        ShowGalleryRows();
        CoachMode.Recipes = null;
        listedSteps = [];
        ForgetCardUnits();
        // The brief is the account's: Needs you is back in its place.
        (brief, briefLabel, needsYouUnderBrief, mayUseCoach) = (null, null, false, false);
        callsOver.Forget();
        if (needsYouRow is { } briefRow) ShowCount(briefRow, App.Words, NeedsYouTitle);
        (rights, meReadAt) = (Tafs.Core.Account.Rights.NotRead, null);
        (coachAgent, coachAgentReadAt) = (null, null);
        namesAnswered.Clear();
        namesAsked = [];
        AllowDialog.Close();
        lastingRefusals.Clear();
        sendingHolds.Clear();
        heldAsks.Clear();
        answeredSteps.Clear();
        answeringSteps.Clear();
        needsYouError = null;
        ShowSteps();
        if (Pages.Content is NeedsYouPage needsYou) needsYou.ShowUnproven(unproven, rights.AnswersHolds);
        notified = null;
        // The requested hold is kept: a session starting (a cold start from a click, or signing in after one) forgets the
        // last one's state first, and the click must still land once Needs you lists it. Only a sign-out drops it.
        Toasts.RemoveAll();
        heldClock.Stop();
        homeMark.Forget();
        ShowHomeUnread(TafsList.Reading);
        CoachMode.Read = null;
        CoachMode.Answer = null;
        CoachMode.Resume = null;
        CoachMode.AgreeSigned = null;
        CoachMode.Delete = null;
        ShowNewTaf();
        (manage, accountHalt, haltSend, cloudSend, cloudStream, cloudChange) = (null, Halt.Running, null, null, null, null);
        usedBy.Clear();
        cloudResume = null;
        (coachWaiting, coachWaitingClear, homeNeedsYou) = ([], null, null);
        (NeedsYouPage.HomeUnread, homePartly) = (false, false);
        settingAside.Clear();
        ForgetSignInNeeds();
        ForgetReconnects();
        ForgetRanOut();
        ForgetHeldReplies();
        ForgetHands();
        ForgetRefusals();
        ForgetRepliesWaiting();
        ForgetSiteSignIn();
        ForgetRunWatch();
        ShowHaltAll();
        CoachMode.StartCoach = null;
        CoachMode.TalkFirst = null;
        CoachMode.GiveTools = null;
        CoachMode.AskPhone = null;
        CoachMode.AskTenant = "";
        CoachMode.AddPhone = null;
        CoachMode.StartGate = false;
        planqueReady = false;
        PlanqueKept.Forget();
        CoachMode.Report = null;
        CoachMode.Grants = null;
        CoachMode.Approve = null;
        CoachMode.ApproveOnPhone = null;
        CoachMode.SignInHere = null;
        CoachMode.SignInByTap = null;
        CoachMode.ReadProfileWords = null;
        CoachMode.Approves = false;
        CoachMode.Drafts = null;
        CoachMode.DraftAt = null;
        CoachMode.KiffAt = null;
        CoachMode.Forget();
    }

    /// <summary>
    /// This PC is set up with planque for the signed-in account and device, as the iPad's <c>planqueReady</c>: kept across
    /// launches (the iPad keeps it in its Keychain), forgotten at sign-out.
    /// </summary>
    bool planqueReady
    {
        get => App.Sessions.Kept() is { } s && PlanqueKept.Is(s.Tenant, s.DeviceId);
        set
        {
            if (value && App.Sessions.Kept() is { } s) PlanqueKept.Keep(s.Tenant, s.DeviceId);
            else if (!value) PlanqueKept.Forget();
        }
    }

    /// <summary>
    /// planque set up before an approval needs it, as the iPad sets it up from the approval itself: with Coach already there,
    /// Start is one Windows Hello and planque's enrolment, nothing else. Why not, else none.
    /// </summary>
    async Task<string?> PlanqueFirstAsync(KeptSession session)
    {
        if (planqueReady) return null;
        var started = await StartCoachAsync(session);
        return planqueReady ? null : started.Why ?? App.Words.Get("connect.start_connected_tools_first", ("device", App.Words.Get("device.windows")));
    }

    /// <summary>
    /// Start, as the iPad's <c>startSetup</c> (<c>CoachStart</c>): planque set up first with the session's TPM key, as its
    /// <c>setUpPlanque</c> and <c>enrolPlanque</c>; then Setup's draft, signed by the device key or, in a passkey session, by
    /// this PC's passkey (its one Windows Hello), sent to KIFF; then tafs cloud claims its key.
    /// </summary>
    async Task<Tafs.Core.Coach.StartResult> StartCoachAsync(KeptSession session, Tafs.Core.Coach.FirstStart? shown = null, bool talksFirstOnly = false)
    {
        var w = App.Words;
        var bearer = session.AccessToken;
        var gen = sessions;
        try { return await StartCoachWithKeyAsync(session, bearer, gen, shown, talksFirstOnly); }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or FormatException)
        {
            // The TPM key gone or refusing, or a kept passkey id that can't be read, as the iPad's catch covers every error:
            // "Couldn't start." and why.
            return new(Tafs.Core.Coach.StartOutcome.Failed, w.Get("coach.couldnt_start", ("why", SessionStore.Why(e))));
        }
    }

    async Task<Tafs.Core.Coach.StartResult> StartCoachWithKeyAsync(KeptSession session, string bearer, int gen, Tafs.Core.Coach.FirstStart? shown,
        bool talksFirstOnly) =>
        await WithStartCallsAsync(session, bearer, gen, async calls =>
        {
            // After a Card step, only what it showed is signed.
            var started = await Tafs.Core.Coach.CoachStart.StartAsync(App.Words, session, planqueReady,
                calls with { Shown = shown, TalksFirstOnly = talksFirstOnly });
            // Signed out meanwhile: it's no one's.
            if (gen != sessions) return new Tafs.Core.Coach.StartResult(Tafs.Core.Coach.StartOutcome.Cancelled);
            // Coach that talked first has no planque yet: that comes with its tools.
            if (started.Started && !started.TalkedFirst) planqueReady = true;
            return started;
        });

    /// <summary>
    /// Coach's tools still to give, given (P8, <see cref="Tafs.Core.Coach.CoachToolsGive.GiveAsync"/>), with Start's own calls:
    /// tafs cloud's pair under one Windows Hello of this PC's passkey, the batch to KIFF's gateway, then Coach's Cards' draft.
    /// </summary>
    async Task<Tafs.Core.Coach.ToolsGiven> GiveToolsAsync(KeptSession session, Tafs.Core.Coach.CoachTools shown)
    {
        var gen = sessions;
        try { return await WithStartCallsAsync(session, session.AccessToken, gen, calls => Tafs.Core.Coach.CoachToolsGive.GiveAsync(App.Words, calls, shown)); }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or FormatException)
        {
            return new(false, App.Words.Get("coach.tools_not_given", ("why", SessionStore.Why(e))));
        }
    }

    /// <summary>KIFF's alert target that tafs cloud didn't take yet: handed over at the next Start, never written anywhere.</summary>
    Tafs.Core.Coach.AlertTarget? pendingAlerts;

    /// <summary>Start's calls as this session (its TPM key, Windows Hello and this PC's passkey), for <paramref name="act"/>.</summary>
    async Task<T> WithStartCallsAsync<T>(KeptSession session, string bearer, int gen, Func<Tafs.Core.Coach.StartCalls, Task<T>> act)
    {
        var w = App.Words;
        using var key = TpmKey.Open(session.KeyName);
        var hello = new NamedHello();
        var passkey = session.PasskeyId is { } id ? new PasskeyApprover(hello, KiffSigning.FromBase64Url(id), Features.WindowsPasskeyApprovals) : null;
        var kiff = Tafs.Core.SignIn.DeviceSignIn.Api;
        var calls = new Tafs.Core.Coach.StartCalls(
            ReadSetup: () => CloudReadAsync(bearer, Tafs.Core.Coach.CoachStart.SetupPath),
            Confirm: (credential, message) => new PasskeyApprover(hello, credential, Features.WindowsPasskeyApprovals).ConfirmAsync(message),
            SignDraft: (body, at) => Tafs.Core.Coach.CoachStart.SignDraftAsync(session, passkey, body, at),
            // The pair only by this PC's passkey: anything else fails closed and signs nothing.
            SignTogether: (connect, draft, at) => passkey is not null && session.Mode == ApprovalMode.Passkey
                ? Tafs.Core.Coach.RequestsTogether.SignAsync(passkey, session.Tenant, connect, draft, at)
                : throw new PasskeyRefusedException("only this PC's passkey signs the pair"),
            Enrol: () => PlanqueEnrolment.EnrolAsync(w, key.PublicKeyDer,
                async body =>
                {
                    var path = PlanqueEnrolment.Path(session.Tenant);
                    // A routine planque call, signed inside KIFF's approval window as a computer's must be (planque's
                    // PLANQUE_COMPUTER_WINDOW_REQUIRED): the open window, else one Windows Hello opens it. Only this PC's
                    // passkey opens one, so a session without it sends nothing (Start's MayStart lets none through): never
                    // the TPM key alone, which asks no one.
                    if (session.PasskeyId is not { } passkeyId) throw new OperationCanceledException();
                    return await Tafs.Core.Connections.ConnectFlow.WindowedAsync(ConnectCallsFor(session, passkeyId), path, body);
                },
                async () =>
                {
                    var signature = await PlanqueEnrolment.MintSignatureAsync(key, session.Tenant, SigningTime.Next(DateTimeOffset.UtcNow));
                    return await KiffHttp.PostAsync(new Uri(kiff, PlanqueEnrolment.KeysPath), PlanqueEnrolment.MintBody(), bearer, w.Language,
                        signature: ("KIFF-Device-Signature", signature));
                },
                // Signed out between planque's ask, KIFF's mint and the enrolment: nothing more is sent.
                () => gen == sessions),
            SendBatch: (body, signature) => KiffHttp.GatewayPostAsync(new Uri(Tafs.Core.Coach.CoachStart.Gateway, "/v1/connections/batch"), body,
                bearer, w.Language, signature),
            SubmitDraft: (body, signature) => KiffHttp.PostAsync(new Uri(kiff, Tafs.Core.Coach.CoachStart.DraftPath), body, bearer, w.Language,
                signature: signature),
            Claim: body => CloudSendAsync(bearer, Tafs.Core.Coach.CoachStart.SetupPath, body),
            SignedAt: () => SigningTime.Next(DateTimeOffset.UtcNow),
            Current: () => gen == sessions,
            // KIFF's alerts kept with tafs cloud, as the iPad's keepKIFFAlerts: KIFF's target registered by a setup call this
            // session's TPM key signs, then handed straight to tafs cloud. A target tafs cloud didn't take waits in memory only.
            KeepAlerts: async () =>
            {
                if (!rights.IsRead) await ReadRightsAsync(path => KiffReadAsync(bearer, path), gen);
                var left = await Tafs.Core.Coach.KiffAlerts.KeepAsync(rights.AnswersHolds, pendingAlerts,
                    () => CloudReadAsync(bearer, Tafs.Core.Coach.KiffAlerts.CloudPath),
                    async body =>
                    {
                        var at = SigningTime.Next(DateTimeOffset.UtcNow);
                        var header = KiffSigning.SignatureHeaderV1(at,
                            await key.SignDerAsync(KiffSigning.RequestV1(session.Tenant, "POST", Tafs.Core.Coach.KiffAlerts.TargetsPath, body, at)));
                        return await KiffHttp.PostAsync(new Uri(kiff, Tafs.Core.Coach.KiffAlerts.TargetsPath), body, bearer, w.Language,
                            signature: ("KIFF-Device-Signature", header));
                    },
                    body => CloudSendAsync(bearer, Tafs.Core.Coach.KiffAlerts.CloudPath, body),
                    Tafs.Core.Coach.KiffAlerts.Url(HomeList.Api), () => gen == sessions);
                if (gen == sessions) pendingAlerts = left;
            });
        // Coach's own control server at this app's tafs cloud: the one server a tools batch may connect (shown = signed).
        // Coach talking first: tafs cloud's one draft, signed by this session's TPM key with no Windows Hello, as the
        // iPhone's signConfirmed. Only CoachStart's exact-draft check sends it.
        calls = calls with
        {
            Mcp = Tafs.Core.Coach.CoachStart.Mcp(HomeList.Api),
            SignDevice = async (body, at) => ("KIFF-Device-Signature", KiffSigning.SignatureHeaderV1(at,
                await key.SignDerAsync(KiffSigning.RequestV1(session.Tenant, "POST", Tafs.Core.Coach.CoachStart.DraftPath, body, at)))),
            // Shown = signed from this PC's own read of KIFF (SignCheck): the draft's canonical bytes previewed as this session,
            // by KIFF alone or, with the tools batch, by the gateway. A preview not reached or refused starts nothing.
            Preview = (draft, connect) => PreviewAsync(bearer, draft, connect),
        };
        return await act(calls);
    }

    /// <summary>
    /// Coach's cards are answered here only by someone who may use Coach (<c>CoachAccess</c>, as the iPad's
    /// <c>mayUseCoach</c>): KIFF's access to Setup, else the account's capabilities. Without it, Send stays off.
    /// </summary>
    async Task AllowCoachAsync(string bearer)
    {
        var reading = sessions;
        var access = (await KiffReadAsync(bearer, Tafs.Core.Coach.CoachAccess.AccessPath)).Answer;
        var me = (await KiffReadAsync(bearer, Tafs.Core.Coach.CoachAccess.MePath)).Answer;
        // Signed out meanwhile: it's no one's.
        if (reading != sessions || App.Sessions.Kept() is not { } session || session.AccessToken != bearer) return;
        var setup = Tafs.Core.Coach.CoachAccess.SetupUse(access);
        // Kept as it was when it can't be read, as the iPad's refreshAccess.
        manage = Tafs.Core.Coach.CoachAccess.Manage(access) ?? manage;
        uses = Tafs.Core.Coach.CoachAccess.Uses(access) ?? uses;
        // Who uses each taf they manage, on the Overview, now that it's known which.
        if (home is { } managed) _ = ReadUsedByAsync(managed, reading);
        // Which tafs are shared with this person to use: "Shared with you".
        ShowYourTafs();
        KeepRights(me);
        _ = ReadAccountHaltAsync(reading);
        mayUseCoach = Tafs.Core.Coach.CoachAccess.MayUseCoach(setup, setup is null ? rights.Listed : null);
        if (!mayUseCoach) return;
        CoachMode.Answer = (path, body) => CloudSendAsync(bearer, path, body);
        // Coach at work, followed as it goes, on the same stream host as a taf's run (CoachLive).
        CoachMode.Resume = cloudResume;
        // An Agree over a notice's KIFF rows, with planque's read proof signed for it now by this session's TPM key, as Android's
        // coachReadProof: tafs cloud takes each proof once and builds the rows again from it. A key that can't sign sends none.
        // This session's only, as DataExportFor: once another signs in, or this one signs out, nothing is signed or sent.
        CoachMode.AgreeSigned = async (path, body) =>
        {
            var w = App.Words;
            if (reading != sessions) return CloudRead.Unreached(w);
            string? proof;
            try { proof = await SetupProofAsync(session); } catch (System.Security.Cryptography.CryptographicException) { proof = null; }
            if (reading != sessions) return CloudRead.Unreached(w);
            try
            {
                var (status, answer) = await KiffHttp.PostAsync(new Uri(HomeList.Api, path), body, bearer, w.Language,
                    signature: proof is null ? null : ("Planque-Device-Signature", proof));
                return Answered(w, status, answer);
            }
            catch (System.Net.Http.HttpRequestException) { return CloudRead.Unreached(w); }
        };
        // Delete a conversation for good, as the session: with the answers, for someone who may use Coach.
        CoachMode.Delete = path => CloudChangeAsync(bearer, HttpMethod.Delete, path, null);
        // Someone who may use Coach starts tafs: Start a new taf, above Coach.
        ShowNewTaf();
        // And asks Coach to add a refused fill and click to its taf's Card.
        ShowRefusals();
        // KIFF's words for a connection's profile, shown on its approval card before Approve (P9): read on every PC, since one that
        // can't sign shows the same card.
        CoachMode.ReadProfileWords = grant => ProfileWordsAsync(session, grant);
        // A sign-in, as the iPad's Coach cards, for whoever may use Coach, on a PC that can't sign too: one that gives nothing yet opens
        // by a tap, and SignInCard.Press sends any other to the phone from there.
        CoachMode.SignInHere = (card, grant, words) => SignInCardAsync(session, card, grant, words);
        CoachMode.SignInByTap = (card, conversation, grant) => SignInByTapAsync(session, card, conversation, grant);
        // Approve, only a session that signs with its passkey.
        if (Tafs.Core.Coach.CoachStart.MayStart(session))
            CoachMode.Approve = (card, conversation, digest, version, words, noAppDraft, kinds, grant) => ApproveCardAsync(session, card, conversation, digest, version, words, noAppDraft, kinds, grant);
        // The phone is asked for the taf's Card where this PC can't sign it, and for a whole job's one yes where it can.
        if (CoachMode.AskPhone is not null)
            CoachMode.ApproveOnPhone = (card, conversation, digest, version, noAppDraft, kinds, grant, phone) =>
                ApproveOnPhoneAsync(session, card, conversation, digest, version, noAppDraft, kinds, grant, phone);
    }

    /// <summary>Every taf's halt, for someone who manages Cards (the iPad's <c>haltAllRow</c>'s <c>refreshHalt(nil)</c>), then its row.</summary>
    async Task ReadAccountHaltAsync(int reading)
    {
        if (!rights.MayStop || cloudRead is not { } read) { ShowHaltAll(); return; }
        var answer = (await read(Halt.Path(null))).Answer;
        if (reading != sessions) return;
        if (answer is { } json && Halt.Read(json) is { } h) accountHalt = h;
        ShowHaltAll();
    }

    /// <summary>
    /// Every taf's halt in the sidebar, under the screens, as the iPad's <c>showsAccountHalt</c>: to someone who manages Cards,
    /// while a taf runs, and whenever the account is halted or halting. The hand in red; under "Halt all", its state once it isn't running.
    /// </summary>
    void ShowHaltAll()
    {
        var w = App.Words;
        var shows = haltSend is not null && Halt.ShowsAccountHalt(rights.MayStop, home?.Tafs.Count > 0, accountHalt);
        if (!shows)
        {
            if (haltAllRow is not null) Nav.MenuItems.Remove(haltAllRow);
            haltAllRow = null;
            return;
        }
        var lines = new StackPanel { Spacing = 2 };
        lines.Children.Add(new TextBlock { Text = w.Get("taf.halt.title_all") });
        if (accountHalt.State != HaltState.Running)
            lines.Children.Add(new TextBlock { Text = Halt.Headline(w, accountHalt), FontSize = 12, Style = (Style)Application.Current.Resources["TafsNoText"] });
        if (haltAllRow is null)
        {
            haltAllRow = new NavigationViewItem
            {
                Tag = HaltAll,
                Icon = new FontIcon { Glyph = ((char)0xE7E8).ToString(), Style = (Style)Application.Current.Resources["TafsSidebarIcon"],
                    Foreground = ChatViews.Themed("TafsNo") },
                Style = (Style)Application.Current.Resources["TafsSidebarItem"],
            };
            // Under the screens, as the iPad's first section: after the last of them.
            var at = Nav.MenuItems.OfType<NavigationViewItem>().Where(i => i.Tag is Screen).Select(i => Nav.MenuItems.IndexOf(i)).DefaultIfEmpty(Nav.MenuItems.IndexOf(BrandItem)).Max() + 1;
            Nav.MenuItems.Insert(at, haltAllRow);
        }
        haltAllRow.Content = lines;
        AutomationProperties.SetName(haltAllRow, string.Join(". ", lines.Children.OfType<TextBlock>().Select(t => t.Text)));
    }

    /// <summary>The sidebar's tag for every taf's halt.</summary>
    static readonly object HaltAll = new();

    /// <summary>The Halt screen for a taf by its tafs cloud id, or every taf with none.</summary>
    void OpenHalt(string? taf, string name)
    {
        if (cloudRead is not { } read || haltSend is not { } send) return;
        haltOpen = (taf, name);
        var reading = sessions;
        void Again()
        {
            if (reading != sessions) return;
            // The list reads it halted (or running) at once, not at its next read, as the iPad's refresh() after a halt.
            _ = ReadHomeAsync(read);
            _ = ReadAccountHaltAsync(reading);
        }
        Pages.Navigate(typeof(HaltPage), new HaltOpening(taf, name, read, send, Again, ResumeFor(taf, name, reading), PhoneResumeFor(taf, name, reading, Again)));
    }

    /// <summary>What the Halt screen was last opened for.</summary>
    (string? Taf, string Name) haltOpen;

    /// <summary>The Halt screen to open again once the new session's list is read, which says how each taf resumes.</summary>
    (string? Taf, string Name)? haltAgain;

    /// <summary>
    /// A phone was added over the page that's open: that page was made for the session before it, and what it reads or sends would go out
    /// signed out. Needs you and the Overview are filled again by the new session; the Halt screen opens again once the list is read; from
    /// any other, the Overview, as after signing in.
    /// </summary>
    void RenewPage()
    {
        if (Pages.Content is HaltPage) haltAgain = haltOpen;
        else if (Pages.Content is not (OverviewPage or NeedsYouPage)) Nav.SelectedItem = BrandItem;
    }

    /// <summary>The Halt screen again, in the session that's in use; the Overview where that account hasn't that taf.</summary>
    void OpenHaltAgain()
    {
        if (haltAgain is not { } halt) return;
        haltAgain = null;
        if (Pages.Content is not HaltPage) return;
        if (halt.Taf is null || home?.Tafs.Any(t => t.Id == halt.Taf) == true) OpenHalt(halt.Taf, halt.Name);
        else Nav.SelectedItem = BrandItem;
    }

    /// <summary>tafs cloud's release of a halt, once KIFF has resumed it.</summary>
    static async Task<CloudRead> ReleaseHaltAsync(string path, string bearer)
    {
        try
        {
            var (status, body) = await KiffHttp.DeleteAsync(new Uri(HomeList.Api, path), bearer, App.Words.Language);
            return Answered(App.Words, status, body);
        }
        catch (System.Net.Http.HttpRequestException) { return CloudRead.Unreached(App.Words); }
    }

    /// <summary>
    /// Resume asked of the phone, for a session that can't sign it here and may ask: KIFF says whether the phone takes it, and how it
    /// goes on where it doesn't. None for a session that resumes itself. One that waits is the same however often its screen is opened.
    /// </summary>
    PhoneResume? PhoneResumeFor(string? taf, string name, int reading, Action resumed)
    {
        if (App.Sessions.Kept() is not { } session || HaltResume.MayResume(session)
            || !Tafs.Core.Kiff.Asks.MayAsk(session) || !TpmKey.Exists(session.KeyName)
            || HaltResume.AskedPath(taf, taf is null ? null : home?.Tafs.FirstOrDefault(t => t.Id == taf)?.Agent) is not { } path) return null;
        var bearer = session.AccessToken;
        bool Current() => reading == sessions && App.Sessions.Kept()?.AccessToken == bearer;
        if (phoneResumes.GetValueOrDefault(path) is { Waits: true } waiting && waiting.Of == reading) return waiting.Resume;
        var resume = new PhoneResume(AskCalls(session, Tafs.Core.Kiff.AskService.Kiff, "POST", path, []),
            () => HaltResume.ReleaseAsync(App.Words, taf, taf is null ? null : name, halted => ReleaseHaltAsync(halted, bearer), Current),
            Current, resumed, AddPhoneForYes);
        phoneResumes[path] = new(reading, resume);
        return resume;
    }

    /// <summary>The resumes asked of the phone, by KIFF's path: each waits here, whichever screen is open.</summary>
    readonly Dictionary<string, KeptResume> phoneResumes = [];

    /// <param name="Of">The session it was asked in: another one's is never shown.</param>
    sealed record KeptResume(int Of, PhoneResume Resume)
    {
        public bool Waits => Resume.Waits;
    }

    /// <summary>
    /// Resume for the Halt screen, only for a session that resumes (<see cref="HaltResume.MayResume"/>): this PC's passkey
    /// asserts KIFF's resume behind one Windows Hello, then tafs cloud releases its halt. None for any other session.
    /// </summary>
    Func<Task<(Halt? Halt, string? Why)>>? ResumeFor(string? taf, string name, int reading)
    {
        if (App.Sessions.Kept() is not { } session || !HaltResume.MayResume(session) || session.PasskeyId is not { } id) return null;
        var bearer = session.AccessToken;
        var agent = taf is null ? null : home?.Tafs.FirstOrDefault(t => t.Id == taf)?.Agent;
        return () =>
        {
            var hello = new NamedHello();
            var passkey = new PasskeyApprover(hello, KiffSigning.FromBase64Url(id), Features.WindowsPasskeyApprovals);
            return HaltResume.ResumeAsync(App.Words, taf, agent, taf is null ? null : name,
                path =>
                {
                    // Windows Hello names the act: "Resume {taf}", or every taf.
                    using var _ = HelloAct.Naming(taf is null ? App.Words.Get("taf.halt.resume_all_prompt") : App.Words.Get("taf.halt.resume_prompt", ("taf", name)));
                    return HaltResume.SignAsync(session, passkey, path, SigningTime.Next(DateTimeOffset.UtcNow));
                },
                async (path, signature) => (await KiffHttp.PostAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, path), HaltResume.Body(), bearer,
                    App.Words.Language, signature: signature)).Status,
                path => ReleaseHaltAsync(path, bearer),
                () => reading == sessions && App.Sessions.Kept()?.AccessToken == bearer);
        };
    }

    /// <summary>
    /// One change to People &amp; groups from this PC (P24, <see cref="Tafs.Core.Account.PeopleChanges.MakeAsync"/>): Windows Hello
    /// naming it, as Your step asks it, then this session's TPM key signs exactly that request, as the time zone's. Adding
    /// someone or changing a role is approved as a share is: this PC's passkey behind Windows Hello naming it
    /// (<c>KIFF-Passkey-Assertion</c>), and only on a PC that has one. Making a group and renaming one are this session's device
    /// key's alone, passkey or none; with no such key, People only reads.
    /// </summary>
    Func<Tafs.Core.Account.PeopleChange, Task<(bool Done, string? Why)>>? PeopleChangeFor()
    {
        if (App.Sessions.Kept() is not { } session || !TpmKey.Exists(session.KeyName)) return null;
        var reading = sessions;
        Func<Tafs.Core.Account.PeopleChange, Task<(string Header, string Value)>>? approve = HaltResume.MayResume(session) && session.PasskeyId is { } id
            ? async c =>
            {
                using var _ = HelloAct.Naming(c.What);
                var passkey = new PasskeyApprover(new NamedHello(), KiffSigning.FromBase64Url(id), Features.WindowsPasskeyApprovals);
                return (PasskeyApprover.HeaderName, await passkey.ApproveAsync(session.Tenant, c.Method, c.Path, c.Body, SigningTime.Next(DateTimeOffset.UtcNow)));
            }
            : null;
        return change => Tafs.Core.Account.PeopleChanges.MakeAsync(App.Words, session.Tenant, change, ConfirmHere(session, ConfirmInWordsAsync),
            async message =>
            {
                using var key = TpmKey.Open(session.KeyName);
                return await key.SignDerAsync(message);
            },
            (c, signature) => KiffHttp.SignedChangeAsync(new HttpMethod(c.Method), new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, c.Path), c.Body,
                session.AccessToken, App.Words.Language, signature),
            () => SigningTime.Next(DateTimeOffset.UtcNow), () => reading == sessions && App.Sessions.Kept()?.AccessToken == session.AccessToken,
            approve);
    }

    /// <summary>
    /// The account's time zone set from this PC (<see cref="Tafs.Core.Account.AccountTimeZone.SetAsync"/>): Windows Hello as
    /// Your step asks it, then this session's TPM key signs KIFF's change. Taken, the account is read again, and Account and
    /// every time read after it follow. None without a session.
    /// </summary>
    Func<string, Task<(string? Zone, string? Why)>>? SetTimeZoneFor()
    {
        if (App.Sessions.Kept() is not { } session) return null;
        var reading = sessions;
        return async zone =>
        {
            var result = await Tafs.Core.Account.AccountTimeZone.SetAsync(App.Words, session.Tenant, zone, ConfirmHere(session, ConfirmInWordsAsync),
                async message =>
                {
                    using var key = TpmKey.Open(session.KeyName);
                    return await key.SignDerAsync(message);
                },
                async header => await KiffHttp.PutAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, Tafs.Core.Account.AccountTimeZone.Path),
                    Tafs.Core.Account.AccountTimeZone.Body(zone), session.AccessToken, App.Words.Language, signature: ("KIFF-Device-Signature", header)),
                () => SigningTime.Next(DateTimeOffset.UtcNow), () => reading == sessions,
                // KIFF has it: tafs cloud moves the tafs' schedules to it.
                () => CloudWriteAsync(session.AccessToken, "POST", Tafs.Core.Account.AccountTimeZone.SchedulesPath, null));
            if (result.Zone is not null && reading == sessions)
            {
                await ReadKiffAccountAsync(reading);
                // The tafs' times are in it now: Home is read again.
                if (cloudRead is { } read) _ = ReadHomeAsync(read);
            }
            return result;
        };
    }

    /// <summary>
    /// Delete account (<see cref="Tafs.Core.Account.AccountDeletion.DeleteAsync"/>): Windows Hello as Your step asks it, then
    /// tafs cloud's erase, planque's (signed by this device), and KIFF's, last, signed by this session's TPM key. None without
    /// a session.
    /// </summary>
    Func<Task<(Tafs.Core.Account.Deleted Done, string? Why)>>? DeleteAccountFor()
    {
        if (App.Sessions.Kept() is not { } session) return null;
        var reading = sessions;
        var w = App.Words;
        return async () =>
        {
            using var key = TpmKey.Open(session.KeyName);
            return await Tafs.Core.Account.AccountDeletion.DeleteAsync(w, session.Tenant, ConfirmStepAsync,
                () => CloudWriteAsync(session.AccessToken, "POST", Tafs.Core.Account.AccountDeletion.CloudPath, Tafs.Core.Account.AccountDeletion.Body()),
                // Signed inside KIFF's approval window, as a computer's erase must be (planque's PLANQUE_COMPUTER_WINDOW_REQUIRED):
                // the open window, else one Windows Hello opens it, before tafs cloud erases anything. A PC with no passkey can't
                // open one, so it erases nothing.
                session.PasskeyId is { } passkeyId
                    ? async () =>
                    {
                        var (send, refused) = await Tafs.Core.Connections.ConnectFlow.OpenDeleteAsync(ConnectCallsFor(session, passkeyId),
                            Tafs.Core.Account.AccountDeletion.PlanquePath(session.Tenant));
                        Func<Task<(int, string?)>>? erase = send is null ? null : async () =>
                        {
                            var (status, _, again) = await send();
                            return (status, again);
                        };
                        return (erase, refused);
                    }
                    : null,
                async header => (await KiffHttp.PostAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, Tafs.Core.Account.AccountDeletion.KiffPath),
                    Tafs.Core.Account.AccountDeletion.Body(), session.AccessToken, w.Language, signature: ("KIFF-Device-Signature", header))).Status,
                async message => await key.SignDerAsync(message),
                () => SigningTime.Next(DateTimeOffset.UtcNow), () => reading == sessions);
        };
    }

    /// <summary>A write to tafs cloud as the session (POST, PUT or DELETE), answered as a read is: Account's settings.</summary>
    static async Task<CloudRead> CloudWriteAsync(string bearer, string method, string path, byte[]? body)
    {
        var w = App.Words;
        var url = new Uri(HomeList.Api, path);
        try
        {
            var (status, answer) = method switch
            {
                "PUT" => await KiffHttp.PutAsync(url, body ?? "{}"u8.ToArray(), bearer, w.Language),
                "DELETE" => await KiffHttp.DeleteAsync(url, bearer, w.Language),
                _ => await KiffHttp.PostAsync(url, body ?? "{}"u8.ToArray(), bearer, w.Language),
            };
            return Answered(w, status, answer);
        }
        catch (System.Net.Http.HttpRequestException) { return CloudRead.Unreached(w); }
    }

    /// <summary>A read from KIFF as the session, answered as tafs cloud's are.</summary>
    /// <summary>
    /// KIFF's preview of Coach's draft as this session (<see cref="Tafs.Core.Coach.SignCheck.PreviewCall"/>): by KIFF alone, or
    /// with the tools batch by the gateway. Not reached, or a batch with no connections, is unreached: nothing is signed.
    /// </summary>
    static async Task<CloudRead> PreviewAsync(string bearer, Tafs.Core.Coach.StartRequest draft, Tafs.Core.Coach.StartRequest? connect)
    {
        var w = App.Words;
        if (Tafs.Core.Coach.SignCheck.PreviewCall(draft, connect) is not { } ask) return CloudRead.Unreached(w);
        try
        {
            var (status, body) = ask.Gateway
                ? await KiffHttp.GatewayPostAsync(new Uri(Tafs.Core.Coach.CoachStart.Gateway, ask.Path), ask.Body, bearer, w.Language, null)
                : await KiffHttp.PostAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, ask.Path), ask.Body, bearer, w.Language);
            return CloudRead.KiffAnswered(w, status, body);
        }
        catch (System.Net.Http.HttpRequestException) { return CloudRead.Unreached(w); }
    }

    static async Task<CloudRead> KiffReadAsync(string bearer, string path)
    {
        var w = App.Words;
        int status;
        string body;
        try { (status, body) = await KiffHttp.GetAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, path), bearer, w.Language); }
        catch (System.Net.Http.HttpRequestException) { return CloudRead.Unreached(w); }
        return CloudRead.KiffAnswered(w, status, body);
    }

    /// <summary>
    /// A KIFF receipt as the session, as KIFF wrote it (the iPad's <c>KIFFClient.receipt</c>), or why not. Its words are
    /// written back as the UTF-8 they came as.
    /// </summary>
    static async Task<(byte[]? Raw, string? Why)> KiffBytesAsync(string bearer, string path)
    {
        var w = App.Words;
        int status;
        string body;
        try { (status, body) = await KiffHttp.GetAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, path), bearer, w.Language); }
        catch (System.Net.Http.HttpRequestException) { return (null, CloudRead.Unreached(w).Why); }
        return status is < 200 or > 299 ? (null, KiffErrors.Words(w, status, body)) : (System.Text.Encoding.UTF8.GetBytes(body), null);
    }

    /// <summary>A change sent to tafs cloud as the session (<c>PUT</c>, <c>DELETE</c> or <c>POST</c>), answered as a read is.</summary>
    static async Task<CloudRead> CloudChangeAsync(string bearer, HttpMethod method, string path, byte[]? body)
    {
        var w = App.Words;
        var url = new Uri(HomeList.Api, path);
        int status;
        string answer;
        try
        {
            (status, answer) = method == HttpMethod.Put ? await KiffHttp.PutAsync(url, body ?? "{}"u8.ToArray(), bearer, w.Language)
                : method == HttpMethod.Delete ? await KiffHttp.DeleteAsync(url, bearer, w.Language)
                // A door opened or paused (PATCH …/doors/{door}): sent as a PATCH, never as a POST tafs cloud answers 404.
                : method == HttpMethod.Patch ? await KiffHttp.PatchAsync(url, body ?? "{}"u8.ToArray(), bearer, w.Language)
                : await KiffHttp.PostAsync(url, body ?? "{}"u8.ToArray(), bearer, w.Language);
        }
        catch (System.Net.Http.HttpRequestException) { return CloudRead.Unreached(w); }
        return Answered(w, status, answer);
    }

    /// <summary>
    /// A Slack door made (<c>POST /v1/tafs/{id}/doors</c>) with this PC's grants proof as <c>Planque-Device-Signature</c>, which
    /// tafs cloud reads the account's connections with to see the door's connection is the taf's own Slack bot.
    /// </summary>
    static async Task<CloudRead> DoorWithProofAsync(string bearer, string taf, byte[] body, string proof)
    {
        var w = App.Words;
        try
        {
            var (status, answer) = await KiffHttp.PostAsync(new Uri(HomeList.Api, TafDoors.Path(taf)), body, bearer, w.Language,
                signature: ("Planque-Device-Signature", proof));
            return Answered(w, status, answer);
        }
        catch (System.Net.Http.HttpRequestException) { return CloudRead.Unreached(w); }
    }

    /// <summary>A stand-in Home (<c>--home</c>) shows Export receipts, answered from its own file.</summary>
    bool standInSeesEveryTaf;

    /// <summary>A read of tafs cloud as the session, its answer's bytes as they came (an export of receipts), or why not.</summary>
    static async Task<(byte[]? Raw, string? Why)> CloudBytesAsync(string bearer, string path)
    {
        var w = App.Words;
        int status;
        byte[] raw;
        try { (status, raw) = await KiffHttp.GetBytesAsync(new Uri(HomeList.Api, path), bearer, w.Language); }
        catch (System.Net.Http.HttpRequestException) { return (null, CloudRead.Unreached(w).Why); }
        // Its bytes as they came, never decoded and encoded again; a refusal's words read from them.
        return status is < 200 or > 299 ? (null, CloudRead.Refused(w, status, System.Text.Encoding.UTF8.GetString(raw)).Why) : (raw, null);
    }

    /// <summary>A card's answer sent to tafs cloud as the session, answered as a read is.</summary>
    static async Task<CloudRead> CloudSendAsync(string bearer, string path, byte[] sent)
    {
        var w = App.Words;
        int status;
        string body;
        try { (status, body) = await KiffHttp.PostAsync(new Uri(HomeList.Api, path), sent, bearer, w.Language); }
        catch (System.Net.Http.HttpRequestException) { return CloudRead.Unreached(w); }
        return Answered(w, status, body);
    }

    static CloudRead Answered(Tafs.Core.Words.WordBook w, int status, string body) => CloudRead.Answered(w, status, body);

    /// <summary>
    /// "Download my data" as this session (<see cref="DataExport"/>): its read, and the tap, which carries planque's signatures
    /// made now by this PC's TPM device key, with no prompt: the person's own part (<c>GET …/export/mine</c>), and the account's
    /// only for someone KIFF lets export it, with KIFF's <c>kiff_signature</c> for that admin too. A key that can't sign sends
    /// none of them, and no device yet sends none of planque's; tafs cloud leaves those parts out and says so in README.txt.
    /// A view-only session signs none of planque's, as the phones', but still signs KIFF's for an admin: it approves nothing,
    /// and KIFF asks a view-only desktop for it. None signed out.
    /// </summary>
    DataExportCalls? DataExportFor()
    {
        if (App.Sessions.Kept() is not { } session) return null;
        var bearer = session.AccessToken;
        // This session's only: once another signs in, or this one signs out, nothing is read or sent with its token or key.
        var gen = sessions;
        var ends = sessionEnds.Token;
        var w = App.Words;
        return new(() => gen == sessions ? CloudReadAsync(bearer, DataExport.Path) : Task.FromResult(CloudRead.Unreached(w)), async () =>
        {
            if (gen != sessions) return CloudRead.Unreached(w);
            string? mine = null, account = null, kiff = null;
            try
            {
                using var key = TpmKey.Open(session.KeyName);
                // A view-only session signs no planque proofs, as the phones': tafs cloud then leaves planque's part out.
                if (!session.Mode.IsViewOnly())
                {
                    async Task<string?> LoadDevice()
                    {
                        var devices = await KiffReadAsync(bearer, PlanqueProof.DevicesPath);
                        var device = devices.Answer is { } answer ? PlanqueProof.ThisDevice(answer) : null;
                        // A late answer never puts the last account's device on the next session's proofs.
                        if (gen == sessions) deviceId = device;
                        return device;
                    }
                    try
                    {
                        mine = await PlanqueProof.SignAsync(session.Tenant, deviceId, LoadDevice, key, () => SigningTime.Next(DateTimeOffset.UtcNow),
                            "GET", DataExport.MinePath(session.Tenant), []);
                        if (DataExport.ExportsAccount(rights.Listed))
                            account = await PlanqueProof.SignAsync(session.Tenant, deviceId, LoadDevice, key, () => SigningTime.Next(DateTimeOffset.UtcNow),
                                "GET", DataExport.AccountPath(session.Tenant), []);
                    }
                    catch (System.Security.Cryptography.CryptographicException) { }
                }
                // KIFF's whole-account part, for an admin only, as Android's, and in view-only too: it approves nothing, and KIFF
                // asks a view-only desktop for it. Signed last, after the device read, so its time is fresh when it goes, and on
                // its own, so a key that can't sign it leaves planque's part as signed.
                try { kiff = await DataExport.KiffSignatureAsync(session.Tenant, rights.Listed, key, () => SigningTime.Next(DateTimeOffset.UtcNow), ends); }
                catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or System.Runtime.InteropServices.COMException
                    or InvalidOperationException or UnauthorizedAccessException) { }
            }
            // A key that won't open, view-only too, signs nothing and the tap still goes.
            catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or System.Runtime.InteropServices.COMException
                or InvalidOperationException or UnauthorizedAccessException) { }
            // Checked again before it goes: a sign-in while it signed sends nothing.
            if (gen != sessions) return CloudRead.Unreached(w);
            return await CloudSendAsync(bearer, DataExport.Path, DataExport.Body(mine, account, kiff));
        },
        // The .zip streamed into the file picked, stopped the moment this session ends.
        (link, to) => gen == sessions ? KiffHttp.DownloadToAsync(link, to, ends) : Task.FromResult(false));
    }

    /// <summary>For a screenshot of Download my data's row (account-data-*): where it stands, from data-export.json.</summary>
    string? dataExportShown;

    /// <summary>Cancelled when the session ends (a sign-out, or another account signing in), and made again for the next.</summary>
    CancellationTokenSource sessionEnds = new();

    /// <summary>Download my data from a file, for its screenshots: the read and the tap both answer what the file says.</summary>
    static DataExportCalls DataExportFrom(string file)
    {
        Task<CloudRead> Answer() => Task.FromResult(File.Exists(file)
            ? CloudRead.Of(Tafs.Core.Contracts.ContractFile.Answer(file)) : CloudRead.Unreached(App.Words));
        return new(Answer, Answer, (_, _) => Task.FromResult(false));
    }

    /// <summary>
    /// planque's signed read of the grants for a taf's Setup, as the iPad's <c>grantsReadProof</c>: signed with the TPM key
    /// the session is bound to, which asks no one, and this device's id in KIFF, read from KIFF's <c>GET /v1/me/devices</c>
    /// as the iPad's <c>deviceLoader</c>. None when the key isn't there or anything fails: Setup then reads without it.
    /// </summary>
    async Task<string?> SetupProofAsync(KeptSession session)
    {
        // Open only: a key gone with a sign-out throws, and Setup reads without the proof.
        using var key = TpmKey.Open(session.KeyName);
        var gen = sessions;
        return await PlanqueProof.GrantsReadAsync(session.Tenant, deviceId, async () =>
        {
            var devices = await KiffReadAsync(session.AccessToken, PlanqueProof.DevicesPath);
            var device = devices.Answer is { } answer ? PlanqueProof.ThisDevice(answer) : null;
            // A late answer never puts the last account's device on the next session's proofs.
            if (gen == sessions) deviceId = device;
            return device;
        }, key, () => SigningTime.Next(DateTimeOffset.UtcNow));
    }

    /// <summary>
    /// Approve on one of Coach's approval cards, as the iPad's <c>approve</c> (<see cref="Tafs.Core.Coach.CoachApproval.ApproveAsync"/>):
    /// tafs cloud's ask with planque's read proof, one Windows Hello (this PC's passkey asserting KIFF's confirm), the confirm,
    /// and the report signed by the TPM device key, which asks no one, with a fresh proof.
    /// </summary>
    async Task<Tafs.Core.Coach.ApproveResult> ApproveCardAsync(KeptSession session, Tafs.Core.Coach.CoachCard card, string? conversation,
        string? shownDigest, string? shownDraft, ProfileWords? shownWords = null, Tafs.Core.Approvals.AgentDraft? noAppDraft = null,
        Tafs.Core.Approvals.KindsPicked? kinds = null, Tafs.Core.Kiff.PlanqueGrant? grant = null)
    {
        var w = App.Words;
        var bearer = session.AccessToken;
        var gen = sessions;
        if (CoachMode.CoachId is not { } coach || session.PasskeyId is not { } passkeyId) return new(null);
        // As the iPad's approveAsked: planque set up by this session first, before anything is sent. When it isn't yet on this
        // PC (Coach talked first, with no planque), it's set up here: one Windows Hello and its enrolment, then the step goes on.
        if (await PlanqueFirstAsync(session) is { } notReady) return gen == sessions ? new(notReady) : Tafs.Core.Coach.ApproveResult.Stopped;
        var calls = new Tafs.Core.Coach.ApproveCalls(
            async () => { try { return await SetupProofAsync(session); } catch (System.Security.Cryptography.CryptographicException) { return null; } },
            (path, body, proof) => ApprovalTappedAsync(bearer, path, body, proof),
            async (path, body) =>
            {
                var passkey = new PasskeyApprover(new NamedHello(), KiffSigning.FromBase64Url(passkeyId), Features.WindowsPasskeyApprovals);
                return (PasskeyApprover.HeaderName, await passkey.ApproveAsync(session.Tenant, "POST", path, body, SigningTime.Next(DateTimeOffset.UtcNow)));
            },
            (path, body, signature) => KiffHttp.PostAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, path), body, bearer, w.Language, signature: signature),
            async message =>
            {
                using var key = TpmKey.Open(session.KeyName);
                return await key.SignDerAsync(message);
            },
            async (path, body, signature, proof) =>
            {
                try
                {
                    var (status, answer) = await KiffHttp.PostAsync(new Uri(HomeList.Api, path), body, bearer, w.Language,
                        signature: ("KIFF-Device-Signature", signature), extra: proof is null ? null : ("Planque-Device-Signature", proof));
                    return Answered(w, status, answer);
                }
                catch (System.Net.Http.HttpRequestException) { return CloudRead.Unreached(w); }
            },
            () => SigningTime.Next(DateTimeOffset.UtcNow), () => gen == sessions, SessionStore.Why,
            // Connecting the app the card asks for (P9): in KIFF's window, opened with this PC's passkey.
            (planque, body) => Tafs.Core.Connections.ConnectFlow.AskedAsync(w, session.Tenant, planque, body,
                ConnectCallsFor(session, passkeyId, page => CoachMode.SignInOpened(card.Id, page))));
        // Windows Hello names the act: the card's own title, as Coach shows it, or else the card's own heading ("Coach asks
        // you to approve"), a held line.
        using var named = HelloAct.Naming(card.Title is { Length: > 0 } title ? title : w.Get("coach.approval.title"));
        try { return await Tafs.Core.Coach.CoachApproval.ApproveAsync(w, coach, card, session.Tenant, conversation, shownDigest, shownDraft, calls, shownWords, noAppDraft, kinds,
            grantReasked: grant?.Reasked == true); }
        // A kept passkey id that can't be read, or anything else unforeseen: the card says why, and never stays waiting.
        catch (Exception e) when (e is FormatException or System.Security.Cryptography.CryptographicException)
        {
            return gen == sessions ? new(w.Get("coach.answer_not_reached", ("why", SessionStore.Why(e)))) : Tafs.Core.Coach.ApproveResult.Stopped;
        }
    }

    /// <summary>Approve tapped on a card, told to tafs cloud with planque's read proof: its decision.</summary>
    static async Task<CloudRead> ApprovalTappedAsync(string bearer, string path, byte[] body, string? proof)
    {
        try
        {
            var (status, answer) = await KiffHttp.PostAsync(new Uri(HomeList.Api, path), body, bearer, App.Words.Language,
                signature: proof is null ? null : ("Planque-Device-Signature", proof));
            return Answered(App.Words, status, answer);
        }
        catch (System.Net.Http.HttpRequestException) { return CloudRead.Unreached(App.Words); }
    }

    /// <summary>Approve on a card whose Card this PC can't sign: tafs cloud's checks here, and the signature on the phone.</summary>
    async Task<Tafs.Core.Coach.ApproveResult> ApproveOnPhoneAsync(KeptSession session, Tafs.Core.Coach.CoachCard card, string? conversation,
        string? shownDigest, string? shownDraft, Tafs.Core.Approvals.AgentDraft? noAppDraft, Tafs.Core.Approvals.KindsPicked? kinds,
        Tafs.Core.Kiff.PlanqueGrant? grant, Func<string, byte[], Task<PhoneAskEnd>> phone)
    {
        if (CoachMode.CoachId is not { } coach) return new(null);
        var gen = sessions;
        var calls = Tafs.Core.Coach.ApproveCalls.OnPhone(
            async () => { try { return await SetupProofAsync(session); } catch (System.Security.Cryptography.CryptographicException) { return null; } },
            (path, body, proof) => ApprovalTappedAsync(session.AccessToken, path, body, proof), () => gen == sessions, SessionStore.Why, phone);
        return await Tafs.Core.Coach.CoachApproval.ApproveAsync(App.Words, coach, card, session.Tenant, conversation, shownDigest, shownDraft, calls,
            noAppDraft: noAppDraft, kinds: kinds, grantReasked: grant?.Reasked == true);
    }

    /// <summary>
    /// planque's grants for the approval cards, as the iPad's <c>refreshConnections</c>: read on planque as this device, with
    /// the same signature as Setup's proof (it signs this very read), never with KIFF's token. None without the proof, or when
    /// planque isn't reached, answers otherwise, or sends what can't be read.
    /// </summary>
    async Task<IReadOnlyList<Tafs.Core.Kiff.PlanqueGrant>?> GrantsAsync(KeptSession session)
    {
        if (await SetupProofAsync(session) is not { } proof) return null;
        try
        {
            var (status, body) = await KiffHttp.PlanqueGetAsync(new Uri(PlanqueProof.Api, PlanqueProof.GrantsPath(session.Tenant)), proof, App.Words.Language);
            return status is >= 200 and <= 299 ? Tafs.Core.Kiff.PlanqueGrants.Read(System.Text.Encoding.UTF8.GetBytes(body)) : null;
        }
        catch (System.Net.Http.HttpRequestException) { return null; }
    }

    static readonly OtherPhone[] SampleOtherPhones =
        [new("dev_2", "Galaxy A55", new(2026, 12, 27, 9, 0, 0, TimeSpan.Zero), New: true), new("dev_3", "OPPO A78", new(2026, 11, 2, 9, 0, 0, TimeSpan.Zero), New: false)];

    /// <summary>
    /// For screenshots, tafs cloud's answers from the contracts beside <paramref name="homeFile"/>: Home's from it, a taf's
    /// Activity from taf-activity.json and its Setup from
    /// taf-setup.json; Coach's from setup-coach.json, coach-chats.json and coach-conversation.json; Connect apps' from
    /// connect-apps.json. With no such file, it reads as not reached.
    /// </summary>
    /// <summary>A screenshot of Coach's first start (coach-start): <c>/v1/setup</c> reads setup-start.json.</summary>
    static bool coachStartShown;

    /// <summary>
    /// For screenshots, Talk from tafs cloud's voice-call.json beside <paramref name="homeFile"/>: the account's voice as its
    /// <c>consent_read</c> (consent A not given yet) for the consent screen, else as <c>consent_given</c>; a yes as
    /// <c>consent_given</c>; a call as its <c>start</c>. The call's screen opens as asked, before the relay answers.
    /// </summary>
    static TafTalk TalkFromFiles(string homeFile, TalkScreen shows)
    {
        var answers = Tafs.Core.Contracts.ContractFile.Answer(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(homeFile))!, "voice-call.json"));
        System.Text.Json.JsonElement Of(string key) => answers.GetProperty(key);
        var read = Of(shows == TalkScreen.Consent ? "consent_read" : "consent_given");
        return new TafTalk(
            path => Task.FromResult(path == Tafs.Core.Voice.VoiceAccount.MeVoice ? CloudRead.Of(read) : new CloudRead(null, Status: 404)),
            (path, _, _) => Task.FromResult(path == Tafs.Core.Voice.VoiceAccount.ConsentPath
                ? (200, Of("consent_given").GetRawText())
                : (Of("start").GetProperty("status").GetInt32(), Of("start").GetProperty("answer").GetRawText())),
            shows);
    }

    static CloudRead ContractRead(Tafs.Core.Words.WordBook w, string homeFile, string path)
    {
        // A taf's whole thread, when there's a stand-in for it; Coach's is read by its conversation's session.
        var tafThread = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(homeFile))!, "taf-conversation.json");
        // Activity's record sections (the taf-record screenshot): one page each, from taf-sections-<cases | unknown>.json beside the
        // Home file. With none, the section isn't served (tafs cloud's 404), so every other screen keeps what it shows. Read before
        // the mail threads' "/cases" below, which the Cases section's route also ends with.
        if (path.Split('?')[0] is var bare && bare.Contains("/activity/sections/", StringComparison.Ordinal))
        {
            var section = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(homeFile))!, "taf-sections-" + bare[(bare.LastIndexOf('/') + 1)..] + ".json");
            return File.Exists(section) ? CloudRead.Of(Tafs.Core.Contracts.ContractFile.Answer(section)) : new CloudRead(null, w.Get("error.offline"), Status: 404);
        }
        // A taf's mail threads: none, unless a list is beside the Home file (the taf-cases screenshots). Not tafs cloud's pinned
        // door-cases.json, which sits beside home.json in shared/contracts for every screen read from there.
        if (path.EndsWith("/cases", StringComparison.Ordinal) && !File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(homeFile))!, "cases-list.json")))
            return CloudRead.Of(System.Text.Json.JsonDocument.Parse("""{"cases":[]}""").RootElement);
        // A taf's items: the first three scenarios tafs cloud served in its own fixture set, from a copy named taf-items.json
        // beside the Home file (the taf-items screenshot), as one page. Not tafs cloud's items-fixtures.json, which sits beside
        // home.json in shared/contracts for every screen read from there: those keep what they show. With no copy, none, as
        // tafs cloud's 404 with its switch off.
        if (path.StartsWith("/v1/tafs/", StringComparison.Ordinal) && (path.EndsWith("/items", StringComparison.Ordinal) || path.Contains("/items?", StringComparison.Ordinal)))
        {
            var fixtures = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(homeFile))!, "taf-items.json");
            if (!File.Exists(fixtures)) return new CloudRead(null, w.Get("error.offline"), Status: 404);
            var read = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(fixtures));
            // tafs cloud's products example (items-products.json, the taf-products screenshot): its one item.
            var scenarios = read?["served"] is { } one
                ? new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["served"] = one.DeepClone() })
                : read?["scenarios"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray();
            var page = new System.Text.Json.Nodes.JsonArray(scenarios.Take(3).Select(x => x?["served"]?.DeepClone()).Where(x => x is not null).ToArray());
            return CloudRead.Of(System.Text.Json.JsonDocument.Parse(new System.Text.Json.Nodes.JsonObject { ["items"] = page }.ToJsonString()).RootElement);
        }
        var file = path == HomeList.Path ? homeFile
            : path.Split('?')[0].EndsWith("/conversation", StringComparison.Ordinal) && File.Exists(tafThread) ? tafThread
            : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(homeFile))!,
                path.StartsWith(ConnectAppsScreen.ListPath, StringComparison.Ordinal) ? "connect-apps.json"
                : path.StartsWith(Tafs.Core.Files.DeliveredFiles.ListPath + "?", StringComparison.Ordinal) || path == Tafs.Core.Files.DeliveredFiles.ListPath ? "files-list.json"
                : path.StartsWith(Tafs.Core.Files.DeliveredFiles.ListPath + "/", StringComparison.Ordinal) ? (path.EndsWith("/download") ? "files-download.json" : "files-file.json")
                : path == Gallery.Path ? "gallery.json" : path == Gallery.HomePath ? "recipes-home.json"
                // What a taf is handling (the running list's page), one page from taf-handling.json beside it.
                : path.Split('?')[0].EndsWith("/handling", StringComparison.Ordinal) ? "taf-handling.json"
                : path.Contains("/activity?") ? "taf-activity.json"
                // Coach's first start, the Card step (coach-start), else a Coach that exists.
                : path == "/v1/setup" ? (coachStartShown ? "setup-start.json" : "setup-coach.json")
                : path.StartsWith("/v1/record/cases/", StringComparison.Ordinal) ? "record-case.json"
                : path.StartsWith("/v1/record?", StringComparison.Ordinal) ? "record-search.json"
                : path.StartsWith(Tafs.Core.Missions.Brief.Route, StringComparison.Ordinal) ? "brief.json"
                : path == ReadyList.Path ? "ready.json"
                : path.StartsWith("/v1/calendar?", StringComparison.Ordinal) ? "calendar.json"
                : path.EndsWith("/doors", StringComparison.Ordinal) ? "doors-api.json"
                : path.EndsWith("/cases", StringComparison.Ordinal) ? "cases-list.json" : path.Contains("/cases/", StringComparison.Ordinal) ? "door-case.json"
                : path.Contains("/work/runs?") ? "taf-work-runs.json" : path.Contains("/requests/") ? "taf-request.json"
                : path.EndsWith("/setup") ? "taf-setup.json" : path.EndsWith("/knob") ? "taf-knob.json" : path.EndsWith("/work") ? "taf-work.json" : path.EndsWith("/versions") ? "taf-versions.json"
                : path.StartsWith("/v1/usage/credits/tafs/", StringComparison.Ordinal) ? "taf-credits.json"
                : path.EndsWith("/chats") ? "coach-chats.json" : path.Contains("/conversation") ? "coach-conversation.json" : "taf-run-report.json");
        return File.Exists(file) ? CloudRead.Of(Tafs.Core.Contracts.ContractFile.Answer(file)) : CloudRead.Unreached(w);
    }

    /// <summary>No list of tafs is known: the last session's goes, and the line says whether it's being read or couldn't be.</summary>
    void ShowHomeUnread(TafsList list)
    {
        (home, tafsList, overviewRows) = (null, list, []);
        ShowYourTafs();
        NoTafs.Content = Sidebar.ListLine(App.Words, list);
        NoTafs.Visibility = Visibility.Visible;
        if (Pages.Content is OverviewPage overview) overview.ShowRows(overviewRows, null, list);
        CoachMode.TafCount = 0;
        CoachMode.Redraw();
    }

    /// <summary>Home's answer on the Overview and under Your tafs, and for a taf's page.</summary>
    void ShowHome(HomeAnswer read)
    {
        var w = App.Words;
        (home, tafsList) = (read, TafsList.Read);
        App.MessageLimit = read.MessageLimit;
        overviewRows = WithUsedBy(HomeList.Rows(w, home, TimeZoneInfo.Local));
        // In their order and sections (MainWindow.Order.cs). As the iPad's sidebar: the line for no tafs only with none at
        // all, and with tafs but none relevant now, no Your tafs: they're all on the Overview.
        ShowYourTafs();
        NoTafs.Content = Sidebar.NoTafs(w);
        NoTafs.Visibility = home.Tafs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (Pages.Content is OverviewPage overview) overview.ShowRows(overviewRows, home?.Labels);
        // A taf page open on a taf Home no longer lists (removed, here or elsewhere) says it's gone, as the iPad's LateNote.
        if (Pages.Content is TafPage tafPage && tafPage.OnScreen is { } open) tafPage.ShowGone(read.Tafs.All(t => t.Id != open.Id));
        // One that's there has its Cards as they are now: a version's yes, here or on the phone, may have changed its limits.
        if (Pages.Content is TafPage shownTaf && shownTaf.OnScreen is { } on && read.Tafs.FirstOrDefault(t => t.Id == on.Id) is { } its) shownTaf.HomeRead(its);
        // Coach's result cards name and open the tafs on this list, and its empty chat draws board 7 with none or one.
        CoachMode.TafCount = read.Tafs.Count;
        CoachMode.Redraw();
        // A change that waits on a card there may have had its yes on a phone since.
        _ = CoachMode.ReadWaitingChangesAsync();
    }

    /// <summary>
    /// How many calls wait, at Needs you's row's end: a plain number in the soft colour, as the iPad's sidebar list
    /// draws a row's badge (not the tab bar's red pill). The row is named with it.
    /// </summary>
    void ShowCount(NavigationViewItem row, Tafs.Core.Words.WordBook w, string title)
    {
        var (count, name) = Sidebar.NeedsYouCount(w, NeedsYouShown(), title);
        AutomationProperties.SetName(row, name);
        // The Overview's line for the rest follows the same count.
        if (Pages.Content is OverviewPage overview) overview.ShowHeld(held, NeedsYouRest());
        if (count is null)
        {
            row.Content = title;
            return;
        }
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center });
        var number = new TextBlock
        {
            Text = count, FontWeight = Microsoft.UI.Text.FontWeights.Normal, Margin = new Thickness(8, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center, Style = (Style)Application.Current.Resources["TafsSidebarCount"],
        };
        Grid.SetColumn(number, 1);
        line.Children.Add(number);
        row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        row.Content = line;
    }

    /// <summary>A taf's row in the sidebar: it opens the taf's page.</summary>
    sealed record TafRow(string Key);

    /// <summary>
    /// Under YOUR TAFS, the tafs relevant now, as the iPad's sidebar: the mascot for its state (34), the name in 15 semibold, and what
    /// it's doing in 13 soft, on one line each. A row opens its taf's page.
    /// </summary>
    /// <summary>
    /// Your tafs drawn again with each read of Home: a taf already listed keeps its row (so its selection stays), with its new
    /// lines; one no longer relevant loses its row; a new one is put in Home's order. Each read used to add its rows again,
    /// so a taf showed twice after a halt read Home once more.
    /// </summary>
    /// <param name="own">How many of <paramref name="rows"/> are the person's own: the rest go under "Shared with you".</param>
    void AddYourTafs(IReadOnlyList<OverviewRow> rows, int? own = null)
    {
        var mine = own ?? rows.Count;
        var listed = Nav.MenuItems.OfType<NavigationViewItem>().Where(i => i.Tag is TafRow).ToList();
        var keys = rows.Select(r => r.Key).ToHashSet();
        foreach (var gone in listed.Where(i => !keys.Contains(((TafRow)i.Tag).Key))) Nav.MenuItems.Remove(gone);
        var kept = listed.Where(i => keys.Contains(((TafRow)i.Tag).Key)).ToDictionary(i => ((TafRow)i.Tag).Key);
        var at = Nav.MenuItems.IndexOf(YourTafs) + 1;
        var index = 0;
        if (mine == 0) at = PlaceSharedHeader(at, rows.Count > 0);
        foreach (var taf in rows)
        {
            // Between the person's own tafs and those shared with them: "Shared with you".
            if (index++ == mine && mine > 0) at = PlaceSharedHeader(at, true);
            var content = new Grid { ColumnSpacing = 12 };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.ColumnDefinitions.Add(new ColumnDefinition());
            // The mascot's still for its state, bare, as the validated frame (TafRowFace): the coloured initial stays on other screens.
            content.Children.Add(TafRowFace.Of(taf.Face, 34));
            var lines = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            // The name takes what's left and trims with "…"; an open trial's badge keeps its own column at the row's top right, so
            // a long name never pushes it out of the sidebar (a horizontal stack gave the name unlimited width and cropped it).
            var nameLine = new Grid { ColumnSpacing = 6 };
            nameLine.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            nameLine.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            nameLine.Children.Add(new TextBlock { Text = App.Drawn(taf.Taf), TextReadingOrder = App.ReadingOrder(taf.Taf), FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            // An open trial's row: its badge at the top right, in amber, as the iPad's (the trial's label, else "Trial").
            if (TrialBadge(taf.Key) is { } badge)
            {
                var pill = new Border
                {
                    Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TafsAmber"], CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(7, 1, 7, 2), VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = badge, FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                        Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.White) },
                };
                Grid.SetColumn(pill, 1);
                nameLine.Children.Add(pill);
            }
            lines.Children.Add(nameLine);
            // A connection its vendor signed out: the taf waits on the person, so its line says so in amber, in planque's words.
            var signedOutLine = SignedOutLine(taf.Key);
            var rowLine = signedOutLine ?? taf.Now;
            // tafs cloud's health line, where it says why an idle taf isn't healthy: red when failing, else amber, as the iPad's.
            var homeTaf = home?.Tafs.FirstOrDefault(t => t.Id == taf.Key);
            var lineStyle = signedOutLine is not null ? "TafsAmberWords"
                : homeTaf?.Attention is { } attention && attention == rowLine ? homeTaf.Health?.Failing == true ? "TafsNoText" : "TafsAmberWords"
                : "TafsSoftText";
            lines.Children.Add(new TextBlock { Text = rowLine, FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis,
                Style = (Style)Application.Current.Resources[lineStyle] });
            Grid.SetColumn(lines, 1);
            content.Children.Add(lines);
            if (kept.TryGetValue(taf.Key, out var same))
            {
                // The same row, its lines new, moved to Home's order.
                same.Content = content;
                AutomationProperties.SetName(same, $"{taf.Taf}. {rowLine}");
                var now = Nav.MenuItems.IndexOf(same);
                if (now != at) { Nav.MenuItems.RemoveAt(now); Nav.MenuItems.Insert(now < at ? --at : at, same); }
                at++;
                continue;
            }
            var row = new NavigationViewItem
            {
                Content = content, Tag = new TafRow(taf.Key), Style = (Style)Application.Current.Resources["TafsSidebarItem"],
                HorizontalContentAlignment = HorizontalAlignment.Stretch, MinHeight = 56,
            };
            AutomationProperties.SetName(row, $"{taf.Taf}. {rowLine}");
            Nav.MenuItems.Insert(at++, row);
        }
        if (mine >= rows.Count) PlaceSharedHeader(at, false);
    }

    /// <summary>
    /// NEEDS YOU above YOUR TAFS, as on the iPad: each held call on one row, an amber dot, "Taf: what it asks", and
    /// "reason · answer by 00:27" under it. A row opens its taf's page, where it's answered (Needs you when its taf isn't on Home). With none, the section isn't there.
    /// </summary>
    void AddHeldCalls(Tafs.Core.Words.WordBook w)
    {
        foreach (var old in heldRows) Nav.MenuItems.Remove(old);
        heldRows.Clear();
        if (!held.Any(c => c.Listed)) return;
        var at = Nav.MenuItems.IndexOf(YourTafs);
        var header = new NavigationViewItemHeader
        {
            Content = Sidebar.Eyebrow(w, "needs_you.title"),
            Style = (Style)Application.Current.Resources["TafsSidebarHeaderAmber"],
        };
        heldRows.Add(header);
        Nav.MenuItems.Insert(at++, header);
        foreach (var call in held.Where(c => c.Listed))
        {
            var (title, line) = NeedsYouScreen.SidebarRow(w, call, TimeZoneInfo.Local);
            var lines = new StackPanel { Spacing = 2 };
            lines.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            lines.Children.Add(new TextBlock { Text = line, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis,
                Style = (Style)Application.Current.Resources["TafsSoftText"] });
            // An 8-point amber dot in the icons' column, and the words where the rows' names start.
            var content = new Grid { ColumnSpacing = 10 };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                Fill = ChatViews.Themed("TafsAmber"),
            });
            Grid.SetColumn(lines, 1);
            content.Children.Add(lines);
            var row = new NavigationViewItem
            {
                Content = content,
                Tag = call,
                Style = (Style)Application.Current.Resources["TafsSidebarItem"],
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                MinHeight = 52,
            };
            AutomationProperties.SetName(row, $"{title}. {line}");
            heldRows.Add(row);
            Nav.MenuItems.Insert(at++, row);
        }
    }

    /// <summary>The sidebar row of the screen showing, which Explore jobs' sheet goes back to without drawing it again.</summary>
    NavigationViewItem? screenRow;

    /// <summary>The selection going back to <see cref="screenRow"/> after the sheet opened: nothing to draw.</summary>
    bool restoringRow;

    /// <summary>
    /// A held call opens its taf's page, where its side column answers it, as the iPad's sidebar and Overview do. One whose taf
    /// isn't on Home, or a window too narrow for that column, opens Needs you, which answers it at any width.
    /// </summary>
    void OpenHeld(HeldCall call)
    {
        if (call.Agent is { } agent && home?.Tafs.FirstOrDefault(t => t.Agent == agent) is { } heldTaf && Pages.ActualWidth >= TafPage.SideFitsAt + 64)
            Pages.Navigate(typeof(TafPage), OpenTaf(App.Words, heldTaf.Id));
        else ShowNeedsYou();
    }

    void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item) return;
        if (restoringRow)
        {
            restoringRow = false;
            return;
        }
        // Explore jobs is a sheet over the screen: the row opens it, and the sidebar stays on the screen beneath.
        if (item.Tag is GalleryRow sheet)
        {
            OpenGallery(sheet);
            if (screenRow is not null)
            {
                restoringRow = true;
                Nav.SelectedItem = screenRow;
            }
            return;
        }
        screenRow = item;
        ShowAccountChosen(false);
        // Another screen chosen: Needs you's row opens the brief again.
        if (item != needsYouRow) needsYouUnderBrief = false;
        if (item == BrandItem)
            Pages.Navigate(typeof(OverviewPage), new OverviewOpening(held, overviewRows, home?.Labels, HomeRecipesOpening(), NeedsYouRest(), FirstHomeLines(), readyList, tafsList));
        else if (item.Tag is Screen.NeedsYou) ShowNeedsYouOrBrief();
        // A held call opens its taf's page, where its side column answers it, as the iPad's sidebar does. One whose taf isn't on
        // Home, or a window too narrow for that column, opens Needs you, which answers it at any width.
        else if (item.Tag is HeldCall call) OpenHeld(call);
        else if (item.Tag == HaltAll) OpenHalt(null, "");
        else if (item.Tag is Screen.Record)
        {
            // Every taf on Home managed by this person, as KIFF says: the iPad's seesEveryTaf, which the export needs.
            RecordPage.SeesEveryTaf = standInSeesEveryTaf
                || home is { Tafs.Count: > 0 } h && h.Tafs.All(t => t.Agent is { } a && manage?.GetValueOrDefault(a) == true);
            Pages.Navigate(typeof(RecordPage), record);
        }
        else if (item.Tag is Screen.Usage) Pages.Navigate(typeof(UsagePage), usage);
        else if (item.Tag is Screen.ConnectApps)
        {
            // Back to Account, which still closes to what was open before it, never to Connect apps.
            var keep = beforeAccount;
            var back = connectAppsFromAccount ? () => { OnAccount(this, new RoutedEventArgs()); beforeAccount = keep; } : (Action?)null;
            connectAppsFromAccount = false;
            Pages.Navigate(typeof(ConnectAppsPage), new ConnectAppsOpening(connectApps, cloudReadWithProof, setupProof, ConnectionsFor(), Back: back, Connecting: ConnectingFor(), SigningAgain: ConnectingFor(again: true))
            {
                // Sign in again on a saved sign-in: planque's live view, as from Needs you.
                SignIn = sample ? null : grant => OpenSiteSignInAsync(grant, "connect|" + grant),
                // Watch the run on a saved sign-in: its hosted browser run, view only.
                Watch = sample ? null : grant => OpenRunWatch(grant),
                // Its paired Chromes, and Account › Chrome to pair one.
                Chromes = ChromesCallsFor(),
                PairChrome = async () => { if (ChromesCallsFor() is { } chromes) await ChromesDialog.ShowAsync(Root.XamlRoot, Root.ActualTheme, chromes); },
            });
        }
        else if (item.Tag is Screen.Calendar) Pages.Navigate(typeof(CalendarPage), calendarOpensOn);
        else if (item.Tag is TafRow trial && TrialFromRow(trial.Key) is { } inTrial) Pages.Navigate(typeof(TafPage), inTrial);
        else if (item.Tag is TafRow taf) Pages.Navigate(typeof(TafPage), OpenTaf(App.Words, taf.Key));
        else Pages.Navigate(typeof(ComingPage), item.Content);
    }

    /// <summary>Coach mode slides in from the right, over what's open, which stays in view.</summary>
    void OnCoach(object sender, RoutedEventArgs e) => CoachMode.Open();

    /// <summary>Account, at the very foot: it opens beside the sidebar, and its icon shows it's open.</summary>
    /// <summary>What was open before Account: it shows again when Account closes.</summary>
    object? beforeAccount;

    /// <summary>Account, or one of its screens, is what shows.</summary>
    bool AccountShown => Pages.Content is AccountPage or AlertsPage or DevicesPage or PeoplePage;

    /// <summary>Account closes, as its close button or a second tap on Account: back to what was open before it.</summary>
    void CloseAccount()
    {
        ShowAccountChosen(false);
        var before = beforeAccount;
        beforeAccount = null;
        // The same item selected again doesn't navigate: cleared first, so it opens its page again.
        Nav.SelectedItem = null;
        Nav.SelectedItem = before ?? BrandItem;
    }

    void OnAccount(object sender, RoutedEventArgs e)
    {
        // Tapping Account again closes it, as on the iPad's sheet.
        if (AccountShown)
        {
            CloseAccount();
            return;
        }
        beforeAccount = Nav.SelectedItem;
        OpenBeside(typeof(AccountPage), new AccountOpening(sample, Root.RequestedTheme,
            path => cloudRead is { } read ? read(path) : Task.FromResult(CloudRead.Unreached(App.Words)), kiffAccount,
            App.Sessions.Kept() is { } session ? (method, path, body) => CloudWriteAsync(session.AccessToken, method, path, body) : null,
            rights.ManagesCards, SetTimeZoneFor(), DeleteAccountFor(),
            ChromesCallsFor() is { } chromes ? async () => (await chromes.Load()).Status is >= 200 and <= 299 : null,
            // Account › Sign-in: read, and turned off, as the session at KIFF; turning it on is KIFF's own page.
            App.Sessions.Kept() is { } signIn && !sample ? () => KiffReadAsync(signIn.AccessToken, CodeSignIn.Path) : null,
            App.Sessions.Kept() is { } signOff && !sample ? async () =>
            {
                try
                {
                    var (status, answer) = await KiffHttp.PutAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, CodeSignIn.Path), CodeSignIn.OffBody,
                        signOff.AccessToken, App.Words.Language);
                    return Answered(App.Words, status, answer);
                }
                catch (System.Net.Http.HttpRequestException) { return CloudRead.Unreached(App.Words); }
            } : null,
            sample ? null : dataExportShown is { } shownFile ? DataExportFrom(shownFile) : DataExportFor(), KiffShown: dataExportShown is not null));
        ShowAccountChosen(true);
    }

    bool connectAppsFromAccount;

    void ShowAccountChosen(bool chosen)
    {
        AccountIcon.Visibility = chosen ? Visibility.Collapsed : Visibility.Visible;
        AccountIconChosen.Visibility = chosen ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The taf the reference set opens: the sample's Support replies, on its Activity (taf.png), its Setup (taf-setup.png) or its Card (taf-card.png).</summary>
    TafOpening SampleTaf(Tafs.Core.Words.WordBook w, TafTab opensOn) => SampleTaf(w, "support", opensOn);

    /// <summary>
    /// A taf's page from its line: from Home's answer, its head (its state in the app's words) and its Card bar; its
    /// Activity, Setup and Cards come with their reads. Otherwise the sample's.
    /// </summary>
    TafOpening OpenTaf(Tafs.Core.Words.WordBook w, string key, TafTab opensOn = TafTab.Chat) =>
        home?.Tafs.FirstOrDefault(t => t.Id == key) is { } taf
            ? new(TafScreen.Head(w, taf.Name, taf.Colour, taf.StateKey, taf.WorkAttention ? taf.Attention : null), taf.Cards.FirstOrDefault()?.Bar(w, taf.Cards.Count),
                filter => new ActivityPage([], [], filter, null, null), new SetupOpening(taf.Job, []), opensOn,
                // Its Cards, as Home read them from KIFF: the Card tab opens on every taf, as the iPad's. Who manages each taf
                // isn't read on this PC yet, so its issuer is the iPad's for anyone else: "The account".
                Cards: taf.Cards, IssuedBy: w.Get("card.issued_by_account"), Revoked: taf.Revoked,
                CloudId: taf.Id, Read: cloudRead, ReadWithProof: cloudReadWithProof, SetupProof: setupProof,
                Halt: HaltFor(taf), Send: cloudSend, Stream: cloudStream, ResumeStream: cloudResume, Remove: RemoveFor(taf), ApproveEvent: EventFor(taf), Share: ShareFor(taf),
                // A door "From another application": its keys, reopening and removal signed, as Remove for good.
                DoorSigning: DoorSigningFor(taf),
                // A Slack door: planque subscribes its channel behind Windows Hello, then tafs cloud makes it; removing stops it first.
                SlackDoor: SlackDoorFor(taf),
                // Setup's own Connect again: that same connection signed in again here, on a PC that approves.
                Connecting: ConnectingFor(),
                // A connected app's sheet on Setup: Remove access, planque's end behind Windows Hello, as Connect apps' is.
                EndConnection: ConnectionsFor()?.End,
                // A Card unit's request on its Setup: Coach about it and Dismiss, as on Needs you; none once dismissed here.
                CardUnit: ask => dismissedCardUnits.Contains(ask.Id) ? null : CardUnitPanelFor(ask.Taf.Length > 0 ? ask : ask with { Taf = taf.Id }),
                CardUnitsListed: () => CardUnitsShown.Where(a => a.Taf == taf.Id).ToList(),
                // Its questions that ran out, for its week, in its own chat (RanOutCard).
                RanOut: new TafRanOut(() => ranOut.Of(taf.Id), id => ranOutProblem.GetValueOrDefault(id), ranOutSending.Contains,
                    () => ranOutNote is { } over && over.Taf == taf.Id ? over.Words : null),
                // A connected app's sheet: its grant as this PC reads it, and its last failed call from the Record.
                ConnectionOf: async grantId =>
                {
                    if (App.Sessions.Kept() is not { } kept || await GrantsAsync(kept) is not { } grants || grants.FirstOrDefault(g => g.Id == grantId) is not { } grant)
                        return (null, null);
                    return (grant, AppConnections.LastFailure(App.Words, grant, record));
                },
                // An Activity line's next step: sign in again, Connect apps, or Coach with its words, for whoever manages it.
                Next: new TafNextStep(next => NextSteps.Offered(next, Manages(taf), mayUseCoach), (next, fallback) => DoNextStepAsync(taf, next, fallback)),
                Revoke: RevokeFor(taf), RevokeNeedsApprover: Manages(taf) && App.Sessions.Kept()?.Mode.IsViewOnly() == true,
                // Setup › Starts when and Results go to: when it starts and where results go, as Home says, and the changes made at once.
                // Talk (voice F): the account's voice read, consent A and the call posted, the call's audio live; ended
                // signed out, the session is forgotten, as a 401 on Home.
                Talk: cloudRead is { } talkRead && cloudPost is { } talkPost ? new TafTalk(talkRead, talkPost, Live: true, SignedOut: SessionRefusedAsync) : null,
                Change: cloudChange, Starts: taf.Starts, Paused: taf.State == "paused", Email: kiffAccount?.Email, TimeZone: kiffAccount?.TimeZone,
                TimeZoneWords: taf.TimeZoneWords, ScheduleTimeZoneWords: taf.ScheduleTimeZoneWords,
                // Coach on improving this taf, as the iPad's improveTaf; offered while KIFF says this person may use Coach.
                AskCoach: () => CoachMode.Improve(taf.Id, taf.Name), MayUseCoach: () => mayUseCoach,
                // Its health's fixes: Coach with tafs cloud's words in the box, nothing sent; Plan & usage for credits.
                Health: taf.Health, AskCoachWith: mayUseCoach ? words => CoachMode.Write(words, newConversation: true) : null,
                // A taf's card for Coach: Coach improving this taf, its words in the box, nothing sent, as the iPad's askCoachAbout.
                // Its held calls beside its chat at a wide width, as the window holds them when it's drawn.
                Held: () => held.Where(h => h.Taf == taf.Name).ToList(),
                // Your step on its requests, answered as on Needs you.
                Steps: TafStepsFor(),
                // Its files, first on its header's line, as the iPad's TafFilesEntry.
                Files: cloudRead is { } filesRead && FilesOpeningFor(taf.Id) is not null
                    ? new TafFiles(async () => (await Tafs.Core.Files.DeliveredFiles.LoadAsync(filesRead)).Files,
                        () => { if (FilesOpeningFor(taf.Id) is { } files) OpenBeside(typeof(FilesPage), files); })
                    : null,
                AskCoachAbout: words =>
                {
                    if (!mayUseCoach) return;
                    CoachMode.Improve(taf.Id, taf.Name);
                    CoachMode.Write(words, newConversation: false);
                },
                OpenUsage: () => Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => i.Tag is Screen.Usage),
                // A case's Connect an app opens Connect apps, for whoever manages the taf's Cards, as the other apps.
                OpenConnectApps: taf.Agent is { } owned && manage?.GetValueOrDefault(owned) == true
                    ? () => Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().First(i => i.Tag is Screen.ConnectApps)
                    : null,
                // Stop is for whoever manages the taf (cards.manage), as KIFF says, once read.
                Manages: taf.Agent is { } agent && manage?.GetValueOrDefault(agent) == true,
                // Try it and Install this version on its versions, and Make it live, for whoever manages it on a PC whose passkey signs.
                Trying: TryingFor(taf), Installing: InstallingFor(taf),
                // A version live from its page: Coach's held install of it answered, with its own approval.
                AnswerHeldInstall: n => AnswerHeldInstallAsync(taf.Id, n))
            {
                // A browser connection's Sign in again on Setup: planque's live view, as from Connect apps.
                SiteSignIn = sample ? null : (grant, signInKey) => OpenSiteSignInAsync(grant, signInKey),
                // Disconnect on a connection tafs cloud offers as unused: checked again first, then ended as Remove access.
                DisconnectCheck = DisconnectCheckFor(taf),
                CardsNow = taf.Agent is { } cardsOf && kiffRead is { } cardsRead ? () => cardsRead(CardsInForce.Path(cardsOf)) : null,
                // A run waiting on the person, from the running list: Needs you, at its card when tafs cloud names it.
                OpenNeedsYou = OpenNeedsYouAt,
            }
            : SampleTaf(w, key, opensOn);

    /// <summary>
    /// A taf's halt row, only for whoever manages it as KIFF says (the iPad's <c>manages</c>): nothing until that's read.
    /// None for a revoked taf, as the iPad's (tafs cloud's "stopped", or any state it doesn't know), nor once it's revoked here.
    /// </summary>
    TafHalt? HaltFor(HomeTaf taf)
    {
        if (!Halt.HasRow(taf) || taf.Agent is not { } agent || manage?.GetValueOrDefault(agent) != true || cloudRead is not { } read || haltSend is null) return null;
        return new(async () => (await read(Halt.Path(taf.Id))).Answer is { } a && Halt.Read(a) is { } h ? h : null,
            () => OpenHalt(taf.Id, taf.Name));
    }

    /// <summary>
    /// Approving an app event's filters (P4, <see cref="Tafs.Core.Taf.KnobEvent.ApproveAsync"/>), for whoever manages the taf
    /// on a PC that signs with its passkey, as Remove for good: planque set up first, then its subscription inside a window
    /// opened with Windows Hello, then tafs cloud's record. A subscription tafs cloud didn't record is kept for the next try.
    /// </summary>
    Func<int, KnobItem, Task<Tafs.Core.Taf.KnobEventResult>>? EventFor(HomeTaf taf)
    {
        if (taf.Agent is not { } agent || manage?.GetValueOrDefault(agent) != true || cloudRead is not { } read || cloudChange is not { } change) return null;
        if (App.Sessions.Kept() is not { } session || !HaltResume.MayResume(session) || session.PasskeyId is not { } id) return null;
        return async (version, item) =>
        {
            if (await PlanqueFirstAsync(session) is { } notReady) return new(false, notReady);
            var key = (taf.Id, item.Id);
            var calls = new Tafs.Core.Taf.KnobEventCalls(() => read(Tafs.Core.Taf.TafKnob.Path(taf.Id)), ConnectCallsFor(session, id),
                body => change(HttpMethod.Post, Tafs.Core.Taf.KnobEvent.RecordPath(taf.Id), body));
            // Windows Hello names the act: the event's own label, as its sheet shows it.
            using var named = HelloAct.Naming(item.Label);
            var result = await Tafs.Core.Taf.KnobEvent.ApproveAsync(App.Words, session.Tenant, agent, version, item, calls,
                eventReceipts.GetValueOrDefault(key));
            if (result.Approved || result.Kept is null) eventReceipts.Remove(key);
            else eventReceipts[key] = result.Kept;
            return result;
        };
    }

    /// <summary>Subscriptions planque made that tafs cloud hasn't recorded, by taf and stop: recorded on the next try, never made twice.</summary>
    readonly Dictionary<(string Taf, string Item), Tafs.Core.Taf.KnobEventReceipt> eventReceipts = [];

    /// <summary>
    /// Signing another device out and removing a passkey from Devices (P11): approvals at KIFF, so only on a PC that signs
    /// with its own passkey, which approves exactly that <c>DELETE</c> behind Windows Hello. Removing a passkey is an owner's or
    /// an admin's, as on the iPad. None for anyone else: the list says to use a device that can approve.
    /// </summary>
    DevicesSigning? DevicesSigning()
    {
        if (App.Sessions.Kept() is not { } session || !HaltResume.MayResume(session) || session.PasskeyId is not { } id) return null;
        var bearer = session.AccessToken;
        var reading = sessions;
        var kiff = Tafs.Core.SignIn.DeviceSignIn.Api;
        return new(
            async path =>
            {
                var windowsHello = new NamedHello();
                var passkey = new PasskeyApprover(windowsHello, KiffSigning.FromBase64Url(id), Features.WindowsPasskeyApprovals);
                return (PasskeyApprover.HeaderName, await passkey.ApproveAsync(session.Tenant, "DELETE", path, [], SigningTime.Next(DateTimeOffset.UtcNow)));
            },
            async (path, signature) =>
            {
                try
                {
                    var (status, body) = await KiffHttp.DeleteAsync(new Uri(kiff, path), bearer, App.Words.Language, signature: signature);
                    return status is >= 200 and <= 299 ? new CloudRead(null, Status: status)
                        : new CloudRead(null, Tafs.Core.Kiff.KiffErrors.Words(App.Words, status), status);
                }
                catch (System.Net.Http.HttpRequestException) { return CloudRead.Unreached(App.Words); }
            },
            () => reading == sessions && App.Sessions.Kept()?.AccessToken == bearer,
            Tafs.Core.Account.Passkeys.MayRemove(kiffAccount?.Role, approves: true));
    }

    /// <summary>Whether the person manages the taf, as KIFF says.</summary>
    bool Manages(HomeTaf taf) => taf.Agent is { } agent && manage?.GetValueOrDefault(agent) == true;

    bool Uses(HomeTaf taf) => taf.Agent is { } agent && uses?.GetValueOrDefault(agent) == true;

    /// <summary>
    /// Revoke on a live taf's Card tab, as the iPad's: for whoever manages it, on a session that may approve (a view-only one
    /// is told where it's done instead). KIFF revokes each of its Cards with the session; then, once any Card was revoked,
    /// even when a later one was refused, Home is read again, which shows KIFF's real state. None for anyone else, and no
    /// button.
    /// </summary>
    Func<Task<string?>>? RevokeFor(HomeTaf taf)
    {
        if (!Manages(taf) || taf.Revoked || taf.CardIds.Count == 0 || App.Sessions.Kept() is not { } session || session.Mode.IsViewOnly()) return null;
        var (bearer, reading) = (session.AccessToken, sessions);
        return async () =>
        {
            var (why, revoked) = await TafRemoval.RevokeCardsAsync(App.Words, taf.CardIds, async path =>
            {
                var (status, body) = await KiffHttp.PostAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, path), TafRemoval.RevokeBody(), bearer, App.Words.Language);
                return Answered(App.Words, status, body);
            });
            if (revoked > 0 && reading == sessions && cloudRead is { } read) _ = ReadHomeAsync(read);
            return why;
        };
    }

    /// <summary>
    /// Remove for good, only for whoever manages the taf as KIFF says, on a PC that signs with its passkey, as Resume: a
    /// removal is the approval key's act, never the device key's. None for anyone else, and no button.
    /// </summary>
    /// <summary>
    /// One of planque's <c>signedSafe</c> calls as this device: signed by the TPM key the session is bound to, which asks no one,
    /// with this device's id in KIFF (read once from <c>GET /v1/me/devices</c>). <c>(0, "")</c> when it couldn't be signed.
    /// <paramref name="body"/> is signed and sent as it is: only a body planque takes as safe (a pictures off).
    /// </summary>
    async Task<(int Status, string Body)> PlanqueDeviceSendAsync(KeptSession session, HttpMethod method, string path, byte[]? body = null)
    {
        using var key = TpmKey.Open(session.KeyName);
        var gen = sessions;
        var signature = await PlanqueProof.SignAsync(session.Tenant, deviceId, async () =>
        {
            var devices = await KiffReadAsync(session.AccessToken, PlanqueProof.DevicesPath);
            var device = devices.Answer is { } answer ? PlanqueProof.ThisDevice(answer) : null;
            if (gen == sessions) deviceId = device;
            return device;
        }, key, () => SigningTime.Next(DateTimeOffset.UtcNow), method.Method, path, body ?? []);
        if (signature is null) return (0, "");
        return await KiffHttp.PlanqueSendAsync(method, new Uri(PlanqueProof.Api, path), signature, App.Words.Language, body: body);
    }

    /// <summary>
    /// A Slack door's calls (<see cref="TafSlackDoor"/>), for whoever manages the taf on a PC that approves with its passkey, as
    /// approving an app event: the taf's own Slack bot connections; a connection's channels and stopping a subscription, as this
    /// device (planque's <c>signedSafe</c> routes); adding the door, planque set up first, then its subscription behind Windows
    /// Hello and tafs cloud's door (<see cref="SlackDoor.AddAsync"/>). None for anyone else: Add a door says where it's added.
    /// </summary>
    TafSlackDoor? SlackDoorFor(HomeTaf taf)
    {
        if (sample || taf.Agent is not { } agent || manage?.GetValueOrDefault(agent) != true || cloudChange is not { } change) return null;
        if (App.Sessions.Kept() is not { } session || !HaltResume.MayResume(session) || session.PasskeyId is not { } id) return null;
        var w = App.Words;
        async Task<(int Status, string Body)> Device(HttpMethod method, string path)
        {
            try { return await PlanqueDeviceSendAsync(session, method, path); }
            catch (Exception e) when (e is System.Net.Http.HttpRequestException or System.Security.Cryptography.CryptographicException
                or System.Runtime.InteropServices.COMException or InvalidOperationException or TaskCanceledException)
            {
                return (0, "");
            }
        }
        return new(
            async () => SlackDoor.Bots(await GrantsAsync(session) ?? [], agent),
            async grant =>
            {
                var (status, body) = await Device(HttpMethod.Get, SlackDoor.ChannelsPath(session.Tenant, grant));
                if (status is < 200 or > 299) return (null, KiffErrors.Words(w, status, body));
                try { return (SlackDoor.Channels(System.Text.Json.JsonDocument.Parse(body).RootElement), null); }
                catch (System.Text.Json.JsonException) { return (null, w.Get("error.ours")); }
            },
            async (app, grant, channel) =>
            {
                if (await PlanqueFirstAsync(session) is { } notReady) return new(false, notReady);
                var calls = new SlackDoorCalls(ConnectCallsFor(session, id), path => Device(HttpMethod.Delete, path),
                    async () => { try { return await SetupProofAsync(session); } catch (System.Security.Cryptography.CryptographicException) { return null; } },
                    (body, proof) => proof is null ? change(HttpMethod.Post, TafDoors.Path(taf.Id), body) : DoorWithProofAsync(session.AccessToken, taf.Id, body, proof));
                return await SlackDoor.AddAsync(w, session.Tenant, agent, app, grant, channel, calls);
            },
            door => SlackDoor.StopAsync(w, session.Tenant, door, path => Device(HttpMethod.Delete, path)));
    }

    /// <summary>
    /// Account › Chrome's calls as this device (planque's <c>signedSafe</c> routes: the TPM device key, no window), as the iPad's
    /// <c>refreshChromes</c> and <c>removeChrome</c>. None over the sample or signed out.
    /// </summary>
    ChromesCalls? ChromesCallsFor()
    {
        if (sample || App.Sessions.Kept() is not { } session) return null;
        var w = App.Words;
        Task<(int Status, string Body)> Send(HttpMethod method, string path, byte[]? body = null) => PlanqueDeviceSendAsync(session, method, path, body);
        // A pictures off, as this device (planque takes the off as safe): none when it went through, else why it didn't, and
        // whether planque is still deleting kept pictures.
        async Task<(string? Why, bool Deleting)> Off(string path, byte[] body, string what)
        {
            try
            {
                var (status, answer) = await Send(HttpMethod.Put, path, body);
                if (status is >= 200 and <= 299)
                    return (null, PlanqueChromes.Deleting(System.Text.Json.JsonDocument.Parse(answer is { Length: > 0 } ? answer : "{}").RootElement));
                return (w.Get("common.didnt_go_through", ("what", what), ("why", status == 0 ? w.Get("error.offline") : KiffErrors.Words(w, status))), false);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                or System.Security.Cryptography.CryptographicException or InvalidOperationException)
            {
                return (w.Get("common.didnt_go_through", ("what", what), ("why", w.Get("error.offline"))), false);
            }
        }
        return new(
            async () =>
            {
                try
                {
                    var (status, body) = await Send(HttpMethod.Get, PlanqueChromes.ListPath(session.Tenant));
                    if (status is >= 200 and <= 299)
                    {
                        var root = System.Text.Json.JsonDocument.Parse(body).RootElement;
                        return (status, PlanqueChromes.Read(root), null, PlanqueChromes.PicturesOff(root));
                    }
                    return (status, null, status == 0 ? w.Get("error.offline") : KiffErrors.Words(w, status), false);
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                    or System.Security.Cryptography.CryptographicException or InvalidOperationException) { return (0, null, w.Get("error.offline"), false); }
            },
            async chrome =>
            {
                try
                {
                    var (status, _) = await Send(HttpMethod.Delete, PlanqueChromes.ChromePath(session.Tenant, chrome.Id));
                    return status is >= 200 and <= 299 ? null
                        : w.Get("common.didnt_go_through", ("what", w.Get("chrome.remove_named", ("name", chrome.Name))), ("why", status == 0 ? w.Get("error.offline") : KiffErrors.Words(w, status)));
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Security.Cryptography.CryptographicException
                    or InvalidOperationException)
                {
                    return w.Get("common.didnt_go_through", ("what", w.Get("chrome.remove_named", ("name", chrome.Name))), ("why", w.Get("error.offline")));
                }
            },
            (chrome, lines) => Off(PlanqueChromes.PicturesPath(session.Tenant, chrome.Id), PlanqueChromes.KeepOffBody.ToArray(), lines.ThisChrome),
            lines => Off(PlanqueChromes.PicturesOffPath(session.Tenant), PlanqueChromes.OffAllBody.ToArray(), lines.OffAll),
            () => kiffAccount?.Capabilities);
    }

    /// <summary>
    /// A door "From another application"'s signed changes (the iPad's <c>signDoorRequest</c>), for whoever manages the taf on a PC
    /// that approves with its passkey, as <see cref="RemoveFor"/>: Windows Hello names the act, the passkey asserts over the
    /// method, path and exact body, and the change goes to tafs cloud with <c>KIFF-Passkey-Assertion</c>. On a PC that doesn't approve,
    /// the phone is asked for the same request (<see cref="AskedOfPhoneAsync"/>). None for anyone else.
    /// </summary>
    TafDoorSigning? DoorSigningFor(HomeTaf taf)
    {
        if (taf.Agent is not { } agent || manage?.GetValueOrDefault(agent) != true || cloudRead is null || App.Sessions.Kept() is not { } session) return null;
        if (AsksPhone(session))
            return new((method, path, body, act) => AskedOfPhoneAsync(AskCalls(session, AskService.Tafs, method.Method, path, body), act, HeldAskScreen.InHome), HomeList.Api) { OnPhone = true };
        if (!HaltResume.MayResume(session) || session.PasskeyId is not { } id) return null;
        var bearer = session.AccessToken;
        var w = App.Words;
        return new(async (method, path, body, act) =>
        {
            (string Header, string Value) signature;
            try
            {
                var passkey = new PasskeyApprover(new NamedHello(), KiffSigning.FromBase64Url(id), Features.WindowsPasskeyApprovals);
                using var _ = HelloAct.Naming(act);
                signature = (PasskeyApprover.HeaderName, await passkey.ApproveAsync(session.Tenant, method.Method, path, body, SigningTime.Next(DateTimeOffset.UtcNow)));
            }
            catch (OperationCanceledException) { return null; }
            catch (Exception e) when (e is PasskeyRefusedException or InvalidDataException or System.Runtime.InteropServices.COMException
                or System.Security.Cryptography.CryptographicException or InvalidOperationException or UnauthorizedAccessException)
            {
                return new CloudRead(null, w.Get("common.not_sent_unconfirmed"));
            }
            if (App.Sessions.Kept()?.AccessToken != bearer) return null;
            try
            {
                var (status, answer) = await KiffHttp.SignedChangeAsync(method, new Uri(HomeList.Api, path), body, bearer, w.Language, signature);
                return Answered(w, status, answer);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return CloudRead.Unreached(w); }
        }, HomeList.Api);
    }

    TafRemove? RemoveFor(HomeTaf taf)
    {
        if (taf.Agent is not { } agent || manage?.GetValueOrDefault(agent) != true || cloudRead is not { } read) return null;
        if (App.Sessions.Kept() is not { } session || !HaltResume.MayResume(session) || session.PasskeyId is not { } id) return null;
        var bearer = session.AccessToken;
        var reading = sessions;
        return new(
            async () => (await read(TafRemoval.PreviewPath(taf.Id))).Answer is { } a ? TafRemoval.PreviewWords(a) : null,
            () =>
            {
                var windowsHello = new NamedHello();
                var passkey = new PasskeyApprover(windowsHello, KiffSigning.FromBase64Url(id), Features.WindowsPasskeyApprovals);
                return TafRemoval.RemoveAsync(App.Words, taf.Id, taf.Name, taf.CardIds, taf.Revoked,
                    async path =>
                    {
                        using var _ = HelloAct.Naming(App.Words.Get("taf.remove.prompt", ("taf", taf.Name)));
                        return (PasskeyApprover.HeaderName,
                            await passkey.ApproveAsync(session.Tenant, "DELETE", path, TafRemoval.Body(), SigningTime.Next(DateTimeOffset.UtcNow)));
                    },
                    async path => (await KiffHttp.PostAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, path), TafRemoval.RevokeBody(), bearer,
                        App.Words.Language)).Status is >= 200 and <= 299,
                    async (path, signature) =>
                    {
                        try
                        {
                            var (status, body) = await KiffHttp.DeleteAsync(new Uri(HomeList.Api, path), bearer, App.Words.Language, signature: signature);
                            return Answered(App.Words, status, body);
                        }
                        catch (System.Net.Http.HttpRequestException) { return CloudRead.Unreached(App.Words); }
                    },
                    () => reading == sessions && App.Sessions.Kept()?.AccessToken == bearer);
            });
    }

    /// <summary>
    /// Who uses a taf KIFF runs, under its name, for anyone signed in (the iPad's <c>ShareLine</c>), and sharing it (P32,
    /// <see cref="Tafs.Core.Account.Shares.ApplyAsync"/>) for whoever manages it on a PC whose own passkey approves: KIFF's
    /// people, groups and shares read as the session; each new share approved by this PC's passkey behind Windows Hello; each
    /// one taken away signed by this session's TPM key. None for a taf KIFF doesn't run.
    /// </summary>
    TafSharing? ShareFor(HomeTaf taf)
    {
        if (taf.Agent is not { } agent || kiffRead is not { } read) return null;
        // The person reading is never named: KIFF's "you", else their email.
        var email = kiffAccount?.Email;
        // Taking a share away is this session's device key's to sign, passkey or none; a new one is a passkey's to approve.
        if (manage?.GetValueOrDefault(agent) != true || App.Sessions.Kept() is not { } session) return new(agent, read, email, null);
        var id = HaltResume.MayResume(session) ? session.PasskeyId : null;
        if (id is null && !TpmKey.Exists(session.KeyName)) return new(agent, read, email, null);
        var reading = sessions;
        var kiff = Tafs.Core.SignIn.DeviceSignIn.Api;
        return new(agent, read, email, (add, remove) => Tafs.Core.Account.Shares.ApplyAsync(App.Words, session.Tenant, taf.Name, agent, add, remove,
            id is null ? null : async (path, body) =>
            {
                using var _ = HelloAct.Naming(App.Words.Get("people.share.title", ("taf", taf.Name)));
                var passkey = new PasskeyApprover(new NamedHello(), KiffSigning.FromBase64Url(id), Features.WindowsPasskeyApprovals);
                return (PasskeyApprover.HeaderName, await passkey.ApproveAsync(session.Tenant, "POST", path, body, SigningTime.Next(DateTimeOffset.UtcNow)));
            },
            ConfirmHere(session, SaidInItsSheet),
            async message =>
            {
                using var key = TpmKey.Open(session.KeyName);
                return await key.SignDerAsync(message);
            },
            () => SigningTime.Next(DateTimeOffset.UtcNow),
            (method, path, body, signature) => KiffHttp.SignedChangeAsync(new HttpMethod(method), new Uri(kiff, path), body, session.AccessToken,
                App.Words.Language, signature),
            () => reading == sessions && App.Sessions.Kept()?.AccessToken == session.AccessToken), Adds: id is not null);
    }

    /// <summary>
    /// A sample taf's page, opened from its Overview line: its head (Waiting when a call of its waits), its Card bar, its
    /// Activity, its Setup's job and its Card. Refunds, the one the reference set shows, has its notes and its three Cards.
    /// </summary>
    TafOpening SampleTaf(Tafs.Core.Words.WordBook w, string key, TafTab opensOn)
    {
        var now = DateTimeOffset.UtcNow;
        var taf = SampleTafs.All(w).First(t => t.Key == key);
        var head = TafScreen.Head(w, taf.Name, taf.Colour, held.Any(h => h.Taf == taf.Name) ? "waiting" : "working");
        var activity = (Func<string, ActivityPage>)(filter => TafActivity.Sample(w, taf.Name, filter, now, TimeZoneInfo.Local));
        // Its Chat, as the iPad's sample: its greeting, with what it's doing as its Overview line says it.
        var chat = TafChat.Sample(w, taf.Name, OverviewScreen.SampleRows(w, now).FirstOrDefault(r => r.Key == key)?.Now ?? "", now);
        return key == "support"
            ? new(head, TafScreen.SampleCard(w), activity, new SetupOpening(TafSetup.SampleJob(w), TafSetup.SampleNotes(w, now)), opensOn,
                TafScreen.SampleCards(w), w.Get("common.you"), SampleChat: chat)
            // The others with their own Card and job, so every tab opens on each, as the iPad's.
            : new(head, taf.Card.Bar(w, 1), activity, new SetupOpening(w.Get($"sample.{key}.job"), []), opensOn, [taf.Card], w.Get("common.you"),
                SampleChat: chat);
    }

    /// <summary>Where Account's theme is kept, beside the session: one word, as the iPad keeps tafs.theme.</summary>
    static readonly string ThemeFile =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "tafs", "theme");

    static ElementTheme Element(ThemeChoice theme) =>
        theme switch { ThemeChoice.Light => ElementTheme.Light, ThemeChoice.Dark => ElementTheme.Dark, _ => ElementTheme.Default };

    /// <summary>Keeps the theme for the next launch. One that can't be written still shows now; it's chosen again next time.</summary>
    static void Keep(ElementTheme theme)
    {
        try
        {
            ThemeChoices.Write(ThemeFile, theme switch { ElementTheme.Light => ThemeChoice.Light, ElementTheme.Dark => ThemeChoice.Dark, _ => ThemeChoice.System });
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>A screen that isn't a sidebar row: no row stays chosen while it's open.</summary>
    void OpenBeside(Type page, object? parameter = null)
    {
        Nav.SelectedItem = null;
        ShowAccountChosen(false);
        Pages.Navigate(page, parameter);
    }

    void OnAddThisDevice(object sender, RoutedEventArgs e) => OpenPairing();

    /// <summary>Add this computer with your phone. It isn't a sidebar item: it opens from the notice, and from sign-in.</summary>
    /// For a screenshot, it stays offline: no TPM key, no Windows Hello, no claim.
    /// With no session kept it's a first sign-in, so the signed-out window opens, whose tick the phone's code waits on.
    void OpenPairing()
    {
        if (screenshot is null && App.Sessions.Kept() is null) SignIn();
        else OpenBeside(typeof(PairingPage), screenshot is not null);
    }

    /// <summary>The guide that adds a phone, while it's open.</summary>
    PhoneGuideView? phoneGuide;

    /// <summary>
    /// A yes wanted outside Coach, on a call that waits or a halted taf, and no phone to ask: what waits there is read again with the new
    /// session, and asked by its own button.
    /// </summary>
    void AddPhoneForYes()
    {
        if (screenshot is null && App.Sessions.Kept() is { } session) _ = AddPhoneAsync(session, null, null);
        else OpenPairing();
    }

    /// <summary>
    /// Something waits for a yes that this PC can't give, and it has no phone to ask. With no Windows Hello here, the guide opens over it,
    /// and what waited goes on once the phone is added (<see cref="Tafs.Core.SignIn.WaitedYes"/>). A PC with Windows Hello can approve
    /// by itself once it's added, so it goes to the page that adds it, which makes its passkey.
    /// </summary>
    /// <param name="card">The card that waits; none for what is no card, whose conversation opens alone.</param>
    async Task AddPhoneAsync(KeptSession session, string? card, string? conversation)
    {
        if (HelloHere.IsAvailable() || Content is not FrameworkElement { XamlRoot: { } root } frame)
        {
            CoachMode.Close();
            OpenPairing();
            return;
        }
        if (phoneGuide is not null) return;
        // The page about the yes comes first, once for each person, and its button opens the guide, which then doesn't say it again.
        if (await BeforeYesAsync(Tafs.Core.SignIn.FirstPages.Signer.Phone, null) != FirstPagesView.Left.Approve || phoneGuide is not null || App.Sessions.Kept()?.AccessToken != session.AccessToken) return;
        var waited = conversation is null ? null : Tafs.Core.SignIn.WaitedYes.In(session, card, conversation);
        var guide = phoneGuide = PhoneGuideView.Open(root, frame.ActualTheme, yesReadJustNow: yesShownIn == sessions);
        guide.PhoneAdded += () =>
        {
            RenewPage();
            if (waited is null || !waited.GoesOnIn(App.Sessions.Kept())) return;
            if (waited.Card is { } goesOn) CoachMode.GoOnWith(waited.Conversation, goesOn, guide.WentOn);
            else CoachMode.OpenOn(waited.Conversation);
        };
        await guide.Ended;
        phoneGuide = null;
    }

    /// <summary>Signing in: the signed-out window, the one place to, with its one tick. The sample is left for it.</summary>
    void SignIn()
    {
        if (sample) LeaveSample();
        else ShowGate(typeof(SignedOutPage));
    }

    readonly string? screenshot;

    /// <summary>Leaving the sample: the app starts again without it, on the signed-out window, as the iPad's Clear the sample leaves it.</summary>
    static void LeaveSample() => Microsoft.Windows.AppLifecycle.AppInstance.Restart(
        string.Join(' ', Environment.GetCommandLineArgs().Skip(1).Where(a => a != "--sample")));

    /// <summary>Saves the window as a PNG and quits: the screenshots posted with each PR that changes a screen.</summary>
    async Task SaveAndQuitAsync(string file)
    {
        await Task.Delay(500); // let the first layout settle
        // Launched with no input, the first focus counts as the keyboard's and draws its ring, which a person clicking
        // never sees: the same element, focused as by the pointer, keeps the shot as the screen looks.
        if (Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(Root.XamlRoot) is Control focused) focused.Focus(FocusState.Pointer);
        await Task.Delay(100);
        var bitmap = new RenderTargetBitmap();
        await bitmap.RenderAsync(Root);
        var pixels = await bitmap.GetPixelsAsync();

        using var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, pixels.ToArray());
        await encoder.FlushAsync();

        var bytes = new byte[stream.Size];
        stream.Seek(0);
        await stream.ReadAsync(bytes.AsBuffer(), (uint)bytes.Length, InputStreamOptions.None);
        await File.WriteAllBytesAsync(Path.GetFullPath(file), bytes);
        Application.Current.Exit();
    }
}
