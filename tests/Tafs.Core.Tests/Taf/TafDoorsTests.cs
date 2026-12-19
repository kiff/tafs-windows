using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tafs.Core.Contracts;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Ci;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Taf;

/// <summary>A taf's doors (P13), as the iPad's DoorsModel reads and changes them.</summary>
[Part("record")]
public class TafDoorsTests
{
    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    const string Doors = """
        {"doors": [{"id": "door_1", "app": "email", "kind": "email", "label": "Email", "open": true, "address": "refunds@tafs.example",
                    "proof": "proven", "how": "It checks the sender's server signed the message",
                    "keys": [{"id": "you@company.example", "name": "You", "auto": true}, {"id": "ana@company.example", "name": "Ana"},
                             {"id": "bo@company.example", "name": "bo@company.example"}],
                    "today": 3, "limit": 20, "resting": false, "others_today": 1, "others_limit": 10},
                   {"id": "door_2", "app": "whatsapp", "kind": "whatsapp", "label": "WhatsApp", "open": false, "address": "+33 6 00",
                    "proof": "none", "how": "It can't tell", "keys": [], "today": 20, "limit": 20, "resting": true,
                    "words": {"state": "Closed by you", "tap": "Press to open", "settings": "Its settings are below"}},
                   {"id": "broken"}],
         "apps": [{"id": "email", "label": "Email", "kind": "email", "proof": "proven", "how": "x"},
                  {"id": "slack", "label": "Slack", "kind": "slack", "proof": "proven", "how": "y"}],
         "knocks": [{"id": "k1", "door": "door_1", "app": "email", "from": "mara@customer.example", "name": "Mara", "proof": "pass",
                     "subject": "Refund request", "text": "Hi", "attachments": 2, "at": "2026-11-17T01:00:00Z", "state": "open"},
                    {"id": "k2", "door": "door_1", "app": "email", "from": "x@y", "proof": "fail", "text": "", "at": "2026-11-17T01:00:00Z", "state": "answered"},
                    {"id": "k3", "door": "door_1", "app": "email", "from": "-", "at": "2026-11-17T01:00:00Z", "rest": "others", "dropped": 3}]}
        """;

    [Fact]
    public void A_taf_s_doors_read_with_their_keys_and_knocks()
    {
        var d = TafDoors.Read(JsonDocument.Parse(Doors).RootElement)!;
        Assert.Equal(["door_1", "door_2"], d.Doors.Select(x => x.Id));
        Assert.True(d.Doors[0].HoldsKeys);
        Assert.Equal("Open", TafDoors.State(En, d.Doors[0]));
        Assert.Equal("Closed by you", TafDoors.State(En, d.Doors[1]));
        Assert.Equal(["3 of 20 from you and paired senders today. Text only: attachments aren't opened, and the reply says so.",
            "1 of 10 from anyone else today."], TafDoors.Day(En, d.Doors[0]));
        Assert.Equal(["20 of 20 from you and paired senders today. More are dropped until tomorrow."], TafDoors.Day(En, d.Doors[1]));
        Assert.Equal(("You", "you@company.example"), TafDoors.KeyShown(En, d.Doors[0].Keys[0], "YOU@company.example"));
        Assert.Equal(("You", "you@company.example"), TafDoors.KeyShown(En, d.Doors[0].Keys[0], "you@company.example"));
        Assert.Equal(("you@company.example", null), TafDoors.KeyShown(En, d.Doors[0].Keys[0] with { Name = null }, "someone@else"));
        Assert.Equal(("Ana", "ana@company.example"), TafDoors.KeyShown(En, d.Doors[0].Keys[1], null));
        Assert.Equal(("bo@company.example", null), TafDoors.KeyShown(En, d.Doors[0].Keys[2], null));
        Assert.Equal(["k1"], d.OpenKnocks.Where(k => !k.IsLine).Select(k => k.Id));
        Assert.Equal(["slack"], d.Addable.Select(a => a.Id));
    }

    /// <summary>On Activity: strangers' open knocks, then paired senders' apart; answered ones and a day's line left out.</summary>
    [Fact]
    public void Activity_shows_strangers_knocks_then_paired_senders_apart()
    {
        var d = TafDoors.Read(JsonDocument.Parse(Doors).RootElement)!;
        var paired = d.Knocks[0] with { Id = "k4", Paired = true };
        var answered = d.Knocks[0] with { Id = "k5", Paired = true, State = "answered" };
        var (waiting, kept) = (d with { Knocks = [.. d.Knocks, paired, answered] }).ActivityKnocks;
        Assert.Equal(["k1"], waiting.Select(k => k.Id));
        Assert.Equal(["k4"], kept.Select(k => k.Id));
        Assert.Equal((0, 0), ((d with { Knocks = [] }).ActivityKnocks.Waiting.Count, (d with { Knocks = [] }).ActivityKnocks.Paired.Count));
    }

    /// <summary>
    /// A knock a case covers, as tafs cloud marks it (contracts/doors-covered.json): left to its thread once this app drew that
    /// case, shown otherwise, and waiting until the threads are first asked for.
    /// </summary>
    [Fact]
    public void A_knock_on_a_drawn_case_is_left_to_its_thread()
    {
        var covered = ContractFile.Answer(SharedFiles.Contract("doors-covered.json"));
        var marked = Lenient.Array(covered, "knocks").Single();
        var drawn = Lenient.Array(covered, "cases").Select(c => c.GetString()!).ToList();
        var on = Lenient.Text(marked, "case")!;
        Assert.Contains(on, drawn);

        // The contract's knock, with what a knock always has besides: read with its case.
        var knock = JsonNode.Parse(marked.GetRawText())!.AsObject();
        foreach (var (k, v) in new Dictionary<string, string> { ["id"] = "k9", ["door"] = "door_1", ["app"] = "email", ["at"] = "2026-12-06T14:00:00Z", ["state"] = "open" })
            knock[k] = v;
        var d = TafDoors.Read(JsonDocument.Parse(JsonSerializer.Serialize(new { knocks = new object[] { knock } })).RootElement)!;
        Assert.Equal(on, Assert.Single(d.Knocks).Case);

        var own = TafDoors.Read(JsonDocument.Parse(Doors).RootElement)!;
        Assert.Null(own.Knocks[0].Case);
        var other = own.Knocks[0] with { Id = "k10", Case = "c-not-drawn-here" };
        var all = own with { Knocks = [.. own.Knocks, d.Knocks[0], other] };

        Assert.Equal(["k1", "k10"], all.Beside(drawn).ActivityKnocks.Waiting.Select(k => k.Id));
        Assert.Equal(["k1", "k9", "k10"], all.Beside([]).ActivityKnocks.Waiting.Select(k => k.Id));
        Assert.Equal(["k1"], all.Beside(null).ActivityKnocks.Waiting.Select(k => k.Id));
        Assert.Equal(own.Knocks, own.Beside(drawn).Knocks);

        // Planted: drawn cases compared ignoring letter case. A case id is tafs cloud's, mixed case, so one that differs
        // from a drawn thread's only in its letters' case is another thread, and its knock still shows.
        var lowered = other with { Id = "k11", Case = on.ToLowerInvariant() };
        Assert.NotEqual(on, lowered.Case);
        Assert.Equal(["k1", "k11"], (own with { Knocks = [.. own.Knocks, d.Knocks[0], lowered] }).Beside(drawn).ActivityKnocks.Waiting.Select(k => k.Id));
    }

    [Fact]
    public void A_knock_says_who_wrote_and_that_nothing_was_done()
    {
        var d = TafDoors.Read(JsonDocument.Parse(Doors).RootElement)!;
        Assert.Equal(["Mara (mara@customer.example) wrote about \"Refund request\". Nothing was done.", "It had 2 attachments, not opened."],
            TafDoors.KnockLines(En, d.Knocks[0]));
        Assert.Equal(["x@y wrote. Nothing was done.", "It says it's from x@y, but it didn't pass the sender check, so it's treated as a stranger's."],
            TafDoors.KnockLines(En, d.Knocks[1]));
        Assert.Equal(["This door had its messages from people who aren't paired for today. 3 more were dropped."], TafDoors.KnockLines(En, d.Knocks[2]));
    }

    [Fact]
    public void Its_changes_and_their_bodies()
    {
        Assert.Equal("/v1/tafs/t1/doors/door_1/keys/ana%40company.example", TafDoors.KeyPath("t1", "door_1", "ana@company.example").Replace("@", "%40"));
        Assert.Equal("/v1/tafs/t1/doors/knocks/k1", TafDoors.KnockPath("t1", "k1"));
        Assert.Equal("""{"open":false}""", Encoding.UTF8.GetString(TafDoors.OpenBody(false)));
        Assert.Equal("""{"id":"ana@company.example","name":"Ana"}""", Encoding.UTF8.GetString(TafDoors.PairBody(" ana@company.example ", " Ana ")));
        Assert.Equal("""{"id":"ana@company.example"}""", Encoding.UTF8.GetString(TafDoors.PairBody("ana@company.example", " ")));
        Assert.Equal("""{"action":"do","say":"Refund it"}""", Encoding.UTF8.GetString(TafDoors.AnswerBody("do", "Refund it")));
        Assert.Equal("""{"action":"ignore"}""", Encoding.UTF8.GetString(TafDoors.AnswerBody("ignore")));
        Assert.Equal("door_1", TafDoors.Changed(JsonDocument.Parse(Doors).RootElement.GetProperty("doors")[0].GetRawText() is var raw
            ? JsonDocument.Parse("{\"door\":" + raw + "}").RootElement : default)!.Id);
    }

    static Door Answering(string replies, bool proven, string repliesPrompt = "Replies prompt", string kind = "email") =>
        TafDoors.Read(JsonDocument.Parse($$"""
            {"doors": [{"id": "door_1", "app": "{{kind}}", "kind": "{{kind}}", "label": "Email", "open": true, "address": "a@tafs.example",
                        "proof": "proven", "how": "x", "keys": [], "today": 0, "limit": 20, "resting": false,
                        "replies": "{{replies}}", "proven_senders": {{(proven ? "true" : "false")}},
                        "words": {"proven_senders": {"title": "Answers any proven address", "line": "Proven line", "on_prompt": "Proven prompt"},
                                  "replies": {"title": "Sends its replies by itself", "line": "Replies line", "on_prompt": "{{repliesPrompt}}"} } }],
             "apps": [], "knocks": []}
            """).RootElement)!.Doors.Single();

    [Fact]
    public void An_email_door_s_answer_settings_are_tafs_cloud_s_lines_and_state()
    {
        var settings = TafDoors.AnswerSettings(Answering("ask", true));
        Assert.Equal([DoorAnswers.ProvenSenders, DoorAnswers.Replies], settings.Select(s => s.Which));
        Assert.Equal(("Answers any proven address", "Proven line", true), (settings[0].Title, settings[0].Line, settings[0].On));
        Assert.Equal(("Sends its replies by itself", "Replies line", false), (settings[1].Title, settings[1].Line, settings[1].On));
        Assert.Equal([false, true], TafDoors.AnswerSettings(Answering("auto", false)).Select(s => s.On));
        // The pinned shape tafs cloud serves, as the screenshot reads it.
        var file = Path.Combine(RepoFiles.Root, "tests", "fixtures", "taf-door-answers", "doors-api.json");
        var door = TafDoors.Read(ContractFile.Answer(file))!.Doors.Single(d => d.Id == "door_email");
        Assert.Equal([true, false], TafDoors.AnswerSettings(door).Select(s => s.On));
    }

    [Fact]
    public void A_setting_is_drawn_only_with_all_its_lines_and_only_on_an_email_door()
    {
        // replies' on_prompt blank: only Answers any proven address is drawn.
        var blank = Answering("ask", true, repliesPrompt: " ");
        Assert.Equal([DoorAnswers.ProvenSenders], TafDoors.AnswerSettings(blank).Select(s => s.Which));
        // An on_prompt that draws nothing is blank too (table B, B2g/B2h).
        var unseen = Answering("ask", true, repliesPrompt: "\\u200B\\u2060");
        Assert.Equal([DoorAnswers.ProvenSenders], TafDoors.AnswerSettings(unseen).Select(s => s.Which));
        Assert.Empty(TafDoors.AnswerSettings(Answering("ask", true, kind: "whatsapp")));
        // No words for either: nothing drawn, whatever the state.
        var none = TafDoors.Read(JsonDocument.Parse(Doors).RootElement)!.Doors[0];
        Assert.Empty(TafDoors.AnswerSettings(none));
        Assert.Null(none.ProvenSenders);
        Assert.Null(none.Replies);
    }

    [Fact]
    public void A_setting_s_sheet_is_drawn_only_when_tafs_cloud_serves_it_whole()
    {
        static DoorSettingSheet? Sheet(string sections) =>
            TafDoors.AnswerSettings(TafDoors.Read(JsonDocument.Parse($$"""
                {"doors": [{"id": "door_1", "app": "email", "kind": "email", "label": "Email", "open": true, "address": "a@tafs.example",
                            "proof": "proven", "how": "x", "keys": [], "today": 0, "limit": 20, "resting": false,
                            "replies": "ask", "proven_senders": true,
                            "words": {"proven_senders": {"title": "Answers any proven address", "line": "L", "on_prompt": "P",
                                                         "sheet": {"title": "Answers any proven address", "sections": {{sections}} } } } }],
                 "apps": [], "knocks": []}
                """).RootElement)!.Doors.Single())[0].Sheet;
        // None served: the switch is drawn, with no ⓘ.
        Assert.All(TafDoors.AnswerSettings(Answering("ask", true)), s => Assert.Null(s.Sheet));
        var whole = Sheet("""[{"heading": "What it does", "text": "Mail from someone you haven't paired runs it."}, {"heading": "Why it starts off", "text": "Only you and paired senders give work at first."}]""")!;
        Assert.Equal("Answers any proven address", whole.Title);
        Assert.Equal(["What it does", "Why it starts off"], whole.Sections.Select(s => s.Heading));
        // A blank heading or text, a section that isn't an object, or no sections: never half of it.
        Assert.Null(Sheet("""[{"heading": "What it does", "text": " "}]"""));
        Assert.Null(Sheet("""[{"heading": "", "text": "x"}]"""));
        Assert.Null(Sheet("""[{"heading": "What it does", "text": "x"}, "y"]"""));
        Assert.Null(Sheet("[]"));
        // The pinned shape the screenshot reads: both sheets whole, four sections each.
        var file = Path.Combine(RepoFiles.Root, "tests", "fixtures", "taf-door-answers", "doors-api.json");
        var door = TafDoors.Read(ContractFile.Answer(file))!.Doors.Single(d => d.Id == "door_email");
        Assert.All(TafDoors.AnswerSettings(door), s => Assert.Equal(4, s.Sheet!.Sections.Count));
    }

    [Fact]
    public void Pair_someone_s_sheet_is_read_only_when_tafs_cloud_serves_it_whole()
    {
        static DoorSettingSheet? Pair(string sheet) =>
            TafDoors.Read(JsonDocument.Parse($$"""
                {"doors": [{"id": "door_1", "app": "email", "kind": "email", "label": "Email", "open": true, "address": "a@tafs.example",
                            "proof": "proven", "how": "x", "keys": [], "today": 0, "limit": 20, "resting": false,
                            "words": {"pair_sheet": {{sheet}} } }],
                 "apps": [], "knocks": []}
                """).RootElement)!.Doors.Single().PairSheet;
        var whole = Pair("""{"title": "Pair someone", "sections": [{"heading": "What it does", "text": "Their mail starts it."}, {"heading": "When to pair", "text": "A colleague."}]}""")!;
        Assert.Equal("Pair someone", whole.Title);
        Assert.Equal(["What it does", "When to pair"], whole.Sections.Select(s => s.Heading));
        // Half of it, or not an object: none, and Pair someone is drawn with no ⓘ.
        Assert.Null(Pair("""{"title": " ", "sections": [{"heading": "What it does", "text": "x"}]}"""));
        Assert.Null(Pair("""{"title": "Pair someone", "sections": [{"heading": "What it does"}]}"""));
        Assert.Null(Pair("""{"title": "Pair someone", "sections": []}"""));
        Assert.Null(Pair("\"Pair someone\""));
        Assert.Null(TafDoors.Read(JsonDocument.Parse(Doors).RootElement)!.Doors[0].PairSheet);
        // The pinned shape the screenshot reads: four sections, tafs cloud's own headings for pairing.
        var file = Path.Combine(RepoFiles.Root, "tests", "fixtures", "taf-door-answers", "doors-api.json");
        var door = TafDoors.Read(ContractFile.Answer(file))!.Doors.Single(d => d.Id == "door_email");
        Assert.Equal(["What it does", "Why no one is paired at first", "What could go wrong", "When to pair"], door.PairSheet!.Sections.Select(s => s.Heading));
    }

    [Fact]
    public void This_computer_only_turns_a_setting_off()
    {
        Assert.Equal("""{"proven_senders":false}""", Encoding.UTF8.GetString(TafDoors.AnswersOffBody(DoorAnswers.ProvenSenders)));
        Assert.Equal("""{"replies":"ask"}""", Encoding.UTF8.GetString(TafDoors.AnswersOffBody(DoorAnswers.Replies)));
    }
}
