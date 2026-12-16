using System.Net;
using System.Text.RegularExpressions;
using Tafs.Core.Account;
using Tafs.Core.Kiff;
using Tafs.Core.SignIn;
using Tafs.Core.Tests.Ci;

namespace Tafs.Core.Tests.Account;

/// <summary>
/// A fresh W3C <c>traceparent</c> on each request to our own hosts (KIFF's API and tafs cloud's two hosts, over https), in
/// work's <c>design/what-may-be-logged.md</c> shape, and none to any other host. <c>tracestate</c> and <c>baggage</c> go
/// nowhere, and the header is never logged or put in a URL.
/// </summary>
[Part("account")]
public class TraceParentTests
{
    static readonly Regex Shape = new("^00-[0-9a-f]{32}-[0-9a-f]{16}-01$");

    /// <summary>The request a handler was given, as the server would see it.</summary>
    sealed class Seen : HttpMessageHandler, TraceParent.IFollowsNoRedirect
    {
        public HttpRequestMessage? Last;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Last = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    /// <summary>Sees the request and answers it itself, before the handler it hands on to (one that follows redirects).</summary>
    sealed class SeenBefore(HttpMessageHandler next) : DelegatingHandler(next)
    {
        public HttpRequestMessage? Last;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Last = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    /// <summary>A handler this code doesn't know (as a WinHttpHandler would be): whether it follows redirects isn't known.</summary>
    sealed class Unknown : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
    }

    /// <summary>A handler that hands on, with nothing to hand on to yet.</summary>
    sealed class Empty : DelegatingHandler;

    static string[] Values(HttpRequestMessage request, string name) =>
        request.Headers.TryGetValues(name, out var v) ? v.ToArray() : [];

    static readonly Uri[] Ours =
    [
        new(DeviceSignIn.Api, "/v1/me"),
        new(KeptSessions.TafsCloud, "/v1/tafs/t1/conversation"),
        new(KeptSessions.TafsCloudStream, "/v1/tafs/t1/messages/stream"),
        new("https://API.kiff.dev/v1/me"),
    ];

    static readonly Uri[] NotOurs =
    [
        new("https://api.github.com/repos/kiff/tafs-windows/releases/latest"),
        new("https://github.com/kiff/tafs-windows/releases"),
        new("https://storage.example/upload"),
        new(PlanqueProof.Api, "/v1/connections"),
        new("http://cloud.tafs.kiff.dev/v1/me"),
        new("http://api.kiff.dev/v1/me"),
        new("https://api.kiff.dev:8443/v1/me"),
        new("https://someone@api.kiff.dev/v1/me"),
        new("https://notapi.kiff.dev/v1/me"),
        new("https://cloud.tafs.kiff.dev.example.com/v1/me"),
        new("https://x.cloud.tafs.kiff.dev/v1/me"),
        new("https://evil.example/api.kiff.dev"),
    ];

    [Fact]
    public void A_new_one_is_the_w3c_shape_with_neither_id_all_zeros_and_is_never_the_same_twice()
    {
        Assert.Equal("traceparent", TraceParent.Header);
        var made = new HashSet<string>();
        var traces = new HashSet<string>();
        for (var i = 0; i < 2000; i++)
        {
            var value = TraceParent.New();
            Assert.Matches(Shape, value);
            var parts = value.Split('-');
            Assert.NotEqual(new string('0', 32), parts[1]);
            Assert.NotEqual(new string('0', 16), parts[2]);
            Assert.True(made.Add(value), "a header made twice");
            Assert.True(traces.Add(parts[1]), "a trace id made twice");
        }
    }

    [Fact]
    public void An_id_that_comes_out_all_zeros_is_drawn_again()
    {
        var draws = 0;
        // Each id's first draw is all zeros, the next is all 0xab.
        void Fill(Span<byte> bytes)
        {
            bytes.Fill(draws++ % 2 == 0 ? (byte)0 : (byte)0xab);
        }

        var value = TraceParent.New(Fill);

        Assert.Equal($"00-{string.Concat(Enumerable.Repeat("ab", 16))}-{string.Concat(Enumerable.Repeat("ab", 8))}-01", value);
        Assert.Equal(4, draws);
    }

    [Fact]
    public void It_is_lowercase_hex_of_exactly_the_bytes_drawn()
    {
        byte next = 0;
        void Fill(Span<byte> bytes)
        {
            for (var i = 0; i < bytes.Length; i++) bytes[i] = (byte)(0xf0 + next++);
        }

        Assert.Equal("00-f0f1f2f3f4f5f6f7f8f9fafbfcfdfeff-0001020304050607-01", TraceParent.New(Fill));
    }

    [Fact]
    public async Task Each_request_to_our_own_hosts_carries_a_fresh_one_once()
    {
        var seen = new Seen();
        using var client = new HttpClient(AppBuild.Handler(seen, new Version(1, 2, 23)));
        var sent = new HashSet<string>();
        foreach (var url in Ours)
            for (var i = 0; i < 3; i++)
            {
                await client.GetAsync(url);
                var values = Values(seen.Last!, TraceParent.Header);
                Assert.Single(values);
                Assert.Matches(Shape, values[0]);
                Assert.True(sent.Add(values[0]), $"{url.Host}: the same header on two requests");
                // Never in the URL.
                Assert.DoesNotContain(values[0].Split('-')[1], seen.Last!.RequestUri!.AbsoluteUri);
            }

        // A write carries one too.
        using var post = new HttpRequestMessage(HttpMethod.Post, new Uri(KeptSessions.TafsCloud, "/v1/tafs/t1/messages")) { Content = new StringContent("{}") };
        await client.SendAsync(post);
        Assert.Matches(Shape, Assert.Single(Values(seen.Last!, TraceParent.Header)));
    }

    [Fact]
    public async Task One_set_before_and_any_tracestate_or_baggage_never_go_to_our_hosts()
    {
        var seen = new Seen();
        using var client = new HttpClient(AppBuild.Handler(seen, new Version(1, 2, 23)));
        const string Before = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";
        foreach (var url in Ours)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation(TraceParent.Header, Before);
            request.Headers.TryAddWithoutValidation("tracestate", "vendor=abc");
            request.Headers.TryAddWithoutValidation("baggage", "user=someone");
            await client.SendAsync(request);

            var value = Assert.Single(Values(seen.Last!, TraceParent.Header));
            Assert.NotEqual(Before, value);
            Assert.Matches(Shape, value);
            Assert.Empty(Values(seen.Last!, "tracestate"));
            Assert.Empty(Values(seen.Last!, "baggage"));
        }
    }

    [Fact]
    public async Task No_other_host_gets_one_nor_a_tracestate_or_baggage_set_before()
    {
        var seen = new Seen();
        using var client = new HttpClient(AppBuild.Handler(seen, new Version(1, 2, 23)));
        foreach (var url in NotOurs)
        {
            Assert.False(TraceParent.GoesTo(url), url.AbsoluteUri);
            await client.GetAsync(url);
            Assert.Empty(Values(seen.Last!, TraceParent.Header));

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation(TraceParent.Header, "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01");
            request.Headers.TryAddWithoutValidation("tracestate", "vendor=abc");
            request.Headers.TryAddWithoutValidation("baggage", "user=someone");
            await client.SendAsync(request);
            Assert.Empty(Values(seen.Last!, TraceParent.Header));
            Assert.Empty(Values(seen.Last!, "tracestate"));
            Assert.Empty(Values(seen.Last!, "baggage"));
        }
        Assert.False(TraceParent.GoesTo(null));
        foreach (var url in Ours) Assert.True(TraceParent.GoesTo(url), url.AbsoluteUri);
    }

    /// <summary>
    /// A redirect keeps a request's headers, so a handler that follows redirects by itself could take the trace to a host
    /// that isn't ours: over one, or over a handler that hands on to one, nothing carries a trace.
    /// </summary>
    [Fact]
    public async Task Over_a_handler_that_follows_redirects_no_request_carries_one()
    {
        Assert.False(TraceParent.MayCarryOver(new HttpClientHandler()));
        Assert.False(TraceParent.MayCarryOver(new SocketsHttpHandler()));
        Assert.True(TraceParent.MayCarryOver(new HttpClientHandler { AllowAutoRedirect = false }));
        Assert.True(TraceParent.MayCarryOver(new SocketsHttpHandler { AllowAutoRedirect = false }));
        Assert.True(TraceParent.MayCarryOver(new Seen()));
        // A handler it doesn't know, or one with nothing to hand on to yet, fails closed.
        Assert.False(TraceParent.MayCarryOver(new Unknown()));
        Assert.False(TraceParent.MayCarryOver(new SeenBefore(new Unknown())));
        Assert.False(TraceParent.MayCarryOver(new Empty()));
        Assert.False(TraceParent.MayCarryOver(null));
        var unknown = new SeenBefore(new Unknown());
        using (var client = new HttpClient(AppBuild.Handler(unknown, new Version(1, 2, 23))))
        {
            await client.GetAsync(Ours[0]);
            Assert.Empty(Values(unknown.Last!, TraceParent.Header));
        }

        var following = new SeenBefore(new HttpClientHandler());
        Assert.False(TraceParent.MayCarryOver(following));
        using (var client = new HttpClient(AppBuild.Handler(following, new Version(1, 2, 23))))
            foreach (var url in Ours)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.TryAddWithoutValidation(TraceParent.Header, "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01");
                await client.SendAsync(request);
                Assert.Empty(Values(following.Last!, TraceParent.Header));
                // The app's own header still goes to tafs cloud.
                if (AppBuild.SentTo(url, null) is not null) Assert.NotEmpty(Values(following.Last!, AppBuild.Header));
            }

        var notFollowing = new SeenBefore(new HttpClientHandler { AllowAutoRedirect = false });
        using (var client = new HttpClient(AppBuild.Handler(notFollowing, new Version(1, 2, 23))))
        {
            await client.GetAsync(Ours[0]);
            Assert.Matches(Shape, Assert.Single(Values(notFollowing.Last!, TraceParent.Header)));
        }
    }

    /// <summary>
    /// The app's clients to KIFF and tafs cloud follow no redirect, so they carry the trace; a client that goes there and
    /// follows redirects would silently send none.
    /// </summary>
    [Fact]
    public void The_app_s_clients_to_kiff_and_tafs_cloud_follow_no_redirect()
    {
        var code = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", "KiffHttp.cs"));
        foreach (var name in new[] { "Client", "Patient", "Streaming" })
        {
            var line = Regex.Match(code, $@"static readonly HttpClient {name} = new\(.*$", RegexOptions.Multiline);
            Assert.True(line.Success, $"KiffHttp.{name} not found");
            Assert.Contains("AllowAutoRedirect = false", line.Value);
        }
        var words = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", "ServedWordsAsk.cs"));
        Assert.Matches(@"HttpClient Client = new\(.*AllowAutoRedirect = false", words);
    }

    /// <summary>
    /// Never logged, never in a URL: only the handler makes or reads the header, so no line, query or body can hold it.
    /// </summary>
    [Fact]
    public void Only_the_handler_makes_or_reads_it()
    {
        var uses = new Regex(@"TraceParent\.(New|Header|Put|NeverPassedOn)\b|""traceparent""|""tracestate""|""baggage""", RegexOptions.IgnoreCase);
        var found = new List<string>();
        foreach (var folder in new[] { Path.Combine(RepoFiles.Root, "src", "Tafs.App"), Path.Combine(RepoFiles.Root, "src", "Tafs.Core") })
            foreach (var file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
                if (uses.IsMatch(File.ReadAllText(file))) found.Add(Path.GetFileName(file));
            }
        Assert.Equal(["AppBuild.cs", "TraceParent.cs"], found.Order().ToArray());
    }
}
