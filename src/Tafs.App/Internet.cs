using Microsoft.UI.Dispatching;
using Tafs.Core.Home;
using Windows.Networking.Connectivity;

namespace Tafs.App;

/// <summary>
/// Whether tafs cloud can be reached, for the chats' one line and what waits for it. Windows alone isn't believed when it says
/// there's no internet, since some offices' networks look so to it and work: tafs cloud is tried too, and again until it answers.
/// </summary>
static class Internet
{
    static readonly HttpClient Probe = new(Tafs.Core.Account.AppBuild.Handler(new HttpClientHandler { AllowAutoRedirect = false })) { Timeout = TimeSpan.FromSeconds(6) };
    static readonly TimeSpan Again = TimeSpan.FromSeconds(10);
    static DispatcherQueue? queue;
    static int looking;

    public static bool Here { get; private set; } = true;

    /// <summary>It went or came back, on the window's thread.</summary>
    public static event Action? Changed;

    /// <param name="offFor">A picture or a try of the app with no internet: said so, and looked at only after this long.</param>
    public static void Start(DispatcherQueue on, TimeSpan? offFor)
    {
        queue = on;
        if (offFor is { } off)
        {
            Here = false;
            _ = Task.Delay(off).ContinueWith(_ => Start(on, null), TaskScheduler.Default);
            return;
        }
        NetworkInformation.NetworkStatusChanged += _ => _ = LookAsync();
        _ = LookAsync();
    }

    static bool WindowsSaysSo() => NetworkInformation.GetInternetConnectionProfile()?.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.InternetAccess;

    static async Task LookAsync()
    {
        // One look at a time, which goes on while there's none: a change meanwhile is seen at its next turn.
        if (Interlocked.Exchange(ref looking, 1) == 1) return;
        try
        {
            while (true)
            {
                var here = WindowsSaysSo() || await AnswersAsync();
                queue?.TryEnqueue(() => Say(here));
                if (here) return;
                await Task.Delay(Again);
            }
        }
        finally
        {
            Interlocked.Exchange(ref looking, 0);
        }
    }

    /// <summary>Any answer is one, a refusal too. No session goes with it.</summary>
    static async Task<bool> AnswersAsync()
    {
        try
        {
            using var answer = await Probe.GetAsync(HomeList.Api, HttpCompletionOption.ResponseHeadersRead);
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return false; }
    }

    static void Say(bool here)
    {
        if (Here == here) return;
        Here = here;
        Changed?.Invoke();
    }
}
