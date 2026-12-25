using System.Text;
using System.Text.Json;
using Tafs.Core.Coach;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Coach;

/// <summary>
/// Coach's app-event card (approvals in Coach), as Android's AppEventCard: drawn only from the live dial's stop it names, while
/// the dial's live version is the card's; answered approved or declined, as tafs cloud takes it.
/// </summary>
[Part("coach")]
public class AppEventCardTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static TafKnob Dial(int version = 4, string state = "needed") => TafKnob.Read(JsonDocument.Parse($$$"""
        {"version": {{{version}}},
         "wakes": [
           {"id": "trg_sched_1", "kind": "schedule", "label": "Every day at 09:00", "words": "", "on": true},
           {"id": "trg_event_1", "kind": "app_event", "label": "HubSpot · new deal", "words": "When a deal is made", "on": false, "ok": "approve",
            "grant": "grt_1", "approval": {"state": "{{{state}}}", "grant": "grt_1", "event": "deal.created", "config": {"pipeline": "sales"} } }],
         "results": [], "setting": {"wakes": []}}
        """).RootElement)!;

    static CoachThread Thread(string card, string answer = "") => CoachThread.Read(JsonDocument.Parse($$"""
        {"messages": [{"at": "2026-12-05T16:00:00Z", "from": "taf", "text": "It's live.", "session": "s1"}],
         "components": [{"at": "2026-12-05T16:00:05Z", "session": "s1", "run": "r1", "component": {{card}}{{answer}}}]}
        """).RootElement)!;

    const string Card = """{"type": "app_event", "id": "ev1", "taf_id": "taf_deals", "version": 4, "trigger": "trg_event_1"}""";

    [Fact]
    public void The_card_reads_with_its_taf_version_and_stop()
    {
        var card = Assert.Single(Thread(Card).Shown).Card;

        Assert.Equal(("app_event", "ev1", "taf_deals", 4, "trg_event_1"), (card.Kind, card.Id, card.TafId, card.Version, card.Trigger));
    }

    [Fact]
    public void A_trigger_that_is_not_text_leaves_the_card_out()
    {
        Assert.Empty(Thread("""{"type": "app_event", "id": "ev1", "taf_id": "taf_deals", "version": 4, "trigger": 7}""").Shown);
    }

    [Fact]
    public void It_is_drawn_from_the_live_dial_s_stop_it_names()
    {
        var card = Assert.Single(Thread(Card).Shown).Card;

        var stop = AppEventCard.Stop(Dial(), card);

        Assert.Equal(("trg_event_1", "HubSpot · new deal", "When a deal is made"), (stop!.Id, stop.Label, stop.Words));
        Assert.True(KnobEvent.Asks(stop));
    }

    /// <summary>A newer dial, no version, no stop, or a stop that isn't an app event: nothing to approve from this card.</summary>
    [Fact]
    public void Anything_but_the_live_version_s_app_event_approves_nothing()
    {
        CoachCard Of(string json) => Assert.Single(Thread(json).Shown).Card;

        Assert.Null(AppEventCard.Stop(Dial(version: 5), Of(Card)));
        Assert.Null(AppEventCard.Stop(Dial(), Of("""{"type": "app_event", "id": "ev1", "taf_id": "taf_deals", "trigger": "trg_event_1"}""")));
        Assert.Null(AppEventCard.Stop(Dial(), Of("""{"type": "app_event", "id": "ev1", "taf_id": "taf_deals", "version": 4}""")));
        Assert.Null(AppEventCard.Stop(Dial(), Of("""{"type": "app_event", "id": "ev1", "taf_id": "taf_deals", "version": 4, "trigger": "trg_event_9"}""")));
        Assert.Null(AppEventCard.Stop(Dial(), Of("""{"type": "app_event", "id": "ev1", "taf_id": "taf_deals", "version": 4, "trigger": "trg_sched_1"}""")));
        Assert.Null(AppEventCard.Stop(Dial(), Of("""{"type": "knob", "id": "ev1", "taf_id": "taf_deals", "version": 4, "trigger": "trg_event_1"}""")));
    }

    [Fact]
    public void Approved_already_it_asks_nothing()
    {
        var stop = AppEventCard.Stop(Dial(state: "approved"), Assert.Single(Thread(Card).Shown).Card);

        Assert.False(KnobEvent.Asks(stop!));
    }

    [Fact]
    public void Its_answer_is_approved_or_declined_and_nothing_else()
    {
        var shown = Assert.Single(Thread(Card).Shown);
        string? Answer(string text) => CoachChat.AnswerRequest("taf-coach", shown, text) is { } r
            ? JsonDocument.Parse(r.Body).RootElement.GetProperty("answer").GetString() : null;

        var (path, body) = CoachChat.AnswerRequest("taf-coach", shown, AppEventCard.Approved)!.Value;
        Assert.Equal("/v1/tafs/taf-coach/components/ev1/answer", path);
        Assert.Equal("""{"answer":"approved","session":"s1"}""", Encoding.UTF8.GetString(body));
        Assert.Equal("declined", Answer(AppEventCard.Declined));
        foreach (var text in new[] { "", "Approved", "approve", "not now", "already approved", "failed: no" })
            Assert.Null(Answer(text));
    }

    [Fact]
    public void Answered_it_reads_as_one_line_in_the_person_s_language()
    {
        string? Outcome(string answer) => AppEventCard.Outcome(En, Thread(Card, answer), "ev1");

        Assert.Null(Outcome(""));
        Assert.Equal("Approved", Outcome(""", "answer": {"state": "answered", "words": "approved"}"""));
        Assert.Equal("Declined", Outcome(""", "answer": {"state": "answered", "words": "declined"}"""));
        Assert.Equal("Approved", Outcome(""", "answer": {"state": "answered", "words": "Genehmigt", "answer": "approved"}"""));
        Assert.Equal("Later, please", Outcome(""", "answer": {"state": "answered", "words": "Later, please"}"""));
    }

    [Fact]
    public void Where_this_pc_cant_approve_its_manager_reads_where_on_the_phone_and_nobody_else_is_told_so()
    {
        Assert.Equal("This is done on your phone, in Coach.", AppEventCard.OnPhone(En, manages: true, Tafs.Core.Kiff.HeldAskScreen.InCoach));
        Assert.Equal("This is done on your phone, in Setup.", AppEventCard.OnPhone(En, manages: true, "taf.section.setup"));
        Assert.Null(AppEventCard.OnPhone(En, manages: false, Tafs.Core.Kiff.HeldAskScreen.InCoach));

        // Both places that offer its Approve say it where Approve isn't, and neither says that no device here can.
        string Read(string file) => File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "src", "Tafs.App", file));
        Assert.Contains("AppEventCard.OnPhone(w, ManagesTaf?.Invoke(tafId) == true,", Read("CoachPanel.AppEvent.cs"));
        Assert.DoesNotContain("approval.device_can_not_approve_approve", Read("CoachPanel.AppEvent.cs"));
        Assert.Contains("AppEventCard.OnPhone(w, manages, \"taf.section.setup\")", Read("TafPage.Starts.cs"));
        Assert.Contains("&& Manages(its);", Read("MainWindow.xaml.cs"));
    }
}
