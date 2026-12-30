using System.Text;
using System.Text.Json;
using Tafs.Core.Taf;

namespace Tafs.Core.SignIn;

/// <summary>
/// The first-run welcome, kept per person by tafs cloud (kiff/tafs <c>docs/api.md</c>, <c>GET /v1/me/welcome</c>,
/// <c>contracts/welcome.json</c>): the first pages (<see cref="FirstPages"/>) show right after a person's first
/// sign-in, on any device, and never again. Read first, as soon as the session is taken.
/// </summary>
public static class Welcome
{
    /// <summary>tafs cloud's route: <c>GET</c> asks, <c>POST</c> records that the first pages were left.</summary>
    public const string Path = "/v1/me/welcome";

    /// <summary>
    /// How long the sign-in screen waits for the answer after a sign-in that already worked: past it, no welcome, and the
    /// app opens, so a slow tafs cloud never holds the person on a screen that's done. 1.5 s, as on Android: the
    /// first pages come within 2 s of signing in, or not at all. A read past it isn't marked seen, so it's asked
    /// again at the next sign-in.
    /// </summary>
    public static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(1500);

    /// <summary>
    /// What the window does once the read is over: the first pages only when tafs cloud said <c>show</c> (<see cref="Shows"/>)
    /// in time (<paramref name="read"/> is none past <see cref="Wait"/>, or when it timed out) and the session it was asked
    /// for is still the one signed in. An answer after a sign-out or another sign-in is dropped, and the window is left as
    /// that later session has it.
    /// </summary>
    public static Next Decide(CloudRead? read, bool sameSession) =>
        !sameSession ? Next.Nothing : read is not null && Shows(read) ? Next.Celebrate : Next.App;

    /// <summary>After the read: the first pages (the flow calls it <c>celebrate</c>), the app, or nothing (a later session's window).</summary>
    public enum Next { Celebrate, App, Nothing }

    /// <summary>What <c>POST</c> sends: nothing more than that it was seen.</summary>
    public static byte[] SeenBody => Encoding.UTF8.GetBytes("{}");

    /// <summary>
    /// Whether the welcome shows: only when tafs cloud answers 200 and says <c>show</c> is true. An older tafs cloud (404), a
    /// read that failed, another 2xx, or an answer without <c>show</c> draws none: missing it once is better than showing it
    /// again.
    /// </summary>
    public static bool Shows(CloudRead read) =>
        read.Status == 200
        && read.Answer is { ValueKind: JsonValueKind.Object } answer
        && answer.TryGetProperty("welcome", out var welcome)
        && welcome.ValueKind == JsonValueKind.Object
        && welcome.TryGetProperty("show", out var show)
        && show.ValueKind == JsonValueKind.True;

    /// <summary>What <c>POST</c> sends once the page about the yes is read: its button was pressed, and not Not now.</summary>
    public static byte[] YesSeenBody => Encoding.UTF8.GetBytes("""{"seen":"yes"}""");

    /// <summary>
    /// Whether a taf's own Card gets its page before its Approve, as tafs cloud keeps it for this person on every device
    /// (<c>first_card: {show}</c>, true until their first Card's yes): none where it didn't say, an older tafs cloud or a read
    /// that failed, so the app goes by its own list until it does.
    /// </summary>
    public static bool? FirstCardShows(CloudRead? read) =>
        read is { Status: 200, Answer: { ValueKind: JsonValueKind.Object } answer }
        && answer.TryGetProperty("first_card", out var first) && first.ValueKind == JsonValueKind.Object
        && first.TryGetProperty("show", out var show) && show.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? show.ValueKind == JsonValueKind.True
            : null;

    /// <summary>
    /// Whether the page about the yes shows before a fingerprint, passkey or key is asked for. The other way round from
    /// <see cref="Shows"/>: it shows unless tafs cloud answers 200 and says <c>show</c> is false, since a second reading costs
    /// nothing, and a fingerprint asked for with no word of what it does is what it's there to end.
    /// </summary>
    public static bool YesShows(CloudRead? read) =>
        !(read is { Status: 200, Answer: { ValueKind: JsonValueKind.Object } answer }
          && answer.TryGetProperty("yes", out var yes)
          && yes.ValueKind == JsonValueKind.Object
          && yes.TryGetProperty("show", out var show)
          && show.ValueKind == JsonValueKind.False);
}
