namespace Tafs.Core.Coach;

/// <summary>A file picked for a message: going up, ready to go, or why it can't.</summary>
public sealed class PickedFile(string name)
{
    public string Name = name;
    public ChatFile? Ready;
    public string? Why;
    public bool Uploading => Ready is null && Why is null;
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

    public int Room => Now.Gone ? 0 : FilePrep.Room(All.Count);

    public PickedFile Add(string name)
    {
        var file = new PickedFile(name);
        Now.files.Add(file);
        return file;
    }

    public void Remove(PickedFile file) => Now.files.Remove(file);

    /// <summary>Taken with a message: those files leave; one that failed stays, to remove.</summary>
    public void Sent(IReadOnlyList<string> sent) => Now.files.RemoveAll(f => f.Ready is { } ready && sent.Contains(ready.Id));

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
