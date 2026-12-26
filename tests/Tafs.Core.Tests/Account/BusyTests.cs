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

    [Fact]
    public void Each_wait_is_twice_the_last_up_to_two_minutes_with_some_chance_or_as_the_server_said()
    {
        Assert.Equal([10, 20, 40, 80, 120, 120], Enumerable.Range(1, 6).Select(n => (int)Busy.Wait(n, null, 0).TotalSeconds));
        Assert.Equal(15, Busy.Wait(1, null, 1).TotalSeconds);
        Assert.Equal(120, Busy.Wait(500, null, 0).TotalSeconds);
        // The server's own wait wins where it's longer, and only there.
        Assert.Equal(300, Busy.Wait(1, TimeSpan.FromSeconds(300), 0).TotalSeconds);
        Assert.Equal(20, Busy.Wait(2, TimeSpan.FromSeconds(1), 0).TotalSeconds);
        Assert.Equal(10, Busy.Wait(1, TimeSpan.FromSeconds(-5), 0).TotalSeconds);
    }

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
