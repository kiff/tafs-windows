namespace Tafs.Core.Coach;

/// <summary>A file picked for a message: going up, ready to go, or why it can't.</summary>
public sealed class PickedFile(string name)
{
    public string Name = name;
    public ChatFile? Ready;
    public string? Why;
    public bool Uploading => Ready is null && Why is null;

    /// <summary>Sends its bytes up, which it keeps until they're there: its file, or why not. None for one that can never go.</summary>
    public Func<Task<(ChatFile? Ready, string? Why)>>? Up;

    /// <summary>A photo as it goes, kept while it's in the tray so it opens there before it's sent; none for any other file.</summary>
    public byte[]? Picture;

    /// <summary>It didn't go up, and may yet: Retry, or the network coming back.</summary>
    public bool CanRetry => Why is not null && Up is not null;

    /// <summary>The network came back while it was going up: if that fails, it goes once more.</summary>
    internal bool Again;
}

/// <summary>
/// The files picked for one conversation's next message. An upload holds its own file, so it settles that one whatever is on
/// screen, and wherever its files went once two conversations turned out to be one (<see cref="Now"/>).
/// </summary>
public sealed class PickedFiles
{
    List<PickedFile> files = [];
    PickedFiles? joined;

    /// <summary>The files these are now, once joined with another conversation's.</summary>
    public PickedFiles Now => joined is { } to ? to.Now : this;

    public IReadOnlyList<PickedFile> All => Now.files;

    /// <summary>Signed out: nothing is added to them, or sent up, any more.</summary>
    public bool Gone { get; private set; }

    /// <summary>The ready files' ids, for the message about to go: as many as one carries, the rest stay for the next.</summary>
    public IReadOnlyList<string> Ready => All.Where(f => f.Ready is not null).Select(f => f.Ready!.Id).Take(FilePrep.PerMessage).ToList();

    /// <summary>Whether a file is still going up: Send waits, so a message never leaves one just attached behind.</summary>
    public bool Uploading => All.Any(f => f.Uploading);

    /// <summary>A file went up, or couldn't: whichever tray shows these draws them again.</summary>
    public event Action? Changed;

    public void Tell() => Now.Changed?.Invoke();

    /// <summary>
    /// Send waits: a file is going up, or one couldn't. A message never goes without a file the person sees above it: they send
    /// it up again, or take it away.
    /// </summary>
    public bool HoldsSend => All.Any(f => f.Ready is null);

    /// <summary>Up it goes, the first time or again; whichever tray shows it says how it stands.</summary>
    public async Task SendUpAsync(PickedFile file)
    {
        if (Now.Gone || file.Up is not { } up) return;
        do
        {
            (file.Again, file.Why) = (false, null);
            Tell();
            (file.Ready, file.Why) = await up();
        }
        while (file.Ready is null && file.Again && Now.files.Contains(file));
        // There: its bytes are let go.
        if (file.Ready is not null) file.Up = null;
        Tell();
    }

    /// <summary>
    /// The network is back: every one that didn't go up and may yet goes once more. One still going up may have started without
    /// a network, and no other change will say so: if it fails, it goes once more too.
    /// </summary>
    public Task RetryAsync()
    {
        foreach (var going in All.Where(f => f is { Ready: null, Why: null, Up: not null })) going.Again = true;
        return Task.WhenAll(All.Where(f => f.CanRetry).ToList().Select(SendUpAsync));
    }

    public int Room => Now.Gone ? 0 : FilePrep.Room(All.Count);

    public PickedFile Add(string name)
    {
        var file = new PickedFile(name);
        Now.files.Add(file);
        return file;
    }

    public void Remove(PickedFile file) => Now.files.Remove(file);

    /// <summary>They go with a message, out of the tray as it leaves: a chat opened again meanwhile never sends them twice.</summary>
    public IReadOnlyList<PickedFile> Take(IReadOnlyList<string> going)
    {
        var taken = Now.files.Where(f => f.Ready is { } ready && going.Contains(ready.Id)).ToList();
        Now.files.RemoveAll(taken.Contains);
        return taken;
    }

    /// <summary>Their message wasn't taken: back where they were, first. Signed out since, they stay gone.</summary>
    public void PutBack(IReadOnlyList<PickedFile> taken)
    {
        if (!Now.Gone) Now.files.InsertRange(0, taken);
    }

    internal void Join(PickedFiles to, bool pickedFirst)
    {
        to.files = pickedFirst ? [.. files, .. to.files] : [.. to.files, .. files];
        (files, joined) = ([], to);
    }

    public void Forget()
    {
        Now.files.Clear();
        Now.Gone = true;
    }
}
