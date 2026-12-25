using Tafs.Core.Approvals;

namespace Tafs.App;

/// <summary>
/// Whether this PC can approve by itself once it's added. Started with <c>--no-hello</c>, the app is as on a PC with no Windows Hello, to see
/// what such a person sees. The option only takes the way away: nothing gives it to a PC that hasn't got it.
/// </summary>
static class HelloHere
{
    static readonly bool without = Environment.GetCommandLineArgs().Contains("--no-hello");

    public static bool IsAvailable() => !without && WindowsHello.IsAvailable();
}
