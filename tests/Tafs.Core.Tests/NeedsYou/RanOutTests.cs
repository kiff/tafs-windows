using System.Text.Json;
using Tafs.Core.NeedsYou;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>A question that ran out, in Needs you, on tafs cloud's own answer (contracts/home-ran-out.json).</summary>
[Part("approvals")]
public class RanOutTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");
    static JsonElement Json(string s) => JsonDocument.Parse(s).RootElement.Clone();
    static JsonElement Served => JsonDocument.Parse(File.ReadAllText(SharedFiles.Contract("home-ran-out.json"))).RootElement.GetProperty("answer").Clone();

    [Fact]
    public void Each_row_says_what_was_asked_and_that_nothing_was_done()
    {
        var read = RanOuts.Read(Served);
        Assert.False(read.Unread);
        Assert.Equal(["exc_2", "exc_1"], read.Rows.Select(r => r.Id));
        var now = new DateTimeOffset(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);
        var paid = RanOuts.Lines(En, read.Rows[0], now, TimeZoneInfo.Utc);
        Assert.Equal(("Not answered in time", "Refund a payment · €120.00", "Rae", "Order 1042, the wrong size", "Nothing was paid."),
            (paid.Label, paid.Title, paid.TafName, paid.About, paid.Nothing));
        Assert.StartsWith("Asked ", paid.Times);
        Assert.Contains("28", paid.Times);
        Assert.EndsWith(" · Ran out 08:00", paid.Times);
        // No sum held: none drawn, and none made up.
        var done = RanOuts.Lines(En, read.Rows[1], now, TimeZoneInfo.Utc);
        Assert.Equal(("Create an event", (string?)null, "Nothing was done."), (done.Title, done.About, done.Nothing));
        Assert.Equal(("Do it now", "Leave it"), (done.DoItNow, done.LeaveIt));
    }

    /// <summary>Attack: one taf's chat draws another taf's question that ran out.</summary>
    [Fact]
    public void A_tafs_chat_has_its_own_and_no_other()
    {
        static RanOut One(string id, string taf) => new(id, taf, taf, "Send it", null, null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, false);
        var all = new RanOuts([One("h1", "rae"), One("h2", "bo"), One("h3", "rae")], false);
        Assert.Equal(["h1", "h3"], all.Of("rae").Select(r => r.Id));
        Assert.Empty(all.Of("ana"));
        Assert.Empty(RanOuts.None.Of("rae"));
    }

    [Fact]
    public void One_that_doesnt_read_is_left_out_alone_and_unread_is_never_none()
    {
        const string good = """{"id":"exc_1","taf":{"id":"t","name":"Rae"},"title":"Create an event","asked":"2026-10-29T01:00:00.000Z","ran_out":"2026-10-29T02:00:00.000Z","nothing":"NOTHING"}""";
        string One(string nothing) => good.Replace("NOTHING", nothing);
        foreach (var bad in new[] { "7", "{}", One("done").Replace("Create an event", " "), One("done").Replace("Rae", "\\u202e"), One("done").Replace("2026-10-29T02:00:00.000Z", "soon") })
        {
            var read = RanOuts.Read(Json($$"""{"ran_out":[{{bad}},{{One("done")}},{{One("done")}}]}"""));
            Assert.Equal(["exc_1"], read.Rows.Select(r => r.Id));
        }
        // A word this app doesn't know keeps the row: that nothing was done is true of any of them.
        Assert.False(Assert.Single(RanOuts.Read(Json($$"""{"ran_out":[{{One("sent")}}]}""")).Rows).Money);
        Assert.Equal((0, true), (RanOuts.Read(Json("""{"ran_out_unread":true}""")).Rows.Count, RanOuts.Read(Json("""{"ran_out_unread":true}""")).Unread));
        foreach (var home in new[] { "{}", """{"ran_out":{"x":1},"ran_out_unread":"yes"}""" })
            Assert.Equal((0, false), (RanOuts.Read(Json(home)).Rows.Count, RanOuts.Read(Json(home)).Unread));
    }

    /// <summary>Attack: a refusal that isn't "over" takes a question away that still stands, and says nothing.</summary>
    [Fact]
    public void Only_over_ends_the_question_and_any_other_refusal_leaves_it()
    {
        Assert.True(RanOuts.Over(new(Json("""{"session":"s9","run":"r9"}"""), Status: 200)));
        Assert.True(RanOuts.Over(new(Json("""{"left":true}"""), Status: 200)));
        Assert.True(RanOuts.Over(new(null, "This question isn't waiting any more.", 409, "ran_out_over", "This question isn't waiting any more.")));
        Assert.False(RanOuts.Over(new(null, "Rae waits for its Start.", 409, "waits_for_start")));
        Assert.False(RanOuts.Over(new(null, "No internet.", 0)));
        Assert.False(RanOuts.Over(new(null, "Not allowed.", 403)));
        var r = RanOuts.Read(Served).Rows[0];
        Assert.Equal("/v1/tafs/taf-aaaa0000000000000000/holds/exc_2/again", RanOuts.Path(r, RanOutPress.DoItNow));
        Assert.Equal("/v1/tafs/taf-aaaa0000000000000000/holds/exc_2/leave", RanOuts.Path(r, RanOutPress.LeaveIt));
    }
}
