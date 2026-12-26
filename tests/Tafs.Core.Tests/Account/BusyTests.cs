using System.Net;
using Tafs.Core.Account;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Words;
using Tafs.Core.Tests.Strings;

namespace Tafs.Core.Tests.Account;

/// <summary>A server that says it's busy is left alone: for longer each time, by every page, and never by an act.</summary>
[Part("account")]
public class BusyTests
{
    sealed class Server : HttpMessageHandler
    {
        public Func<HttpResponseMessage> Says = () => new(HttpStatusCode.OK) { Content = new StringContent("{}") };
        public readonly List<string> Asked = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken cancel)
        {
            Asked.Add($"{r.Method} {r.RequestUri!.AbsolutePath}");
            return Task.FromResult(Says());
        }
    }

    static HttpResponseMessage TooMany(string body = "") => new(HttpStatusCode.TooManyRequests) { Content = new StringContent(body) };
    static readonly Uri Kiff = Tafs.Core.SignIn.DeviceSignIn.Api;

    /// <summary>What every app does, from the shared cases: each busy answer's wait, said and never the page it came with.</summary>
    [Fact]
    public async Task Each_wait_is_the_one_every_app_waits()
    {
        var shared = Shared();
        var en = WordBook.Load(SharedFiles.Strings, "en");
        Assert.Equal(shared.GetProperty("wait_first").GetDouble(), Busy.First.TotalSeconds);
        Assert.Equal(shared.GetProperty("wait_at_most").GetDouble(), Busy.Longest.TotalSeconds);
        Assert.Equal(Busy.More, shared.GetProperty("chance_up_to").GetDouble());
        // Never longer, with all of the chance on top.
        Assert.Equal(shared.GetProperty("never_longer").GetDouble(), Busy.NeverLonger.TotalSeconds);
        foreach (var said in new[] { 500, 600, 3600 }) Assert.Equal(Busy.NeverLonger, Busy.Wait(1, TimeSpan.FromSeconds(said), 1));
        Assert.NotEmpty(shared.GetProperty("reads").EnumerateArray());
        foreach (var one in shared.GetProperty("reads").EnumerateArray())
        {
            var clock = DateTimeOffset.Parse("2026-12-26T00:00:00Z");
            var waits = new List<TimeSpan>();
            var busy = new Busy(() => clock, () => 0, t => { waits.Add(t); return new TaskCompletionSource().Task; });
            var server = new Server();
            using var app = new HttpClient(new AppBuild.Carrier(server, () => new Version(1, 2, 43), System.Security.Cryptography.RandomNumberGenerator.Fill, busy: busy));
            foreach (var answer in one.GetProperty("answers").EnumerateArray())
            {
                var (status, body) = (answer.GetProperty("status").GetInt32(), answer.TryGetProperty("body", out var b) ? b.GetString()! : "");
                server.Says = () =>
                {
                    var said = new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body) };
                    if (answer.TryGetProperty("retry_after", out var after)) said.Headers.RetryAfter = new(TimeSpan.FromSeconds(after.GetInt32()));
                    return said;
                };
                var (asked, told) = (server.Asked.Count, waits.Count);
                using (await app.GetAsync(new Uri(Kiff, "/v1/me"))) { }
                Assert.Equal(asked + 1, server.Asked.Count);
                if (!answer.TryGetProperty("wait", out var wait)) { Assert.Equal(told, waits.Count); continue; }
                Assert.Equal((one.GetProperty("name").GetString(), wait.GetDouble()), (one.GetProperty("name").GetString(), waits[^1].TotalSeconds));
                Assert.Equal(en.Get(shared.GetProperty("says").GetString()!), CloudRead.Refused(en, status, body).Why);
                clock += waits[^1];
            }
        }
        // The chance is added on top, and nothing the server says makes a wait shorter, or endless.
        Assert.Equal(15, Busy.Wait(1, null, 1).TotalSeconds);
        Assert.Equal(120, Busy.Wait(500, null, 0).TotalSeconds);
        Assert.Equal(10, Busy.Wait(1, TimeSpan.FromSeconds(-5), 0).TotalSeconds);
    }

    /// <summary>
    /// Attack: a server asks for sixty days, or for a day in the year 9999. The first outlasts the timer, so nothing was ever asked
    /// again; the second threw in the look itself. Each look is told "busy", and the wait is one the timer takes.
    /// </summary>
    [Fact]
    public async Task A_wait_that_never_ends_is_cut_and_ends()
    {
        foreach (var after in new System.Net.Http.Headers.RetryConditionHeaderValue[]
            { new(TimeSpan.FromDays(60)), new(TimeSpan.FromSeconds(int.MaxValue)), new(new DateTimeOffset(9999, 12, 31, 0, 0, 0, TimeSpan.Zero)) })
        {
            Task? timer = null;
            using var stop = new CancellationTokenSource();
            var busy = new Busy(() => DateTimeOffset.UtcNow, () => 1, t => timer = Task.Delay(t, stop.Token));
            var server = new Server { Says = () => { var a = TooMany(); a.Headers.RetryAfter = after; return a; } };
            using var app = new HttpClient(new AppBuild.Carrier(server, () => new Version(1, 2, 44), System.Security.Cryptography.RandomNumberGenerator.Fill, busy: busy));
            using (var answer = await app.GetAsync(new Uri(Kiff, "/v1/me"))) Assert.Equal(HttpStatusCode.TooManyRequests, answer.StatusCode);
            Assert.True(busy.Holds(Kiff.Host));
            Assert.False(timer!.IsCompleted);
            stop.Cancel();
        }
        Assert.Equal(Busy.NeverLonger, Busy.Wait(1, TimeSpan.FromDays(60), 0));
    }

    /// <summary>What a person does goes once, and is never sent again by the app; a refusal of one thing isn't a busy server.</summary>
    [Fact]
    public async Task An_act_is_sent_once_and_a_refusal_with_its_own_reason_isnt_busy()
    {
        var shared = Shared();
        foreach (var act in shared.GetProperty("acts").EnumerateArray())
        {
            Assert.False(act.GetProperty("sent_again").GetBoolean());
            var ends = new List<TaskCompletionSource>();
            var busy = new Busy(() => DateTimeOffset.UnixEpoch, () => 0, _ => { ends.Add(new()); return ends[^1].Task; });
            var server = new Server { Says = () => TooMany() };
            using var app = new HttpClient(new AppBuild.Carrier(server, () => new Version(1, 2, 43), System.Security.Cryptography.RandomNumberGenerator.Fill, busy: busy));
            using var sent = new HttpRequestMessage(new(act.GetProperty("method").GetString()!), new Uri(Kiff, act.GetProperty("path").GetString()!.Replace("{", "").Replace("}", "")));
            using (await app.SendAsync(sent)) { }
            ends.ForEach(e => e.SetResult());
            Assert.Single(server.Asked);
        }
        Assert.NotEmpty(shared.GetProperty("not_this").EnumerateArray());
        foreach (var not in shared.GetProperty("not_this").EnumerateArray())
            Assert.False(Busy.IsFrontDoors(not.GetProperty("status").GetInt32(), not.GetProperty("body").GetRawText()), not.GetProperty("name").GetString());
    }

    static System.Text.Json.JsonElement Shared() =>
        System.Text.Json.JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract(Path.Combine("flows", "busy.json")))).RootElement;

    /// <summary>
    /// Attack: a page asks again as it draws its own failure, some fifteen times a second, and a busy server is kept busy by it. While it
    /// waits, not one look goes out, whichever page asks; what a person sends does.
    /// </summary>
    [Fact]
    public async Task While_it_waits_no_look_goes_out_and_an_act_still_does()
    {
        var clock = DateTimeOffset.Parse("2026-12-26T00:00:00Z");
        var ends = new List<(TimeSpan After, TaskCompletionSource Done)>();
        var busy = new Busy(() => clock, () => 0, t => { var d = new TaskCompletionSource(); ends.Add((t, d)); return d.Task; });
        var over = 0;
        busy.Over += () => over++;
        var server = new Server { Says = () => TooMany("""{"message":"Too Many Requests"}""") };
        using var app = new HttpClient(new AppBuild.Carrier(server, () => new Version(1, 2, 43), System.Security.Cryptography.RandomNumberGenerator.Fill, busy: busy));

        using (var first = await app.GetAsync(new Uri(Kiff, "/v1/me")))
            Assert.Equal("""{"message":"Too Many Requests"}""", await first.Content.ReadAsStringAsync());
        for (var i = 0; i < 100; i++)
        {
            using var held = await app.GetAsync(new Uri(Kiff, "/v1/other"));
            Assert.Equal(HttpStatusCode.TooManyRequests, held.StatusCode);
        }
        Assert.Equal(["GET /v1/me"], server.Asked);
        // Another server of ours isn't the busy one, and what a person sends always goes.
        using (await app.GetAsync(new Uri(Tafs.Core.Home.HomeList.Api, "/v1/tafs"))) { }
        using (await app.PostAsync(new Uri(Kiff, "/v1/answer"), new StringContent("{}"))) { }
        Assert.Equal(["GET /v1/me", "GET /v1/tafs", "POST /v1/answer"], server.Asked);
        // The act was refused too, inside the wait: told once, so one wait for each server.
        Assert.Equal([10d, 10d], ends.Select(e => e.After.TotalSeconds));

        // Over: said once for each, and the next look goes; still busy, it waits twice as long.
        clock += TimeSpan.FromSeconds(10);
        ends[0].Done.SetResult();
        Assert.Equal(1, over);
        using (await app.GetAsync(new Uri(Kiff, "/v1/me"))) { }
        Assert.Equal(20, ends[^1].After.TotalSeconds);
        // It answers: the next time begins at the first again.
        clock += TimeSpan.FromSeconds(20);
        server.Says = () => new(HttpStatusCode.OK) { Content = new StringContent("{}") };
        using (await app.GetAsync(new Uri(Kiff, "/v1/me"))) { }
        server.Says = () => TooMany();
        using (await app.GetAsync(new Uri(Kiff, "/v1/me"))) { }
        Assert.Equal(10, ends[^1].After.TotalSeconds);
    }

    /// <summary>A refusal of one thing is no busy server: KIFF names it in "error", tafs cloud in a code or words.</summary>
    [Theory]
    [InlineData(429, "", true)]
    [InlineData(429, "Too Many Requests", true)]
    [InlineData(429, """{"message":"Too Many Requests"}""", true)]
    [InlineData(429, """{"error":"asks_stale"}""", false)]
    [InlineData(429, """{"code":"knock_limit"}""", false)]
    [InlineData(429, """{"words":"Too many reports today."}""", false)]
    [InlineData(503, "", false)]
    public void Only_the_front_doors_own_answer_counts(int status, string body, bool busy) => Assert.Equal(busy, Busy.IsFrontDoors(status, body));

    [Fact]
    public async Task A_person_reads_that_its_busy_and_only_reads_go_again_by_themselves()
    {
        var en = WordBook.Load(SharedFiles.Strings, "en");
        Assert.Equal(en.Get("error.busy"), CloudRead.Refused(en, 429, "").Why);
        Assert.Equal("Too many reports today.", CloudRead.Refused(en, 429, """{"words":"Too many reports today."}""").Why);
        var missed = new MissedReads();
        await missed.Noting((string _) => Task.FromResult(CloudRead.Refused(en, 429, """{"words":"Too many reports today."}""")))("/v1/tafs");
        Assert.False(missed.Again(internet: true));
        await missed.Noting((string _) => Task.FromResult(CloudRead.Refused(en, 429, "")))("/v1/tafs");
        Assert.True(missed.Again(internet: true));
        string Source(string f) => File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", f)).ReplaceLineEndings("\n");
        Assert.Contains("Busy.Ours.Over += () => DispatcherQueue.TryEnqueue(ReadWhatWasnt);", Source("MainWindow.xaml.cs"));
        var waiting = Source("MainWindow.Waiting.cs");
        var reads = waiting[waiting.IndexOf("void ReadWhatWasnt()", StringComparison.Ordinal)..waiting.IndexOf("async void OnInternet()", StringComparison.Ordinal)];
        Assert.Contains("(Pages.Content as TafPage)?.ReadAgain();", reads);
        Assert.DoesNotContain("App.Boxes", reads);
        Assert.DoesNotContain("Send", reads);
    }
}
