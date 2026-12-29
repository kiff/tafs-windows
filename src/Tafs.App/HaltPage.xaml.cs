using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Tafs.Core.Taf;

namespace Tafs.App;

/// <summary>
/// What the Halt screen opens on: a taf by its tafs cloud id and name, or every taf with none; how it reads and sends a
/// halt as the session; and what reads the list again once a halt is sent, as the iPad's <c>refresh()</c>.
/// </summary>
/// <param name="Resume">Resume behind one Windows Hello (<see cref="HaltResume.ResumeAsync"/>), for a PC that resumes; none
/// for any other, which asks its phone (<paramref name="Phone"/>).</param>
/// <param name="Phone">The resume asked of the phone, for a PC that can't sign it; none where nothing can be asked.</param>
public sealed record HaltOpening(string? Taf, string Name, Func<string, Task<CloudRead>> Read, Func<string, Task<CloudRead>> Send, Action Halted,
    Func<Task<(Halt? Halt, string? Why)>>? Resume = null, PhoneResume? Phone = null);

/// <summary>
/// A resume asked of the phone, kept by the window and not by this screen: once the phone signed it, tafs cloud lets the taf run only
/// when it's told, so leaving the screen meanwhile must not leave the taf resumed at KIFF and stopped there.
/// </summary>
public sealed class PhoneResume(Tafs.Core.Kiff.PhoneAskCalls calls, Func<Task<(Halt? Halt, string? Why)>> release, Func<bool> current, Action resumed, Action addPhone)
{
    Tafs.Core.Kiff.PhoneAsk? ask;

    /// <summary>What the screen draws, called at each change; none while no Halt screen shows this resume.</summary>
    public Action? Changed { get; set; }

    /// <summary>What it came to, told to the Halt screen that shows it then, if any.</summary>
    public Action<Halt?, string?>? Came { get; set; }

    public Action AddPhone { get; } = addPhone;

    /// <summary>Where the ask is; none before the first.</summary>
    public Tafs.Core.Kiff.HeldAsk? State => ask?.State;

    /// <summary>Whether the phone signed it and tafs cloud is being told.</summary>
    public bool Releasing { get; private set; }

    /// <summary>Whether it still has something to wait for, whoever looks.</summary>
    public bool Waits => Releasing || ask is { Waits: true };

    public Task SendOnAsync(Tafs.Core.Kiff.OtherPhone other) => ask?.SendOnAsync(other, AskAsync) ?? Task.CompletedTask;

    public Task CancelAsync() => ask?.CancelAsync() ?? Task.CompletedTask;

    /// <summary>
    /// Asks the phone, and tells tafs cloud once it signed: the lists are read again, and the screen told, if one is open. Not
    /// approved, <see cref="State"/> has its line.
    /// </summary>
    public async Task AskAsync()
    {
        ask ??= new(calls, current, () => Changed?.Invoke());
        if (await ask.AskAsync() != Tafs.Core.Kiff.PhoneAskEnd.Approved || !current()) return;
        Releasing = true;
        Changed?.Invoke();
        var (halt, why) = await release();
        (Releasing, ask) = (false, null);
        if (halt is not null) resumed();
        Came?.Invoke(halt, why);
    }
}

/// <summary>
/// A halt of one taf or, with none, of every taf, as the iPad's <c>HaltScreen</c>. Halting is one click with no Windows
/// Hello: it only takes authority away. It reads Halted only once kiff/agents, KIFF and planque all hold it, Halting… until
/// then, and is read again every 2 seconds while halting, for up to 2 minutes. Resuming gives authority back, so it's
/// signed by this PC's passkey behind Windows Hello ("Resume with Windows Hello"); a PC that can't sign it asks its phone, and
/// KIFF says how it goes on where it can't be asked.
/// </summary>
public sealed partial class HaltPage : Page, IReadsAgain
{
    HaltOpening? opening;
    Halt halt = Halt.Running;

    /// <summary>Whether <see cref="halt"/> is what tafs cloud said, and if not, why its last read didn't come.</summary>
    bool known;
    string? unread;
    bool busy;

    /// <summary>Each opening moves it on: a read for a screen left behind is dropped.</summary>
    int shown;

    public HaltPage()
    {
        InitializeComponent();
        // Resume asks Windows Hello: while it can't confirm here, why and what to do beside it, in its place.
        ApprovalGate.Changed += OnHelloChanged;
        Unloaded += (_, _) => ApprovalGate.Changed -= OnHelloChanged;
    }

    void OnHelloChanged() => DispatcherQueue.TryEnqueue(() => { if (opening is not null) Show(); });

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        opening = e.Parameter as HaltOpening;
        if (opening is null) return;
        (known, unread) = (false, null);
        // One still waiting since an earlier look at this screen is drawn as it stands now.
        if (opening.Phone is { } waiting) (waiting.Changed, waiting.Came) = (Show, Settle);
        var w = App.Words;
        Heading.Text = w.Get(opening.Taf is null ? "taf.halt.title_all" : "taf.halt.title");
        TafName.Text = App.Drawn(opening.Taf is null ? w.Get("taf.halt.all_tafs") : opening.Name);
        TafName.TextReadingOrder = App.ReadingOrder(TafName.Text);
        HaltButton.Content = w.Get(opening.Taf is null ? "halt.all_now" : "halt.now");
        AgainButton.Content = w.Get("halt.again");
        ReadAgainButton.Content = w.Get("common.try_again");
        WaitingText.Text = w.Get("taf.halt.halting_wait");
        ResumeElsewhere.Text = w.Get("approval.device_can_not_approve_approve");
        ResumeButton.Content = w.Get("taf.halt.resume_with", ("biometry", Tafs.Core.Coach.CoachScreen.Biometry));
        Show();
        var at = ++shown;
        await RefreshAsync(at);
        await FollowAsync(at);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        shown++;
        if (opening?.Phone is { } waiting) (waiting.Changed, waiting.Came) = (null, null);
    }

    /// <summary>The halt as tafs cloud has it now (the iPad's <c>refreshHalt</c>); a read that fails leaves it as it was, and says so where none came before it.</summary>
    async Task RefreshAsync(int at)
    {
        if (opening is null) return;
        var read = await opening.Read(Halt.Path(opening.Taf));
        if (at != shown) return;
        if (read.Answer is { } answer && Halt.Read(answer) is { } h) (halt, known) = (h, true);
        else unread = read.Why ?? App.Words.Get("error.ours");
        Show();
    }

    void OnReadAgain(object sender, RoutedEventArgs e) => ReadAgain();

    void IReadsAgain.InternetBack()
    {
        if (!known && unread is not null) ReadAgain();
    }

    async void ReadAgain()
    {
        var at = shown;
        unread = null;
        Show();
        await RefreshAsync(at);
        await FollowAsync(at);
    }

    /// <summary>Read again every 2 seconds while it's halting, for up to 2 minutes.</summary>
    async Task FollowAsync(int at)
    {
        for (var i = 0; i < 60 && at == shown && halt.State == HaltState.Halting; i++)
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
            await RefreshAsync(at);
        }
    }

    /// <summary>
    /// Halt now, Halt all now, or Halt again, which asks a part that didn't take it again (the iPad's <c>halt</c>): the list
    /// is read again at once, so it reads halted there too, then the halt is followed.
    /// </summary>
    async void OnHalt(object sender, RoutedEventArgs e)
    {
        if (opening is null || busy) return;
        var w = App.Words;
        var at = shown;
        busy = true;
        Error.Visibility = Visibility.Collapsed;
        Show();
        var sent = await opening.Send(Halt.Path(opening.Taf));
        if (at != shown) return;
        if (sent.Answer is { } answer && Halt.Read(answer) is { } h)
        {
            (halt, known) = (h, true);
            opening.Halted();
        }
        else
        {
            Error.Text = w.Get(opening.Taf is null ? "taf.halt.not_halted_all" : "taf.halt.not_halted", ("why", sent.Why ?? w.Get("error.ours")));
            Error.Visibility = Visibility.Visible;
        }
        busy = false;
        Show();
        await FollowAsync(at);
    }

    /// <summary>
    /// Resume, as the iPad's: one Windows Hello, then KIFF, then tafs cloud. Taken, it reads Running, and the list and the
    /// sidebar are read again; not, why shows in red, and the halt stays.
    /// </summary>
    async void OnResume(object sender, RoutedEventArgs e)
    {
        if (opening?.Resume is not { } resume || busy) return;
        var at = shown;
        busy = true;
        Error.Visibility = Visibility.Collapsed;
        Show();
        var (h, why) = await resume();
        if (at != shown) return;
        busy = false;
        if (h is not null) opening.Halted();
        Settle(h, why);
    }

    /// <summary>The panel in Resume's place on a PC that can't sign it, as every other act its phone is asked for.</summary>
    UIElement PhoneArea(PhoneResume phone)
    {
        var place = opening?.Taf is null ? Tafs.Core.Kiff.HeldAskScreen.InHaltAll : Tafs.Core.Kiff.HeldAskScreen.InHalt;
        Tafs.Core.Kiff.AskShown Now() => Tafs.Core.Kiff.HeldAskScreen.Shown(App.Words, phone.State, DateTimeOffset.UtcNow, place, ChatViews.Zone);
        return PhonePanel.Draw(Now(), new(Now, busy || phone.Releasing ? null : () =>
            {
                Error.Visibility = Visibility.Collapsed;
                _ = phone.AskAsync();
            },
            () => _ = phone.CancelAsync(), phone.AddPhone, null, ActualTheme) { SendOn = p => _ = phone.SendOnAsync(p) });
    }

    /// <summary>What resuming came to: the halt as it reads now, or why it stays.</summary>
    void Settle(Halt? h, string? why)
    {
        if (h is not null) (halt, known) = (h, true);
        else if (why is not null)
        {
            Error.Text = why;
            Error.Visibility = Visibility.Visible;
        }
        Show();
    }

    void Show()
    {
        if (opening is null) return;
        var w = App.Words;
        var running = halt.State == HaltState.Running;
        TafName.Foreground = Brush(running ? "TafsDim" : "TafsNo");
        // Halting only takes authority away, so its button stands before the halt is known too.
        Headline.Text = known ? Halt.Headline(w, halt) : "";
        Headline.Visibility = known ? Visibility.Visible : Visibility.Collapsed;
        ReadAgainButton.Visibility = !known && unread is not null ? Visibility.Visible : Visibility.Collapsed;
        var allHalted = opening.Taf is null && halt.State == HaltState.Halted;
        Art.Visibility = allHalted ? Visibility.Visible : Visibility.Collapsed;
        if (allHalted) Art.Child ??= Illustrations.AllHalted();
        Explanation.Text = known ? Halt.Explanation(w, halt, opening.Taf is null, TimeZoneInfo.Local) : Halt.Unread(w, TafName.Text, unread);
        // Halt all's ⓘ: what it does, what waits, when to use it; a taf's own halt has none.
        var sheet = opening.Taf is null ? halt.Sheet : null;
        if (sheet is null) SheetSlot.Content = null;
        else if (SheetSlot.Content is not HyperlinkButton { Tag: DoorSettingSheet shown } || !SameSheet(shown, sheet)) SheetSlot.Content = SheetButton(sheet);
        SheetSlot.Visibility = sheet is null ? Visibility.Collapsed : Visibility.Visible;

        Holds.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        HoldRows.Children.Clear();
        HoldRows.Children.Add(new TextBlock { Text = w.Get("taf.halt.who_holds"), Style = (Style)Application.Current.Resources["TafsEyebrow"] });
        HoldRows.Children.Add(HoldRow(w.Get("taf.halt.no_run_starts"), halt.Runtime));
        HoldRows.Children.Add(HoldRow(w.Get("taf.halt.kiff_refuses"), halt.Kiff));
        HoldRows.Children.Add(HoldRow(w.Get("taf.halt.connection_sends_nothing"), halt.Planque));
        if (halt.Account && opening.Taf is not null)
            HoldRows.Children.Add(new TextBlock { Text = w.Get("taf.halt.halted_with_all"), FontSize = 13, TextWrapping = TextWrapping.Wrap,
                Style = (Style)Application.Current.Resources["TafsDimText"] });

        HaltButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        HaltButton.IsEnabled = !busy;
        if (busy && running) HaltButton.Content = w.Get("taf.halt.halting");
        else HaltButton.Content = w.Get(opening.Taf is null ? "halt.all_now" : "halt.now");
        Waiting.Visibility = halt.State == HaltState.Halting ? Visibility.Visible : Visibility.Collapsed;
        AgainButton.Visibility = Waiting.Visibility;
        AgainButton.IsEnabled = !busy;
        // A taf halted with every taf is resumed from every taf's screen, as the iPad's.
        var resumable = halt.State == HaltState.Halted && !(halt.Account && opening.Taf is not null);
        // No internet, or Windows Hello not ready here: why and what to do in Resume's place, as the iPad's ApprovalGate.
        var notReady = resumable && opening.Resume is not null ? ApprovalGate.Stops() : null;
        ResumeHello.Content = notReady;
        ResumeHello.Visibility = notReady is null ? Visibility.Collapsed : Visibility.Visible;
        ResumeButton.Visibility = resumable && opening.Resume is not null && notReady is null ? Visibility.Visible : Visibility.Collapsed;
        ResumeButton.IsEnabled = !busy;
        if (busy && resumable) ResumeButton.Content = w.Get("taf.halt.resuming");
        else ResumeButton.Content = w.Get("taf.halt.resume_with", ("biometry", Tafs.Core.Coach.CoachScreen.Biometry));
        var phone = resumable && opening.Resume is null ? opening.Phone : null;
        ResumePhone.Content = phone is null ? null : PhoneArea(phone);
        ResumePhone.Visibility = phone is null ? Visibility.Collapsed : Visibility.Visible;
        ResumeElsewhere.Visibility = resumable && opening.Resume is null && phone is null ? Visibility.Visible : Visibility.Collapsed;
        // Beside Resume, what runs first once it's resumed, when anything waits.
        var held = resumable && opening.Taf is null ? halt.HeldLine : null;
        HeldLine.Text = held ?? "";
        HeldLine.Visibility = held is null ? Visibility.Collapsed : Visibility.Visible;
    }

    static bool SameSheet(DoorSettingSheet a, DoorSettingSheet b) => a.Title == b.Title && a.Sections.SequenceEqual(b.Sections);

    /// <summary>Halt all's ⓘ, named by its sheet's title for a screen reader; it opens the sheet.</summary>
    HyperlinkButton SheetButton(DoorSettingSheet sheet)
    {
        var info = new HyperlinkButton
        {
            Padding = new Thickness(2, 0, 2, 0), MinWidth = 0, MinHeight = 0, VerticalAlignment = VerticalAlignment.Center,
            Content = new FontIcon { Glyph = "\uE946", FontSize = 12 },
            Foreground = Brush("TafsDim"),
            Tag = sheet,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(info, sheet.Title);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(info, "halt.sheet");
        info.Click += async (_, _) => await SettingSheet.ShowAsync(XamlRoot, ActualTheme, sheet);
        return info;
    }

    /// <summary>One part of the halt (the iPad's <c>HoldRow</c>): a check once it holds it, its words, and Done or Waiting.</summary>
    Grid HoldRow(string text, bool held)
    {
        var w = App.Words;
        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var mark = new FontIcon { Glyph = ((char)(held ? 0xE73E : 0xEA3A)).ToString(), FontSize = 14,
            Foreground = Brush(held ? "TafsOk" : "TafsDim") };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(mark, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var words = new TextBlock { Text = text, FontSize = 15, TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["TafsInkText"] };
        var state = new TextBlock { Text = w.Get(held ? "taf.halt.part_held" : "taf.halt.part_waiting"), FontSize = 13,
            Style = (Style)Application.Current.Resources["TafsDimText"] };
        Grid.SetColumn(words, 1);
        Grid.SetColumn(state, 2);
        row.Children.Add(mark);
        row.Children.Add(words);
        row.Children.Add(state);
        return row;
    }

    /// <summary>A theme brush for the window's theme, light or dark, as the Coach panel finds one.</summary>
    Microsoft.UI.Xaml.Media.Brush Brush(string key)
    {
        var theme = ActualTheme == ElementTheme.Dark ? "Dark" : "Light";
        foreach (var merged in Application.Current.Resources.MergedDictionaries.Prepend(Application.Current.Resources))
            if (merged.ThemeDictionaries.TryGetValue(theme, out var found) && found is ResourceDictionary d && d.TryGetValue(key, out var brush)
                && brush is Microsoft.UI.Xaml.Media.Brush b)
                return b;
        return (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[key];
    }
}
