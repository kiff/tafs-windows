using System.Text.Json;
using Tafs.Core.Taf;

namespace Tafs.Core.Tests.Taf;

/// <summary>
/// The running list's page (<c>GET /v1/tafs/{id}/handling</c>, the design of record): tafs cloud's groups and titles in its
/// order, every row opening a case's or a run's Activity, and Earlier loaded a page at a time by its cursor.
/// </summary>
[Part("coach")]
public class HandlingListTests
{
    static HandlingList Read(string json) => HandlingList.Read(JsonDocument.Parse(json).RootElement)!;

    const string Page1 = """
        {"groups": [
          {"group": "need_you", "title": "Needs you", "items": [{"open": {"screen": "case", "taf": "t1", "case": "c9"}}]},
          {"group": "today", "title": "Today", "items": [{"open": {"screen": "activity", "taf": "t1", "run": "r4"}}]},
          {"group": "earlier", "title": "Earlier", "items": [{"open": {"screen": "case", "taf": "t1", "case": "c2"}}]}],
         "next": "k-2"}
        """;

    [Fact]
    public void The_groups_are_tafs_cloud_s_in_its_order()
    {
        var page = Read(Page1);
        Assert.Equal(["Needs you", "Today", "Earlier"], page.Groups.Select(g => g.Title));
        Assert.Equal(new HandlingOpen("case", "t1", "c9", null), page.Groups[0].Items[0].Open);
        Assert.Equal(new HandlingOpen("activity", "t1", null, "r4"), page.Groups[1].Items[0].Open);
        Assert.Equal("k-2", page.Next);
    }

    [Fact]
    public void The_next_page_continues_its_group_and_ends_the_list()
    {
        var more = Read("""
            {"groups": [{"group": "earlier", "title": "Earlier", "items": [{"open": {"screen": "case", "taf": "t1", "case": "c1"}}]}]}
            """);
        var both = Read(Page1).Then(more);
        Assert.Equal(["Needs you", "Today", "Earlier"], both.Groups.Select(g => g.Title));
        Assert.Equal(["c2", "c1"], both.Groups[2].Items.Select(i => i.Open.Case));
        Assert.Null(both.Next);
        var later = Read(Page1).Then(Read("""{"groups": [{"group": "x", "title": "Later", "items": [{"open": {"screen": "case", "taf": "t", "case": "c"}}]}], "next": "k-3"}"""));
        Assert.Equal(["Needs you", "Today", "Earlier", "Later"], later.Groups.Select(g => g.Title));
        Assert.Equal("k-3", later.Next);
    }

    /// <summary>A row opens a case or a run, or isn't drawn; a group with no row left, or no key or title, isn't either.</summary>
    [Fact]
    public void A_row_that_opens_nothing_is_not_drawn()
    {
        var page = Read("""
            {"groups": [
              {"group": "today", "title": "Today", "items": [
                {"open": {"screen": "case", "taf": "t1"}}, {"open": {"screen": "activity", "taf": "t1", "case": "c"}},
                {"open": {"screen": "chat", "taf": "t1", "case": "c"}}, {"open": {"screen": "case", "case": "c"}},
                {"open": "c1"}, {}, 3, {"open": {"screen": "case", "taf": "t1", "case": "c5"}}]},
              {"group": "this_week", "title": "This week", "items": [{"open": {"screen": "case", "taf": "", "case": "c"}}]},
              {"group": "earlier", "title": "  ", "items": [{"open": {"screen": "case", "taf": "t", "case": "c"}}]},
              {"title": "Untitled", "items": [{"open": {"screen": "case", "taf": "t", "case": "c"}}]}],
             "next": ""}
            """);
        Assert.Equal(["Today"], page.Groups.Select(g => g.Title));
        Assert.Equal(["c5"], page.Groups[0].Items.Select(i => i.Open.Case));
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
