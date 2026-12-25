using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Tafs.Core.Account;
using Tafs.Core.SignIn;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.App;

/// <summary>What Account opens with: whether the window shows the iPad's sample, the theme it's in, and tafs cloud's read as the session.</summary>
/// <param name="Write">A write to tafs cloud as the session (method, path, body): the consent and the suggestions setting.</param>
/// <param name="Manages">Whether this person manages the account's tafs (KIFF's <c>cards.manage</c>): who may change suggestions.</param>
public sealed record AccountOpening(bool Sample, ElementTheme Theme, Func<string, Task<CloudRead>>? Read = null,
    KiffAccount? Account = null, Func<string, string, byte[]?, Task<CloudRead>>? Write = null, bool Manages = false,
    Func<string, Task<(string? Zone, string? Why)>>? SetTimeZone = null, Func<Task<(Deleted Done, string? Why)>>? DeleteAccount = null,
    Func<Task<bool>>? ChromesOffered = null, Func<Task<CloudRead>>? ReadSignIn = null, Func<Task<CloudRead>>? SignInOff = null,
    DataExportCalls? Data = null, bool KiffShown = false);

/// <summary>
/// "Download my data" as the session (<see cref="DataExport"/>): where the person's download stands, and the tap that starts
/// it, signed for planque's part with this PC's device key when it can be, and Save's stream, which stops when the session
/// ends (a sign-out, or another account signing in).
/// </summary>
public sealed record DataExportCalls(Func<Task<CloudRead>> Read, Func<Task<CloudRead>> Start, Func<Uri, Stream, Task<bool>> Download);

/// <summary>
/// Account. Its rows follow where this PC stands (the sample, signed in with KIFF, or signed out). The KIFF account's name,
/// Signed in as and the plan come with KIFF's and tafs cloud's reads.
/// </summary>
public sealed partial class AccountPage : Page, IReadsAgain
{
    public static event Action? SignInChosen;
    public static event Action? SignedOut;
    public static event Action? AddThisDeviceChosen;
    public static event Action? ClearSampleChosen;
    public static event Action<ElementTheme>? ThemeChosen;
    public static event Action? AlertsChosen;
    public static event Action? DevicesChosen;
    public static event Action? PeopleChosen;
    public static event Action? ConnectAppsChosen;
    public static event Action? ChromeChosen;
    public static event Action? FilesChosen;

    /// <summary>Close: Account goes, and what was open before it shows again.</summary>
    public static event Action? CloseChosen;

    void OnClose(object sender, RoutedEventArgs e) => CloseChosen?.Invoke();
    public static event Action? UsageChosen;

    /// <summary>Asks before tafs starts again, while a message still waits for the internet (<c>MainWindow.MayLeaveAsync</c>).</summary>
    public static Func<Task<bool>>? MayStartAgain { get; set; }
    public static event Action? BuyingChosen;

    AccountOpening opening = new(false, ElementTheme.Default);
    // Export my chats, as the iPad's ExportChatsSection: preparing, why the last one failed, and the files it made.
    bool exporting;
    string? exportWhy;
    IReadOnlyList<string>? exported;

    // Download my data: off until tafs cloud says it has it (then Export my chats stays); where it stands; why a read or a
    // save didn't go; and whether a save is on its way. Read again every 5 s while it's preparing, while Account shows,
    // until a read is refused.
    bool dataOff = true;
    DataExportState? data;
    string? dataWhy;
    bool dataBusy;
    DispatcherTimer? dataPoll;

    public AccountPage()
    {
        InitializeComponent();
        Unloaded += (_, _) => StopDataPoll();
        // The rows' chevrons take this page's theme as it shows: drawn again when it changes (Account › Appearance, or Windows').
        ActualThemeChanged += (_, _) => Show();
    }

    static Style Look(string key) => (Style)Application.Current.Resources[key];

    /// <summary>The theme the rows are drawn in: this page's, as it showed when <see cref="Show"/> last ran.</summary>
    static ElementTheme rowTheme = ElementTheme.Light;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        AutomationProperties.SetName(CloseButton, App.Words.Get("common.close"));
        var was = opening;
        opening = e.Parameter as AccountOpening ?? opening;
        // A Save or a tap still under way for the account shown before is that one's: this one starts free.
        if (!DataExport.SameCalls(opening.Data, was.Data)) dataBusy = false;
        chromesOffered = false;
        Show();
        (dataOff, data, dataWhy) = (true, null, null);
        ReadAll();
    }

    void ReadAll()
    {
        _ = ReadSettingsAsync();
        _ = ReadChromesAsync();
        _ = ReadSignInAsync();
        _ = ReadDataAsync();
    }

    // A row that couldn't be read isn't drawn, and only the consent is there for everybody: without it, all are read again.
    void IReadsAgain.InternetBack()
    {
        if (consent is null || codeSignInWhy is not null) ReadAll();
    }

    /// <summary>Where the download stands, as tafs cloud says it; read every 5 s while it's preparing, while Account shows.</summary>
    async Task ReadDataAsync()
    {
        if (opening.Data is not { } calls || opening.Sample) return;
        var mine = opening;
        var read = await calls.Read();
        var (off, state, why) = DataExport.Read(App.Words, read);
        if (opening != mine) return;
        // Until tafs cloud has said where the download stands, a read that didn't go keeps Export my chats, and Delete
        // account its export_first line.
        if (DataExport.KeepsExport(off, state, data)) return;
        // A read that only failed says nothing under the row: the poll reads again in 5 s.
        (dataOff, dataWhy) = (off, DataExport.PolledWhy(read, why, dataWhy));
        data = state ?? (off ? null : data);
        Show();
        // A refused read (signed out, not allowed) says why under the row and stops reading: 5 s later it would say the same.
        if (DataExport.KeepsReading(data, DataExport.Refused(read))) StartDataPoll();
        else StopDataPoll();
    }

    void StartDataPoll()
    {
        if (dataPoll is not null) return;
        dataPoll = new DispatcherTimer { Interval = DataExport.Poll };
        dataPoll.Tick += (_, _) => _ = ReadDataAsync();
        dataPoll.Start();
    }

    void StopDataPoll()
    {
        dataPoll?.Stop();
        dataPoll = null;
    }

    /// <summary>The tap: one download at a time; while one is preparing, it shows that one.</summary>
    async Task StartDataAsync()
    {
        if (opening.Data is not { } calls || dataBusy || data?.Status == DataExportStatus.Preparing) return;
        var mine = opening;
        (dataBusy, dataWhy) = (true, null);
        Show();
        var answer = await DataExport.StartAsync(calls.Start, calls.Read);
        // A theme tap or the account's read replaces the opening, never the account: busy is freed for the same calls.
        if (DataExport.SameCalls(opening.Data, calls)) dataBusy = false;
        if (opening != mine)
        {
            Show();
            return;
        }
        var (off, state, why) = DataExport.Read(App.Words, answer);
        (dataOff, data, dataWhy) = (off, state ?? data, why);
        Show();
        if (DataExport.KeepsReading(data, DataExport.Refused(answer))) StartDataPoll();
    }

    /// <summary>
    /// Save, under way from the tap, as on the phones and the Mac: Save shows its ring while the picker is up, the link is read
    /// and the file comes, so a second tap opens no second picker and no second download. Every way out offers Save again.
    /// </summary>
    async Task SaveDataAsync()
    {
        if (opening.Data is not { } calls || dataBusy) return;
        var mine = opening;
        dataBusy = true;
        Show();
        try { await SaveDataPickedAsync(calls, mine); }
        finally
        {
            // Only this account's Save frees the button (a theme tap or the account's read changes the opening, not the
            // account): one Account showed again for another is already free.
            if (DataExport.SameCalls(opening.Data, calls))
            {
                dataBusy = false;
                Show();
            }
        }
    }

    /// <summary>
    /// Save: where the person picks first, then a fresh minute's link, then the .zip streamed there, never into memory and
    /// never anywhere else first. One that doesn't finish is removed.
    /// </summary>
    async Task SaveDataPickedAsync(DataExportCalls calls, AccountOpening mine)
    {
        var w = App.Words;
        var name = DataExport.FileName(data ?? new DataExportState(DataExportStatus.Ready));
        var picker = new Windows.Storage.Pickers.FileSavePicker { SuggestedFileName = Path.GetFileNameWithoutExtension(name) };
        picker.FileTypeChoices.Add("ZIP", [".zip"]);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, App.WindowHandle);
        var asked = DateTime.UtcNow;
        if (await picker.PickSaveFileAsync() is not { } target) return;
        var path = target.Path;
        // For a new name, the dialog has already put an empty file there: a save that doesn't finish removes it.
        var placeholder = new FileInfo(path) is { Exists: true } f && DataExport.MadeByTheDialog(f.Length, f.CreationTimeUtc, asked);
        var saved = false;
        var failed = DataExport.SaveFailure.Stopped;
        try
        {
            if (opening != mine) return;
            // The link lasts a minute: read now, after the pick.
            var (_, state, why) = DataExport.Read(App.Words, await calls.Read());
            if (opening != mine) return;
            if (state is not { Status: DataExportStatus.Ready, Url: { } link })
            {
                // Gone after its 24 hours says so (export.download_gone); a preparing or failed one shows on its row.
                (data, dataWhy) = (state ?? data, DataExport.SaveRefused(w, state, why));
                Show();
                // One preparing again reads every 5 s, as the row's own reads do.
                if (DataExport.KeepsReading(data, false)) StartDataPoll();
                return;
            }
            data = state;
            dataWhy = null;
            Show();
            // Written beside the picked file and moved onto it only once whole, as the phones and the Mac do: a download
            // that fails (a link run out, no network, a sign-out) removes only its .part, and a file the person picked to
            // replace stays theirs.
            var part = path + ".part";
            try
            {
                await using (var file = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                    saved = await calls.Download(link, file);
                if (saved && opening == mine) File.Move(part, path, overwrite: true);
                else saved = false;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // This PC couldn't write the file (the download's own failures come back as false, never thrown).
                saved = false;
                failed = DataExport.SaveFailure.NotWritten;
            }
            if (!saved)
            {
                // What was written is removed, as a download that failed.
                try { File.Delete(part); } catch (Exception gone) when (gone is IOException or UnauthorizedAccessException) { }
            }
            if (opening != mine) return;
            if (!saved) dataWhy = DataExport.SaveFailed(w, failed);
            Show();
        }
        finally
        {
            if (!saved && placeholder)
                try { File.Delete(path); } catch (Exception gone) when (gone is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Download my data (design download-my-data-mockup): the row, then where it stands (Preparing, with "You can leave this
    /// screen"; Ready with its size and Save; or why it failed, to start again), and why a read or a save didn't go.
    /// </summary>
    List<UIElement> DataRows(WordBook w)
    {
        var rows = new List<UIElement>
        {
            Action(w.Get(data?.Status == DataExportStatus.Failed ? "common.try_again" : "export.download_row"), "TafsAccentText", () => _ = StartDataAsync()),
        };
        var line = DataExport.Line(w, data);
        switch (data?.Status)
        {
            case DataExportStatus.Preparing:
                var preparing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, MinHeight = 44 };
                preparing.Children.Add(new ProgressRing { IsActive = true, Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center });
                preparing.Children.Add(new TextBlock { Text = line, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Style = Look("TafsDimText") });
                rows.Add(preparing);
                break;
            case DataExportStatus.Ready:
                var ready = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, MinHeight = 44 };
                ready.Children.Add(new TextBlock { Text = "✓ " + line, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Style = Look("TafsOkText") });
                if (dataBusy) ready.Children.Add(new ProgressRing { IsActive = true, Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center });
                else
                {
                    // Save only: the .zip goes where the person picks, and nowhere before (no Share, which would write it elsewhere first).
                    var save = new Button { Content = w.Get("common.save") };
                    AutomationProperties.SetAutomationId(save, "settings.download_my_data.save");
                    save.Click += (_, _) => _ = SaveDataAsync();
                    ready.Children.Add(save);
                }
                rows.Add(ready);
                // How long it's kept, and that a new one replaces it: only once it's ready, as the phones'.
                if (DataExport.KeptLine(w, data) is { } kept)
                    rows.Add(new TextBlock { Text = kept, FontSize = 13, TextWrapping = TextWrapping.Wrap, Style = Look("TafsSoftText"), Margin = new Thickness(0, 0, 0, 8) });
                break;
            case DataExportStatus.Failed:
                rows.Add(new TextBlock { Text = line, FontSize = 13, TextWrapping = TextWrapping.Wrap, Style = Look("TafsNoText"), Margin = new Thickness(0, 8, 0, 8) });
                break;
        }
        if (dataWhy is { } why)
            rows.Add(new TextBlock { Text = why, FontSize = 13, TextWrapping = TextWrapping.Wrap, Style = Look("TafsNoText"), Margin = new Thickness(0, 8, 0, 8) });
        return rows;
    }

    /// <summary>Account › Sign-in, the email-code setting, as KIFF reads it; none until read, or for a session without it.</summary>
    CodeSignIn? codeSignIn;
    string? codeSignInWhy;
    bool codeSignInBusy;
    /// <summary>KIFF's page was opened to turn it on: the setting is read again when the person comes back to tafs.</summary>
    bool codeSignInOpened;

    async Task ReadSignInAsync()
    {
        if (opening.ReadSignIn is not { } read) return;
        var mine = opening;
        var answer = await read();
        if (opening != mine) return;
        if (answer.Answer is { } a && CodeSignIn.Read(a) is { } setting) (codeSignIn, codeSignInWhy) = (setting, null);
        else codeSignInWhy = App.Words.Get("settings.sign_in_code.not_loaded", ("why", answer.Why ?? App.Words.Get("error.ours")));
        Show();
    }

    /// <summary>The window is in front again: after KIFF's page was opened to turn it on, the setting is read again, as the iPad's after its sheet.</summary>
    internal void CameBack()
    {
        if (!codeSignInOpened) return;
        codeSignInOpened = false;
        _ = ReadSignInAsync();
    }

    /// <summary>Turn off goes straight from here; Turn on opens KIFF's own sign-in page, where the person confirms it's them.</summary>
    async Task ChangeSignInAsync(CodeSignInAction action)
    {
        var w = App.Words;
        if (codeSignInBusy) return;
        if (action == CodeSignInAction.TurnOn)
        {
            codeSignInOpened = true;
            _ = Windows.System.Launcher.LaunchUriAsync(CodeSignIn.KiffPage);
            return;
        }
        if (action != CodeSignInAction.TurnOff || opening.SignInOff is not { } off) return;
        var mine = opening;
        (codeSignInBusy, codeSignInWhy) = (true, null);
        Show();
        var answer = await off();
        codeSignInBusy = false;
        if (opening != mine) return;
        if (answer.Answer is { } a && CodeSignIn.Read(a) is { } setting) codeSignIn = setting;
        else codeSignInWhy = w.Get("settings.sign_in_code.not_changed", ("why", answer.Why ?? w.Get("error.ours")));
        Show();
    }

    /// <summary>Account › Sign-in, as the iPad's <c>CodeSignInRow</c>: the setting On or Off, its help, its button, the line under it, why it failed.</summary>
    void SignInSection(Tafs.Core.Words.WordBook w)
    {
        if (codeSignIn is null && codeSignInWhy is null) return;
        var rows = new List<UIElement>();
        if (codeSignIn?.Lines(w) is { } lines)
        {
            rows.Add(Row(lines.Label, lines.Value));
            rows.Add(Words(lines.Help, "TafsSoftText", 13));
            if (lines.Button is { } words)
            {
                var b = Action(words, lines.Action == CodeSignInAction.TurnOff ? "TafsNoText" : "TafsAccentText", () => _ = ChangeSignInAsync(lines.Action));
                b.IsEnabled = !codeSignInBusy;
                AutomationProperties.SetAutomationId(b, lines.Action == CodeSignInAction.TurnOff ? "settings.sign-in-code.off" : "settings.sign-in-code.on");
                rows.Add(b);
            }
            if (lines.Note is { } note) rows.Add(Words(note, "TafsSoftText", 13));
            // Never give the code away: said here, beside the setting, where the code can be turned on.
            if (HelpSections.CodeLine(w, codeSignIn.Available) is { } safe) rows.Add(Words(safe, "TafsDimText", 13));
        }
        if (codeSignInWhy is { } why) rows.Add(Words(why, "TafsNoText", 13));
        Section(w.Get("settings.sign_in_code.title"), rows);
    }

    /// <summary>Whether Account shows Chrome: only once planque lists the account's Chromes (its switch decides, never the app).</summary>
    bool chromesOffered;

    async Task ReadChromesAsync()
    {
        if (opening.ChromesOffered is not { } offered) return;
        var mine = opening;
        var on = await offered();
        if (opening != mine || on == chromesOffered) return;
        chromesOffered = on;
        Show();
    }

    string? zoneWhy;
    bool zoneBusy;

    /// <summary>Use this PC's zone; taken, the window reads the account again and Account follows; not, why shows under it.</summary>
    async Task UseZoneAsync(Func<string, Task<(string? Zone, string? Why)>> set, string zone)
    {
        if (zoneBusy) return;
        var mine = opening;
        (zoneBusy, zoneWhy) = (true, null);
        var (_, why) = await set(zone);
        if (opening != mine) return;
        (zoneBusy, zoneWhy) = (false, why);
        Show();
    }

    // The AI-data consent and Coach's suggestions, as tafs cloud has them; none until read, and then their rows show.
    AiConsent? consent;
    Suggestions? suggestions;
    string? settingsWhy;
    bool settingsBusy;

    /// <summary>The consent and suggestions read as Account opens, as the iPad's <c>loadAIConsent</c> and <c>loadSuggestions</c>.</summary>
    async Task ReadSettingsAsync()
    {
        if (opening.Sample || opening.Read is not { } read || App.Sessions.Kept() is null) return;
        var mine = opening;
        var c = await read(AiConsent.Path);
        var s = await read(Suggestions.Path);
        if (opening != mine) return;
        consent = c.Answer is { } ca ? AiConsent.Read(ca) : null;
        suggestions = s.Answer is { } sa ? Suggestions.Read(sa) : null;
        Show();
    }

    /// <summary>A change to one of them: busy meanwhile; taken, tafs cloud's answer is drawn; not, why shows in red under it.</summary>
    async Task ChangeAsync(string method, string path, byte[]? body, Action<System.Text.Json.JsonElement> taken)
    {
        if (opening.Write is not { } write || settingsBusy) return;
        var mine = opening;
        (settingsBusy, settingsWhy) = (true, null);
        Show();
        var answer = await write(method, path, body);
        if (opening != mine) return;
        settingsBusy = false;
        if (answer.Answer is { } json) taken(json);
        else settingsWhy = answer.Why ?? App.Words.Get("error.ours");
        Show();
    }

    /// <summary>The KIFF account, once read: Your account's rows are drawn again with it.</summary>
    internal void ShowAccount(KiffAccount? account)
    {
        opening = opening with { Account = account };
        Show();
    }

    void Show()
    {
        var w = App.Words;
        Heading.Text = w.Get("settings.title");
        rowTheme = ActualTheme;
        while (Sections.Children.Count > 1) Sections.Children.RemoveAt(1);
        var kept = opening.Sample ? null : App.Sessions.Kept();
        // A screenshot of Download my data's row draws a KIFF account from files, with no session.
        var mode = opening.KiffShown ? AccountMode.Kiff : AccountScreen.ModeOf(opening.Sample, kept);

        var account = new List<UIElement> { Row(w.Get("settings.mode"), AccountScreen.ModeWords(w, mode)) };
        // The KIFF account, as the iPad's Your account and AccountView: its name, its id when it differs, who is signed in
        // (each said once), and its time zone, which ends a Card's day.
        if (mode == AccountMode.Kiff && opening.Account is { } kiff)
        {
            // Only what KIFF takes from this session: a view-only one is offered neither change.
            var offered = kiff.Offered(AccountScreen.ViewOnly(mode, kept));
            account.Add(Row(w.Get("settings.kiff_account"), kiff.Name));
            if (kiff.Slug != kiff.Name) account.Add(Row(w.Get("settings.account_id"), kiff.Slug));
            if (kiff.SignedInAs is { } email) account.Add(Row(w.Get("settings.signed_in_as"), email));
            // Any zone, from tafs cloud's list, for a session KIFF lets change it, as the iPad's TimePicker; else the zone alone.
            if (offered.TimeZone && opening.SetTimeZone is { } choose && opening.Read is { } readZones)
                account.Add(Choose(w.Get("settings.time_zone_title"), kiff.TimeZone ?? "UTC", () => _ = PickZoneAsync(choose, readZones, kiff.TimeZone ?? "UTC")));
            else account.Add(Row(w.Get("settings.time_zone_title"), kiff.TimeZone ?? "UTC"));
            // This PC's zone, when the account's differs, as the iPad's "Use this iPad: …": one Windows Hello, then the device
            // key signs KIFF's change. Holds' deadlines, Activity, the Record and what tafs write use it.
            if (offered.TimeZone && opening.SetTimeZone is { } set && AccountTimeZone.ThisPc(TimeZoneInfo.Local) is { } here && here != (kiff.TimeZone ?? "UTC"))
                account.Add(Action(w.Get("settings.use_device_zone", ("device", w.Get("device.windows")), ("identifier", here)), "TafsAmberWords",
                    () => _ = UseZoneAsync(set, here)));
            if (offered.Delete && opening.DeleteAccount is { } delete)
                account.Add(Action(w.Get("settings.delete_account.row"), "TafsNoText", () => _ = DeleteAccountAsync(delete)));
            if (zoneWhy is { } why) account.Add(new TextBlock { Text = why, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 0, 20, 12), Style = Look("TafsNoText") });
        }
        // View only exactly when the session says view: Add this Windows PC pairs it.
        if (AccountScreen.ViewOnly(mode, kept))
        {
            account.Add(Row(w.Get("pair.view_only.title"), ""));
            account.Add(Action(w.Get("pair.view_only.add", ("device", w.Get("device.windows"))), "TafsAmberWords", () => AddThisDeviceChosen?.Invoke()));
        }
        Section(w.Get("settings.your_account"), account);
        // People & apps, as the iPad's, for a KIFF account: People & groups, then Devices.
        if (mode == AccountMode.Kiff)
            Section(w.Get("settings.people_apps"),
            [
                Opens(Row(w.Get("people.title"), "", chevron: true), w.Get("people.title"), () => PeopleChosen?.Invoke()),
                Opens(Row(w.Get("settings.devices.title"), "", chevron: true), w.Get("settings.devices.title"), () => DevicesChosen?.Invoke()),
                // Chrome (docs/chrome.md): only once planque offers Chromes, as the iPad's.
                // With what a Chrome does for tafs under it, beside the row that opens it.
                .. (chromesOffered ? new UIElement[] { Opens(Row(w.Get("chrome.title"), "", chevron: true), w.Get("chrome.title"), () => ChromeChosen?.Invoke()),
                    Words(HelpSections.ChromeLine(w, chromesOffered)!, "TafsSoftText", 13) } : []),
                Opens(Row(w.Get("connect.apps.title"), "", chevron: true), w.Get("connect.apps.title"), () => ConnectAppsChosen?.Invoke()),
                // Files (docs/files.md): every file the account's tafs delivered.
                Opens(Row(w.Get("files.title"), "", chevron: true), w.Get("files.title"), () => FilesChosen?.Invoke()),
            ]);
        // What a new Coach conversation offers, as tafs cloud keeps it: its words say what the switch does now. Only someone who
        // manages the account's tafs changes it, as the iPad's.
        if (mode == AccountMode.Kiff && suggestions is { } shown)
        {
            var toggle = new ToggleSwitch { IsOn = shown.Show, IsEnabled = opening.Manages && !settingsBusy, OnContent = "", OffContent = "" };
            AutomationProperties.SetName(toggle, w.Get("settings.show_suggestions"));
            AutomationProperties.SetAutomationId(toggle, "show-suggestions");
            toggle.Toggled += (_, _) => _ = ChangeAsync("PUT", Suggestions.Path, Suggestions.Body(toggle.IsOn), j => suggestions = Suggestions.Read(j) ?? suggestions);
            var lines = new StackPanel { Spacing = 2 };
            lines.Children.Add(new TextBlock { Text = w.Get("settings.show_suggestions"), FontSize = 15, Style = Look("TafsInkText") });
            if (shown.Words.Length > 0) lines.Children.Add(new TextBlock { Text = shown.Words, FontSize = 13, TextWrapping = TextWrapping.Wrap, Style = Look("TafsSoftText") });
            var row = new Grid { Padding = new Thickness(20, 12, 20, 12), ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } } };
            row.Children.Add(lines);
            Grid.SetColumn(toggle, 1);
            row.Children.Add(toggle);
            Section(w.Get("coach.title"), [row]);
        }
        // Plan, as the iPad's: Plan & usage, opening its screen.
        if (mode == AccountMode.Kiff)
            Section(w.Get("settings.plan"), [
                Opens(Row(w.Get("usage.title"), "", chevron: true), w.Get("usage.title"), () => UsageChosen?.Invoke()),
                // Buying (docs/buying.md): who a taf's orders are for and where they go; its page says who may change it.
                Opens(Row(w.Get("buying.title"), "", chevron: true), w.Get("buying.title"), () => BuyingChosen?.Invoke()),
            ]);
        Section(null, [Opens(Row(w.Get("settings.alerts"), "", chevron: true), w.Get("settings.alerts"), () => AlertsChosen?.Invoke())]);
        Section(w.Get("settings.theme_title"), [ThemePicker(w)]);
        // Sign-in, the email-code setting, as the iPad's Account preferences.
        if (mode == AccountMode.Kiff) SignInSection(w);
        // The AI-data consent, as the iPad's AIConsentRow: given, its words and Withdraw in red; not given, its own screen. Every
        // word is tafs cloud's.
        if (mode == AccountMode.Kiff && consent is { Drawable: true } ai)
        {
            var rows = new List<UIElement>();
            if (ai.Given)
            {
                rows.Add(Row(ai.Words.Given, ""));
                if (ai.Words.Withdraw.Length > 0)
                    rows.Add(Action(ai.Words.Withdraw, "TafsNoText", () => _ = ChangeAsync("DELETE", AiConsent.Path, null, j => consent = AiConsent.Read(j) ?? consent)));
            }
            else rows.Add(Action(ai.Words.Title, "TafsAmberWords", () => _ = AskConsentAsync(ai)));
            if (settingsWhy is { } why) rows.Add(new TextBlock { Text = why, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 0, 20, 12), Style = Look("TafsNoText") });
            Section(null, rows);
        }
        Section(w.Get("settings.language_title"),
        [
            Row(w.Get("settings.language_title"), AccountScreen.LanguageName(w.Language)),
            // The app's own picker, as Android's: this PC's language, then tafs's 8, each named in itself.
            Action(w.Get("settings.change_language"), "TafsAmberWords", () => _ = ChooseLanguageAsync()),
        ]);
        // Their own copy, for their rights of access and portability, for a KIFF account, as the iPad's.
        // Download my data, in Export my chats' place once tafs cloud has it (design download-my-data-mockup).
        if (mode == AccountMode.Kiff && !dataOff)
        {
            Section(null, DataRows(w));
            // Its screenshot shows the row, wherever it falls on the page.
            if (opening.KiffShown && Sections.Children[^1] is FrameworkElement dataSection)
                DispatcherQueue.TryEnqueue(() => dataSection.StartBringIntoView());
            Footer(w.Get("export.download_about"));
            if (data?.Status == DataExportStatus.Preparing) Footer(w.Get("export.download_leave"));
        }
        else if (mode == AccountMode.Kiff)
        {
            Section(null, ExportRows(w));
            Footer(w.Get("export.own_chats_each_taf_coach"));
        }
        // How it works, one section: the sign-in's line for this PC, then the first pages again, each opening where it's tapped
        // (the iPad's HowTafsWorksView). Chrome's and the code's lines sit beside their own rows above.
        Section(w.Get("onboarding.how_it_works"),
        [
            Words(AccountScreen.HowItWorks(w), "TafsSoftText", 15),
            .. FirstPages.At(FirstPages.When.SignedIn).Select(page => (page.Id, Title: w.Get(page.Words(FirstPages.Signer.Phone).Title))).Select(page =>
                (UIElement)Opens(Row(page.Title, "", chevron: true), page.Title, () => _ = FirstPagesView.AgainAsync(XamlRoot, ActualTheme, page.Id))),
        ]);
        // The four legal pages, KIFF's and tafs's, each titled as its page is; one kiff.dev lacks in this language says so.
        Section(w.Get("settings.legal"), Onboarding.LegalRows(w).Select(row => Action(
            AccountScreen.LegalTitle(w, row.Title), "TafsAccentText", () => _ = Windows.System.Launcher.LaunchUriAsync(row.Link))).ToList());
        Section(w.Get("settings.about"),
        [
            Row(w.Get("settings.version"), AccountScreen.VersionLabel(typeof(App).Assembly.GetName().Version)),
            Words(w.Get("home.tagline"), "TafsDimText", 17),
        ]);
        Section(w.Get("settings.account_actions"), AccountScreen.Actions(w, mode).Select(a => Action(a.Words,
            a.Destructive ? "TafsNoText" : "TafsAccentText", () => Do(a.Action))).ToList());
    }

    async void Do(AccountAction action)
    {
        switch (action)
        {
            case AccountAction.SignIn: SignInChosen?.Invoke(); break;
            case AccountAction.ClearSample: ClearSampleChosen?.Invoke(); break;
            case AccountAction.SignOut:
                var (title, body, stay, go) = AccountScreen.SignOutQuestion(App.Words, App.Boxes.Waits);
                var ask = new ContentDialog
                {
                    XamlRoot = XamlRoot, Title = title, Content = new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap },
                    PrimaryButtonText = go, CloseButtonText = stay, DefaultButton = ContentDialogButton.Close,
                };
                if (await ask.ShowAsync() != ContentDialogResult.Primary) return;
                try
                {
                    // KIFF didn't end the session (it refused, failed or wasn't reached): this PC stays signed in, and says why.
                    if (await App.Sessions.SignOutAsync(Tafs.Core.Kiff.SessionEnd.SignedOut) is { } kiff)
                    {
                        await new ContentDialog
                        {
                            XamlRoot = XamlRoot, CloseButtonText = App.Words.Get("common.ok"),
                            Content = Tafs.Core.Kiff.KeptSessions.NotSignedOut(App.Words, kiff),
                        }.ShowAsync();
                        return;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Windows refused to forget the session: say so, with its code only, and stay here to try again.
                    await new ContentDialog
                    {
                        XamlRoot = XamlRoot, CloseButtonText = App.Words.Get("common.ok"),
                        Content = App.Words.Get("common.didnt_go_through", ("what", App.Words.Get("settings.sign_out")), ("why", SessionStore.Why(ex))),
                    }.ShowAsync();
                    return;
                }
                SignedOut?.Invoke();
                break;
        }
    }

    /// <summary>A section: its label as written, then its rows in one panel with a line between them.</summary>
    void Section(string? title, IReadOnlyList<UIElement> rows)
    {
        if (title is not null) Sections.Children.Add(new TextBlock { Text = title, Style = Look("TafsListHead") });
        var list = new StackPanel();
        for (var i = 0; i < rows.Count; i++)
        {
            var row = new Border { Style = Look("TafsHourLine"), Child = rows[i], BorderThickness = new Thickness(0, i > 0 ? 1 : 0, 0, 0) };
            list.Children.Add(row);
        }
        // A section with no head sits as far below the one before as the iPad's inset-grouped list puts it (about 35).
        Sections.Children.Add(new Border { Style = Look("TafsListPanel"), Child = list, Margin = new Thickness(0, title is null ? 26 : 0, 0, 0) });
    }

    /// <summary>
    /// Export my chats (the iPad's <c>ExportChatsSection</c>): the row, with a spinner and "Preparing your chats…" while
    /// it's made, "Try again" after a failure; then why in red, or the files it made, to share again.
    /// </summary>
    List<UIElement> ExportRows(WordBook w)
    {
        var rows = new List<UIElement>();
        if (exporting)
        {
            var preparing = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, MinHeight = 52 };
            preparing.Children.Add(new ProgressRing { IsActive = true, Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center });
            preparing.Children.Add(new TextBlock { Text = w.Get("export.preparing"), FontSize = 17, VerticalAlignment = VerticalAlignment.Center, Style = Look("TafsDimText") });
            rows.Add(preparing);
            return rows;
        }
        rows.Add(Action(w.Get(exportWhy is null ? "export.row" : "common.try_again"), "TafsAccentText", Export));
        if (exportWhy is not null)
            rows.Add(new TextBlock { Text = exportWhy, FontSize = 13, TextWrapping = TextWrapping.Wrap, Style = Look("TafsNoText"), Margin = new Thickness(0, 12, 0, 12) });
        else if (exported is { } files)
        {
            var again = Action(ChatsExport.Ready(w, files), "TafsDimText", () => ShareFiles.Show(files, w.Get("export.row")));
            ((TextBlock)again.Content).FontSize = 13;
            ((TextBlock)again.Content).TextWrapping = TextWrapping.Wrap;
            rows.Add(again);
        }
        return rows;
    }

    /// <summary>As the iPad's <c>export</c>: one at a time; the share sheet opens with the files once they're made.</summary>
    async void Export()
    {
        if (exporting) return;
        var w = App.Words;
        exporting = true;
        exportWhy = null;
        Show();
        var read = opening.Read ?? (_ => Task.FromResult(CloudRead.Unreached(w)));
        var (files, why) = await ChatsExport.RunAsync(w, read, ChatsExport.Folder);
        exporting = false;
        exported = files ?? exported;
        exportWhy = why;
        Show();
        if (files is not null) ShareFiles.Show(files, w.Get("export.row"));
    }

    /// <summary>A section's footer, as the iPad's: 13, dim, under the panel.</summary>
    void Footer(string text) => Sections.Children.Add(new TextBlock
    {
        Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap, Style = Look("TafsDimText"), Margin = new Thickness(16, -4, 16, 0),
    });

    /// <summary>A label and its value on the right, 17, as the iPad's LabeledContent; a chevron for a row that opens.</summary>
    static Grid Row(string label, string value, bool chevron = false)
    {
        var g = new Grid { MinHeight = 52, ColumnSpacing = 12 };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(new TextBlock { Text = label, FontSize = 17, VerticalAlignment = VerticalAlignment.Center, Style = Look("TafsInkText") });
        // The chevron is a FontIcon, so it points left in a right-to-left language; a TextBlock in the icon font never turns.
        FrameworkElement right = chevron
            ? new FontIcon { Glyph = "\uE76C", MirroredWhenRightToLeft = true, FontSize = 13,
                Foreground = ChatViews.ThemeBrush(rowTheme, "TafsDim") }
            : new TextBlock { Text = value, FontSize = 17, Style = Look("TafsDimText") };
        right.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(right, 1);
        g.Children.Add(right);
        return g;
    }

    /// <summary>
    /// A row's hover in a grouped list: a rounded rectangle reaching 12 into the list's margin on each side, its words where
    /// they were, never a square tint in the list's rounded panel.
    /// </summary>
    static readonly CornerRadius RowCorners = new(12);
    static readonly Thickness RowReach = new(-12, 0, -12, 0);
    static readonly Thickness RowInset = new(12, 0, 12, 0);

    /// <summary>A row that opens a screen, as the iPad's NavigationLink: the whole row, with its chevron.</summary>
    static Button Opens(Grid row, string name, Action open)
    {
        var b = new Button { Content = row, Style = Look("TafsBox"), CornerRadius = RowCorners, Margin = RowReach, Padding = RowInset, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(b, name);
        b.Click += (_, _) => open();
        return b;
    }

    static TextBlock Words(string text, string style, double size) => new()
    {
        Text = App.Drawn(text), TextReadingOrder = App.ReadingOrder(text), FontSize = size, TextWrapping = TextWrapping.Wrap, Style = Look(style), Margin = new Thickness(0, 14, 0, 14),
    };

    /// <summary>A row that opens a choice: its label, the value, and a chevron.</summary>
    static Button Choose(string label, string value, Action act)
    {
        var line = Row(label, value);
        // A FontIcon, so it points left in a right-to-left language as every row's chevron does.
        var chevron = new FontIcon { Glyph = "\uE76C", MirroredWhenRightToLeft = true, FontSize = 13,
            Foreground = ChatViews.ThemeBrush(rowTheme, "TafsDim"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(chevron, 2);
        line.Children.Add(chevron);
        var b = new Button
        {
            Content = line, Style = Look("TafsBox"), CornerRadius = RowCorners, Margin = RowReach, Padding = RowInset, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetName(b, $"{label}: {value}");
        b.Click += (_, _) => act();
        return b;
    }

    /// <summary>
    /// The time zone, as the iPad's <c>TimeZonePicker</c>: "Use this Windows PC: …", then tafs cloud's list, searched there as
    /// the person types ("Find a time zone"), the account's marked. One chosen is set as this PC's is: Windows Hello, then the
    /// device key signs KIFF's change, then tafs cloud moves the tafs' schedules.
    /// </summary>
    async Task PickZoneAsync(Func<string, Task<(string? Zone, string? Why)>> set, Func<string, Task<CloudRead>> read, string current)
    {
        var w = App.Words;
        string? chosen = null;
        var search = new TextBox { PlaceholderText = w.Get("settings.find_time_zone") };
        AutomationProperties.SetName(search, w.Get("settings.find_time_zone"));
        var list = new StackPanel { Spacing = 0 };
        var problem = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, Style = Look("TafsNoText"), Visibility = Visibility.Collapsed };
        var body = new StackPanel { Spacing = 10, MinWidth = 380 };
        ContentDialog? dialog = null;
        Button Zone(string id, string title)
        {
            var row = new Grid { MinHeight = 40, ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = title, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Style = Look("TafsInkText") });
            if (id == current)
            {
                var mark = new TextBlock { Text = "\uE73E", FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Segoe Fluent Icons"), VerticalAlignment = VerticalAlignment.Center,
                    Style = Look("TafsAccentText") };
                Grid.SetColumn(mark, 1);
                row.Children.Add(mark);
            }
            var b = new Button { Content = row, Style = Look("TafsBox"), CornerRadius = RowCorners, Margin = RowReach, Padding = RowInset, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(b, title);
            if (id == current) AutomationProperties.SetItemStatus(b, "selected");
            b.Click += (_, _) => { chosen = id; dialog?.Hide(); };
            return b;
        }
        if (AccountTimeZone.ThisPc(TimeZoneInfo.Local) is { } here)
            body.Children.Add(Action(w.Get("settings.use_device_zone", ("device", w.Get("device.windows")), ("identifier", here)), "TafsAmberWords",
                () => { chosen = here; dialog?.Hide(); }));
        body.Children.Add(search);
        body.Children.Add(problem);
        body.Children.Add(new ScrollViewer { Content = list, MaxHeight = 360 });
        var asked = 0;
        async Task LoadAsync(string q)
        {
            var mine = ++asked;
            var answer = await read(AccountTimeZone.ListPath(q));
            if (mine != asked) return;
            list.Children.Clear();
            if (answer.Answer is { } json && AccountTimeZone.Zones(json) is { } zones)
            {
                problem.Visibility = Visibility.Collapsed;
                foreach (var (id, title) in zones) list.Children.Add(Zone(id, title));
            }
            else
            {
                // The list wasn't read: said so, not that the zone didn't change, which nobody asked yet.
                problem.Text = w.Get("common.could_not_read_why", ("what", w.Get("settings.time_zone_title")), ("why", answer.Why ?? w.Get("error.ours")));
                problem.Visibility = Visibility.Visible;
            }
        }
        CancellationTokenSource? typing = null;
        search.TextChanged += async (_, _) =>
        {
            typing?.Cancel();
            typing = new CancellationTokenSource();
            var token = typing.Token;
            // A moment after the last key, as the iPad's 0.25 s.
            try { await Task.Delay(250, token); } catch (TaskCanceledException) { return; }
            await LoadAsync(search.Text);
        };
        dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = w.Get("settings.time_zone_title"), Content = body, CloseButtonText = w.Get("common.cancel"),
            RequestedTheme = ActualTheme,
        };
        _ = LoadAsync("");
        await dialog.ShowAsync();
        if (chosen is { } zone && zone != current) await UseZoneAsync(set, zone);
    }

    /// <summary>A row that acts: its words in the accent, amber or red, across the row.</summary>
    static Button Action(string words, string style, Action act)
    {
        var b = new Button
        {
            Content = new TextBlock { Text = words, FontSize = 17, Style = Look(style) },
            Style = Look("TafsBox"), CornerRadius = RowCorners, Margin = RowReach, Padding = RowInset, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
            MinHeight = 52,
        };
        AutomationProperties.SetName(b, words);
        b.Click += (_, _) => act();
        return b;
    }

    /// <summary>Light, Dark, System: the iPad's segmented control.</summary>
    UIElement ThemePicker(WordBook w)
    {
        var grid = new Grid { ColumnSpacing = 2 };
        (string Key, ElementTheme Theme)[] themes = [("settings.theme.light", ElementTheme.Light), ("settings.theme.dark", ElementTheme.Dark), ("settings.theme.system", ElementTheme.Default)];
        foreach (var (key, theme) in themes)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var b = new Button { Content = w.Get(key), Style = Look(theme == opening.Theme ? "TafsSegmentChosen" : "TafsSegment") };
            b.Click += (_, _) => { opening = opening with { Theme = theme }; ThemeChosen?.Invoke(theme); Show(); };
            Grid.SetColumn(b, grid.Children.Count);
            grid.Children.Add(b);
        }
        return new Border { Style = Look("TafsSegmentTrack"), Margin = new Thickness(0, 12, 0, 12), Child = grid };
    }

    /// <summary>
    /// The language picker, as Android's: "Language", with "This Windows PC's language" first, then each language tafs ships,
    /// named in itself (`AppLanguage.Picker`), the current choice marked. Choosing one applies it at
    /// once (tafs starts again in it, still signed in); the one in use changes nothing. The arrows only move through the list:
    /// a language is chosen by a click, Enter or Narrator's own press, and never by the keyboard passing over it.
    /// </summary>
    async Task ChooseLanguageAsync()
    {
        var w = App.Words;
        var kept = App.KeptLanguage();
        List<LanguageRow> rows = [new(null, w.Get("settings.language_device", ("device", w.Get("device.windows")))),
            .. AppLanguage.Picker(App.Shipped).Select(l => new LanguageRow(l.Code, l.Name))];
        var list = new ListView { ItemsSource = rows, SelectedIndex = rows.FindIndex(l => l.Code == kept), IsItemClickEnabled = true,
            SingleSelectionFollowsFocus = false, MaxHeight = 440 };
        AutomationProperties.SetName(list, w.Get("settings.language_title"));
        // Read in its own language by Narrator.
        list.ContainerContentChanging += (_, e) => e.ItemContainer.Language = (e.Item as LanguageRow)?.Code ?? w.Language;
        list.Loaded += (_, _) => list.ScrollIntoView(list.SelectedItem);
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = w.Get("settings.language_title"), Content = list,
            CloseButtonText = w.Get("common.cancel"), DefaultButton = ContentDialogButton.Close,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(dialog, "settings.language_picker");
        LanguageRow? chosen = null;
        list.ItemClick += (_, e) =>
        {
            chosen = e.ClickedItem as LanguageRow;
            dialog.Hide();
        };
        await dialog.ShowAsync();
        if (chosen is null || chosen.Code == kept) return;
        // Another language starts tafs again, and what waits is kept in the running app alone.
        if (MayStartAgain is { } mayStartAgain && !await mayStartAgain()) return;
        if (App.ChooseLanguage(chosen.Code) is { } why) await new ContentDialog { XamlRoot = XamlRoot, Content = why, CloseButtonText = w.Get("common.ok") }.ShowAsync();
    }

    /// <summary>A line of the language picker: its code, none for Windows' own language, and its name in itself.</summary>
    sealed record LanguageRow(string? Code, string Name)
    {
        public override string ToString() => Name;
    }

    /// <summary>The consent's screen, from its row: Allow sends this version.</summary>
    async Task AskConsentAsync(AiConsent ai)
    {
        if (!await ConsentDialog.AskAsync(XamlRoot, ai)) return;
        await ChangeAsync("POST", AiConsent.Path, ai.AllowBody(), j => consent = AiConsent.Read(j) ?? consent);
    }

    /// <summary>
    /// Delete account, as the iPad's <c>DeleteAccountView</c>: its warning and what goes, confirmed with Windows Hello. Deleted,
    /// this PC forgets the session as a sign-out does and opens sign-in; not, why shows, and trying again goes on from where it
    /// stopped.
    /// </summary>
    async Task DeleteAccountAsync(Func<Task<(Deleted Done, string? Why)>> delete)
    {
        var w = App.Words;
        var lines = new StackPanel { Spacing = 8 };
        lines.Children.Add(new TextBlock { Text = w.Get("settings.delete_account.warning"), TextWrapping = TextWrapping.Wrap, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        // Download my data first, as the mockup's Delete account: its line here, and its row in Account above this one.
        // With no download offered, Export my chats' own line, as the phones'.
        lines.Children.Add(new TextBlock
        {
            Text = w.Get(dataOff ? "settings.delete_account.export_first" : "settings.delete_account.download_first"),
            TextWrapping = TextWrapping.Wrap, Style = Look("TafsSoftText"),
        });
        lines.Children.Add(new TextBlock { Text = w.Get("settings.delete_account.what_goes"), Style = Look("TafsEyebrow") });
        foreach (var key in new[] { "settings.delete_account.goes_tafs", "settings.delete_account.goes_cards", "settings.delete_account.goes_sign_ins", "settings.delete_account.goes_records" })
            lines.Children.Add(new TextBlock { Text = "• " + w.Get(key), TextWrapping = TextWrapping.Wrap });
        lines.Children.Add(new TextBlock { Text = w.Get("settings.delete_account.confirm_with", ("biometry", Tafs.Core.Coach.CoachScreen.Biometry)), TextWrapping = TextWrapping.Wrap, Style = Look("TafsSoftText") });
        var ask = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = w.Get("settings.delete_account.title"), Content = lines,
            PrimaryButtonText = w.Get("settings.delete_account.title"), CloseButtonText = w.Get("common.cancel"), DefaultButton = ContentDialogButton.Close,
        };
        AutomationProperties.SetAutomationId(ask, "settings.delete_account");
        if (await ask.ShowAsync() != ContentDialogResult.Primary) return;
        var (done, why) = await delete();
        if (done == Deleted.Yes)
        {
            // KIFF deleted the account and its sessions: forget this one here, as a sign-out does, whatever the logout answers.
            try { await App.Sessions.SignOutAsync(Tafs.Core.Kiff.SessionEnd.AccountDeleted); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            SignedOut?.Invoke();
            return;
        }
        if (done == Deleted.No && why is not null)
            await new ContentDialog { XamlRoot = XamlRoot, Content = why, CloseButtonText = w.Get("common.ok") }.ShowAsync();
    }
}
