using System.Text.Json;
using Tafs.Core.Approvals;
using Tafs.Core.Taf;

namespace Tafs.Core.Coach;

/// <summary>
/// The drafts whose lines changed on a card already drawn, as Android's <c>draftsChanged</c>: KIFF completes a draft seconds after its
/// card came, and a press on the way down would land on lines nobody has read. Its Approve rests for <see cref="HeldFor"/>, and the card
/// says that it changed. The version drawn is still the only one signed; this is for the person's eyes.
/// </summary>
public sealed class DraftChanges(Func<DateTimeOffset>? clock = null)
{
    public static readonly TimeSpan HeldFor = TimeSpan.FromSeconds(3);

    readonly Func<DateTimeOffset> now = clock ?? (() => DateTimeOffset.UtcNow);
    readonly Dictionary<string, DateTimeOffset> changed = [];

    /// <summary>
    /// A draft was read again. Whether its lines aren't the ones drawn before: a new version that reads the same changes nothing for
    /// whoever reads it, and one read for the first time replaces nothing.
    /// </summary>
    public bool Took(AgentDraft? before, AgentDraft read)
    {
        if (before is null || before.Id != read.Id || before.Version == read.Version && before.Coach?.Digest == read.Coach?.Digest || Reads(before) == Reads(read)) return false;
        changed[read.Id] = now();
        return true;
    }

    /// <summary>
    /// A taf's dial was read again under the card of its change to <paramref name="version"/>: the same, where that change still waits
    /// and reads otherwise. One that went live or was replaced has no yes left to hold.
    /// </summary>
    public bool Took(string taf, int? version, TafKnob? before, TafKnob read)
    {
        if (before?.ShowsDraft(version) != true || !read.ShowsDraft(version) || before.DraftWords.SequenceEqual(read.DraftWords)) return false;
        changed[taf] = now();
        return true;
    }

    public bool Holds(string? draft) => draft is not null && changed.TryGetValue(draft, out var at) && now() - at < HeldFor;

    /// <summary>Another account: nothing of the last one's is held.</summary>
    public void Forget() => changed.Clear();

    /// <summary>All that a card draws of a draft: KIFF's lines by category, its Cards' own, the apps its yes connects, and Coach's own tools beside them.</summary>
    static string Reads(AgentDraft d) => JsonSerializer.Serialize(new { d.MayDoLines, Cards = d.Cards?.Select(c => c.Lines), d.Connections, d.Coach });
}
