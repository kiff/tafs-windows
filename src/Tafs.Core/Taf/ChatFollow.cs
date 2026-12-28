using Tafs.Core.Coach;

namespace Tafs.Core.Taf;

/// <summary>
/// How often a thread (a taf's chat, Coach's) is read again while something happens in it: the scale review's finding 4
/// (kiff/tafs <c>docs/scale.md</c>). A Windows PC gets no push, so it polls, but only while the thread
/// moves, a card waits that a phone may answer, or Coach is still to go on from one (<see cref="Follows"/>): every 2 s for the first minute after its last change, then every 15 s, then every minute after 10 minutes, each
/// wait jittered ±20% so windows don't read in step. Thirty minutes with no change, it stops: opening the tab again, F5,
/// writing, or coming back to the window while the run still works reads again and starts over. A card that waits is read every
/// <see cref="Waiting"/> from then on: its yes can come from the phone hours later, and until it's read "Decline" stands beside it.
/// </summary>
public sealed class ChatFollow
{
    /// <summary>The wait while the thread has just changed: its answer is likely streaming in.</summary>
    public static readonly TimeSpan Fast = TimeSpan.FromSeconds(2);

    /// <summary>How long after its last change the thread is read at <see cref="Fast"/>.</summary>
    public static readonly TimeSpan FastFor = TimeSpan.FromMinutes(1);

    /// <summary>The wait once the thread has been quiet a minute.</summary>
    public static readonly TimeSpan Slow = TimeSpan.FromSeconds(15);

    /// <summary>After this long quiet, the wait is <see cref="Slowest"/>.</summary>
    public static readonly TimeSpan SlowFor = TimeSpan.FromMinutes(10);

    /// <summary>The wait for a thread quiet more than <see cref="SlowFor"/>.</summary>
    public static readonly TimeSpan Slowest = TimeSpan.FromMinutes(1);

    /// <summary>After this long quiet, what was awaited isn't followed any more until it moves: the cap. An open chat is still read, seldom (<see cref="Quiet"/>).</summary>
    public static readonly TimeSpan StopAfter = TimeSpan.FromMinutes(30);

    /// <summary>The wait after that for a card that waits on the person, and for an open chat with nothing awaited: twelve reads an hour, and only by a window that's open on it.</summary>
    public static readonly TimeSpan Waiting = TimeSpan.FromMinutes(5);

    /// <summary>How far each wait is moved, either way, as a share of it.</summary>
    public const double Jitter = 0.2;

    /// <summary>
    /// The wait for a chat that's open with nothing awaited in it. A taf says things by itself, a run's result or a purchase that went
    /// through, and this PC is told of none: read at <see cref="Waiting"/>'s pace, it shows without the chat being opened again.
    /// <paramref name="unit"/> is a random number in [0, 1).
    /// </summary>
    public static TimeSpan Quiet(double unit) => Waiting * (1 - Jitter + 2 * Jitter * Math.Clamp(unit, 0, 1));

    /// <summary>
    /// The tabs of a taf's page that its chat goes on being read for: the Chat, and the Activity, whose own words come only when it's
    /// read again and which has nothing else to tell it that a run began or ended (<see cref="RunMoved"/>).
    /// </summary>
    public static bool ReadsFor(TafTab tab) => tab is TafTab.Chat or TafTab.Activity;

    /// <summary>Whether a window that comes back to the front reads its open chat: once, and not within a minute of the last read.</summary>
    public static bool ReadsOnReturn(DateTimeOffset? readAt, DateTimeOffset now) => readAt is not { } at || now - at >= Slowest;

    /// <summary>
    /// Whether an open chat is drawn again after a read. One that the clock made (<paramref name="byClock"/>) draws only what it changed:
    /// drawn whole every few seconds with nothing new, the chat lost the words somebody had selected and the button the keyboard was on.
    /// Any other read, behind a press, Send or a refresh, always draws: whoever asked for it may have changed the page first.
    /// </summary>
    public static bool Draws(bool byClock, ChatRead was, ChatRead now) => !byClock || was != now;

    /// <summary>
    /// The wait before a thread is read again after <paramref name="missed"/> reads in a row that didn't come: 2, 4, 8, then 16 s, and
    /// none after the fifth, whose reason stays said. None with no internet either: it's read once that's back. Without it, a chat
    /// whose first read failed had nothing to be followed by, and stayed so until somebody opened it again.
    /// </summary>
    public static TimeSpan? AfterMissed(int missed, bool internet) =>
        internet && missed is > 0 and < 5 ? TimeSpan.FromSeconds(1 << missed) : null;

    DateTimeOffset? since;
    string? last;

    /// <summary>Nothing followed: the next read starts over at <see cref="Fast"/>.</summary>
    public void Reset() => (since, last) = (null, null);

    /// <summary>When each answered card, with nothing written since, was first seen here.</summary>
    readonly Dictionary<string, DateTimeOffset> answersSeen = [];

    /// <summary>Another chat: a card's id is its own chat's.</summary>
    public void Forget()
    {
        Reset();
        answersSeen.Clear();
    }

    /// <summary>
    /// How long until a chat that stands open is read again, a taf's or Coach's: what's awaited in it as <see cref="Next"/> says, and
    /// with nothing awaited, or after half an hour with no change, seldom (<see cref="Quiet"/>), and never not at all. A turn that nobody
    /// here began, by a line written on the phone or by the taf's own hour, has nothing else to show it.
    /// </summary>
    public TimeSpan Wait(bool awaited, string signature, DateTimeOffset now, double unit, bool cardWaits = false)
    {
        // What it was is kept while it's awaited, so it isn't read fast again until it moves.
        if (awaited) return Next(signature, now, unit, cardWaits) ?? Quiet(unit);
        Reset();
        return Quiet(unit);
    }

    /// <summary>
    /// <see cref="Follows"/>, and an answered card with nothing written since for <see cref="GoesOnFor"/> from when it was first seen
    /// here, too: tafs cloud may tell Coach of a yes only as a chat is read, long after it was given, and Coach goes on then.
    /// </summary>
    public bool FollowsSeen(CoachThread? thread, DateTimeOffset now)
    {
        var goesOn = false;
        foreach (var card in thread?.Shown.Where(s => GoesOn(thread, s)) ?? [])
        {
            if (!answersSeen.TryGetValue(card.Ref, out var seen)) answersSeen[card.Ref] = seen = now;
            goesOn |= now - seen < GoesOnFor;
        }
        return goesOn || Follows(thread, now);
    }

    /// <summary>
    /// After a read whose thread is still moving (a run works, a message waits): the wait before the next read, or none to
    /// stop. <paramref name="signature"/> is the thread as read (<see cref="Signature"/>); a different one is a change.
    /// <paramref name="unit"/> is a random number in [0, 1) for the jitter. While a card waits (<paramref name="cardWaits"/>), it never stops.
    /// </summary>
    public TimeSpan? Next(string signature, DateTimeOffset now, double unit, bool cardWaits = false)
    {
        if (since is null || signature != last) (since, last) = (now, signature);
        var quiet = now - since.Value;
        if (quiet >= StopAfter && !cardWaits) return null;
        var wait = quiet < FastFor ? Fast : quiet < SlowFor ? Slow : quiet < StopAfter ? Slowest : Waiting;
        return wait * (1 - Jitter + 2 * Jitter * Math.Clamp(unit, 0, 1));
    }

    /// <summary>
    /// What tells one read of a thread from the next: its messages (how many, the last one's time and length), its lines,
    /// the run at work, how many sent messages still wait for it, what its run hasn't read, and each card with its answer and tafs cloud's marks on it
    /// (its connection done, what its approve signs, the version of its draft, a sign-in wider than the job, the taf or version it came to): a mark that wasn't known yet comes with a later read.
    /// </summary>
    public static string Signature(CoachThread? thread, int waiting)
    {
        if (thread is null) return $"none|{waiting}";
        var end = thread.Messages.Count > 0 ? thread.Messages[^1] : null;
        // A run's result card that changes (a new run's, or one that fills in) moves it too.
        var results = string.Join(",", thread.Results.Select(r => $"{r.Id}:{r.State}:{r.Result is not null}:{r.Answer?.Length}"));
        var unread = thread.Steering is { } steering ? $"{steering.Run}:{steering.Status}:{steering.Untaken.Count}:{steering.Held is not null}:{steering.NotSent.Count}" : "";
        var cards = string.Join(",", thread.Shown.Select(s => $"{s.Ref}:{s.Card.Waits}:{s.Answer?.State}:{s.Answer?.Words}:{s.Answer?.Outcome}:{s.Card.ConnectionDone}:{s.Card.Signs}:{s.Card.Wider}:{s.Card.Ended}:{s.Card.DraftVersion}"));
        return $"{thread.Messages.Count}|{end?.At.ToUnixTimeMilliseconds()}|{end?.Text.Length}|{thread.Lines.Count}|{thread.WorkingRun ?? thread.Working}|{waiting}|{results}|{cards}|{unread}";
    }

    /// <summary>
    /// Whether a run of the taf began or ended between two reads of its chat: the run at work, and each result card's state, never the words
    /// that come meanwhile. Its Activity is read again then: that has no read of its own, and went on saying that a run works long after
    /// its end. The page's first read says nothing of a change.
    /// </summary>
    public static bool RunMoved(CoachThread? was, CoachThread? now) => was is not null && now is not null && Runs(was) != Runs(now);

    static string Runs(CoachThread thread) =>
        $"{thread.WorkingRun ?? thread.Working}|{string.Join(",", thread.Results.Select(r => $"{r.Id}:{r.State}"))}";

    /// <summary>
    /// Whether an approval or a sign-in waits on the person: it can be answered on their phone, and nothing tells this PC. Questions
    /// aren't followed: they're answered where they're written.
    /// </summary>
    public static bool CardWaits(CoachThread? thread) =>
        thread?.Shown.Any(s => s.Card is { Waits: "owner", Kind: "approval" or "sign_in" } && s.Answer is null && !ApprovalCard.Replaced(thread, s.Card.Id)) == true;

    /// <summary>How long after a card's answer Coach is waited for.</summary>
    public static readonly TimeSpan GoesOnFor = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Whether what the person typed is the last thing written in the thread, sent moments ago: its run may not say it's at work yet,
    /// and a thread read just then has nothing else that moves. Read on until something follows it, or its run failed. What's said in
    /// a call answers nobody who typed, so its turns are passed over. One that waits with its run (<see cref="Steering.Waits"/>) has no
    /// answer yet either, however long that takes.
    /// </summary>
    public static bool Unanswered(CoachThread? thread, DateTimeOffset now) =>
        thread?.Steering?.Waits == true || thread is { Failed: null } && thread.Messages.LastOrDefault(m => !m.From.Spoken()) is { From: ChatFrom.Owner } last && now - last.At < GoesOnFor
        && !thread.Shown.Any(s => s.FirstAt > last.At);

    /// <summary>
    /// Whether a thread with no run at work is read again all the same: a card waits (<see cref="CardWaits"/>), the person's message
    /// has no answer yet (<see cref="Unanswered"/>), or a card was just answered and nothing was written since. Coach goes on from
    /// the answer by itself, a moment later, and nobody writes to it.
    /// </summary>
    public static bool Follows(CoachThread? thread, DateTimeOffset now) => CardWaits(thread) || Unanswered(thread, now)
        || thread?.Shown.Any(s => GoesOn(thread, s) && now - s.Answer!.At < GoesOnFor) == true;

    /// <summary>Whether Coach is still to go on from a card's answer: nothing was written since.</summary>
    static bool GoesOn(CoachThread thread, ShownCard s) =>
        s.Card.Kind is "approval" or "sign_in" && s.Answer?.At is { } at && !thread.Messages.Any(m => m.At > at);
}

/// <summary>
/// What a read of a chat came to, for <see cref="ChatFollow.Draws"/>: tafs cloud's whole answer as it was sent, so nothing that a chat
/// shows is left out of a list here; why it couldn't be read; how many sent messages still wait for it; and the day, which its headers name.
/// </summary>
public readonly record struct ChatRead(string? Answer, string? Error, int Sent, DateOnly Day);
