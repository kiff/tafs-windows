using System.Text.Json;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Approvals;

/// <summary>A group KIFF puts a draft's line in (design/card-lines.md), in the order the approval draws them.</summary>
public enum MayDoGroup { GoesAhead, AsksFirst, HandsToYou, Cant }

/// <summary>One line of what a taf may do for this job, as KIFF serves it on the draft: its group, its category's id, its words.</summary>
/// <param name="Folded">KIFF's mark: the line stands under Details, on the same card and word for word.</param>
public sealed record MayDoLine(MayDoGroup Group, string Category, string Words, bool Folded = false)
{
    /// <summary>The line's own terms, where KIFF lists them beside it (a Card that buys): exactly its words, in order. None: the line is one.</summary>
    public IReadOnlyList<MayDoTerm> Terms { get; init; } = [];

    /// <summary>Its group's heading and its category's name as KIFF words them beside it (<c>group_words</c>, <c>category_words</c>), in the Card's language; none from an older KIFF.</summary>
    public string? GroupWords { get; init; }
    public string? CategoryWords { get; init; }

    /// <summary>KIFF's mark (<c>in_sight</c>): the line stays on the face of a new taf's approval, above "What it may do".</summary>
    public bool InSight { get; init; }
}

/// <summary>One term of a line that says several.</summary>
/// <param name="Folded">KIFF's mark: it stands under Details, on the same card and word for word.</param>
/// <param name="InSight">KIFF's mark (<c>in_sight</c>): the term stays on the face of a new taf's approval.</param>
public sealed record MayDoTerm(string Words, bool Folded, bool InSight = false);

/// <summary>A line as drawn: KIFF's words, and its category's id.</summary>
/// <param name="Parts">What it says in sight, each part on a line of its own: its terms but the folded, or the line whole.</param>
public sealed record MayDoLineShown(string Words, string Category, IReadOnlyList<string> Parts);

/// <summary>A group as drawn: its title in the Card's language (<see cref="MayDo.Title"/>), and its lines as served.</summary>
public sealed record MayDoGroupShown(MayDoGroup Group, string Title, IReadOnlyList<MayDoLineShown> Lines);

/// <summary>What the Card being approved may do, as drawn: "What this taf may do", the groups that have a line, and the one-approval line.</summary>
/// <param name="Details">
/// What's one tap away, on the same card: the lines and the terms KIFF folds, as served, then what the lines above belong to, where that says more than
/// they do ("Read or navigate, results pages included").
/// </param>
public sealed record MayDoShown(string Heading, IReadOnlyList<MayDoGroupShown> Groups, IReadOnlyList<string> Details, string? OneApproval);

/// <summary>
/// KIFF's lines by category on a draft (<c>lines [{group, category, words}]</c>, cloud#733, tafs#3559), as the iPhone's
/// <c>MayDoLines</c> and Linux's <c>may_do_lines</c>. Every word is KIFF's or the shared words: nothing here is the app's own.
/// </summary>
public static class MayDo
{
    /// <summary>The groups' ids as KIFF serves them, in <see cref="MayDoGroup"/>'s order.</summary>
    static readonly string[] GroupIds = ["goes_ahead", "asks_first", "hands_to_you", "cant"];

    /// <summary>The categories that have a name (<c>card.category.&lt;id&gt;</c>), with no mapping.</summary>
    /// <summary>Their names stood under each line. "closed" and "unclear" only said the line again, so they're drawn nowhere.</summary>
    static readonly string[] Categories = ["read", "search", "change", "send", "identity", "data_out", "money"];

    /// <summary>A group's id as KIFF serves it.</summary>
    public static string Id(MayDoGroup g) => GroupIds[(int)g];

    /// <summary>
    /// A draft's lines, as KIFF serves them (<c>category_lines</c>; a top-level <c>lines</c> is no longer read, as KIFF no longer
    /// sends it), read whole or not at all: if one line has a group KIFF doesn't name, no category or no words (direction
    /// characters are no words), none is kept, and the approval draws the Cards' lines instead, so no permission is ever left
    /// unread. The draft still reads; anything that isn't a list is none.
    /// </summary>
    public static IReadOnlyList<MayDoLine> Read(JsonElement draft)
    {
        if (Lenient.Field(draft, "category_lines") is not { ValueKind: JsonValueKind.Array } list) return [];
        var read = new List<MayDoLine>();
        foreach (var l in list.EnumerateArray())
        {
            if (l.ValueKind != JsonValueKind.Object) return [];
            var group = Array.IndexOf(GroupIds, Lenient.Text(l, "group"));
            var category = Lenient.Text(l, "category")?.Trim();
            var words = Lenient.Text(l, "words") is { } said ? Tafs.Core.NeedsYou.KiffHeld.Visible(said).Trim() : null;
            // One line that doesn't read and none are kept: never a list with a permission missing.
            // A line whose words draw nothing is no line, and none are kept (table B, B2g/B2h).
            if (group < 0 || string.IsNullOrEmpty(category) || string.IsNullOrEmpty(words) || !ServedWords.Shows(words)) return [];
            // Only KIFF's own true folds a line: anything else, and an older KIFF, leaves it in sight.
            read.Add(new MayDoLine((MayDoGroup)group, category, words, Folds(l)) { Terms = Terms(l, words), GroupWords = Said(l, "group_words"), CategoryWords = Said(l, "category_words"), InSight = Marked(l) });
        }
        return read;
    }

    static string? Said(JsonElement l, string field) => Lenient.Text(l, field) is { } said && ServedWords.Shows(said) ? Tafs.Core.NeedsYou.KiffHeld.Visible(said).Trim() : null;

    /// <summary>A group's heading as KIFF words it on the group's own lines, so that a Card is read in one language, whatever the PC's; else the shared words.</summary>
    public static string Title(WordBook w, IReadOnlyList<MayDoLine> lines, MayDoGroup g) =>
        lines.Where(l => l.Group == g).Select(l => l.GroupWords).FirstOrDefault(said => said is not null) ?? w.Get("may_do." + Id(g));

    static bool Folds(JsonElement e) => Lenient.Field(e, "folded") is { ValueKind: JsonValueKind.True };

    /// <summary>KIFF's own true alone marks a line or a term as staying in sight: anything else, and an older KIFF, doesn't.</summary>
    static bool Marked(JsonElement e) => Lenient.Field(e, "in_sight") is { ValueKind: JsonValueKind.True };

    /// <summary>
    /// A line's terms (<c>terms [{kind, words, folded}]</c>), only where together they're <paramref name="line"/> word for word, as KIFF
    /// joins them. The line is what's signed, so it's never cut here: terms that say anything else are none, and it's drawn whole.
    /// Only how it buys (<c>fills_in</c>) may fold: a figure, a total, a way to pay, a shop, an address or what asks stays in sight whatever its mark.
    /// </summary>
    static IReadOnlyList<MayDoTerm> Terms(JsonElement l, string line)
    {
        if (Lenient.Field(l, "terms") is not { ValueKind: JsonValueKind.Array } list) return [];
        var terms = new List<MayDoTerm>();
        foreach (var t in list.EnumerateArray())
            if (t.ValueKind == JsonValueKind.Object && Lenient.Text(t, "words") is { } said && ServedWords.Shows(said))
                terms.Add(new MayDoTerm(Tafs.Core.NeedsYou.KiffHeld.Visible(said).Trim(), Lenient.Text(t, "kind") == "fills_in" && Folds(t), Marked(t)));
        return string.Join(" · ", terms.Select(t => t.Words)) == line ? terms : [];
    }

    /// <summary>A line's terms under Details: those KIFF folds, unless that's all of them, as with a card's lines.</summary>
    static IEnumerable<string> FoldedOf(MayDoLine l) => l.Terms.All(t => t.Folded) ? [] : l.Terms.Where(t => t.Folded).Select(t => t.Words);

    static IReadOnlyList<string> InSight(MayDoLine l) =>
        l.Terms.All(t => t.Folded) ? [l.Words] : [.. l.Terms.Where(t => !t.Folded).Select(t => t.Words)];

    /// <summary>
    /// What the approval's Card draws for <paramref name="draft"/>: the lines of the draft as shown. With the person's picks
    /// that's KIFF's preview for them once it's read (a preview with none is drawn from its Cards, never the unpicked draft's
    /// lines); until it's read, the draft as drafted, as its Cards' lines are, and Approve reads the preview again instead of
    /// signing. The Card approved next is the draft as KIFF sent it, with no "One approval": this one signs the connection, and the Card's is still to come. None: the Card's own lines, as before.
    /// </summary>
    public static MayDoShown? Drawn(WordBook w, AgentDraft draft, KindPicks picks, bool next) =>
        Shown(w, (next ? draft : picks.PreviewOf(draft) ?? draft).MayDoLines) is not { } shown ? null
            : next ? shown with { OneApproval = null } : shown;

    /// <summary>
    /// The lines as the approval draws them (design/card-lines-apple-mockup): the groups that have a line, in order, each line as
    /// served; none with no lines, and the Card is drawn from its Cards as before. A line KIFF folds stands under Details; were they all
    /// folded, none is, since a card that says nothing is nothing to say yes to.
    /// </summary>
    public static MayDoShown? Shown(WordBook w, IReadOnlyList<MayDoLine> lines)
    {
        if (lines.Count == 0) return null;
        var above = lines.Where(l => !l.Folded).ToList();
        if (above.Count == 0) above = [.. lines];
        var groups = Enum.GetValues<MayDoGroup>()
            .Select(g => (g, above.Where(l => l.Group == g).ToList()))
            .Where(x => x.Item2.Count > 0)
            .Select(x => new MayDoGroupShown(x.g, Title(w, lines, x.g),
                x.Item2.Select(l => new MayDoLineShown(l.Words, l.Category, InSight(l))).ToList()))
            .ToList();
        var details = lines.Except(above).Select(l => l.Words).Concat(above.SelectMany(FoldedOf))
            .Concat(groups.SelectMany(g => g.Lines).Select(l => l.Category).Distinct().Where(Categories.Contains)
                .Select(c => above.Where(l => l.Category == c).Select(l => l.CategoryWords).FirstOrDefault(said => said is not null) ?? w.Get("card.category." + c))).ToList();
        return new MayDoShown(w.Get("may_do.heading"), groups, details, w.Get("may_do.one_approval"));
    }
}
