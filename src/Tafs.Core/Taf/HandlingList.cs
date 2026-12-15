using System.Text.Json;

namespace Tafs.Core.Taf;

/// <summary>
/// Where a running list's row opens, as tafs cloud names it (<c>open</c>): a case's Activity, or the taf's Activity at a run.
/// Every row opens something; a row whose target the app can't read isn't drawn.
/// </summary>
public sealed record HandlingOpen(string Screen, string Taf, string? Case, string? Run)
{
    /// <summary><c>{screen: "case", taf, case}</c> or <c>{screen: "activity", taf, run}</c>; none for anything else.</summary>
    public static HandlingOpen? Read(JsonElement row) =>
        Lenient.Field(row, "open") is { } o && Lenient.Text(o, "taf") is { Length: > 0 } taf
            ? Lenient.Text(o, "screen") switch
            {
                "case" when Lenient.Text(o, "case") is { Length: > 0 } c => new("case", taf, c, null),
                "activity" when Lenient.Text(o, "run") is { Length: > 0 } run => new("activity", taf, null, run),
                _ => null,
            }
            : null;
}

/// <summary>One row of the running list: where it opens. Its words follow tafs cloud's item shape.</summary>
public sealed record HandlingItem(HandlingOpen Open);

/// <summary>One of the running list's groups (Needs you, Today, This week, Earlier), titled in tafs cloud's words, newest first.</summary>
public sealed record HandlingGroup(string Group, string Title, IReadOnlyList<HandlingItem> Items);

/// <summary>
/// The running list's page (<c>GET /v1/tafs/{id}/handling</c>), as the design of record draws it: tafs cloud's groups in its
/// order, each titled by it, so the app computes no day or week; and the cursor for the next page, which Earlier loads as the
/// person scrolls.
/// </summary>
public sealed record HandlingList(IReadOnlyList<HandlingGroup> Groups, string? Next)
{
    /// <summary>The first page with no cursor, then each next one with the cursor tafs cloud gave.</summary>
    public static string Path(string taf, string? cursor = null) =>
        $"/v1/tafs/{CloudRead.PathPart(taf)}/handling" + (cursor is { Length: > 0 } c ? "?cursor=" + CloudRead.QueryPart(c) : "");

    /// <summary>
    /// Leniently: a group without its key or title, or with no row the app can draw, is left out, and so is a row whose target
    /// it can't read; never the page with them. None for an answer without a list of groups.
    /// </summary>
    public static HandlingList? Read(JsonElement answer)
    {
        if (Lenient.Field(answer, "groups") is not { ValueKind: JsonValueKind.Array }) return null;
        var groups = Lenient.Array(answer, "groups")
            .Select(g => Lenient.Text(g, "group") is { Length: > 0 } key && Lenient.Text(g, "title")?.Trim() is { Length: > 0 } title
                ? new HandlingGroup(key, title, Lenient.Array(g, "items").Select(HandlingOpen.Read).OfType<HandlingOpen>()
                    .Select(o => new HandlingItem(o)).ToList())
                : null)
            .OfType<HandlingGroup>().Where(g => g.Items.Count > 0).ToList();
        return new(groups, Lenient.Text(answer, "next") is { Length: > 0 } next ? next : null);
    }

    /// <summary>
    /// The list with the next page after it: a group already drawn gains that page's rows at its end, a new one follows in
    /// tafs cloud's order, and the cursor is the new page's (none: the list is whole).
    /// </summary>
    public HandlingList Then(HandlingList more)
    {
        var groups = Groups.ToList();
        foreach (var g in more.Groups)
        {
            var at = groups.FindIndex(x => x.Group == g.Group);
            if (at < 0) groups.Add(g);
            else groups[at] = groups[at] with { Items = [.. groups[at].Items, .. g.Items] };
        }
        return new(groups, more.Next);
    }
}
