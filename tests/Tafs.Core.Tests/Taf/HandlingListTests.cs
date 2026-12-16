using System.Text.Json;
using Tafs.Core.Taf;
using Tafs.Core.Tests.Strings;
using Tafs.Core.Words;

namespace Tafs.Core.Tests.Taf;

/// <summary>
/// The running list's page (<c>GET /v1/tafs/{id}/handling</c>, the design of record): tafs cloud's groups and titles in its
/// order, every row opening a case's or a run's Activity with tafs cloud's line, one row per item, and Earlier loaded a page at
/// a time by its cursor.
/// </summary>
[Part("record")]
public class HandlingListTests
{
    static HandlingList Read(string json) => HandlingList.Read(JsonDocument.Parse(json).RootElement)!;

    static readonly WordBook En = WordBook.Load(SharedFiles.Strings, "en");

    static string Case(string item, string since = "2026-12-15T09:00:00Z", string line = "Needs you", string door = "email") =>
        $$$"""{"item": "{{{item}}}", "kind": "case", "state": "waiting_on_you", "line": "{{{line}}}", "since": "{{{since}}}", "door": "{{{door}}}", "open": {"screen": "case", "taf": "t1", "case": "{{{item}}}"}}""";

    static string Run(string item, string since = "2026-12-15T09:00:00Z") =>
        $$$"""{"item": "{{{item}}}", "kind": "run", "state": "working", "line": "Working on it", "since": "{{{since}}}", "open": {"screen": "activity", "taf": "t1", "run": "{{{item}}}"}}""";

    static readonly string Page1 = $$$"""
        {"groups": [
          {"group": "need_you", "title": "Needs you", "items": [{{{Case("c9")}}}]},
          {"group": "today", "title": "Today", "items": [{{{Run("r4")}}}]},
          {"group": "earlier", "title": "Earlier", "items": [{{{Case("c2", "2026-12-01T09:00:00Z", "Handled")}}}]}],
         "next": "k-2"}
        """;

    static IEnumerable<string?> Ids(HandlingGroup g) => g.Items.Select(i => i.Item);

    /// <summary>tafs cloud's own first page (contracts/taf-handling.json on its route's branch), as it writes it.</summary>
    [Fact]
    public void Tafs_cloud_s_first_page_is_read_as_served()
    {
        var page = Read("""
            {"groups": [{"group": "need_you", "title": "Needs you", "items": [{"item": "c-0000000000000000000000", "kind": "case",
              "state": "waiting_on_you", "line": "Needs you", "since": "2026-10-24T09:00:00.000Z", "door": "email",
              "open": {"screen": "case", "taf": "taf-aaaa0000000000000000", "case": "c-0000000000000000000000"}}]}]}
            """);
        var row = Assert.Single(Assert.Single(page.Groups).Items);
        Assert.Equal(new HandlingItem("c-0000000000000000000000", "case", "waiting_on_you", "Needs you",
            DateTimeOffset.Parse("2026-10-24T09:00:00Z"), "email",
            new HandlingOpen("case", "taf-aaaa0000000000000000", "c-0000000000000000000000", null)), row);
        Assert.Equal("From email", row.Title(En));
        Assert.Null(page.Next);
    }

    /// <summary>The German page once the case is closed (contracts/taf-handling-closed.json): titles and lines as served.</summary>
    [Fact]
    public void A_closed_case_s_page_draws_tafs_cloud_s_words()
    {
        var page = Read("""
            {"groups": [{"group": "today", "title": "Heute", "items": [{"item": "c-0000000000000000000000", "kind": "case",
              "state": "closed", "line": "Geschlossen", "since": "2026-10-24T09:00:00.000Z", "door": "E-Mail",
              "open": {"screen": "case", "taf": "taf-aaaa0000000000000000", "case": "c-0000000000000000000000"}}]}]}
            """);
        var g = Assert.Single(page.Groups);
        Assert.Equal(("Heute", "Geschlossen", "E-Mail"), (g.Title, g.Items[0].Line, g.Items[0].Door));
    }

    [Fact]
    public void The_groups_are_tafs_cloud_s_in_its_order()
    {
        var page = Read(Page1);
        Assert.Equal(["Needs you", "Today", "Earlier"], page.Groups.Select(g => g.Title));
        Assert.Equal(new HandlingOpen("case", "t1", "c9", null), page.Groups[0].Items[0].Open);
        Assert.Equal(new HandlingOpen("activity", "t1", null, "r4"), page.Groups[1].Items[0].Open);
        Assert.Equal("A scheduled run", page.Groups[1].Items[0].Title(En));
        Assert.Equal("k-2", page.Next);
    }

    [Fact]
    public void The_next_page_continues_its_group_and_ends_the_list()
    {
        var both = Read(Page1).Then(Read($$$"""{"groups": [{"group": "earlier", "title": "Earlier", "items": [{{{Case("c1", "2026-11-30T09:00:00Z")}}}]}]}"""));
        Assert.Equal(["Needs you", "Today", "Earlier"], both.Groups.Select(g => g.Title));
        Assert.Equal(["c2", "c1"], Ids(both.Groups[2]));
        Assert.Null(both.Next);
        var later = Read(Page1).Then(Read($$$"""{"groups": [{"group": "x", "title": "Later", "items": [{{{Case("c0")}}}]}], "next": "k-3"}"""));
        Assert.Equal(["Needs you", "Today", "Earlier", "Later"], later.Groups.Select(g => g.Title));
        Assert.Equal("k-3", later.Next);
    }

    /// <summary>One row per item, the newest kept where it is: an item that moved between pages shows once.</summary>
    [Fact]
    public void An_item_shows_once_the_newest_kept()
    {
        // c2 moved from Earlier to Today on the next page, newer: shown in Today only.
        var moved = Read(Page1).Then(Read($$$"""{"groups": [{"group": "today", "title": "Today", "items": [{{{Case("c2", "2026-12-15T10:00:00Z", "Working on it")}}}]}]}"""));
        Assert.Equal(["r4", "c2"], Ids(moved.Groups[1]));
        Assert.Equal("Working on it", moved.Groups[1].Items[1].Line);
        Assert.Equal(["Needs you", "Today"], moved.Groups.Select(g => g.Title));
        // An older copy on a later page is dropped; a copy within one page keeps its newest.
        var stale = Read(Page1).Then(Read($$$"""{"groups": [{"group": "earlier", "title": "Earlier", "items": [{{{Case("c9", "2026-11-01T09:00:00Z")}}}]}]}"""));
        Assert.Equal(["c9"], Ids(stale.Groups[0]));
        Assert.Equal(["c2"], Ids(stale.Groups[2]));
        var twice = Read($$$"""{"groups": [{"group": "today", "title": "Today", "items": [{{{Case("c5", "2026-12-15T08:00:00Z", "Old")}}}, {{{Case("c5", "2026-12-15T09:00:00Z", "New")}}}]}]}""");
        Assert.Equal("New", Assert.Single(twice.Groups[0].Items).Line);
    }

    /// <summary>A row opens a case or a run with tafs cloud's line, or isn't drawn; a group with no row left isn't either.</summary>
    [Fact]
    public void A_row_that_opens_nothing_or_says_nothing_is_not_drawn()
    {
        var page = Read($$$"""
            {"groups": [
              {"group": "today", "title": "Today", "items": [
                {"item": "a", "line": "L", "open": {"screen": "case", "taf": "t1"}},
                {"item": "b", "line": "L", "open": {"screen": "activity", "taf": "t1", "case": "c"}},
                {"item": "c", "line": "L", "open": {"screen": "chat", "taf": "t1", "case": "c"}},
                {"item": "d", "line": "L", "open": {"screen": "case", "case": "c"}},
                {"item": "e", "line": "L", "open": "c1"}, {}, 3,
                {"line": "L", "open": {"screen": "case", "taf": "t1", "case": "f"}},
                {"item": "g", "line": "  ", "open": {"screen": "case", "taf": "t1", "case": "g"}},
                {"item": "h", "line": 3, "open": {"screen": "case", "taf": "t1", "case": "h"}},
                {{{Case("c5", door: " ")}}}]},
              {"group": "this_week", "title": "This week", "items": [{"item": "x", "line": "L", "open": {"screen": "case", "taf": "", "case": "c"}}]},
              {"group": "earlier", "title": "  ", "items": [{{{Case("c6")}}}]},
              {"title": "Untitled", "items": [{{{Case("c7")}}}]}],
             "next": ""}
            """);
        Assert.Equal(["Today"], page.Groups.Select(g => g.Title));
        var row = Assert.Single(page.Groups[0].Items);
        Assert.Equal(("c5", null), (row.Item, row.Door));
        Assert.Null(row.Title(En));
        Assert.Null(page.Next);
        Assert.Null(HandlingList.Read(JsonDocument.Parse("""{"groups": {}}""").RootElement));
        Assert.Null(HandlingList.Read(JsonDocument.Parse("[]").RootElement));
    }

    /// <summary>
    /// A run waiting on the person opens Needs you, where its answer is (Activity is a record with no buttons): at the hold's
    /// card when tafs cloud names it, else at the top. One waiting on others opens its record. Every run is titled as one.
    /// </summary>
    [Fact]
    public void A_run_waiting_on_the_person_opens_needs_you_at_its_hold()
    {
        var page = Read("""
            {"groups": [{"group": "need_you", "title": "Needs you", "items": [
              {"item": "r1", "kind": "run", "state": "waiting_on_you", "line": "Needs you", "since": "2026-12-15T09:00:00Z",
               "open": {"screen": "needs_you", "taf": "t1", "run": "r1", "hold": "ce_1"}},
              {"item": "r2", "kind": "run", "state": "waiting_on_you", "line": "Needs you", "since": "2026-12-15T08:00:00Z",
               "open": {"screen": "needs_you", "taf": "t1", "run": "r2"}},
              {"item": "r3", "kind": "run", "state": "waiting_on_you", "line": "Needs you", "since": "2026-12-15T07:00:00Z",
               "open": {"screen": "needs_you", "taf": "t1", "run": "r3", "hold": "  "}},
              {"item": "r4", "kind": "run", "state": "waiting_on_you", "line": "Needs you", "since": "2026-12-15T06:00:00Z",
               "open": {"screen": "needs_you", "taf": "t1"}},
              {"item": "r5", "kind": "run", "state": "waiting_on_them", "line": "Waiting for them", "since": "2026-12-15T05:00:00Z",
               "open": {"screen": "activity", "taf": "t1", "run": "r5"}}]}]}
            """);
        var items = Assert.Single(page.Groups).Items;
        Assert.Equal(
            [
                new HandlingOpen("needs_you", "t1", null, "r1") { Hold = "ce_1" },
                new HandlingOpen("needs_you", "t1", null, "r2"),
                new HandlingOpen("needs_you", "t1", null, "r3"),
                new HandlingOpen("activity", "t1", null, "r5"),
            ],
            items.Select(i => i.Open));
        Assert.All(items, i => Assert.Equal("A scheduled run", i.Title(En)));
    }

    /// <summary>
    /// Pages of 20: the first 20 show, the next 20 join under
    /// the same group as the end shows, in tafs cloud's order, none twice, and the list ends when a page names no next.
    /// </summary>
    [Fact]
    public void Twenty_then_the_next_twenty_join_once_each_in_order()
    {
        static string Rows(int from) => string.Join(", ", Enumerable.Range(from, 20).Select(n =>
            Case($"c{n:00}", $"2026-11-{28 - n / 60:00}T09:{59 - n % 60:00}:00Z", "Handled")));
        static HandlingList Page(int from, string? next) => Read(
            "{\"groups\": [{\"group\": \"earlier\", \"title\": \"Earlier\", \"items\": [" + Rows(from) + "]}]" + (next is null ? "" : ", \"next\": \"" + next + "\"") + "}");
        var first = Page(0, "k-20");
        Assert.Equal(20, Assert.Single(first.Groups).Items.Count);
        Assert.Equal("k-20", first.Next);
        var both = first.Then(Page(20, null));
        Assert.Equal(Enumerable.Range(0, 40).Select(n => $"c{n:00}"), Ids(Assert.Single(both.Groups)));
        Assert.Null(both.Next);
        // Once more with a row the first page already had: it shows once.
        Assert.Equal(39, Assert.Single(Page(0, "k-20").Then(Page(19, null)).Groups).Items.Count);
    }

    [Fact]
    public void Its_path_carries_the_cursor_tafs_cloud_gave()
    {
        Assert.Equal("/v1/tafs/t%2F1/handling", HandlingList.Path("t/1"));
        Assert.Equal("/v1/tafs/t1/handling?cursor=k%2B2%3D", HandlingList.Path("t1", "k+2="));
        Assert.Equal("/v1/tafs/t1/handling", HandlingList.Path("t1", ""));
    }

    [Fact]
    public void The_screenshots_list_and_line_read_as_tafs_cloud_s()
    {
        // tests/fixtures/taf-handling, CI's taf-chat-handling and taf-handling screens.
        JsonElement Answer(string name) => JsonDocument.Parse(File.ReadAllText(Path.Combine(Ci.RepoFiles.Root, "tests", "fixtures", "taf-handling", name)))
            .RootElement.GetProperty("answer").Clone();
        var list = HandlingList.Read(Answer("taf-handling.json"))!;
        Assert.Equal(new[] { "need_you", "today", "week", "earlier" }, list.Groups.Select(g => g.Group));
        Assert.Equal(6, list.Groups.Sum(g => g.Items.Count));
        Assert.Null(list.Next);
        Assert.Contains(list.Groups[0].Items, i => i.Open.Screen == "needs_you" && !string.IsNullOrEmpty(i.Open.Hold));
        var count = HandlingCount.Read(Answer("taf-conversation.json"))!;
        Assert.Equal("Handling 6 · 2 need you", count.Line);
        Assert.True(count.NeedsYou);
    }
}
