using System.Text.Json;
using Tafs.Core.Taf;
using Tafs.Core.Words;

namespace Tafs.Core.Approvals;

/// <summary>A group KIFF puts a draft's line in (design/card-lines.md), in the order the approval draws them.</summary>
public enum MayDoGroup { GoesAhead, AsksFirst, HandsToYou, Cant }

/// <summary>One line of what a taf may do for this job, as KIFF serves it on the draft: its group, its category's id, its words.</summary>
public sealed record MayDoLine(MayDoGroup Group, string Category, string Words);

/// <summary>A line as drawn: KIFF's words, its category's id, and that category's name (none for an id KIFF adds later).</summary>
public sealed record MayDoLineShown(string Words, string Category, string? CategoryName);

/// <summary>A group as drawn: its title in the shared words, and its lines as served.</summary>
public sealed record MayDoGroupShown(MayDoGroup Group, string Title, IReadOnlyList<MayDoLineShown> Lines);

/// <summary>What the Card being approved may do, as drawn: "What this taf may do", the groups that have a line, and the one-approval line.</summary>
public sealed record MayDoShown(string Heading, IReadOnlyList<MayDoGroupShown> Groups, string? OneApproval);

/// <summary>
/// KIFF's lines by category on a draft (<c>lines [{group, category, words}]</c>, cloud#733, tafs#3559), as the iPhone's
/// <c>MayDoLines</c> and Linux's <c>may_do_lines</c>. Every word is KIFF's or the shared words: nothing here is the app's own.
/// </summary>
public static class MayDo
{
    /// <summary>The groups' ids as KIFF serves them, in <see cref="MayDoGroup"/>'s order.</summary>
    static readonly string[] GroupIds = ["goes_ahead", "asks_first", "hands_to_you", "cant"];

    /// <summary>The categories that have a name (<c>card.category.&lt;id&gt;</c>), with no mapping.</summary>
    static readonly string[] Categories = ["read", "search", "change", "send", "identity", "data_out", "money", "closed", "unclear"];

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
            read.Add(new MayDoLine((MayDoGroup)group, category, words));
        }
        return read;
    }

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
    /// served with its category's name; none with no lines, and the Card is drawn from its Cards as before.
    /// </summary>
    public static MayDoShown? Shown(WordBook w, IReadOnlyList<MayDoLine> lines)
    {
        if (lines.Count == 0) return null;
        var groups = Enum.GetValues<MayDoGroup>()
            .Select(g => (g, lines.Where(l => l.Group == g).ToList()))
            .Where(x => x.Item2.Count > 0)
            .Select(x => new MayDoGroupShown(x.g, w.Get("may_do." + Id(x.g)),
                x.Item2.Select(l => new MayDoLineShown(l.Words, l.Category,
                    Categories.Contains(l.Category) ? w.Get("card.category." + l.Category) : null)).ToList()))
            .ToList();
        return new MayDoShown(w.Get("may_do.heading"), groups, w.Get("may_do.one_approval"));
    }
}
