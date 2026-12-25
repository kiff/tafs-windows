using Microsoft.UI.Dispatching;
using Tafs.Core.Home;
using Windows.Networking.Connectivity;

namespace Tafs.App;

/// <summary>A page that reads for itself, so the window can have it read again what it couldn't, once the internet is back.</summary>
interface IReadsAgain
{
    /// <summary>The internet is back: only what this page says it couldn't read is read again.</summary>
    void InternetBack();
}

/// <summary>
/// Whether tafs cloud can be reached, for the chats' one line and what waits for it. Windows alone isn't believed when it says
/// there's no internet, since some offices' networks look so to it and work: tafs cloud is tried too, and again until it answers.
/// Nor when it says there is, once a call of ours didn't get through (<see cref="Tafs.Core.Account.Reach"/>).
/// </summary>
static class Internet
{
    static readonly HttpClient Probe = new(Tafs.Core.Account.AppBuild.Handler(new HttpClientHandler { AllowAutoRedirect = false })) { Timeout = TimeSpan.FromSeconds(6) };
    static readonly TimeSpan Again = TimeSpan.FromSeconds(10);
    static DispatcherQueue? queue;
    static int looking;
    static int asking;

    /// <summary>Set once the app looks at the network by itself: a picture or a try with no internet asks nobody.</summary>
    static bool looks;

    /// <summary>A call of ours didn't get through, and nobody has answered since: Windows' word isn't enough.</summary>
    static volatile bool doubted;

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
        looks = true;
        NetworkInformation.NetworkStatusChanged += _ => _ = LookAsync();
        Tafs.Core.Account.AppBuild.NotReached += () => _ = DoubtAsync();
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
                var doubt = doubted;
                var here = await HereAsync(doubt);
                // Doubted while it looked: what Windows said a moment ago isn't the answer.
                if (here && doubted && !doubt) continue;
                if (here) doubted = false;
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

    /// <summary>
    /// Whether there's internet, once a call didn't get through: asked of tafs cloud and KIFF themselves, and none is said, and
    /// looked for again, before the answer comes back. On the window's thread.
    /// </summary>
    public static async Task<bool> SureAsync()
    {
        if (!Here || !looks) return Here;
        if (await HereAsync(doubt: true)) return true;
        doubted = true;
        Say(false);
        _ = LookAsync();
        return false;
    }

    /// <summary>A call didn't get through, on any thread: asked once at a time, however many fail together.</summary>
    static async Task DoubtAsync()
    {
        // Our own asking fails the same way: it raises no doubt of its own.
        if (Interlocked.Exchange(ref asking, 1) == 1) return;
        var done = new TaskCompletionSource();
        if (queue?.TryEnqueue(async () => { try { await SureAsync(); } finally { done.SetResult(); } }) != true) done.SetResult();
        await done.Task;
        Interlocked.Exchange(ref asking, 0);
    }

    static Task<bool> HereAsync(bool doubt) => Tafs.Core.Account.Reach.HereAsync(WindowsSaysSo(), doubt,
        () => AnswersAsync(HomeList.Api), () => AnswersAsync(Tafs.Core.SignIn.DeviceSignIn.Api));

    /// <summary>Any answer is one, a refusal too. No session goes with it.</summary>
    static async Task<bool> AnswersAsync(Uri host)
    {
        try
        {
            using var answer = await Probe.GetAsync(host, HttpCompletionOption.ResponseHeadersRead);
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
