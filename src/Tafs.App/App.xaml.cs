using System.Globalization;
using Microsoft.UI.Xaml;
using Tafs.Core.Words;

namespace Tafs.App;

/// <summary>
/// tafs for Windows. It draws what tafs cloud sends; this first shell has no network yet.
/// Options: --lang &lt;code&gt; to speak a shipped language, --theme light|dark, --page pair|pair-why|guide-1 to guide-4|sign-in|needs-you|record|calendar|calendar-week|calendar-month|usage|usage-admin|connect-apps|account|account-data-none|account-data-preparing|account-data-ready|account-data-failed|coach|coach-wide|coach-talks-first|taf|taf-starts|taf-results|taf-versions|taf-usage|taf-setup|taf-card|taf-chat|taf-talk|taf-talk-consent|taf-talk-call to open a screen,
/// --view-only to show the session as view-only, --sample for the iPad's sample held calls and Record, --home &lt;contract.json&gt; for Home's list from a file in place of tafs cloud, --new-version &lt;v1.0.2&gt; for the sidebar's "a new version is out" line without reading GitHub, and --screenshot &lt;file.png&gt; to save the window and quit.
/// </summary>
public partial class App : Application
{
    MainWindow? window;

    public App() => InitializeComponent();

    /// <summary>The words in the person's language, read from the pinned files beside the app.</summary>
    public static WordBook Words { get; private set; } = null!;

    /// <summary>The longest message tafs cloud takes, from Home's last answer, for a taf's chat and Coach's; none until it's read.</summary>
    public static int? MessageLimit { get; set; }

    /// <summary>What's written and picked in every conversation, Coach's and each taf's, and not sent; emptied at sign-out.</summary>
    internal static Tafs.Core.Coach.ChatBoxes Boxes { get; } = new();

    /// <summary>The window Windows Hello opens over.</summary>
    public static IntPtr WindowHandle { get; private set; }

    /// <summary>This PC's kept session; none on made-up data.</summary>
    internal static SessionStore Sessions { get; } = new(Tafs.Core.Kiff.KeptSessions.MadeUp(Environment.GetCommandLineArgs()));

    /// <summary>The languages the app ships (languages.json).</summary>
    internal static IReadOnlyCollection<string> Shipped { get; private set; } = [];

    /// <summary>Where Account's language choice is kept for this Windows user: beside the session, a bare code ("fr").</summary>
    static string LanguageFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "tafs", "language");

    /// <summary>The kept choice; none (Windows' languages) when there's none or it can't be read.</summary>
    internal static string? KeptLanguage()
    {
        try { return File.Exists(LanguageFile) ? AppLanguage.Kept(File.ReadAllText(LanguageFile), Shipped) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Account's picker, as Android's <c>AppLocale</c>: the choice is kept (none for this PC's own language) and tafs starts
    /// again at once in it, its session kept, since every screen's words are drawn as it opens. The one in use changes
    /// nothing. Not kept (a folder Windows won't write), it says why and nothing changes.
    /// </summary>
    internal static string? ChooseLanguage(string? language)
    {
        if (AppLanguage.Kept(language, Shipped) == KeptLanguage()) return null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LanguageFile)!);
            if (language is null) File.Delete(LanguageFile);
            else File.WriteAllText(LanguageFile, language);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Words.Get("error.ours"); }
        // The Windows App SDK starts the app again with the same arguments; if Windows won't, a new process does.
        var failed = Microsoft.Windows.AppLifecycle.AppInstance.Restart("");
        if (failed != Windows.ApplicationModel.Core.AppRestartFailureReason.RestartPending && Environment.ProcessPath is { } exe)
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false });
            Current.Exit();
        }
        return null;
    }

    /// <summary>The direction the app's language reads in: right to left for Arabic and Hebrew, as the iPad mirrors.</summary>
    internal static FlowDirection Direction { get; private set; } = FlowDirection.LeftToRight;

    /// <summary>
    /// How a line of the app's is laid out: in <see cref="Direction"/> when it takes the layout's direction
    /// (<see cref="Locale.TakesLayoutDirection"/>, a right-to-left layout and a bidi R or AL character in the line),
    /// otherwise in its own (<c>DetectFromContent</c>). So under Arabic a taf's English name, "Who's in?", keeps its "?" at its
    /// end, as on Linux and in tafs cloud's Apple alerts, and an Arabic line that starts with "taf" still reads right to
    /// left.
    /// </summary>
    internal static TextReadingOrder ReadingOrder(string? text) =>
        Locale.TakesLayoutDirection(text ?? "", Direction == FlowDirection.RightToLeft) ? TextReadingOrder.UseFlowDirection : TextReadingOrder.DetectFromContent;

    /// <summary>
    /// A line's text as the app draws it, beside <see cref="ReadingOrder"/>: a line that reads in its own direction loses each
    /// paragraph's leading U+200F or U+061C, which <c>DetectFromContent</c> would otherwise take as its first strong character
    /// (<see cref="Locale.Drawn"/>).
    /// </summary>
    internal static string Drawn(string? text) => Locale.Drawn(text ?? "", Direction == FlowDirection.RightToLeft);

    /// <summary>The layout <paramref name="language"/> gives the app: right to left when it's written right to left.</summary>
    internal static void LayOutFor(string language) =>
        Direction = Locale.RightToLeft(language) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    /// <summary>
    /// Right to left for Arabic and Hebrew. The window's root takes <see cref="Direction"/> (MainWindow); dialogs, flyouts and
    /// tooltips open in a popup layer that doesn't inherit it, so each takes it from an implicit style based on WinUI's own.
    /// </summary>
    static void FollowDirection(string language)
    {
        LayOutFor(language);
        if (Direction == FlowDirection.LeftToRight) return;
        foreach (var (type, key) in new[]
        {
            (typeof(Microsoft.UI.Xaml.Controls.ContentDialog), "DefaultContentDialogStyle"),
            (typeof(Microsoft.UI.Xaml.Controls.FlyoutPresenter), "DefaultFlyoutPresenterStyle"),
            (typeof(Microsoft.UI.Xaml.Controls.MenuFlyoutPresenter), "DefaultMenuFlyoutPresenterStyle"),
            (typeof(Microsoft.UI.Xaml.Controls.ToolTip), "DefaultToolTipStyle"),
        })
        {
            // Never an implicit style without WinUI's as its base: it would drop the control's template.
            if (!Current.Resources.TryGetValue(key, out var basis) || basis is not Style based) continue;
            var style = new Style(type) { BasedOn = based };
            style.Setters.Add(new Setter(FrameworkElement.FlowDirectionProperty, FlowDirection.RightToLeft));
            Current.Resources[type] = style;
        }
    }

    /// <summary>
    /// Spaced capitals (<c>TafsEyebrow</c>) are a Latin look: in Hangul, kana, Han, Arabic, Devanagari, Bengali, Thai, Lao and
    /// Khmer the monospaced face and the spacing are dropped (<see cref="Tafs.Core.Words.Locale.PlainEyebrow"/>), as the
    /// iPad's <c>Eyebrow.ideographic</c>, since spacing pulls joined letters, a headstroke and stacked marks apart.
    /// </summary>
    static void FollowScript(string language)
    {
        // Monospaced text in a language whose letters join is drawn in the plain face (Monospace.Face).
        if (Tafs.Core.Words.Locale.JoinedScript(language)) Current.Resources["TafsMono"] = Microsoft.UI.Xaml.Media.FontFamily.XamlAutoFontFamily;
        if (!Tafs.Core.Words.Locale.PlainEyebrow(language)) return;
        if (!Current.Resources.TryGetValue("TafsEyebrow", out var found) || found is not Style eyebrow) return;
        // The style itself, changed before anything draws with it (a style is sealed once used): Theme.xaml's own templates
        // reach it inside their dictionary, where a replacement at the app's level wouldn't. Its size and theme-following
        // colour stay; only the face and the spacing change.
        if (eyebrow.IsSealed) return;
        foreach (var setter in eyebrow.Setters.OfType<Setter>().ToList())
            if (setter.Property == Microsoft.UI.Xaml.Controls.TextBlock.FontFamilyProperty
                || setter.Property == Microsoft.UI.Xaml.Controls.TextBlock.CharacterSpacingProperty)
                eyebrow.Setters.Remove(setter);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Windows' voices, asked in the background, so a result card's ▶ doesn't wait on them.
        ReadAloud.Warm();
        var options = Environment.GetCommandLineArgs();
        string? Option(string name)
        {
            var i = Array.IndexOf(options, name);
            return i >= 0 && i + 1 < options.Length ? options[i + 1] : null;
        }

        // CI's align check (the app job in ci.yml): the shared align cases drawn in their own window, and nothing else started.
        if (Option("--align-check") is { } alignCases) { AlignCheck.Open(alignCases, Option("--out") ?? "align-check.log", Option("--shots")); return; }

        var strings = Path.Combine(AppContext.BaseDirectory, "Strings");
        var shipped = WordBook.Shipped(strings);
        // The person's own choice from Account's picker wins over Windows' languages; --lang, for screenshots, over both.
        Shipped = shipped;
        Words = WordBook.Load(strings, AppLanguage.Resolve(Option("--lang"), KeptLanguage(),
            Windows.System.UserProfile.GlobalizationPreferences.Languages.Append(CultureInfo.CurrentUICulture.Name), shipped));
        // tafs cloud's served words, as kept from the last ask, laid over the built-in lines before anything shows. A
        // screenshot draws the build's own.
        if (Option("--screenshot") is null) Words = ServedWordsCache.AtOpen(Words, ServedWordsAsk.Folder, strings);
        FollowDirection(Words.Language);
        FollowScript(Words.Language);

        // Notifications for held calls, registered before the window: a click on one can be what started tafs.
        var screenshot = Option("--screenshot");
        var startedAt = screenshot is null ? Toasts.Start() : null;
        // A screenshot draws the mascot at one moment of its state, the same on every run: the float's top unless
        // TAFS_MASCOT_AT_MS says another.
        if (screenshot is not null)
            MascotView.FrozenAtMs = double.TryParse(Environment.GetEnvironmentVariable("TAFS_MASCOT_AT_MS"),
                NumberStyles.Float, CultureInfo.InvariantCulture, out var at) ? at : Tafs.Core.Voice.MascotMotion.Timing.FloatPeriodMs / 2;

        window = new MainWindow(screenshot, Option("--theme"), Option("--page"), options.Contains("--view-only"),
            options.Contains("--sample"), Option("--home"), Option("--new-version"), Option("--size"));
        WindowHandle = WinRT.Interop.WindowNative.GetWindowHandle(window);
        window.Activate();
        if (startedAt is not null) window.OpenHold(startedAt);
        if (screenshot is null) ListenForReturns();
        if (screenshot is null) Tafs.Core.SignIn.RetiredTick.Remove(SessionStore.Folder);
    }

    /// <summary>
    /// planque's return from a vendor's sign-in (<c>tafs://planque/signed-in?…</c>), for whatever waits on it. Raised on the
    /// window's thread; what isn't a sign-in's return is ignored.
    /// </summary>
    public static event Action<Tafs.Core.Kiff.PlanqueSignedIn>? SignedInReturned;

    /// <summary>
    /// WhatsApp's sign-up page's return (<c>tafs://doors/whatsapp?…</c>), for the sign-up waiting on it, which takes it only
    /// with its own state. Raised on the window's thread.
    /// </summary>
    public static event Action<Tafs.Core.Taf.WhatsAppSignedUp>? WhatsAppReturned;

    /// <summary>
    /// Back from kiff.dev's upgrade page by its Open tafs (<c>tafs://upgrade/done</c>, exactly): what was bought is read again
    /// from KIFF, never from the link. Raised on the window's thread.
    /// </summary>
    public static event Action? UpgradeReturned;

    /// <summary>
    /// The window as the one tafs: Windows hands it the <c>tafs:</c> scheme (registered for this user, as Windows App SDK
    /// does for an app that isn't packaged), and every later start's activation, brought to the front. A start that was
    /// itself a return passes it on.
    /// </summary>
    void ListenForReturns()
    {
        var me = Microsoft.Windows.AppLifecycle.AppInstance.GetCurrent();
        LinkCleanup.Run(all: false);
        try
        {
            Microsoft.Windows.AppLifecycle.ActivationRegistrationManager.RegisterForProtocolActivation(
                Tafs.Core.Kiff.PlanqueSignIn.Scheme, "", "tafs", Environment.ProcessPath ?? "");
        }
        // A packaged build declares its scheme in its manifest instead; registering again is refused there.
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException or UnauthorizedAccessException) { }
        try
        {
            // KIFF's way back after its sign-in page (K5): dev.kiff.tafs:/oauth?…, to the attempt the welcome waits on.
            // Another app could register the same scheme; PKCE makes its code useless to it.
            Microsoft.Windows.AppLifecycle.ActivationRegistrationManager.RegisterForProtocolActivation(
                Tafs.Core.SignIn.AppSignIn.Scheme, "", "tafs", Environment.ProcessPath ?? "");
        }
        // A packaged build declares its scheme in its manifest instead; registering again is refused there.
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException or UnauthorizedAccessException) { }
        me.Activated += (_, activation) => window?.DispatcherQueue.TryEnqueue(() =>
        {
            // In front of the browser, restored if minimised, for what tafs acts on: the waiting sign-in's way back, a door's
            // link, a notification. A link it would drop (a stale sign-in, a page launching dev.kiff.tafs: by itself) raises nothing.
            if (Raises(activation))
            {
                window.Activate();
                Foreground.Bring(WindowHandle);
            }
            Returned(activation);
        });
        Returned(me.GetActivatedEventArgs());
    }

    /// <summary>
    /// Whether an activation brings tafs to the front: any that isn't a link (a notification, a start), and a link only when
    /// tafs will act on it (<see cref="Returned"/>'s own checks, read without acting).
    /// </summary>
    static bool Raises(Microsoft.Windows.AppLifecycle.AppActivationArguments activation)
    {
        if (activation.Kind != Microsoft.Windows.AppLifecycle.ExtendedActivationKind.Protocol) return true;
        if (activation.Data is not Windows.ApplicationModel.Activation.IProtocolActivatedEventArgs protocol) return false;
        if (protocol.Uri.Scheme == Tafs.Core.SignIn.AppSignIn.Scheme) return AppSignInFlow.Takes(protocol.Uri.OriginalString);
        return Tafs.Core.Kiff.PlanqueSignIn.Read(protocol.Uri) is not null || Tafs.Core.Kiff.PlanqueSignIn.IsBack(protocol.Uri) || Tafs.Core.Taf.WhatsAppDoor.Read(protocol.Uri) is not null
            || Tafs.Core.Usage.UpgradeLink.IsBack(protocol.Uri);
    }

    static void Returned(Microsoft.Windows.AppLifecycle.AppActivationArguments activation)
    {
        if (activation.Kind != Microsoft.Windows.AppLifecycle.ExtendedActivationKind.Protocol
            || activation.Data is not Windows.ApplicationModel.Activation.IProtocolActivatedEventArgs protocol) return;
        if (protocol.Uri.Scheme == Tafs.Core.SignIn.AppSignIn.Scheme)
        {
            // Only the waiting attempt's link is taken; any other is dropped.
            AppSignInFlow.Link(protocol.Uri.OriginalString);
            return;
        }
        if (Tafs.Core.Kiff.PlanqueSignIn.Read(protocol.Uri) is { } signedIn)
            SignedInReturned?.Invoke(signedIn);
        else if (Tafs.Core.Taf.WhatsAppDoor.Read(protocol.Uri) is { } signedUp)
            WhatsAppReturned?.Invoke(signedUp);
        else if (Tafs.Core.Usage.UpgradeLink.IsBack(protocol.Uri))
            UpgradeReturned?.Invoke();
    }
}
