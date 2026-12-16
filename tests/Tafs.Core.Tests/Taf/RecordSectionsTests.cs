using System.Text.Json;
using Tafs.Core.Taf;

namespace Tafs.Core.Tests.Taf;

/// <summary>
/// Activity as the record, in sections (<c>GET /v1/tafs/{id}/activity/sections/{cases | unknown}</c>): each row says what
/// happened and when in tafs cloud's words, opens where its item is and nothing else, falls under the served day title, and
/// pages at 20 by its own cursor.
/// </summary>
[Part("record")]
public class RecordSectionsTests
{
    static RecordSection? Read(SectionKind kind, string json) => RecordSection.Read(kind, JsonDocument.Parse(json).RootElement);

    static string Case(string id, string at, string day, bool waiting = false) =>
        $$"""
        {"id": "{{id}}", "kind": "case", "title": "Case {{id}}", "subject": "Refund for {{id}}",
         "line": "{{(waiting ? "Needs you" : "Handled")}}", "source_line": "By email", "time": "09:12", "day_title": "{{day}}",
         "at": "{{at}}", "open": {"screen": "case", "taf": "t1", "case": "{{id}}"}{{(waiting ? ", \"link\": \"Answer in KIFF support's chat\"" : "")}}}
        """;

    static string Section(string kind, IEnumerable<string> rows, string? next = null) =>
        "{\"kind\": \"" + kind + "\", \"title\": \"Cases\", \"entries\": [" + string.Join(", ", rows) + "]"
        + (next is null ? "" : ", \"next\": \"" + next + "\"") + "}";

    static IEnumerable<string> Ids(RecordSection s) => s.Entries.Select(e => e.Id);

    [Fact]
    public void A_case_row_says_what_happened_and_when_and_opens_its_thread()
    {
        var s = Read(SectionKind.Cases, Section("cases", [Case("c2", "2026-12-15T09:12:00Z", "Today", waiting: true), Case("c1", "2026-12-14T08:00:00Z", "Yesterday")]))!;
        Assert.Equal("Cases", s.Title);
        Assert.Null(s.Next);
        var c2 = s.Entries[0];
        // Its handle is its title, with its own subject beside it.
        Assert.Equal(("Case c2", "Refund for c2"), (c2.Title, c2.Subject));
        Assert.Equal(("Needs you", "By email"), (c2.Line, c2.SourceLine));
        Assert.Equal(("09:12", "Today"), (c2.Time, c2.DayTitle));
        Assert.Equal(new SectionOpen("case", "t1", "c2"), c2.Open);
        // Only a case waiting on the person names where its answer is.
        Assert.Equal("Answer in KIFF support's chat", c2.Link);
        Assert.Null(s.Entries[1].Link);
    }

    [Fact]
    public void An_unknown_sender_opens_the_doors_page_and_a_row_it_cant_open_isnt_drawn()
    {
        var s = Read(SectionKind.Unknown, """
            {"kind": "unknown", "title": "Unknown senders", "entries": [
              {"id": "k1", "kind": "knock", "title": "An unknown sender wrote", "line": "By email · not paired · nothing was done",
               "time": "Tue 8 Dec", "day_title": "Tuesday", "at": "2026-12-08T10:00:00Z", "open": {"screen": "door", "taf": "t1", "door": "d1"}},
              {"id": "k2", "kind": "knock", "title": "An unknown sender wrote", "time": "10:00", "day_title": "Today",
               "at": "2026-12-15T10:00:00Z", "open": {"screen": "chat", "taf": "t1"}},
              {"id": "k3", "kind": "knock", "title": " ", "time": "10:00", "day_title": "Today",
               "at": "2026-12-15T10:00:00Z", "open": {"screen": "door", "taf": "t1", "door": "d1"}},
              {"id": "k4", "kind": "knock", "title": "An unknown sender wrote", "time": "10:00", "day_title": "Today",
               "at": "2026-12-15T10:00:00Z", "open": {"screen": "door", "taf": "t1"}}]}
            """)!;
        Assert.Equal(["k1"], Ids(s));
        Assert.Equal(new SectionOpen("door", "t1", "d1"), s.Entries[0].Open);
        Assert.Equal("By email · not paired · nothing was done", s.Entries[0].Line);
        // A knock has no subject: never the sender's words.
        Assert.Null(s.Entries[0].Subject);
    }

    [Fact]
    public void An_answer_for_another_section_or_with_no_title_isnt_read()
    {
        var cases = Section("cases", []);
        Assert.Null(Read(SectionKind.Unknown, cases));
        Assert.Null(Read(SectionKind.Cases, """{"kind": "cases", "title": "", "entries": []}"""));
        // Someone who doesn't manage the taf reads an empty section, still titled.
        var empty = Read(SectionKind.Cases, cases)!;
        Assert.Empty(empty.Entries);
        Assert.Equal("Cases", empty.Title);
    }

    [Fact]
    public void Rows_fall_under_the_served_day_titles_in_order()
    {
        var s = Read(SectionKind.Cases, Section("cases", [
            Case("c4", "2026-12-15T10:00:00Z", "Today"), Case("c3", "2026-12-15T09:00:00Z", "Today"),
            Case("c2", "2026-12-14T09:00:00Z", "Yesterday"), Case("c1", "2026-12-08T09:00:00Z", "Tue 8 Dec")]))!;
        Assert.Equal(
            ["Today: c4 c3", "Yesterday: c2", "Tue 8 Dec: c1"],
            s.Days().Select(d => $"{d.Title}: {string.Join(' ', d.Entries.Select(e => e.Id))}"));
    }

    /// <summary>
    /// Pages of 20: the next 20 join after the first in tafs cloud's order, none twice (the newest of a row kept), and the
    /// section ends when a page names no next.
    /// </summary>
    [Fact]
    public void Twenty_then_the_next_twenty_join_once_each_in_order()
    {
        static IEnumerable<string> Rows(int from, int count = 20) =>
            Enumerable.Range(from, count).Select(n => Case($"c{n:00}", $"2026-12-{15 - n / 4:00}T09:00:00Z", "Earlier"));
        var first = Read(SectionKind.Cases, Section("cases", Rows(0), "k-20"))!;
        Assert.Equal(20, first.Entries.Count);
        Assert.Equal("k-20", first.Next);
        var both = first.Then(Read(SectionKind.Cases, Section("cases", Rows(20)))!);
        Assert.Equal(Enumerable.Range(0, 40).Select(n => $"c{n:00}"), Ids(both));
        Assert.Null(both.Next);
        // A row the first page had, served again as it was: once, where it was.
        var again = first.Then(Read(SectionKind.Cases, Section("cases", Rows(19, 1)))!);
        Assert.Equal(20, again.Entries.Count);
        Assert.Equal("c19", again.Entries[19].Id);
        // One that moved since: its newer self, at the end.
        var moved = first.Then(Read(SectionKind.Cases, Section("cases", [Case("c03", "2026-12-16T09:00:00Z", "Today", waiting: true)]))!);
        Assert.Equal(20, moved.Entries.Count);
        Assert.Equal("c03", moved.Entries[^1].Id);
        Assert.Single(moved.Entries, e => e.Id == "c03");
    }

    [Fact]
    public void Its_path_names_the_section_and_carries_the_cursor()
    {
        Assert.Equal("/v1/tafs/t%201/activity/sections/cases", RecordSection.Path("t 1", SectionKind.Cases));
        Assert.Equal("/v1/tafs/t1/activity/sections/unknown?cursor=a%2Bb%2Fc", RecordSection.Path("t1", SectionKind.Unknown, "a+b/c"));
        Assert.Equal("/v1/tafs/t1/activity/sections/unknown", RecordSection.Path("t1", SectionKind.Unknown, ""));
    }

    [Fact]
    public void The_screenshots_sections_read_as_tafs_cloud_s()
    {
        // tests/fixtures/taf-record, CI's taf-record screen: every row drawn, under its day, each opening where its item is.
        JsonElement Answer(string name) => JsonDocument.Parse(File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "tests", "fixtures", "taf-record", name)))
            .RootElement.GetProperty("answer").Clone();
        var cases = RecordSection.Read(SectionKind.Cases, Answer("taf-sections-cases.json"))!;
        Assert.Equal("Cases", cases.Title);
        Assert.Equal(new[] { "c-12", "c-11", "c-10", "c-9" }, cases.Entries.Select(e => e.Id));
        Assert.Equal(new[] { "Today", "Yesterday", "Tuesday 8 December" }, cases.Days().Select(d => d.Title));
        Assert.All(cases.Entries, e => Assert.Equal("case", e.Open.Screen));
        Assert.Null(cases.Next);
        var unknown = RecordSection.Read(SectionKind.Unknown, Answer("taf-sections-unknown.json"))!;
        Assert.Equal("Unknown senders", unknown.Title);
        Assert.Equal("door", Assert.Single(unknown.Entries).Open.Screen);
        // Each file is its own section's answer, never the other's.
        Assert.Null(RecordSection.Read(SectionKind.Unknown, Answer("taf-sections-cases.json")));
    }
}
