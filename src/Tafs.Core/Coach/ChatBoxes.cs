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

    /// <summary>Its route takes a message's id, so one sent twice is one. Not a trial's, nor the first message that improves a taf.</summary>
    public bool TakesId => !Trial && Improves is null;
}

/// <summary>
/// What a person wrote and picked in one conversation, with Coach or a taf, and tafs cloud doesn't have: the words in the box, the files in
/// its tray, the message waiting for Coach to finish, and the ones that weren't taken. A page or a send holds the box itself,
/// never "the one on screen": two that turn out to be the same chat's become one, and <see cref="Now"/> finds it.
/// </summary>
public sealed class ChatBox
{
    internal ChatBox(ChatPlace place) => Place = place;

    public ChatPlace Place { get; internal set; }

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

    /// <summary>Messages written with no internet, in order: they go by themselves once it's back (<see cref="ChatBoxes.GoAsync"/>).</summary>
    public IReadOnlyList<WaitingMessage> Waiting => waiting;

    List<WaitingMessage> waiting = [];

    /// <summary>The one that was tried, and may have reached tafs cloud: it goes again as it was, never joined with another.</summary>
    string? tried;

    /// <summary>The one sending what waits here, one at a time; it goes with the box when this one is joined with another.</summary>
    internal object? GoingBy;

    /// <summary>The ids of what's on its way now.</summary>
    internal IReadOnlyList<string> OnItsWay = [];

    /// <summary>Whether this waiting message is on its way now: Don't send can't take it back, so it's drawn as going, with none.</summary>
    public bool Going(string id) => Now.OnItsWay.Contains(id);

    /// <summary>Written with no internet, with every file in the tray, up or not.</summary>
    public void Wait(string text, string id)
    {
        var box = Now;
        var files = box.Files.All.Take(FilePrep.PerMessage).ToList();
        foreach (var file in files) box.Files.Remove(file);
        box.waiting.Add(new(id, text, files));
        box.Tell();
    }

    /// <summary>A message that was on its way when the internet went, under the id it was sent under: it may have landed.</summary>
    public void WaitAgain(string text, string id, IReadOnlyList<PickedFile> files)
    {
        var box = Now;
        box.waiting.Insert(0, new(id, text, files));
        box.tried = id;
        box.Tell();
    }

    /// <summary>Don't send: its words are back in the box, and its files in the tray. Not while it's on its way.</summary>
    public bool DontSend(string id)
    {
        var box = Now;
        if (box.OnItsWay.Contains(id) || box.waiting.Find(m => m.Id == id) is not { } message) return false;
        box.waiting.Remove(message);
        box.Files.PutBack(message.Files);
        box.GiveBack(message.Text);
        box.Tell();
        return true;
    }

    internal (WaitingMessage Message, int Count) NextToGo(int limit) => Coach.Waiting.Next(waiting, limit, tried);

    /// <summary>It goes now, whole, and from here it's the one that waits, in place of the messages it was joined from: lost on the way, it
    /// may have landed, and goes again as it was.</summary>
    internal void Tried(WaitingMessage whole, IReadOnlyList<string> joined)
    {
        var at = waiting.FindIndex(m => joined.Contains(m.Id));
        waiting.RemoveAll(m => joined.Contains(m.Id));
        waiting.Insert(at, whole);
        (tried, OnItsWay) = (whole.Id, [.. OnItsWay.Except(joined), whole.Id]);
    }

    /// <summary>It went, or tafs cloud said no to it: it waits no more.</summary>
    internal void Went(IReadOnlyList<string> ids)
    {
        waiting.RemoveAll(m => ids.Contains(m.Id));
        tried = null;
    }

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

    /// <summary>
    /// Words the person was handed to send here (Coach's <c>ask_taf</c>): in the box ahead of what's typed there, and only once, so
    /// words that already open the box aren't put there again. Nothing is sent: the person sends them.
    /// </summary>
    public void PutAhead(string words)
    {
        var put = words.Trim();
        if (put.Length == 0 || Now.Words.TrimStart().StartsWith(put, StringComparison.Ordinal)) return;
        GiveBack(put);
    }

    /// <summary>This box is <paramref name="to"/> from now on: what it held goes with it, in the order it was written.</summary>
    internal void Join(ChatBox to, bool writtenFirst)
    {
        (to.Words, to.Queued) = writtenFirst
            ? (Both(Words, to.Words), Either(Queued, to.Queued))
            : (Both(to.Words, Words), Either(to.Queued, Queued));
        to.Unsent = writtenFirst ? [.. Unsent, .. to.Unsent] : [.. to.Unsent, .. Unsent];
        to.waiting = writtenFirst ? [.. waiting, .. to.waiting] : [.. to.waiting, .. waiting];
        to.tried ??= tried;
        to.GoingBy ??= GoingBy;
        to.OnItsWay = [.. to.OnItsWay, .. OnItsWay];
        Files.Join(to.Files, writtenFirst);
        to.Before.Join(Before);
        (Words, Queued, Unsent, waiting, tried, GoingBy, OnItsWay, joined) = ("", null, [], [], null, null, [], to);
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

    /// <summary>
    /// The internet is back: what waits goes now, in every conversation, on screen or not, until nothing waits there. An approval is
    /// never among them. What can't go as one message goes one after the other, each once the chat has answered the one before.
    /// Not reached again, it waits on, under the same id, while there's no internet, and is kept as not sent when there is; refused,
    /// it's kept as not sent, with why, and so is what was written after it.
    /// </summary>
    /// <param name="send">Sends it to where its conversation is, and says which chat it went into, or why it wasn't taken.</param>
    /// <param name="atWork">Whether an answer is being written there: two are never asked for at once.</param>
    /// <param name="pause">The wait before that is asked again, by how often it was.</param>
    public Task GoAsync(int limit, Func<ChatPlace, WaitingMessage, Task<(string? Session, Refusal? Why)>> send, Func<bool> online, string stuck,
        Func<ChatPlace, Task<bool>> atWork, Func<int, Task> pause) =>
        Task.WhenAll(kept.Where(b => b is { GoingBy: null, Waiting.Count: > 0 }).ToList().Select(b => GoAsync(b, limit, send, online, stuck, atWork, pause)));

    async Task GoAsync(ChatBox box, int limit, Func<ChatPlace, WaitingMessage, Task<(string? Session, Refusal? Why)>> send, Func<bool> online, string stuck,
        Func<ChatPlace, Task<bool>> atWork, Func<int, Task> pause)
    {
        var me = new object();
        box.GoingBy = me;
        // Joined meanwhile with a box somebody sends for already: what waits there is theirs to send.
        bool Mine() => Has(box) && box.Now.GoingBy == me;
        try
        {
            while (Mine() && box.Now.Waiting.Count > 0)
            {
                // One still on its way in a box joined with this one has its answer to come, too.
                for (var asked = 0; box.Now.OnItsWay.Count > 0 || await atWork(box.Now.Place); asked++)
                {
                    await pause(asked);
                    if (!Mine() || !online()) return;
                }
                // Signed out, or Don't send pressed, while the chat was looked at.
                if (!Mine() || box.Now.Waiting.Count == 0 || !await GoOneAsync(box.Now, limit, send, online, stuck)) return;
            }
        }
        finally
        {
            if (box.Now.GoingBy == me) box.Now.GoingBy = null;
        }
    }

    /// <summary>The next message goes. False when it waits on for the internet, or nobody is there for it any more.</summary>
    async Task<bool> GoOneAsync(ChatBox box, int limit, Func<ChatPlace, WaitingMessage, Task<(string? Session, Refusal? Why)>> send, Func<bool> online, string stuck)
    {
        var (message, count) = box.NextToGo(limit);
        var ids = box.Waiting.Take(count).Select(m => m.Id).ToList();
        box.OnItsWay = ids;
        // Whoever shows the chat draws it as going now, with no Don't send that would do nothing.
        box.Tell();
        try
        {
            foreach (var file in message.Files.Where(f => f.CanRetry || f.Uploading && f.Up is not null)) await box.Files.SendUpAsync(file);
            if (!Has(box)) return false;
            if (!message.FilesUp)
            {
                if (message.Stuck is null && !online()) return false;
                Keep(box, message, ids, new Refusal(message.Files.First(f => f.Ready is null).Why ?? stuck, Status: 400));
                return true;
            }
            box.Now.Tried(message, ids);
            ids = [message.Id];
            var (session, why) = await send(box.Now.Place, message);
            // Signed out meanwhile: nothing of the last account's is kept.
            if (!Has(box)) return false;
            if (why is null)
            {
                box.Now.Went(ids);
                if (session is not null) Named(box, session);
                box.Now.Tell();
                Went?.Invoke(box.Now);
                return true;
            }
            if (why.Status == 0 && !online() && box.Now.Place.TakesId)
            {
                box.Now.Tell();
                return false;
            }
            Keep(box, message, ids, why);
            return true;
        }
        finally
        {
            box.Now.OnItsWay = box.Now.OnItsWay.Except(ids).ToList();
            // No longer on its way: one that waits on is drawn with its Don't send again.
            box.Now.Tell();
        }
    }

    bool Has(ChatBox box) => kept.Contains(box.Now);

    /// <summary>What waited in a chat went: whoever shows that chat reads it again.</summary>
    public event Action<ChatBox>? Went;

    /// <summary>Something written waits for the internet, in any conversation: it's kept in the running app alone.</summary>
    public bool Waits => kept.Exists(b => b.Waiting.Count > 0);

    /// <summary>Something waits in a conversation with Coach, whose id a send needs.</summary>
    public bool WaitsForCoach => kept.Exists(b => b.Place.Taf is null && b.Waiting.Count > 0);

    /// <summary>It wasn't taken. What was written after it doesn't go without it: it's kept as not sent too, for the person to send again.</summary>
    static void Keep(ChatBox box, WaitingMessage message, IReadOnlyList<string> ids, Refusal why)
    {
        box = box.Now;
        List<WaitingMessage> notSent = [message, .. box.Waiting.Where(m => !ids.Contains(m.Id))];
        box.Went(box.Waiting.Select(m => m.Id).ToList());
        foreach (var m in notSent) box.Files.PutBack(m.Files);
        if (why.Consent) box.GiveBack(string.Join("\n", notSent.Select(m => m.Text).Where(t => t.Trim().Length > 0)));
        else foreach (var m in notSent) box.Unsent.Add(UnsentMessage.After(m.Text, why, DateTimeOffset.UtcNow, box.Place.TakesId ? m.Id : null, m.FileIds));
        box.Tell();
    }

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
