using Tafs.Core.Home;
using Tafs.Core.Kiff;

namespace Tafs.Core.Account;

/// <summary>
/// This app's platform and version on every request to tafs cloud (<c>X-Tafs-App: windows/1.2.14</c>), reads included, as
/// docs/voice.md has it: tafs cloud gives Talk, and a call's voice turns in the chat, only to a build at or past the one it
/// names for Windows. Never to KIFF, storage, a download's link, GitHub or the relay: only tafs cloud's two hosts.
/// </summary>
public static class AppBuild
{
    public const string Header = "X-Tafs-App";

    /// <summary><c>windows/</c> and this build's three numbers, as the update check's User-Agent has them.</summary>
    public static string Value(Version? running) => "windows/" + NewVersions.Three(running).ToString(3);

    /// <summary>The header a request to <paramref name="url"/> carries: tafs cloud's hosts over https only, else none.</summary>
    public static (string Header, string Value)? SentTo(Uri? url, Version? running) =>
        url is { IsAbsoluteUri: true } && url.Scheme == Uri.UriSchemeHttps
        && (string.Equals(url.Host, KeptSessions.TafsCloud.Host, StringComparison.OrdinalIgnoreCase)
            || string.Equals(url.Host, KeptSessions.TafsCloudStream.Host, StringComparison.OrdinalIgnoreCase))
            ? (Header, Value(running)) : null;

    /// <summary>A request to tafs cloud or to KIFF didn't reach it: said on whatever thread it was sent from, and the caller still gets its failure.</summary>
    public static event Action? NotReached;

    /// <summary>
    /// The handler every <see cref="HttpClient"/> in the app is made over (<see cref="Handler"/>): it puts the header on a
    /// request to tafs cloud, replacing any set before. It takes every trace header off every request, and puts a fresh
    /// <c>traceparent</c> on one to our own hosts (<see cref="TraceParent"/>), unless <paramref name="inner"/> follows redirects
    /// by itself. Every other request goes as it was.
    /// </summary>
    /// <param name="tells">Whether a request that gets no answer raises <see cref="NotReached"/>: not one that only asks who answers, which would ask itself again.</param>
    /// <param name="busy">Which of our servers is left alone for now (<see cref="Busy"/>).</param>
    public sealed class Carrier(HttpMessageHandler inner, Func<Version?> running, TraceParent.Fill fill, bool tells = true, Busy? busy = null) : DelegatingHandler(inner)
    {
        readonly bool traces = TraceParent.MayCarryOver(inner);
        readonly Busy busy = busy ?? Busy.Ours;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var ours = SentTo(request.RequestUri, running());
            if (ours is { } h)
            {
                request.Headers.Remove(h.Header);
                request.Headers.TryAddWithoutValidation(h.Header, h.Value);
            }
            TraceParent.Put(request, traces, fill);
            if (!tells || (ours is null && !IsKiff(request.RequestUri))) return await base.SendAsync(request, cancel);
            var host = request.RequestUri!.Host;
            if (request.Method == HttpMethod.Get && busy.Holds(host))
                return new(System.Net.HttpStatusCode.TooManyRequests) { RequestMessage = request, Content = new StringContent("") };
            HttpResponseMessage answer;
            try { answer = await base.SendAsync(request, cancel); }
            catch (HttpRequestException)
            {
                NotReached?.Invoke();
                throw;
            }
            if (answer.StatusCode != System.Net.HttpStatusCode.TooManyRequests) busy.Answered(host);
            else
            {
                // Kept, so its caller reads it too.
                await answer.Content.LoadIntoBufferAsync();
                if (Busy.IsFrontDoors(429, await answer.Content.ReadAsStringAsync(cancel)))
                    busy.Told(host, answer.Headers.RetryAfter is { } r ? r.Delta ?? r.Date - DateTimeOffset.UtcNow : null);
            }
            return answer;
        }
    }

    /// <summary>KIFF's own host: a page that asks it alone learns from it too that the line is dead. The header never goes there.</summary>
    static bool IsKiff(Uri? url) => url is { IsAbsoluteUri: true } && url.Scheme == Uri.UriSchemeHttps
        && string.Equals(url.Host, Tafs.Core.SignIn.DeviceSignIn.Api.Host, StringComparison.OrdinalIgnoreCase);

    /// <summary><paramref name="inner"/> with the header carried to tafs cloud, for this build's version.</summary>
    public static HttpMessageHandler Handler(HttpMessageHandler inner, Version? running) =>
        new Carrier(inner, () => running, System.Security.Cryptography.RandomNumberGenerator.Fill);

    /// <summary>As <see cref="Handler(HttpMessageHandler, Version?)"/>, with the trace's random given: for a test.</summary>
    public static HttpMessageHandler Handler(HttpMessageHandler inner, Version? running, TraceParent.Fill fill) =>
        new Carrier(inner, () => running, fill);

    /// <summary><paramref name="inner"/> with the header carried to tafs cloud, for the running app's own version.</summary>
    /// <param name="tells">False for the client that asks whether anybody answers (<see cref="Carrier"/>).</param>
    public static HttpMessageHandler Handler(HttpMessageHandler inner, bool tells = true) =>
        new Carrier(inner, () => System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version,
            System.Security.Cryptography.RandomNumberGenerator.Fill, tells);
}
