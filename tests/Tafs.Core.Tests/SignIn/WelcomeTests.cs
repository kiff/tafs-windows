using System.Text.Json;
using Tafs.Core.Contracts;
using Tafs.Core.SignIn;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;

namespace Tafs.Core.Tests.SignIn;

/// <summary>The first-run welcome, once per person, as tafs cloud pins it in contracts/welcome.json.</summary>
[Part("pairing")]
public class WelcomeTests
{
    static CloudRead Read(string json) => CloudRead.Of(JsonDocument.Parse(json).RootElement.Clone());

    [Fact]
    public void It_shows_until_the_person_s_first_Let_s_go_and_never_on_a_later_sign_in()
    {
        var cases = ContractFile.Cases(SharedFiles.Contract("welcome.json"));
        Assert.All(cases, c => Assert.Equal(Welcome.Path, c.Path));
        var asked = cases.Where(c => c.Method == "GET").ToList();
        Assert.Equal(4, asked.Count);
        // A person who hasn't seen it, then three later sign-ins on any device, after Let's go: what they've read about their
        // fingerprint since, and their first Card yes, are other pages', and never bring the welcome back.
        Assert.True(Welcome.Shows(CloudRead.Of(asked[0].Body)));
        Assert.All(asked.Skip(1), c => Assert.False(Welcome.Shows(CloudRead.Of(c.Body))));
        // The first Card's page, from the same answer: until KIFF has told tafs cloud of their first Card yes, and not after.
        Assert.All(asked.Take(3), c => Assert.True(Welcome.FirstCardShows(CloudRead.Of(c.Body))));
        Assert.False(Welcome.FirstCardShows(CloudRead.Of(asked[3].Body)));
        Assert.All(cases.Where(c => c.Method == "POST"), c => Assert.False(Welcome.Shows(CloudRead.Of(c.Body))));
    }

    [Fact]
    public void Anything_but_show_true_draws_no_welcome()
    {
        // An older tafs cloud (404), a read that failed, and the store missing (show false) all draw none.
        Assert.False(Welcome.Shows(new CloudRead(null, "tafs cloud answered 404", 404)));
        Assert.False(Welcome.Shows(new CloudRead(null, "unreached")));
        Assert.False(Welcome.Shows(Read("""{"welcome":{"show":false}}""")));
        Assert.False(Welcome.Shows(Read("""{"welcome":{}}""")));
        Assert.False(Welcome.Shows(Read("""{"welcome":{"show":"true"}}""")));
        Assert.False(Welcome.Shows(Read("""{"show":true}""")));
        Assert.False(Welcome.Shows(Read("[]")));
        Assert.True(Welcome.Shows(Read("""{"welcome":{"show":true,"later":1}}""")));
        Assert.Equal("{}", System.Text.Encoding.UTF8.GetString(Welcome.SeenBody));
    }

    // Planted: CloudRead.Answered taking any status's JSON body as the answer lets a refusal that carries show true draw the
    // welcome; welcome.json's refusals carry only an error, so only this case tells them apart.
    [Theory]
    [InlineData(404)]
    [InlineData(500)]
    [InlineData(503)]
    public void A_refusal_never_draws_the_welcome_whatever_its_body_says(int status)
    {
        var w = Tafs.Core.Words.WordBook.Load(SharedFiles.Strings, "en");
        var read = CloudRead.Answered(w, status, """{"welcome":{"show":true}}""");
        Assert.Equal(status, read.Status);
        Assert.Equal(Welcome.Next.App, Welcome.Decide(read, sameSession: true));
        Assert.Equal(Welcome.Next.Celebrate, Welcome.Decide(CloudRead.Answered(w, 200, """{"welcome":{"show":true}}"""), sameSession: true));
        // A 2xx whose body isn't JSON is a refusal too, never a welcome.
        Assert.Equal(Welcome.Next.App, Welcome.Decide(CloudRead.Answered(w, 200, "<html>"), sameSession: true));
    }

    // Planted: CloudRead.Answered reading any 2xx as a 200, or Shows not checking the status. welcome.json's rule says only a
    // 200 shows it; tafs cloud doesn't answer this read with another 2xx, so the file has no such case.
    [Theory]
    [InlineData(201)]
    [InlineData(202)]
    [InlineData(299)]
    public void Only_a_200_draws_the_welcome_not_another_2xx(int status)
    {
        var w = Tafs.Core.Words.WordBook.Load(SharedFiles.Strings, "en");
        var read = CloudRead.Answered(w, status, """{"welcome":{"show":true}}""");
        Assert.Equal(status, read.Status);
        Assert.NotNull(read.Answer);
        Assert.Equal(Welcome.Next.App, Welcome.Decide(read, sameSession: true));
    }

    // Planted: Shows without its check that "welcome" is an object reads TryGetProperty on a true, a string, an array or a
    // null, which throws, so the sign-in screen's read fails instead of drawing no welcome.
    [Theory]
    [InlineData("""{"welcome":true}""")]
    [InlineData("""{"welcome":"show"}""")]
    [InlineData("""{"welcome":[{"show":true}]}""")]
    [InlineData("""{"welcome":null}""")]
    [InlineData("""{"welcome":1}""")]
    public void A_welcome_that_is_not_an_object_draws_none_and_never_throws(string answer)
    {
        Assert.False(Welcome.Shows(Read(answer)));
        Assert.Equal(Welcome.Next.App, Welcome.Decide(Read(answer), sameSession: true));
    }

    [Fact]
    public void After_the_read_the_first_pages_the_app_or_nothing_for_a_later_session()
    {
        var shows = Read("""{"welcome":{"show":true}}""");
        var seen = Read("""{"welcome":{"show":false,"seen_at":"2026-12-06T21:00:00.000Z"}}""");
        Assert.Equal(Welcome.Next.Celebrate, Welcome.Decide(shows, sameSession: true));
        Assert.Equal(Welcome.Next.App, Welcome.Decide(seen, sameSession: true));
        // Past Welcome.Wait, or timed out: no read, so the app opens rather than the sign-in screen staying up.
        Assert.Equal(Welcome.Next.App, Welcome.Decide(null, sameSession: true));
        Assert.Equal(Welcome.Next.App, Welcome.Decide(new CloudRead(null, "unreached"), sameSession: true));
        // Answered after a sign-out or another sign-in: the window is left as that session has it, even on show: true.
        Assert.Equal(Welcome.Next.Nothing, Welcome.Decide(shows, sameSession: false));
        Assert.Equal(Welcome.Next.Nothing, Welcome.Decide(null, sameSession: false));
    }

    [Fact]
    public void The_sign_in_screen_waits_at_most_1_5_s_so_the_first_pages_come_within_2_s_or_not_at_all()
    {
        // Android's WELCOME_WAIT_MS is 1 500: a slow answer past it opens the app, and the welcome is asked again next time.
        Assert.Equal(TimeSpan.FromMilliseconds(1500), Welcome.Wait);
        Assert.True(Welcome.Wait < TimeSpan.FromSeconds(2));
    }
}
