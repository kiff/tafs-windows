namespace Tafs.Core.Approvals;

/// <summary>
/// The person's kinds on an approval's Card, and KIFF's previews for them (<c>kindPicks</c>, <c>kindPreviews</c>), each by
/// <see cref="ToolKinds.PickKey"/> (the draft's id and version), so a changed Card asks again. Cleared at sign-out and at an
/// account switch, with the panel's drafts.
/// </summary>
public sealed class KindPicks
{
    readonly Dictionary<string, IReadOnlyDictionary<string, ToolKind>> picks = [];
    readonly Dictionary<string, (IReadOnlyDictionary<string, ToolKind> ReadFor, AgentDraft Shown)> previews = [];

    static readonly IReadOnlyDictionary<string, ToolKind> None = new Dictionary<string, ToolKind>();

    /// <summary>The picks kept for <paramref name="draft"/>: none is empty.</summary>
    public IReadOnlyDictionary<string, ToolKind> For(AgentDraft draft) => picks.GetValueOrDefault(ToolKinds.PickKey(draft), None);

    public bool IsEmpty => picks.Count == 0 && previews.Count == 0;

    /// <summary>
    /// The person says a tool KIFF doesn't know only reads, on the Card of <paramref name="draft"/> (<c>pickKind</c>): kept only where
    /// the row offers it, and any preview read for other picks is dropped, so the confirm refuses until one is read for these.
    /// Saying it again takes it back. True when the picks changed, so a preview is read.
    /// </summary>
    public bool SayReads(AgentDraft draft, string action)
    {
        var key = ToolKinds.PickKey(draft);
        var now = For(draft);
        IReadOnlyDictionary<string, ToolKind> next;
        if (now.TryGetValue(action, out var k) && k == ToolKind.Read)
            next = now.Where(p => p.Key != action).ToDictionary(p => p.Key, p => p.Value);
        else if (ToolKinds.SayReads(ToolKinds.Rows(draft.Cards), now, action) is { } said) next = said;
        else return false;
        previews.Remove(key);
        if (next.Count == 0) picks.Remove(key);
        else picks[key] = next;
        return true;
    }

    /// <summary>A preview read for the picks under <paramref name="key"/> (<c>readKindPreview</c>): kept only if the picks are still those and the draft read is that id and version. A failed read keeps none.</summary>
    public void TookPreview(string key, IReadOnlyDictionary<string, ToolKind> readFor, AgentDraft? read)
    {
        if (!picks.TryGetValue(key, out var now) || !ToolKinds.SamePicks(now, readFor)) return;
        if (read is not null && ToolKinds.PickKey(read) == key) previews[key] = (readFor, read);
        else previews.Remove(key);
    }

    /// <summary>The preview drawn for <paramref name="draft"/>: only one read for exactly the picks kept now.</summary>
    public AgentDraft? PreviewOf(AgentDraft draft)
    {
        var key = ToolKinds.PickKey(draft);
        return picks.TryGetValue(key, out var now) && previews.TryGetValue(key, out var p) && ToolKinds.SamePicks(p.ReadFor, now) ? p.Shown : null;
    }

    /// <summary>What the Card step's confirm of <paramref name="draft"/> carries (<see cref="ToolKinds.ToConfirm"/>).</summary>
    public (bool Ok, KindsPicked? Picked) ToConfirm(AgentDraft draft)
    {
        var key = ToolKinds.PickKey(draft);
        return ToolKinds.ToConfirm(draft, picks.GetValueOrDefault(key), previews.TryGetValue(key, out var p) ? p : null);
    }

    public void Clear()
    {
        picks.Clear();
        previews.Clear();
    }
}
