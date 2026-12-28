using System.Text.Json;
using Tafs.Core.Words;

namespace Tafs.Core.Taf;

/// <summary>
/// A taf's KIFF Cards as tafs cloud read them from KIFF (Home's <c>card.cards</c>, contracts/home.json), as the iPad's
/// KIFFMapping.taf. Nothing is worked out here: a total, a use or a count that can't be read is none, never zero.
/// </summary>
public static class TafCards
{
    /// <summary>Each Card on its own, in tafs cloud's order (the live ones first). A Card without an id is left out.</summary>
    public static IReadOnlyList<TafCard> Read(WordBook w, JsonElement card) =>
        Lenient.Array(card, "cards").Where(c => Lenient.Text(c, "id") is not null).Select(c => new TafCard(
            Lenient.Text(c, "id")!,
            Lenient.Text(c, "title") ?? "",
            Lenient.Array(c, "rules").Where(r => Lenient.Text(r, "action") is not null).Select(r => Rule(w, r)).ToList(),
            Total(w, Lenient.Field(c, "total")),
            Calls(w, Lenient.Field(c, "calls")),
            Lenient.Text(c, "environment") ?? "",
            Live: Lenient.Field(c, "live") is not { ValueKind: JsonValueKind.False },
            Active: Lenient.Field(c, "active") is not { ValueKind: JsonValueKind.False },
            Expires: Lenient.At(c, "expires"),
            Counted: Counted(c),
            EachItem: Lenient.Array(c, "each_item").Where(l => l.ValueKind == JsonValueKind.String).Select(l => l.GetString()!.Trim())
                .Where(l => l.Length > 0).ToList(),
            Signed: Signed(c))).ToList();

    /// <summary>
    /// The Card in force in KIFF's own words, as its owner signed it (<c>lines</c>), one block; for several shown as one, a block for
    /// each of its Cards (<c>ids</c>, <c>cards: [{id, lines}]</c>), and only when every one of them has its own, so that no limit is
    /// left out unsaid. Null when there's nothing to draw, and the rules are drawn in their place, as the iPad's <c>signedLines</c>.
    /// </summary>
    static IReadOnlyList<IReadOnlyList<string>>? Signed(JsonElement card)
    {
        static IReadOnlyList<string> Keep(JsonElement of) => Lenient.Array(of, "lines").Where(l => l.ValueKind == JsonValueKind.String)
            .Select(l => l.GetString()!).Where(ServedWords.Shows).Select(Tafs.Core.NeedsYou.KiffHeld.Visible).ToList();
        static bool Absent(JsonElement? field) => field is null or { ValueKind: JsonValueKind.Null };
        if (Absent(Lenient.Field(card, "ids")) && Absent(Lenient.Field(card, "cards"))) return Keep(card) is { Count: > 0 } one ? [one] : null;
        var each = new Dictionary<string, IReadOnlyList<string>>();
        foreach (var c in Lenient.Array(card, "cards"))
            if (Lenient.Text(c, "id") is { } id) each[id] = Keep(c);
        var blocks = Lenient.Array(card, "ids").Select(i => i.ValueKind == JsonValueKind.String ? each.GetValueOrDefault(i.GetString()!) ?? [] : []).ToList();
        return blocks.Count > 0 && blocks.All(b => b.Count > 0) ? blocks : null;
    }

    /// <summary>
    /// How this is counted, as tafs cloud passes KIFF's on (<c>counted: [{tool, title, lines}]</c>): each tool with its lines,
    /// in their order. A tool without a title or a line is left out, and none at all reads as none, so the row doesn't show.
    /// </summary>
    static IReadOnlyList<CardCounted>? Counted(JsonElement card)
    {
        var tools = Lenient.Array(card, "counted").Select(t => new CardCounted(Lenient.Text(t, "tool") ?? "", Lenient.Text(t, "title")?.Trim() ?? "",
                Lenient.Array(t, "lines").Where(l => l.ValueKind == JsonValueKind.String).Select(l => l.GetString()!.Trim()).Where(l => l.Length > 0).ToList()))
            .Where(t => t.Title.Length > 0 && t.Lines.Count > 0).ToList();
        return tools.Count > 0 ? tools : null;
    }

    /// <summary>
    /// The Cards a taf's page shows, as the iPad's <c>Taf.shownCards</c>: KIFF's Cards as tafs cloud read them, in its order;
    /// with none, one Card merged from the taf's own rules (<c>TafCard.merged</c>), titled with its name, so every taf has its
    /// Card tab. The merged Card's total is its first limit over a window, with its use as tafs cloud read it (none when it
    /// says nothing or that KIFF couldn't read it, <c>usage_unknown</c>), never a zero worked out here; nothing serves what's left
    /// on it, so its face shows the limit and says its use is unavailable.
    /// </summary>
    public static IReadOnlyList<TafCard> Shown(WordBook w, JsonElement card, string name)
    {
        var cards = Read(w, card);
        if (cards.Count > 0) return cards;
        var rules = Lenient.Array(card, "rules").Where(r => Lenient.Text(r, "action") is not null).Select(r => Rule(w, r)).ToList();
        var unknown = Lenient.Array(card, "usage_unknown").Where(u => u.ValueKind == JsonValueKind.String).Select(u => u.GetString()!).ToHashSet();
        var used = Lenient.Field(card, "used");
        KiffAmount? Used(string action) => used is { ValueKind: JsonValueKind.Object } u ? Amount(Lenient.Field(u, action)) : null;
        CardTotal? total = null;
        CallsTotal? calls = null;
        // The use as tafs cloud read it, else none: never a zero worked out here. tafs cloud's summary serves no remaining, so
        // the face shows the limit and says its use is unavailable.
        if (rules.FirstOrDefault(r => r.PerWindow is not null) is { PerWindow: { } limit } money)
            total = new(limit, unknown.Contains(money.Action) ? null : Used(money.Action), money.Window);
        else if (rules.FirstOrDefault(r => r.CountPerWindow is not null) is { CountPerWindow: { } count } counted)
            calls = new(count, null, counted.Window);
        return [new TafCard("merged", name, rules, total, calls, Active: Lenient.Field(card, "active") is not { ValueKind: JsonValueKind.False },
            Expires: Lenient.At(card, "expires"))];
    }

    static CardRule Rule(WordBook w, JsonElement r) => new(
        Lenient.Text(r, "action")!,
        Lenient.Text(r, "label") ?? Lenient.Text(r, "action")!,
        Window(w, r),
        Amount(Lenient.Field(r, "per_action")),
        Amount(Lenient.Field(r, "per_window")),
        Lenient.Int(r, "count_per_window"),
        Outside: Lenient.Text(r, "outside") == "refuse" ? Outside.Refuse : Outside.Hold,
        ExtraRoom: Amount(Lenient.Field(r, "extra_room")),
        BaseLimit: Amount(Lenient.Field(r, "base_limit")),
        RoomEnds: Lenient.At(r, "room_window_end"));

    static CardTotal? Total(WordBook w, JsonElement? t) =>
        t is { ValueKind: JsonValueKind.Object } o && Amount(Lenient.Field(o, "limit")) is { } limit
            ? new(limit, Amount(Lenient.Field(o, "used")), Window(w, o), Amount(Lenient.Field(o, "extra_room")),
                Amount(Lenient.Field(o, "base_limit")), Lenient.At(o, "room_window_end"), Lenient.Text(o, "pending_text"),
                Lenient.Text(o, "unit_words")) { Remaining = Amount(Lenient.Field(o, "remaining")) }
            : null;

    /// <summary>Its count of calls; <c>used</c> is null when KIFF couldn't read it.</summary>
    static CallsTotal? Calls(WordBook w, JsonElement? c) =>
        c is { ValueKind: JsonValueKind.Object } o && Lenient.Int(o, "limit") is { } limit
            ? new(limit, Lenient.Int(o, "used"), Window(w, o), Lenient.Int(o, "extra_room"), Lenient.Int(o, "base_limit"),
                Lenient.At(o, "room_window_end"), Lenient.Text(o, "pending_text")) { Remaining = Lenient.Int(o, "remaining") is >= 0 and var r ? r : null }
            : null;

    /// <summary>An amount as KIFF gives it, <c>{minor, unit, scale}</c>; none without its integer.</summary>
    static KiffAmount? Amount(JsonElement? a) =>
        a is { ValueKind: JsonValueKind.Object } o && Lenient.Long(o, "minor") is { } minor
            ? new(minor, Lenient.Text(o, "unit"), Lenient.Int(o, "scale") ?? 0)
            : null;

    /// <summary>KIFF's window, in tafs cloud's words when it sent them (<c>window_words: {each, now}</c>).</summary>
    static CardWindow Window(WordBook w, JsonElement o)
    {
        var words = Lenient.Field(o, "window_words") ?? default;
        return CardWindow.Of(w, Lenient.Text(o, "window") ?? "", Lenient.Text(words, "each"), Lenient.Text(words, "now"));
    }
}
