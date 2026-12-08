using System.Text.Json;

namespace Tafs.Core.Coach;

/// <summary>
/// tafs cloud's two item Cards (<c>runtime/src/cloud/items-mcp.ts</c>, <c>ITEM_CARDS</c>): what a taf with no app may carry and
/// nothing else, so it can keep its own items. This PC judges them on its own read of KIFF's draft, never on tafs cloud's word
/// alone: a no-app approval is signed only when every Card is exactly one of these, for the draft's own agent. The rule is tafs
/// cloud's <c>itemCardsRefusal</c>, key for key, as the iPhone's <c>ItemCards</c> and Android's <c>ItemCards.kt</c>, with the same
/// refusal names in the same order.
/// </summary>
public static class ItemCards
{
    /// <summary>One item Card: its id, its two actions, and its one daily count's limit.</summary>
    public sealed record Card(string Id, IReadOnlyList<string> Actions, double Limit);

    /// <summary>The terms this PC holds itself, never read from an answer.</summary>
    public static readonly IReadOnlyList<Card> Cards =
    [
        new("items-write", ["tafs_create_item", "tafs_update_item"], 500),
        new("items-read", ["tafs_list_items", "tafs_read_item"], 2000),
    ];

    /// <summary>
    /// A Card's keys KIFF may show beside the ones tafs cloud drafts: the draft's agent and domain, its lines, and a revision's own
    /// words about the Card in force. None of them grants anything.
    /// </summary>
    static readonly HashSet<string> CardKeys = ["id", "on_exceed", "grants", "aggregates", "subject", "domain", "lines", "revises", "current", "unchanged"];

    /// <summary>A count's keys: its quantity, limit and window, and KIFF's words for it.</summary>
    static readonly HashSet<string> CountKeys = ["quantity", "limit", "window", "quantity_of", "unit", "scale", "pending_text"];

    /// <summary>
    /// Whether a draft's Cards, as KIFF's draft view sent them, are tafs cloud's item Cards and nothing else, each once, for
    /// <paramref name="agent"/> (the draft's own). No Card at all is not this.
    /// </summary>
    public static bool Only(IReadOnlyList<JsonElement> cards, string agent) => Refusal(cards, agent) is null;

    /// <summary>
    /// Which check refuses these Cards as a no-app taf's item Cards, by name, never a word of the Cards; none when they pass.
    /// KIFF's words (<c>lines</c>, <c>current</c>) change nothing here.
    /// </summary>
    public static string? Refusal(IReadOnlyList<JsonElement> cards, string agent)
    {
        if (cards.Count == 0) return "no_cards";
        // The Cards are judged for the draft's own agent: a draft that names none is never approvable with them.
        if (string.IsNullOrWhiteSpace(agent)) return "no_agent";
        var seen = new HashSet<string>();
        foreach (var c in cards)
        {
            if (c.ValueKind != JsonValueKind.Object) return "card_not_object";
            if (ItemCard(c, agent) is not { } want) return "not_an_item_card";
            if (!seen.Add(want.Id)) return "item_card_twice";
            if (Terms(c, want, agent) is { } why) return why;
        }
        return null;
    }

    /// <summary>The item Card this one is, by its id or that id under the draft's own agent (<c>{agent}-items-write</c>); never another agent's.</summary>
    static Card? ItemCard(JsonElement c, string agent)
    {
        if (!c.TryGetProperty("id", out var idValue) || idValue.ValueKind != JsonValueKind.String) return null;
        var id = idValue.GetString();
        return Cards.FirstOrDefault(k => k.Id == id || (agent.Length > 0 && id == $"{agent}-{k.Id}"));
    }

    static bool IsString(JsonElement e, string value) => e.ValueKind == JsonValueKind.String && e.GetString() == value;

    static IEnumerable<string> Keys(JsonElement o) => o.EnumerateObject().Select(p => p.Name);

    /// <summary>Which of a Card's terms isn't exactly tafs cloud's, or none.</summary>
    static string? Terms(JsonElement c, Card want, string agent)
    {
        // A key twice in one object is read as KIFF never sends it: refused.
        if (Keys(c).Count() != Keys(c).Distinct().Count() || !Keys(c).All(CardKeys.Contains)) return "card_key";
        // A revision names only its own Card, and says whether it's unchanged in words alone.
        if (c.TryGetProperty("revises", out var revises) && !IsString(revises, c.GetProperty("id").GetString()!)) return "revises_other";
        if (c.TryGetProperty("unchanged", out var unchanged) && unchanged.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return "unchanged_not_bool";
        if (c.TryGetProperty("subject", out var subject) && !IsString(subject, agent)) return "subject";
        if (c.TryGetProperty("domain", out var domain) && !IsString(domain, "gateway")) return "domain";
        if (!c.TryGetProperty("on_exceed", out var onExceed) || !IsString(onExceed, "refuse")) return "on_exceed";
        if (c.TryGetProperty("hold_expiry", out _)) return "hold_expiry";
        // Exactly that Card's actions, each grant an action and, at most, its tool's title.
        if (!c.TryGetProperty("grants", out var grants) || grants.ValueKind != JsonValueKind.Array) return "grants";
        var actions = new List<string>();
        foreach (var g in grants.EnumerateArray())
        {
            if (g.ValueKind != JsonValueKind.Object || Keys(g).Count() != Keys(g).Distinct().Count()
                || !Keys(g).All(k => k is "action" or "title")
                || !g.TryGetProperty("action", out var action) || action.ValueKind != JsonValueKind.String) return "grant_key";
            actions.Add(action.GetString()!);
        }
        if (actions.Count != want.Actions.Count || !actions.ToHashSet().SetEquals(want.Actions)) return "actions";
        // One daily count, at tafs cloud's limit.
        if (!c.TryGetProperty("aggregates", out var aggregates) || aggregates.ValueKind != JsonValueKind.Array
            || aggregates.GetArrayLength() != 1 || aggregates[0].ValueKind != JsonValueKind.Object) return "aggregates";
        var count = aggregates[0];
        if (Keys(count).Count() != Keys(count).Distinct().Count() || !Keys(count).All(CountKeys.Contains)) return "count_key";
        if (!count.TryGetProperty("quantity", out var quantity) || !IsString(quantity, "count")
            || !count.TryGetProperty("limit", out var limit) || limit.ValueKind != JsonValueKind.Number || limit.GetDouble() != want.Limit
            || !count.TryGetProperty("window", out var window) || !IsString(window, "calendar_day")) return "count";
        return null;
    }
}
