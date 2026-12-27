using System.Text;
using System.Text.Json;
using Tafs.Core.Home;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Taf;

/// <summary>A taf's dial (<c>GET /v1/tafs/{id}/knob</c>), as Setup's Starts when and Results go to read it, and tafs' own places.</summary>
[Part("record")]
public class TafKnobTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    /// <summary>A dial as kiff/tafs docs/api.md describes it: a schedule with its size, an app event to approve, a follow-up, places.</summary>
    const string Dial = """
        {
          "version": 3,
          "pending": {"version": 4, "changes": 1},
          "draft": {"version": 4, "words": ["Every hour instead of every day at 09:00"], "wakes": [], "when": [], "results": []},
          "wakes": [
            {"id": "w1", "kind": "schedule", "label": "09:00", "words": "Every day at 09:00", "trigger": {"kind": "schedule", "form": "daily", "at": "09:00"},
             "size": {"label": "How often", "index": 1, "choices": [{"label": "Every hour", "setting": {"wakes": [], "when": {"busy": "skip"}}}, {"label": "Every day", "setting": {"wakes": []}}]}},
            {"id": "w2", "kind": "app_event", "label": "HubSpot · new deal", "words": "When a deal is made", "on": false, "ok": "approve", "grant": "grt_1",
             "approval": {"state": "needed", "grant": "grt_1", "event": "deal.created", "config": {}}},
            {"id": "w3", "kind": "follow_up", "label": "Check the refund", "words": "", "follow_up": "fu_1", "expires": "2026-11-18T09:00:00Z"},
            {"id": "w4", "kind": "run_now", "label": "Run now", "words": ""}
          ],
          "results": [
            {"id": "r1", "place": "door_reply", "label": "Reply", "words": "", "on": true},
            {"id": "r2", "place": "app", "label": "Phones", "words": "", "on": false},
            {"id": "r3", "place": "action", "label": "Notion · Support log", "words": "A line per answer", "on": true, "grant": "grt_2",
             "size": {"label": "Notion", "index": 1, "choices": [{"label": "Off", "setting": {}}, {"label": "On", "setting": {}}]}}
          ],
          "setting": {"wakes": [], "when": {"busy": "latest"}, "results": ["door_reply", {"place": "action", "grant": "grt_2"}]}
        }
        """;

    static TafKnob Knob(string json = Dial) => TafKnob.Read(JsonDocument.Parse(json).RootElement)!;

    [Fact]
    public void It_reads_each_ring_by_kind()
    {
        var knob = Knob();
        Assert.True(knob.CanPause);
        Assert.Equal((3, new KnobPending(4, 1)), (knob.Version, knob.Pending));
        Assert.Equal(["Every hour instead of every day at 09:00"], knob.DraftWords);
        var schedule = Assert.Single(knob.Schedules);
        Assert.Equal(("Every day at 09:00", "How often · Every day"), (schedule.Line, schedule.Size!.Shown));
        var ev = Assert.Single(knob.AppEvents);
        Assert.Equal((false, "approve", "needed", "deal.created"), (ev.On, ev.Ok, ev.Approval!.State, ev.Approval.Event));
        var follow = Assert.Single(knob.FollowUps);
        Assert.Equal(("Check the refund", "fu_1", new DateTimeOffset(2026, 11, 18, 9, 0, 0, TimeSpan.Zero)), (follow.Line, follow.FollowUp, follow.Expires));
        Assert.Equal(["r3"], knob.AppPlaces.Select(p => p.Id));
        Assert.Equal("latest", knob.Busy);
        Assert.Equal(["door_reply", "action"], knob.SettingPlaces!);
    }

    [Fact]
    public void A_taf_that_works_from_its_chat_can_t_pause_and_an_empty_dial_is_one()
    {
        var knob = Knob("""{"can_pause": false}""");
        Assert.False(knob.CanPause);
        Assert.Empty(knob.Wakes);
        Assert.Null(knob.Pending);
        Assert.Null(knob.Busy);
    }

    /// <summary>
    /// Pause every start's ⓘ sheet (<c>pause_sheet</c>, beside <c>can_pause</c>), as tafs cloud's English serves it: read only
    /// when whole; half of it, or one that isn't a sheet, is none and takes nothing else of the dial with it.
    /// </summary>
    [Fact]
    public void Pause_every_start_s_sheet_is_read_only_when_whole()
    {
        var sheet = Knob("""
            {"can_pause": true, "pause_sheet": {"title": "Pause every start", "sections": [
              {"heading": "What it does", "text": "Stops what starts Rae on its own: its schedule, follow-ups still to come and app events. Runs already going finish. Resume brings them back. An app's event that arrives meanwhile is let go, not kept for later."},
              {"heading": "What it doesn't stop", "text": "Mail to its door still starts it. To stop mail, close its door."},
              {"heading": "When to use it", "text": "When Rae starts when it shouldn't. To stop every taf at once, use Halt all."}]}}
            """).PauseSheet!;
        Assert.Equal("Pause every start", sheet.Title);
        Assert.Equal(["What it does", "What it doesn't stop", "When to use it"], sheet.Sections.Select(x => x.Heading));
        Assert.Null(Knob().PauseSheet);
        foreach (var half in new[]
        {
            """{"title": " ", "sections": [{"heading": "a", "text": "b"}]}""",
            """{"title": "Pause every start", "sections": [{"heading": "a", "text": ""}]}""",
            """{"title": "Pause every start", "sections": []}""",
            "\"Pause every start\"",
        })
        {
            var knob = Knob($$"""{"can_pause": true, "pause_sheet": {{half}}}""");
            Assert.Null(knob.PauseSheet);
            Assert.True(knob.CanPause);
        }
    }

    /// <summary>As strict as the iPad's decoder: a stop with no id, or a field of the wrong type, is no dial.</summary>
    [Theory]
    [InlineData("""{"wakes": [{"label": "09:00"}]}""")]
    [InlineData("""{"wakes": [{"id": "w1", "on": "yes"}]}""")]
    [InlineData("""{"wakes": [{"id": "w1", "words": 3}]}""")]
    [InlineData("""{"results": {"id": "r1"}}""")]
    [InlineData("""{"pending": {"changes": 1}}""")]
    [InlineData("""{"wakes": [{"id": "w1", "size": {"label": "x"}}]}""")]
    [InlineData("""[]""")]
    public void One_it_can_t_read_is_no_dial(string json) => Assert.Null(TafKnob.Read(JsonDocument.Parse(json).RootElement));

    [Fact]
    public void Its_routes_escape_the_ids()
    {
        Assert.Equal("/v1/tafs/t%2F1/knob", TafKnob.Path("t/1"));
        Assert.Equal("/v1/tafs/t1/follow-ups/fu%2F1", TafKnob.FollowUpPath("t1", "fu/1"));
        Assert.Equal(("/v1/tafs/t1/pause", "/v1/tafs/t1/resume"), (TafKnob.PausePath("t1", true), TafKnob.PausePath("t1", false)));
        Assert.Equal("/v1/tafs/t1/results", TafKnob.ResultsPath("t1"));
    }

    /// <summary>tafs' own places on: the live taf's, never a waiting version's; the dial's only when nothing waits.</summary>
    [Fact]
    public void Its_own_places_are_the_live_taf_s()
    {
        Assert.Equal(["door_reply", "owner_email"], ResultPlaces.Live(["owner_email", "door_reply", "elsewhere"], Knob()));
        // A version waits: the dial isn't the live one, so nothing is known without Home's.
        Assert.Null(ResultPlaces.Live(null, Knob()));
        var live = Knob(Dial.Replace("\"pending\": {\"version\": 4, \"changes\": 1},", ""));
        Assert.Equal(["door_reply"], ResultPlaces.Live(null, live));
        Assert.Null(ResultPlaces.Live(null, null));
    }

    [Fact]
    public void Switching_one_sends_the_live_ones_with_it_changed_and_never_none()
    {
        Assert.Equal(["door_reply", "app"], ResultPlaces.Switched(["door_reply"], "app", true));
        Assert.Equal(["owner_email"], ResultPlaces.Switched(["door_reply", "owner_email"], "door_reply", false));
        Assert.Null(ResultPlaces.Switched(["app"], "app", false));
        Assert.Equal("""{"places":["door_reply","app"]}""", Encoding.UTF8.GetString(ResultPlaces.Body(["door_reply", "app"])));
        // What the live taf has now, as tafs cloud answers; none when it doesn't say.
        Assert.Equal(["door_reply", "app"], ResultPlaces.Answered(JsonDocument.Parse("""{"taf": {"results": ["door_reply", "app"]}}""").RootElement));
        Assert.Null(ResultPlaces.Answered(JsonDocument.Parse("""{"ok": true}""").RootElement));
    }

    /// <summary>The last one on can't be turned off; none switches unknown, busy, or for someone who doesn't manage the taf.</summary>
    [Fact]
    public void The_last_place_on_stays_on()
    {
        var shown = ResultPlaces.Shown(En, ["door_reply"], "ana@example.com", manages: true, busy: false);
        Assert.Equal(["door_reply", "app", "owner_email"], shown.Select(p => p.Place));
        Assert.Equal([true, false, false], shown.Select(p => p.On));
        Assert.Equal([false, true, true], shown.Select(p => p.CanSwitch));
        Assert.Contains("ana@example.com", shown[2].Line);
        Assert.Equal("Its answer to your email; not when you wrote the message", ResultPlaces.Shown(En, null, null, true, false)[2].Line);
        Assert.All(ResultPlaces.Shown(En, null, null, true, false), p => Assert.False(p.CanSwitch));
        Assert.All(ResultPlaces.Shown(En, ["door_reply", "app"], null, true, busy: true), p => Assert.False(p.CanSwitch));
        Assert.All(ResultPlaces.Shown(En, ["door_reply", "app"], null, manages: false, false), p => Assert.False(p.CanSwitch));
    }

    /// <summary>Home's taf says when it starts and where its results go.</summary>
    [Fact]
    public void Home_says_when_it_starts_and_where_results_go()
    {
        var home = HomeList.Read(En, Tafs.Core.Contracts.ContractFile.Answer(SharedFiles.Contract("home.json")), TimeZoneInfo.Utc);
        var starts = home.Tafs[0].Starts!;
        Assert.Equal(("Next run Fri 16 Oct 12:30", false), (starts.NextRunWords, starts.Unscheduled));
        Assert.Equal(["door_reply"], starts.Results!);
    }

    /// <summary>Coach's dial card shows a draft only for the version it names.</summary>
    [Fact]
    public void A_dial_card_shows_the_draft_only_for_the_version_it_names()
    {
        var knob = new TafKnob(true, 3, null, [], [], ["Every Monday at 9"], null, null, DraftVersion: 4);
        Assert.True(knob.ShowsDraft(4));
        Assert.False(knob.ShowsDraft(5));
        Assert.False(knob.ShowsDraft(null));
        Assert.False((knob with { DraftVersion = null }).ShowsDraft(null));
        Assert.True(knob.IsLive(3));
        Assert.False(knob.IsLive(4));
        Assert.False(knob.IsLive(null));
        // Version 2 was turned down, and 3 went live after it: 2's card never says that it's live.
        Assert.False(knob.IsLive(2));
        // A second change, made after this reading, isn't "replaced": the dial is read again for it.
        Assert.True(knob.Knows(2) && knob.Knows(4));
        Assert.False(knob.Knows(5));
        // Both may read otherwise next time; the live one and the one turned down have said their last.
        Assert.True(knob.Waits(4) && knob.Waits(5));
        Assert.False(knob.Waits(3) || knob.Waits(2) || knob.Waits(null));
    }

    /// <summary>Attack: the taf changed under an open card, and its yes went to a change nobody had read.</summary>
    [Fact]
    public void A_yes_is_asked_for_only_while_the_change_is_the_one_drawn()
    {
        var drawn = new TafKnob(true, 3, null, [], [], ["A change to Rae", "New · Every Monday at 9"], null, null, DraftVersion: 4);
        Assert.True((drawn with { DraftWords = [.. drawn.DraftWords] }).StillShows(drawn, 4));
        Assert.False((drawn with { Version = 2 }).StillShows(drawn, 4));
        Assert.False((drawn with { DraftVersion = 5 }).StillShows(drawn, 4));
        Assert.False((drawn with { DraftWords = ["A change to Rae", "New · Every Monday at 10"] }).StillShows(drawn, 4));
        Assert.False((drawn with { Unchecked = true }).StillShows(drawn, 4));
    }

    /// <summary>The same for the card of a change: its new lines stand a moment before their yes, and a change that's over holds nothing.</summary>
    [Fact]
    public void A_changes_yes_rests_a_moment_when_its_lines_changed()
    {
        var changes = new Tafs.Core.Coach.DraftChanges(() => DateTimeOffset.UnixEpoch);
        var drawn = new TafKnob(true, 3, null, [], [], ["New · Every Monday at 9"], null, null, DraftVersion: 4);
        var moved = drawn with { DraftWords = ["New · Every Monday at 10"] };
        Assert.False(changes.Took("t1", 4, null, drawn));
        Assert.False(changes.Took("t1", 4, drawn, drawn with { DraftWords = [.. drawn.DraftWords] }));
        Assert.False(changes.Took("t1", 4, drawn, moved with { Version = 4, DraftVersion = null }));
        Assert.False(changes.Holds("t1"));
        Assert.True(changes.Took("t1", 4, drawn, moved));
        Assert.True(changes.Holds("t1"));
    }

    [Theory]
    [InlineData("""{"wakes":[],"results":[],"version":3,"draft":{"version":4,"words":[],"against":3,"unchecked":true}}""", true)]
    [InlineData("""{"wakes":[],"results":[],"version":3,"draft":{"version":4,"words":[],"against":3}}""", false)]
    [InlineData("""{"wakes":[],"results":[],"version":3,"draft":null}""", false)]
    public void A_change_that_couldnt_be_compared_says_so(string dial, bool unread) =>
        Assert.Equal(unread, TafKnob.Read(System.Text.Json.JsonDocument.Parse(dial).RootElement)!.Unchecked);

    /// <summary>Attack: a mark in a change's new instructions turns a line round, so that its person reads other words than the version holds.</summary>
    [Fact]
    public void A_changes_instructions_are_drawn_with_no_mark_that_turns_them_and_keep_their_lines()
    {
        var knob = TafKnob.Read(JsonDocument.Parse("""
            {"version":1,"draft":{"version":2,"words":["Its instructions change in this version.","Ask first.\nNever send \u202Edna tnirp\u202C it.\u200F","\u0939\u093F\u0928\u094D\u200D\u0926\u0940"]}}
            """).RootElement)!;
        Assert.Equal(["Its instructions change in this version.", "Ask first.\nNever send dna tnirp it.", "\u0939\u093F\u0928\u094D\u200D\u0926\u0940"], knob.DraftWords);
    }
}
