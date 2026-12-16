using System.Text;
using Tafs.Core.NeedsYou;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.NeedsYou;

/// <summary>
/// A held send's three asks to planque, each signed by this device: Open (<c>…/hands/{hand}/view</c>), Send it
/// (<c>…/hands/{hand}/send</c> with the digest its view showed) and Not now (<c>…/hands/{hand}/decline</c>). Only planque's
/// own answer says a send was sent; a view off planque's views, or an answer that isn't a held send's, is never drawn.
/// </summary>
[Part("approvals")]
public class HeldSendAskTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    const string View = """
        {"view":"https://planque.kiff.dev/browser/view/tok_1","expires":"2026-12-16T07:17:17Z","site":"desk.example.com",
         "kind":"send","digest":"sha256:ab12","method":"POST","origin":"https://desk.example.com","to":"desk.example.com",
         "path":"/tickets/42/reply",
         "fields":[{"name":"body","value":"Thanks, it's on its way."},{"name":"api_token","masked":true,"length":32,"last4":"9f3c"},{"name":"","value":"no name"}],
         "query":[{"name":"notify","value":"1"}]}
        """;

    [Fact]
    public void Each_ask_goes_to_its_hand_on_its_grant()
    {
        Assert.Equal("/v1/accounts/ten_1/grants/grt_1/hands/hh_1/view", HeldSendAsk.ViewPath("ten_1", "grt_1", "hh_1"));
        Assert.Equal("/v1/accounts/ten_1/grants/grt_1/hands/hh_1/send", HeldSendAsk.SendPath("ten_1", "grt_1", "hh_1"));
        Assert.Equal("/v1/accounts/ten_1/grants/grt_1/hands/hh_1/decline", HeldSendAsk.DeclinePath("ten_1", "grt_1", "hh_1"));
        // An id is one path part, never more.
        Assert.Equal("/v1/accounts/ten_1/grants/grt_1/hands/hh%2F..%2Fx/view", HeldSendAsk.ViewPath("ten_1", "grt_1", "hh/../x"));
    }

    [Fact]
    public void Open_and_not_now_sign_an_empty_object_and_send_it_signs_the_digest_its_view_showed()
    {
        Assert.Equal("{}", Encoding.UTF8.GetString(HeldSendAsk.Empty));
        Assert.Equal("""{"digest":"sha256:ab12","nonce":"n_1"}""", Encoding.UTF8.GetString(HeldSendAsk.SendBody("sha256:ab12", "n_1")));
    }

    [Fact]
    public void A_held_sends_view_reads_what_it_would_send()
    {
        var (view, gone, why) = HeldSendAsk.ReadView(En, 200, View);
        Assert.False(gone);
        Assert.Null(why);
        Assert.NotNull(view);
        Assert.Equal(new Uri("https://planque.kiff.dev/browser/view/tok_1"), view.View);
        Assert.Equal(("sha256:ab12", "POST", "https://desk.example.com", "desk.example.com", "/tickets/42/reply"),
            (view.Digest, view.Method, view.Origin, view.To, view.Path));
        // A field with no name is left out; a masked one carries its length and last 4, never a value.
        Assert.Equal(2, view.Fields.Count);
        Assert.Equal(new HeldField("body", "Thanks, it's on its way.", false, 0, null), view.Fields[0]);
        Assert.Equal(new HeldField("api_token", null, true, 32, "9f3c"), view.Fields[1]);
        Assert.Equal([new HeldField("notify", "1", false, 0, null)], view.Query);
    }

    [Fact]
    public void A_masked_value_is_never_kept_even_when_sent()
    {
        var (view, _, _) = HeldSendAsk.ReadView(En, 200, View.Replace("\"masked\":true,", "\"masked\":true,\"value\":\"whole-secret\","));
        Assert.Null(view!.Fields[1].Value);
    }

    [Theory]
    // Off planque's own origin, or outside its views: planque down, never opened.
    [InlineData("https://desk.example.com/browser/view/tok_1", "error.down")]
    [InlineData("https://planque.kiff.dev/elsewhere/tok_1", "error.down")]
    [InlineData("http://planque.kiff.dev/browser/view/tok_1", "error.down")]
    public void A_view_off_planques_views_is_never_opened(string address, string key)
    {
        var (view, gone, why) = HeldSendAsk.ReadView(En, 200, View.Replace("https://planque.kiff.dev/browser/view/tok_1", address));
        Assert.Null(view);
        Assert.False(gone);
        Assert.Equal(En.Get(key), why);
    }

    [Theory]
    // Not a held send's view (a "Your turn" step's has no kind), or missing what Send it signs or what the person is asked about.
    [InlineData("\"kind\":\"send\",", "")]
    [InlineData("\"kind\":\"send\",", "\"kind\":\"turn\",")]
    [InlineData("\"digest\":\"sha256:ab12\",", "")]
    [InlineData("\"method\":\"POST\",", "")]
    [InlineData("\"to\":\"desk.example.com\",", "\"to\":\"desk example\",")]
    public void An_answer_that_isnt_a_held_sends_view_is_never_drawn_as_one(string from, string to)
    {
        var (view, gone, why) = HeldSendAsk.ReadView(En, 200, View.Replace(from, to));
        Assert.Null(view);
        Assert.False(gone);
        Assert.Equal(En.Get("error.ours"), why);
    }

    [Fact]
    public void A_digest_longer_than_planque_takes_is_not_read()
    {
        var (view, _, why) = HeldSendAsk.ReadView(En, 200, View.Replace("sha256:ab12", new string('a', 129)));
        Assert.Null(view);
        Assert.Equal(En.Get("error.ours"), why);
    }

    [Fact]
    public void A_send_no_longer_waiting_is_gone_in_planques_words()
    {
        var (view, gone, why) = HeldSendAsk.ReadView(En, 410,
            """{"error":"this send is no longer waiting for you","code":"held_lapsed","title":"Not sent","words":"It lapsed at 07:17 UTC; nothing was sent."}""");
        Assert.Null(view);
        Assert.True(gone);
        Assert.Equal("It lapsed at 07:17 UTC; nothing was sent.", why);
        // Gone with no words: the row goes, with no line.
        Assert.Equal((null, true, null), HeldSendAsk.ReadView(En, 410, """{"error":"this step is no longer waiting for you"}"""));
    }

    [Theory]
    [InlineData(401, "error.youre_signed_out")]
    [InlineData(503, "error.down")]
    [InlineData(0, "error.offline")]
    public void A_view_planque_refused_says_why_plainly(int status, string key)
    {
        var (view, gone, why) = HeldSendAsk.ReadView(En, status, """{"error":"internal detail"}""");
        Assert.Null(view);
        Assert.False(gone);
        Assert.Equal(En.Get(key), why);
    }

    [Fact]
    public void Only_planques_sent_true_says_it_was_sent()
    {
        var sent = HeldSendAsk.ReadSend(En, 200, """{"sent":true,"title":"Sent to desk.example.com","words":"It went exactly as held."}""");
        Assert.Equal((HeldSendEnd.Sent, "Sent to desk.example.com", "It went exactly as held."), (sent.End, sent.Title, sent.Words));
        // A 200 that doesn't say sent: true isn't a send: never "sent" on the app's guess.
        Assert.Equal(HeldSendEnd.Unknown, HeldSendAsk.ReadSend(En, 200, """{"ok":true}""").End);
        Assert.Equal(HeldSendEnd.Unknown, HeldSendAsk.ReadSend(En, 200, "not json").End);
        Assert.Equal(HeldSendEnd.Unknown, HeldSendAsk.ReadSend(En, 200, """{"sent":"true"}""").End);
    }

    [Fact]
    public void A_send_planque_didnt_make_says_why_in_planques_words()
    {
        var notSent = HeldSendAsk.ReadSend(En, 409, """{"sent":false,"code":"held_moved","title":"Not sent","words":"The page changed, so nothing was sent."}""");
        Assert.Equal((HeldSendEnd.NotSent, "Not sent", "The page changed, so nothing was sent."), (notSent.End, notSent.Title, notSent.Words));
        // sent: false with no words: the plain line for a 409.
        var plain = HeldSendAsk.ReadSend(En, 409, """{"sent":false,"code":"held_gone"}""");
        Assert.Equal((HeldSendEnd.NotSent, null, En.Get("error.changed")), (plain.End, plain.Title, plain.Words));
        Assert.Equal(HeldSendEnd.Gone, HeldSendAsk.ReadSend(En, 410, """{"error":"this send is already answered"}""").End);
    }

    [Fact]
    public void A_send_whose_answer_was_lost_is_unknown_never_not_sent()
    {
        // No answer, or planque down: it may have gone. The next read of Home says which.
        Assert.Equal(HeldSendEnd.Unknown, HeldSendAsk.ReadSend(En, 0, "").End);
        Assert.Equal(HeldSendEnd.Unknown, HeldSendAsk.ReadSend(En, 502, "").End);
        Assert.Equal(En.Get("error.offline"), HeldSendAsk.ReadSend(En, 0, "").Words);
    }

    [Theory]
    [InlineData("""{"error":"the page couldn't be checked, so nothing was sent; try again in a moment"}""")]
    [InlineData("""{"error":"this send can be sent only from its view"}""")]
    [InlineData("""{"sent":"false","words":"not planque's final word"}""")]
    [InlineData("conflict")]
    public void A_409_that_doesnt_say_sent_false_is_not_yet_and_the_send_still_waits(string body)
    {
        // planque's {error} alone: nothing went, and the send still waits for its view. Never read as final.
        var a = HeldSendAsk.ReadSend(En, 409, body);
        Assert.Equal((HeldSendEnd.NotYet, null, En.Get("error.down")), (a.End, a.Title, a.Words));
    }

    [Theory]
    [InlineData(200, """{"sent":true,"title":"Sent","words":"It went exactly as held."}""", HeldSendEnd.Sent, false, false)]
    [InlineData(409, """{"sent":false,"code":"held_moved","words":"The page changed."}""", HeldSendEnd.NotSent, false, false)]
    [InlineData(410, """{"error":"this send is already answered"}""", HeldSendEnd.Gone, false, false)]
    [InlineData(409, """{"error":"the page couldn't be checked, so nothing was sent; try again in a moment"}""", HeldSendEnd.NotYet, true, true)]
    [InlineData(0, "", HeldSendEnd.Unknown, true, false)]
    [InlineData(502, "", HeldSendEnd.Unknown, true, false)]
    public void A_row_stays_while_the_send_may_still_wait_and_is_sent_again_only_when_nothing_went(int status, string body, HeldSendEnd end, bool stays, bool again)
    {
        var a = HeldSendAsk.ReadSend(En, status, body);
        Assert.Equal((end, stays, again), (a.End, a.Stays, a.CanSendAgain));
    }
}
