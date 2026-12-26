namespace Tafs.Core.Coach;

/// <summary>
/// What somebody unfolded in a chat: Details on a card, what an answer did. A chat is drawn whole again with each read of it, every few
/// seconds while something waits, so what's open is kept here and each fold drawn again stands as they left it.
/// </summary>
public sealed class OpenFolds
{
    readonly HashSet<string> open = [];

    public bool IsOpen(string fold) => open.Contains(fold);

    public void Set(string fold, bool isOpen)
    {
        if (isOpen) open.Add(fold);
        else open.Remove(fold);
    }

    /// <summary>Another chat, or signed out: every fold is closed again.</summary>
    public void Clear() => open.Clear();
}
