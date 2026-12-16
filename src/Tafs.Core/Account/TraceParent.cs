using System.Security.Cryptography;
using Tafs.Core.Kiff;
using Tafs.Core.SignIn;

namespace Tafs.Core.Account;

/// <summary>
/// The W3C <c>traceparent</c> each request to our own hosts carries, so one request can be followed through tafs cloud,
/// KIFF and the services behind them (work's <c>design/what-may-be-logged.md</c>, sections 1 and 3): version <c>00</c>, a
/// fresh 32-hex trace id, a fresh 16-hex parent id, flags <c>01</c>, all lowercase, neither id all zeros, made with the
/// system's secure random for every request. Only to KIFF's API and tafs cloud's two hosts, over https, as
/// <see cref="KeptSessions.MaySendTo"/> has them; never to storage, a download's link, GitHub, planque or the relay. Never
/// logged, never in a URL. <c>tracestate</c> and <c>baggage</c> are never sent anywhere: either can carry a vendor's data.
/// </summary>
public static class TraceParent
{
    public const string Header = "traceparent";

    /// <summary>The headers taken off every request before it goes, wherever it goes: only a fresh one of ours is ever sent.</summary>
    public static readonly string[] NeverPassedOn = [Header, "tracestate", "baggage"];

    /// <summary>Fills its bytes with random ones: the system's secure random in the app, a fixed one in a test.</summary>
    public delegate void Fill(Span<byte> bytes);

    /// <summary>A fresh header value, from the system's secure random.</summary>
    public static string New() => New(RandomNumberGenerator.Fill);

    /// <summary>A fresh header value from <paramref name="fill"/>: an id that comes out all zeros is drawn again.</summary>
    public static string New(Fill fill)
    {
        Span<byte> trace = stackalloc byte[16];
        Span<byte> parent = stackalloc byte[8];
        do fill(trace); while (!trace.ContainsAnyExcept((byte)0));
        do fill(parent); while (!parent.ContainsAnyExcept((byte)0));
        return $"00-{Convert.ToHexString(trace).ToLowerInvariant()}-{Convert.ToHexString(parent).ToLowerInvariant()}-01";
    }

    /// <summary>Whether a request to <paramref name="url"/> carries one: KIFF's API and tafs cloud's two hosts, over https.</summary>
    public static bool GoesTo(Uri? url) => url is not null && KeptSessions.MaySendTo(url, DeviceSignIn.Api);

    /// <summary>
    /// Marks a handler that sends each request as it's given and follows no redirect (a test's handler that answers itself).
    /// </summary>
    public interface IFollowsNoRedirect;

    /// <summary>
    /// Whether a handler may carry one at all: only over one known to follow no redirect, by itself or through the handlers
    /// it hands on to, since a redirect keeps the request's headers and could take the trace to a host that isn't ours. A
    /// handler it doesn't know, or one with nothing to hand on to yet, carries none.
    /// </summary>
    public static bool MayCarryOver(HttpMessageHandler? inner) => inner switch
    {
        HttpClientHandler h => !h.AllowAutoRedirect,
        SocketsHttpHandler h => !h.AllowAutoRedirect,
        IFollowsNoRedirect => true,
        DelegatingHandler d => MayCarryOver(d.InnerHandler),
        _ => false,
    };

    /// <summary>
    /// Takes every trace header off <paramref name="request"/>, then, to our own hosts only, puts a fresh
    /// <c>traceparent</c> on it (<paramref name="carries"/>: the handler doesn't follow redirects by itself).
    /// </summary>
    public static void Put(HttpRequestMessage request, bool carries, Fill fill)
    {
        foreach (var name in NeverPassedOn) request.Headers.Remove(name);
        if (carries && GoesTo(request.RequestUri)) request.Headers.TryAddWithoutValidation(Header, New(fill));
    }
}
