using System.Text.Json;
using Tafs.Core.Coach;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// A card of a kind this app can't draw, as Android's UnknownCard (tafs#3607) and the Mac's: kept and said while it waits, with
/// its answer-by when it carries expires; left out once answered; a card whose type is empty still doesn't read.
/// </summary>
[Part("coach")]
public class OtherDeviceCardTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static CoachThread Thread(string card, string answer = "", string messages = "") => CoachThread.Read(JsonDocument.Parse($$"""
        {"messages": [{"at": "2026-12-05T16:00:00Z", "from": "taf", "text": "One more thing.", "session": "s1"}{{messages}}],
         "components": [{"at": "2026-12-05T16:00:05Z", "session": "s1", "run": "r1", "component": {{card}}{{answer}}}]}
        """).RootElement)!;

    const string Unknown = """{"type": "install_from_mars", "id": "x1", "waits": "owner"}""";

    [Fact]
    public void A_kind_this_app_does_not_know_is_kept_and_drawn_while_it_waits()
    {
        var thread = Thread(Unknown);
        var shown = Assert.Single(thread.Shown);

        Assert.False(shown.Card.Known);
        // The app's own kinds don't list it, yet the thread draws it.
        Assert.Contains(thread.Drawn("questions", "notice"), i => i.Card == shown);
        var lines = OtherDeviceCard.Of(En, thread, shown, TimeZoneInfo.Utc);
        Assert.Equal(new OtherDeviceLines(En.Get("coach.card_other_device"), null), lines);
        Assert.Contains("newer tafs", lines!.Text);
    }

    [Fact]
    public void Its_answer_by_is_its_expires_in_the_account_s_zone_and_a_time_that_does_not_read_is_none()
    {
        var thread = Thread("""{"type": "install_from_mars", "id": "x1", "expires": "2026-12-05T16:10:00Z"}""");
        var paris = TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris");

        var now = new DateTimeOffset(2026, 12, 5, 16, 0, 0, TimeSpan.Zero);
        Assert.Equal(En.Get("needs_you.answer_by", ("time", "17:10")), OtherDeviceCard.Of(En, thread, thread.Shown[0], paris, now)!.By);
        // Two days ahead, its day too: a time alone would read as today.
        var later = Thread("""{"type": "install_from_mars", "id": "x1", "expires": "2026-12-07T16:10:00Z"}""");
        Assert.Equal(En.Get("needs_you.answer_by", ("time", "Mon, Dec 7 17:10")), OtherDeviceCard.Of(En, later, later.Shown[0], paris, now)!.By);

        var bad = Thread("""{"type": "install_from_mars", "id": "x1", "expires": "soon"}""");
        Assert.Null(OtherDeviceCard.Of(En, bad, Assert.Single(bad.Shown), paris)!.By);
    }

    [Fact]
    public void Once_answered_it_is_left_out()
    {
        var recorded = Thread(Unknown, """, "answer": {"state": "answered", "words": "Approved"}""");
        Assert.Null(OtherDeviceCard.Of(En, recorded, recorded.Shown[0], TimeZoneInfo.Utc));
        Assert.DoesNotContain(recorded.Drawn("questions"), i => i.Card is not null);
    }

    [Fact]
    public void A_sent_reply_never_answers_it_only_the_recorded_answer_does()
    {
        // This app reads a sent "[<kind> <id>] …" only for the kinds it knows, so only the answer tafs cloud records on the card
        // (the phone's, say) leaves it out, as on Android.
        const string sent = """, {"at": "2026-12-05T16:00:30Z", "from": "owner", "text": "[install_from_mars x1] Approved", "session": "s1"}""";
        var waiting = Thread(Unknown, messages: sent);
        Assert.NotNull(OtherDeviceCard.Of(En, waiting, waiting.Shown[0], TimeZoneInfo.Utc));
        Assert.Contains(waiting.Drawn("questions"), i => i.Card == waiting.Shown[0]);

        var recorded = Thread(Unknown, """, "answer": {"state": "answered", "words": "Approved"}""", sent);
        Assert.Null(OtherDeviceCard.Of(En, recorded, recorded.Shown[0], TimeZoneInfo.Utc));
    }

    [Fact]
    public void It_never_drives_the_needs_you_bar()
    {
        // Kept and said in the thread, but only the kinds that ask are what the bar waits on.
        var thread = Thread(Unknown);
        Assert.Equal("owner", thread.Shown[0].Card.Waits);
        Assert.Null(CoachShape.Waiting(thread, []));
    }

    [Fact]
    public void An_empty_type_or_no_id_does_not_read_and_the_thread_still_does()
    {
        Assert.Empty(Thread("""{"type": "", "id": "x1"}""").Shown);
        Assert.Empty(Thread("""{"type": "install_from_mars"}""").Shown);
        Assert.Single(Thread("""{"type": "", "id": "x1"}""").Messages);
    }

    [Fact]
    public void A_kind_this_app_knows_is_never_said_this_way()
    {
        var thread = Thread("""{"type": "questions", "id": "q1", "questions": []}""");

        Assert.True(thread.Shown[0].Card.Known);
        Assert.Null(OtherDeviceCard.Of(En, thread, thread.Shown[0], TimeZoneInfo.Utc));
        Assert.DoesNotContain(thread.Drawn("notice"), i => i.Card is not null);
    }
}
