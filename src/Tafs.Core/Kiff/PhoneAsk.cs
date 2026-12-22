namespace Tafs.Core.Kiff;

/// <summary>How one ask came out, for the screen that sent it.</summary>
public enum PhoneAskEnd
{
    /// <summary>The phone signed it: what the screen shows is read again.</summary>
    Approved,
    /// <summary>KIFF's <c>401</c>: the session ended.</summary>
    SignedOut,
    /// <summary>Declined, cancelled, refused, not sent, or no answer: <see cref="PhoneAsk.State"/> says which.</summary>
    NotApproved,
    /// <summary>The screen that sent it is gone, or an ask is already on its way: nothing more to do.</summary>
    Dropped,
}

/// <summary>An act's ask sent, read again and cancelled, as the session (<see cref="AskFlow"/>).</summary>
public sealed record PhoneAskCalls(Func<Task<Sent>> Send, Func<Asked, Task<Checked>> Read, Func<Asked, Task<Checked>> Cancel);

/// <summary>
/// One act asked of the phone, from the tap to its end, for every screen whose Approve asks (<see cref="DoorAnswer.AskPhone"/>):
/// it's sent once, read again every few seconds until it's over or past its end, and cancelled from here. A screen draws
/// <see cref="State"/> (<see cref="HeldAskScreen.Shown"/>) at each <paramref name="changed"/>. <paramref name="here"/> says whether
/// the screen still stands for the session that asked.
/// </summary>
public sealed class PhoneAsk(PhoneAskCalls calls, Func<bool> here, Action changed, Func<DateTimeOffset>? clock = null, Func<TimeSpan, Task>? wait = null)
{
    /// <summary>How often an open ask is read again: the phone's answer shows within this.</summary>
    public static readonly TimeSpan ReadEvery = TimeSpan.FromSeconds(3);

    readonly Func<DateTimeOffset> now = clock ?? (() => DateTimeOffset.UtcNow);
    readonly Func<TimeSpan, Task> pause = wait ?? Task.Delay;

    /// <summary>Where the ask is: none before the first, and none again once it's cancelled.</summary>
    public HeldAsk? State { get; private set; }

    /// <summary>Whether an ask is being sent, or waits on the phone.</summary>
    public bool Waits => State is { Sending: true } || State?.Asked is { } asked && !asked.Status.IsOver() && !AskLines.PastGrace(asked, now());

    /// <summary>How the ask with this id ended, from a read or from Cancel.</summary>
    (string Id, PhoneAskEnd End)? ended;

    /// <summary>Asks the phone, and waits for its answer: its end is told here once, a cancelled one's too. One at a time: a second tap sends nothing.</summary>
    public async Task<PhoneAskEnd> AskAsync()
    {
        if (Waits) return PhoneAskEnd.Dropped;
        Show(new(Sending: true));
        Sent sent;
        try { sent = await calls.Send(); }
        catch (Exception) { sent = new(SentKind.Failed); }
        if (!here())
        {
            // Gone while it was being sent: one that reached the phone is cancelled at once, never left to expire there.
            if (sent is { Kind: SentKind.Asked, Asked: { } late }) await CalledAsync(calls.Cancel, late);
            return PhoneAskEnd.Dropped;
        }
        if (sent is { Kind: SentKind.Asked, Asked: { } asked })
        {
            Show(new(Asked: asked));
            return await WaitAsync(asked.Id);
        }
        Show(sent.Kind switch
        {
            SentKind.Refused => new(Refused: sent.Refused, RefusedPhone: sent.RefusedPhone),
            SentKind.SignedOut or SentKind.NotAsked => null,
            _ => new(Failed: true),
        });
        return sent.Kind == SentKind.SignedOut ? PhoneAskEnd.SignedOut : PhoneAskEnd.NotApproved;
    }

    /// <summary>
    /// This PC's Cancel. Refused, or not answered, the ask is read again for how it ended: only KIFF's word ends it here, and
    /// <see cref="AskAsync"/> tells it.
    /// </summary>
    public async Task CancelAsync()
    {
        if (State?.Asked is not { } asked || asked.Status.IsOver()) return;
        var read = await CalledAsync(calls.Cancel, asked);
        if (read.Kind == CheckedKind.Failed && Current(asked.Id)) read = await CalledAsync(calls.Read, asked);
        Take(asked.Id, read);
    }

    async Task<PhoneAskEnd> WaitAsync(string id)
    {
        // Never longer than an ask lasts, whatever end KIFF gave.
        var last = now() + AskLines.Longest + AskLines.Grace;
        while (Current(id) && !AskLines.PastGrace(State!.Asked!, now()) && now() < last)
        {
            await pause(ReadEvery);
            if (Current(id)) Take(id, await CalledAsync(calls.Read, State!.Asked!));
        }
        if (ended is { } e && e.Id == id) return e.End;
        if (!Current(id)) return PhoneAskEnd.Dropped;
        // Past its end with no word: drawn again, so the screen says no answer came.
        changed();
        return PhoneAskEnd.NotApproved;
    }

    /// <summary>What a read or a cancel said, shown, and its end kept.</summary>
    void Take(string id, Checked read)
    {
        if (!Current(id)) return;
        if (read.Kind == CheckedKind.SignedOut)
        {
            ended = (id, PhoneAskEnd.SignedOut);
            Show(null);
            return;
        }
        if (read is not { Kind: CheckedKind.Now, Asked: { } fresh })
        {
            // Not answered: drawn again, for the time left.
            changed();
            return;
        }
        // KIFF names the phone when it's asked; a later read may not.
        var asked = fresh with { PhoneName = fresh.PhoneName.Length > 0 ? fresh.PhoneName : State!.Asked!.PhoneName };
        if (asked.Status.IsOver()) ended = (id, asked.Status == AskStatus.Done ? PhoneAskEnd.Approved : PhoneAskEnd.NotApproved);
        Show(asked.Status == AskStatus.Cancelled ? null : new(Asked: asked));
    }

    /// <summary>Whether ask <paramref name="id"/> is still this screen's, and open.</summary>
    bool Current(string id) => here() && State?.Asked is { } asked && asked.Id == id && !asked.Status.IsOver();

    void Show(HeldAsk? state)
    {
        State = state;
        changed();
    }

    static async Task<Checked> CalledAsync(Func<Asked, Task<Checked>> call, Asked asked)
    {
        try { return await call(asked); }
        catch (Exception) { return new(CheckedKind.Failed); }
    }
}
