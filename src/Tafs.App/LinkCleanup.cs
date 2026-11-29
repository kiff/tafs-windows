namespace Tafs.App;

/// <summary>
/// Takes back tafs' link registrations (docs/sign-in.md, "The link back, after an update"). Windows App SDK registers tafs'
/// schemes by the exe's path, and each version installs into its own folder, so every update left a registration whose exe
/// is gone; Windows then asked which "tafs" opens KIFF's way back, and a gone one, or a saved choice of it, opened nothing.
/// Run at every start, and by the installer (<c>Tafs.App.exe --forget-links</c> after an install or update,
/// <c>--forget-links --all</c> before an uninstall), as the person installing. Only this user's classes named <c>tafs</c>
/// that run a <c>Tafs.App.exe</c> are touched, never another app's.
/// </summary>
static class LinkCleanup
{
    static readonly string[] Schemes = [Tafs.Core.Kiff.PlanqueSignIn.Scheme, Tafs.Core.SignIn.AppSignIn.Scheme];

    /// <summary>
    /// <paramref name="all"/> false: each tafs registration whose exe is gone, not the running one. True (uninstalling): every
    /// tafs registration of this user. Then any saved "always open with" naming a class no longer there.
    /// </summary>
    public static void Run(bool all)
    {
        var registrations = new List<Tafs.Core.SignIn.LinkRegistrations.Registration>();
        var classNames = new List<string>();
        try
        {
            using var classes = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes");
            if (classes is not null)
            {
                foreach (var name in classes.GetSubKeyNames())
                {
                    if (!name.StartsWith("App.", StringComparison.Ordinal) || !name.EndsWith(".Protocol", StringComparison.Ordinal)) continue;
                    using var command = classes.OpenSubKey(name + @"\shell\open\command");
                    using var application = classes.OpenSubKey(name + @"\Application");
                    registrations.Add(new(application?.GetValue("ApplicationName") as string, command?.GetValue(null) as string));
                    classNames.Add(name);
                }
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        var gone = all
            ? Tafs.Core.SignIn.LinkRegistrations.Gone(registrations, current: null, exists: _ => false)
            : Tafs.Core.SignIn.LinkRegistrations.Gone(registrations, Environment.ProcessPath, File.Exists);
        foreach (var exe in gone)
        {
            foreach (var scheme in Schemes)
            {
                try { Microsoft.Windows.AppLifecycle.ActivationRegistrationManager.UnregisterForProtocolActivation(scheme, exe); }
                catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException or UnauthorizedAccessException or ArgumentException) { }
            }
        }
        // And each such class itself, by the name it was found under: Windows App SDK finds a class by the exe path's hash, so a
        // class it would no longer compute the same name for would otherwise stay.
        var goneSet = new HashSet<string>(gone, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < registrations.Count; i++)
        {
            var reg = registrations[i];
            if (reg.ApplicationName != "tafs" || Tafs.Core.SignIn.LinkRegistrations.ExeOf(reg.Command) is not { } exe || !goneSet.Contains(exe)) continue;
            try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{classNames[i]}", throwOnMissingSubKey: false); }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException or ArgumentException) { }
        }
        ForgetDeadChoices();
    }

    /// <summary>
    /// A saved "always open with" for one of tafs' schemes that names a class no longer there is dropped, so Windows opens
    /// the tafs that is installed instead of nothing. Only tafs' own two schemes are looked at.
    /// </summary>
    static void ForgetDeadChoices()
    {
        foreach (var scheme in Schemes)
        {
            foreach (var choice in new[] { "UserChoiceLatest", "UserChoice" })
            {
                var key = $@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\{scheme}\{choice}";
                try
                {
                    string? progId;
                    using (var saved = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key))
                    using (var latest = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key + @"\ProgId"))
                        progId = (latest?.GetValue("ProgId") ?? saved?.GetValue("ProgId")) as string;
                    if (string.IsNullOrEmpty(progId) || !progId.StartsWith("App.", StringComparison.Ordinal)) continue;
                    using var classKey = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(progId);
                    if (classKey is not null) continue;
                    Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
                }
                catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException or ArgumentException) { }
            }
        }
    }
}
