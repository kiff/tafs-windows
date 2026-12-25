using System.Net;
using Tafs.Core.Account;
using Tafs.Core.Tests.Ci;

namespace Tafs.Core.Tests.Account;

/// <summary>
/// No internet is said when nobody answers, whatever Windows says: never for tafs cloud alone being away, and never late for a
/// line that died while Windows still calls it fine.
/// </summary>
[Part("account")]
public class ReachTests
{
    [Theory]
    // Windows says yes and nothing failed: believed, and nobody is asked.
    [InlineData(true, false, false, false, true, 0)]
    // Windows says no: tafs cloud settles it, as on an office's network that works.
    [InlineData(false, false, true, false, true, 1)]
    [InlineData(false, false, false, true, false, 1)]
    // Windows says yes and a call just failed: tafs cloud back, tafs cloud alone away, or nobody there.
    [InlineData(true, true, true, false, true, 2)]
    [InlineData(true, true, false, true, true, 2)]
    [InlineData(true, true, false, false, false, 2)]
    public async Task Nobody_answering_is_no_internet(bool windows, bool doubted, bool cloud, bool kiff, bool here, int asked)
    {
        var count = 0;
        Task<bool> Answers(bool answer) { count++; return Task.FromResult(answer); }
        Assert.Equal(here, await Reach.HereAsync(windows, doubted, () => Answers(cloud), () => Answers(kiff)));
        Assert.Equal(asked, count);
    }

    sealed class Dead : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) =>
            Task.FromException<HttpResponseMessage>(new HttpRequestException("no line"));
    }

    sealed class Refuses : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway));
    }

    /// <summary>
    /// Only a call to tafs cloud or KIFF that got no answer raises the doubt; its caller still gets the failure. A page that asks
    /// KIFF alone said that it couldn't be read, and nobody noticed the line gone, nor back. The client that asks who answers raises
    /// none: with KIFF alone away it would ask itself without end.
    /// </summary>
    [Fact]
    public async Task A_call_to_our_servers_that_gets_no_answer_raises_the_doubt()
    {
        var said = 0;
        void Heard() => said++;
        AppBuild.NotReached += Heard;
        try
        {
            using var dead = new HttpClient(AppBuild.Handler(new Dead(), new Version(1, 2, 39)));
            await Assert.ThrowsAsync<HttpRequestException>(() => dead.GetAsync("https://example.com/"));
            Assert.Equal(0, said);
            await Assert.ThrowsAsync<HttpRequestException>(() => dead.GetAsync(Tafs.Core.Home.HomeList.Api));
            Assert.Equal(1, said);
            await Assert.ThrowsAsync<HttpRequestException>(() => dead.GetAsync(new Uri(Tafs.Core.SignIn.DeviceSignIn.Api, "/v1/me")));
            Assert.Equal(2, said);
            using var asks = new HttpClient(AppBuild.Handler(new Dead(), tells: false));
            await Assert.ThrowsAsync<HttpRequestException>(() => asks.GetAsync(Tafs.Core.SignIn.DeviceSignIn.Api));
            Assert.Equal(2, said);
            Assert.Contains("AllowAutoRedirect = false }, tells: false)", File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", "Internet.cs")));
            using var refuses = new HttpClient(AppBuild.Handler(new Refuses(), new Version(1, 2, 39)));
            using var answer = await refuses.GetAsync(Tafs.Core.Home.HomeList.Api);
            Assert.Equal((HttpStatusCode.BadGateway, 2), (answer.StatusCode, said));
        }
        finally { AppBuild.NotReached -= Heard; }
    }

    /// <summary>Attack: a message cut off as the line died shown as failed, since Windows still says there's internet. Both chats ask before they say which.</summary>
    [Theory]
    [InlineData("CoachPanel.Chats.cs")]
    [InlineData("TafPage.xaml.cs")]
    public void A_message_that_got_no_answer_asks_before_its_called_failed(string file)
    {
        var code = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Tafs.App", file));
        Assert.Contains("refused is { Status: 0 }", code);
        Assert.Contains("!await Internet.SureAsync()", code);
        Assert.DoesNotContain("&& !Internet.Here && mi", code);
    }
}
