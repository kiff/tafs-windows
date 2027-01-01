using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using Tafs.Core.Coach;
using Tafs.Core.Taf;
using KiffDrafts = Tafs.Core.Approvals.KiffDrafts;
using SetupReadsPreviews = Tafs.Core.Approvals.SetupReadsPreviews;
using KindLines = Tafs.Core.Approvals.KindLines;
using KindPicks = Tafs.Core.Approvals.KindPicks;
using MayDo = Tafs.Core.Approvals.MayDo;
using ApprovalFace = Tafs.Core.Approvals.ApprovalFace;
using MayDoGroup = Tafs.Core.Approvals.MayDoGroup;
using MayDoGroupShown = Tafs.Core.Approvals.MayDoGroupShown;
using MayDoShown = Tafs.Core.Approvals.MayDoShown;
using KindsPicked = Tafs.Core.Approvals.KindsPicked;
using ToolKinds = Tafs.Core.Approvals.ToolKinds;
using Windows.UI.ViewManagement;

namespace Tafs.App;

/// <summary>Coach mode's panel: the intro until Coach is started, then its conversation (tafs cloud's Setup).</summary>
public sealed partial class CoachPanel : UserControl
{
    /// <summary>The iPad's shadow reaches 24 past the panel's edge: a slide goes that much further, so none of it stays.</summary>
    const double ShadowReach = 24;

    /// <summary>After it has gone: the window gives focus back to what opened it.</summary>
    public event Action? Closed;

    /// <summary>How the panel reads tafs cloud, as the session; none for the sample. Given while it's open, it reads at once.</summary>
    public Func<string, Task<CloudRead>>? Read
    {
        get => read;
        set
        {
            read = value;
            if (IsOpen) _ = LoadThreadAsync();
        }
    }

    Func<string, Task<CloudRead>>? read;

    /// <summary>
    /// How the panel sends a card's answer to tafs cloud (path and body), as the session: only for someone who may use Coach;
    /// none for a screenshot. Without it, a card's Send stays off. Given while it's open, the thread is drawn again.
    /// </summary>
    public Func<string, byte[], Task<CloudRead>>? Answer
    {
        get => answer;
        set
        {
            answer = value;
            ShowChatTools();
            Redraw();
            // The list's Archive and Put back come and go with it.
            if (ChatsView.Visibility == Visibility.Visible) _ = ShowChatsAsync(showingArchived);
        }
    }

    Func<string, byte[], Task<CloudRead>>? answer;

    /// <summary>
    /// How an Agree over a notice's KIFF rows is sent: as <see cref="Answer"/>, with a planque read proof signed for it then
    /// (<c>Planque-Device-Signature</c>, never the thread read's), which tafs cloud builds the rows again from. None, and it
    /// goes as any answer, which tafs cloud refuses (409 <c>rows_none</c>).
    /// </summary>
    public Func<string, byte[], Task<CloudRead>>? AgreeSigned { get; set; }

    /// <summary>
    /// Start, as the iPad's <c>startSetup</c>, for a session that can approve; none otherwise, and Start stays off, as the
    /// iPad's behind its approval gate.
    /// </summary>
    public Func<FirstStart?, Task<StartResult>>? StartCoach
    {
        get => startCoach;
        set
        {
            startCoach = value;
            firstStart = false;
            ShowStart();
        }
    }

    Func<FirstStart?, Task<StartResult>>? startCoach;

    /// <summary>
    /// Signed in, but this PC can't approve (a view session, a key session, or a passkey session that doesn't know its
    /// passkey): the iPad's gate line, <c>approval.device_can_not_approve_approve</c>, where Start would be (its
    /// <c>ApprovalGate</c> in <c>introBefore</c>).
    /// </summary>
    public bool StartGate
    {
        get => startGate;
        set
        {
            startGate = value;
            ShowStart();
        }
    }

    bool startGate;

    /// <summary>tafs cloud answered since this session began: whether there's a Coach is known.</summary>
    bool lookedFor;

    /// <summary>The last read of whether there's a Coach didn't come through: it's read again when the internet is back, or on Try again.</summary>
    bool unread;

    /// <summary>While Start runs, as the iPad's <c>startingSetup</c>: Start says "Starting…" and is off.</summary>
    bool starting;

    /// <summary>tafs cloud has its own first start for this account that this PC can't sign: Start stays off.</summary>
    bool firstStart;

    /// <summary>Coach talks first here: no Coach yet, the box shows, and Send starts Coach's agent alone, then sends.</summary>
    bool talksFirst;

    /// <summary>
    /// Coach's start from Send, for a key or passkey session: only the talks-first way (<c>StartCalls.TalksFirstOnly</c>), so a
    /// start that changed since the box was drawn signs nothing and comes back to be read again. None, and there's no box first.
    /// </summary>
    public Func<Task<StartResult>>? TalkFirst { get; set; }

    /// <summary>
    /// A first start's Card words from this PC's own preview of its draft (<see cref="SignCheck.StepAsync"/>): what Start's
    /// screen draws as signed, and the only start it offers to sign. None, and no Card words are drawn and Start stays off.
    /// </summary>
    public Func<FirstStart, Task<SignCheck.Checked?>>? CheckStep { get; set; }

    /// <summary>KIFF's words for the start shown, once this PC's preview held them; and whether that check is still running.</summary>
    SignCheck.Checked? worded;
    FirstStart? wordedFor;
    bool wording;

    /// <summary>Coach's own control server at this app's tafs cloud, which a tools batch must connect (shown = signed).</summary>
    public string Mcp { get; set; } = CoachStart.Mcp(global::Tafs.Core.Home.HomeList.Api);

    /// <summary>tafs cloud's first start, as last read, when Start's own screen draws it (the iPad's <c>oneScreen</c>).</summary>
    FirstStart? shown;

    void ShowStart()
    {
        // The Card step whose plain list isn't exactly what the draft signs asks for no signature: no button, and it says so.
        // Nor does a start KIFF hasn't worded for this PC: Start waits while the preview runs, and stays off when it didn't hold.
        var unworded = shown is { } s && (worded is not { } k || !SignCheck.For(k, s));
        var mismatch = shown is { CardStep: true } step && !step.CardStepSigns(Mcp) || unworded && !wording;
        var on = startCoach is not null && !starting && !firstStart && !mismatch && !unworded;
        // No internet, or Windows Hello not ready, for a session that could start: its line and buttons in Start's place.
        var notReady = !startGate && startCoach is not null ? ApprovalGate.Stops() : null;
        // Signed in, and it isn't known yet whether Coach has a conversation: nothing is said of Start, or of what this PC can't do.
        // A read that failed says so above, with Try again here, and still offers no first start.
        var looking = (startGate || startCoach is not null || unread) && !lookedFor;
        StartHello.Content = !looking ? notReady : unread ? LookAgainButton()
            : new ProgressRing { IsActive = true, HorizontalAlignment = HorizontalAlignment.Center };
        // What a first start says, too, waits until it's known that there is one to offer.
        LineText.Visibility = looking ? Visibility.Collapsed : Visibility.Visible;
        Footnote.Visibility = looking || Footnote.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        StartHello.Visibility = StartHello.Content is null ? Visibility.Collapsed : Visibility.Visible;
        Start.Visibility = looking || startGate || notReady is not null || mismatch ? Visibility.Collapsed : Visibility.Visible;
        StartGateLine.Visibility = !looking && (startGate || mismatch) ? Visibility.Visible : Visibility.Collapsed;
        StartGateLine.Text = App.Words.Get(mismatch && !startGate ? "version.out_of_date_card" : "approval.device_can_not_approve_approve");
        Start.IsEnabled = on;
        Start.Style = (Style)Application.Current.Resources[on ? "TafsPrimary" : "TafsPrimaryOff"];
        // The Card step's button is the whole sentence for this PC ("Approve with your passkey"); else Start in its words.
        Start.Content = starting ? App.Words.Get("common.starting")
            : shown is { CardStep: true } card ? card.Words!.Give : shown?.Words?.Start ?? App.Words.Get("coach.start");
    }

    /// <summary>Try again, where Start would be, while it isn't known whether there's a Coach.</summary>
    Button LookAgainButton()
    {
        var again = new Button { Content = App.Words.Get("common.try_again"), HorizontalAlignment = HorizontalAlignment.Center,
            Style = (Style)Application.Current.Resources["TafsOutlineButton"] };
        AutomationProperties.SetAutomationId(again, "coach.look-again");
        again.Click += (_, _) => ReadAgain();
        return again;
    }

    /// <summary>The internet is back: whether there's a Coach is read again, where the last read didn't come through.</summary>
    internal void OnInternet()
    {
        if (IsOpen && unread) ReadAgain();
    }

    void ReadAgain()
    {
        unread = false;
        // Why a chosen conversation wasn't there goes with the read it was about; what a send said stays.
        if (thread is null) chatError = null;
        IntroError.Visibility = Visibility.Collapsed;
        ShowStart();
        _ = LoadThreadAsync();
    }

    /// <summary>
    /// Start's own screen, as the iPad's <c>SetupChatView.startScreen</c>: tafs cloud's line, then what's signed
    /// (<c>CoachToolsGiven(start: true)</c>: Coach's Cards in KIFF's words, then every group and tool under the step's
    /// details, or the batch's lines), then Start in its words and what it does. Without it, the intro as before.
    /// </summary>
    void ShowFirstStart(FirstStart? first)
    {
        shown = first is { OneScreen: true } ? first : null;
        // A new start is read from KIFF before its words are drawn or it's offered to sign.
        if (shown is not null && !ReferenceEquals(shown, wordedFor)) _ = WordAsync(shown);
        var intro = CoachScreen.Intro(App.Words);
        LineText.Text = shown?.Words!.Lead ?? intro.Line;
        LineText.Foreground = Brush(shown is null ? "TafsSoft" : "TafsInk");
        LineText.FontWeight = Microsoft.UI.Text.FontWeights.Normal;
        Footnote.Text = shown is null ? intro.Footnote : shown.Words!.Does;
        Given.Children.Clear();
        Given.Visibility = shown is null ? Visibility.Collapsed : Visibility.Visible;
        if (shown is { CardStep: true } step) ShowCardStep(step);
        else if (shown is { } s)
        {
            ShowWorded(Given, s);
            var tools = new StackPanel { Spacing = 8 };
            foreach (var group in s.Groups)
            {
                if (group.Tools.Count > 0) tools.Children.Add(Said(group.Name, 13, "TafsInk", bold: true));
                foreach (var tool in group.Tools)
                {
                    tools.Children.Add(Said(tool.Name, 14, "TafsInk", bold: true));
                    if (tool.Does.Length > 0) tools.Children.Add(Said(tool.Does, 13, "TafsInk"));
                    if (tool.Why.Length > 0) tools.Children.Add(Said(tool.Why, 13, "TafsSoft"));
                }
            }
            if (s.Groups.Count > 0 && s.Details.Length > 0)
            {
                // The step's details, folded at first, as the iPad's.
                var fold = new Button { Content = s.Details + " ⌄", MinHeight = 44, Padding = new Thickness(0), FontSize = 14,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = Brush("TafsAmberText"),
                    Style = (Style)Application.Current.Resources["TafsQuietButton"] };
                AutomationProperties.SetAutomationId(fold, "coach-start-details");
                tools.Visibility = Visibility.Collapsed;
                fold.Click += (_, _) =>
                {
                    var open = tools.Visibility == Visibility.Collapsed;
                    tools.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                    fold.Content = s.Details + (open ? " ⌃" : " ⌄");
                };
                Given.Children.Add(fold);
                Given.Children.Add(tools);
            }
            else if (s.Groups.Count > 0) Given.Children.Add(tools);
            else foreach (var line in s.Connect?.Lines ?? []) Given.Children.Add(Said(line, 14, "TafsInk"));
        }
        ShowStart();
    }

    /// <summary>
    /// The Card step before Coach's first approval, as the iPhone's <c>cardStepScreen</c> and Android's, in tafs cloud's words
    /// (<c>start.words</c>): its title; what the approval allows, what always waits for the person, how this PC signs (its
    /// passkey) and how to stop it; the plain list, each group of Coach's tools and each tool with what it does and its limit a
    /// day; then, folded under "Exactly what you sign", Coach's Cards in KIFF's own words, as signed. The box isn't drawn: tafs
    /// cloud's locked line stands in its place, else the app's own. The button is the whole sentence for this PC.
    /// </summary>
    void ShowCardStep(FirstStart step)
    {
        var w = step.Words!;
        LineText.Text = w.Title;
        LineText.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        Footnote.Visibility = Visibility.Collapsed;
        foreach (var line in new[] { w.Allows, w.Asks, w.Sign, w.Stop }) Given.Children.Add(Said(line, 14, "TafsInk"));
        foreach (var group in step.Groups.Where(g => g.Tools.Count > 0))
        {
            Given.Children.Add(Said(group.Name, 14, "TafsInk", bold: true));
            if (group.Line.Length > 0) Given.Children.Add(Said(group.Line, 13, "TafsSoft"));
            foreach (var tool in group.Tools)
            {
                var row = new StackPanel { Spacing = 2, Margin = new Thickness(12, 0, 0, 0) };
                row.Children.Add(Said(tool.Name, 14, "TafsInk", bold: true));
                if (tool.Does.Length > 0) row.Children.Add(Said(tool.Does, 13, "TafsSoft"));
                Given.Children.Add(row);
            }
        }
        // What's signed, in KIFF's own words, folded at first.
        var exact = new StackPanel { Spacing = 6, Visibility = Visibility.Collapsed };
        ShowWorded(exact, step);
        var fold = new Button { Content = w.Exact + " ⌄", MinHeight = 44, Padding = new Thickness(0), FontSize = 14,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = Brush("TafsAmberText"),
            Style = (Style)Application.Current.Resources["TafsQuietButton"] };
        AutomationProperties.SetAutomationId(fold, "coach-card-step-exact");
        fold.Click += (_, _) =>
        {
            var open = exact.Visibility == Visibility.Collapsed;
            exact.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            fold.Content = w.Exact + (open ? " ⌃" : " ⌄");
        };
        Given.Children.Add(fold);
        Given.Children.Add(exact);
        // No typing until it's approved: the locked line in the box's place, never an open box.
        var locked = Said(w.LockedLine(App.Words), 14, "TafsDim", bold: true);
        AutomationProperties.SetAutomationId(locked, "coach-composer-locked");
        Given.Children.Add(locked);
    }

    /// <summary>
    /// Coach's Cards as KIFF worded them for this PC (<see cref="worded"/>), into <paramref name="into"/>: never tafs cloud's
    /// relayed words. Until the preview holds, nothing; after one that didn't, the out-of-date line stands in Start's place.
    /// </summary>
    void ShowWorded(Panel into, FirstStart start)
    {
        if (worded is not { } k || !SignCheck.For(k, start)) return;
        if (k.CardTitle is { Length: > 0 } title) into.Children.Add(Said(title, 14, "TafsInk", bold: true));
        foreach (var card in k.Cards)
        {
            if (card.Title.Length > 0) into.Children.Add(Said(card.Title, 13, "TafsInk", bold: true));
            foreach (var line in card.Lines) into.Children.Add(Said(line, 13, "TafsSoft"));
        }
    }

    /// <summary>This PC's preview of <paramref name="start"/>, then the screen drawn again with KIFF's words, if it's still shown.</summary>
    async Task WordAsync(FirstStart start)
    {
        (wordedFor, worded, wording) = (start, null, true);
        var held = CheckStep is { } check ? await check(start) : null;
        if (!ReferenceEquals(wordedFor, start)) return;
        (worded, wording) = (held, false);
        if (ReferenceEquals(shown, start)) ShowFirstStart(start);
    }

    TextBlock Said(string text, double size, string brush, bool bold = false) => new()
    {
        Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = Brush(brush),
        FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
    };

    /// <summary>
    /// Start, as the iPad's button: <c>startSetup</c> once, then Coach's thread read again, as its <c>loadSetupThread</c>.
    /// Why it didn't start shows under the intro, as the iPad's <c>setupError</c>; closing Windows Hello says "Cancelled. Nothing changed."
    /// </summary>
    async void OnStart(object sender, RoutedEventArgs e)
    {
        if (startCoach is not { } start || starting) return;
        var gen = generation;
        starting = true;
        IntroError.Visibility = Visibility.Collapsed;
        ShowStart();
        var result = await start(shown);
        if (gen != generation) return;
        starting = false;
        firstStart = result.Outcome == StartOutcome.FirstStart;
        ShowStart();
        // Started: its conversation and box show, even with nothing in it yet.
        begun |= result.Started;
        if (result.Started)
        {
            await LoadThreadAsync();
            // A Start ends on the step that asks for Coach's tools, behind its own Windows Hello, when tafs cloud says they're
            // still to give (the iPad's coachToolsAsked): nothing is given inside Start's.
            if (gen == generation && tools is { ToGive: true } && GiveTools is not null) OnToolsRow(ToolsRow, new RoutedEventArgs());
        }
        else if (result.Why is { } why)
        {
            // What it asks to sign changed since it was shown: drawn again from tafs cloud's read, to read and approve again.
            if (result.Outcome == StartOutcome.Changed) await LoadThreadAsync();
            if (gen != generation) return;
            IntroError.Text = why;
            IntroError.Visibility = Visibility.Visible;
        }
    }

    /// <summary>
    /// How the panel sends a report of one of Coach's answers to tafs cloud (path and body), as the session, for a KIFF
    /// account: none for the sample or a screenshot, and no answer offers it. An answer that comes after the person signed
    /// out is none. Given while it's open, the thread is drawn again.
    /// </summary>
    public Func<string, byte[], Task<CloudRead?>>? Report
    {
        get => report;
        set
        {
            report = value;
            Redraw();
        }
    }

    Func<string, byte[], Task<CloudRead?>>? report;

    /// <summary>
    /// How the panel reads planque's grants, signed as this device, and a KIFF draft by its id, for the approval cards: the
    /// session's; none signed out or for a screenshot, and the cards then say they're reading the request.
    /// </summary>
    public Func<Task<IReadOnlyList<Tafs.Core.Kiff.PlanqueGrant>?>>? Grants { get; set; }

    /// <summary>
    /// Approve on an approval card, as the iPad's <c>approve</c> (<see cref="CoachApproval.ApproveAsync"/>): the card, its
    /// conversation, and the digest and draft version it showed. None signed out, for the sample or a screenshot.
    /// </summary>
    public Func<CoachCard, string?, string?, string?, Tafs.Core.Kiff.ProfileWords?, Tafs.Core.Approvals.AgentDraft?, KindsPicked?, Tafs.Core.Kiff.PlanqueGrant?, Task<ApproveResult>>? Approve { get; set; }

    /// <summary>KIFF's words for a grant's profile, read with the session and checked against it, or why not (P9).</summary>
    public Func<Tafs.Core.Kiff.PlanqueGrant, Task<(Tafs.Core.Kiff.ProfileWords? Words, string? Why)>>? ReadProfileWords { get; set; }

    /// <summary>Each grant's KIFF words as read, by its id and the digest they were read for; a read under way is in the set.</summary>
    readonly Dictionary<string, (string Digest, Tafs.Core.Kiff.ProfileWords? Words, string? Why)> profileWords = [];
    readonly HashSet<string> readingWords = [];

    /// <summary>What a sign-in came to and Coach wasn't reached to hear, by its card: told again from the card, never signed in again.</summary>
    readonly Dictionary<string, string> unsaid = [];

    /// <summary>The words shown for a grant: only those read for exactly its digest; a read starts when none is.</summary>
    (Tafs.Core.Kiff.ProfileWords? Words, string? Why) WordsFor(Tafs.Core.Kiff.PlanqueGrant grant)
    {
        if (profileWords.TryGetValue(grant.Id, out var read) && read.Digest == grant.Digest) return (read.Words, read.Why);
        if (ReadProfileWords is { } reader && readingWords.Add(grant.Id))
        {
            var gen = generation;
            _ = Read();
            async Task Read()
            {
                var (words, why) = await reader(grant);
                readingWords.Remove(grant.Id);
                if (gen != generation) return;
                profileWords[grant.Id] = (grant.Digest, words, why);
                Redraw();
            }
        }
        return (null, null);
    }

    /// <summary>A session that approves with this PC's passkey: else the approval cards keep the iPad's gate line where Approve is.</summary>
    public bool Approves { get; set; }

    /// <summary>The cards whose approval is going through, as the iPad's <c>connecting</c>: one at a time until its app's page is open.</summary>
    readonly Tafs.Core.Connections.ApprovalsUnderWay approving = new();

    /// <summary>The approval last begun: the card's id, as its page's opening names it, and the card in its own conversation.</summary>
    (string Id, string Card)? going;

    /// <summary>The app's own page is open in the browser for this card's approval: it says so, and can be told no.</summary>
    public void SignInOpened(string card, Tafs.Core.Connections.VendorSignIn page)
    {
        if (going is { } its && its.Id == card) approving.Opened(its.Card, page);
        Redraw();
    }

    /// <summary>In the buttons' place while the app's page is open: what to do there, the page again, and the card's own no.</summary>
    void SignInWaits(StackPanel box, CoachCard c, Tafs.Core.Kiff.PlanqueGrant? grant, Tafs.Core.Connections.VendorSignIn page, Button no, string answer)
    {
        var (line, open) = SignInCard.Waits(App.Words, c, grant);
        box.Children.Add(Words(line, 14, "TafsSoftText"));
        var again = new Button { Content = open, Style = (Style)Application.Current.Resources["TafsPrimary"] };
        AutomationProperties.SetAutomationId(again, "coach.sign_in.again");
        again.Click += (_, _) => _ = Windows.System.Launcher.LaunchUriAsync(page.Page);
        no.Click += (_, _) => { if (page.End(answer)) Redraw(); };
        box.Children.Add(PhonePanel.Buttons(again, no));
    }

    /// <summary>Coach's taf id, once its thread was read: what an approval's routes name.</summary>
    internal string? CoachId => coach;
    public Func<string, Task<(Tafs.Core.Approvals.AgentDraft? Draft, string? Why)>>? Drafts { get; set; }

    /// <summary>KIFF's draft read at a path as the session: the preview with the person's kinds written in (<see cref="KiffDrafts.PickedPath"/>).</summary>
    public Func<string, Task<(Tafs.Core.Approvals.AgentDraft? Draft, string? Why)>>? DraftAt { get; set; }

    /// <summary>The person's kinds on each approval's Card, and KIFF's previews for them.</summary>
    readonly KindPicks kindPicks = new();

    /// <summary>KIFF's read at a path as the session, for its preview of Setup's read Card (<see cref="KiffDrafts.SetupReadsPreviewPath"/>).</summary>
    public Func<string, Task<CloudRead>>? KiffAt { get; set; }

    /// <summary>
    /// KIFF's preview of Setup's read Card for a connection's re-ask, by grant, with the re-ask's digest it was read for: its kinds
    /// are drawn on the re-ask's card, or why it wasn't read with Try again, never once the re-ask is another.
    /// </summary>
    readonly SetupReadsPreviews setupReads = new();

    /// <summary>The grants and drafts the thread's approvals name, as last read (the iPad's <c>grants</c> and <c>setupDrafts</c>).</summary>
    IReadOnlyList<Tafs.Core.Kiff.PlanqueGrant>? grants => grantReads.All;
    readonly Dictionary<string, Tafs.Core.Approvals.AgentDraft> drafts = [];
    readonly DraftChanges draftChanges = new();

    /// <summary>Why a draft wasn't read, by its id, as the iPad's <c>setupDraftErrors</c>: said on its card, with Try again.</summary>
    readonly Dictionary<string, string> draftErrors = [];

    /// <summary>What's unfolded in the chat that shows.</summary>
    readonly OpenFolds folds = new();

    /// <summary>Which account the panel's state is for: each sign-out moves it on, so an answer or read in flight is dropped, as the iPad's <c>accountGeneration</c>.</summary>
    int generation;

    /// <summary>Signed out: the thread, Coach's id and what was answered here go, as the iPad's sign-out; the intro comes back.</summary>
    public void Forget()
    {
        generation++;
        (coach, thread, talksFirst) = (null, null, false);
        answered.Clear();
        folds.Clear();
        notes.Clear();
        cards.Clear();
        homeAsked.Clear();
        ForgetReads();
        profileWords.Clear();
        unsaid.Clear();
        drafts.Clear();
        draftErrors.Clear();
        kindPicks.Clear();
        setupReads.Clear();
        grantAsks.Clear();
        goesOn = null;
        wentOn = null;
        signed.Clear();
        approving.Clear();
        draftChanges.Forget();
        knobCards.Clear();
        knobReading.Clear();
        knobFailed.Clear();
        changeWhy.Clear();
        knobEnded.Clear();
        declinedHere.Clear();
        knobAsked.Clear();
        ThreadItems.Children.Clear();
        IntroError.Visibility = Visibility.Collapsed;
        ThreadView.Visibility = Visibility.Collapsed;
        ShapeView.Visibility = Visibility.Collapsed;
        ShapeItems.Children.Clear();
        Intro.Visibility = Visibility.Visible;
        (starting, lookedFor, unread) = (false, false, false);
        ShowFirstStart(null);
        ForgetChats();
    }

    /// <summary>Coach's id, its thread as last read, and each card's state here, as the iPad's model keeps them.</summary>
    string? coach;
    CoachThread? thread;
    readonly HashSet<string> answered = [];
    readonly KeptByCard<string> notes = new();
    readonly Dictionary<string, QuestionsCardState> cards = [];

    public CoachPanel()
    {
        InitializeComponent();
        LiveLine.Watch(CoachNoInternetText, shownBy: CoachNoInternet);
        ThreadScroll.ViewChanged += (_, _) => chatEnd.Moved(ThreadScroll.VerticalOffset, ThreadScroll.ScrollableHeight, ours: Pinner.Holding);
        // Start asks Windows Hello: while it can't confirm here, why and what to do in Start's place (beside it, in its cell:
        // a button the page's markup names stays where the markup put it).
        ApprovalGate.Changed += () => DispatcherQueue.TryEnqueue(ShowStart);
        Internet.Changed += ShowInternet;
        boxes.Went += OnWaitingWent;
        // Board 9; it paints itself in the panel's theme, and again when that changes.
        IntroArt.Child = Illustrations.CoachStarting();
        var w = App.Words;
        var intro = CoachScreen.Intro(w);
        TitleText.Text = intro.Title;
        Heading.Text = intro.Heading;
        LineText.Text = intro.Line;
        Start.Content = intro.Start;
        AutomationProperties.SetAutomationId(Start, "coach-start");
        Footnote.Text = intro.Footnote;
        AutomationProperties.SetName(Back, w.Get("common.back"));
        AutomationProperties.SetName(FullScreen, w.Get("coach.full_screen"));
        AutomationProperties.SetName(Backdrop, w.Get("coach.close_coach_mode"));
        KeyboardAccelerators.Add(Escape());
        StartChats();
        // "Taking shape" is painted in the panel's theme: again once it's in the window, and when the theme changes.
        Loaded += (_, _) => ShapeAgain();
        ActualThemeChanged += (_, _) => ShapeAgain();
    }

    static CoachMotion Motion => CoachScreen.Motion(new UISettings().AnimationsEnabled);

    bool IsOpen => Visibility == Visibility.Visible;

    /// <summary>While it's sliding out: still there, but going.</summary>
    bool closing;

    /// <summary>The keyboard waits on Back for the box, which shows once Coach's chat is read.</summary>
    bool boxNext;

    /// <summary>It slides in from the right (fades, with Windows' animations off), and focus moves to Back.</summary>
    /// <param name="animate">False to be there at once, as for a screenshot.</param>
    /// <param name="toBox">The keyboard goes on to the box once it's there, for who was just told to talk to Coach.</param>
    public void Open(bool animate = true, bool toBox = false)
    {
        if (closing)
        {
            // Opened again while it's going: it comes back.
            closing = false;
            Animate(0, 1, 1);
            return;
        }
        if (IsOpen) return;
        Fit(WindowWidth);
        var slide = animate && Motion == CoachMotion.Slide;
        var fade = animate && Motion == CoachMotion.Fade;
        Hold(slide ? Off : 0, fade ? 0 : 1, animate ? 0 : 1);
        Visibility = Visibility.Visible;
        if (animate) Animate(0, 1, 1);
        DispatcherQueue.TryEnqueue(() => Back.Focus(FocusState.Programmatic));
        boxNext = toBox;
        // Opened, a chat is read from its end.
        chatEnd.Again();
        _ = LoadThreadAsync(opens: true);
    }

    /// <summary>
    /// The conversation shown, read as the panel opens, as the iPad's <c>loadSetupThread</c>: the newest, as at launch, or the
    /// one chosen here; a new one has nothing to read yet. With messages, or once Coach was started here or a conversation
    /// chosen, it shows in place of the intro; with no Coach yet, or none, the intro stays. Only as the panel <paramref name="opens"/>
    /// may the newest be another than the one that stood there.
    /// </summary>
    async Task LoadThreadAsync(bool opens = false)
    {
        if (read is not { } reader) return;
        var (gen, mine) = (generation, conversationGen);
        CloudRead? setup = null;
        var loaded = await CoachChat.LoadAsync(App.Words, async path =>
        {
            var r = await reader(path);
            if (path == CoachStart.SetupPath) setup = r;
            return r;
        }, opens ? conversation : conversation.Standing(session, thread is not null));
        if (gen != generation || mine != conversationGen) return;
        unread = setup?.Answer is null;
        if (setup?.Answer is not { } answer)
        {
            // Nothing new is known: a conversation shown stays as it is. With none, or one chosen that isn't there yet, it says why.
            IntroError.Text = loaded.Error ?? "";
            IntroError.Visibility = Visibility.Visible;
            ShowStart();
            if (thread is null && Intro.Visibility == Visibility.Collapsed)
            {
                chatError = loaded.Error;
                ShowChatTools();
            }
            // One that stands open has a next read, whatever became of this one.
            if (thread is not null && IsOpen) Follow();
            return;
        }
        lookedFor = true;
        var served = FirstStart.Read(answer);
        threadReadAt = DateTimeOffset.UtcNow;
        ShowFirstStart(served);
        // Coach's tools still to give: its row over the box (P8).
        ShowTools(answer);
        coach = loaded.Coach;
        // Coach talks first (design/coach-talks-first-mockup, frame 2): no Coach yet, and tafs cloud's start is its agent
        // alone, which this PC sends with no Windows Hello: the box is there from the start, and Send starts Coach.
        talksFirst = coach is null && TalkFirst is not null && served is { TalksFirstStartable: true };
        if (loaded.Session is { } named && named != session)
        {
            session = named;
            // Named by tafs cloud: the box stays with its conversation, and what's typed in it too.
            ChangeBoxes(() => boxes.Named(Box, named));
        }
        if (previousAsked && coach is not null)
        {
            previousAsked = false;
            if (loaded.Thread is { } first) thread = first;
            await ShowChatsAsync(archived: false);
            return;
        }
        var shows = ShowsConversation(loaded.Thread);
        // Why it couldn't be read: under the intro, or over the box once the conversation shows.
        IntroError.Text = loaded.Error ?? "";
        IntroError.Visibility = loaded.Error is null || shows ? Visibility.Collapsed : Visibility.Visible;
        if (!shows)
        {
            ShowChatTools();
            return;
        }
        if (loaded.Error is { } why) chatError = why;
        if (loaded.Thread is { } t) thread = t;
        if (ChatsView.Visibility == Visibility.Visible) return;
        ShowConversation(toEnd: chatEnd.Follows);
        if (loaded.Thread is { } l) await ReadApprovalsAsync(l, gen);
    }

    /// <summary>
    /// What the thread's approvals name, as the iPad's <c>loadSetupThread</c> reads them: planque's grants (each digest
    /// checked), and each KIFF draft not read yet. A read that fails is said on the card (<see cref="ReadOf"/>).
    /// </summary>
    async Task ReadApprovalsAsync(CoachThread loaded, int gen)
    {
        // Sign-in cards read the same grants: a connection already connected, or signed out, says so on the card.
        var approvals = loaded.Shown.Where(s => s.Card.Kind is "approval" or "sign_in").Select(s => s.Card).ToList();
        if (approvals.Count == 0) return;
        if (Grants is { } readGrants)
        {
            var order = grantReads.Ask();
            var read = await readGrants();
            if (gen == generation && grantReads.Took(order, read, loaded.Shown.Select(s => s.Card)))
            {
                // KIFF's words that weren't read are asked for again with each read of the grants.
                ForgetUnreadWords();
            }
        }
        foreach (var id in approvals.Select(c => c.Draft).OfType<string>().Distinct()) await ReadDraftAsync(id, gen);
        await ReadSetupReadsAsync(approvals, gen);
        if (gen == generation) Redraw();
    }

    /// <summary>
    /// KIFF's preview of Setup's read Card for each re-ask an approval card waits on, unsigned, as the session: its kinds are drawn
    /// on the card, with "It only reads" pointed to the phone. One that isn't read draws no kinds: the card still says what it does,
    /// and why it wasn't read, with Try again, as a draft read's. It isn't read again until Try again.
    /// </summary>
    async Task ReadSetupReadsAsync(IReadOnlyList<CoachCard> approvals, int gen)
    {
        if (KiffAt is not { } read || grants is null) return;
        var reasks = approvals.Where(c => c.Kind == "approval")
            .Select(c => (Card: c, Grant: grants.FirstOrDefault(g => g.Id == c.Grant)))
            .Where(r => ApprovalCard.Reask(r.Card, r.Grant) is not null).Select(r => r.Grant!).DistinctBy(g => g.Id).ToList();
        foreach (var grant in reasks)
        {
            if (grant.SetupReadsAsk is not { } ask || !setupReads.Wants(grant.Id, ask)) continue;
            if (KiffDrafts.SetupReadsPreviewPath(grant.Id, ask.Tools) is not { } path) continue;
            var answer = await read(path);
            if (gen != generation) return;
            setupReads.Took(grant.Id, ask.Digest, SetupReadsPreviews.Read(App.Words, answer, grant.Id));
        }
    }

    /// <summary>KIFF's words for a connection that weren't read go, so the next time the card is drawn asks for them again.</summary>
    void ForgetUnreadWords()
    {
        foreach (var id in profileWords.Where(p => p.Value.Words is null).Select(p => p.Key).ToList()) profileWords.Remove(id);
    }

    /// <summary>
    /// One draft, as the iPad's <c>readCardDraft</c>: read, it's kept and its error goes; not read, why is kept, and a draft
    /// read before stays drawn.
    /// </summary>
    async Task ReadDraftAsync(string id, int gen)
    {
        if (Drafts is not { } readDraft) return;
        var (draft, why) = await readDraft(id);
        if (gen != generation) return;
        if (draft is not null)
        {
            if (draftChanges.Took(drafts.GetValueOrDefault(id), draft)) _ = LetGoAsync(gen);
            drafts[id] = draft;
            kindPicks.TookDraft(draft);
            draftErrors.Remove(id);
        }
        else if (why is not null) draftErrors[id] = why;
    }

    /// <summary>A card whose lines just changed has its Approve again once they stood a moment (<see cref="DraftChanges"/>).</summary>
    async Task LetGoAsync(int gen)
    {
        await Task.Delay(DraftChanges.HeldFor + TimeSpan.FromMilliseconds(100));
        if (gen == generation) Redraw();
    }

    /// <summary>A re-ask's preview KIFF wouldn't give: its reason, as a draft read's, and Try again, which reads it again.</summary>
    UIElement SetupReadsNotRead(string grant, string why)
    {
        var w = App.Words;
        var box = new StackPanel { Spacing = 6 };
        AutomationProperties.SetAutomationId(box, "approval.setup-reads-not-read");
        box.Children.Add(Words(w.Get("coach.card_draft_not_read", ("why", why)), 13, "TafsNoText"));
        var again = new HyperlinkButton
        {
            Content = w.Get("common.try_again"), FontSize = 13, Padding = new Thickness(0), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        };
        AutomationProperties.SetAutomationId(again, "approval.setup-reads-try-again");
        again.Click += async (_, _) =>
        {
            again.IsEnabled = false;
            var gen = generation;
            setupReads.ReadAgain(grant);
            if (thread is { } t)
                await ReadSetupReadsAsync(t.Shown.Where(s => s.Card.Kind == "approval").Select(s => s.Card).ToList(), gen);
            if (gen == generation) Redraw();
        };
        box.Children.Add(again);
        return box;
    }

    /// <summary>
    /// The thread, as the iPad's <c>SetupChatView.thread</c>: a time between parts an hour apart; the person's words on the
    /// right, in a brand bubble, "Answered the card above" under an answer; Coach's full width, "Worked for 12 s" above them,
    /// which opens its steps; a run's start as a line; then what ended while the person was away, and how handed tasks went.
    /// </summary>
    void ShowThread(CoachThread thread)
    {
        var w = App.Words;
        ThreadItems.Children.Clear();
        // The plan is in "Taking shape" when it shows, as the iPad's: not pinned above the thread as well.
        ShowPlan(Shaping ? null : thread.Plan);
        // Asked once the thread is drawn: Home's read can answer at once, and it draws the thread again.
        if (Tafs is { } tafs && thread.ReadHomeFor(tafs().Select(t => (t.Id, t.Agent)), homeAsked)) DispatcherQueue.TryEnqueue(() => HomeWanted?.Invoke());
        // In the order already drawn: nothing moves while Coach answers.
        var items = CoachChat.Steady(drawnOrder, thread.Drawn(Kinds));
        // Beside the thread when the panel is wide: what it has made so far, read again with it.
        ShowShape(thread);
        drawnOrder = items.Select(i => i.Id).ToList();
        (waitingCard, waitingElement) = (CoachShape.Waiting(thread, grants ?? []), null);
        for (var i = 0; i < items.Count; i++)
        {
            // A header where a day starts, in the account's zone: Today, Yesterday, or the date.
            if (ChatTime.StartsDay(items, i, ChatViews.Zone)) ThreadItems.Children.Add(ChatViews.DayHeader(w, items[i].At, Brush));
            // A card, as the iPad's SetupComponentView: the questions card in this change; the other kinds come in their own.
            if (items[i].Card is { } shown)
            {
                var before = ThreadItems.Children.Count;
                if (shown.Card.Kind == "questions") ThreadItems.Children.Add(QuestionsCard(thread, shown));
                else if (shown.Card.Kind == "notice") ThreadItems.Children.Add(Notice(shown.Card));
                else if (shown.Card.Kind == "result") ThreadItems.Children.Add(Result(thread, shown));
                else if (shown.Card.Kind == "confirm") ThreadItems.Children.Add(Confirm(thread, shown));
                else if (shown.Card.Kind == "approval") ThreadItems.Children.Add(Approval(thread, shown.Card));
                else if (shown.Card.Kind == "sign_in") ThreadItems.Children.Add(SignIn(thread, shown.Card));
                else if (shown.Card.Kind == "door") ThreadItems.Children.Add(DoorCard(shown.Card));
                else if (shown.Card.Kind == "knob") ThreadItems.Children.Add(KnobCard(shown.Card));
                // An ask_taf with no words hands nothing over: no card, as on Linux.
                else if (shown.Card.Kind == "ask_taf") { if (!string.IsNullOrWhiteSpace(shown.Card.Text)) ThreadItems.Children.Add(AskTafCard(shown.Card)); }
                else if (shown.Card.Kind == "app_event") ThreadItems.Children.Add(AppEvent(thread, shown.Card));
                else if (OtherDeviceCard.Of(w, thread, shown, ChatViews.Zone) is { } other) ThreadItems.Children.Add(OtherDevice(other));
                if (shown == waitingCard && ThreadItems.Children.Count > before) waitingElement = ThreadItems.Children[^1] as FrameworkElement;
                continue;
            }
            var m = items[i].Message!;
            // As the iPad's ChatBubble: a run's start is a line, inside either branch, so its work and answered line still show.
            if (m.From == ChatFrom.Owner)
            {
                var said = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(48, 0, 0, 0) };
                var words = CoachChat.OwnerWords(w, m.Text, thread.Shown);
                if (m.Kickoff) said.Children.Add(Kickoff(m));
                else if (words.Length > 0) said.Children.Add(ChatViews.OwnerBubble(words, Brush));
                // The files sent with it, each opening again on a tap, as in a taf's chat.
                if (m.Files is { Count: > 0 } files && coach is { } c && Read is { } read)
                    said.Children.Add(ChatViews.MessageFiles(files, Brush, async file =>
                    {
                        // Not opened: why, where the panel says what went wrong.
                        if (await AttachTray.OpenAsync(c, file, read) is { } why) { chatError = why; ShowChatTools(); }
                    }, new PhotoChat(c, read, () => ChatPhotos.Of(items.Select(i => i.Message).OfType<ChatMessage>()))));
                if (m.Answers is not null) said.Children.Add(ChatViews.AnsweredCardLine());
                // When it was sent, small, under it; a run's start keeps its own line.
                if (said.Children.Count > 0 && !m.Kickoff) said.Children.Add(ChatViews.SentTime(w, m.At, own: true, Brush));
                if (said.Children.Count > 0) ThreadItems.Children.Add(ChatPinner.Own(said, m.Text));
            }
            else
            {
                var said = new StackPanel { Spacing = 6 };
                if (m.Work is { } work) said.Children.Add(WorkSummary(work, items[i].Id));
                if (m.Kickoff) said.Children.Add(Kickoff(m));
                else
                {
                    // Coach's words as Markdown, as the iPad's MarkdownText: no symbol shows as written.
                    var text = Revealing(m);
                    said.Children.Add(text);
                    // The answer's menu, Report this answer, on an answer the person can report (the iPad's reportable).
                    if (AnswerReport.Can(m, kiff: report is not null)) text.ContextFlyout = said.ContextFlyout = ReportMenu(m);
                    // When it was sent, small, under it.
                    said.Children.Add(ChatViews.SentTime(w, m.At, own: false, Brush));
                }
                ThreadItems.Children.Add(said);
            }
        }
        // The waiting card's pill, once the thread is laid out.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, ShowNeedsYouPill);
        var away = thread.Lines.Where(l => l.Away).ToList();
        if (away.Count > 0)
        {
            var box = new StackPanel { Spacing = 6 };
            var title = Words(w.Get("coach.away"), 14, "TafsInkText");
            title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            box.Children.Add(title);
            foreach (var line in away) box.Children.Add(Words($"{line.Taf}: {line.Said}", 13, "TafsSoftText"));
            ThreadItems.Children.Add(new Border { Child = box, Padding = new Thickness(12), CornerRadius = new CornerRadius(14),
                Background = Brush("TafsRaised") });
        }
        foreach (var line in thread.Lines.Where(l => !l.Away))
            ThreadItems.Children.Add(Words($"↳ {line.Taf}: {line.Said}", 13, "TafsSoftText"));
    }

    /// <summary>
    /// The answer's menu, as the iPad's <c>reportable</c>: Report this answer, with its flag, opening the report. Copy stays
    /// for a selection (Ctrl+C), as the iPad's text selection does beside its menu.
    /// </summary>
    MenuFlyout ReportMenu(ChatMessage m)
    {
        var w = App.Words;
        var item = new MenuFlyoutItem { Text = w.Get("report.menu"), Icon = new FontIcon { Glyph = "" } };
        item.Click += async (_, _) =>
        {
            if (report is not { } send) return;
            var shownFor = coach;
            await new ReportAnswerDialog(XamlRoot, (reason, note) => AnswerReport.SendAsync(w, send, shownFor, m, reason, note)).ShowAsync();
        };
        return new MenuFlyout { Items = { item } };
    }

    /// <summary>
    /// A notice, as the iPad's <c>SetupComponentView.notice</c>: its title at 14 in its tone's colour (the red, the amber, the
    /// green, else soft), its words in the ink, on its tone at 10%.
    /// </summary>
    Border Notice(CoachCard c)
    {
        var tone = c.Tone switch { "error" => "TafsNo", "warning" => "TafsAmber", "success" => "TafsOk", _ => "TafsSoft" };
        var words = new StackPanel { Spacing = 4 };
        if (c.Title is { } title)
        {
            var head = Words(title, 14, "TafsInkText");
            head.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            head.Foreground = Brush(tone);
            words.Children.Add(head);
        }
        words.Children.Add(Words(c.Text ?? "", 14, "TafsInkText"));
        // Served with KIFF's rows, the text is only the lead-in: the rows below are what's agreed to (kiff/tafs docs/coach.md,
        // "The notice's rows"), as on Android, the iPhone and the Mac. Every word is KIFF's or the rule's.
        if (c.AgreeableRows is { } groups)
        {
            if (c.CardTitleDrawn is { } cardTitle)
            {
                var head = Words(cardTitle, 14, "TafsInkText");
                head.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                head.Margin = new Thickness(0, 6, 0, 0);
                AutomationProperties.SetAutomationId(head, "coach.notice-card-title");
                words.Children.Add(head);
            }
            foreach (var group in groups)
            {
                if (group.Title is { } ruleTitle)
                {
                    var rule = Words(ruleTitle, 14, "TafsInkText");
                    rule.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                    rule.Margin = new Thickness(0, 6, 0, 0);
                    AutomationProperties.SetAutomationId(rule, "coach.notice-rule-title");
                    words.Children.Add(rule);
                }
                foreach (var line in group.Rows.SelectMany(r => r))
                {
                    var row = Words(line, 14, "TafsSoftText");
                    AutomationProperties.SetAutomationId(row, "coach.notice-row");
                    words.Children.Add(row);
                }
            }
        }
        return new Border { Child = words, Padding = new Thickness(12), CornerRadius = new CornerRadius(14), Background = Faint(tone, 0.10) };
    }

    /// <summary>The account's tafs, as Home last listed them: a result card names and opens the taf it handed over.</summary>
    public Func<IReadOnlyList<Tafs.Core.Home.HomeTaf>>? Tafs { get; set; }

    /// <summary>A result card's Open: the taf's page, by its tafs cloud id; Coach closes, as the iPad's beside the sidebar.</summary>
    public event Action<string>? TafChosen;

    /// <summary>An improvement's "See version 2": the taf's Card › Versions, by its tafs cloud id, where it's tried or installed.</summary>
    public event Action<string>? VersionsChosen;

    /// <summary>A result card's Choose a plan: Plan &amp; usage, where a plan is chosen, as the iPad's <c>usageRequested</c>.</summary>
    public event Action? PlanChosen;

    /// <summary>A hand-over set up whose taf isn't on Home's list yet: the window reads Home again, once for each card.</summary>
    public event Action? HomeWanted;

    /// <summary>The result cards Home was read again for.</summary>
    readonly HashSet<string> homeAsked = [];

    /// <summary>
    /// A result, as the iPad's <c>SetupComponentView.result</c>: a new taf's hand-over, or an improvement's when it names the
    /// taf it improves. Both on the panel with a green edge, their eyebrow in the green, Coach's words at 15.
    /// </summary>
    Border Result(CoachThread thread, ShownCard shown)
    {
        var c = shown.Card;
        var w = App.Words;
        var tafs = Tafs?.Invoke() ?? [];
        var panel = new StackPanel { Spacing = 12 };
        TextBlock Line(string text, double size, string style)
        {
            var line = Words(text, size, style);
            panel.Children.Add(line);
            return line;
        }
        Button Wide(string text, string style)
        {
            var button = new Button { Content = text, Style = (Style)Application.Current.Resources[style], HorizontalAlignment = HorizontalAlignment.Stretch };
            panel.Children.Add(button);
            return button;
        }
        void Eyebrow(string text) => panel.Children.Add(new TextBlock { Text = text.ToUpper(new System.Globalization.CultureInfo(w.Language)),
            Style = (Style)Application.Current.Resources["TafsEyebrow"], Foreground = Brush("TafsOk"), TextWrapping = TextWrapping.Wrap });
        if (c.Taf is { Improves: not null })
        {
            var improved = Improved(c);
            var name = improved?.Name ?? c.Taf.Name;
            Eyebrow(w.Get("coach.result.new_version", ("taf", c.Taf.Name)));
            Line(c.Text ?? "", 15, "TafsInkText");
            if (c.Taf.Note is { Length: > 0 } note) Line(note, 13, "TafsSoftText");
            var (state, version, why) = thread.Improvement(shown.Ref);
            switch (state)
            {
                // Its Versions, as the iPad's: where the new version is tried or installed; the line when the taf isn't listed.
                case ImprovementState.Made:
                    if (improved is not null)
                    {
                        var listed = ListedVersions(improved.Id, version);
                        if ((declinedHere.GetValueOrDefault((improved.Id, version)) ?? listed?.DeclinedOf(w, version)) is { } no)
                        {
                            Line(no, 14, "TafsSoftText");
                            break;
                        }
                        Wide(w.Get("coach.result.see_version", ("version", version.ToString(System.Globalization.CultureInfo.InvariantCulture))), "TafsPrimary")
                            .Click += (_, _) => SeeVersions(improved.Id);
                        // Its yes is on its Versions, where its Card is read; its no is here as well, as on every card of a change.
                        if (listed?.Waits(version) == true && Installing?.Invoke(improved.Id) is { } install) panel.Children.Add(DeclineButton(improved.Id, version, install));
                        if (changeWhy.GetValueOrDefault((improved.Id, version)) is { } whyNot) Line(whyNot, 13, "TafsNoText");
                    }
                    else Line(w.Get("coach.result.version_made", ("version", version.ToString())), 13, "TafsDimText");
                    break;
                case ImprovementState.Failed:
                    Line(CoachChat.NotImproved(w, name, why!), 13, "TafsNoText");
                    Line(w.Get("coach.coach_knows"), 13, "TafsDimText");
                    break;
                default:
                    var preparing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                    preparing.Children.Add(new ProgressRing { IsActive = true, Width = 16, Height = 16, Foreground = Brush("TafsSoft") });
                    preparing.Children.Add(new TextBlock { Text = w.Get("coach.result.preparing") });
                    var off = Wide("", "TafsPrimaryOff");
                    off.Content = preparing;
                    off.IsEnabled = false;
                    break;
            }
        }
        else
        {
            // The name the taf got once started: tafs cloud gives a taken name the first free "Rae 2", so Coach's may be another taf's.
            var listed = c.Taf is { } t ? tafs.FirstOrDefault(x => x.Agent == t.Agent) : null;
            var name = listed?.Name ?? c.Taf?.Name ?? "";
            var open = listed is not null && listed.Name != c.Taf?.Name ? w.Get("coach.result.open", ("taf", name)) : c.Yes ?? w.Get("coach.result.see_it", ("taf", name));
            Eyebrow(w.Get("coach.result.set_up", ("taf", name)));
            Line(c.Text ?? "", 15, "TafsInkText");
            var (state, why) = thread.HandOver(shown.Ref, listed is not null);
            if (state == HandOverState.SetUp)
            {
                if (thread.PlanNeeded(shown.Ref) is { } words)
                {
                    // Made with no plan, so nothing runs yet: tafs cloud's words, then where a plan is chosen.
                    Line(words, 14, "TafsAmberWords").FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                    Wide(w.Get("usage.choose_plan"), "TafsOutlineButton").Click += (_, _) => PlanChosen?.Invoke();
                }
                if (listed is not null) Wide(open, "TafsPrimary").Click += (_, _) => TafChosen?.Invoke(listed.Id);
                else Line(w.Get("coach.setting_up", ("name", name)), 13, "TafsDimText");
            }
            else if (state == HandOverState.Failed)
            {
                Line(CoachChat.NotSetUp(w, name, why!), 13, "TafsNoText");
                Line(w.Get("coach.coach_knows"), 13, "TafsDimText");
            }
            else Line(w.Get("coach.setting_up", ("name", name)), 13, "TafsDimText");
        }
        return new Border { Style = (Style)Application.Current.Resources["TafsCard"], BorderBrush = Brush("TafsOk"), Child = panel };
    }

    /// <summary>
    /// A confirm, as the iPad's <c>SetupComponentView.confirm</c>: Coach's question at 15 and its options as capsules at 14,
    /// each answering the card with its value; while it's sent, faded and off. Answered, one line: "Live or test? · Test
    /// mode". Off for someone who may not answer Coach, as Send answers is. One that agrees to rules this PC didn't draw above
    /// it, or that tafs cloud doesn't say is agreeable (<see cref="CoachCard.MayAgree"/>), offers no Agree, so nothing is agreed to unseen: it says the rules didn't
    /// come through, offers Try again (the thread is read again, so Agree shows once the notice is there) and keeps its other
    /// answers ("Change them"), which agree to nothing. As on Android, the Mac and the iPhone.
    /// </summary>
    StackPanel Confirm(CoachThread thread, ShownCard shown)
    {
        var c = shown.Card;
        var w = App.Words;
        var box = new StackPanel { Spacing = 8 };
        if (thread.AnswerTo(c.Id) is { } reply)
        {
            var asked = (c.Text ?? w.Get("coach.questions.the_question")) + " · ";
            var chosen = c.Options?.FirstOrDefault(o => o.Value == reply.Text)?.Label ?? reply.Text;
            box.Children.Add(reply.Text == CardReply.Noted ? QuestionsCardView.Outcome(asked + reply.NotedLine(w), Brush, "\uE74B", "TafsDim")
                : QuestionsCardView.Outcome(asked + chosen, Brush));
            return box;
        }
        box.Children.Add(Words(c.Text ?? "", 15, "TafsInkText"));
        var busy = answered.Contains(thread.CardRef(c.Id));
        var unseen = !CoachCard.MayAgree(shown, thread.Shown);
        // The digest of the rows drawn now, kept with this drawing: an Agree sends it, never rows read in after.
        var drawn = CoachCard.DrawnDigest(shown, thread.Shown);
        if (unseen)
        {
            RulesNotShown(box, "coach.confirm");
        }
        var row = new WrapRow { Spacing = 8 };
        foreach (var option in (c.Options ?? []).Where(o => !unseen || o.Value != CoachCard.Agree))
        {
            var choice = new Button { Content = option.Label, Style = (Style)Application.Current.Resources["TafsBox"], FontSize = 14, Foreground = Brush("TafsInk"),
                Background = Brush("TafsPanel"), BorderBrush = Faint("TafsInk", 0.18), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), MinHeight = 36,
                Padding = new Thickness(14, 9, 14, 9), IsEnabled = !busy && answer is not null, Opacity = busy ? 0.45 : 1 };
            choice.Click += (_, _) => _ = AnswerAsync(thread, c.Id, option.Value, option.Value == CoachCard.Agree ? drawn : null);
            row.Children.Add(choice);
        }
        box.Children.Add(row);
        if (notes.Of(thread, c.Id) is { } note) box.Children.Add(QuestionsCardView.Note(note, Brush));
        return box;
    }

    /// <summary>The rules a confirm or an approval stands on aren't drawn above it: said, with Try again, which reads the thread again.</summary>
    void RulesNotShown(StackPanel box, string id)
    {
        var line = Words(App.Words.Get("coach.rules_not_shown"), 14, "TafsAmberText");
        AutomationProperties.SetAutomationId(line, id + "-no-rules");
        box.Children.Add(line);
        var again = new HyperlinkButton { Content = App.Words.Get("common.try_again"), FontSize = 14, Padding = new Thickness(0),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, MinHeight = 36 };
        AutomationProperties.SetAutomationId(again, id + "-rules-try-again");
        // On again once the read is done: a read that draws nothing new leaves this card, and its Try again, as they were.
        again.Click += async (_, _) => { again.IsEnabled = false; try { await LoadThreadAsync(); } finally { again.IsEnabled = true; } };
        box.Children.Add(again);
    }

    /// <summary>The plan pinned above the thread is folded to its step in progress until opened, so the chat comes first.</summary>
    bool planOpen;

    /// <summary>
    /// The plan, as the iPad's <c>SetupPlan</c>: "PLAN · 2 OF 5" and the step it's at, with its mark; a tap opens every step
    /// (the active one in bold, a skipped one struck through, those to come dimmed), and folds it again.
    /// </summary>
    void ShowPlan(ShownCard? plan)
    {
        PlanHost.Visibility = plan is null ? Visibility.Collapsed : Visibility.Visible;
        if (plan is null) return;
        var w = App.Words;
        var steps = plan.Card.Steps ?? [];
        var now = PlanStep.Current(steps);
        var head = new Grid { ColumnSpacing = 10 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var mark = now is null ? null : StepMark(now.Status);
        if (mark is not null) head.Children.Add(mark);
        var words = new StackPanel { Spacing = 2 };
        var progress = w.Get("coach.plan.progress", ("done", steps.Count(s => s.Status == "done").ToString()), ("total", steps.Count.ToString()));
        words.Children.Add(new TextBlock { Style = (Style)Application.Current.Resources["TafsEyebrow"], Text = progress.ToUpper(new System.Globalization.CultureInfo(w.Language)) });
        var at = Words(now?.Label ?? plan.Card.Title ?? w.Get("coach.plan_title"), 14, "TafsInkText");
        at.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        at.TextWrapping = TextWrapping.NoWrap;
        at.TextTrimming = TextTrimming.CharacterEllipsis;
        words.Children.Add(at);
        Grid.SetColumn(words, 1);
        head.Children.Add(words);
        var chevron = new FontIcon { FontSize = 12, Foreground = Brush("TafsDim") };
        Grid.SetColumn(chevron, 2);
        head.Children.Add(chevron);
        var toggle = new Button { Content = head, Style = (Style)Application.Current.Resources["TafsQuietButton"], Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(toggle, $"{progress}, {at.Text}");
        var all = new StackPanel { Spacing = 8 };
        foreach (var step in steps)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            row.Children.Add(StepMark(step.Status));
            var label = Words(step.Label, 14, step.Status is "pending" or "skipped" ? "TafsDimText" : "TafsInkText");
            if (step.Status == "skipped") label.TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough;
            if (step.Status == "active") label.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            row.Children.Add(label);
            all.Children.Add(row);
        }
        // Folding changes what shows in place, so the button keeps its focus.
        void Fold()
        {
            if (mark is not null) mark.Visibility = planOpen ? Visibility.Collapsed : Visibility.Visible;
            at.Visibility = planOpen ? Visibility.Collapsed : Visibility.Visible;
            all.Visibility = planOpen ? Visibility.Visible : Visibility.Collapsed;
            chevron.Glyph = planOpen ? "\uE70E" : "\uE70D";
            AutomationProperties.SetHelpText(toggle, w.Get(planOpen ? "coach.folds_plan" : "coach.shows_whole_plan"));
        }
        toggle.Click += (_, _) => { planOpen = !planOpen; Fold(); };
        Fold();
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(toggle);
        panel.Children.Add(all);
        PlanHost.Child = new Border { Style = (Style)Application.Current.Resources["TafsCard"], Child = panel };
    }

    /// <summary>
    /// A plan step's mark, as the iPad's <c>StepMark</c>, 18 across: done, a tick on the green; failed, a cross on the red; at
    /// work, a ring in the amber; to do, a faint ring. Narrator reads its status, as the iPad's.
    /// </summary>
    Grid StepMark(string status)
    {
        var mark = new Grid { Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center };
        var circle = new Microsoft.UI.Xaml.Shapes.Ellipse();
        switch (status)
        {
            case "done" or "failed":
                circle.Fill = Brush(status == "done" ? "TafsOk" : "TafsNo");
                mark.Children.Add(circle);
                mark.Children.Add(new FontIcon { Glyph = status == "done" ? "\uE73E" : "\uE711", FontSize = 9, FontWeight = Microsoft.UI.Text.FontWeights.Black,
                    Foreground = Brush("TafsOnFill") });
                break;
            case "active":
                circle.Stroke = Brush("TafsAmber");
                circle.StrokeThickness = 2.5;
                mark.Children.Add(circle);
                break;
            default:
                circle.Stroke = Faint("TafsInk", 0.25);
                circle.StrokeThickness = 1.5;
                mark.Children.Add(circle);
                break;
        }
        AutomationProperties.SetName(mark, status);
        return mark;
    }

    /// <summary>A theme colour at a fraction of its opacity, as the iPad's <c>.opacity</c>.</summary>
    Microsoft.UI.Xaml.Media.SolidColorBrush Faint(string key, double alpha)
    {
        var c = ((Microsoft.UI.Xaml.Media.SolidColorBrush)Brush(key)).Color;
        c.A = (byte)Math.Round(c.A * alpha);
        return new(c);
    }

    /// <summary>
    /// The kinds of card drawn so far: the others come in their own changes, their answers in bubbles until then. Every kind the
    /// thread draws below is listed here: a kind left out is never drawn, whatever draws it.
    /// </summary>
    static readonly string[] Kinds = ["questions", "notice", "result", "confirm", "approval", "sign_in", "door", "knob", "app_event", "ask_taf"];

    /// <summary>
    /// A sign-in, as the iPad's <c>SetupChatView.signIn</c>: "Needs you · sign in", "Sign in at Gmail", the line that the vendor's
    /// own page opens, tafs cloud's line when the sign-in is wider than the job, the button and where it goes, then Not now.
    /// Answered, one line. The button signs in here, by a tap or with this PC's passkey, or asks the phone (<see cref="SignInCard.Press"/>);
    /// before it, the request it approves, in planque's words and KIFF's: nothing is signed that isn't shown.
    /// </summary>
    UIElement SignIn(CoachThread thread, CoachCard c)
    {
        var w = App.Words;
        var grant = grantReads.For(thread, c);
        var (state, why) = SignInCard.State(thread, c, grant);
        if (unsaid.TryGetValue(thread.CardRef(c.Id), out var untold) && thread.AnswerTo(c.Id)?.Text != untold)
        {
            var again = new StackPanel { Spacing = 10 };
            again.Children.Add(Words(SignInCard.Title(w, c, grant), 20, "TafsInkText"));
            again.Children.Add(Words(notes.Of(thread, c.Id) ?? w.Get("coach.answer_did_not_reach_setup"), 13, "TafsNoText"));
            var tell = new Button { Content = w.Get("common.try_again"), HorizontalAlignment = HorizontalAlignment.Stretch,
                Style = (Style)Application.Current.Resources["TafsPrimary"], IsEnabled = !answered.Contains(thread.CardRef(c.Id)) };
            AutomationProperties.SetAutomationId(tell, "coach.sign_in.tell_again");
            tell.Click += (_, _) => _ = AnswerAsync(thread, c.Id, untold);
            again.Children.Add(tell);
            return Framed(again, false);
        }
        if (EndedAsk.Of(thread, c, grant) is { } over) return EndedLine(over);
        if (state == ApprovalState.Noted) return QuestionsCardView.Outcome(thread.AnswerTo(c.Id)!.NotedLine(w), Brush, "\uE74B", "TafsDim");
        if (state is ApprovalState.Done or ApprovalState.Declined)
            return QuestionsCardView.Outcome(SignInCard.Outcome(w, c, grant, state), Brush,
                state == ApprovalState.Done ? "\uEC61" : "\uECC9", state == ApprovalState.Done ? "TafsOk" : "TafsDim");
        var failed = state == ApprovalState.Failed;
        var box = new StackPanel { Spacing = 10 };
        var upper = new System.Globalization.CultureInfo(w.Language);
        var eyebrow = Words(w.Get(failed ? "coach.did_not_go_through_sign" : "coach.sign_in.eyebrow").ToUpper(upper), 11, "TafsEyebrow");
        eyebrow.Foreground = Brush(failed ? "TafsNo" : "TafsAmber");
        box.Children.Add(eyebrow);
        var title = Words(SignInCard.Title(w, c, grant), 20, "TafsInkText");
        title.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
        box.Children.Add(title);
        if (failed) box.Children.Add(Words(why is null ? w.Get("coach.answer.failed") : w.Get("coach.answer.failed_why", ("value", why)), 14, "TafsNoText"));
        box.Children.Add(Words(w.Get("coach.sign_in_note"), 14, "TafsSoftText"));
        // A sign-in wider than the job, in tafs cloud's words, before the button.
        if (c.Wider is { } wider) box.Children.Add(Wider(wider));
        var press = SignInCard.Press(thread, c, grant, Approves, AskPhone is null ? null : AskTenant, taps: SignInHere is not null);
        var busy = approving.Holds(thread.CardRef(c.Id)) || (answered.Contains(thread.CardRef(c.Id)) && !failed);
        if (approving.Page(thread.CardRef(c.Id)) is { } page)
        {
            SignInWaits(box, c, grant, page, new Button { Content = w.Get("common.not_now"), Style = (Style)Application.Current.Resources["TafsOutlineButton"] }, "not now");
            return Framed(box, failed);
        }
        if (press == SignInPress.Here && grant is { } signs)
        {
            if (signs.Text is { Length: > 0 } text) box.Children.Add(Words(text, 14, "TafsInkText"));
            var (kiffWords, wordsWhy) = signs.Profile is null ? (null, null) : WordsFor(signs);
            if (kiffWords is not null)
                foreach (var line in kiffWords.Lines) box.Children.Add(Words(line.Text, 13, line.Caution ? "TafsAmberWords" : "TafsSoftText"));
            else if (signs.Profile is not null)
                box.Children.Add(Words(wordsWhy ?? w.Get("connect.profile_words_unread"), 13, wordsWhy is null ? "TafsSoftText" : "TafsNoText"));
            var on = SignInHere is not null && answer is not null && !busy && (signs.Profile is null || kiffWords is not null);
            var open = new Button
            {
                Content = approving.Its(thread.CardRef(c.Id)) ? w.Get("connect.opening_sign_in") : SignInCard.Button(w, c, grant, failed), IsEnabled = on,
                HorizontalAlignment = HorizontalAlignment.Stretch, Style = (Style)Application.Current.Resources[on ? "TafsPrimary" : "TafsPrimaryOff"],
            };
            AutomationProperties.SetAutomationId(open, "coach.sign_in.open");
            open.Click += (_, _) => _ = SignInAsync(c, signs, kiffWords);
            box.Children.Add(ApprovalGate.Wrap(open, hello: false));
        }
        // Ended at planque: why is above, and Not now under it.
        else if (press == SignInPress.Over) { }
        // The phone's ask in the button's place, kept while one is under way; else where it's approved.
        else if (Approves && grant is null)
        {
            // This PC signs in here, once planque's grant is read.
            var waits = new Button
            {
                Content = SignInCard.Button(w, c, null, failed), IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Stretch,
                Style = (Style)Application.Current.Resources["TafsPrimaryOff"],
            };
            AutomationProperties.SetAutomationId(waits, "coach.sign_in.open");
            if (c.Grant is not null) box.Children.Add(ReadLine(ReadOf(c, grant)));
            box.Children.Add(waits);
        }
        else if (Approves && grant is { DigestMatches: false }) box.Children.Add(Words(w.Get("connect.request_does_not_match_what"), 13, "TafsNoText"));
        else
        {
            if (grant is null && c.Grant is not null) box.Children.Add(ReadLine(ReadOf(c, grant)));
            box.Children.Add(GrantAskArea(thread, c, grant) ?? Words(w.Get("approval.device_can_not_approve_approve"), 13, "TafsSoftText"));
        }
        var opens = Mono(SignInCard.Opens(w, c), 12, "TafsDim");
        opens.HorizontalAlignment = HorizontalAlignment.Center;
        box.Children.Add(opens);
        if (!failed || thread.AnswerTo(c.Id) is null)
        {
            var notNow = new Button
            {
                Content = w.Get("common.not_now"), HorizontalAlignment = HorizontalAlignment.Center, FontSize = 14, Foreground = Brush("TafsDim"),
                Style = (Style)Application.Current.Resources["TafsQuietButton"],
                IsEnabled = answer is not null && !busy,
            };
            notNow.Click += (_, _) => _ = AnswerAsync(thread, c.Id, "not now");
            box.Children.Add(notNow);
        }
        if (notes.Of(thread, c.Id) is { } note) box.Children.Add(Words(note, 13, "TafsNoText"));
        return Framed(box, failed);
    }

    /// <summary>KIFF's lines on a card to approve, as this panel is drawn (<see cref="MayDoView"/>).</summary>
    UIElement MayDoSection(MayDoShown m, bool next, string draft, UIElement? kinds = null) => MayDoView.Section(m, folds, draft, Brush, next, kinds);

    /// <summary>
    /// What the Card being approved may do, by kind, as the iPad's: KIFF's count of tools it doesn't know, then each kind
    /// with its rule, and each tool under it. A tool's mark (known, not known, guessed) says why when tapped. Display only:
    /// changing a kind and signing it come in their own changes.
    /// </summary>
    UIElement KindsSection(KindLines kinds, string draft)
    {
        var section = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8, 0, 0) };
        AutomationProperties.SetAutomationId(section, "approval.kinds");
        section.Children.Add(Words(kinds.Heading.ToUpper(new System.Globalization.CultureInfo(App.Words.Language)), 11, "TafsEyebrow"));
        if (kinds.UnknownCount is { } unknown) section.Children.Add(Words(unknown, 13, "TafsAmberWords"));
        if (kinds.Refused is { } refused) section.Children.Add(Words(refused, 13, "TafsNoText"));
        foreach (var group in kinds.Groups)
        {
            section.Children.Add(Words(group.Heading, 13, "TafsInkText"));
            // For an access gate: which calls ask or are closed, then what the tool's other calls get, as KIFF serves them.
            foreach (var accessLine in group.Lines) section.Children.Add(Words(accessLine, 12, "TafsSoftText"));
            foreach (var row in group.Rows)
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(12, 0, 0, 0) };
                line.Children.Add(Words(row.Title, 13, "TafsSoftText"));
                section.Children.Add(line);
                // "It only reads", said back before OK keeps it; on a picked row, its class's name takes it back.
                if (row.SayReads is { } say)
                {
                    var sayButton = new HyperlinkButton { Content = say.Say, FontSize = 12, Padding = new Thickness(0) };
                    AutomationProperties.SetAutomationId(sayButton, "kinds.say_reads." + row.Action);
                    var action = row.Action;
                    sayButton.Click += async (_, _) =>
                    {
                        var ask = new ContentDialog
                        {
                            XamlRoot = XamlRoot, Content = new TextBlock { Text = say.Said, TextWrapping = TextWrapping.Wrap },
                            PrimaryButtonText = App.Words.Get("common.ok"), CloseButtonText = App.Words.Get("common.cancel"),
                            DefaultButton = ContentDialogButton.Close,
                        };
                        if (await ask.ShowAsync() == ContentDialogResult.Primary) await SayReadsAsync(draft, action);
                    };
                    line.Children.Add(sayButton);
                }
                else if (row.TakeBack is { } back)
                {
                    var backButton = new HyperlinkButton { Content = back, FontSize = 12, Padding = new Thickness(0) };
                    AutomationProperties.SetAutomationId(backButton, "kinds.unsay_reads." + row.Action);
                    var action = row.Action;
                    backButton.Click += async (_, _) => await SayReadsAsync(draft, action);
                    line.Children.Add(backButton);
                }
                if (row.Picked && row.Mark is { } saidMark) line.Children.Add(Words(saidMark, 12, "TafsAmberWords"));
                if (row.Mark is not { } mark) continue;
                // A mark with no why (a tool KIFF doesn't know that a Card signs a read and counts) is still drawn, as a plain line.
                if (row.Why is not { } whyWords)
                {
                    if (!row.Picked) line.Children.Add(Words(mark, 12, "TafsAmberWords"));
                    continue;
                }
                var why = Words(whyWords, 12, "TafsSoftText");
                (why.Margin, why.Visibility) = (new Thickness(12, 0, 0, 0), Visibility.Collapsed);
                var button = new HyperlinkButton { Content = mark, FontSize = 12, Padding = new Thickness(0) };
                AutomationProperties.SetName(button, $"{row.Title}: {mark}");
                button.Click += (_, _) => why.Visibility = why.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
                line.Children.Add(button);
                section.Children.Add(why);
            }
        }
        return section;
    }

    /// <summary>
    /// tafs cloud's line for a sign-in wider than the job, in amber after a warning mark, as one thing Narrator reads: the
    /// sign-in asks for more access than the taf uses, and the taf still uses only its own tools.
    /// </summary>
    UIElement Wider(string words)
    {
        var line = new Grid { ColumnSpacing = 8 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.Children.Add(new FontIcon { Glyph = "", FontSize = 14, Foreground = Brush("TafsAmberText"), VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 0, 0) });
        var text = new TextBlock { Text = words, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = Brush("TafsAmberText") };
        Grid.SetColumn(text, 1);
        line.Children.Add(text);
        AutomationProperties.SetName(line, words);
        AutomationProperties.SetAutomationId(line, "coach.approval.wider");
        return line;
    }

    /// <summary>
    /// A request that's over: tafs cloud's line in the place of the whole card, never in red, and Ask again where its person may still want it,
    /// which goes into this chat as their own words (<see cref="EndedAsk"/>).
    /// </summary>
    UIElement EndedLine(EndedAsk over)
    {
        var line = QuestionsCardView.Outcome(over.Words, Brush, "\uE74B", "TafsDim");
        if (over is not { Again: { } again, Ask: { } ask }) return line;
        var box = new StackPanel { Spacing = 10 };
        box.Children.Add(line);
        var b = new Button
        {
            Content = again, HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = !coachSending && !CoachBusy,
            Style = (Style)Application.Current.Resources["TafsOutlineButton"], Padding = new Thickness(16, 0, 16, 0),
        };
        AutomationProperties.SetAutomationId(b, "coach.ended.again");
        b.Click += async (_, _) =>
        {
            b.IsEnabled = false;
            Pinner.Next(ask);
            // Not tried at all: it can be pressed again, and what's typed in the box was never touched.
            if (await SendCoachAsync(Box, ask) is not null) return;
            Pinner.Clear();
            b.IsEnabled = true;
        };
        box.Children.Add(b);
        return box;
    }

    /// <summary>
    /// An approval, as the iPad's <c>SetupApproval</c>: planque's own words for the connection (its exact terms under
    /// Details), KIFF's draft of the taf's Card as its lines, and where it stands. Answered, one line; a newer request for
    /// the same connection makes it history. Approving comes in its own change: until then Decline and Approve are off.
    /// </summary>
    UIElement Approval(CoachThread thread, CoachCard c)
    {
        var w = App.Words;
        var grant = grantReads.For(thread, c);
        var draft = c.Draft is { } id ? drafts.GetValueOrDefault(id) : null;
        var (state, why) = ApprovalCard.State(thread, c, grant);
        if (EndedAsk.Of(thread, c, grant) is { } over) return EndedLine(over);
        if (ApprovalCard.Replaced(thread, c.Id))
            return QuestionsCardView.Outcome(ApprovalCard.ReplacedLine(w, thread, c.Id), Brush, "\uE74B", "TafsDim");
        if (state is ApprovalState.Done or ApprovalState.Declined or ApprovalState.Noted)
        {
            // What the person approved, under the line: the Card KIFF says it signed.
            // Opened, the Card in full under its title, as the iPad's signedCardView: never planque's grant as it reads now,
            // which a later approval can have widened past what this one approved.
            var signedDraft = state == ApprovalState.Done && draft is { Signed: true, NoTools: not true } ? draft : null;
            var signed = signedDraft?.CardLines.SelectMany(l => l).ToList() ?? [];
            return QuestionsCardView.Outcome(ApprovalCard.Outcome(w, thread, c, state, grant, draft), Brush,
                state == ApprovalState.Done ? "\uEC61" : state == ApprovalState.Noted ? "\uE74B" : "\uECC9", state == ApprovalState.Done ? "TafsOk" : "TafsDim", signed, signedDraft?.CardTitle(w));
        }
        var failed = state == ApprovalState.Failed;
        var box = new StackPanel { Spacing = 10 };
        var upper = new System.Globalization.CultureInfo(w.Language);
        var eyebrow = Words(w.Get(failed ? "coach.answer.failed_short" : "coach.needs_you_approve").ToUpper(upper), 11, "TafsEyebrow");
        eyebrow.Foreground = Brush(failed ? "TafsNo" : "TafsAmber");
        box.Children.Add(eyebrow);
        // A no-app taf's card has nothing of planque's to draw, as the iPhone's: tafs cloud's checked title, then KIFF's lines for the
        // Card it holds, or tafs cloud's text when it holds none. Approve waits for KIFF's own draft to agree, and says so.
        var noApp = c.IsNoApp;
        // The draft as drawn, and so as judged: with the person's kinds, KIFF's preview for them.
        var noAppDraft = noApp && draft is not null ? (kindPicks.PreviewOf(draft) ?? draft) with { Coach = draft.Coach } : null;
        var approvable = noApp ? c.NoAppTapped(noAppDraft) : null;
        // What of the card isn't here yet is said once, where Approve will be.
        var read = thread.CardFor(c.Id) is { } sent && answered.Contains(sent.Ref) ? CardRead.Read : ReadOf(c, grant);
        if (grant is null)
        {
            if (c.NoAppWords is { } noAppWords)
            {
                var title = Words(noAppWords.Title, 15, "TafsInkText");
                title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                AutomationProperties.SetAutomationId(title, "approval.no-app-title");
                box.Children.Add(title);
                // The text says that there's no Card: never above one, nor before the draft is read.
                if (noAppWords.Text is { } noAppText && draft?.Cards is { Count: 0 })
                {
                    var said = Words(noAppText, 15, "TafsInkText");
                    AutomationProperties.SetAutomationId(said, "approval.no-app-text");
                    box.Children.Add(said);
                }
                if (approvable is null && noAppDraft is not null && read == CardRead.Read)
                    box.Children.Add(Words(w.Get(CoachCard.NoAppRefusal(noAppWords, noAppDraft) == "lines_missing" ? "approval.card_words_missing" : "version.out_of_date_card"), 13, "TafsNoText"));
            }
            // Read, and marked by tafs cloud as nothing Windows Hello can sign here: said at once, in its words when it sends some.
            else if (c.UnsignableNoApp)
            {
                var unsignable = Words(c.UnsignableWords ?? w.Get("connect.approve_not_read", ("why", w.Get("error.on_our_side"))), 14, "TafsNoText");
                AutomationProperties.SetAutomationId(unsignable, "approval.no-app-unsignable");
                box.Children.Add(unsignable);
            }
        }
        else if ((c.ConnectionDone ?? (grant.Connected ? w.Get("coach.connected_keys_kept_sealed", ("vendor", grant.Vendor))
                     : grant.Listed ? w.Get("coach.signed_reading_what_offers", ("vendor", grant.Vendor)) : null)) is { } done)
        {
            var line = Words(done, 14, "TafsInkText");
            (line.Foreground, line.FontWeight) = (Brush("TafsOk"), Microsoft.UI.Text.FontWeights.SemiBold);
            box.Children.Add(line);
        }
        else
        {
            // tafs cloud's own title first, as Linux and Android draw it: it names the taf, where planque's line may name only the app.
            // Never the card's text here, which is Coach's own words and can name another taf beside a yes.
            if (ApprovalCard.WaitingHead(c) is { } headTitle)
            {
                var head = Words(headTitle, 15, "TafsInkText");
                head.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                AutomationProperties.SetAutomationId(head, "approval.title");
                box.Children.Add(head);
            }
            box.Children.Add(Words(grant.Text, 15, "TafsInkText"));
            // The exact terms, for whoever wants them.
            if (grant.Terms is { Count: > 0 } terms)
            {
                var lines = new StackPanel { Spacing = 6 };
                foreach (var term in terms) lines.Children.Add(Mono(term, 11.5, "TafsDim"));
                box.Children.Add(ChatViews.Fold(folds, "terms " + grant.Id, w.Get("common.details"), lines));
            }
            // KIFF's words for its profile, never folded away: what KIFF can't check in amber; Approve waits until they're read.
            if (grant.Profile is not null)
            {
                var (kiffWords, wordsWhy) = WordsFor(grant);
                if (kiffWords is not null)
                    foreach (var line in kiffWords.Lines) box.Children.Add(Words(line.Text, 13, line.Caution ? "TafsAmberWords" : "TafsSoftText"));
                else box.Children.Add(Words(wordsWhy ?? w.Get("connect.profile_words_unread"), 13, wordsWhy is null ? "TafsSoftText" : "TafsNoText"));
            }
            if (!grant.DigestMatches) box.Children.Add(Words(w.Get("connect.request_does_not_match_what"), 13, "TafsNoText"));
        }
        // The taf's Card as this approval signs it, or, by tafs cloud's mark, as the one approved next: under its words and
        // dimmed, never as if signed now. Marked next with no words, it isn't drawn.
        // A no-app card draws the Card it holds the same way, and only by KIFF's lines, once this PC may approve it.
        // A whole job's one card is signed by this very approval, on the phone: a PC with its own key gets the same mark as "next".
        var job = ApprovalCard.WholeJob(c, draft);
        var next = !job && c.Signs?.CardNext == true;
        if (job && c.Signs is { CardNext: true, Words: { } jobWords }) box.Children.Add(Words(jobWords, 13, "TafsSoftText"));
        // tafs cloud's words for the Card signed now, above it and outside its box, read before Approve: on every approval card
        // tafs cloud serves them on, a taf with no app's too, and whether or not its draft is read yet.
        if (ApprovalCard.CardNowWords(c) is { } cardNow)
        {
            var nowWords = Words(cardNow, 13, "TafsSoftText");
            AutomationProperties.SetAutomationId(nowWords, "approval.card-words");
            box.Children.Add(nowWords);
        }
        // A new taf's approval as one sentence and Approve: its face, from KIFF's marks, and the whole Card under "What it may do".
        ApprovalFace? face = null;
        if (draft?.Cards is { } held && (noApp ? approvable is not null && held.Count > 0 : next ? c.Signs?.Words is not null : draft.Says))
        {
            var card = new StackPanel { Spacing = 6 };
            // The draft's heading names the taf as tafs cloud does, a Card approved next included, so the card says which taf asks
            // even where planque's line above names only the app.
            card.Children.Add(CardHeading(draft));
            if (next) card.Children.Add(Words(c.Signs!.Words!, 13, "TafsSoftText"));
            // With the person's kinds, KIFF's draft read with them written in: its lines, with "You said…", are what's drawn and
            // signed. None read yet for these picks: the Card as drafted, and Approve reads it again instead of signing.
            var shownDraft = next ? draft : kindPicks.PreviewOf(draft) ?? draft;
            // KIFF's lines by category when the draft as shown carries them (with picks, the preview's own once read; never the unpicked
            // draft's in their place), else its Cards' lines.
            var mayDo = MayDo.Drawn(w, draft, kindPicks, next);
            // What the Card being approved may do, by kind, as tafs cloud classed each tool, with "It only reads" where KIFF allows it.
            var byKind = next ? null : ToolKinds.Lines(w, ToolKinds.Rows(draft.Cards), ApprovalCard.VendorOrThe(w, grant?.Vendor ?? c.Service), kindPicks.For(draft)) is { } kinds
                ? kinds with { Refused = kindPicks.WhyFor(draft) } : null;
            var kindsFold = mayDo is not null && byKind is { Folds: true };
            if (mayDo is not null) card.Children.Add(MayDoSection(mayDo, next, draft.Id, kindsFold ? KindsSection(byKind!, draft.Id) : null));
            else foreach (var line in shownDraft.CardLines.SelectMany(l => l)) card.Children.Add(Mono(line, 12, next ? "TafsDim" : "TafsInk"));
            if (byKind is not null && !kindsFold) card.Children.Add(KindsSection(byKind, draft.Id));
            // Coach's own tools, which the same yes gives: after the job's lines, and only on the card that this PC signs by itself.
            if (c.CoachTools(noAppDraft) is { } withJob) card.Children.Add(WithJobSection(withJob, draft.Id));
            face = noApp || mayDo is null ? null : ApprovalFace.Of(w, shownDraft, next);
            // Right above Approve: the one approval is the agreement.
            if (mayDo?.OneApproval is { } agreement)
            {
                var one = Words(agreement, 13, "TafsSoftText");
                one.Margin = new Thickness(0, 10, 0, 0);
                AutomationProperties.SetAutomationId(one, "may-do.one-approval");
                if (face is null) card.Children.Add(one);
            }
            box.Children.Add(face is null ? new Border { Child = card, Padding = new Thickness(12), CornerRadius = new CornerRadius(12), Background = Brush("TafsRaised") }
                : FaceOf(face, card, draft.Id, mayDo?.OneApproval));
        }
        else if (grant is not null && ApprovalCard.CardNextWords(c) is { } nextWords) box.Children.Add(Words(nextWords, 13, "TafsSoftText"));
        // Setup's reads asked again on the connected grant, while the card waits: what Setup's read Card may do, by kind, from
        // KIFF's preview for exactly that re-ask. Its unknown rows name no phone until a phone people have approves it (ToolKinds.LinesOnPhone).
        if (state == ApprovalState.NeedsYou && !ApprovalCard.Replaced(thread, c.Id) && ApprovalCard.Reask(c, grant) is { } reask)
        {
            if (setupReads.CardFor(grant!.Id, reask) is { } reads
                && ToolKinds.LinesOnPhone(w, ToolKinds.Rows([reads]), ApprovalCard.VendorOrThe(w, grant.Vendor)) is { } setupKinds)
            {
                var section = KindsSection(setupKinds, "");
                AutomationProperties.SetAutomationId(section, "approval.setup-reads");
                box.Children.Add(section);
            }
            // KIFF wouldn't give that preview: why, with Try again, as a draft read's.
            else if (setupReads.WhyFor(grant.Id, reask) is { } readsWhy) box.Children.Add(SetupReadsNotRead(grant.Id, readsWhy));
        }
        // A sign-in wider than the job, in tafs cloud's words, above the buttons: read before anyone approves.
        if (c.Wider is { } wider) box.Children.Add(Wider(wider));
        if (read != CardRead.Read) box.Children.Add(ReadLine(read, DraftWhy(c)));
        // Its lines changed while it was shown: its yes rests a moment, on this PC and for the phone, and the card says why.
        var moved = read == CardRead.Read && state == ApprovalState.NeedsYou && draftChanges.Holds(c.Draft);
        if (moved) box.Children.Add(Words(w.Get("version.out_of_date_card"), 13, "TafsNoText"));
        if (failed) box.Children.Add(Words(why is null ? w.Get("coach.did_not_go_through_nothing") : w.Get("coach.answer.failed_why", ("value", why)), 14, "TafsNoText"));
        // A request planque refused, sent again unchanged, would fail the same way: Coach mode has to change it first, in
        // place of the buttons, as the iPad's requestRefused (the refused digests it keeps aren't on this PC yet).
        if (failed && grant is { Status: "failed" })
        {
            box.Children.Add(Words(w.Get("coach.coach_mode_has_change_request"), 13, "TafsSoftText"));
            return Framed(box, failed);
        }
        // Decline, the card's own answer, and Approve, as the iPad's: off on every card while an approval goes through, until
        // its app's page is open, and on this one while its answer is on its way.
        var shown = thread.CardFor(c.Id);
        var busy = approving.Holds(thread.CardRef(c.Id)) || (shown is not null && answered.Contains(shown.Ref) && !failed);
        FrameworkElement buttons;
        if (approving.Page(thread.CardRef(c.Id)) is { } page)
        {
            SignInWaits(box, c, grant, page, new Button { Content = w.Get("coach.approval.decline"), Style = (Style)Application.Current.Resources["TafsOutlineButton"] }, "declined");
            return Framed(box, failed);
        }
        var decline = new Button { Content = w.Get("coach.approval.decline"), Style = (Style)Application.Current.Resources["TafsOutlineButton"],
            IsEnabled = answer is not null && !busy };
        decline.Click += (_, _) => _ = AnswerAsync(thread, c.Id, "declined");
        // A no-app taf's card without tafs cloud's words for it is approved on another device: the gate line below. So is a
        // re-ask of Setup's reads, whose approve takes the approval key this PC doesn't hold: never a tap in KIFF's window.
        // One tap agrees to the rules and signs the Card, here or on the phone: the notice this approval came with is drawn whole first.
        var rulesShown = shown is not null && CoachCard.ApprovedNoticeShown(shown, thread.Shown);
        if (SignInByTap is not null && ApprovalCard.SignsInHere(thread, c, grant) && !signed.Contains((c.Id, grant!.Digest)))
        {
            // The app's own sign-in, which gives nothing yet: opened here on any PC, with no Windows Hello and no phone.
            var on = answer is not null && !busy;
            var signIn = new Button
            {
                Content = approving.Its(thread.CardRef(c.Id)) ? w.Get("connect.opening_sign_in") : failed ? w.Get("common.try_again")
                    : w.Get("connect.v2.sign_in_to", ("app", SignInCard.App(c, grant) ?? grant.Vendor)),
                Style = (Style)Application.Current.Resources[on ? "TafsPrimary" : "TafsPrimaryOff"], IsEnabled = on,
            };
            AutomationProperties.SetAutomationId(signIn, "coach.approval.sign-in");
            signIn.Click += (_, _) => _ = SignInOnCardAsync(c, grant);
            buttons = PhonePanel.Buttons(signIn, decline);
        }
        else if (Approves && !job && ApprovalCard.OffersApprove(c) && ApprovalCard.ApprovedHere(c, grant))
        {
            if (!rulesShown) RulesNotShown(box, "coach.approval");
            // What's signed is seen first: a card with the taf's Card waits until that Card is read and drawn above.
            var connected = grant?.Connected == true;
            // A grant with a profile is approved only with KIFF's words for exactly it read and shown.
            var shownWords = grant is { Profile: not null } && !connected ? WordsFor(grant).Words : null;
            // A no-app card is ready only as its own check says (NoAppTapped); any other, with its grant as before.
            var ready = read == CardRead.Read && (noApp ? approvable is not null : grant is not null && (connected || grant.DigestMatches) && !(connected && draft is null)
                && !(!connected && grant.Profile is not null && shownWords is null))
                // A face that left out a line KIFF keeps in sight is never said yes to.
                && (face is null || ApprovalFace.HoldsEveryMark(face, kindPicks.PreviewOf(draft!) ?? draft!));
            var on = Approve is not null && answer is not null && ready && rulesShown && !busy && !moved;
            var approve = new Button
            {
                Content = w.Get(approving.Its(thread.CardRef(c.Id)) ? "approval.approving" : failed ? "common.try_again" : "coach.answer.approve"),
                Style = (Style)Application.Current.Resources[on ? "TafsPrimary" : "TafsPrimaryOff"], IsEnabled = on,
            };
            approve.Click += (_, _) => _ = ApproveAsync(c, grant?.Digest, approvable?.DraftVersion ?? draft?.Version, shownWords, noAppDraft);
            buttons = PhonePanel.Buttons(approve, decline, hello: true);
        }
        // A whole job signed already: tafs cloud connects its apps by itself, so nothing here says it can't be approved.
        else if (!(job && draft!.Signed) || grantAsks.Has(thread, c.Id))
        {
            // The iPad's ApprovalGate: this PC doesn't approve, and says so where Approve would be. A re-ask's card sends no one
            // to another device, since none people have approves it yet (ApprovalCard.GateLine).
            // A session that may ask its phone asks it for a connection's card in the gate line's place (3.1, PhoneGrantAsk).
            // Its own Card, read and drawn above, is asked too, once its app is connected or when it has none.
            var signs = ApproveOnPhone is not null && ApprovalCard.PhoneCardAsk(thread, c, grant, draft);
            if (signs && !rulesShown) RulesNotShown(box, "coach.approval");
            Func<Task>? signCard = signs && rulesShown && !moved && answer is not null && !(shown is not null && answered.Contains(shown.Ref) && !failed)
                ? () => ApproveAsync(c, grant?.Digest, approvable?.DraftVersion ?? draft?.Version, null, noAppDraft) : null;
            if (GrantAskArea(thread, c, grant, decline, signCard, signs) is { } onPhone) buttons = onPhone;
            else
            {
                box.Children.Add(Words(ApprovalCard.GateLine(w, c, grant), 13, "TafsSoftText"));
                buttons = PhonePanel.Buttons(null, decline);
            }
        }
        // Said yes to on another device, before the thread says so: no Decline stands over that yes. One whose taf couldn't be set up has it.
        else if (failed) buttons = PhonePanel.Buttons(null, decline);
        else buttons = Words(w.Get("coach.already_approved"), 13, "TafsSoftText");
        box.Children.Add(buttons);
        if (notes.Of(thread, c.Id) is { } note) box.Children.Add(QuestionsCardView.Note(note, Brush));
        return Framed(box, failed);
    }

    /// <summary>
    /// A card of a kind this app can't draw (<see cref="OtherDeviceCard"/>), as Android's <c>UnknownCard</c>: that it's there, in an
    /// amber frame, and when it stops waiting.
    /// </summary>
    Border OtherDevice(OtherDeviceLines other)
    {
        var lines = new StackPanel { Spacing = 6 };
        lines.Children.Add(Words(other.Text, 14, "TafsSoftText"));
        if (other.By is { } by)
        {
            var line = Words(by, 14, "TafsSoftText");
            line.Foreground = Brush("TafsAmberText");
            line.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            lines.Children.Add(line);
        }
        var framed = Framed(lines, false);
        AutomationProperties.SetAutomationId(framed, "CoachOtherDeviceCard");
        return framed;
    }

    /// <summary>An approval's frame: the panel's colour, amber while it needs the person, red once it didn't go through.</summary>
    Border Framed(UIElement box, bool failed) => new()
    {
        Child = box, Padding = new Thickness(14), CornerRadius = new CornerRadius(14), Background = Brush("TafsPanel"),
        BorderBrush = Brush(failed ? "TafsNo" : "TafsAmber"), BorderThickness = new Thickness(1),
    };

    TextBlock Mono(string text, double size, string colour) => new()
    {
        Text = text, FontSize = size, FontFamily = Monospace.Face, Foreground = Brush(colour),
        TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true,
    };

    QuestionsCardView QuestionsCard(CoachThread thread, ShownCard shown)
    {
        if (!cards.TryGetValue(shown.Ref, out var state)) cards[shown.Ref] = state = new QuestionsCardState();
        // Busy as the iPad's isAnswered: by cardRef, so every card under one id goes quiet together.
        return new QuestionsCardView(shown, thread.AnswerTo(shown.Card.Id), state, answered.Contains(thread.CardRef(shown.Card.Id)),
            notes.Of(thread, shown.Card.Id), answer is null ? null : text => _ = AnswerAsync(thread, shown.Card.Id, text), Brush);
    }

    /// <summary>
    /// A card's answer, as the iPad's <c>answer(_:_:)</c>: sent as data, the card busy meanwhile. Sent, the thread is read
    /// again (the iPad then follows the run's stream, which comes with writing to Coach); a card that doesn't wait any more
    /// (409) is read again; refused for want of the AI-data consent, the card stays as chosen. Not taken, the card says why
    /// (<see cref="CoachChat.NotTaken"/>). A no to an approval reads the thread first: one that was answered on the phone meanwhile, or
    /// drawn again, is shown as it is, and nothing is sent (<see cref="ApprovalCard.CanDecline"/>). KIFF's draft is read with it.
    /// </summary>
    async Task AnswerAsync(CoachThread thread, string id, string text, string? rowsDigest = null)
    {
        // The card it's for, as the iPad's cardRef: the one waiting under that id, else the latest; its conversation goes with it.
        if (answer is not { } post || coach is null || thread.CardFor(id) is not { } shown
            || CoachChat.AnswerRequest(coach, shown, text, rowsDigest) is not { } request) return;
        var gen = generation;
        // Marked as answering before anything is signed, so a second click meanwhile sends nothing.
        answered.Add(shown.Ref);
        notes.Forget(thread, id);
        Redraw();
        if (text == "declined" && shown.Card.Kind == "approval" && read is { } reader)
        {
            var before = grants?.FirstOrDefault(g => g.Id == shown.Card.Grant);
            var now = (await CoachChat.LoadAsync(App.Words, reader, conversation)).Thread;
            if (gen == generation && shown.Card.Draft is { } own) await ReadDraftAsync(own, gen);
            if (gen != generation) return;
            var draft = shown.Card.Draft is { } its ? drafts.GetValueOrDefault(its) : null;
            var connected = shown.Card.Draft is null && before is not null && Grants is { } readGrants && ApprovalCard.ConnectedSince(before, await readGrants());
            if (gen != generation) return;
            if (!ApprovalCard.CanDecline(now, shown.Ref, draft, connected))
            {
                answered.Remove(shown.Ref);
                // Signed, and the thread doesn't say so yet: the card does.
                if ((draft is { Signed: true } || connected) && now?.AnswerTo(id) is null) notes.Keep(thread, id, App.Words.Get("coach.already_approved"));
                coachFollow.Reset();
                await LoadThreadAsync();
                return;
            }
        }
        // An Agree over KIFF's rows goes with a fresh planque read proof (AgreeSigned), from which tafs cloud builds the rows
        // again; without one, tafs cloud answers 409 rows_none and the thread is read again.
        var withRows = rowsDigest is not null && AgreeSigned is { } signed ? signed : post;
        var came = await withRows(request.Path, request.Body);
        var sent = CoachChat.Sent(came);
        if (gen != generation) return;
        if (sent != CardSent.Sent) answered.Remove(shown.Ref);
        // A sign-in that happened is never lost with the answer that says so.
        if (shown.Card.Kind == "sign_in" && text != "not now" && sent is not (CardSent.Sent or CardSent.ReadAgain)) unsaid[shown.Ref] = text;
        else unsaid.Remove(shown.Ref);
        if (CoachChat.NotTaken(App.Words, came) is { } why) notes.Keep(thread, id, why);
        if (sent is CardSent.Sent or CardSent.ReadAgain) await LoadThreadAsync();
        else Redraw();
    }

    /// <summary>
    /// Approve tapped, as the iPad's <c>approve</c>: one approval at a time, the card's note cleared, then what it came to in
    /// its note, and the thread read again when tafs cloud says so. Signed out meanwhile, nothing is shown.
    /// </summary>
    /// <summary>
    /// The person says a tool KIFF doesn't know only reads, or takes it back (<c>pickKind</c>): KIFF's draft is then read with the
    /// picks written in (<c>readKindPreview</c>), and the Card is drawn from it.
    /// </summary>
    async Task SayReadsAsync(string id, string action)
    {
        if (!drafts.TryGetValue(id, out var draft) || !kindPicks.SayReads(draft, action)) return;
        Redraw();
        var picks = kindPicks.For(draft);
        if (picks.Count == 0 || DraftAt is not { } read || KiffDrafts.PickedPath(draft.Id, picks) is not { } path) return;
        var (gen, seq) = (generation, kindPicks.Seq);
        var (preview, why) = await read(path);
        if (gen != generation) return;
        // Refused, the picks go with KIFF's reason, as on the iPhone and the Mac. A no-app card is drawn by KIFF's lines alone, so a
        // preview that lacks them is refused too: the pick goes, and the Card as drafted stays on the screen.
        if (thread?.Shown.Select(s => s.Card).LastOrDefault(c => c.IsNoApp && c.Draft == id) is { } noApp) (preview, why) = noApp.NoAppPreview(preview, why, App.Words);
        kindPicks.TookPreview(ToolKinds.PickKey(draft), picks, seq, preview, why, App.Words.Get("version.out_of_date_card"));
        Redraw();
    }

    /// <summary>Before a taf's Card is approved: its own page when it's their first (the window's <c>FirstCardAsync</c>); none on the sample.</summary>
    internal Func<global::Tafs.Core.SignIn.FirstPages.Signer, Func<UIElement>, Task<FirstPagesView.Left>>? FirstCard { get; set; }

    /// <summary>
    /// A draft's Card as its own page shows it, app or no app: its title, then KIFF's lines by category, or its Cards' own lines
    /// where it has no categories. None for a draft that says nothing to read.
    /// </summary>
    Func<UIElement>? OwnCard(Tafs.Core.Approvals.AgentDraft? draft, Tafs.Core.Approvals.CoachWithJob? withJob)
    {
        if (draft is null) return null;
        var mayDo = MayDo.Drawn(App.Words, draft, kindPicks, next: false);
        var lines = (kindPicks.PreviewOf(draft) ?? draft).CardLines.SelectMany(l => l).ToList();
        if (mayDo is null && lines.Count == 0) return null;
        return () =>
        {
            var card = new StackPanel { Spacing = 6 };
            card.Children.Add(CardHeading(draft));
            if (mayDo is not null) card.Children.Add(MayDoSection(mayDo, next: false, draft.Id));
            else foreach (var line in lines) card.Children.Add(Mono(line, 12, "TafsInk"));
            // The same yes gives Coach's own tools: what it gives is all on the page it's said from.
            if (withJob is not null) card.Children.Add(WithJobSection(withJob, draft.Id));
            return new Border { Child = card, Padding = new Thickness(16), CornerRadius = new CornerRadius(14), Background = Brush("TafsPanel") };
        };
    }

    async Task ApproveAsync(CoachCard c, string? shownDigest, string? shownDraft, Tafs.Core.Kiff.ProfileWords? shownWords = null,
        Tafs.Core.Approvals.AgentDraft? noAppDraft = null)
    {
        if (thread is not { } shownThread) return;
        // A whole job's yes is the phone's, on a PC that signs too.
        var approve = c.Draft is { } its && ApprovalCard.WholeJob(c, drafts.GetValueOrDefault(its)) ? null : Approve;
        if (approve is null && ApproveOnPhone is { } onPhone)
            approve = (card, conversation, digest, version, _, noApp, picked, grant) => onPhone(card, conversation, digest, version, noApp, picked, grant,
                (path, body) => AskOnCardAsync(shownThread, card.Id, global::Tafs.Core.Kiff.AskService.Kiff, path, body));
        if (approve is null) return;
        // Their first taf: its own Card on its page first, as it's drawn here, and what's signed is still held to it below.
        var page = shownThread.CardRef(c.Id);
        // A draft KIFF reads with no Card to issue (no_tools) gets no page, and Approve goes straight on (the shared flow's no_card).
        var noCard = c.Draft is { } drafted && (noAppDraft ?? drafts.GetValueOrDefault(drafted)) is { NoTools: true };
        if (!(goingOn && cardPageRead == page) && FirstCard is { } first && global::Tafs.Core.SignIn.FirstPages.Card(0, yesRead: false, noCard).Shows
            && c.Draft is { } own && OwnCard(noAppDraft ?? drafts.GetValueOrDefault(own), c.CoachTools(noAppDraft)) is { } card)
        {
            var signer = approve == Approve ? global::Tafs.Core.SignIn.FirstPages.Signer.Computer : global::Tafs.Core.SignIn.FirstPages.Signer.Phone;
            var left = await first(signer, card);
            if (left == FirstPagesView.Left.Coach) CoachDraft.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
            if (left != FirstPagesView.Left.Approve) return;
            cardPageRead = page;
        }
        // The person's kinds, held to KIFF's preview read for exactly those picks: none read for them, nothing is asked.
        KindsPicked? kinds = null;
        if (c.Draft is { } named && drafts.TryGetValue(named, out var held))
        {
            var (ok, picked) = kindPicks.ToConfirm(held);
            if (!ok)
            {
                notes.Keep(shownThread, c.Id, App.Words.Get("version.out_of_date_card"));
                Redraw();
                return;
            }
            kinds = picked;
        }
        await ApprovingAsync(shownThread, c, () => approve(c, shownThread.CardFor(c.Id)?.Session, shownDigest, shownDraft, shownWords, noAppDraft, kinds,
            grantReads.For(shownThread, c)));
    }

    /// <summary>One approval at a time: the card says that it's going through, then what it came to.</summary>
    async Task ApprovingAsync(CoachThread from, CoachCard c, Func<Task<ApproveResult>> approve)
    {
        // The card in its own conversation: another one may be open when this ends.
        var card = from.CardRef(c.Id);
        if (!approving.Begin(card))
        {
            notes.Keep(from, c.Id, App.Words.Get("connect.another_approval"));
            Redraw();
            return;
        }
        var gen = generation;
        going = (c.Id, card);
        string? instead = null;
        notes.Forget(from, c.Id);
        Redraw();
        ApproveResult result;
        // Whatever goes wrong, the card never stays "Approving…": it says why.
        try { result = await approve(); }
        catch (Exception e) { result = new(App.Words.Get("coach.answer_not_reached", ("why", $"0x{e.HResult:X8}")), ReadAgain: true); }
        finally { if (gen == generation) instead = approving.Over(card); }
        if (gen != generation || result.Stop) return;
        if (instead is not null) { await AnswerAsync(from, c.Id, instead); return; }
        if (result.Note is { } note) notes.Keep(from, c.Id, note);
        if (result.TakesSignature && grants?.FirstOrDefault(g => g.Id == c.Grant) is { } its) signed.Add((c.Id, its.Digest));
        if (result.ReadAgain) await LoadThreadAsync();
        else Redraw();
        SettleAsk(c.Id);
    }

    /// <summary>
    /// Approve where the yes is the phone's: tafs cloud's checks, then the taf's Card asked of the phone (the last argument sends it
    /// and waits), as this session. Every card where this PC can't sign, a whole job's where it can. None for a session that can't ask.
    /// </summary>
    public Func<CoachCard, string?, string?, string?, Tafs.Core.Approvals.AgentDraft?, KindsPicked?, Tafs.Core.Kiff.PlanqueGrant?,
        Func<string, byte[], Task<Tafs.Core.Kiff.PhoneAskEnd>>, Task<ApproveResult>>? ApproveOnPhone { get; set; }

    /// <summary>
    /// A sign-in card's grant approved and signed in on this PC, given its card, the grant as drawn and KIFF's words as drawn:
    /// one Windows Hello, the vendor's page in the browser, then planque's confirm. Coach's answer, or the card's note
    /// (<see cref="SignInCard.Came"/>). None for a session that doesn't approve.
    /// </summary>
    public Func<CoachCard, Tafs.Core.Kiff.PlanqueGrant, Tafs.Core.Kiff.ProfileWords?, Task<(string? Answer, string? Note)>>? SignInHere { get; set; }

    /// <summary>
    /// An approval card's sign-in opened here by the person's session, given its card, its conversation and the grant as drawn
    /// (<see cref="ApprovalCard.SignsInHere"/>): on a PC that signs and on one that can't. None for a session that may not use Coach.
    /// </summary>
    public Func<CoachCard, string?, Tafs.Core.Kiff.PlanqueGrant, Task<ApproveResult>>? SignInByTap { get; set; }

    /// <summary>The approval cards, each at the request shown, whose sign-in took a signature after all: they ask for it as any other does.</summary>
    readonly HashSet<(string Card, string Digest)> signed = [];

    /// <summary>"Sign in to Gmail" pressed on an approval card: tafs cloud answers Coach itself, as for Approve.</summary>
    async Task SignInOnCardAsync(CoachCard c, Tafs.Core.Kiff.PlanqueGrant shown)
    {
        if (SignInByTap is not { } signIn || thread is not { } from) return;
        await ApprovingAsync(from, c, () => signIn(c, from.CardFor(c.Id)?.Session, shown));
    }

    /// <summary>The sign-in pressed, one approval at a time, and what it came to told to Coach or noted on the card.</summary>
    async Task SignInAsync(CoachCard c, Tafs.Core.Kiff.PlanqueGrant shown, Tafs.Core.Kiff.ProfileWords? shownWords)
    {
        if (SignInHere is not { } signIn || thread is not { } from) return;
        var card = from.CardRef(c.Id);
        if (!approving.Begin(card))
        {
            notes.Keep(from, c.Id, App.Words.Get("connect.another_approval"));
            Redraw();
            return;
        }
        var gen = generation;
        going = (c.Id, card);
        string? instead = null;
        notes.Forget(from, c.Id);
        Redraw();
        (string? Answer, string? Note) came;
        // Whatever goes wrong, the card never stays opening: it says why.
        try { came = await signIn(c, shown, shownWords); }
        catch (Exception e) { came = (null, App.Words.Get("coach.answer_not_reached", ("why", $"0x{e.HResult:X8}"))); }
        finally { if (gen == generation) instead = approving.Over(card); }
        if (gen != generation) return;
        if (instead is not null) { await AnswerAsync(from, c.Id, instead); return; }
        // To the conversation the card was pressed in, even with another one open since.
        if (came.Answer is { } reply) { await AnswerAsync(from, c.Id, reply); return; }
        if (came.Note is { } note) notes.Keep(from, c.Id, note);
        await LoadThreadAsync();
    }

    /// <summary>The thread drawn again: after an answer, and when Home's list changes, so a result card finds its taf.</summary>
    public void Redraw()
    {
        // Somebody at the chat's end stays there when a card grows: a button drawn under it isn't left below the edge.
        if (ThreadView.Visibility == Visibility.Visible && coach is not null) ShowConversation(toEnd: chatEnd.Follows);
        else if (thread is not null) ShowThread(thread);
    }

    /// <summary>A run's start, as the iPad's kickoff line: "Run started 09:00 · …", centred, two lines at most.</summary>
    static TextBlock Kickoff(ChatMessage m) => ChatViews.Kickoff(m);

    /// <summary>A finished answer's work, folded, as the iPad's <c>WorkSummary(coach: true)</c>: its steps in Coach's words.</summary>
    StackPanel WorkSummary(ChatWork work, string answer) => ChatViews.WorkSummary(WorkLog.CoachRows(App.Words, work), work.Ms, Brush, folds, "work " + answer);

    /// <summary>
    /// A theme brush in this panel's theme: Theme.xaml's dictionaries are merged into the app's, so they're looked for there;
    /// a brush that's the same in both themes is the app's own.
    /// </summary>
    Microsoft.UI.Xaml.Media.Brush Brush(string key)
    {
        var theme = ActualTheme == ElementTheme.Dark ? "Dark" : "Light";
        foreach (var merged in Application.Current.Resources.MergedDictionaries.Prepend(Application.Current.Resources))
            if (merged.ThemeDictionaries.TryGetValue(theme, out var found) && found is ResourceDictionary d && d.TryGetValue(key, out var brush)
                && brush is Microsoft.UI.Xaml.Media.Brush b)
                return b;
        return (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[key];
    }

    /// <summary>
    /// A new taf's approval face (design/one-sentence-approval-mockup): "Here's your taf. Read it, then approve it.", the job in one
    /// sentence, the apps it works in with their accounts, what it does by itself that can't be taken back, then "What it may do",
    /// which opens the whole Card before Approve, and "You can change or stop it at any time." Every line is KIFF's, as it marks it.
    /// </summary>
    Border FaceOf(ApprovalFace face, UIElement wholeCard, string draftId, string? agreement)
    {
        var w = App.Words;
        var lines = new StackPanel { Spacing = 8 };
        lines.Children.Add(Words(w.Get("approval.read_then_approve"), 13, "TafsSoftText"));
        var sentence = Words(face.Sentence, 16, "TafsInkText");
        sentence.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        AutomationProperties.SetAutomationId(sentence, "approval.face.sentence");
        lines.Children.Add(sentence);
        if (face.WorksIn.Count > 0)
        {
            lines.Children.Add(Words(w.Get("approval.works_in"), 12, "TafsDimText"));
            foreach (var app in face.WorksIn) lines.Children.Add(Words(app, 14, "TafsInkText"));
        }
        foreach (var line in face.ByItself)
        {
            var said = Words(line, 14, "TafsInkText");
            AutomationProperties.SetAutomationId(said, "approval.face.by-itself");
            lines.Children.Add(said);
        }
        lines.Children.Add(ChatViews.Fold(folds, "may-do " + draftId, w.Get("taf.app.what_it_may_do"), wholeCard));
        lines.Children.Add(Words(w.Get("approval.change_or_stop"), 13, "TafsSoftText"));
        if (agreement is not null) lines.Children.Add(Words(agreement, 13, "TafsSoftText"));
        return new Border { Child = lines, Padding = new Thickness(12), CornerRadius = new CornerRadius(12), Background = Brush("TafsRaised") };
    }

    /// <summary>What stands over a draft's lines where it's signed: its job as KIFF quotes it, in sight and never in capitals; else its name.</summary>
    static TextBlock CardHeading(Tafs.Core.Approvals.AgentDraft draft)
    {
        var (text, quoted) = draft.Heading(App.Words);
        var heading = quoted ? Words(text, 14, "TafsInkText")
            : Words(text.ToUpper(global::Tafs.Core.Words.Locale.Culture(App.Words.Language)), 11, "TafsEyebrow");
        AutomationProperties.SetAutomationId(heading, "approval.card-heading");
        return heading;
    }

    internal static TextBlock Words(string text, double size, string style, HorizontalAlignment align = HorizontalAlignment.Left) =>
        new() { Text = App.Drawn(text), TextReadingOrder = App.ReadingOrder(text), FontSize = size, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = align,
            TextAlignment = align == HorizontalAlignment.Center ? TextAlignment.Center : TextAlignment.Left,
            Style = (Style)Application.Current.Resources[style] };

    /// <summary>
    /// It slides back out to the right (or fades), then tells the window it has gone. Closed, nothing of its cards is asked by itself
    /// any more.
    /// </summary>
    public void Close()
    {
        goesOn = null;
        wentOn = null;
        if (!IsOpen || closing) return;
        closing = true;
        Animate(Motion == CoachMotion.Slide ? Off : 0, Motion == CoachMotion.Fade ? 0 : 1, 0, () =>
        {
            closing = false;
            Visibility = Visibility.Collapsed;
            Hold(0, 1, 1);
            Closed?.Invoke();
        });
    }

    void OnBack(object sender, RoutedEventArgs e) => Close();

    bool full => chosen.Full;

    /// <summary>⤢ makes it full screen, and brings it back to the width it had: its edge moves, as the iPad's does. Kept for next time.</summary>
    void OnFull(object sender, RoutedEventArgs e)
    {
        var before = PanelColumn.Width.Value;
        chosen = chosen with { Full = !chosen.Full };
        KeepWidth();
        ShowFull();
        var after = WidthIn(Over.ActualWidth);
        if (Motion == CoachMotion.Fade)
        {
            Fit(Over.ActualWidth);
            ShowShadow();
            return;
        }
        if (full)
        {
            // Wide at once, its edge where it was, then the edge moves to the left.
            Fit(Over.ActualWidth);
            Hold(after - before, 1, 1);
            Animate(0, 1, 1);
        }
        else
        {
            // The edge moves to the right, then it's a third wide.
            Animate(before - after, 1, 1, () =>
            {
                Fit(Over.ActualWidth);
                Hold(0, 1, 1);
            });
        }
    }

    void OnBackdrop(object sender, TappedRoutedEventArgs e) => Close();

    void OnSized(object sender, SizeChangedEventArgs e)
    {
        if (running is null) Fit(e.NewSize.Width);
    }

    double WidthIn(double window) => CoachScreen.PanelWidth(window, chosen);

    void Fit(double window) => PanelColumn.Width = new GridLength(WidthIn(window));

    double WindowWidth => (Parent as FrameworkElement)?.ActualWidth ?? Over.ActualWidth;

    /// <summary>Off past the right edge: the panel's width and its shadow.</summary>
    double Off => PanelColumn.Width.Value + ShadowReach;

    Storyboard? running;

    /// <summary>Where it rests: how far to the right, how opaque the panel is, and the backdrop.</summary>
    void Hold(double slide, double panel, double backdrop)
    {
        Slide.X = slide;
        Panel.Opacity = panel;
        Backdrop.Opacity = backdrop;
        ShowShadow();
    }

    /// <summary>
    /// Its shadow, while anything is beside it: off once it rests full screen, where it would only reach past the window's
    /// edge (and a right-to-left window's picture of it would come out wider and shifted by twice its reach).
    /// </summary>
    void ShowShadow() =>
        EdgeShadow.Visibility = CoachScreen.ShadowShown(full, Slide.X) ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// Moves to where it rests next, easing out over 0.22 s. A newer move takes over: the one before stops where it
    /// rested, so nothing it held stays behind.
    /// </summary>
    void Animate(double slide, double panel, double backdrop, Action? then = null)
    {
        running?.Stop();
        // Moving, its edge shows the shadow; where it comes to rest decides after. A full-screen panel that only fades
        // (Windows' animations off) never moves, so it shows none.
        EdgeShadow.Visibility = CoachScreen.ShadowShown(full, Slide.X) || CoachScreen.ShadowShown(full, slide)
            ? Visibility.Visible : Visibility.Collapsed;
        var sb = new Storyboard();
        To(sb, Slide, "X", slide);
        To(sb, Panel, "Opacity", panel);
        To(sb, Backdrop, "Opacity", backdrop);
        sb.Completed += (_, _) =>
        {
            if (running != sb) return;
            running = null;
            Hold(slide, panel, backdrop);
            sb.Stop();
            then?.Invoke();
        };
        running = sb;
        sb.Begin();
    }

    static void To(Storyboard sb, DependencyObject target, string property, double to)
    {
        var a = new DoubleAnimation
        {
            To = to,
            Duration = new Duration(CoachScreen.MotionTime),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        Storyboard.SetTarget(a, target);
        Storyboard.SetTargetProperty(a, property);
        sb.Children.Add(a);
    }

    /// <summary>Escape closes it, as Close does.</summary>
    KeyboardAccelerator Escape()
    {
        var k = new KeyboardAccelerator { Key = Windows.System.VirtualKey.Escape };
        k.Invoked += (_, a) => { Close(); a.Handled = true; };
        return k;
    }
}
