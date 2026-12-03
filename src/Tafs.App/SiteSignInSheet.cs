using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;
using Tafs.Core.Kiff;

namespace Tafs.App;

/// <summary>
/// planque's live sign-in view, over the whole window, as the iPad's <c>SiteSignInSheet</c>: planque's words, then its page,
/// where the person signs in to the site themselves. Close is the only way out: the view is closed and read again from tafs
/// cloud, never told anything.
/// <list type="bullet">
/// <item>The page is opened only on planque's own https origin, under its views, and stays there: anything else, a pop-up, a
/// download, a permission, another app's link, or a browser sign-in box is refused.</item>
/// <item>Nothing is kept: the web view runs in private, in a folder of its own made for this view, deleted once its browser
/// has exited after Close (any left behind, as when the app quit first, are deleted with the next view).
/// No script is added and nothing of the app is offered to the page.</item>
/// </list>
/// </summary>
public sealed partial class SiteSignInSheet : UserControl
{
    /// <summary>Where each view's folder goes; any left by a view that couldn't delete its own are deleted with the next one.</summary>
    static string Folders => Path.Combine(Path.GetTempPath(), "tafs-sign-in");

    readonly SiteSignInView view;
    readonly WebView2? web;
    readonly string folder = Path.Combine(Folders, Guid.NewGuid().ToString("N"));
    CoreWebView2Environment? environment;
    bool shut;

    /// <summary>Close was chosen: the window takes the sheet away and reads again.</summary>
    public event Action? Closed;

    public SiteSignInSheet(SiteSignInView view, string close, Func<string, Brush> themed)
    {
        this.view = view;
        var page = new Grid { Background = themed("TafsBackground") };
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var bar = new Grid { Padding = new Thickness(16, 10, 16, 10) };
        var closeButton = new Button { Content = close, HorizontalAlignment = HorizontalAlignment.Right };
        if (Application.Current.Resources.TryGetValue("TafsOutlineButton", out var outline) && outline is Style style) closeButton.Style = style;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(closeButton, "site-sign-in.close");
        closeButton.Click += (_, _) => Closed?.Invoke();
        bar.Children.Add(closeButton);
        page.Children.Add(bar);

        if (view.Words is { } words)
        {
            var said = new Border
            {
                BorderBrush = themed("TafsLine"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(16, 0, 16, 10),
                Child = new TextBlock { Text = words, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = themed("TafsSoft") },
            };
            Grid.SetRow(said, 1);
            page.Children.Add(said);
        }

        // Only a view planque's own: anything else leaves the sheet empty, with Close.
        if (SiteSignIn.Opens(view.View))
        {
            web = new WebView2();
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(web, "site-sign-in.view");
            Grid.SetRow(web, 2);
            page.Children.Add(web);
        }
        Content = page;
    }

    /// <summary>Whether this PC has the WebView2 Runtime the view needs.</summary>
    public static bool CanShow()
    {
        try { return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()); }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or FileNotFoundException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Opens planque's page in private, in this view's own folder. False when the web view couldn't start.</summary>
    public async Task<bool> OpenAsync()
    {
        if (web is null) return true;
        try
        {
            ForgetOldFolders();
            Directory.CreateDirectory(folder);
            environment = await CoreWebView2Environment.CreateWithOptionsAsync(null, folder, new CoreWebView2EnvironmentOptions());
            // The browser holds its folder until its process has exited: deleted then, not as it's closed.
            environment.BrowserProcessExited += OnBrowserExited;
            if (shut) { Delete(folder); return false; }
            var options = environment.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled = true;
            await web.EnsureCoreWebView2Async(environment, options);
            // Closed while it started: it goes now, as Close would have done.
            if (shut) { web.Close(); return false; }
            var core = web.CoreWebView2;
            var settings = core.Settings;
            settings.IsWebMessageEnabled = false;
            settings.AreHostObjectsAllowed = false;
            settings.AreDevToolsEnabled = false;
            settings.AreDefaultContextMenusEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsPasswordAutosaveEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            settings.IsZoomControlEnabled = false;
            settings.AreBrowserAcceleratorKeysEnabled = false;
            core.NavigationStarting += OnNavigation;
            core.FrameNavigationStarting += OnNavigation;
            core.NewWindowRequested += OnNewWindow;
            core.DownloadStarting += OnDownload;
            core.PermissionRequested += OnPermission;
            core.LaunchingExternalUriScheme += OnExternal;
            core.BasicAuthenticationRequested += OnBasicAuthentication;
            core.Navigate(view.View.AbsoluteUri);
            return true;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException
            or InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

    void OnBrowserExited(CoreWebView2Environment sender, CoreWebView2BrowserProcessExitedEventArgs e)
    {
        sender.BrowserProcessExited -= OnBrowserExited;
        Delete(folder);
    }

    /// <summary>
    /// The page goes only where it may (<see cref="SiteSignIn.Allowed"/>), checked before it goes, redirects and frames
    /// included: the site's own pages show inside planque's view.
    /// </summary>
    static void OnNavigation(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!SiteSignIn.Allowed(e.Uri)) e.Cancel = true;
    }

    static void OnNewWindow(CoreWebView2 sender, CoreWebView2NewWindowRequestedEventArgs e) => e.Handled = true;

    static void OnDownload(CoreWebView2 sender, CoreWebView2DownloadStartingEventArgs e) => e.Cancel = true;

    static void OnPermission(CoreWebView2 sender, CoreWebView2PermissionRequestedEventArgs e) => e.State = CoreWebView2PermissionState.Deny;

    static void OnExternal(CoreWebView2 sender, CoreWebView2LaunchingExternalUriSchemeEventArgs e) => e.Cancel = true;

    static void OnBasicAuthentication(CoreWebView2 sender, CoreWebView2BasicAuthenticationRequestedEventArgs e) => e.Cancel = true;

    /// <summary>Closes the page and deletes its folder: nothing of the sign-in stays on this PC.</summary>
    public void Shut()
    {
        if (shut) return;
        shut = true;
        if (web?.CoreWebView2 is { } core)
        {
            core.Stop();
            core.NavigationStarting -= OnNavigation;
            core.FrameNavigationStarting -= OnNavigation;
            core.NewWindowRequested -= OnNewWindow;
            core.DownloadStarting -= OnDownload;
            core.PermissionRequested -= OnPermission;
            core.LaunchingExternalUriScheme -= OnExternal;
            core.BasicAuthenticationRequested -= OnBasicAuthentication;
        }
        web?.Close();
        // With no browser started there's nothing to wait for; else the folder goes once its process has exited.
        if (environment is null) Delete(folder);
    }

    /// <summary>Folders an earlier view couldn't delete while its browser still held them.</summary>
    void ForgetOldFolders()
    {
        if (!Directory.Exists(Folders)) return;
        foreach (var old in Directory.EnumerateDirectories(Folders))
            if (!string.Equals(old, folder, StringComparison.OrdinalIgnoreCase)) Delete(old);
    }

    static void Delete(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
