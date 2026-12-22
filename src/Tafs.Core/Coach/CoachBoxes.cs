using Tafs.Core.Taf;

namespace Tafs.Core.Coach;

/// <summary>Where a conversation with Coach is: the newest, not read yet; a new one; a new one improving a taf; or a chat tafs cloud named.</summary>
public sealed record CoachPlace(string? Session = null, string? Improves = null, bool Newest = false)
{
    public static readonly CoachPlace Latest = new(Newest: true);
    public static readonly CoachPlace New = new();
    public static CoachPlace Improving(string taf) => new(Improves: taf);
    public static CoachPlace Chat(string session) => new(Session: session);
}

/// <summary>
/// What a person wrote and picked in one conversation with Coach and tafs cloud doesn't have: the words in the box, the files in
/// its tray, the message waiting for Coach to finish, and the ones that weren't taken. A page or a send holds the box itself,
/// never "the one on screen": two that turn out to be the same chat's become one, and <see cref="Now"/> finds it.
/// </summary>
public sealed class CoachBox
{
    internal CoachBox(CoachPlace place) => Place = place;

    internal CoachPlace Place;

    /// <summary>A message is on its way in a conversation with no name yet: the next new one is another.</summary>
    internal bool Sending;

    CoachBox? joined;

    public string Words = "";
    public PickedFiles Files { get; } = new();

    /// <summary>The one message written while Coach sends or works, sent once it's done; none when nothing waits.</summary>
    public string? Queued;

    /// <summary>Messages tafs cloud didn't take, kept after the thread until Retry, Edit or Delete takes them.</summary>
    public List<UnsentMessage> Unsent = [];

    /// <summary>The message Edit put back in the words.</summary>
    public SentBefore Before { get; } = new();

    /// <summary>The box this one is now, once joined with another.</summary>
    public CoachBox Now => joined is { } to ? to.Now : this;

    /// <summary>Words tafs cloud didn't take, back in the box they were written in, before what's been written there since.</summary>
    public void GiveBack(string words) => Now.Words = Both(words, Now.Words);

    /// <summary>This box is <paramref name="to"/> from now on: what it held goes with it, in the order it was written.</summary>
    internal void Join(CoachBox to, bool writtenFirst)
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
/// Coach's boxes while a person is signed in, one for each conversation, from the moment it's opened until it's left for good, as
/// on every device. Naming a conversation never moves its box, so what's typed after Send stays; a sign-out ends them all.
/// </summary>
public sealed class CoachBoxes
{
    readonly List<CoachBox> kept = [];

    /// <summary>The conversation opened at <paramref name="place"/>: its own box as it was left, or an empty one.</summary>
    public CoachBox Open(CoachPlace place)
    {
        if (At(place) is { } there) return there;
        var box = new CoachBox(place);
        kept.Add(box);
        return box;
    }

    /// <summary>
    /// Another conversation is opened. What waited for Coach goes back in the words, never sent from a conversation that was left.
    /// The newest chat is opened by that name once, at launch: left before tafs cloud named it, what was written goes on in the
    /// new conversation, the one place it can still be found.
    /// </summary>
    public void Leave(CoachBox box)
    {
        box = box.Now;
        if (box.Queued is { } queued)
        {
            box.Queued = null;
            box.GiveBack(queued);
        }
        if (box.Place.Newest) Move(box, CoachPlace.New);
    }

    /// <summary>A message leaves <paramref name="box"/>: what's typed there now is this conversation's, and the next new one has its own.</summary>
    public void Sending(CoachBox box) => box.Now.Sending = box.Now.Place.Session is null;

    /// <summary>
    /// The conversation in <paramref name="box"/> is tafs cloud's chat <paramref name="session"/>. Where that chat has a box
    /// already, it's the one that stays, and what was written here since goes after what it held.
    /// </summary>
    public void Named(CoachBox box, string session)
    {
        box = box.Now;
        if (!kept.Contains(box)) return;
        var place = CoachPlace.Chat(session);
        if (At(place) is { } noted && noted != box) Join(box, noted, writtenFirst: false);
        else (box.Place, box.Sending) = (place, false);
    }

    /// <summary>The message that left <paramref name="box"/> made no chat: the box is again where it was opened.</summary>
    public void NotSent(CoachBox box)
    {
        box = box.Now;
        if (!box.Sending) return;
        box.Sending = false;
        Move(box, box.Place);
    }

    /// <summary>The chat <paramref name="box"/> is in has ended: what was written for it goes on in the new conversation.</summary>
    public void Ended(CoachBox box) => Move(box.Now, CoachPlace.New);

    /// <summary>The chat was deleted for good, and what was written for it goes too.</summary>
    public void Deleted(string session) => kept.RemoveAll(b => b.Place == CoachPlace.Chat(session));

    /// <summary>Signed out: nothing written for the last account stays, and a send of theirs that ends later finds no box here.</summary>
    public void Forget()
    {
        foreach (var box in kept) box.Files.Forget();
        kept.Clear();
    }

    /// <summary>Joined with the box already there, written first since it was left first; a box with a message on its way waits for its answer.</summary>
    void Move(CoachBox box, CoachPlace place)
    {
        box.Place = place;
        if (box.Sending || !kept.Contains(box)) return;
        if (kept.Find(b => b != box && !b.Sending && b.Place == place) is { } there) Join(box, there, writtenFirst: true);
    }

    void Join(CoachBox box, CoachBox to, bool writtenFirst)
    {
        box.Join(to, writtenFirst);
        kept.Remove(box);
    }

    CoachBox? At(CoachPlace place) => kept.Find(b => !b.Sending && b.Place == place);
}
