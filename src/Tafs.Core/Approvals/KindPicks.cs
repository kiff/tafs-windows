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
    readonly Dictionary<string, string> why = [];

    /// <summary>
    /// Moved on by every change of the picks: a preview read is taken only at the count it was read for, so a late answer for
    /// picks since taken back and said again never replaces or drops the current one.
    /// </summary>
    public long Seq { get; private set; }

    /// <summary>Why the person's picks on <paramref name="draft"/> were dropped (<c>kindPickWhy</c>): KIFF's reason, or the Card changed.</summary>
    public string? WhyFor(AgentDraft draft) => why.GetValueOrDefault(ToolKinds.PickKey(draft));

    static readonly IReadOnlyDictionary<string, ToolKind> None = new Dictionary<string, ToolKind>();

    /// <summary>The picks kept for <paramref name="draft"/>: none is empty.</summary>
    public IReadOnlyDictionary<string, ToolKind> For(AgentDraft draft) => picks.GetValueOrDefault(ToolKinds.PickKey(draft), None);

    public bool IsEmpty => picks.Count == 0 && previews.Count == 0 && why.Count == 0;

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
        why.Remove(key);
        Seq++;
        if (next.Count == 0) picks.Remove(key);
        else picks[key] = next;
        return true;
    }

    /// <summary>
    /// A preview read for the picks under <paramref name="key"/> (<c>readKindPreview</c>), taken only if the picks are still those,
    /// unchanged since (<paramref name="seq"/>, <see cref="Seq"/> when it was asked for): a late answer for earlier picks changes
    /// nothing. Read at this id and version, it's kept and drawn. Refused (<paramref name="refused"/>, KIFF's reason), or read at
    /// another version, the picks go with it, as on the iPhone and the Mac, and why is kept (<paramref name="changed"/> for a
    /// changed Card).
    /// </summary>
    public void TookPreview(string key, IReadOnlyDictionary<string, ToolKind> readFor, long seq, AgentDraft? read, string? refused, string changed)
    {
        if (seq != Seq || !picks.TryGetValue(key, out var now) || !ToolKinds.SamePicks(now, readFor)) return;
        if (read is not null && ToolKinds.PickKey(read) == key)
        {
            previews[key] = (readFor, read);
            return;
        }
        picks.Remove(key);
        previews.Remove(key);
        why[key] = read is not null ? changed : refused ?? changed;
    }

    /// <summary>
    /// The draft read again (<c>readCardDraft</c>): a pick kept for it that its grant no longer serves (<c>kind_choices</c>) is dropped,
    /// and with it the preview read for the picks, so the confirm never signs it.
    /// </summary>
    public void TookDraft(AgentDraft draft)
    {
        var key = ToolKinds.PickKey(draft);
        if (!picks.TryGetValue(key, out var now)) return;
        var rows = ToolKinds.Rows(draft.Cards);
        var kept = now.Where(p => rows.Any(r => r.Action == p.Key && r.Choices.Contains(p.Value))).ToDictionary(p => p.Key, p => p.Value);
        if (kept.Count == now.Count) return;
        previews.Remove(key);
        Seq++;
        if (kept.Count == 0) picks.Remove(key);
        else picks[key] = kept;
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
        why.Clear();
    }
}
