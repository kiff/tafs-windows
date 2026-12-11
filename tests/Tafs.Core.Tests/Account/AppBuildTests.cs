using System.Net;
using System.Text.RegularExpressions;
using Tafs.Core.Account;
using Tafs.Core.Kiff;
using Tafs.Core.Tests.Ci;

namespace Tafs.Core.Tests.Account;

/// <summary>
/// <c>X-Tafs-App: windows/&lt;x.y.z&gt;</c> on every request to tafs cloud, reads included, and on nothing else (docs/voice.md):
/// tafs cloud gives Talk, and a call's voice turns, only to a build at or past the one it names for Windows.
/// </summary>
[Part("account")]
public class AppBuildTests
{
    /// <summary>The request a handler was given, as the server would see it.</summary>
    sealed class Seen : HttpMessageHandler
    {
        public HttpRequestMessage? Last;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Last = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    static string? Sent(Seen seen) => seen.Last!.Headers.TryGetValues(AppBuild.Header, out var v) ? string.Join("|", v) : null;

    [Fact]
    public void Its_value_is_windows_and_the_build_s_three_numbers()
    {
        Assert.Equal("X-Tafs-App", AppBuild.Header);
        Assert.Equal("windows/1.2.14", AppBuild.Value(new Version(1, 2, 14)));
        Assert.Equal("windows/1.2.14", AppBuild.Value(new Version(1, 2, 14, 0)));
        Assert.Equal("windows/1.3.0", AppBuild.Value(new Version(1, 3)));
        Assert.Equal("windows/0.0.0", AppBuild.Value(null));
        // A build tafs cloud compares part by part: four whole numbers at most, dots between them.
        Assert.Matches(@"^windows/[0-9]+\.[0-9]+\.[0-9]+$", AppBuild.Value(new Version(10, 20, 30, 40)));
    }

    [Fact]
    public void It_goes_to_tafs_cloud_s_two_hosts_over_https_and_nowhere_else()
    {
        var v = new Version(1, 2, 14);
        Assert.Equal(("X-Tafs-App", "windows/1.2.14"), AppBuild.SentTo(new Uri(KeptSessions.TafsCloud, "/v1/me/voice"), v));
        Assert.Equal(("X-Tafs-App", "windows/1.2.14"), AppBuild.SentTo(new Uri(KeptSessions.TafsCloud, "/v1/tafs/t1/conversation?spoken_turns=1"), v));
        Assert.NotNull(AppBuild.SentTo(new Uri(KeptSessions.TafsCloudStream, "/v1/tafs/t1/messages/stream"), v));
        Assert.NotNull(AppBuild.SentTo(new Uri("https://CLOUD.tafs.kiff.dev/v1/app/words?lang=fr"), v));
        foreach (var other in new[]
        {
            "https://api.kiff.dev/v1/me", "https://github.com/kiff/tafs-windows/releases", "https://api.github.com/repos/kiff/tafs-windows/releases/latest",
            "https://storage.example/upload", "http://cloud.tafs.kiff.dev/v1/me/voice", "https://cloud.tafs.kiff.dev.example.com/v1/me",
            "https://evil.example/cloud.tafs.kiff.dev", "wss://cloud.tafs.kiff.dev/v1/voice",
            // A host that ends with tafs cloud's is another host.
            "https://notcloud.tafs.kiff.dev/v1/me", "https://x.cloud.tafs.kiff.dev/v1/me",
            "https://x" + KeptSessions.TafsCloudStream.Host + "/v1/tafs/t1/messages/stream",
        })
            Assert.Null(AppBuild.SentTo(new Uri(other), v));
        Assert.Null(AppBuild.SentTo(new Uri("/v1/me/voice", UriKind.Relative), v));
        Assert.Null(AppBuild.SentTo(null, v));
    }

    [Fact]
    public async Task The_handler_puts_it_on_tafs_cloud_s_reads_and_writes_once_and_leaves_every_other_request_alone()
    {
        var seen = new Seen();
        using var client = new HttpClient(AppBuild.Handler(seen, new Version(1, 2, 14))) { BaseAddress = KeptSessions.TafsCloud };

        await client.GetAsync("/v1/me/voice");
        Assert.Equal("windows/1.2.14", Sent(seen));

        using (var post = new HttpRequestMessage(HttpMethod.Post, "/v1/tafs/t1/voice/session"))
        {
            // One set before is replaced, never sent twice.
            post.Headers.TryAddWithoutValidation(AppBuild.Header, "windows/9.9.9");
            await client.SendAsync(post);
        }
        Assert.Equal("windows/1.2.14", Sent(seen));

        await client.GetAsync(new Uri(KeptSessions.TafsCloudStream, "/v1/tafs/t1/messages/stream"));
        Assert.Equal("windows/1.2.14", Sent(seen));

        await client.GetAsync("https://api.kiff.dev/v1/me");
        Assert.Null(Sent(seen));
        await client.GetAsync("https://api.github.com/repos/kiff/tafs-windows/releases/latest");
        Assert.Null(Sent(seen));
    }

    /// <summary>
    /// The handler the app's clients use sends the running app's own three numbers, never none: a release stamped 1.2.14 says
    /// <c>windows/1.2.14</c>, or tafs cloud would read every build as 0.0.0 and give Windows no Talk. Under the test host the
    /// running app is the host itself, so its version is what's expected here.
    /// </summary>
    [Fact]
    public async Task The_app_s_handler_sends_the_running_app_s_own_version()
    {
        var running = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version;
        Assert.NotNull(running);
        var seen = new Seen();
        using var client = new HttpClient(AppBuild.Handler(seen)) { BaseAddress = KeptSessions.TafsCloud };

        await client.GetAsync("/v1/me/voice");

        Assert.Equal("windows/" + Tafs.Core.Home.NewVersions.Three(running).ToString(3), Sent(seen));
    }

    /// <summary>
    /// Every client the app makes is made over the handler, so no request to tafs cloud goes without the header: a client
    /// added later without it fails here. The handler itself sends the header only to tafs cloud.
    /// </summary>
    [Fact]
    public void Every_http_client_in_the_app_is_made_over_the_handler()
    {
        var made = new Regex(@"new\s+HttpClient\b\s*[({]?|HttpClient\s+\w+\s*=\s*new\s*[({]");
        var found = 0;
        foreach (var folder in new[] { Path.Combine(RepoFiles.Root, "src", "Tafs.App"), Path.Combine(RepoFiles.Root, "src", "Tafs.Core") })
            foreach (var file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
                var code = File.ReadAllText(file);
                foreach (Match m in made.Matches(code))
                {
                    found++;
                    // A client made with no parentheses (new HttpClient { … }, or new() { … }) has no handler at all.
                    Assert.False(m.Value.EndsWith('{'), $"{Path.GetFileName(file)}: an HttpClient made without AppBuild.Handler");
                    var args = code.Substring(m.Index + m.Length, Math.Min(200, code.Length - m.Index - m.Length));
                    Assert.True(args.TrimStart().StartsWith("Tafs.Core.Account.AppBuild.Handler(", StringComparison.Ordinal)
                        || args.TrimStart().StartsWith("AppBuild.Handler(", StringComparison.Ordinal),
                        $"{Path.GetFileName(file)}: an HttpClient made without AppBuild.Handler");
                }
            }
        // KiffHttp's five, the served words', the update check's, the file fetch's and a run watch's.
        Assert.True(found >= 9, $"only {found} clients found: the scan no longer sees them");
    }
}
