using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Kiff;

/// <summary>
/// What one poll of a run watch answers, as the iPad's and the Mac's <c>RunWatchFrame</c>: the picture of the page the run's
/// latest step ended on, with every password, card and code field and every other site's frame covered; why it's withheld;
/// nothing running now; or the link is no longer good. planque's step words are drawn as sent, direction marks taken out.
/// </summary>
public abstract record RunWatchFrame
{
    RunWatchFrame() { }

    /// <summary>A step's covered picture (a JPEG), planque's words for the step, and when it was taken.</summary>
    public sealed record Picture(byte[] Jpeg, string Step, DateTimeOffset? At) : RunWatchFrame
    {
        public bool Equals(Picture? other) =>
            other is not null && Jpeg.AsSpan().SequenceEqual(other.Jpeg) && Step == other.Step && At == other.At;

        public override int GetHashCode() => HashCode.Combine(Jpeg.Length, Step, At);
    }

    /// <summary>Withheld: <c>look_payment</c> for a page that takes a payment, else the worker's reason (<c>look_uncovered</c>…).</summary>
    public sealed record Held(string Why, string? Step) : RunWatchFrame;

    /// <summary>Nothing is running right now.</summary>
    public sealed record Idle : RunWatchFrame;

    /// <summary>The link is no longer good: the watch is over.</summary>
    public sealed record Ended : RunWatchFrame;

    /// <summary>The most a picture may weigh: planque sends none over 300 KB.</summary>
    public const int Largest = 300 * 1024;

    /// <summary>
    /// planque's answer, or none when it isn't one of these. A picture that isn't a JPEG is never shown, and one too big is held
    /// (<c>look_too_big</c>), so the watch goes on to the next step's. A 404 is a link no longer good.
    /// </summary>
    public static RunWatchFrame? Read(int status, string? contentType, string? step, string? at, byte[] body)
    {
        if (status == 404) return new Ended();
        if (status != 200) return null;
        if (contentType is not null && contentType.StartsWith("image/jpeg", StringComparison.OrdinalIgnoreCase))
        {
            if (body.Length < 3 || body[0] != 0xFF || body[1] != 0xD8) return null;
            var words = StepWords(step) ?? "";
            if (body.Length > Largest) return new Held("look_too_big", words.Length == 0 ? null : words);
            return new Picture(body, words, Taken(at));
        }
        JsonElement json;
        try { json = JsonDocument.Parse(body).RootElement.Clone(); }
        catch (JsonException) { return null; }
        if (json.ValueKind != JsonValueKind.Object) return null;
        if (json.TryGetProperty("ended", out var ended) && ended.ValueKind == JsonValueKind.True) return new Ended();
        if (Lenient.Text(json, "held") is { } why) return new Held(why, BrowserWays.Shown(Lenient.Text(json, "step")));
        if (json.TryGetProperty("idle", out var idle) && idle.ValueKind == JsonValueKind.True) return new Idle();
        return null;
    }

    /// <summary>When the picture was taken, from <c>Watch-At</c>: an ISO 8601 time with its offset, else none.</summary>
    static DateTimeOffset? Taken(string? at) =>
        DateTimeOffset.TryParseExact(at, ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"],
            System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var taken) ? taken : null;

    /// <summary>The step's words from <c>Watch-Step</c>: base64 of UTF-8, as planque sends a header; none when it isn't.</summary>
    static string? StepWords(string? header)
    {
        if (string.IsNullOrEmpty(header)) return null;
        try { return BrowserWays.Shown(new UTF8Encoding(false, true).GetString(Convert.FromBase64String(header))); }
        catch (Exception e) when (e is FormatException or DecoderFallbackException) { return null; }
    }
}

/// <summary>What the watch shows now.</summary>
public abstract record RunWatchPhase
{
    RunWatchPhase() { }

    /// <summary>Asking planque for the link.</summary>
    public sealed record Starting : RunWatchPhase;

    /// <summary>Watching: the latest frame, none before the first.</summary>
    public sealed record Watching(RunWatchFrame? Frame) : RunWatchPhase;

    /// <summary>The link is no longer good: Watch again asks for a new one.</summary>
    public sealed record Ended : RunWatchPhase;

    /// <summary>It couldn't start, or polls failed <see cref="RunWatch.FailuresShown"/> times in a row: why, in the person's words.</summary>
    public sealed record Failed(string Why) : RunWatchPhase;
}

/// <summary>A poll planque didn't answer as planque: counted as a failed poll, never shown.</summary>
public sealed class RunWatchUnreadableException(int status) : Exception("watch_unreadable")
{
    public int Status { get; } = status;
}

/// <summary>
/// Watch the run on a hosted browser connection, as the iPad's <c>startRunWatch</c> and the Mac's <c>RunWatchSheet</c> (Coach
/// step 4b): <c>POST /v1/accounts/{tenant}/grants/{grant}/watch</c> with <c>{}</c>, signed by this device, answers
/// <c>{watch}</c>, a view-only link good for 15 minutes, for the grant's owner alone; asking again ends the one before. Its
/// polls (<c>GET {link}/frame</c>) carry no signature and no session: the link's token is the proof. It approves, confirms and
/// connects nothing, and adds no tool or scope.
/// </summary>
public static class RunWatch
{
    /// <summary>Where planque keeps its watch links: a link anywhere else isn't read.</summary>
    public const string LinkPath = "/browser/watch/";

    /// <summary>How often the latest picture is asked for while the watch is open and in front.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(1500);

    /// <summary>Polls that may fail in a row before the watch says so; a failed poll in between keeps the last picture.</summary>
    public const int FailuresShown = 3;

    /// <summary>The answer's headers a poll reads: the picture's type, the step's words and when it was taken.</summary>
    public static readonly IReadOnlyList<string> Headers = ["Content-Type", "Watch-Step", "Watch-At"];

    public static string Path(string tenant, string grant) =>
        PlanqueProof.GrantsPath(tenant) + "/" + CloudRead.PathPart(grant) + "/watch";

    /// <summary>The body sent, exactly: what the device signs.</summary>
    public static byte[] Body => "{}"u8.ToArray();

    /// <summary>
    /// Whether <paramref name="link"/> is planque's own watch link: written as an address is, on planque's own https origin,
    /// the path <c>/browser/watch/{token}</c> with one non-empty token, and no query or fragment.
    /// </summary>
    public static bool Owns(Uri link)
    {
        if (!link.IsAbsoluteUri || !SiteSignIn.Written(link.OriginalString) || !SiteSignIn.SameHttpsOrigin(link, PlanqueProof.Api)) return false;
        if (link.Query.Length > 0 || link.Fragment.Length > 0 || link.OriginalString.Contains('?') || link.OriginalString.Contains('#')) return false;
        var path = link.AbsolutePath;
        if (!path.StartsWith(LinkPath, StringComparison.Ordinal)) return false;
        var token = path[LinkPath.Length..];
        return token.Length > 0 && !token.Contains('/');
    }

    /// <summary>
    /// planque's answer to the watch's start: the link, or why there's none in the person's words.
    /// <list type="bullet">
    /// <item>A link that isn't planque's own watch link is planque down, never read.</item>
    /// <item>An answer with no link is the app's own error.</item>
    /// <item>A refusal is planque's <c>words</c> when it sends them, else the plain line by what happened.</item>
    /// </list>
    /// </summary>
    public static (Uri? Link, string? Why) Read(WordBook w, int status, string body)
    {
        JsonElement json = default;
        var parsed = true;
        try { json = JsonDocument.Parse(body).RootElement.Clone(); }
        catch (JsonException) { parsed = false; }
        if (status is >= 200 and <= 299)
        {
            if (!parsed || json.ValueKind != JsonValueKind.Object || Lenient.Text(json, "watch") is not { } watch) return (null, w.Get("error.ours"));
            if (!Uri.TryCreate(watch, UriKind.Absolute, out var link) || !Owns(link)) return (null, w.Get("error.down"));
            return (link, null);
        }
        return (null, (parsed && json.ValueKind == JsonValueKind.Object ? BrowserWays.Shown(Lenient.Text(json, "words")) : null) ?? SiteSignIn.Plain(w, status));
    }

    /// <summary>A poll's address: the link with <c>/frame</c> after it.</summary>
    public static Uri FrameUri(Uri link) => new(link.GetLeftPart(UriPartial.Path) + "/frame");

    /// <summary>
    /// The client a watch polls with: no redirect is followed (an answer from anywhere but planque's own link isn't read), no
    /// cookie is kept or sent, and no session or signature goes with it.
    /// </summary>
    public static HttpClient NewClient(string userAgent)
    {
        var client = new HttpClient(Tafs.Core.Account.AppBuild.Handler(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })) { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(userAgent, "0.1"));
        return client;
    }

    /// <summary>
    /// One poll of <paramref name="link"/>, as the Mac's <c>watchFrame</c>: an unsigned <c>GET {link}/frame</c>, never cached,
    /// reading the picture's type, <c>Watch-Step</c> and <c>Watch-At</c>, and at most one byte past <see cref="RunWatchFrame.Largest"/>
    /// of its body. A link that isn't planque's isn't asked: the watch has ended. An answer that isn't planque's throws, so the
    /// watch counts it as a failed poll.
    /// </summary>
    /// <exception cref="RunWatchUnreadableException">planque's answer wasn't one a watch reads.</exception>
    /// <exception cref="HttpRequestException">It wasn't reached.</exception>
    public static async Task<RunWatchFrame> FrameAsync(HttpClient client, Uri link, CancellationToken cancel = default)
    {
        if (!Owns(link)) return new RunWatchFrame.Ended();
        var asked = FrameUri(link);
        using var request = new HttpRequestMessage(HttpMethod.Get, asked);
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
        using var answer = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
        // An answer for any address but the one asked (a redirect followed) isn't planque's link's.
        if (answer.RequestMessage?.RequestUri is { } answered && answered != asked) throw new RunWatchUnreadableException((int)answer.StatusCode);
        var body = await Bounded(answer.Content, RunWatchFrame.Largest + 1, cancel);
        var frame = RunWatchFrame.Read((int)answer.StatusCode, answer.Content.Headers.ContentType?.MediaType,
            Header(answer, "Watch-Step"), Header(answer, "Watch-At"), body);
        return frame ?? throw new RunWatchUnreadableException((int)answer.StatusCode);
    }

    static string? Header(HttpResponseMessage answer, string name) =>
        answer.Headers.TryGetValues(name, out var values) || answer.Content.Headers.TryGetValues(name, out values) ? values.FirstOrDefault() : null;

    /// <summary>The body, read up to <paramref name="most"/> bytes and never more: a wrong answer never fills memory.</summary>
    static async Task<byte[]> Bounded(HttpContent content, int most, CancellationToken cancel)
    {
        await using var stream = await content.ReadAsStreamAsync(cancel);
        using var kept = new MemoryStream();
        var buffer = new byte[16384];
        int n;
        while (kept.Length < most && (n = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, most - kept.Length)), cancel)) > 0)
            kept.Write(buffer, 0, n);
        return kept.ToArray();
    }

    /// <summary>Whether the watched page's picture is drawn: only while the app is in front. Else a plain cover takes its place.</summary>
    public static bool ShowsPicture(bool inFront) => inFront;

    /// <summary>Why a poll or the start failed, in the person's words: not reached, else the plain line by planque's status.</summary>
    public static string Why(WordBook w, Exception e) => e switch
    {
        RunWatchUnreadableException unreadable => SiteSignIn.Plain(w, unreadable.Status),
        HttpRequestException or TaskCanceledException => w.Get("error.offline"),
        _ => w.Get("error.ours"),
    };

    /// <summary>
    /// The watch, as the Mac's <c>RunWatchSheet.watch</c>: asks for the link once, then polls it every <see cref="Every"/> while
    /// it's open, until it ends or fails <see cref="FailuresShown"/> times in a row. While the app isn't in front
    /// (<paramref name="inFront"/>), nothing is fetched: the page stays off the wire while nobody is looking. A failed poll in
    /// between keeps the last picture. Each change is given to <paramref name="show"/>; a cancel ends it quietly.
    /// </summary>
    /// <param name="start">The link, or why there's none (none at all: Windows Hello was closed, and nothing is said).</param>
    /// <param name="wait">The pause between polls, ended early by the cancel.</param>
    public static async Task WatchAsync(WordBook w, Func<CancellationToken, Task<(Uri? Link, string? Why)>> start,
        Func<Uri, CancellationToken, Task<RunWatchFrame>> frame, Func<bool> inFront, Action<RunWatchPhase> show,
        Func<CancellationToken, Task> wait, CancellationToken cancel)
    {
        try
        {
            show(new RunWatchPhase.Starting());
            Uri? link;
            string? why;
            try { (link, why) = await start(cancel); }
            catch (Exception e) when (e is HttpRequestException or RunWatchUnreadableException || (e is TaskCanceledException && !cancel.IsCancellationRequested))
            {
                (link, why) = (null, Why(w, e));
            }
            if (cancel.IsCancellationRequested) return;
            // No link and no why: Windows Hello was closed, nothing was sent, and nothing is said (the sheet closes).
            if (link is null)
            {
                if (why is not null) show(new RunWatchPhase.Failed(why));
                return;
            }
            show(new RunWatchPhase.Watching(null));
            var failures = 0;
            while (!cancel.IsCancellationRequested)
            {
                // Covered: nothing is fetched while the app isn't in front.
                if (!inFront())
                {
                    await wait(cancel);
                    continue;
                }
                try
                {
                    var next = await frame(link, cancel);
                    failures = 0;
                    if (next is RunWatchFrame.Ended)
                    {
                        show(new RunWatchPhase.Ended());
                        return;
                    }
                    show(new RunWatchPhase.Watching(next));
                }
                catch (Exception e) when (e is HttpRequestException or RunWatchUnreadableException || (e is TaskCanceledException && !cancel.IsCancellationRequested))
                {
                    if (++failures >= FailuresShown)
                    {
                        show(new RunWatchPhase.Failed(Why(w, e)));
                        return;
                    }
                }
                await wait(cancel);
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
    }
}
