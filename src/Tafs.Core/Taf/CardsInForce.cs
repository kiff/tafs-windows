using System.Text.Json;
using Tafs.Core.Approvals;
using Tafs.Core.NeedsYou;
using Tafs.Core.Words;

namespace Tafs.Core.Taf;

/// <summary>What's left of a limit, in KIFF's words ("14 of 20 left today"), and how much of it as a part of one, for its meter.</summary>
/// <param name="Of">The Card's own line for that total, so nobody reads "of 20" without knowing twenty of what; none where KIFF doesn't say.</param>
public sealed record LimitLeft(string Words, double Part, string? Of = null);

/// <summary>A heading of the tab, in KIFF's words where it sent them, with its lines.</summary>
public sealed record CardTabGroup(string Heading, IReadOnlyList<string> Lines);

/// <summary>
/// A taf's Card tab as drawn (design/card-tab-three-ways, B): the band with what asks its person first, large, its smaller terms and what's
/// left of each limit; what goes ahead, the first few in sight and the rest one tap away; and at the foot what it can't.
/// </summary>
/// <param name="Asks">What asks first and what's handed to its person; empty where nothing does.</param>
/// <param name="Terms">The Cards' own terms on what asks, small: how long a request waits, a total.</param>
/// <param name="Nothing">KIFF's word that nothing asks, and that it only reads: said by KIFF alone, and never worked out from an empty list.</param>
public sealed record CardTab(IReadOnlyList<CardTabGroup> Asks, IReadOnlyList<string> Terms, IReadOnlyList<string> Nothing, IReadOnlyList<LimitLeft> Limits,
    CardTabGroup? Ahead, IReadOnlyList<string> More, CardTabGroup? Cant);

/// <summary>
/// What a taf may do by all its Cards in force, as KIFF draws it now (<c>GET /v1/me/agents/{agent}/card-lines?include=use</c>): the lines its
/// approval was read in, by the same code, and what's left of each limit. Every word and every figure is KIFF's.
/// </summary>
public static class CardsInForce
{
    public static string Path(string agent) => $"/v1/me/agents/{CloudRead.PathPart(agent)}/card-lines?include=use";

    /// <summary>How many lines of what goes ahead stand in sight before the rest is one tap away.</summary>
    public const int InSight = 4;

    /// <summary>
    /// The tab, or none, and then the Cards are drawn as before: a KIFF without this answer, a taf with no Card in force, lines that KIFF says it
    /// couldn't read or word (<c>unread</c>), or any line this PC can't read whole. Never fewer lines with nothing said.
    /// </summary>
    public static CardTab? Read(WordBook w, JsonElement answer)
    {
        if (answer.ValueKind != JsonValueKind.Object || Lenient.Field(answer, "unread") is { ValueKind: not JsonValueKind.Null }) return null;
        var lines = MayDo.Read(answer);
        if (lines.Count == 0) return null;
        var headings = Headings(w, answer);
        IReadOnlyList<MayDoLine> Of(MayDoGroup g) => lines.Where(l => l.Group == g && !l.Folded).ToList();

        // What asks is said large; the Cards' terms on it, small beneath, unless they're all there is to say.
        var asks = new List<CardTabGroup>();
        var terms = new List<string>();
        foreach (var g in new[] { MayDoGroup.AsksFirst, MayDoGroup.HandsToYou })
        {
            var own = Of(g).Where(l => l.Category != Term).Select(l => l.Words).ToList();
            var small = Of(g).Where(l => l.Category == Term).Select(l => l.Words).ToList();
            if (own.Count == 0) (own, small) = (small, []);
            if (own.Count > 0) asks.Add(new(headings[g], own));
            terms.AddRange(small);
        }
        var goes = Of(MayDoGroup.GoesAhead).Select(l => l.Words).ToList();
        // One over is shown, not folded: "1 more" takes the room of the line it hides.
        var sight = goes.Count > InSight + 1 ? InSight : goes.Count;
        // What KIFF folds stays one tap away, each under its own group's heading, so that nothing's permission is lost from sight altogether.
        var folded = lines.Where(l => l.Folded).Select(l => l.Group == MayDoGroup.GoesAhead ? l.Words : headings[l.Group] + ": " + l.Words);
        var cant = Of(MayDoGroup.Cant).Select(l => l.Words).ToList();
        var said = new[] { Said(answer, "asks_none"), Said(answer, "only_reads") };
        return new CardTab(asks, terms,
            // Only where no line asks: a word that nothing does, beside one that does, is KIFF's to mend and never ours to show.
            asks.Count == 0 && said[0] is not null ? said.OfType<string>().ToList() : [], Limits(answer),
            goes.Count > 0 ? new(headings[MayDoGroup.GoesAhead], goes.Take(sight).ToList()) : null, goes.Skip(sight).Concat(folded).ToList(),
            cant.Count > 0 ? new(headings[MayDoGroup.Cant], cant) : null);
    }

    /// <summary>Why KIFF has no lines for the Cards in force, in its own sentence (<c>unread_words</c>): said above the Cards as they were signed.</summary>
    public static string? Unread(JsonElement answer) =>
        answer.ValueKind == JsonValueKind.Object && Lenient.Field(answer, "unread") is { ValueKind: not JsonValueKind.Null } ? Said(answer, "unread_words") : null;

    /// <summary>The category of a Card's own term among the lines.</summary>
    const string Term = "limit";

    /// <summary>Each group's heading as its lines say it (<c>group_words</c>), so a Card is read in one language; else the app's own word for it.</summary>
    static Dictionary<MayDoGroup, string> Headings(WordBook w, JsonElement answer) => Enum.GetValues<MayDoGroup>().ToDictionary(g => g, g =>
        Lenient.Array(answer, "category_lines").Where(l => l.ValueKind == JsonValueKind.Object && Lenient.Text(l, "group") == MayDo.Id(g))
            .Select(l => Said(l, "group_words")).FirstOrDefault(s => s is not null) ?? w.Get("may_do." + MayDo.Id(g)));

    /// <summary>
    /// The limits that say what's left of them (<c>left_words</c>), each with its meter only where KIFF read it (<c>status: ok</c>) and its figures
    /// are a part of a whole: one kept for each item, or one that couldn't be read, has no single rest and draws nothing.
    /// </summary>
    static IReadOnlyList<LimitLeft> Limits(JsonElement answer) => Lenient.Array(answer, "limits").Where(l => l.ValueKind == JsonValueKind.Object)
        .Select(l => Lenient.Text(l, "status") == "ok" && Said(l, "left_words") is { } words && Lenient.Long(l, "limit") is > 0 and var most
            && Lenient.Long(l, "remaining") is { } left && left >= 0 && left <= most ? new LimitLeft(words, (double)left / most, Said(l, "of_words")) : null).OfType<LimitLeft>().ToList();

    static string? Said(JsonElement of, string field) =>
        Lenient.Text(of, field) is { } said && ServedWords.Shows(said) ? KiffHeld.Visible(said).Trim() : null;
}
