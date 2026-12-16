using System.Text.Json;
using Tafs.Core.NeedsYou;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>
/// Needs you's held sends (tafs cloud's <c>held_sends</c>, runtime/src/cloud/hands.ts <c>heldSendsOf</c>): a send planque's
/// hosted browser held and handed to the person, to send from its view exactly as held, or not; or one it couldn't show,
/// said once with OK. Read leniently, one at a time: a malformed one is left out, never drawn, and never takes the others.
/// </summary>
[Part("approvals")]
public class HeldSendTests
{
    static JsonElement Home(string held) => JsonDocument.Parse("{\"held_sends\":" + held + "}").RootElement;

    const string Send = """
        {"grant":"grt_1","hand":"hh_1","kind":"send","to":"desk.example.com","site":"desk.example.com",
         "since":"2026-12-16T07:07:17Z","expires":"2026-12-16T07:17:17Z","taf":{"id":"taf_1","name":"Desk replies"},
         "words":{"title":"Send to desk.example.com?","line":"Your taf's reply waits for you.","until":"Until 08:17","open":"Open","not_now":"Not now"}}
        """;
    const string NotShown = """
        {"grant":"grt_1","hand":"hn_2","kind":"send_not_shown","to":"desk.example.com","site":"desk.example.com",
         "since":"2026-12-16T07:08:00Z","expires":"2026-12-16T07:18:00Z","taf":{"id":"taf_1","name":"Desk replies"},
         "words":{"title":"A send to desk.example.com wasn't made","line":"It couldn't be shown to you.","ok":"OK"}}
        """;

    [Fact]
    public void A_held_send_and_a_notice_read_with_their_own_words()
    {
        var got = HeldSends.Read(Home("[" + Send + "," + NotShown + "]"));
        Assert.Equal(2, got.Count);
        var send = got[0];
        Assert.Equal(("grt_1", "hh_1", HeldSendKind.Send, "desk.example.com"), (send.Grant, send.Hand, send.Kind, send.To));
        Assert.Equal(("taf_1", "Desk replies"), (send.TafId, send.TafName));
        Assert.Equal(("Send to desk.example.com?", "Open", "Not now", (string?)null), (send.Words.Title, send.Words.Open, send.Words.NotNow, send.Words.Ok));
        Assert.True(send.CanSend);
        var notice = got[1];
        Assert.Equal((HeldSendKind.NotShown, "OK", (string?)null), (notice.Kind, notice.Words.Ok, notice.Words.Open));
        Assert.False(notice.CanSend);
    }

    [Fact]
    public void None_null_or_not_a_list_is_none()
    {
        Assert.Empty(HeldSends.Read(JsonDocument.Parse("{}").RootElement));
        Assert.Empty(HeldSends.Read(Home("null")));
        Assert.Empty(HeldSends.Read(Home("{}")));
        Assert.Empty(HeldSends.Read(JsonDocument.Parse("[]").RootElement));
    }

    /// <summary>Each malformed one is left out alone; the good one beside it stays.</summary>
    [Theory]
    [InlineData("\"kind\":\"send\"", "\"kind\":\"turn\"")]
    [InlineData("\"kind\":\"send\"", "\"kind\":\"something_new\"")]
    [InlineData("\"grant\":\"grt_1\",", "")]
    [InlineData("\"hand\":\"hh_1\"", "\"hand\":\"hh 1/../x\"")]
    [InlineData("\"to\":\"desk.example.com\"", "\"to\":\"https://desk.example.com/path\"")]
    [InlineData("\"to\":\"desk.example.com\"", "\"to\":\"\"")]
    [InlineData("\"open\":\"Open\",", "")]
    [InlineData("\"title\":\"Send to desk.example.com?\",", "")]
    [InlineData("\"taf\":{\"id\":\"taf_1\",\"name\":\"Desk replies\"},", "")]
    public void A_malformed_send_is_left_out(string field, string replaced)
    {
        Assert.Contains(field, Send);
        var bad = Send.Replace(field, replaced);
        var got = HeldSends.Read(Home("[" + bad + "," + NotShown + "]"));
        Assert.Equal(["hn_2"], got.Select(h => h.Hand));
    }

    /// <summary>A notice has OK alone: one with no OK is left out, never drawn with Open.</summary>
    [Fact]
    public void A_notice_without_its_OK_is_left_out()
    {
        Assert.Empty(HeldSends.Read(Home("[" + NotShown.Replace(",\"ok\":\"OK\"", "") + "]")));
    }

    /// <summary>Oldest first, and at most twenty: a hand lapses in ten minutes, so more is something gone wrong.</summary>
    [Fact]
    public void Oldest_first_and_at_most_twenty()
    {
        var many = Enumerable.Range(0, 25).Select(i => Send.Replace("\"hh_1\"", $"\"hh_{i}\"").Replace("07:07:17Z", $"07:{30 - i:00}:00Z"));
        var got = HeldSends.Read(Home("[" + string.Join(",", many) + "]"));
        Assert.Equal(20, got.Count);
        Assert.Equal(got.OrderBy(h => h.Since, StringComparer.Ordinal).Select(h => h.Hand), got.Select(h => h.Hand));
    }
}
