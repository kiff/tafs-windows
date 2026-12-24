namespace Tafs.Core.Coach;

/// <summary>
/// A message written with no internet: in the chat, plainly not sent yet, until the internet is back and it goes by itself, or
/// Don't send puts its words back in the box. It has its id from the start, so however often it's tried it's one message.
/// </summary>
public sealed record WaitingMessage(string Id, string Text, IReadOnlyList<PickedFile> Files)
{
    /// <summary>A file of its that can never go up: the message can't go as the person wrote it.</summary>
    public PickedFile? Stuck => Files.FirstOrDefault(f => f.Ready is null && f.Why is not null && !f.CanRetry);

    public bool FilesUp => Files.All(f => f.Ready is not null);

    public IReadOnlyList<string> FileIds => Files.Where(f => f.Ready is not null).Select(f => f.Ready!.Id).ToList();
}

/// <summary>What waits in one conversation goes as one message, in the order it was written.</summary>
public static class Waiting
{
    /// <summary>
    /// The next message to go: the first that waits, with those after it that fit beside it, under the first one's id. A run at
    /// work takes what's written meanwhile another way, so two are never sent one behind the other. One that was tried before
    /// (<paramref name="tried"/>) goes as it was, since tafs cloud may have it under its id.
    /// </summary>
    public static (WaitingMessage Message, int Count) Next(IReadOnlyList<WaitingMessage> waiting, int limit, string? tried)
    {
        var (whole, count) = (waiting[0], 1);
        if (whole.Id == tried) return (whole, 1);
        foreach (var then in waiting.Skip(1))
        {
            var text = whole.Text.Trim().Length == 0 ? then.Text : then.Text.Trim().Length == 0 ? whole.Text : $"{whole.Text}\n{then.Text}";
            if (text.Length > limit || whole.Files.Count + then.Files.Count > FilePrep.PerMessage) break;
            (whole, count) = (whole with { Text = text, Files = [.. whole.Files, .. then.Files] }, count + 1);
        }
        return (whole, count);
    }
}
