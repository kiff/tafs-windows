using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Tafs.Core.Kiff;
using Tafs.Core.NeedsYou;
using Tafs.Core.Words;

namespace Tafs.App;

/// <summary>One held call on its card. Its countdown and its footer change while it's open, every second.</summary>
public sealed class HeldCallView : INotifyPropertyChanged
{
    readonly WordBook words;

    public HeldCallView(WordBook words, HeldCall call, DateTimeOffset now, bool? mayAnswerHolds = true, bool managesCards = true)
    {
        this.words = words;
        DetailsHeading = words.Get("common.details");
        this.mayAnswerHolds = mayAnswerHolds;
        this.managesCards = managesCards;
        Read(call, now);
    }

    readonly bool? mayAnswerHolds;
    readonly bool managesCards;

    /// <summary>The same call read again: the card stands, with what its reader opened on it, and says what's new.</summary>
    internal void Take(HeldCall call, DateTimeOffset now, UIElement answers, Visibility footerShown)
    {
        Read(call, now);
        (browserBlock, mailBlock) = (null, null);
        (Answers, FooterShown) = (answers, footerShown);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null)); // every line of it
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(Call), nameof(lines), nameof(Avatar), nameof(DetailsText))]
    void Read(HeldCall call, DateTimeOffset now)
    {
        Call = call;
        lines = NeedsYouScreen.Card(words, call, now);
        var rgb = TafColors.Of(call.TafColor);
        Avatar = new SolidColorBrush(ColorHelper.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        AnswerLine = NeedsYouScreen.Answers(words, call, mayAnswerHolds, managesCards,
            App.Sessions.Kept() is { } kept && HeldAnswers.Approves(kept.Mode, kept.PasskeyId)).Line;
        AvatarShown = call.Avatar ? Visibility.Visible : Visibility.Collapsed;
        DetailsText = string.Join(Environment.NewLine, call.Details);
    }

    /// <summary>The answers under the card, drawn by the page; and the footer, which a lasting refusal takes away.</summary>
    public UIElement? Answers { get; set; }
    public Visibility FooterShown { get; set; } = Visibility.Visible;

    /// <summary>Details, as this card's reader left them.</summary>
    public bool DetailsOpen { get; set; }

    /// <summary>What it's on, one line an argument, under Details; empty for a call KIFF kept no arguments for.</summary>
    public string DetailsHeading { get; }
    public string DetailsText { get; private set; }

    public HeldCall Call { get; private set; }
    public Brush Avatar { get; private set; }

    /// <summary>Where the answers go, as the iPad's: who answers, or the line over a Card total.</summary>
    public string? AnswerLine { get; private set; }

    /// <summary>
    /// A held browser step's place on the card, as the iPad's <c>BrowserStepBlock</c> (docs/chrome.md, "The approval card"): the
    /// site large and its exact origin small, the paired Chrome it would run in; under "On the page", the act with the
    /// element's own label, the page's title and what it showed around the element; under "In the basket", its lines when it's
    /// a checkout (the total is KIFF's amount, at the top). Every line is planque's or the page's, drawn as it is: never markup,
    /// never a link, and never the card's summary, which stays KIFF's. None for any other call.
    /// </summary>
    public UIElement? BrowserBlock => browserBlock ??= Call.Browser is { } step ? BrowserStepBlock(words, step) : null;
    UIElement? browserBlock;
    public Visibility BrowserShown => Call.Browser is null ? Visibility.Collapsed : Visibility.Visible;

    static UIElement BrowserStepBlock(WordBook w, BrowserStep step)
    {
        static TextBlock Line(string text, double size, string brush, bool semibold = false) => new()
        {
            Text = App.Drawn(text), TextReadingOrder = App.ReadingOrder(text), FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = ChatViews.Themed(brush),
            FontWeight = semibold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
        };
        var block = new StackPanel { Spacing = 8 };
        var where = new StackPanel { Spacing = 2 };
        where.Children.Add(new TextBlock { Text = step.Site, FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Foreground = ChatViews.Themed("TafsInk") });
        if (step.Origin is { } origin) where.Children.Add(new TextBlock { Text = origin, FontSize = 12, FontFamily = Monospace.Face, TextWrapping = TextWrapping.Wrap, Foreground = ChatViews.Themed("TafsSoft") });
        if (step.ChromeName is { } chrome)
        {
            var held = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            held.Children.Add(new FontIcon { Glyph = "", FontSize = 13, Foreground = ChatViews.Themed("TafsSoft") });
            held.Children.Add(Line(w.Get("chrome.held_in", ("name", chrome)), 13, "TafsSoft"));
            where.Children.Add(held);
        }
        block.Children.Add(where);
        var page = new StackPanel { Spacing = 4 };
        page.Children.Add(Line(w.Get("chrome.held_page"), 12, "TafsSoft", semibold: true));
        var act = Line(step.ActionWords, 14, "TafsInk", semibold: true);
        AutomationProperties.SetAutomationId(act, "held.browser.act");
        page.Children.Add(act);
        if (step.PageTitle is { } title) page.Children.Add(Line(title, 13, "TafsSoft", semibold: true));
        if (step.PageText is { } text) page.Children.Add(Line(text, 13, "TafsInk"));
        block.Children.Add(page);
        if (step.Basket.Count > 0)
        {
            var basket = new StackPanel { Spacing = 4 };
            basket.Children.Add(Line(w.Get("chrome.held_basket"), 12, "TafsSoft", semibold: true));
            foreach (var item in step.Basket) basket.Children.Add(Line(item, 13, "TafsInk"));
            block.Children.Add(basket);
        }
        var box = new Border { Child = block, Padding = new Thickness(10), CornerRadius = new CornerRadius(10), Background = ChatViews.Themed("TafsSoftWash") };
        AutomationProperties.SetAutomationId(box, "held.browser");
        return box;
    }

    /// <summary>
    /// A held mail send as it will leave, as the iPad's <c>HeldMailView</c> (kiff/tafs docs/approvals.md, the held mail card): To,
    /// and Cc, Bcc and From when sent, the subject, KIFF's flags as lines, the body with its breaks as plain text (HTML shown as
    /// written, never rendered), and each file as the taf's own label with the file it actually sends under it. Every line is
    /// KIFF's as sent, selectable, never a link. What goes out (each field's value, the body, a file's label) reads in its own
    /// direction (<c>DetectFromContent</c>), as it will leave; the field names and the flags are the app's words, in the layout's.
    /// None for any other call.
    /// </summary>
    public UIElement? MailBlock => mailBlock ??= Call.Mail is { } mail ? HeldMailBlock(words, mail) : null;
    UIElement? mailBlock;
    public Visibility MailShown => Call.Mail is null ? Visibility.Collapsed : Visibility.Visible;

    static UIElement HeldMailBlock(WordBook w, HeldMail mail)
    {
        static TextBlock Line(string text, double size, string brush, bool semibold = false) => new()
        {
            Text = App.Drawn(text), TextReadingOrder = App.ReadingOrder(text), FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = ChatViews.Themed(brush), IsTextSelectionEnabled = true,
            FontWeight = semibold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
        };
        static TextBlock Sent(string text, double size, string brush)
        {
            var t = Line(text, size, brush);
            t.TextReadingOrder = TextReadingOrder.DetectFromContent;
            return t;
        }
        var block = new StackPanel { Spacing = 8 };
        foreach (var (label, value, id) in mail.Fields(w))
        {
            var field = new StackPanel { Spacing = 1 };
            field.Children.Add(Line(label, 11, "TafsSoft", semibold: true));
            field.Children.Add(Sent(value, 14, "TafsInk"));
            AutomationProperties.SetAutomationId(field, "held.mail." + id);
            block.Children.Add(field);
        }
        foreach (var flag in mail.Flags(w)) block.Children.Add(Line(flag, 12, "TafsSoft"));
        // The body as it goes, the disclosure line included: plain text, never a link or markup.
        var body = new Border
        {
            Child = Sent(mail.Body, 14, "TafsInk"), Padding = new Thickness(10), CornerRadius = new CornerRadius(10),
            Background = ChatViews.Themed("TafsSoftWash"),
        };
        AutomationProperties.SetAutomationId(body, "held.mail.body");
        block.Children.Add(body);
        // Each file: the taf's own label, then the file it sends, whole. Never drawn as a checked file.
        foreach (var file in mail.Attachments)
        {
            var (label, sends) = HeldMail.FileLines(w, file);
            var lines = new StackPanel { Spacing = 2 };
            lines.Children.Add(Sent(label, 13, "TafsInk"));
            lines.Children.Add(Line(sends, 12, "TafsSoft"));
            AutomationProperties.SetAutomationId(lines, "held.mail.file");
            block.Children.Add(lines);
        }
        AutomationProperties.SetAutomationId(block, "held.mail");
        return block;
    }

    /// <summary>A taf's and Coach's calls have an avatar; an unknown agent's has none.</summary>
    public Visibility AvatarShown { get; private set; }

    HeldCallLines lines;
    public HeldCallLines Lines => lines;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Counts down: "9:37 left", then "expired", when the answers give way to the expired line.</summary>
    public void Tick(DateTimeOffset now)
    {
        var next = NeedsYouScreen.Card(words, Call, now);
        if (next == lines) return;
        lines = next;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Lines)));
    }

    public static Visibility Seen(string? text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    public static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>
/// The held calls on their cards, on Needs you and beside a taf's chat: each read of KIFF's changes the cards that changed, and the one
/// somebody reads stays the same card (<see cref="KeptRows"/>).
/// </summary>
internal sealed partial class HeldCallViews : System.Collections.ObjectModel.ObservableCollection<HeldCallView>
{
    /// <summary>KIFF's id for the hold; a sample's has none, and is known by what it says.</summary>
    static string KeyOf(HeldCall call) => call.KiffId ?? call.Taf + "\n" + call.Summary;

    public void Show(WordBook w, IReadOnlyList<HeldCall> calls, DateTimeOffset now) =>
        KeptRows.Show(this, calls, v => KeyOf(v.Call), KeyOf, c => NeedsYouPage.ViewOf(w, c, now), (v, c) => NeedsYouPage.ViewAgain(v, w, c, now), Move);

    public void Tick(DateTimeOffset now)
    {
        foreach (var view in this) view.Tick(now);
    }
}

/// <summary>Needs you: KIFF's held calls, or the iPad's samples for a screenshot.</summary>
public sealed partial class NeedsYouPage : Page
{
    /// <summary>Add this Windows PC, from a card's answers.</summary>
    public static event Action? AddThisDeviceChosen;

    /// <summary>A call the phone may answer, and there's no phone to ask.</summary>
    public static event Action? AddPhoneChosen;

    /// <summary>An answer chosen on a held call.</summary>
    public static event Action<HeldCall, HeldAnswer>? HeldAnswerChosen;

    /// <summary>"Allow this from now on" chosen on a held call.</summary>
    public static event Action<HeldCall>? AllowChosen;

    /// <summary>"Change the limit in Coach mode" on a held call: Coach opens improving its taf, as the iPad's.</summary>
    public static event Action<HeldCall>? ChangeLimitChosen;

    /// <summary>"Install with Windows Hello" on Coach's held install: the version installed on its taf's page, then the hold approved.</summary>
    public static event Action<HeldCall>? InstallChosen;

    /// <summary>
    /// "Change the limit in Coach mode" (the iPad's <c>Words.NeedsYou.changeLimit</c>), outlined, for someone who may improve the
    /// call's taf in Coach: a lasting change to a limit approving once can't pass is Coach's.
    /// </summary>
    static Button ChangeLimit(WordBook w, HeldCall call, bool sending)
    {
        var change = Button(w.Get("needs_you.change_limit"), "TafsOutlineButton", sending);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(change, "needsYou.changeLimit");
        change.Click += (_, _) => ChangeLimitChosen?.Invoke(call);
        return change;
    }

    /// <summary>Who's answering and how this PC answers, for the held calls' answers; set by the window before it draws them.</summary>
    internal static HeldAnswering Answering { get; set; } = HeldAnswering.None;

    /// <summary>Home couldn't read something that this page lists: it says so, over what it showed before, and never that nothing waits.</summary>
    internal static bool HomeUnread { get; set; }

    /// <summary>Done (true) or Skip on a step.</summary>
    public static event Action<YourStep, bool>? StepAnswerChosen;

    /// <summary>Check again, on a step while Windows Hello isn't ready: the window asks Hello again and draws the steps.</summary>
    public static event Action? HelloCheckChosen;

    /// <summary>F5: Needs you read again, the Windows form of the iPad's pull-to-refresh.</summary>
    public static event Action? RefreshChosen;

    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly HeldCallViews views = new();
    int heldUnread;
    HeldList list = new(Read: false);
    IReadOnlyList<Unproven> unproven = [];
    IReadOnlyList<YourStep> steps = [];

    public NeedsYouPage()
    {
        InitializeComponent();
        LiveLine.Watch(NotReadWhy, shownBy: NotRead);
        var refresh = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = Windows.System.VirtualKey.F5 };
        refresh.Invoked += (_, e) => { e.Handled = true; RefreshChosen?.Invoke(); };
        KeyboardAccelerators.Add(refresh);
        StandingCards.HoldTheOneRead(PageScroll);
        clock.Tick += (_, _) => views.Tick(DateTimeOffset.UtcNow);
        Unloaded += (_, _) => clock.Stop();
    }

    /// <summary>What Needs you opens with: KIFF's held calls as read, how many it couldn't read, and whether the list itself was read.</summary>
    internal sealed record Opened(IReadOnlyList<HeldCall> Calls, int Unread, HeldList List);

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        var w = App.Words;
        Heading.Text = NeedsYouScreen.Title(w);
        (EmptyLead.Text, EmptyHint.Text) = NeedsYouScreen.Empty(w);
        // The holds this app couldn't read come with the calls, so the first draw never says nothing waits while some do.
        var opened = e.Parameter as Opened;
        ReadAgain.Content = w.Get("common.try_again");
        Show(opened?.Calls ?? [], opened?.Unread ?? 0, opened?.List ?? new(Read: false));
    }

    /// <summary>
    /// The held calls, each on its card, or that nothing waits: drawn again with each read of KIFF's. Those KIFF holds that this
    /// app couldn't read (<paramref name="unread"/>) are never silent: a line says how many, and that none goes ahead without
    /// the person's approval (<c>needs_you.held_unread</c>), as the iPad's. A list that couldn't be read says why, over the calls
    /// read before.
    /// </summary>
    internal void Show(IReadOnlyList<HeldCall> calls, int unread, HeldList read)
    {
        var w = App.Words;
        list = read;
        var why = NeedsYouScreen.NotRead(w, list, HomeUnread);
        NotReadWhy.Text = why ?? "";
        NotRead.Visibility = why is null ? Visibility.Collapsed : Visibility.Visible;
        Reading.Text = NeedsYouScreen.Reading(w, list) ?? "";
        Reading.Visibility = HeldCallView.Seen(Reading.Text);
        Unread.Text = unread > 0 ? w.Count("needs_you.held_unread", unread) : "";
        Unread.Visibility = unread > 0 ? Visibility.Visible : Visibility.Collapsed;
        heldUnread = unread;
        var now = DateTimeOffset.UtcNow;
        // In its own card and no other: each of them has a Refuse.
        var stoodOn = views.Select(v => heldCards.GetValueOrDefault(v) as FrameworkElement).FirstOrDefault(card => card is not null && KeptFocus.In(card) is not null);
        if (stoodOn is null) views.Show(w, calls, now);
        else KeptFocus.Around(PageScroll, stoodOn, () => views.Show(w, calls, now));
        PlaceHeld();
        ShowEmpty();
        if (views.Count > 0) clock.Start();
        else clock.Stop();
    }

    void OnReadAgain(object sender, RoutedEventArgs e) => RefreshChosen?.Invoke();


    /// <summary>
    /// A held call as its card draws it (<c>HeldCallCard</c>), with its answers: on Needs you, and at the top of its taf's side
    /// column, as the iPad's HeldCallCard in both places.
    /// </summary>
    internal static HeldCallView ViewOf(WordBook w, HeldCall c, DateTimeOffset now) => new(w, c, now)
    {
        Answers = HeldAnswersView(w, c), FooterShown = FooterOf(c),
    };

    /// <summary>The same card, for its call read again.</summary>
    internal static void ViewAgain(HeldCallView view, WordBook w, HeldCall c, DateTimeOffset now) => view.Take(c, now, HeldAnswersView(w, c), FooterOf(c));

    static Visibility FooterOf(HeldCall c) => c.KiffId is { } id && Answering.Lasting.TryGetValue(id, out var code) && !HeldAnswers.RefusesOnly(code)
        ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>
    /// A held call's answers, as the iPad's <c>HeldCallCard.answers</c>, for Windows: a lasting refusal's words in their place;
    /// without <c>holds.answer</c>, who answers; when this PC can answer, Approve once with Windows Hello (or, over a Card total,
    /// its line and Extra room for someone who manages Cards), then the Card's next steps and Refuse, off while sending. A
    /// PC that doesn't approve keeps the gate (why, and Add this Windows PC) where Approve would be; one that can't answer
    /// at all says to answer in KIFF, with its page. <c>self_review</c> leaves Refuse and the next steps only. A call read only
    /// in part says so (<c>needs_you.held_unreadable</c>) and has Refuse only.
    /// </summary>
    static UIElement HeldAnswersView(WordBook w, HeldCall call)
    {
        var a = Answering;
        var panel = new StackPanel { Spacing = 8 };
        // Its answers stand together, the yes first and Refuse last (PhonePanel.Row).
        var others = new List<Button>();
        Func<FrameworkElement>? yes = null;
        var code = call.KiffId is { } id && a.Lasting.TryGetValue(id, out var c) ? c : null;
        if (code is not null && !HeldAnswers.RefusesOnly(code))
        {
            panel.Children.Add(Line(YourSteps.RefusalWords(w, code) ?? w.Get("needs_you.answer_not_taken"), 14, "TafsSoftText"));
            return panel;
        }
        var refuseOnly = code is not null;
        if (refuseOnly) panel.Children.Add(Line(YourSteps.RefusalWords(w, code!) ?? "", 14, "TafsSoftText"));
        // KIFF takes only this person's refusal: over a total, the lasting change is still theirs to make in Coach. Not on a
        // call read only in part: it's off approving once because it can't be shown, not because it's over a total.
        if (refuseOnly && a.MayAnswerHolds == true && a.CanAnswer(call) && !call.ApprovableOnce && !call.RefuseOnly && a.MayImprove?.Invoke(call) == true)
            others.Add(ChangeLimit(w, call, call.KiffId is { } held && a.Sending.Contains(held)));
        var sending = call.KiffId is { } sent && a.Sending.Contains(sent);
        // Not read yet: neither an answer nor who gives one is known, and the page says why.
        if (a.MayAnswerHolds is not { } may) return panel;
        if (!may)
        {
            // A viewer uses the taf but doesn't answer for the account.
            panel.Children.Add(Line(w.Get("needs_you.someone_answers"), 13, "TafsSoftText"));
            return panel;
        }
        if (!a.CanAnswer(call))
        {
            panel.Children.Add(Line(w.Get("needs_you.answer_in_kiff_until"), 13, "TafsSoftText"));
            if (call.KiffId is { } kiffId)
            {
                var page = Button(w.Get("needs_you.answer_in_kiff_button"), "TafsPrimary", sending: false);
                page.Click += (_, _) => _ = Windows.System.Launcher.LaunchUriAsync(HeldAnswers.AnswerPage(kiffId, w.Language));
                panel.Children.Add(page);
            }
            return panel;
        }
        // Read only in part, or its taf has no name here (HeldCall.RefuseOnly): it says so, and Refuse is its only answer, with no next step either.
        if (!refuseOnly && call.RefuseOnly) panel.Children.Add(Line(NeedsYouScreen.RefuseOnlyWhy(w, call), 13, "TafsSoftText"));
        // A sealed fill: only the paired phone's release allows it, so no Approve once or Extra room here; Refuse stays.
        else if (!refuseOnly && call.NeedsRelease) panel.Children.Add(Line(w.Get("approval.security_key.on_phone"), 13, "TafsSoftText"));
        else if (!refuseOnly)
        {
            // Coach's held install is installed, whatever KIFF says of approving it once: never Extra room on it.
            // An install whose taf or version doesn't read: nothing to install from here, and never an ordinary Approve once.
            if (call.IsInstall && call.Install is null) panel.Children.Add(Line(w.Get("needs_you.install_from_card"), 13, "TafsSoftText"));
            else if (call.ApprovableOnce || call.Install is not null) yes = () => Approve(w, call, new HeldAnswer.ApproveOnce(), "needs_you.approve_once_with", sending, others);
            else
            {
                // Over a total the Card keeps across calls: approving once can't pass it; extra room can, for this call.
                panel.Children.Add(Line(w.Get(a.ManagesCards ? "needs_you.over_total_manager" : "needs_you.over_total"), 13, "TafsSoftText"));
                if (a.ManagesCards) yes = () => Approve(w, call, new HeldAnswer.ExtraRoom(), "needs_you.extra_room_with", sending, others);
                // A lasting change is Coach's.
                if (a.MayImprove?.Invoke(call) == true) others.Add(ChangeLimit(w, call, sending));
            }
            // A third answer, for someone who manages Cards: change the Card so calls like this go on their own. Shown from
            // the held call itself, as the iPad's offersAllow.
            if (a.OffersAllow(call))
            {
                var allow = Button(w.Get("needs_you.allow_from_now_on"), "TafsOutlineButton", sending);
                allow.Click += (_, _) => AllowChosen?.Invoke(call);
                others.Add(allow);
            }
        }
        foreach (var step in call.RefuseOnly ? Array.Empty<string>() : call.NextSteps)
        {
            var next = Button(step, "TafsOutlineButton", sending);
            next.Click += (_, _) => HeldAnswerChosen?.Invoke(call, new HeldAnswer.NextStep(step));
            others.Add(next);
        }
        var refuse = Button(w.Get("needs_you.refuse"), "TafsOutlineButton", sending);
        refuse.Foreground = ChatViews.Themed("TafsNo");
        // Its outline in its own colour, at 40%, as the iPad's OutlineButtonStyle(color:).
        if (refuse.Foreground is SolidColorBrush no) refuse.BorderBrush = new SolidColorBrush(no.Color) { Opacity = 0.4 };
        refuse.Click += (_, _) => HeldAnswerChosen?.Invoke(call, new HeldAnswer.Refuse());
        others.Add(refuse);
        panel.Children.Add(yes?.Invoke() ?? PhonePanel.Row(null, others));
        return panel;
    }

    /// <summary>Why this PC can't sign an answer, and the way on: Add this Windows PC, or nothing to press where the phone does it.</summary>
    static StackPanel Gate(GateLines gate, IReadOnlyList<Button> others)
    {
        Button? add = null;
        if (gate.Add is { } words)
        {
            add = Button(words, "TafsOutlineButton", sending: false);
            add.Click += (_, _) => AddThisDeviceChosen?.Invoke();
        }
        return new StackPanel { Spacing = 8, Children = { Line(gate.Lead, 13, "TafsSoftText"), PhonePanel.Row(add, others) } };
    }

    /// <summary>Approve once or Extra room "with Windows Hello" when this PC approves; else the gate, as the iPad's ApprovalGate.</summary>
    /// <param name="others">The call's other answers, which stand beside it.</param>
    static FrameworkElement Approve(WordBook w, HeldCall call, HeldAnswer answer, string key, bool sending, IReadOnlyList<Button> others)
    {
        if (!Answering.Approves)
        {
            // Approve once of a call KIFF lets a phone answer: the one button, which hands it to the phone, or, with no phone yet, adds one.
            // The phone reads the call itself and signs its own answer.
            if (answer is HeldAnswer.ApproveOnce && Tafs.Core.Kiff.HeldAskScreen.Offers(call) && Answering.CanAnswer(call))
                return Answering.AskOf is { } askOf ? AskPanel(w, call, askOf(call), others)
                    : PhonePanel.Draw(Tafs.Core.Kiff.AskShown.NoPhoneYet, new(() => Tafs.Core.Kiff.AskShown.NoPhoneYet, null, null, () => AddPhoneChosen?.Invoke(), null, ChatViews.WindowTheme, others));
            // Any other is answered on the phone itself: KIFF lets no computer ask for it.
            return Gate(NeedsYouScreen.Gate(w, Answering.Added), others);
        }
        // Coach's held install is installing it (the iPad's install()): "Install with Windows Hello", never Approve once.
        var installs = answer is HeldAnswer.ApproveOnce && call.Install is not null;
        var b = Button(w.Get(installs ? "version.install_with" : key, ("biometry", "Windows Hello")), "TafsPrimary", sending);
        if (installs) b.Click += (_, _) => InstallChosen?.Invoke(call);
        else b.Click += (_, _) => HeldAnswerChosen?.Invoke(call, answer);
        // Windows Hello not ready here: why and what to do, in the button's place.
        return ApprovalGate.Wrap(PhonePanel.Yes(b), around: host => PhonePanel.Row(host, others));
    }

    /// <summary>
    /// The phone asked (design/card-on-a-computer), as <see cref="Tafs.Core.Kiff.HeldAskScreen.Shown"/> says and <see cref="PhonePanel"/>
    /// draws it, with Refuse and the call's other answers beside the button and under the panel.
    /// </summary>
    static FrameworkElement AskPanel(WordBook w, HeldCall call, Tafs.Core.Kiff.HeldAsk? ask, IReadOnlyList<Button> others)
    {
        Tafs.Core.Kiff.AskShown Now() => Tafs.Core.Kiff.HeldAskScreen.Shown(w, ask, DateTimeOffset.UtcNow, Tafs.Core.Kiff.HeldAskScreen.InNeedsYou, ChatViews.Zone);
        return PhonePanel.Draw(Now(), new(Now, () => AskPhoneChosen?.Invoke(call), () => AskCancelChosen?.Invoke(call),
            () => AddPhoneChosen?.Invoke(), null, ChatViews.WindowTheme, others) { SendOn = Answering.SendOn is { } on ? p => _ = on(call, p) : null });
    }

    /// <summary>Approve handed to the phone, or Ask again: this PC can't approve, so its phone is asked.</summary>
    public static event Action<HeldCall>? AskPhoneChosen;

    /// <summary>Cancel on an open ask of the phone.</summary>
    public static event Action<HeldCall>? AskCancelChosen;

    /// <summary>A card's button: as wide as its words, whatever the card's width (<see cref="PhonePanel.Sized"/>).</summary>
    static Button Button(string text, string style, bool sending)
    {
        var b = new Button
        {
            Content = text, IsEnabled = !sending,
            Style = (Style)Application.Current.Resources[sending && style == "TafsPrimary" ? "TafsPrimaryOff" : style],
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, text);
        return PhonePanel.Sized(b);
    }

    void Stand(StackPanel section, IReadOnlyList<(string Key, UIElement Card)> cards) => StandingCards.Show(PageScroll, section, cards);

    /// <summary>Each kind's cards as last drawn, with where Home's order names each: all drawn together, in one list (<see cref="Arrange"/>).</summary>
    readonly Dictionary<string, IReadOnlyList<(NeedsYouRef Ref, string Key, UIElement Card)>> placed = [];

    /// <summary>Home's one order (<c>needs_you_order</c>); none while Home leaves it out, and then the kinds stand as before.</summary>
    IReadOnlyList<NeedsYouRef>? order;

    /// <summary>The kinds in the page's own order, the one that stands with no order from Home.</summary>
    static readonly string[] Kinds = ["steps", "coach", "sign_ins", "reconnects", "hands", "refusals", "questions", NeedsYouOrder.Unproven, "card_units", NeedsYouOrder.KiffHeld, "doors"];

    /// <summary>Each held call's card, made from its template once and kept with its view, so a card being read keeps its frame.</summary>
    readonly Dictionary<HeldCallView, ContentControl> heldCards = [];

    /// <summary>Home's order, as each read of Home brings it.</summary>
    internal void ShowOrder(IReadOnlyList<NeedsYouRef>? read)
    {
        order = read;
        Arrange();
    }

    void Place(string kind, IEnumerable<(NeedsYouRef Ref, string Key, UIElement Card)> cards)
    {
        placed[kind] = cards.ToList();
        Arrange();
    }

    /// <summary>Every card in one list, in Home's order, sorted by nothing here (NeedsYouOrder.Arrange).</summary>
    void Arrange() =>
        Stand(Waits, NeedsYouOrder.Arrange(order, Kinds.SelectMany(k => placed.GetValueOrDefault(k) ?? []).Select(c => (c.Ref, (c.Key, c.Card))).ToList()));

    /// <summary>KIFF's held calls, each on its card from the template, among the rest.</summary>
    void PlaceHeld()
    {
        var template = (DataTemplate)Application.Current.Resources["HeldCallCard"];
        foreach (var gone in heldCards.Keys.Except(views).ToList()) heldCards.Remove(gone);
        Place(NeedsYouOrder.KiffHeld, views.Select(v => (new NeedsYouRef(NeedsYouOrder.KiffHeld, v.Call.KiffId ?? ""), "held|" + (v.Call.KiffId ?? v.Call.Taf + "\n" + v.Call.Summary),
            (UIElement)(heldCards.TryGetValue(v, out var card) ? card
                : heldCards[v] = new ContentControl { ContentTemplate = template, Content = v, HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false }))).ToList());
    }

    /// <summary>Nothing waiting only with the held calls read, none held and no call to say about.</summary>
    void ShowEmpty()
    {
        // A section with nothing in it takes no room: the page's spacing stands around every child that's there, an empty one too.
        foreach (var section in new[] { CoachWaitingCards, Waits })
            section.Visibility = section.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Visibility = !HomeUnread && NeedsYouScreen.NothingWaits(list, views.Count + heldUnread + unproven.Count + steps.Count + waitingShown + signInsShown + reconnectsShown + handsShown + refusalsShown + questionsShown + cardUnitsShown + heldRepliesShown)
            ? Visibility.Visible : Visibility.Collapsed;
        // Board 6, nothing waiting, as the iPad's NeedsYouView: drawn once, in this page's theme.
        if (Empty.Visibility == Visibility.Visible && EmptyArt.Child is null) EmptyArt.Child = Illustrations.NothingWaiting();
    }

    /// <summary>Open Coach on a waiting chat's card.</summary>
    public static event Action<CoachWaiting>? CoachWaitingOpenChosen;

    /// <summary>Set aside on a waiting chat's card, or Set all aside (none).</summary>
    public static event Action<string?>? SetAsideChosen;

    int waitingShown;

    /// <summary>
    /// Coach's waiting chats, as the iPad's <c>CoachWaitingCard</c>, every word tafs cloud's: on the panel with an amber edge,
    /// the sparkle and its line, 14 semibold; Open Coach for someone who may use Coach; Set aside, outlined in the soft colour,
    /// when tafs cloud sent its words. Set all aside above them, outlined in amber, off while any is being set aside.
    /// </summary>
    /// <summary>Open Coach on its own list of chats, from the line of setups not finished.</summary>
    public static event Action? CoachChatsChosen;

    internal void ShowCoachWaiting(IReadOnlyList<CoachWaiting> shown, CoachWaitingClear? setAll, bool signedIn, bool mayUseCoach, bool busy, CoachWaitingOlder? older = null)
    {
        // In the window's theme: drawn as the page is navigated to, before it has its own.
        waitingShown = shown.Count;
        var cards = new List<(string Key, UIElement Card)>();
        UIElement? setAllCard = null;
        if (setAll is { } clear)
        {
            var all = Button(clear.Button, "TafsOutlineButton", sending: busy);
            all.Foreground = ChatViews.Themed("TafsAmberText");
            if (all.Foreground is SolidColorBrush amber) all.BorderBrush = new SolidColorBrush(amber.Color) { Opacity = 0.4 };
            all.Click += (_, _) => SetAsideChosen?.Invoke(null);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(all, "needs-you.coach-waiting.set-all-aside");
            setAllCard = all;
        }
        foreach (var waiting in shown)
        {
            var lines = new StackPanel { Spacing = 12 };
            var line = new Grid { ColumnSpacing = 10 };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            // The iPad's sparkle, in amber, hidden from Narrator.
            var sparkle = new TextBlock { Text = "\u2726", FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Foreground = ChatViews.Themed("TafsAmberText") };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(sparkle, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            var words = Line(waiting.Words.Line, 14, "TafsInkText", semibold: true);
            words.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(words, 1);
            line.Children.Add(sparkle);
            line.Children.Add(words);
            lines.Children.Add(line);
            var acts = new List<Button>();
            // Its way in only for someone who may use Coach: else the line alone, never a button that does nothing.
            if (mayUseCoach)
            {
                var open = Button(waiting.Words.Open, "TafsPrimary", sending: false);
                open.Click += (_, _) => CoachWaitingOpenChosen?.Invoke(waiting);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(open, "needs-you.coach-waiting." + waiting.Session);
                acts.Add(open);
            }
            if (CoachWaitings.CanSetAside(waiting, signedIn))
            {
                var aside = Button(waiting.Words.SetAside, "TafsOutlineButton", sending: busy);
                aside.Foreground = ChatViews.Themed("TafsSoft");
                aside.Click += (_, _) => SetAsideChosen?.Invoke(waiting.Session);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(aside, "needs-you.coach-waiting.set-aside." + waiting.Session);
                acts.Add(aside);
            }
            if (acts.Count > 0) lines.Children.Add(PhonePanel.Row(null, acts));
            cards.Add((waiting.Session, new Border
            {
                Background = ChatViews.Themed("TafsPanel"), BorderBrush = ChatViews.Themed("TafsAmberEdge"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(16), Child = lines,
            }));
        }
        // Set all aside stands above the list, for every waiting chat at once; each chat stands in its place among the rest. Under it,
        // the setups not finished that waited more than a day: one line in tafs cloud's words, counted nowhere, with Coach's own list.
        var above = new List<(string Key, UIElement Card)>();
        if (setAllCard is not null) above.Add(("all", setAllCard));
        if (older is { } o)
        {
            var line = new StackPanel { Spacing = 8 };
            line.Children.Add(Words(o.Line, 14, "TafsSoft"));
            if (mayUseCoach)
            {
                var open = Button(o.Open, "TafsOutlineButton", sending: false);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(open, "needs-you.coach-waiting.older");
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(open, o.Line);
                open.Click += (_, _) => CoachChatsChosen?.Invoke();
                line.Children.Add(open);
            }
            above.Add(("older", line));
        }
        Stand(CoachWaitingCards, above);
        Place("coach", cards.Select(c => (new NeedsYouRef("coach_waiting", c.Key), "coach|" + c.Key, c.Card)));
        ShowEmpty();
    }

    /// <summary>Sign in on a sign-in need: planque's live view for its grant.</summary>
    public static event Action<Tafs.Core.NeedsYou.SignInNeed>? SignInChosen;

    /// <summary>Later (it needs the person soon) or Skip this run (it stopped) on a sign-in need.</summary>
    public static event Action<Tafs.Core.NeedsYou.SignInNeed>? PutOffChosen;

    int signInsShown;

    /// <summary>The sign-in needs whose Why? is open.</summary>
    readonly HashSet<string> signInWhyOpen = [];

    /// <summary>
    /// A saved sign-in a taf needs the person for, as the iPad's <c>SignInNeedCard</c>, every word tafs cloud's: on the panel
    /// with a red edge when it stopped, amber when it's soon; the eyebrow, the title and the line; Sign in; Later or Skip
    /// this run, and Why? when tafs cloud titles its answer (with no title, the answer shows as it is); then why the last try
    /// didn't go through.
    /// </summary>
    internal void ShowSignInNeeds(IReadOnlyList<Tafs.Core.NeedsYou.SignInNeed> needs, IReadOnlyDictionary<string, string> problems,
        IReadOnlySet<string> busy, bool canSignIn)
    {
        signInsShown = needs.Count;
        var cards = new List<(string Key, UIElement Card)>();
        foreach (var need in needs)
        {
            var words = need.Words;
            var lines = new StackPanel { Spacing = 10 };
            if (words.Eyebrow is { } eyebrow)
                lines.Children.Add(Words(eyebrow, 12, need.Stopped ? "TafsNo" : "TafsAmberText", semibold: true));
            lines.Children.Add(Words(words.Title, 15, "TafsInk", semibold: true));
            lines.Children.Add(Words(words.Line, 14, "TafsSoft"));
            var row = new WrapRow { Spacing = 12 };
            // Sign in once this app can open planque's live view: never a button that does nothing.
            if (canSignIn)
            {
                var signIn = Button(words.SignIn, "TafsPrimary", sending: busy.Contains(need.Id));
                signIn.Click += (_, _) => SignInChosen?.Invoke(need);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(signIn, "needs-you.sign-in." + need.Id);
                row.Children.Add(signIn);
            }
            var other = Button(words.Other, "TafsOutlineButton", sending: busy.Contains(need.Id));
            other.Click += (_, _) => PutOffChosen?.Invoke(need);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(other, need.Stopped ? "needs-you.sign-in.skip" : "needs-you.sign-in.later");
            row.Children.Add(other);
            if (words.Why is not null && words.WhyTitle is { } whyTitle)
            {
                var why = Button(whyTitle, "TafsOutlineButton", sending: false);
                why.Click += (_, _) =>
                {
                    if (!signInWhyOpen.Remove(need.Id)) signInWhyOpen.Add(need.Id);
                    ShowSignInNeeds(needs, problems, busy, canSignIn);
                };
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(why, "needs-you.sign-in.why");
                row.Children.Add(why);
            }
            lines.Children.Add(row);
            // How it's known, in tafs cloud's words: always when it gives no title for it, else once Why? is open.
            if (words.Why is { } answer && (words.WhyTitle is null || signInWhyOpen.Contains(need.Id)))
            {
                var whyWords = Words(answer, 13, "TafsDim");
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(whyWords, "needs-you.sign-in.why-words");
                lines.Children.Add(whyWords);
            }
            if (problems.TryGetValue(need.Id, out var problem)) lines.Children.Add(Words(problem, 13, "TafsNo"));
            var card = new Border
            {
                Background = ChatViews.Themed("TafsPanel"), BorderBrush = ChatViews.Themed(need.Stopped ? "TafsNoEdge" : "TafsAmberEdge"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(16), Child = lines,
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(card, "needs-you.sign-in-need");
            cards.Add((need.Id, card));
        }
        Place("sign_ins", cards.Select(c => (new NeedsYouRef("sign_ins", c.Key), "sign_in|" + c.Key, c.Card)));
        ShowEmpty();
    }

    /// <summary>Sign in again on an app that signed a taf out.</summary>
    public static event Action<Tafs.Core.NeedsYou.Reconnect>? ReconnectChosen;

    int reconnectsShown;

    /// <summary>
    /// The apps that signed a taf out, as the iPad's <c>ReconnectCard</c>, in tafs cloud's words: the title, the line, and Sign in again;
    /// on a PC that can't approve, where it's done in its place; then why the last try didn't go through.
    /// </summary>
    internal void ShowReconnects(IReadOnlyList<Tafs.Core.NeedsYou.Reconnect> rows, IReadOnlyDictionary<string, string> problems, string? busy, bool signsHere)
    {
        reconnectsShown = rows.Count;
        var cards = new List<(string Key, UIElement Card)>();
        foreach (var r in rows)
        {
            var lines = new StackPanel { Spacing = 10 };
            lines.Children.Add(Words(r.Title, 15, "TafsInk", semibold: true));
            lines.Children.Add(Words(r.Line, 14, "TafsSoft"));
            if (signsHere)
            {
                var signIn = Button(r.SignIn, "TafsPrimary", sending: busy == r.Id);
                signIn.IsEnabled = busy is null;
                signIn.Click += (_, _) => ReconnectChosen?.Invoke(r);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(signIn, "needs-you.reconnect." + r.Id);
                lines.Children.Add(signIn);
            }
            else lines.Children.Add(Words(App.Words.Get("approval.device_can_not_approve_phone"), 13, "TafsSoft"));
            if (problems.TryGetValue(r.Id, out var problem)) lines.Children.Add(Words(problem, 13, "TafsNo"));
            var card = new Border
            {
                Background = ChatViews.Themed("TafsPanel"), BorderBrush = ChatViews.Themed("TafsAmberEdge"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(16), Child = lines,
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(card, "needs-you.reconnect");
            cards.Add((r.Id, card));
        }
        Place("reconnects", cards.Select(c => (new NeedsYouRef("reconnects", c.Key), "reconnect|" + c.Key, c.Card)));
        ShowEmpty();
    }

    /// <summary>Open on a "Your turn" step (false) or a held send (true): planque's view of the hand, as this device.</summary>
    public static event Action<string, string, bool>? HandOpenChosen;

    /// <summary>Not now on a step or a held send, and OK on a notice: planque's signed decline.</summary>
    public static event Action<string, string>? HandDeclineChosen;

    int handsShown;

    /// <summary>
    /// The hand-overs in planque's hosted browser, as the held-send design draws them, every word tafs cloud's:
    /// the taf, the title, the taf's ask or tafs cloud's line, and until when it waits; then Not now and Open, or OK alone
    /// on a send that couldn't be shown; then why the last try didn't go through. Open and Not now only once this PC can sign
    /// at planque: never a button that does nothing.
    /// </summary>
    internal void ShowHands(IReadOnlyList<Tafs.Core.NeedsYou.YourTurn> turns, IReadOnlyList<Tafs.Core.NeedsYou.HeldSend> sends,
        IReadOnlyDictionary<string, string> problems, IReadOnlySet<string> busy, bool canAsk)
    {
        handsShown = turns.Count + sends.Count;
        var cards = new List<(string Key, UIElement Card)>();
        foreach (var send in sends)
        {
            var w = send.Words;
            cards.Add(("held_sends|" + send.Grant + "|" + send.Hand, HandCard(send.Grant, send.Hand, send.TafName, w.Title, w.Line, w.Until,
                send.CanSend ? w.NotNow : w.Ok, send.CanSend ? w.Open : null, send: true, problems, busy, canAsk,
                send.CanSend ? "needs-you.held-send" : "needs-you.held-send-not-shown")));
        }
        foreach (var turn in turns)
        {
            var w = turn.Words;
            cards.Add(("your_turns|" + turn.Grant + "|" + turn.Hand, HandCard(turn.Grant, turn.Hand, turn.TafName, w.Title, w.Ask, w.Until, w.NotNow, w.Open,
                send: false, problems, busy, canAsk, "needs-you.your-turn")));
        }
        // Home names a hand-over by its list and its hand.
        Place("hands", cards.Select(c => (new NeedsYouRef(c.Key.Split('|')[0], c.Key.Split('|')[^1]), "hand|" + c.Key, c.Card)));
        ShowEmpty();
    }

    Border HandCard(string grant, string hand, string taf, string title, string line, string? until, string? decline, string? open,
        bool send, IReadOnlyDictionary<string, string> problems, IReadOnlySet<string> busy, bool canAsk, string id)
    {
        var key = grant + "|" + hand;
        var lines = new StackPanel { Spacing = 8 };
        if (taf.Length > 0) lines.Children.Add(Words(taf, 12, "TafsDim", semibold: true));
        lines.Children.Add(Words(title, 15, "TafsInk", semibold: true));
        if (line.Length > 0) lines.Children.Add(Words(line, 14, "TafsSoft"));
        if (until is { Length: > 0 }) lines.Children.Add(Words(until, 13, "TafsDim"));
        if (canAsk && decline is { } declineWords)
        {
            var row = new WrapRow { Spacing = 12 };
            if (open is { } openWords)
            {
                var yes = Button(openWords, "TafsPrimary", sending: busy.Contains(key));
                yes.Click += (_, _) => HandOpenChosen?.Invoke(grant, hand, send);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(yes, id + ".open");
                row.Children.Add(yes);
            }
            var no = Button(declineWords, "TafsOutlineButton", sending: busy.Contains(key));
            no.Click += (_, _) => HandDeclineChosen?.Invoke(grant, hand);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(no, id + (open is null ? ".ok" : ".not-now"));
            row.Children.Add(no);
            lines.Children.Add(row);
        }
        if (problems.TryGetValue(key, out var problem)) lines.Children.Add(Words(problem, 13, "TafsNo"));
        var card = new Border
        {
            Background = ChatViews.Themed("TafsPanel"), BorderBrush = ChatViews.Themed("TafsAmberEdge"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(16), Child = lines,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(card, id);
        return card;
    }

    /// <summary>Add it to its Card on a refusal card: Coach about its taf, with tafs cloud's message in the box.</summary>
    public static event Action<Tafs.Core.NeedsYou.Refusal>? RefusalChosen;

    int refusalsShown;

    /// <summary>
    /// A taf's fill and click refused because it's closed on its Card, as the phones' <c>RefusalPanel</c>, every word but the
    /// eyebrow tafs cloud's: Needs you in amber, the title, the line, and Add it to its Card, on the panel with an amber edge.
    /// </summary>
    internal void ShowRefusals(IReadOnlyList<Tafs.Core.NeedsYou.Refusal> refusals, bool mayUseCoach)
    {
        refusalsShown = refusals.Count;
        var cards = new List<(string Key, UIElement Card)>();
        foreach (var refusal in refusals)
        {
            var lines = new StackPanel { Spacing = 10 };
            lines.Children.Add(Words(NeedsYouScreen.Title(App.Words).ToUpper(Tafs.Core.Words.Locale.Culture(App.Words.Language)), 12, "TafsAmberText", semibold: true));
            lines.Children.Add(Words(refusal.Words.Title, 15, "TafsInk", semibold: true));
            lines.Children.Add(Words(refusal.Words.Body, 14, "TafsInk"));
            if (mayUseCoach)
            {
                var add = Button(refusal.Words.Add, "TafsPrimary", sending: false);
                add.Click += (_, _) => RefusalChosen?.Invoke(refusal);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(add, "needs-you.refusal.add");
                lines.Children.Add(add);
            }
            var card = new Border
            {
                Background = ChatViews.Themed("TafsPanel"), BorderBrush = ChatViews.Themed("TafsAmberEdge"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(16), Child = lines,
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(card, "needs-you.refusal." + refusal.Id);
            cards.Add((refusal.Id, card));
        }
        Place("refusals", cards.Select(c => (new NeedsYouRef("refusals", c.Key), "refusal|" + c.Key, c.Card)));
        ShowEmpty();
    }

    /// <summary>Open on a waiting question: the taf on Chat, where the question is.</summary>
    public static event Action<Tafs.Core.NeedsYou.ReplyWaiting>? ReplyWaitingChosen;

    int questionsShown;

    /// <summary>
    /// A run waiting on its taf's question, as Android's <c>ReplyWaitingPanel</c>, every word but the eyebrow tafs cloud's: Needs
    /// you in amber, tafs cloud's line, and its Open, on the panel with an amber edge. A question still waits on the person, so
    /// Needs you never says nothing does while one is here.
    /// </summary>
    internal void ShowRepliesWaiting(IReadOnlyList<Tafs.Core.NeedsYou.ReplyWaiting> replies)
    {
        questionsShown = replies.Count;
        var cards = new List<(string Key, UIElement Card)>();
        foreach (var reply in replies)
        {
            var lines = new StackPanel { Spacing = 10 };
            lines.Children.Add(Words(NeedsYouScreen.Title(App.Words).ToUpper(Tafs.Core.Words.Locale.Culture(App.Words.Language)), 12, "TafsAmberText", semibold: true));
            lines.Children.Add(Words(reply.Words.Line, 15, "TafsInk", semibold: true));
            var open = Button(reply.Words.Open, "TafsPrimary", sending: false);
            open.Click += (_, _) => ReplyWaitingChosen?.Invoke(reply);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(open, "needs-you.question.open");
            lines.Children.Add(open);
            var card = new Border
            {
                Background = ChatViews.Themed("TafsPanel"), BorderBrush = ChatViews.Themed("TafsAmberEdge"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(16), Child = lines,
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(card, "needs-you.question." + reply.Run);
            cards.Add((reply.Run, card));
        }
        Place("questions", cards.Select(c => (new NeedsYouRef("replies_waiting", c.Key), "question|" + c.Key, c.Card)));
        ShowEmpty();
    }

    static TextBlock Words(string text, double size, string brush, bool semibold = false) => new()
    {
        Text = App.Drawn(text), TextReadingOrder = App.ReadingOrder(text), FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = ChatViews.Themed(brush),
        FontWeight = semibold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
    };

    /// <summary>Why the last answer didn't go through, at the top in red, as the iPad's <c>lastError</c>; none hides it.</summary>
    internal void ShowError(string? why)
    {
        Error.Text = why ?? "";
        Error.Visibility = why is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Your step, each on its card, as the iPad's <c>YourStepCard</c>, every word tafs cloud's: its title as the eyebrow; the
    /// taf's name, 14 semibold; what, 16 semibold; why, 14 soft; the vendor's page as an outlined button only when tafs cloud
    /// vouched for its link, with its host under it, 12 mono dim; Done and Skip only when this PC can answer, off while
    /// answering.
    /// </summary>
    internal void ShowSteps(IReadOnlyList<YourStep> listed, bool canAnswer, IReadOnlySet<string> answering, HelloReadiness hello = HelloReadiness.Ready)
    {
        steps = listed;
        var cards = new List<(string Key, UIElement Card)>();
        foreach (var step in listed)
            cards.Add((step.Handoff, StepCard.Build(step, onTaf: false, canAnswer, answering.Contains(step.Handoff), hello, HelloNotReadyView,
                done => StepAnswerChosen?.Invoke(step, done))));
        Place("steps", cards.Select(c => (new NeedsYouRef("your_steps", c.Key), "step|" + c.Key, c.Card)));
        ShowEmpty();
    }

    /// <summary>
    /// Hello not ready, as the iPad's <c>ApprovalNotReady</c>: the line, then Open Settings (Windows' sign-in options) where
    /// setting Hello up is the way, and Check again.
    /// </summary>
    UIElement HelloNotReadyView(HelloNotReady notReady) => StepCard.NotReady(notReady, () => HelloCheckChosen?.Invoke());

    /// <summary>
    /// "Did this happen?", each call on its card, as the iPad's <c>DidThisHappenCard</c>: on the panel with the amber edge, its
    /// title in amber, 13 semibold; KIFF's words for the call, else its title, 15 semibold; the amount only without KIFF's
    /// words; why KIFF asks, 13 soft. For someone who answers held calls, the answers: until this PC approves, why it can't
    /// and Add this Windows PC, as on a held call.
    /// </summary>
    int cardUnitsShown;

    /// <summary>A Card unit's requests, each its panel (<see cref="CardUnitPanel"/>), with what this person may do on it.</summary>
    internal void ShowCardUnits(IReadOnlyList<Tafs.Core.Taf.CardUnitException> asks, Func<Tafs.Core.Taf.CardUnitException, Border> panel)
    {
        var cards = new List<(string Key, UIElement Card)>();
        foreach (var ask in asks) cards.Add((ask.Id, panel(ask)));
        cardUnitsShown = asks.Count;
        Place("card_units", cards.Select(c => (new NeedsYouRef("card_unit_exceptions", c.Key), "card_unit|" + c.Key, c.Card)));
        ShowEmpty();
    }

    int heldRepliesShown;

    /// <summary>
    /// The replies that wait to be sent, as the iPad's NeedsYouView: each taf on a panel with an amber edge, its avatar, its name, tafs
    /// cloud's line and a chevron, which opens it at that case; and Set aside under it, in tafs cloud's words.
    /// </summary>
    internal void ShowHeldReplies(IReadOnlyList<(Tafs.Core.Home.HomeTaf Taf, Tafs.Core.NeedsYou.HeldReply Reply)> waiting, IReadOnlyDictionary<string, string> problems,
        bool canSetAside, Action<string, Tafs.Core.NeedsYou.HeldReply> open, Action<string, Tafs.Core.NeedsYou.HeldReply> aside)
    {
        var w = App.Words;
        var cards = new List<(string Key, UIElement Card)>();
        foreach (var (taf, reply) in waiting)
        {
            var row = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new() { Width = GridLength.Auto }, new(), new() { Width = GridLength.Auto } } };
            var avatar = new Border
            {
                Width = 32, Height = 32, CornerRadius = new CornerRadius(10), Background = RecordLineView.Colour(taf.Colour), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = Tafs.Core.Taf.TafScreen.Initial(taf.Name), FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Colors.White), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            AutomationProperties.SetAccessibilityView(avatar, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            row.Children.Add(avatar);
            var words = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(new TextBlock { Text = App.Drawn(taf.Name), TextReadingOrder = App.ReadingOrder(taf.Name), FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Foreground = ChatViews.Themed("TafsInk") });
            words.Children.Add(new TextBlock { Text = App.Drawn(reply.Line), TextReadingOrder = App.ReadingOrder(reply.Line), FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = ChatViews.Themed("TafsSoft") });
            Grid.SetColumn(words, 1);
            row.Children.Add(words);
            var chevron = new FontIcon { Glyph = "", MirroredWhenRightToLeft = true, FontSize = 13, Foreground = ChatViews.Themed("TafsDim"), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(chevron, 2);
            row.Children.Add(chevron);
            var button = new Button
            {
                Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = ChatViews.Themed("TafsPanel"), BorderBrush = ChatViews.Themed("TafsAmberEdge"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(18), Padding = new Thickness(16),
            };
            AutomationProperties.SetName(button, taf.Name + ", " + reply.Line);
            AutomationProperties.SetHelpText(button, w.Get("needs_you.opens_where_you_answer", ("taf", taf.Name)));
            AutomationProperties.SetAutomationId(button, "needs-you.reply." + taf.Id);
            var id = taf.Id;
            button.Click += (_, _) => open(id, reply);
            // One card for the taf: the reply, its Set aside and why a press didn't go through stay together where the order puts it.
            var group = new StackPanel { Spacing = 14 };
            group.Children.Add(button);
            cards.Add((reply.Run ?? id, group));
            if (!canSetAside || !reply.CanSetAside) continue;
            var put = Button(reply.SetAside!, "TafsOutlineButton", sending: false);
            AutomationProperties.SetAutomationId(put, "needs-you.reply-set-aside." + reply.Run);
            AutomationProperties.SetHelpText(put, taf.Name + ", " + reply.Line);
            put.Click += (_, _) => aside(id, reply);
            group.Children.Add(put);
            if (problems.TryGetValue(reply.Run!, out var why))
                group.Children.Add(new TextBlock { Text = why, FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = ChatViews.Themed("TafsNoText") });
        }
        heldRepliesShown = waiting.Count;
        // Home's order names a taf's held replies under its doors, by the run its door light carries.
        Place("doors", cards.Select(c => (new NeedsYouRef("doors", c.Key), "door|" + c.Key, c.Card)));
        ShowEmpty();
    }

    /// <summary>The account Turn on alerts turns them on for; none hides the card.</summary>
    string? alertsTenant;

    /// <summary>
    /// The alerts card, while this account's alerts are off here (<see cref="AlertsScreen.Offers"/>): "Know the moment a taf
    /// needs you", "Get an alert when a taf needs you", and Turn on alerts, which turns on Account › Alerts' switch for it.
    /// </summary>
    internal void ShowAlertsCard(string? tenant)
    {
        var w = App.Words;
        alertsTenant = tenant;
        AlertsLead.Text = w.Get("needs_you.know_moment_taf_needs_you");
        AlertsLine.Text = w.Get("alert.prompt");
        AlertsOn.Content = w.Get("needs_you.turn_alerts");
        AlertsBlockedText.Text = w.Get("alert.allow_notifications");
        AlertsSettings.Content = w.Get("approval.open_settings");
        AlertsCard.Visibility = tenant is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>As Account › Alerts' switch: Windows asked first; refused, it says where to allow it and stays; allowed, on, and the card goes.</summary>
    void OnTurnOnAlerts(object sender, RoutedEventArgs e)
    {
        if (alertsTenant is not { } tenant) return;
        if (!Toasts.Allowed)
        {
            AlertsBlocked.Visibility = Visibility.Visible;
            return;
        }
        Alerts.Save(Alerts.Prefs.With(tenant, true));
        AlertsBlocked.Visibility = Visibility.Collapsed;
        ShowAlertsCard(null);
    }

    void OnAlertsSettings(object sender, RoutedEventArgs e) => _ = Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:notifications"));

    internal void ShowUnproven(IReadOnlyList<Unproven> calls, bool mayAnswerHolds)
    {
        var w = App.Words;
        unproven = calls;
        var cards = new List<(string Key, UIElement Card)>();
        var session = App.Sessions.Kept();
        var gate = NeedsYouScreen.Gate(w, session?.Mode.AsksPhone() == true);
        foreach (var call in calls)
        {
            var (title, said, amount, why) = DidThisHappen.Card(w, call);
            var lines = new StackPanel { Spacing = 10 };
            lines.Children.Add(Line(title, 13, "TafsAmberWords", semibold: true));
            lines.Children.Add(Line(said, 15, "TafsInkText", semibold: true));
            if (amount is not null) lines.Children.Add(Line(amount, 15, "TafsInkText"));
            if (why is not null) lines.Children.Add(Line(why, 13, "TafsSoftText"));
            if (DidThisHappen.Gate(mayAnswerHolds, session?.Mode ?? Tafs.Core.Kiff.ApprovalMode.View))
                lines.Children.Add(Gate(gate, []));
            var card = new Border
            {
                Background = ThemeBrush("TafsPanel"), BorderBrush = ChatViews.Themed("TafsAmberEdge"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(16), Child = lines,
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(card, "happened." + call.Proposal);
            cards.Add((call.Proposal, card));
        }
        Place(NeedsYouOrder.Unproven, cards.Select(c => (new NeedsYouRef(NeedsYouOrder.Unproven, c.Key), "unproven|" + c.Key, c.Card)));
        ShowEmpty();
    }

    /// <summary>A theme brush in this page's theme, as <see cref="CoachPanel"/> finds one: Theme.xaml's dictionaries first.</summary>
    Brush ThemeBrush(string key)
    {
        var theme = ActualTheme == ElementTheme.Dark ? "Dark" : "Light";
        foreach (var merged in Application.Current.Resources.MergedDictionaries.Prepend(Application.Current.Resources))
            if (merged.ThemeDictionaries.TryGetValue(theme, out var found) && found is ResourceDictionary d && d.TryGetValue(key, out var brush)
                && brush is Brush b)
                return b;
        return (Brush)Application.Current.Resources[key];
    }

    static TextBlock Line(string text, double size, string style, bool semibold = false) => new()
    {
        Text = App.Drawn(text), TextReadingOrder = App.ReadingOrder(text), FontSize = size, TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources[style],
        FontWeight = semibold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
    };
    /// <summary>Brings a hold's card into view, once it's laid out: the one a notification named.</summary>
    internal bool ShowHold(string hold)
    {
        var index = views.ToList().FindIndex(v => v.Call.KiffId == hold);
        if (index < 0) return false;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            heldCards.GetValueOrDefault(views[index])?.StartBringIntoView());
        return true;
    }
}
