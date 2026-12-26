using System.Net;
using System.Text.Json;
using Tafs.Core.Taf;

namespace Tafs.Core.Account;

/// <summary>
/// A server of ours that says it's busy is left alone for a while: a 429 that names nothing of its own is the front door's. Until
/// the wait is over, a look at that server gets the same answer here, without being sent, whichever page asks and however often; then
/// <see cref="Over"/> says that what couldn't be read can be asked for again. An act (a send, a yes) always goes, and is never sent
/// again by itself. A 429 with an error, a code or words is a refusal of that one thing, and keeps its own meaning.
/// </summary>
public sealed class Busy(Func<DateTimeOffset> now, Func<double> chance, Func<TimeSpan, Task> wait)
{
    /// <summary>The first wait; each one after it is twice as long, up to <see cref="Longest"/>.</summary>
    public static readonly TimeSpan First = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan Longest = TimeSpan.FromMinutes(2);

    /// <summary>No wait is longer, the chance included, whatever the server asked for: past it one would outlast the app's timers, and its person's day.</summary>
    public static readonly TimeSpan NeverLonger = TimeSpan.FromMinutes(10);

    /// <summary>Up to this much more is added by chance, so that a thousand PCs told in one second don't come back in one second.</summary>
    public const double More = 0.5;

    /// <summary>The app's own.</summary>
    public static readonly Busy Ours = new(() => DateTimeOffset.UtcNow, Random.Shared.NextDouble, Task.Delay);

    /// <summary>A wait is over, on any thread.</summary>
    public event Action? Over;

    readonly Dictionary<string, (int Told, DateTimeOffset Until)> hosts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How long to wait the <paramref name="told"/>th time in a row, from 1: as above, or as long as the server said where that's longer, never past <see cref="NeverLonger"/>.</summary>
    /// <param name="unit">A random number in [0, 1).</param>
    public static TimeSpan Wait(int told, TimeSpan? retryAfter, double unit)
    {
        var ours = TimeSpan.FromSeconds(Math.Min(Longest.TotalSeconds, First.TotalSeconds * Math.Pow(2, Math.Clamp(told, 1, 10) - 1)));
        // Cut before the chance is added too: the longest a server can ask for has no room for more.
        var asked = retryAfter is { } said && said > ours ? (said < NeverLonger ? said : NeverLonger) : ours;
        var wait = asked * (1 + More * Math.Clamp(unit, 0, 1));
        return wait < NeverLonger ? wait : NeverLonger;
    }

    /// <summary>Whether a look at <paramref name="host"/> waits.</summary>
    public bool Holds(string host)
    {
        lock (hosts) return hosts.TryGetValue(host, out var h) && now() < h.Until;
    }

    /// <summary>It said so. Several looks answered together are told once.</summary>
    public void Told(string host, TimeSpan? retryAfter)
    {
        TimeSpan pause;
        lock (hosts)
        {
            var before = hosts.GetValueOrDefault(host);
            if (now() < before.Until) return;
            pause = Wait(before.Told + 1, retryAfter, chance());
            hosts[host] = (before.Told + 1, now() + pause);
        }
        _ = EndAsync(pause);
    }

    /// <summary>It answered: the next wait begins at the first again. One that was on its way when the wait began ends nothing.</summary>
    public void Answered(string host)
    {
        lock (hosts) if (hosts.TryGetValue(host, out var h) && now() >= h.Until) hosts.Remove(host);
    }

    async Task EndAsync(TimeSpan pause)
    {
        await wait(pause);
        Over?.Invoke();
    }

    /// <summary>Whether an answer is the front door's "busy": a 429 with no code, no words, and no error, where KIFF names its own.</summary>
    public static bool IsFrontDoors(int status, string body)
    {
        if (status != (int)HttpStatusCode.TooManyRequests) return false;
        try
        {
            using var json = JsonDocument.Parse(body);
            return ((string[])["code", "words", "error"]).All(f => Lenient.Text(json.RootElement, f) is null);
        }
        catch (JsonException) { return true; }
    }
}
