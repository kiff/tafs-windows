using System.Text;
using System.Text.Json;
using Tafs.Core.Kiff;

namespace Tafs.Core.Tests.Kiff;

/// <summary>A request that ran out, sent on to another of the person's own phones by their pick (KIFF's <c>other_phones</c>, <c>other_phone</c>).</summary>
[Part("pairing")]
public class OtherPhonesTests
{
    const string Path = "/v1/me/card-exceptions/exc_1/approve-once";
    const string Two = """[{"id":"dev_2","name":"Pixel 9","added_at":"2026-12-28T13:15:00.482913Z","new":true},{"id":"dev_1","name":"OPPO A78","added_at":"2026-11-02T08:00:00Z"}]""";

    static Asked Read(string status, string phones = Two) =>
        Asked.Read(Encoding.UTF8.GetBytes($$"""{"id":"ask_1","status":"{{status}}","expires_at":"2026-12-28T20:40:40Z","phone_name":"OPPO A78","other_phones":{{phones}}}"""))!;

    /// <summary>Its rows, in KIFF's order, each with its day and whether it's new; and only for a request that ran out.</summary>
    [Fact]
    public void They_are_listed_as_KIFF_lists_them_for_a_request_that_ran_out()
    {
        Assert.Equal(new OtherPhone[]
        {
            new("dev_2", "Pixel 9", new DateTimeOffset(2026, 12, 28, 13, 15, 0, TimeSpan.Zero).AddTicks(4829130), true),
            new("dev_1", "OPPO A78", new(2026, 11, 2, 8, 0, 0, TimeSpan.Zero), false),
        }, Read("expired").Others);
        foreach (var other in new[] { "open", "done", "declined", "cancelled", "acting", "stale", "something" }) Assert.Empty(Read(other).Others);
    }

    /// <summary>A row its person couldn't tell from another isn't offered, and the rest are; KIFF says "new" of a new one alone, and leaves it out of the rest.</summary>
    [Theory]
    [InlineData("""[]""", "")]
    [InlineData("""null""", "")]
    [InlineData("""{"id":"dev_1"}""", "")]
    [InlineData("""["dev_1", 3, null]""", "")]
    [InlineData("""[{"name":"Pixel","added_at":"2026-12-28T13:15:00Z","new":false}]""", "")]
    [InlineData("""[{"id":"a/b","name":"Pixel","added_at":"2026-12-28T13:15:00Z","new":false}]""", "")]
    [InlineData("""[{"id":"dev_1","name":"  ","added_at":"2026-12-28T13:15:00Z","new":false}]""", "")]
    [InlineData("""[{"id":"dev_1","name":"Pixel","added_at":"yesterday","new":false}]""", "")]
    [InlineData("""[{"id":"dev_1","name":"Pixel","added_at":"2026-12-28T13:15:00Z"}]""", "dev_1")]
    [InlineData("""[{"id":"dev_1","name":"Pixel","added_at":"2026-12-28T13:15:00Z","new":true}]""", "dev_1 new")]
    [InlineData("""[{"id":"dev_1","name":"Pixel","added_at":"2026-12-28T13:15:00Z","new":"no"}]""", "dev_1 new")]
    [InlineData("""[{"id":"dev_1","name":"A","added_at":"2026-12-28T13:15:00Z","new":false},{"id":"dev_1","name":"B","added_at":"2026-12-28T13:15:00Z","new":false},{"name":"C"}]""", "dev_1")]
    public void Each_is_read_by_itself(string phones, string rows) =>
        Assert.Equal(rows, string.Join(", ", Read("expired", phones).Others.Select(o => o.Id + (o.New ? " new" : ""))));

    /// <summary>The same request, byte for byte, with the one that ran out and the phone that was picked beside it.</summary>
    [Fact]
    public void The_same_request_goes_to_the_phone_that_was_picked()
    {
        var ranOut = Read("expired");
        var (first, again) = (Ask.Of(AskService.Kiff, "POST", Path, [])!, Ask.Of(AskService.Kiff, "POST", Path, [], (ranOut, ranOut.Others[1]))!);
        using var one = JsonDocument.Parse(first.Body);
        using var two = JsonDocument.Parse(again.Body);
        foreach (var part in new[] { "method", "url", "body" })
            Assert.Equal(one.RootElement.GetProperty(part).GetRawText(), two.RootElement.GetProperty(part).GetRawText());
        Assert.False(one.RootElement.TryGetProperty("other_phone", out _));
        Assert.Equal("""{"ask":"ask_1","phone":"dev_1"}""", two.RootElement.GetProperty("other_phone").GetRawText());
        Assert.Equal(4, two.RootElement.EnumerateObject().Count());
    }

    /// <summary>Nothing goes to a phone that KIFF didn't list for that very request, nor for one that got a No or is still open.</summary>
    [Fact]
    public void Nothing_goes_to_a_phone_that_wasnt_listed_for_it()
    {
        var ranOut = Read("expired");
        var phone = ranOut.Others[1];
        Assert.Null(Ask.Of(AskService.Kiff, "POST", Path, [], (ranOut, phone with { Id = "dev_9" })));
        foreach (var other in new[] { AskStatus.Declined, AskStatus.Open, AskStatus.Cancelled, AskStatus.Done, AskStatus.Unclear })
            Assert.Null(Ask.Of(AskService.Kiff, "POST", Path, [], (ranOut with { Status = other }, phone)));
    }

    /// <summary>That no phone was told, and that nobody knows, are two answers: a computer says the first and nothing of the second.</summary>
    [Theory]
    [InlineData(""", "told":false""", false)]
    [InlineData(""", "told":true""", true)]
    [InlineData("", null)]
    [InlineData(""", "told":null""", null)]
    [InlineData(""", "told":0""", null)]
    public void No_phone_was_told_isnt_nothing_known(string told, bool? said) =>
        Assert.Equal(said, Asked.Read(Encoding.UTF8.GetBytes("{\"id\":\"ask_1\",\"status\":\"open\",\"expires_at\":\"2026-12-28T20:40:40Z\"" + told + "}"))!.Told);
}
