using System.Text.Json;
using Tafs.Core.Contracts;
using Tafs.Core.Home;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Home;

[Part("home")]
public class HomeListTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");
    static readonly DateTimeOffset SameDay = new(2026, 10, 15, 12, 0, 0, TimeSpan.Zero);

    static HomeAnswer Home(string file) => HomeList.Read(En, ContractFile.Answer(SharedFiles.Contract(file)), TimeZoneInfo.Utc);

    /// <summary>Whose clock a taf's times are in, and a schedule on another clock: tafs cloud's words, as they are.</summary>
    [Fact]
    public void A_taf_says_whose_clock_its_times_are_in()
    {
        var taf = Home("home.json").Tafs[0];
        Assert.Equal(("Times in UTC", (string?)null), (taf.TimeZoneWords, taf.ScheduleTimeZoneWords));
        var other = HomeList.Read(En, System.Text.Json.JsonDocument.Parse("""
            {"tafs": [{"id": "t1", "name": "Morning inbox", "state": "idle", "color": 0, "waiting": 0,
              "time_zone_words": " Times in Europe/Paris ", "schedule_time_zone_words": "Its schedule runs on UTC. Ask Coach to move it."},
             {"id": "t2", "name": "Plain", "state": "idle", "color": 0, "waiting": 0, "time_zone_words": "  "}]}
            """).RootElement, TimeZoneInfo.Utc).Tafs;
        Assert.Equal(("Times in Europe/Paris", "Its schedule runs on UTC. Ask Coach to move it."), (other[0].TimeZoneWords, other[0].ScheduleTimeZoneWords));
        Assert.Null(other[1].TimeZoneWords);
    }

    static HomeAnswer Home(string json, TimeZoneInfo zone, DateTimeOffset? now = null) => HomeList.Read(En, JsonDocument.Parse(json).RootElement, zone, now);

    /// <summary>The longest message is the figure tafs cloud serves with Home; one it doesn't say, or can't be, is none.</summary>
    [Fact]
    public void The_longest_message_is_tafs_cloud_s_figure()
    {
        Assert.Equal(2000, Home("home.json").MessageLimit);
        Assert.Equal(500, Home("""{"tafs": [], "limits": {"text": 500}}""", TimeZoneInfo.Utc).MessageLimit);
        foreach (var none in new[] { """{"tafs": []}""", """{"tafs": [], "limits": {}}""", """{"tafs": [], "limits": {"text": 0}}""", """{"tafs": [], "limits": []}""" })
            Assert.Null(Home(none, TimeZoneInfo.Utc).MessageLimit);
    }

    [Fact]
    public void A_live_taf_reads_with_its_next_run_its_Card_and_what_went_wrong()
    {
        var home = Home("home.json");

        var taf = Assert.Single(home.Tafs);
        Assert.Equal(("taf-aaaa0000000000000000", "Rae", 0, "working"), (taf.Id, taf.Name, taf.Colour, taf.StateKey));
        // Its KIFF agent: what Coach's result card names the taf by.
        Assert.Equal("rae", taf.Agent);
        Assert.Equal("Next run Fri 16 Oct 12:30", taf.Now);
        Assert.Equal("Its last 2 checks found work too big for one run, so nothing ran", taf.Attention);
        Assert.Equal("card_rae", Assert.Single(taf.Cards).Id);
        Assert.Equal(new DateTimeOffset(2026, 10, 15, 9, 0, 0, TimeSpan.Zero), taf.LastChange);
        Assert.Equal("Ask Coach to describe this taf's job", taf.Job);
        Assert.Null(taf.LastRun);
    }

    /// <summary>Home's headline is tafs cloud's count: a taf whose work needs looking at is neither working nor paused.</summary>
    [Fact]
    public void The_headline_is_tafs_cloud_s_never_counted_here()
    {
        Assert.Equal("0 tafs working.", Home("home.json").Headline);
        Assert.Null(Home("""{"tafs": [], "headline": {"words": ""}}""", TimeZoneInfo.Utc).Headline);
    }

    [Fact]
    public void A_paused_taf_says_Paused_with_no_next_run_and_no_line_of_what_went_wrong()
    {
        var taf = Assert.Single(Home("home-paused.json").Tafs);

        Assert.Equal(("paused", "Paused"), (taf.StateKey, taf.Now));
        Assert.Null(taf.Attention);
    }

    /// <summary>The Overview: every taf, what it's doing, its Card's figure and words. Rae's work needs looking at
    /// (work.attention), so its line is tafs cloud's line for that, never its next run (SignedOutStatusTests).</summary>
    [Fact]
    public void The_Overview_s_line_says_what_needs_looking_at_and_what_its_Card_has_left()
    {
        var row = Assert.Single(HomeList.Rows(En, Home("home.json"), TimeZoneInfo.Utc));

        Assert.Equal(("taf-aaaa0000000000000000", "Rae", "Its last 2 checks found work too big for one run, so nothing ran", "Nothing yet"), (row.Key, row.Taf, row.Now, row.LastResult));
        var read = new Dictionary<string, LatestRun> { ["taf-aaaa0000000000000000"] = new(Text: "3 refunds sent") };
        Assert.Equal("3 refunds sent", HomeList.Rows(En, Home("home.json"), TimeZoneInfo.Utc, read)[0].LastResult);
        Assert.StartsWith("€800 ", row.Card);
    }

    /// <summary>
    /// Each row in a list leads with the mascot's still for its taf's state, as the voice design's "Home, ten tafs" draws it:
    /// Working while it runs, Needs you while it waits, else Idle, on the Overview and in Your tafs alike.
    /// </summary>
    [Fact]
    public void A_tafs_row_shows_the_mascot_for_its_state()
    {
        var home = Home("""
            {"tafs": [{"id": "t1", "name": "Invoices", "state": "working", "color": 0, "waiting": 0, "relevant_now": true},
             {"id": "t2", "name": "Refunds", "state": "waiting", "color": 1, "waiting": 1, "relevant_now": true},
             {"id": "t3", "name": "Inbox", "state": "idle", "color": 2, "waiting": 0, "relevant_now": true},
             {"id": "t4", "name": "Report", "state": "paused", "color": 3, "waiting": 0, "relevant_now": true},
             {"id": "t5", "name": "Old", "state": "halted", "color": 4, "waiting": 0, "relevant_now": true}]}
            """, TimeZoneInfo.Utc);
        Tafs.Core.Voice.MascotState[] faces =
            [Tafs.Core.Voice.MascotState.Working, Tafs.Core.Voice.MascotState.NeedsYou, Tafs.Core.Voice.MascotState.Idle,
             Tafs.Core.Voice.MascotState.Idle, Tafs.Core.Voice.MascotState.Idle];
        Assert.Equal(faces, HomeList.Rows(En, home, TimeZoneInfo.Utc).Select(r => r.Face));
        Assert.Equal(faces, HomeList.YourTafs(En, home, SameDay).Select(r => r.Face));
        // A row with no state (a trial's own row) rests.
        Assert.Equal(Tafs.Core.Voice.MascotState.Idle, new OverviewRow("k", "Rae", 0, "", "", "").Face);
    }

    /// <summary>The sample's rows: the taf waiting on its held call shows Needs you; the others rest.</summary>
    [Fact]
    public void The_samples_rows_show_Needs_you_only_for_the_taf_that_waits()
    {
        var rows = OverviewScreen.SampleRows(En, SameDay);
        var held = Tafs.Core.NeedsYou.NeedsYouScreen.Sample(En, SameDay).Select(h => h.Taf).ToHashSet();
        Assert.Contains(rows, r => r.Face == Tafs.Core.Voice.MascotState.NeedsYou);
        Assert.All(rows, r => Assert.Equal(held.Contains(r.Taf) ? Tafs.Core.Voice.MascotState.NeedsYou : Tafs.Core.Voice.MascotState.Idle, r.Face));
    }

    /// <summary>Your tafs: changed in the last 24 hours, with what went wrong where its next run would be; not two days on.</summary>
    [Fact]
    public void Your_tafs_lists_those_relevant_now_with_what_went_wrong()
    {
        // tafs cloud says, on its own clock: the contract's taf isn't relevant now, whatever this PC's clock says.
        var home = Home("home.json");
        Assert.False(home.Tafs[0].RelevantNow);
        Assert.Empty(HomeList.YourTafs(En, home, SameDay));

        // Relevant now: listed, with what went wrong in place of what it's doing.
        var relevant = home with { Tafs = [home.Tafs[0] with { RelevantNow = true }] };
        Assert.Equal("Its last 2 checks found work too big for one run, so nothing ran",
            Assert.Single(HomeList.YourTafs(En, relevant, SameDay.AddDays(2))).Now);

        // A tafs cloud from before the flag: this PC's own reckoning, as before.
        var older = home with { Tafs = [home.Tafs[0] with { RelevantNow = null }] };
        Assert.Single(HomeList.YourTafs(En, older, SameDay));
        Assert.Empty(HomeList.YourTafs(En, older, SameDay.AddDays(2)));
    }

    /// <summary>A taf whose Card KIFF says isn't active is revoked, as the iPad's card.revoked; with no Card, or active, it isn't.</summary>
    [Theory]
    [InlineData(""", "card": {"active": false}""", true)]
    [InlineData(""", "card": {"active": true}""", false)]
    [InlineData(""", "card": {}""", false)]
    [InlineData("", false)]
    [InlineData(""", "card": {"active": false, "issued": true}""", true)]
    [InlineData(""", "card": {"active": false, "issued": false}""", false)]
    public void A_taf_whose_Card_isn_t_active_is_revoked(string card, bool revoked) =>
        Assert.Equal(revoked, Home($$"""{"tafs": [{"id": "t", "name": "T"{{card}} }]}""", TimeZoneInfo.Utc).Tafs[0].Revoked);

    /// <summary>
    /// A taf that never had a Card (card.issued false: no ids, not active) has no Card to draw and isn't revoked, as the
    /// phone's; an issued one that isn't active, or one from a tafs cloud that leaves issued out, still draws its Card,
    /// revoked.
    /// </summary>
    [Fact]
    public void A_taf_that_never_had_a_Card_draws_none_and_isn_t_revoked()
    {
        HomeTaf With(string issued) => Home($$$"""
            {"tafs": [{"id": "t", "name": "T", "card": {"ids": [], "active": false, "tools": [], "used": {}, "usage_unknown": [], "cards": [],
              "rules": [{"action": "pay", "label": "Payments", "per_window": {"amount": 100, "unit": "EUR", "scale": 2}, "window": "day"}]{{{issued}}} }}]}
            """, TimeZoneInfo.Utc).Tafs[0];
        var never = With(""", "issued": false""");
        Assert.Empty(never.Cards);
        Assert.False(never.Revoked);
        Assert.False(never.Issued);
        foreach (var issued in new[] { """, "issued": true""", "" })
        {
            var taf = With(issued);
            var card = Assert.Single(taf.Cards);
            Assert.False(card.Active);
            Assert.True(taf.Revoked);
            Assert.True(taf.Issued);
        }
        // The contract's own taf: an issued Card in force, drawn, and not revoked.
        var rae = Home("home.json").Tafs[0];
        Assert.NotEmpty(rae.Cards);
        Assert.False(rae.Revoked);
    }

    /// <summary>With no job from Coach, as the iPad's: an agent tafs doesn't run is described by its Cards.</summary>
    [Fact]
    public void With_no_job_it_works_under_its_Cards() =>
        Assert.Equal("Works under 2 KIFF Cards.",
            Home("""{"tafs": [{"id": "t", "name": "T", "card": {"ids": ["a", "b"]}}]}""", TimeZoneInfo.Utc).Tafs[0].Job);

    [Theory]
    [InlineData("""{"state": "waiting", "waiting": 1}""", "Waiting for you", "waiting")]
    [InlineData("""{"state": "halted"}""", "Halted · resume it from Halt", "halted")]
    [InlineData("""{"state": "working", "unscheduled": true}""", "Works from its chat", "working")]
    [InlineData("""{"state": "working", "next_run": "2026-10-16T12:30:00Z"}""", "Next run 14:30", "working")]
    [InlineData("""{"state": "working", "next_run": "2026-10-18T12:30:00Z"}""", "Next run Sun, Oct 18 14:30", "working")]
    [InlineData("""{"state": "working"}""", "Running", "working")]
    [InlineData("""{"state": "idle"}""", "Acting under KIFF", "ready")]
    [InlineData("""{"state": "revoked"}""", "Card not active", "stopped")]
    public void Each_state_reads_as_the_iPad_says_it(string fields, string now, string head)
    {
        var json = $$"""{"tafs": [{{fields.TrimEnd('}')}}, "id": "t", "name": "T"}, {"id": "no name"}]}""";
        var taf = Assert.Single(Home(json, TimeZoneInfo.CreateCustomTimeZone("Paris+2", TimeSpan.FromHours(2), "Paris+2", "Paris+2"), new(2026, 10, 16, 8, 0, 0, TimeSpan.Zero)).Tafs);

        Assert.Equal((now, head), (taf.Now, taf.StateKey));
    }

    /// <summary>An idle taf that isn't healthy says why; a healthy one, or a line that's blank, says what it's doing.</summary>
    [Theory]
    [InlineData("failing", "  Nothing ran  ", "Nothing ran")]
    [InlineData("healthy", "Nothing ran", null)]
    [InlineData("failing", " ", null)]
    public void An_idle_taf_s_line_says_what_went_wrong_only_when_it_isn_t_healthy(string level, string line, string? attention)
    {
        var work = $$"""{"status": "idle", "line": "{{line}}"}""";
        var json = $$$"""{"tafs": [{"id": "t", "name": "T", "state": "idle", "work": {{{work}}}, "health": {"level": "{{{level}}}", "lines": ["why"]}}]}""";

        Assert.Equal(attention, Home(json, TimeZoneInfo.Utc).Tafs[0].Attention);
    }

    /// <summary>
    /// As the iPad's <c>SettingUp</c>: a taf whose setup stopped partway, by its name; the chat that finishes it and Discard
    /// only when they can be drawn; its Cards as plain ids or <c>{id}</c>; one with no name left out. Only Coach's own chat,
    /// for someone who may use Coach, finishes it from its row.
    /// </summary>
    [Fact]
    public void A_taf_being_set_up_reads_by_its_name_with_its_finish_and_Discard()
    {
        var home = Home("""
            {"tafs": [], "setting_up": [
              {"name": " Invoices ", "kiff_agent": "agt_inv", "color": 3,
               "finish": {"taf": "taf-coach", "session": "s9", "words": "Its setup stopped. Finish it with Coach."},
               "discard": {"words": {"button": "Discard", "title": "Discard Invoices?", "text": "Its Cards are revoked.", "yes": "Discard", "no": "Keep"},
                           "cards": ["c_1", {"id": "c_2"}, 3]}},
              {"name": "Refunds", "finish": {"taf": "taf-coach", "session": "", "words": "x"}, "discard": {"words": {"button": "Discard"}}},
              {"name": "", "kiff_agent": "agt_none"},
              "not one"
            ]}
            """, TimeZoneInfo.Utc);

        Assert.Equal(["Invoices", "Refunds"], home.SettingUp.Select(s => s.Name));
        var invoices = home.SettingUp[0];
        Assert.Equal(("agt_inv", 3), (invoices.Agent, invoices.Colour));
        Assert.Equal(new SetupFinish("taf-coach", "s9", "Its setup stopped. Finish it with Coach."), invoices.Finish);
        Assert.Equal("Its setup stopped. Finish it with Coach.", invoices.Line);
        Assert.Equal(new DiscardWords("Discard", "Discard Invoices?", "Its Cards are revoked.", "Discard", "Keep"), invoices.Discard);
        Assert.Equal(["c_1", "c_2"], invoices.Cards);
        Assert.True(invoices.Finishes("taf-coach", mayUseCoach: true));
        Assert.False(invoices.Finishes("taf-coach", mayUseCoach: false));
        Assert.False(invoices.Finishes("taf-other", mayUseCoach: true));
        Assert.False(invoices.Finishes(null, mayUseCoach: true));

        // A finish with no chat, and Discard with no yes, can't be drawn: someone else's setup, its name alone.
        var refunds = home.SettingUp[1];
        Assert.Equal((null, null, null), (refunds.Finish, refunds.Discard, refunds.Line));
        Assert.Null(refunds.Agent);
        Assert.False(refunds.Finishes("taf-coach", mayUseCoach: true));

        // A tafs cloud from before it lists none.
        Assert.Empty(Home("home.json").SettingUp);
        Assert.Empty(Home("""{"tafs": []}""", TimeZoneInfo.Utc).SettingUp);
    }
}
