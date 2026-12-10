using System.Net;
using System.Text;
using Tafs.Core.Kiff;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Kiff;

/// <summary>
/// Watch the run on a hosted browser connection, as the Mac's <c>RunWatchTests</c>: a link signed for by this device, accepted
/// only as planque's own <c>/browser/watch/{token}</c>, then unsigned polls of its covered picture, read as JPEG only, under
/// 300 KB, with planque's held, idle and ended answers; nothing fetched while the app isn't in front.
/// </summary>
[Part("pairing")]
public class RunWatchTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");
    static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, .. Enumerable.Repeat((byte)1, 60)];
    static readonly Uri Link = new("https://planque.kiff.dev/browser/watch/tok_1");

    static string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s));

    [Fact]
    public void The_path_escapes_the_grant_and_the_device_signs_the_post_and_its_empty_object()
    {
        Assert.Equal("/v1/accounts/ten_1/grants/grt_1/watch", RunWatch.Path("ten_1", "grt_1"));
        Assert.Equal("/v1/accounts/ten_1/grants/g%201/watch", RunWatch.Path("ten_1", "g 1"));
        Assert.Equal("{}", Encoding.UTF8.GetString(RunWatch.Body));
        var message = PlanqueProof.Message(PlanqueProof.Api, "ten_1", "POST", RunWatch.Path("ten_1", "grt_1"), RunWatch.Body, "t");
        Assert.Equal(
            "planque.request.v1\nhttps://planque.kiff.dev\nten_1\nPOST\n/v1/accounts/ten_1/grants/grt_1/watch\n"
            + "44136fa355b3678a1146ad16f7e8649e94fb4fc21fe77e8310c060f61caaff8a\nt",
            Encoding.UTF8.GetString(message));
    }

    [Theory]
    [InlineData("https://planque.kiff.dev/browser/watch/tok_1", true)]
    [InlineData("https://PLANQUE.kiff.dev/browser/watch/tok_1", true)]
    [InlineData("https://evil.example/browser/watch/tok_1", false)]
    [InlineData("https://planque.kiff.dev.evil.example/browser/watch/tok_1", false)]
    [InlineData("http://planque.kiff.dev/browser/watch/tok_1", false)]
    [InlineData("https://planque.kiff.dev:8443/browser/watch/tok_1", false)]
    [InlineData("https://user@planque.kiff.dev/browser/watch/tok_1", false)]
    [InlineData("https://planque.kiff.dev/browser/watch/tok_1?x=1", false)]
    [InlineData("https://planque.kiff.dev/browser/watch/tok_1?", false)]
    [InlineData("https://planque.kiff.dev/browser/watch/tok_1#f", false)]
    [InlineData("https://planque.kiff.dev/browser/watch/", false)]
    [InlineData("https://planque.kiff.dev/browser/watch/tok_1/frame", false)]
    [InlineData("https://planque.kiff.dev/browser/view/tok_1", false)]
    [InlineData("https://planque.kiff.dev/oauth/pick", false)]
    [InlineData("https://planque.kiff.dev/browser/watch/tok 1", false)]
    public void Only_planques_own_watch_link_is_one(string link, bool owned) =>
        Assert.Equal(owned, RunWatch.Owns(new Uri(link)));

    [Fact]
    public void The_start_answers_the_link_or_why_in_the_persons_words()
    {
        Assert.Equal((Link, (string?)null), RunWatch.Read(En, 200, """{"watch":"https://planque.kiff.dev/browser/watch/tok_1"}"""));
        // Off planque's own watch links: planque down, never read.
        Assert.Equal((null, En.Get("error.down")), RunWatch.Read(En, 200, """{"watch":"https://evil.example/browser/watch/tok_1"}"""));
        Assert.Equal((null, En.Get("error.down")), RunWatch.Read(En, 200, """{"watch":"https://planque.kiff.dev/browser/view/tok_1"}"""));
        Assert.Equal((null, En.Get("error.ours")), RunWatch.Read(En, 200, "{}"));
        Assert.Equal((null, En.Get("error.ours")), RunWatch.Read(En, 200, "[]"));
        Assert.Equal((null, "The hosted browser is off for this account."),
            RunWatch.Read(En, 403, """{"error":"watch_off","words":"The hosted browser is off for this account."}"""));
        Assert.Equal((null, En.Get("error.busy")), RunWatch.Read(En, 429, """{"error":"busy"}"""));
        Assert.Equal((null, En.Get("error.down")), RunWatch.Read(En, 502, "<html>"));
    }

    [Fact]
    public void A_picture_comes_with_planques_step_words_and_time_and_with_none_sent_still_shows()
    {
        var picture = Assert.IsType<RunWatchFrame.Picture>(RunWatchFrame.Read(200, "image/jpeg", B64("step 1 of 2: https://shop.example/cart"), "2026-12-03T21:30:00Z", Jpeg));
        Assert.Equal("step 1 of 2: https://shop.example/cart", picture.Step);
        Assert.Equal(new DateTimeOffset(2026, 12, 3, 21, 30, 0, TimeSpan.Zero), picture.At);
        Assert.Equal(new RunWatchFrame.Picture(Jpeg, "", null), RunWatchFrame.Read(200, "image/jpeg", null, null, Jpeg));
        // Direction marks in planque's words can't turn the line around.
        Assert.Equal("Typed", Assert.IsType<RunWatchFrame.Picture>(RunWatchFrame.Read(200, "image/jpeg", B64("\u202ETyped"), null, Jpeg)).Step);
        // Words that aren't base64 of UTF-8, or a time that isn't ISO 8601, are left out; the picture still shows.
        Assert.Equal(new RunWatchFrame.Picture(Jpeg, "", null), RunWatchFrame.Read(200, "image/jpeg", "%%%", "yesterday", Jpeg));
    }

    [Fact]
    public void A_watch_never_shows_what_isnt_a_jpeg_holds_one_too_big_and_reads_held_idle_and_ended()
    {
        Assert.Null(RunWatchFrame.Read(200, "image/jpeg", null, null, "<html>"u8.ToArray()));
        Assert.Null(RunWatchFrame.Read(200, "image/png", null, null, Jpeg));
        Assert.Null(RunWatchFrame.Read(200, "text/html", null, null, Jpeg));
        Assert.Equal(new RunWatchFrame.Held("look_too_big", null),
            RunWatchFrame.Read(200, "image/jpeg", null, null, [0xFF, 0xD8, .. new byte[RunWatchFrame.Largest]]));
        Assert.Equal(new RunWatchFrame.Held("look_payment", "Pay"), RunWatchFrame.Read(200, "application/json", null, null, """{"held":"look_payment","step":"Pay"}"""u8.ToArray()));
        Assert.Equal(new RunWatchFrame.Idle(), RunWatchFrame.Read(200, "application/json", null, null, """{"idle":true}"""u8.ToArray()));
        Assert.Equal(new RunWatchFrame.Ended(), RunWatchFrame.Read(200, "application/json", null, null, """{"ended":true}"""u8.ToArray()));
        Assert.Equal(new RunWatchFrame.Ended(), RunWatchFrame.Read(404, null, null, null, []));
        Assert.Null(RunWatchFrame.Read(200, "application/json", null, null, """{"idle":"yes"}"""u8.ToArray()));
        Assert.Null(RunWatchFrame.Read(500, null, null, null, []));
        Assert.Null(RunWatchFrame.Read(302, null, null, null, []));
    }

    /// <summary>A handler that answers each request with what the test gives, and keeps what it was asked.</summary>
    sealed class Answering(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Asked.Add(request);
            var response = answer(request);
            response.RequestMessage ??= request;
            return Task.FromResult(response);
        }
    }

    static HttpResponseMessage Answer(HttpStatusCode status, byte[] body, string? type, params (string Name, string Value)[] headers)
    {
        var response = new HttpResponseMessage(status) { Content = new ByteArrayContent(body) };
        if (type is not null) response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(type);
        foreach (var (name, value) in headers) response.Headers.TryAddWithoutValidation(name, value);
        return response;
    }

    [Fact]
    public async Task A_poll_is_an_unsigned_uncached_get_of_the_links_frame_reading_its_type_step_and_time()
    {
        var handler = new Answering(_ => Answer(HttpStatusCode.OK, Jpeg, "image/jpeg", ("Watch-Step", B64("Reading the results")), ("Watch-At", "2026-12-03T21:30:00Z")));
        using var client = new HttpClient(handler);
        var frame = await RunWatch.FrameAsync(client, Link);
        Assert.Equal(new RunWatchFrame.Picture(Jpeg, "Reading the results", new DateTimeOffset(2026, 12, 3, 21, 30, 0, TimeSpan.Zero)), frame);
        var asked = Assert.Single(handler.Asked);
        Assert.Equal(HttpMethod.Get, asked.Method);
        Assert.Equal(new Uri("https://planque.kiff.dev/browser/watch/tok_1/frame"), asked.RequestUri);
        // No signature and no session: the link's token is the proof.
        Assert.False(asked.Headers.Contains("Planque-Device-Signature"));
        Assert.Null(asked.Headers.Authorization);
        Assert.True(asked.Headers.CacheControl?.NoCache);
        Assert.True(asked.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task A_link_not_planques_is_never_asked_and_ends_the_watch()
    {
        var handler = new Answering(_ => Answer(HttpStatusCode.OK, Jpeg, "image/jpeg"));
        using var client = new HttpClient(handler);
        Assert.Equal(new RunWatchFrame.Ended(), await RunWatch.FrameAsync(client, new Uri("https://evil.example/browser/watch/tok_1")));
        Assert.Equal(new RunWatchFrame.Ended(), await RunWatch.FrameAsync(client, new Uri("https://planque.kiff.dev/browser/view/tok_1")));
        Assert.Empty(handler.Asked);
    }

    [Fact]
    public async Task An_answer_that_isnt_planques_is_a_failed_poll_not_a_frame()
    {
        using var down = new HttpClient(new Answering(_ => Answer(HttpStatusCode.InternalServerError, [], null)));
        Assert.Equal(500, (await Assert.ThrowsAsync<RunWatchUnreadableException>(() => RunWatch.FrameAsync(down, Link))).Status);
        // An answer from another address (a redirect followed) isn't the link's, even a picture.
        using var moved = new HttpClient(new Answering(request => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(Jpeg) { Headers = { ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg") } },
            RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://evil.example/frame"),
        }));
        await Assert.ThrowsAsync<RunWatchUnreadableException>(() => RunWatch.FrameAsync(moved, Link));
        Assert.Equal(En.Get("error.down"), RunWatch.Why(En, new RunWatchUnreadableException(503)));
        Assert.Equal(En.Get("error.offline"), RunWatch.Why(En, new HttpRequestException("no route")));
    }

    /// <summary>A body that counts how much of it was read.</summary>
    sealed class Counted(long length) : Stream
    {
        public long Taken { get; private set; }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = (int)Math.Min(count, length - Taken);
            for (var i = 0; i < n; i++) buffer[offset + i] = Taken + i < 2 ? (byte)(Taken + i == 0 ? 0xFF : 0xD8) : (byte)0;
            Taken += n;
            return n;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => Taken; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task A_picture_too_big_is_held_and_never_read_past_the_most_a_picture_may_weigh()
    {
        var body = new Counted(50L * 1024 * 1024);
        using var client = new HttpClient(new Answering(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(body) { Headers = { ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg") } },
        }));
        Assert.Equal(new RunWatchFrame.Held("look_too_big", null), await RunWatch.FrameAsync(client, Link));
        Assert.True(body.Taken <= RunWatchFrame.Largest + 1, "read " + body.Taken);
    }

    /// <summary>A watch driven by the test: its polls' answers in order, whether the app is in front at each, and each phase shown.</summary>
    sealed class Driven
    {
        public readonly List<RunWatchPhase> Shown = [];
        public int Polls;
        public int Waits;
        public Queue<Func<RunWatchFrame>> Answers = new();
        public Func<int, bool> InFrontAt = _ => true;

        public Task Run((Uri? Link, string? Why) start, CancellationToken cancel = default) =>
            RunWatch.WatchAsync(En, _ => Task.FromResult(start),
                (link, _) =>
                {
                    Polls++;
                    Assert.Equal(Link, link);
                    return Task.FromResult(Answers.Count > 0 ? Answers.Dequeue()() : new RunWatchFrame.Ended());
                },
                () => InFrontAt(Waits), Shown.Add, _ => { Waits++; return Task.CompletedTask; }, cancel);
    }

    static Func<RunWatchFrame> Fails => () => throw new HttpRequestException("no route");
    static Func<RunWatchFrame> Shows(string step) => () => new RunWatchFrame.Picture(Jpeg, step, null);

    [Fact]
    public async Task Nothing_is_fetched_while_the_app_isnt_in_front()
    {
        // Behind another app for the first three waits, then in front: the first poll comes only then.
        var d = new Driven { InFrontAt = waits => waits >= 3 };
        d.Answers.Enqueue(Shows("Looked at the results"));
        await d.Run((Link, null));
        Assert.Equal(2, d.Polls);
        Assert.Equal(4, d.Waits);
        Assert.Equal(new RunWatchPhase.Watching(new RunWatchFrame.Picture(Jpeg, "Looked at the results", null)), d.Shown[2]);
        Assert.False(RunWatch.ShowsPicture(inFront: false));
        Assert.True(RunWatch.ShowsPicture(inFront: true));
    }

    [Fact]
    public async Task A_failed_poll_in_between_keeps_the_last_picture_and_three_in_a_row_say_why()
    {
        var d = new Driven();
        d.Answers = new([Shows("One"), Fails, Fails, Shows("Two"), Fails, Fails, Fails]);
        await d.Run((Link, null));
        Assert.Equal(
            [
                new RunWatchPhase.Starting(), new RunWatchPhase.Watching(null),
                new RunWatchPhase.Watching(new RunWatchFrame.Picture(Jpeg, "One", null)),
                new RunWatchPhase.Watching(new RunWatchFrame.Picture(Jpeg, "Two", null)),
                new RunWatchPhase.Failed(En.Get("error.offline")),
            ],
            d.Shown);
        Assert.Equal(7, d.Polls);
    }

    [Fact]
    public async Task An_ended_link_ends_the_watch_and_a_start_that_failed_says_why()
    {
        var d = new Driven();
        d.Answers = new([() => new RunWatchFrame.Idle(), () => new RunWatchFrame.Ended()]);
        await d.Run((Link, null));
        Assert.Equal([new RunWatchPhase.Starting(), new RunWatchPhase.Watching(null), new RunWatchPhase.Watching(new RunWatchFrame.Idle()), new RunWatchPhase.Ended()], d.Shown);

        var refused = new Driven();
        await refused.Run((null, En.Get("error.not_allowed")));
        Assert.Equal([new RunWatchPhase.Starting(), new RunWatchPhase.Failed(En.Get("error.not_allowed"))], refused.Shown);
        Assert.Equal(0, refused.Polls);

        // Windows Hello closed: nothing was sent, and nothing is said.
        var closed = new Driven();
        await closed.Run((null, null));
        Assert.Equal([new RunWatchPhase.Starting()], closed.Shown);
    }

    [Fact]
    public async Task Closing_the_watch_ends_it_quietly()
    {
        using var cancel = new CancellationTokenSource();
        var shown = new List<RunWatchPhase>();
        var polls = 0;
        await RunWatch.WatchAsync(En, _ => Task.FromResult<(Uri?, string?)>((Link, null)),
            (_, _) => { polls++; return Task.FromResult<RunWatchFrame>(new RunWatchFrame.Idle()); },
            () => true, shown.Add,
            async token =>
            {
                // Closed while it waits after the second poll: the wait ends at once, and nothing more is asked or said.
                if (polls < 2) return;
                cancel.Cancel();
                await Task.Delay(TimeSpan.FromMinutes(1), token);
            }, cancel.Token);
        Assert.Equal(2, polls);
        Assert.DoesNotContain(shown, p => p is RunWatchPhase.Failed or RunWatchPhase.Ended);
    }

    /// <summary>
    /// The client every look goes through follows no redirect and keeps no cookie: a 302 comes back as the answer, and a
    /// <c>Set-Cookie</c> is never sent back. Over loopback, so it's <see cref="RunWatch.NewClient"/>'s own handler that's held to it.
    /// </summary>
    [Fact]
    public async Task The_watchs_client_follows_no_redirect_and_sends_back_no_cookie()
    {
        using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var asked = new List<string>();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var serving = Task.Run(async () =>
        {
            // Loop until the stop token cancels the next accept or read, so the task always ends
            // in OperationCanceledException: a loop test on the token could end it cleanly instead.
            while (true)
            {
                using var conn = await listener.AcceptTcpClientAsync(stop.Token);
                var stream = conn.GetStream();
                var head = new StringBuilder();
                var buffer = new byte[1];
                while (!head.ToString().EndsWith("\r\n\r\n") && await stream.ReadAsync(buffer, stop.Token) == 1)
                    head.Append((char)buffer[0]);
                lock (asked) asked.Add(head.ToString());
                var answer = head.ToString().StartsWith("GET /set ")
                    ? "HTTP/1.1 302 Found\r\nLocation: /next\r\nSet-Cookie: watch=1; Path=/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"
                    : "HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(answer), stop.Token);
            }
        });
        using var client = RunWatch.NewClient("tafs-test");
        using (var first = await client.GetAsync($"http://127.0.0.1:{port}/set", stop.Token))
            Assert.Equal(HttpStatusCode.Found, first.StatusCode);
        using (var second = await client.GetAsync($"http://127.0.0.1:{port}/again", stop.Token))
            Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => serving);
        lock (asked)
        {
            Assert.Equal(2, asked.Count);
            Assert.StartsWith("GET /set ", asked[0]);
            Assert.StartsWith("GET /again ", asked[1]);
            Assert.DoesNotContain("cookie:", asked[1].ToLowerInvariant());
        }
    }
}
