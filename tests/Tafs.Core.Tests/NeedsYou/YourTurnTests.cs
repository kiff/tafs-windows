using System.Text.Json;
using Tafs.Core.NeedsYou;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>
/// Needs you's "Your turn" steps (tafs cloud's <c>your_turns</c>, runtime/src/cloud/hands.ts <c>handsOf</c>): a step a taf
/// handed its owner in the hosted browser, done in planque's live view. Read leniently, one at a time: one that can't be
/// read, or has no words to draw, is left out, never drawn, and never takes the others.
/// </summary>
[Part("approvals")]
public class YourTurnTests
{
    static JsonElement Home(string turns) => JsonDocument.Parse("{\"your_turns\":" + turns + "}").RootElement;

    const string Turn = """
        {"grant":"grt_1","hand":"hh_1","site":"shop.example.com","ask":"Pick the delivery slot.",
         "since":"2026-12-16T07:07:17Z","expires":"2026-12-16T07:17:17Z","taf":{"id":"taf_1","name":"Orders"},
         "words":{"title":"Your turn on shop.example.com","ask":"Your taf asks: “Pick the delivery slot.”","until":"Until 08:17","open":"Open","not_now":"Not now"}}
        """;
    const string Other = """
        {"grant":"grt_2","hand":"hh_2","site":"desk.example.com","ask":"Solve the check.",
         "since":"2026-12-16T07:05:00Z","expires":"2026-12-16T07:15:00Z","taf":{"id":"taf_2","name":"Desk"},
         "words":{"title":"Your turn on desk.example.com","ask":"Your taf asks: “Solve the check.”","until":"Until 08:15","open":"Open","not_now":"Not now"}}
        """;

    [Fact]
    public void A_turn_reads_in_tafs_clouds_words_oldest_first()
    {
        var got = YourTurns.Read(Home("[" + Turn + "," + Other + "]"));
        Assert.Equal(["hh_2", "hh_1"], got.Select(t => t.Hand));
        var turn = got[1];
        Assert.Equal(("grt_1", "hh_1", "shop.example.com", "taf_1", "Orders"), (turn.Grant, turn.Hand, turn.Site, turn.TafId, turn.TafName));
        Assert.Equal(new YourTurnWords("Your turn on shop.example.com", "Your taf asks: “Pick the delivery slot.”", "Until 08:17", "Open", "Not now"), turn.Words);
    }

    [Fact]
    public void None_null_or_not_a_list_is_none()
    {
        Assert.Empty(YourTurns.Read(JsonDocument.Parse("{}").RootElement));
        Assert.Empty(YourTurns.Read(Home("null")));
        Assert.Empty(YourTurns.Read(Home("{}")));
        Assert.Empty(YourTurns.Read(JsonDocument.Parse("[]").RootElement));
    }

    /// <summary>As Android reads them: no grant, hand, title, Open or Not now is left out; so is an id that isn't one path part.</summary>
    [Theory]
    [InlineData("\"grant\":\"grt_1\",", "")]
    [InlineData("\"hand\":\"hh_1\"", "\"hand\":\"hh 1/../x\"")]
    [InlineData("\"title\":\"Your turn on shop.example.com\",", "\"title\":\"  \",")]
    [InlineData("\"open\":\"Open\",", "")]
    [InlineData(",\"not_now\":\"Not now\"", "")]
    [InlineData("\"taf\":{\"id\":\"taf_1\",\"name\":\"Orders\"},", "")]
    [InlineData("\"words\":{", "\"wordz\":{")]
    public void A_turn_with_no_words_to_draw_is_left_out(string field, string replaced)
    {
        Assert.Contains(field, Turn);
        var got = YourTurns.Read(Home("[" + Turn.Replace(field, replaced) + "," + Other + "]"));
        Assert.Equal(["hh_2"], got.Select(t => t.Hand));
    }

    [Fact]
    public void Oldest_first_and_at_most_twenty()
    {
        var many = Enumerable.Range(0, 25).Select(i => Turn.Replace("\"hh_1\"", $"\"hh_{i}\"").Replace("07:07:17Z", $"07:{30 - i:00}:00Z"));
        var got = YourTurns.Read(Home("[" + string.Join(",", many) + "]"));
        Assert.Equal(20, got.Count);
        Assert.Equal(got.OrderBy(t => t.Since, StringComparer.Ordinal).Select(t => t.Hand), got.Select(t => t.Hand));
    }

    /// <summary>Open and Not now go to the same planque hand asks as a held send's, each signed by this device.</summary>
    [Fact]
    public void Open_and_not_now_ask_planque_for_the_hand_on_its_grant()
    {
        var turn = YourTurns.Read(Home("[" + Turn + "]"))[0];
        Assert.Equal("/v1/accounts/ten_1/grants/grt_1/hands/hh_1/view", HeldSendAsk.ViewPath("ten_1", turn.Grant, turn.Hand));
        Assert.Equal("/v1/accounts/ten_1/grants/grt_1/hands/hh_1/decline", HeldSendAsk.DeclinePath("ten_1", turn.Grant, turn.Hand));
    }

    /// <summary>
    /// A turn's view is planque's live view, answered as a sign-in's is ({view, expires, site, words}): opened only on
    /// planque's own views.
    /// </summary>
    [Fact]
    public void A_turns_view_opens_only_on_planques_views()
    {
        var en = WordBook.Load(SharedFiles.Strings, "en");
        var (view, why) = YourTurns.ReadView(en, 200, """{"view":"https://planque.kiff.dev/browser/view/tok_1","expires":"2026-12-16T07:17:17Z","site":"shop.example.com","words":"Pick the delivery slot."}""");
        Assert.Null(why);
        Assert.Equal(new Uri("https://planque.kiff.dev/browser/view/tok_1"), view!.View);
        var (off, offWhy) = YourTurns.ReadView(en, 200, """{"view":"https://shop.example.com/browser/view/tok_1"}""");
        Assert.Null(off);
        Assert.Equal(en.Get("error.down"), offWhy);
    }

    /// <summary>410: the step no longer waits (done, put off or lapsed): it leaves the list with no line, as on Android.</summary>
    [Fact]
    public void A_turn_no_longer_waiting_is_gone()
    {
        var en = WordBook.Load(SharedFiles.Strings, "en");
        Assert.True(YourTurns.Gone(410));
        Assert.False(YourTurns.Gone(409));
        Assert.False(YourTurns.Gone(200));
        Assert.Equal((null, (string?)null), YourTurns.ReadView(en, 410, """{"error":"this step is no longer waiting for you"}"""));
    }
}
