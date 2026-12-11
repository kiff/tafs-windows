using System.Net;
using System.Net.Http;
using Tafs.Core.Kiff;
using Tafs.Core.Words;

namespace Tafs.App;

/// <summary>
/// tafs cloud's served words (<c>GET /v1/app/words?lang=</c>, asked with no session), at the window's first activation and
/// when it comes back, at most once an hour (<see cref="ServedWordsCache.Due"/>), with the kept version as
/// <c>If-None-Match</c>. A new pack is kept for the next open (<see cref="ServedWordsCache.AtOpen"/>): nothing on screen
/// changes under the person.
/// </summary>
static class ServedWordsAsk
{
    public static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "tafs", "words");

    /// <summary>Its own client: no session goes with it, no redirect is followed, and no answer past the pack's cap is read.</summary>
    static readonly HttpClient Client = new(Tafs.Core.Account.AppBuild.Handler(new HttpClientHandler { AllowAutoRedirect = false }))
    {
        BaseAddress = KeptSessions.TafsCloud,
        Timeout = TimeSpan.FromSeconds(20),
        MaxResponseContentBufferSize = ServedWordsCache.MostBytes,
    };

    static readonly object Gate = new();
    static DateTimeOffset? lastAsked;

    public static void AskIfDue(string lang)
    {
        lock (Gate)
        {
            var now = DateTimeOffset.UtcNow;
            if (!ServedWordsCache.Due(lastAsked, now)) return;
            lastAsked = now;
        }
        _ = Task.Run(() => AskAsync(lang));
    }

    static async Task AskAsync(string lang)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, ServedWordsCache.RequestPath(lang));
            if (ServedWordsCache.IfNoneMatch(ServedWordsCache.Load(Folder, lang)) is { } tag)
                request.Headers.TryAddWithoutValidation("If-None-Match", tag);
            using var answer = await Client.SendAsync(request);
            var body = answer.StatusCode == HttpStatusCode.NotModified ? Array.Empty<byte>() : await answer.Content.ReadAsByteArrayAsync();
            ServedWordsCache.Answered(Folder, lang, (int)answer.StatusCode, body);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException) { }
    }
}
