using System.Text.Json;
using Tafs.Core.Taf;

namespace Tafs.Core.NeedsYou;

/// <summary>Where a part of Needs you stands in Home's answer: the name of its list (or <c>kiff_held</c>), and its id there.</summary>
public sealed record NeedsYouRef(string List, string Id);

/// <summary>
/// Needs you's one order, as tafs cloud makes it for every app (<c>needs_you_order</c> on Home, kiff/tafs docs/api.md): each part
/// that waits by its list and id, newest first by when it began to wait. The app draws its cards in that order and sorts nothing
/// itself; tafs cloud leaves the order out while any part couldn't be read, and then the page keeps its kinds in their sections.
/// </summary>
public static class NeedsYouOrder
{
    /// <summary>KIFF's held calls, as the order names them.</summary>
    public const string KiffHeld = "kiff_held";

    /// <summary>"Did this happen?", which the order never names (a count, read from KIFF), drawn first as the newest.</summary>
    public const string Unproven = "did_this_happen";

    /// <summary>
    /// Home's order, each part once by its list and id: none where Home sends none, or something of another shape, so the
    /// page keeps its sections; an entry that doesn't read is left out alone.
    /// </summary>
    public static IReadOnlyList<NeedsYouRef>? Read(JsonElement home)
    {
        if (home.ValueKind != JsonValueKind.Object || !home.TryGetProperty("needs_you_order", out var order) || order.ValueKind != JsonValueKind.Array)
            return null;
        var seen = new HashSet<NeedsYouRef>();
        var refs = new List<NeedsYouRef>();
        foreach (var e in order.EnumerateArray())
            if (Lenient.Text(e, "list")?.Trim() is { Length: > 0 } list && Lenient.Text(e, "id")?.Trim() is { Length: > 0 } id && seen.Add(new(list, id)))
                refs.Add(new(list, id));
        return refs;
    }

    /// <summary>
    /// The page's cards in Home's order: first what the order never names and is the newest ("Did this happen?", and a held
    /// call KIFF has that the order doesn't name yet, read here each minute), then each part the order names, in its place,
    /// then what the page draws that the order doesn't name, in the page's own order. With no order, the page's own order
    /// stands, as before. Nothing drawn is ever dropped, and nothing is drawn twice.
    /// </summary>
    public static IReadOnlyList<T> Arrange<T>(IReadOnlyList<NeedsYouRef>? order, IReadOnlyList<(NeedsYouRef Ref, T Item)> drawn)
    {
        if (order is null) return drawn.Select(d => d.Item).ToList();
        var place = new Dictionary<NeedsYouRef, int>();
        for (var i = 0; i < order.Count; i++) place.TryAdd(order[i], i);
        bool First((NeedsYouRef Ref, T Item) d) => !place.ContainsKey(d.Ref) && d.Ref.List is Unproven or KiffHeld;
        return drawn.Where(First)
            .Concat(drawn.Where(d => place.ContainsKey(d.Ref)).OrderBy(d => place[d.Ref]))
            .Concat(drawn.Where(d => !place.ContainsKey(d.Ref) && !First(d)))
            .Select(d => d.Item).ToList();
    }
}
