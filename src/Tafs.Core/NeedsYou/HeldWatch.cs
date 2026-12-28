using Tafs.Core.Home;

namespace Tafs.Core.NeedsYou;

/// <summary>
/// How a window reads KIFF's held calls on its own, between reads someone asked for (sign-in, F5, coming back): the scale
/// review's finding 6 (kiff/tafs <c>docs/scale.md</c>). A Windows PC gets no push for a hold, so the window still reads
/// on a timer, since a held call's notification depends on it. But each read is jittered so windows don't read in step,
/// and the account's capabilities (<c>GET /v1/me</c>, which change rarely) are read again at most every
/// <see cref="MeEvery"/>, not with every minute's read. That halves what the timer asks of KIFF.
/// </summary>
public static class HeldWatch
{
    /// <summary>The wait between timed reads, before jitter.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(1);

    /// <summary>How far each wait is moved, either way, as a share of it.</summary>
    public const double Jitter = 0.2;

    /// <summary>How long a timed read uses the capabilities already read before reading them again.</summary>
    public static readonly TimeSpan MeEvery = TimeSpan.FromMinutes(15);

    /// <summary>The wait before the next timed read; <paramref name="unit"/> is a random number in [0, 1).</summary>
    public static TimeSpan Wait(double unit) => Every * (1 - Jitter + 2 * Jitter * Math.Clamp(unit, 0, 1));

    /// <summary>
    /// Whether a window that comes back to the front reads Home again, so what was done on another device meanwhile shows (a
    /// taf made on the phone): once on coming back, as <c>docs/scale.md</c> asks, but not when Home was asked for less than
    /// <see cref="Every"/> ago, since going from one window to another and back isn't being away. Only where tafs cloud gave no mark
    /// to ask by (<see cref="HomeMark"/>).
    /// </summary>
    public static bool ReadsHome(DateTimeOffset? homeAskedAt, DateTimeOffset now) => homeAskedAt is not { } at || now - at >= Every;

    /// <summary>
    /// Whether the minute's read asks for Home again: where it <paramref name="wasntRead"/>, and the few tries that follow a failure at
    /// once are over (<paramref name="retrying"/> false). So a PC started while the server was down shows everything by itself once it's
    /// back. While they go on, or once Home was read, the minute's read leaves it alone.
    /// </summary>
    public static bool ReadsHomeAgain(bool wasntRead, bool retrying) => wasntRead && !retrying;

    /// <summary>
    /// Whether Home's list is read again for held calls whose taf it hasn't (<see cref="KiffHeld.Unnamed"/>): at once the first time an
    /// agent is met, and for the same one again at most every <see cref="MeEvery"/>, so a call held for something that's no taf doesn't
    /// read Home each minute. Those it's read for: <paramref name="answered"/> keeps when Home last answered for each, and a read that
    /// failed says nothing of a name, so it's asked for again with the next minute's.
    /// </summary>
    public static IReadOnlyList<string> ReadsHomeFor(IReadOnlyList<string> unnamed, IReadOnlyDictionary<string, DateTimeOffset> answered, DateTimeOffset now) =>
        unnamed.Where(agent => !answered.TryGetValue(agent, out var at) || now - at >= MeEvery).ToList();

    /// <summary>
    /// Whether a call is held that wasn't at the last read: Home is read again, so its taf's row says that it waits, and not when it runs
    /// next. One that KIFF gives no id can't be told from the last read's, and asks for nothing.
    /// </summary>
    public static bool Came(IEnumerable<string?> before, IEnumerable<string?> now) => now.OfType<string>().Except(before.OfType<string>()).Any();

    /// <summary>
    /// Whether Home's list was answered before one of these calls was held: it has the call's taf, by its agent, and doesn't say that it
    /// waits. The held calls are read right behind Home, so one can come between the two.
    /// </summary>
    public static bool HomeMissed(IEnumerable<string> agents, IEnumerable<HomeTaf> listed)
    {
        var held = agents.ToHashSet(StringComparer.Ordinal);
        return listed.Any(t => t.Agent is { } agent && held.Contains(agent) && !t.Waits);
    }

    /// <summary>
    /// What a read of held calls says is held, without those answered on this PC since it was asked for: its answer is older than
    /// theirs, and would put a card back with its Approve on it. A later read says what KIFF says.
    /// </summary>
    public static IReadOnlyList<KiffHold> StillHeld(IReadOnlyList<KiffHold> read, IEnumerable<string?> answeredSince)
    {
        var over = answeredSince.ToHashSet(StringComparer.Ordinal);
        return over.Count == 0 ? read : read.Where(h => !over.Contains(h.Id)).ToList();
    }

    /// <summary>
    /// Whether a read of held calls reads the capabilities too: always for a read someone asked for (<paramref name="timed"/>
    /// false), and for a timed one only when none were read yet this session, or the last read was
    /// <see cref="MeEvery"/> ago or more.
    /// </summary>
    public static bool ReadsMe(bool timed, DateTimeOffset? meReadAt, DateTimeOffset now) =>
        !timed || meReadAt is not { } at || now - at >= MeEvery;
}
