using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Coach;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Taf;

/// <summary>
/// A taf's result in its chat (tafs cloud's docs/api.md, "A run's result"): checked again here as tafs cloud checks it, against
/// the pinned <c>vectors/taf-result.json</c>, and its card's lines, as work#337 draws it.
/// </summary>
[Part("record")]
public class TafResultTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    static JsonElement Item(string state, string extra = "") => Parse(
        $$"""{"id": "result.run_1", "at": "2026-12-05T16:02:00Z", "session": "s1", "run": "run_1", "from": "By Outlook · new email", "state": "{{state}}"{{extra}}}""");

    public static IEnumerable<object[]> Cases() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "shared", "vectors", "taf-result.json")))!["cases"]!.AsArray()
            .Select(c => new object[] { c!["name"]!.GetValue<string>() });

    /// <summary>
    /// Every case at the pin: what kiff/agents kept, checked here, is what tafs cloud serves; one it serves nothing for is none
    /// here too, but a kind this app doesn't know, drawn by its title and short line.
    /// </summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public void Every_result_case_at_the_pin_reads_as_tafs_cloud_serves_it(string name)
    {
        var all = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "shared", "vectors", "taf-result.json")))!["cases"]!.AsArray();
        var c = all.Single(x => x!["name"]!.GetValue<string>() == name)!;
        var kept = TafResults.Read(Parse(c["kept"]!.ToJsonString()));
        if (c["served"] is not { } served)
        {
            Assert.True(kept is null || kept.Other, name);
            return;
        }
        Assert.NotNull(kept);
        Assert.True(JsonNode.DeepEquals(served, TafResults.Json(kept!)), $"{name}: {TafResults.Json(kept!).ToJsonString()}");
        Assert.Equal(TafResults.Json(kept!).ToJsonString(), TafResults.Json(TafResults.Read(Parse(served.ToJsonString()))!).ToJsonString());
    }

    [Fact]
    public void A_stranger_s_words_stay_plain_text_with_their_joiners()
    {
        Assert.Equal("abc", TafResults.Plain("a\u202Eb\u200Bc\u0007"));
        Assert.Equal("x\ny\tz", TafResults.Plain(" x\ny\tz "));
        Assert.Equal("می\u200Cخواهم", TafResults.Plain("می\u200Cخواهم"));
        Assert.Equal("👩\u200D💻", TafResults.Plain("👩\u200D💻"));
        Assert.Equal("ab", TafResults.Plain("a\uFFFDb"));
        // A tag character, outside the first plane, is a format character too.
        Assert.Equal("ab", TafResults.Plain("a\U000E0041b"));
        Assert.Equal("a b c", TafResults.Line(" a \n b\tc "));
    }

    [Fact]
    public void A_table_row_short_of_a_cell_a_file_of_another_type_or_another_kind_s_parts_is_no_result()
    {
        Assert.Null(TafResults.Read(Parse("""{"kind": "table", "title": "t", "spoken": {"short": "s"}, "body": {"columns": ["a", "b"], "rows": [["1"]]}}""")));
        Assert.Null(TafResults.Read(Parse("""{"kind": "file", "of": "table", "title": "t", "spoken": {"short": "s"}, "file": {"id": "fil_1", "name": "x.html", "type": "text/html", "size": 1}}""")));
        Assert.Null(TafResults.Read(Parse("""{"kind": "list", "title": "t", "spoken": {"short": "s"}, "body": {"items": ["a"], "text": "b"}}""")));
        // A file's size is a whole number of bytes: none past what a long holds, never a negative one.
        Assert.Null(TafResults.Read(Parse("""{"kind": "file", "of": "list", "title": "t", "spoken": {"short": "s"}, "file": {"id": "fil_1", "name": "x.csv", "type": "text/csv", "size": 1e30}}""")));
        Assert.Null(TafResults.Read(Parse("""{"kind": "file", "of": "list", "title": "t", "spoken": {"short": "s"}, "file": {"id": "fil_1", "name": "x.csv", "type": "text/csv", "size": -1}}""")));
    }

    [Fact]
    public void An_item_reads_leniently_and_a_result_that_doesn_t_check_leaves_its_answer()
    {
        var done = TafResults.ReadItem(Item("done",
            ""","result": {"kind": "summary", "title": "", "spoken": {"short": "s"}, "body": {"text": "x"}}, "answer": "Plain\u202E answer", "answer_cut": true"""))!;
        Assert.Null(done.Result);
        Assert.Equal("Plain answer", done.Answer);
        Assert.True(done.AnswerCut);
        var waiting = TafResults.ReadItem(Item("waiting", ""","waits_on": "app" """))!;
        Assert.Equal(ResultState.Waiting, waiting.State);
        Assert.True(waiting.WaitsOnApp);
        Assert.Null(TafResults.ReadItem(Item("someday")));
        Assert.Null(TafResults.ReadItem(Parse("""{"id": "x", "at": "2026-12-05T16:02:00Z", "state": "done"}""")));
        var longer = TafResults.ReadItem(Item("done", $$""","answer": "{{new string('a', TafResults.CardText + 5)}}" """))!;
        Assert.Equal(TafResults.CardText, longer.Answer!.Length);
        Assert.True(longer.AnswerCut);
    }

    [Fact]
    public void A_thread_carries_its_results_and_one_that_doesn_t_read_is_left_out()
    {
        var thread = CoachThread.Read(Parse("""
            {"messages": [], "components": [], "results": [
              {"id": "result.run_2", "at": "2026-12-05T17:00:00Z", "state": "working"},
              {"id": "result.run_1", "at": "2026-12-05T16:00:00Z", "state": "done", "answer": "Done."},
              {"id": "result.run_3", "state": "done"}
            ]}
            """))!;
        Assert.Equal(["result.run_1", "result.run_2"], thread.Results.Select(r => r.Id));
        Assert.True(TafResults.ToCome(thread.Results));
        Assert.False(TafResults.ToCome(thread.Results.Take(1)));
        Assert.Empty(CoachThread.Read(Parse("""{"messages": [], "results": "no"}"""))!.Results);
    }

    [Fact]
    public void The_card_says_its_kind_and_count_and_a_working_run_is_being_read()
    {
        var list = TafResults.Lines(En, TafResults.ReadItem(Item("done",
            ""","result": {"kind": "list", "title": "This afternoon's mail", "spoken": {"short": "Three emails."}, "body": {"items": ["a", "b", "c"]}}"""))!, "17:02")!;
        Assert.Equal("List · 3 items", list.Head);
        Assert.Equal("This afternoon's mail", list.Title);
        Assert.Equal("By Outlook · new email · 17:02", list.From);
        Assert.Equal(["a", "b", "c"], Assert.IsType<ResultBody.List>(list.Body).Items);
        var table = TafResults.Lines(En, TafResults.ReadItem(Item("done",
            ""","result": {"kind": "table", "title": "t", "spoken": {"short": "s"}, "body": {"columns": ["a"], "rows": [["1"], ["2"]]}}"""))!, "17:02")!;
        Assert.Equal("Table · 2 rows", table.Head);
        var working = TafResults.Lines(En, TafResults.ReadItem(Item("working"))!, "17:02")!;
        Assert.Equal("Reading it…", Assert.IsType<ResultBody.Note>(working.Body).Words);
        Assert.Null(working.Head);
        var other = TafResults.Lines(En, TafResults.ReadItem(Item("done",
            ""","result": {"kind": "chart", "title": "Sales", "spoken": {"short": "Up 4%."}}"""))!, "17:02")!;
        Assert.Null(other.Head);
        Assert.Equal("Sales", other.Title);
        Assert.Equal("Up 4%.", Assert.IsType<ResultBody.Note>(other.Body).Words);
        Assert.Null(TafResults.Lines(En, TafResults.ReadItem(Item("done"))!, "17:02"));
        Assert.Equal("This stopped part-way, before it finished.",
            Assert.IsType<ResultBody.Note>(TafResults.Lines(En, TafResults.ReadItem(Item("stopped"))!, "17:02")!.Body).Words);
    }

    [Fact]
    public void Read_aloud_says_the_short_line_then_a_list_s_items_and_never_a_file_or_a_cell()
    {
        TafResult Read(string json) => TafResults.Read(Parse(json))!;
        var list = Read("""{"kind": "list", "title": "t", "spoken": {"short": "Three emails.", "more": "All answered."}, "body": {"items": ["Acme", "Lopez", "News"]}}""");
        Assert.Equal(["Three emails.", "Acme", "Lopez", "News"], TafResults.Spoken(En, list));
        Assert.Equal(["2 refunds."], TafResults.Spoken(En, Read("""{"kind": "table", "title": "t", "spoken": {"short": "2 refunds."}, "body": {"columns": ["a"], "rows": [["1"], ["2"]]}}""")));
        Assert.Equal(["21 refunds.", "It's in the taf's chat as a file."], TafResults.Spoken(En,
            Read("""{"kind": "file", "of": "table", "title": "t", "spoken": {"short": "21 refunds."}, "file": {"id": "fil_1", "name": "x.csv", "type": "text/csv", "size": 9}}""")));
        var card = TafResults.Lines(En, TafResults.ReadItem(Item("done",
            ""","result": {"kind": "list", "title": "t", "spoken": {"short": "Three emails.", "more": "All answered."}, "body": {"items": ["Acme"]}}"""))!, "17:02")!;
        Assert.Equal("Read aloud", card.ReadAloud!.Value.Words);
        Assert.Equal(("All answered.", "Want more?"), card.More);
        Assert.Null(TafResults.Lines(En, TafResults.ReadItem(Item("working"))!, "17:02")!.ReadAloud);
    }

    [Fact]
    public void Nothing_is_read_aloud_while_the_run_is_working()
    {
        const string result = ""","result": {"kind": "list", "title": "t", "spoken": {"short": "Two emails.", "more": "Both answered."}, "body": {"items": ["a", "b"]}}""";
        var working = TafResults.Lines(En, TafResults.ReadItem(Item("working", result))!, "17:02")!;
        Assert.Equal(["a", "b"], Assert.IsType<ResultBody.List>(working.Body).Items);
        Assert.Null(working.ReadAloud);
        Assert.Null(working.More);
        foreach (var state in new[] { "waiting", "done", "stopped" })
        {
            var card = TafResults.Lines(En, TafResults.ReadItem(Item(state, result))!, "17:02")!;
            Assert.True(card.ReadAloud is not null, state);
            Assert.True(card.More is not null, state);
        }
    }

    /// <summary>
    /// The pinned <c>read_aloud</c> table: a run's card offers ▶ only when it has a result and the run isn't working. Each
    /// case's state and result give a card here, and its ▶ is there exactly when the case says. A key this runner doesn't
    /// read fails it, so a new condition in the table can't pass unread.
    /// </summary>
    [Fact]
    public void The_shared_read_aloud_table_decides_the_cards_play_button()
    {
        var table = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "shared", "vectors", "taf-result.json")))!["read_aloud"]!.AsObject();
        Assert.Equal(["about", "cases", "rule"], table.Select(p => p.Key).Order());
        const string result = ""","result": {"kind": "summary", "title": "t", "spoken": {"short": "Two emails."}, "body": {"text": "x"}}""";
        var (offered, not) = (0, 0);
        foreach (var c in table["cases"]!.AsArray())
        {
            Assert.Equal(["read_aloud", "result", "state", "why"], c!.AsObject().Select(p => p.Key).Order());
            var state = c["state"]!.GetValue<string>();
            var withResult = c["result"]!.GetValue<bool>();
            var expected = c["read_aloud"]!.GetValue<bool>();
            // A plain answer beside it, so every case draws a card: the ▶ is then the result's alone.
            var card = TafResults.Lines(En, TafResults.ReadItem(Item(state, ",\"answer\": \"Done.\"" + (withResult ? result : "")))!, "17:02")!;
            Assert.True((card.ReadAloud is not null) == expected, $"{state}, result {withResult}: {c["why"]}");
            if (expected) offered++; else not++;
        }
        Assert.True(offered > 0 && not > 0, $"the table has both: {offered} with ▶, {not} without");
    }

    [Fact]
    public void A_repeated_run_id_gives_one_card_in_its_first_place()
    {
        var first = TafResults.ReadItem(Item("working"))!;
        var other = TafResults.ReadItem(Parse("""{"id": "result.run_2", "at": "2026-12-05T16:02:00Z", "state": "done", "answer": "Other"}"""))!;
        var later = TafResults.ReadItem(Item("done", ",\"answer\": \"Later\""))!;
        var kept = TafResults.Unique([first, other, later]);
        Assert.Equal(["result.run_1", "result.run_2"], kept.Select(r => r.Id));
        Assert.Equal(ResultState.Done, kept[0].State);
        Assert.Equal("Later", kept[0].Answer);
        // And in the thread as read: one card for the run, in its place among the others.
        var thread = CoachThread.Read(Parse("""
            {"messages": [], "components": [], "results": [
              {"id": "result.run_1", "at": "2026-12-05T16:00:00Z", "state": "working"},
              {"id": "result.run_2", "at": "2026-12-05T16:30:00Z", "state": "done", "answer": "Other"},
              {"id": "result.run_1", "at": "2026-12-05T16:00:00Z", "state": "done", "answer": "Later"}
            ]}
            """))!;
        Assert.Equal(["result.run_1", "result.run_2"], thread.Results.Select(r => r.Id));
        Assert.Equal("Later", thread.Results[0].Answer);
    }

    [Fact]
    public void A_long_result_shows_its_short_line_and_its_file()
    {
        var l = TafResults.Lines(En, TafResults.ReadItem(Item("done",
            ""","result": {"kind": "file", "of": "table", "title": "Refunds, week 49", "spoken": {"short": "21 refunds this week."}, "file": {"id": "fil_1", "name": "Refunds, week 49.csv", "type": "text/csv", "size": 1204}}"""))!, "17:02")!;
        Assert.Equal("File", l.Head);
        var file = Assert.IsType<ResultBody.FileOf>(l.Body);
        Assert.Equal("21 refunds this week.", file.Short);
        Assert.Equal("fil_1", file.File.Id);
        Assert.Equal("Refunds, week 49.csv · 1 kB", file.Line);
    }
}
