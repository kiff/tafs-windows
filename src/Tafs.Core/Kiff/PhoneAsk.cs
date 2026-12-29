namespace Tafs.Core.Kiff;

/// <summary>How one ask came out, for the screen that sent it.</summary>
public enum PhoneAskEnd
{
    /// <summary>The phone signed it, and nothing says that its act wasn't done: what the screen shows is read again.</summary>
    Approved,
    /// <summary>The phone signed it, and whether its act was done isn't known: what the screen shows is read again, and nothing is said to be done.</summary>
    Unclear,
    /// <summary>KIFF's <c>401</c>: the session ended.</summary>
    SignedOut,
    /// <summary>Declined, cancelled, refused before the phone or after its yes, not sent, or no answer: <see cref="PhoneAsk.State"/> says which.</summary>
    NotApproved,
    /// <summary>The screen that sent it is gone, or an ask is already on its way: nothing more to do.</summary>
    Dropped,
}

/// <summary>An act's ask sent, read again and cancelled, as the session (<see cref="AskFlow"/>).</summary>
public sealed record PhoneAskCalls(Func<Task<Sent>> Send, Func<Asked, Task<Checked>> Read, Func<Asked, Task<Checked>> Cancel)
{
    /// <summary>The same request, sent on from an ask that ran out to the phone its person picked. None: no other phone is offered.</summary>
    public Func<Asked, OtherPhone, Task<Sent>>? SendOn { get; init; }
}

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

    /// <summary>
    /// Whether the ask is past its end and its last read failed: the phone may have answered, so nobody is told it didn't, and the
    /// next tap reads this ask again and never sends a second.
    /// </summary>
    public bool Unread => State is { Asked: { } asked } state && HeldAskScreen.Unread(state, asked, now());

    /// <summary>
    /// Whether this yes is the card's last: the taf's own Card. One that only connects its app isn't, since the Card is asked for next.
    /// </summary>
    public bool Last { get; init; }

    /// <summary>
    /// How long the last yes stays said while the chat doesn't have it yet: tafs cloud writes it there some seconds later, and until then
    /// the card would stand with "Decline" alone. Past it the card can be answered again, in case tafs cloud never heard.
    /// </summary>
    public static readonly TimeSpan StaysSaid = TimeSpan.FromSeconds(75);

    DateTimeOffset? approvedAt;

    /// <summary>How long its yes still stays said: none for one that isn't the last, wasn't given, or stood long enough.</summary>
    public TimeSpan? StandsFor => Last && approvedAt is { } at && StaysSaid - (now() - at) is { Ticks: > 0 } left ? left : null;

    /// <summary>The act that was asked, its path and its exact body: set where a card can come to ask for another one.</summary>
    public string Act { get; init; } = "";

    /// <summary>The name <see cref="Act"/> goes by.</summary>
    public static string ActOf(string path, byte[] body) => path + "\n" + Convert.ToBase64String(body);

    /// <summary>
    /// Whether a tap for <paramref name="act"/> reads this ask again: only for the very act it sent. A card drawn at another
    /// version since is another question, and a yes to the old one is never taken for it.
    /// </summary>
    public bool ReadsAgain(string act) => Unread && Act == act;

    /// <summary>How the ask with this id ended, from a read or from Cancel.</summary>
    (string Id, PhoneAskEnd End)? ended;

    /// <summary>Asks the phone, and waits for its answer: its end is told here once, a cancelled one's too. One at a time: a second tap sends nothing, and one after an <see cref="Unread"/> ask reads that one again.</summary>
    public async Task<PhoneAskEnd> AskAsync()
    {
        if (Waits) return PhoneAskEnd.Dropped;
        if (Unread) return await ReadAgainAsync(State!.Asked!);
        if (picked is { } phone && State?.Asked is { } ranOut)
        {
            picked = null;
            return await SendAsync(() => calls.SendOn!(ranOut, phone));
        }
        return await SendAsync(calls.Send);
    }

    /// <summary>The person's other phones that this act may be sent on to: only once its ask ran out, as KIFF lists them, with none chosen for them.</summary>
    public IReadOnlyList<OtherPhone> Others => calls.SendOn is not null && State is { Sending: false, Asked: { Status: AskStatus.Expired } asked } ? asked.Others : [];

    OtherPhone? picked;

    /// <summary>
    /// The phone its person picked among <see cref="Others"/>, and never this PC: the next <see cref="AskAsync"/> sends the same act on to
    /// it, so what follows its yes is what follows any. False, and nothing kept, for one that KIFF didn't list.
    /// </summary>
    bool Pick(OtherPhone phone)
    {
        if (!Others.Contains(phone)) return false;
        picked = phone;
        return true;
    }

    /// <summary>
    /// The person's tap on <paramref name="phone"/>: <paramref name="act"/>, which is what the card's own button does, sends this ask on to it.
    /// The pick is that one press's: where it stopped before anything was sent, the next press goes where it always does.
    /// </summary>
    public async Task SendOnAsync(OtherPhone phone, Func<Task> act)
    {
        if (!Pick(phone)) return;
        try { await act(); }
        finally { picked = null; }
    }

    /// <summary>Whether a tap for <paramref name="act"/> sends this ask on to the phone that was picked: only the very act that ran out.</summary>
    public bool GoesOn(string act) => picked is not null && Act == act;

    /// <summary>A phone was picked, and the card asks for something else by now: nothing is sent anywhere, and the card is drawn as it is.</summary>
    public bool Outrun(string act)
    {
        if (picked is null || Act == act) return false;
        picked = null;
        return true;
    }

    async Task<PhoneAskEnd> SendAsync(Func<Task<Sent>> send)
    {
        Show(new(Sending: true));
        Sent sent;
        try { sent = await send(); }
        catch (Exception) { sent = new(SentKind.Failed); }
        if (leaving || !here())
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
            SentKind.Refused => new(Refused: sent.Refused, RefusedPhone: sent.RefusedPhone, GoOn: sent.GoOn, RetryAt: sent.RetryAt),
            SentKind.SignedOut or SentKind.NotAsked or SentKind.NotNow => null,
            _ => new(Failed: true),
        });
        return sent.Kind switch { SentKind.SignedOut => PhoneAskEnd.SignedOut, SentKind.NotNow => PhoneAskEnd.Dropped, _ => PhoneAskEnd.NotApproved };
    }

    /// <summary>
    /// This PC's Cancel: only KIFF's word ends the ask. Refused (it ended on the phone first) or not answered, the wait goes on,
    /// and its next read says how it ended.
    /// </summary>
    public async Task CancelAsync()
    {
        // Signed already: there's nothing left to cancel.
        if (State?.Asked is not { } asked || asked.Status.IsOver() || asked.Status == AskStatus.Acting) return;
        Take(asked.Id, await CalledAsync(calls.Cancel, asked));
    }

    /// <summary>
    /// The screen that asked is being left: the ask is cancelled, and where KIFF doesn't take that, it's read once more, since the
    /// phone may have answered in between. How it ended: approved is never lost, one still being done is
    /// <see cref="PhoneAskEnd.Unclear"/>, and nothing is waited for after this.
    /// </summary>
    public async Task<PhoneAskEnd> LeaveAsync()
    {
        leaving = true;
        await CancelAsync();
        if (State?.Asked is { } asked && Current(asked.Id)) Take(asked.Id, await CalledAsync(calls.Read, asked));
        return ended?.End ?? (State?.Asked?.Status == AskStatus.Acting ? PhoneAskEnd.Unclear : PhoneAskEnd.Dropped);
    }

    /// <summary>Set by <see cref="LeaveAsync"/>: an ask still being sent is cancelled as it comes back.</summary>
    bool leaving;

    async Task<PhoneAskEnd> WaitAsync(string id)
    {
        // Never longer than an ask lasts, whatever end KIFF gave.
        var last = now() + AskLines.Longest + AskLines.Grace + AskLines.ActingFor;
        while (!leaving && Current(id) && !AskLines.PastGrace(State!.Asked!, now()) && now() < last)
        {
            await pause(ReadEvery);
            if (Current(id)) Take(id, await CalledAsync(calls.Read, State!.Asked!));
        }
        if (ended is { } e && e.Id == id) return e.End;
        if (!Current(id)) return PhoneAskEnd.Dropped;
        // Past its end with no word: drawn again, so the screen says no answer came.
        changed();
        return State?.Asked?.Status == AskStatus.Acting ? PhoneAskEnd.Unclear : PhoneAskEnd.NotApproved;
    }

    /// <summary>One more read of an ask whose end couldn't be read: how it ended, or that it still can't be read.</summary>
    async Task<PhoneAskEnd> ReadAgainAsync(Asked asked)
    {
        Show(State! with { Sending = true });
        Take(asked.Id, await CalledAsync(calls.Read, asked));
        if (ended is { } e && e.Id == asked.Id) return e.End;
        return Current(asked.Id) ? PhoneAskEnd.NotApproved : PhoneAskEnd.Dropped;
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
            // Not answered: drawn again, for the time left, and past it as an ask whose end isn't known.
            Show(State! with { Sending = false, LastReadFailed = true });
            return;
        }
        // KIFF names the phone when it's asked; a later read may not.
        var asked = fresh with { PhoneName = fresh.PhoneName.Length > 0 ? fresh.PhoneName : State!.Asked!.PhoneName };
        if (asked.Status == AskStatus.Done) approvedAt = now();
        if (asked.Status.IsOver()) ended = (id, asked.Status switch
        {
            AskStatus.Done => PhoneAskEnd.Approved,
            AskStatus.Unclear => PhoneAskEnd.Unclear,
            _ => PhoneAskEnd.NotApproved,
        });
        Show(asked.Status == AskStatus.Cancelled ? null : new(Asked: asked));
    }

    /// <summary>Whether ask <paramref name="id"/> is still this screen's, and open.</summary>
    bool Current(string id) => here() && State?.Asked is { } asked && asked.Id == id && !asked.Status.IsOver();

    /// <summary>
    /// Keeps where the ask is, and has it drawn when that's something else: a read every few seconds says the same until the phone
    /// answers, and drawing it each time would close what the person has open on the card and be read out again. A read that failed
    /// shows nothing by itself: past the ask's end, <see cref="WaitAsync"/> has it drawn.
    /// </summary>
    void Show(HeldAsk? state)
    {
        var same = state is not null && State is { } was && state with { LastReadFailed = was.LastReadFailed } == was;
        State = state;
        if (!same) changed();
    }

    static async Task<Checked> CalledAsync(Func<Asked, Task<Checked>> call, Asked asked)
    {
        try { return await call(asked); }
        catch (Exception) { return new(CheckedKind.Failed); }
    }
}
