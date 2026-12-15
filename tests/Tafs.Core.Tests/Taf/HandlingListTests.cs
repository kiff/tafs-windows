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

    [Fact]
    public void Its_path_carries_the_cursor_tafs_cloud_gave()
    {
        Assert.Equal("/v1/tafs/t%2F1/handling", HandlingList.Path("t/1"));
        Assert.Equal("/v1/tafs/t1/handling?cursor=k%2B2%3D", HandlingList.Path("t1", "k+2="));
        Assert.Equal("/v1/tafs/t1/handling", HandlingList.Path("t1", ""));
    }
}
