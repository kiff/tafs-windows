using System.Text.Json;

namespace Tafs.Core.Taf;

/// <summary>The sections tafs cloud serves on Activity, in the order Activity draws them, before its runs.</summary>
public enum SectionKind { Cases, Unknown }

/// <summary>
/// Where a section's row opens, as tafs cloud names it (<c>open</c>): <c>{screen: "case", taf, case}</c>, the case's thread, or
/// <c>{screen: "door", taf, door}</c>, the door's page, where a knock is answered. A row whose target the app can't read isn't
/// drawn.
/// </summary>
public sealed record SectionOpen(string Screen, string Taf, string Target)
{
    public static SectionOpen? Read(JsonElement row)
    {
        if (Lenient.Field(row, "open") is not { } o || Words(o, "taf") is not { } taf) return null;
        return Lenient.Text(o, "screen") switch
        {
            "case" when Words(o, "case") is { } c => new("case", taf, c),
            "door" when Words(o, "door") is { } d => new("door", taf, d),
            _ => null,
        };
    }

    internal static string? Words(JsonElement o, string name) => Lenient.Text(o, name)?.Trim() is { Length: > 0 } s ? s : null;
}

/// <summary>
/// One row, as tafs cloud serves it: its title (a case's handle, "Case 12", with its own subject beside it; or tafs cloud's
/// words for a knock, which has none), its state line and where it came in, its time and its day's title by the served date
/// rule, and, for a case waiting on the person, where its answer is ("Answer in KIFF support's chat"). <c>at</c> is kept
/// only to keep the newest of the same row across pages.
/// </summary>
public sealed record SectionEntry(
    string Id, string Kind, string Title, string? Subject, string? Line, string? SourceLine, string Time, string DayTitle,
    string At, SectionOpen Open, string? Link)
{
    /// <summary>Leniently: none without its id, title, time, day or a target the app can read, never the page with it.</summary>
    public static SectionEntry? Read(JsonElement row) =>
        SectionOpen.Words(row, "id") is { } id && SectionOpen.Words(row, "title") is { } title
        && SectionOpen.Words(row, "time") is { } time && SectionOpen.Words(row, "day_title") is { } day
        && SectionOpen.Read(row) is { } open
            ? new(id, SectionOpen.Words(row, "kind") ?? "", title, SectionOpen.Words(row, "subject"), SectionOpen.Words(row, "line"),
                SectionOpen.Words(row, "source_line"), time, day, SectionOpen.Words(row, "at") ?? "", open, SectionOpen.Words(row, "link"))
            : null;
}

/// <summary>A day of a section: its served title, and its rows in tafs cloud's order.</summary>
public sealed record SectionDay(string Title, IReadOnlyList<SectionEntry> Entries);

/// <summary>
/// One of Activity's sections (<c>GET /v1/tafs/{id}/activity/sections/{cases | unknown}</c>): its title in tafs cloud's words,
/// its rows newest first, and the next page's cursor (none: the section is whole). A row has no buttons: it only opens where
/// its item is.
/// </summary>
public sealed record RecordSection(SectionKind Kind, string Title, IReadOnlyList<SectionEntry> Entries, string? Next)
{
    /// <summary>The route's name for a section.</summary>
    public static string Key(SectionKind kind) => kind == SectionKind.Cases ? "cases" : "unknown";

    /// <summary>A section's first page with no cursor, then each next one with the cursor tafs cloud gave.</summary>
    public static string Path(string taf, SectionKind kind, string? cursor = null) =>
        $"/v1/tafs/{CloudRead.PathPart(taf)}/activity/sections/{Key(kind)}" + (cursor is { Length: > 0 } c ? "?cursor=" + CloudRead.QueryPart(c) : "");

    /// <summary>Leniently: a row the app can't draw is left out, never the section. None for another section's answer, or no title.</summary>
    public static RecordSection? Read(SectionKind kind, JsonElement answer)
    {
        if (Lenient.Text(answer, "kind") != Key(kind) || SectionOpen.Words(answer, "title") is not { } title) return null;
        var entries = Lenient.Array(answer, "entries").Select(SectionEntry.Read).OfType<SectionEntry>().ToList();
        return new RecordSection(kind, title, [], null).Then(new(kind, title, entries, SectionOpen.Words(answer, "next")));
    }

    /// <summary>The section with its next page after it, in tafs cloud's order: one row per id, the newest (<c>at</c>) kept where it is now.</summary>
    public RecordSection Then(RecordSection more)
    {
        var entries = Entries.ToList();
        foreach (var e in more.Entries)
        {
            var at = entries.FindIndex(x => x.Id == e.Id);
            if (at >= 0 && string.CompareOrdinal(entries[at].At, e.At) >= 0) continue;
            if (at >= 0) entries.RemoveAt(at);
            entries.Add(e);
        }
        return this with { Entries = entries, Next = more.Next };
    }

    /// <summary>Its rows under their day's title, in tafs cloud's order: a day starts where its title changes. The app counts no day.</summary>
    public IReadOnlyList<SectionDay> Days()
    {
        var days = new List<(string Title, List<SectionEntry> Entries)>();
        foreach (var e in Entries)
        {
            if (days.Count > 0 && days[^1].Title == e.DayTitle) days[^1].Entries.Add(e);
            else days.Add((e.DayTitle, [e]));
        }
        return days.Select(d => new SectionDay(d.Title, d.Entries)).ToList();
    }
}
