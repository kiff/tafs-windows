using System.Text.Json;

namespace Tafs.Core.Taf;

/// <summary>
/// Where a running list's row opens, as tafs cloud names it (<c>open</c>): a case's Activity, the taf's Activity at a run, or,
/// for a run waiting on the person, Needs you (at its <see cref="Hold"/> card when tafs cloud names one), where its answer is.
/// Every row opens something; a row whose target the app can't read isn't drawn.
/// </summary>
public sealed record HandlingOpen(string Screen, string Taf, string? Case, string? Run)
{
    /// <summary>The Needs you card a <c>needs_you</c> row opens at; none opens Needs you at its top.</summary>
    public string? Hold { get; init; }

    /// <summary>
    /// <c>{screen: "case", taf, case}</c>, <c>{screen: "activity", taf, run}</c> or <c>{screen: "needs_you", taf, run, hold?}</c>;
    /// none for anything else.
    /// </summary>
    public static HandlingOpen? Read(JsonElement row) =>
        Lenient.Field(row, "open") is { } o && Lenient.Text(o, "taf") is { Length: > 0 } taf
            ? Lenient.Text(o, "screen") switch
            {
                "case" when Lenient.Text(o, "case") is { Length: > 0 } c => new("case", taf, c, null),
                "activity" when Lenient.Text(o, "run") is { Length: > 0 } run => new("activity", taf, null, run),
                "needs_you" when Lenient.Text(o, "run") is { Length: > 0 } run => new("needs_you", taf, null, run)
                {
                    Hold = Lenient.Text(o, "hold") is { } hold && !string.IsNullOrWhiteSpace(hold) ? hold : null,
                },
                _ => null,
            }
            : null;
}

/// <summary>
/// One row of the running list, as tafs cloud serves it (contracts/taf-handling.json): its id (a case's or a run's), its kind,
/// its state and tafs cloud's finished line for it, when it last moved (<c>since</c>, never shown: the group dates the row),
/// a case's door, and where it opens.
/// </summary>
public sealed record HandlingItem(string Item, string Kind, string State, string Line, DateTimeOffset? Since, string? Door,
    HandlingOpen Open)
{
    /// <summary>
    /// Leniently: none without its id, its line, or a target the app can read, never the page with it. The line and door are
    /// tafs cloud's words, trimmed.
    /// </summary>
    public static HandlingItem? Read(JsonElement row) =>
        Lenient.Text(row, "item") is { Length: > 0 } item && Lenient.Text(row, "line")?.Trim() is { Length: > 0 } line
        && HandlingOpen.Read(row) is { } open
            ? new(item, Lenient.Text(row, "kind") ?? "", Lenient.Text(row, "state") ?? "", line, Lenient.At(row, "since"),
                Lenient.Text(row, "door")?.Trim() is { Length: > 0 } door ? door : null, open)
            : null;

    /// <summary>
    /// The row's title, as the chat's: a case "From {door}" (<c>chat.handling.case_from</c>), a run "A scheduled run"
    /// (<c>chat.handling.run</c>); a case with no door has none, and its line stands alone.
    /// </summary>
    public string? Title(Words.WordBook w) => Open.Screen switch
    {
        "case" when Door is { } door => w.Get("chat.handling.case_from", ("door", door)),
        "activity" or "needs_you" => w.Get("chat.handling.run"),
        _ => null,
    };

    /// <summary>Whether this row is the same item as <paramref name="other"/> but older: the newer one is kept.</summary>
    internal bool OlderThan(HandlingItem other) => Item == other.Item && (Since ?? DateTimeOffset.MinValue) < (other.Since ?? DateTimeOffset.MinValue);
}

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
                ? new HandlingGroup(key, title, Lenient.Array(g, "items").Select(HandlingItem.Read).OfType<HandlingItem>().ToList())
                : null)
            .OfType<HandlingGroup>().Where(g => g.Items.Count > 0).ToList();
        return new HandlingList([], null).Then(new(groups, Lenient.Text(answer, "next") is { Length: > 0 } next ? next : null));
    }

    /// <summary>
    /// The list with the next page after it: a group already drawn gains that page's rows at its end, a new one follows in
    /// tafs cloud's order, and the cursor is the new page's (none: the list is whole). One row per item, the newest kept
    /// (<c>since</c>) where it is: an item that moved shows once, where it is now.
    /// </summary>
    public HandlingList Then(HandlingList more)
    {
        var groups = Groups.Select(g => (g.Group, g.Title, Items: g.Items.ToList())).ToList();
        foreach (var g in more.Groups)
        {
            var at = groups.FindIndex(x => x.Group == g.Group);
            if (at < 0)
            {
                groups.Add((g.Group, g.Title, []));
                at = groups.Count - 1;
            }
            foreach (var item in g.Items)
            {
                if (groups.Any(x => x.Items.Any(i => i.Item == item.Item && !i.OlderThan(item)))) continue;
                foreach (var x in groups) x.Items.RemoveAll(i => i.OlderThan(item));
                groups[at].Items.Add(item);
            }
        }
        return new(groups.Where(g => g.Items.Count > 0).Select(g => new HandlingGroup(g.Group, g.Title, g.Items)).ToList(), more.Next);
    }
}
