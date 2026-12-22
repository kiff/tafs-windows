using Tafs.Core.Taf;

namespace Tafs.Core.Coach;

/// <summary>
/// Where a conversation is. With Coach: the newest, not read yet; a new one; a new one improving a taf; or a chat tafs cloud named.
/// With a taf: its one chat, or the trial's of it, which is another.
/// </summary>
public sealed record ChatPlace(string? Session = null, string? Improves = null, bool Newest = false, string? Taf = null, bool Trial = false)
{
    public static readonly ChatPlace Latest = new(Newest: true);
    public static readonly ChatPlace New = new();
    public static ChatPlace Improving(string taf) => new(Improves: taf);
    public static ChatPlace Chat(string session) => new(Session: session);
    public static ChatPlace WithTaf(string taf, bool trial) => new(Taf: taf, Trial: trial);
}

/// <summary>
/// What a person wrote and picked in one conversation, with Coach or a taf, and tafs cloud doesn't have: the words in the box, the files in
/// its tray, the message waiting for Coach to finish, and the ones that weren't taken. A page or a send holds the box itself,
/// never "the one on screen": two that turn out to be the same chat's become one, and <see cref="Now"/> finds it.
/// </summary>
public sealed class ChatBox
{
    internal ChatBox(ChatPlace place) => Place = place;

    internal ChatPlace Place;

    /// <summary>A message is on its way in a conversation with no name yet: the next new one is another.</summary>
    internal bool Sending;

    ChatBox? joined;

    /// <summary>What it holds beside the words changed: the page showing it draws it again, and leaves what's being typed alone.</summary>
    public event Action? Changed;

    /// <summary>Its words are about to change other than by typing: the page showing it keeps what's typed so far.</summary>
    public event Action? Rewriting;

    /// <summary>They changed: the page showing it draws them.</summary>
    public event Action? Rewritten;

    public void Tell() => Now.Changed?.Invoke();

    public string Words = "";
    public PickedFiles Files { get; } = new();

    /// <summary>The one message written while Coach sends or works, sent once it's done; none when nothing waits.</summary>
    public string? Queued;

    /// <summary>Messages tafs cloud didn't take, kept after the thread until Retry, Edit or Delete takes them.</summary>
    public List<UnsentMessage> Unsent = [];

    /// <summary>The message Edit put back in the words.</summary>
    public SentBefore Before { get; } = new();

    /// <summary>The box this one is now, once joined with another.</summary>
    public ChatBox Now => joined is { } to ? to.Now : this;

    /// <summary>Words tafs cloud didn't take, back in the box they were written in, before what's been written there since.</summary>
    public void GiveBack(string words)
    {
        Now.Rewriting?.Invoke();
        Now.Words = Both(words, Now.Words);
        Now.Rewritten?.Invoke();
    }

    /// <summary>This box is <paramref name="to"/> from now on: what it held goes with it, in the order it was written.</summary>
    internal void Join(ChatBox to, bool writtenFirst)
    {
        (to.Words, to.Queued) = writtenFirst
            ? (Both(Words, to.Words), Either(Queued, to.Queued))
            : (Both(to.Words, Words), Either(to.Queued, Queued));
        to.Unsent = writtenFirst ? [.. Unsent, .. to.Unsent] : [.. to.Unsent, .. Unsent];
        Files.Join(to.Files, writtenFirst);
        to.Before.Join(Before);
        (Words, Queued, Unsent, joined) = ("", null, [], to);
    }

    static string? Either(string? first, string? then) => first is null ? then : then is null ? first : Both(first, then);

    /// <summary>Both, the first written first: nothing the person wrote goes without them seeing it.</summary>
    static string Both(string first, string then) =>
        first.Trim().Length == 0 ? then : then.Trim().Length == 0 ? first : $"{first}\n{then}";
}

/// <summary>
/// The boxes while a person is signed in, one for each conversation with Coach and with a taf, from the moment it's opened until it's left for good, as
/// on every device. Naming a conversation never moves its box, so what's typed after Send stays; a sign-out ends them all.
/// </summary>
public sealed class ChatBoxes
{
    readonly List<ChatBox> kept = [];

    /// <summary>The conversation opened at <paramref name="place"/>: its own box as it was left, or an empty one.</summary>
    public ChatBox Open(ChatPlace place)
    {
        if (At(place) is { } there) return there;
        var box = new ChatBox(place);
        kept.Add(box);
        return box;
    }

    /// <summary>
    /// Another conversation is opened. What waited for Coach goes back in the words, never sent from a conversation that was left.
    /// The newest chat is opened by that name once, at launch: left before tafs cloud named it, what was written goes on in the
    /// new conversation, the one place it can still be found.
    /// </summary>
    public void Leave(ChatBox box)
    {
        box = box.Now;
        if (box.Queued is { } queued)
        {
            box.Queued = null;
            box.GiveBack(queued);
        }
        if (box.Place.Newest) Move(box, ChatPlace.New);
    }

    /// <summary>A message leaves <paramref name="box"/>: what's typed there now is this conversation's, and the next new one has its own.</summary>
    public void Sending(ChatBox box) => box.Now.Sending = box.Now.Place.Session is null;

    /// <summary>
    /// The conversation in <paramref name="box"/> is tafs cloud's chat <paramref name="session"/>. Where that chat has a box
    /// already, it's the one that stays, and what was written here since goes after what it held.
    /// </summary>
    public void Named(ChatBox box, string session)
    {
        box = box.Now;
        if (!kept.Contains(box)) return;
        var place = ChatPlace.Chat(session);
        if (At(place) is { } noted && noted != box) Join(box, noted, writtenFirst: false);
        else (box.Place, box.Sending) = (place, false);
    }

    /// <summary>The message that left <paramref name="box"/> made no chat: the box is again where it was opened.</summary>
    public void NotSent(ChatBox box)
    {
        box = box.Now;
        if (!box.Sending) return;
        box.Sending = false;
        Move(box, box.Place);
    }

    /// <summary>The chat <paramref name="box"/> is in has ended: what was written for it goes on in the new conversation.</summary>
    public void Ended(ChatBox box) => Move(box.Now, ChatPlace.New);

    /// <summary>The chat was deleted for good, and what was written for it goes too.</summary>
    public void Deleted(string session) => kept.RemoveAll(b => b.Place == ChatPlace.Chat(session));

    /// <summary>The network is back: the files that didn't go up go now, in every conversation, on screen or not.</summary>
    public Task RetryFilesAsync() => Task.WhenAll(kept.ToList().Select(b => b.Files.RetryAsync()));

    /// <summary>Signed out: nothing written for the last account stays, and a send of theirs that ends later finds no box here.</summary>
    public void Forget()
    {
        foreach (var box in kept) box.Files.Forget();
        kept.Clear();
    }

    /// <summary>Joined with the box already there, written first since it was left first; a box with a message on its way waits for its answer.</summary>
    void Move(ChatBox box, ChatPlace place)
    {
        box.Place = place;
        if (box.Sending || !kept.Contains(box)) return;
        if (kept.Find(b => b != box && !b.Sending && b.Place == place) is { } there) Join(box, there, writtenFirst: true);
    }

    void Join(ChatBox box, ChatBox to, bool writtenFirst)
    {
        box.Join(to, writtenFirst);
        kept.Remove(box);
    }

    ChatBox? At(ChatPlace place) => kept.Find(b => !b.Sending && b.Place == place);
}
