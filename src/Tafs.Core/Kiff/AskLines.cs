using System.Globalization;

namespace Tafs.Core.Kiff;

/// <summary>
/// What this PC says while its phone is asked (design/2026-12-15-computer-asks-phone.md, the computer's screen): the time left
/// to the ask's end, and one line once it ends, by the words' keys (<c>approval.ask_*</c>). The phone's name fills each line's
/// <c>{device}</c>, the countdown <c>{time}</c>.
/// </summary>
public static class AskLines
{
    /// <summary>How long KIFF keeps an ask open: no countdown shows more.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How long past its end an ask KIFF still says is open is waited on: past it, the card says no answer came, or, when the last
    /// read failed, that it couldn't be read (<see cref="HeldAskScreen.Unread"/>).
    /// </summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(30);

    /// <summary>How long KIFF waits to hear what a signed act came to, before it says that it isn't known.</summary>
    public static readonly TimeSpan ActingFor = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Whether <paramref name="asked"/>, still open by KIFF's last word, is past its end and <see cref="Grace"/> at
    /// <paramref name="now"/>, its end never later than <see cref="Longest"/> ahead. An end that isn't a time is never past.
    /// </summary>
    public static bool PastGrace(Asked asked, DateTimeOffset now) =>
        Asks.IsTime(asked.ExpiresAt)
        && DateTimeOffset.TryParse(asked.ExpiresAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var end)
        && now >= (end - now > Longest ? now + Longest : end) + Grace + (asked.Status == AskStatus.Acting ? ActingFor : TimeSpan.Zero);

    /// <summary>
    /// The time left to <paramref name="asked"/>'s end as minutes and seconds (<c>4:12</c>), the seconds rounded down, never below
    /// <c>0:00</c> and never past <see cref="Longest"/>. None for an end that isn't a time this app reads as one.
    /// </summary>
    public static string? Left(Asked asked, DateTimeOffset now)
    {
        if (!Asks.IsTime(asked.ExpiresAt) ||
            !DateTimeOffset.TryParse(asked.ExpiresAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var end))
            return null;
        var left = end - now;
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        if (left > Longest) left = Longest;
        var seconds = (long)Math.Floor(left.TotalSeconds);
        return string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}:{seconds % 60:00}");
    }

    /// <summary>
    /// The line for an ask that ended: approved, declined, no answer (expired), or, a device gone, that this PC can't approve.
    /// None while it's open, after this PC's own Cancel (the item goes back to its Send, still held), or for a word this app
    /// doesn't know, which is never shown as an end.
    /// </summary>
    public static string? EndKey(AskStatus status) => status switch
    {
        AskStatus.Done => "approval.ask_approved_on",
        AskStatus.NotDone => "approval.ask_approved_not_done",
        AskStatus.Unclear => "approval.ask_approved_unknown",
        AskStatus.Declined => "approval.ask_declined_on",
        AskStatus.Expired => "approval.ask_no_answer",
        AskStatus.Ended => CantApprove,
        // The grant changed while it waited: nothing was signed, and Ask again shows the new one.
        AskStatus.Stale => "approval.ask_stale",
        _ => null,
    };

    /// <summary>"This device can't approve. Approve on another device signed in to your account."</summary>
    const string CantApprove = "approval.device_can_not_approve_approve";

    /// <summary>
    /// Whether "Ask again" follows the end: after a decline, no answer, a change while it waited (stale), or a yes whose act wasn't
    /// done or isn't known to be; never after an approval or a device gone. A new ask needs a new yes, for what's true then, and it
    /// can be pressed only where the act still waits to be asked for.
    /// </summary>
    public static bool OffersAgain(AskStatus status) => status is AskStatus.Declined or AskStatus.Expired or AskStatus.Stale
        or AskStatus.NotDone or AskStatus.Unclear;

    /// <summary>
    /// The line for an ask KIFF didn't take, where it has its own: a pause, which only the phone lifts, and how it does; or the
    /// person's phone being signed out, and to sign in there again.
    /// </summary>
    public static string? RefusedKey(AskRefused refused) => refused switch
    {
        AskRefused.Paused => "approval.ask_paused",
        AskRefused.PhoneSignedOut => "approval.phone_signed_out",
        _ => null,
    };
}

/// <summary>
/// A held call's ask, as Needs you keeps it while this PC can't approve: being sent, KIFF's ask once it took it (open, then how it
/// ended), why KIFF didn't take it (with the phone it named in a pause), or that it didn't get there. <see cref="LastReadFailed"/>:
/// <see cref="Asked"/> is what KIFF said before a read that got no answer. Sending with an ask is that ask being read again.
/// </summary>
public sealed record HeldAsk(bool Sending = false, Asked? Asked = null, AskRefused? Refused = null, bool Failed = false, string RefusedPhone = "",
    bool LastReadFailed = false, GoOn GoOn = GoOn.Unsaid, DateTimeOffset? RetryAt = null);

/// <summary>
/// What the card shows for its ask: a line (who it went to, or how it ended), the countdown under it, and which buttons stand:
/// Approve, which sends it (<see cref="Asks"/>, off while <see cref="Busy"/>), Cancel while it's
/// open, "Ask again" after a decline or no answer, and "Check again" where its end couldn't be read. <see cref="AddPhone"/>: no phone can be asked (<see cref="SignDoor.After"/>),
/// so the screen offers to add this PC with one, and nothing moves until it's done.
/// </summary>
public sealed record AskShown(string? Line, string? Wait, bool Asks, bool Busy, bool Cancel, bool AskAgain, bool AddPhone = false, bool CheckAgain = false,
    bool Approved = false, bool Unclear = false)
{
    /// <summary>The person's other phones, once the ask ran out: listed as KIFF lists them, with none chosen or marked as likely.</summary>
    public IReadOnlyList<OtherPhone> Others { get; init; } = [];

    /// <summary>What stands before any ask on a PC with no phone yet: the same button, which adds one.</summary>
    public static readonly AskShown NoPhoneYet = new(null, null, Asks: true, Busy: false, Cancel: false, AskAgain: false, AddPhone: true);

    /// <summary>The button while the card can't be asked for yet: a request still being read, or rules not on the screen.</summary>
    public static readonly AskShown NotYet = new(null, null, Asks: true, Busy: true, Cancel: false, AskAgain: false);

    /// <summary>
    /// Whether the card's own Decline stands: before any ask, and once one ended with no yes, for a person who won't ask again. Not
    /// while the phone is being asked, where Cancel does, nor once it said yes, nor where its answer couldn't be read
    /// (<see cref="CheckAgain"/>) or what it came to isn't known (<see cref="Unclear"/>), since it may have been done.
    /// </summary>
    public bool Declinable => !Cancel && !Approved && !CheckAgain && !Unclear;

    /// <summary>Whether the button that asks stands, under any of its names.</summary>
    public bool Button => Asks || AskAgain || CheckAgain;

    /// <summary>What that button says. The same before any ask, whatever the card is: the yes is given on the phone.</summary>
    public string ButtonWords(Tafs.Core.Words.WordBook w) =>
        w.Get(CheckAgain ? "approval.check_again" : AskAgain ? "approval.ask_again" : "approval.approve");
}

public static class HeldAskScreen
{
    /// <summary>The phone's own names for the screens an ask stands on, the same words as here.</summary>
    public const string InNeedsYou = "needs_you.title", InCoach = "coach.title", InHome = "home.title",
        InHalt = "taf.halt.title", InHaltAll = "taf.halt.title_all";

    /// <summary>
    /// Whether a held call's Approve sends it to the phone as an ask: only when KIFF says it may (<c>askable</c>, by the rule
    /// KIFF holds the ask to: a purchase, a sealed fill, a hold past its time or one approving once can't pass is never offered,
    /// and a new version of a taf is where the phone draws one), and the hold and its taf's name read here, with KIFF's id and accounting version for the ask to name. This PC keeps no
    /// copy of KIFF's rule. The card and the ask itself both go by it.
    /// </summary>
    public static bool Offers(Tafs.Core.NeedsYou.HeldCall call) =>
        call is { KiffId: not null, AccountingVersion: not null, Askable: true, RefuseOnly: false };

    /// <summary>
    /// Whether <paramref name="asked"/> is past its end with its last read failed: how it ended isn't known here, and it's never
    /// said as no answer from the phone, which may have approved it.
    /// </summary>
    public static bool Unread(HeldAsk ask, Asked asked, DateTimeOffset now) =>
        ask.LastReadFailed && !asked.Status.IsOver() && AskLines.PastGrace(asked, now);

    /// <summary>
    /// The card's ask lines, in <paramref name="w"/>'s words, at <paramref name="now"/>. No ask, or this PC's own Cancel: the gate's
    /// button that asks, as before. Open: "Sent to {device}. Open tafs there to answer it." and the time left, with Cancel. Ended: its line
    /// (<see cref="AskLines.EndKey"/>), with "Ask again" only where <see cref="AskLines.OffersAgain"/>. Refused: KIFF's pause, with how it ends and Ask again, or no
    /// phone in its own words, with no way to ask again from here; anything else KIFF refused, or an ask that didn't get there,
    /// says it didn't go through and the button asks again. Asked too soon says from when it can be asked again.
    /// </summary>
    /// <param name="place">The screen on the phone where the same act is done, by its title's key (<see cref="InNeedsYou"/> and those beside it).</param>
    /// <param name="zone">The zone a time is said in.</param>
    /// <param name="cardInChat">What's asked about is a card of Coach's chat, which the phone has in the same chat: with no answer in
    /// time it still stands there, and a yes there counts. Not so of what this PC alone asked for.</param>
    public static AskShown Shown(Tafs.Core.Words.WordBook w, HeldAsk? ask, DateTimeOffset now, string place, TimeZoneInfo zone, bool cardInChat = false)
    {
        if (ask is null) return new(null, null, Asks: true, Busy: false, Cancel: false, AskAgain: false);
        if (ask is { Sending: true, Asked: null }) return new(null, null, Asks: true, Busy: true, Cancel: false, AskAgain: false);
        if (ask.Asked is { } asked)
        {
            var phone = asked.PhoneName;
            if (asked.Status == AskStatus.Cancelled) return new(null, null, Asks: true, Busy: false, Cancel: false, AskAgain: false);
            if (Unread(ask, asked, now))
                return new(w.Get("needs_you.request_not_read", ("why", "")).TrimEnd(), null,
                    Asks: false, Busy: ask.Sending, Cancel: false, AskAgain: false, CheckAgain: true);
            // Open past its end and the grace: no answer came, as KIFF's own expiry says it. One the phone signed is never said so.
            if (!asked.Status.IsOver() && AskLines.PastGrace(asked, now))
                asked = asked with { Status = asked.Status == AskStatus.Acting ? AskStatus.Unclear : AskStatus.Expired };
            if (asked.Status == AskStatus.Acting)
                return new(PhoneLine(w, "approval.ask_approved_finishing", phone), null, Asks: false, Busy: true, Cancel: false, AskAgain: false, Approved: true);
            if (!asked.Status.IsOver())
                return new(asked.Told == false ? w.Get("approval.no_phone_told") : PhoneLine(w, "approval.sent_to_device", phone),
                    AskLines.Left(asked, now) is { } left ? w.Get("approval.ask_wait_left", ("time", left)) : null,
                    Asks: false, Busy: false, Cancel: true, AskAgain: false);
            // Said as it is: nobody was told, which isn't the same as no answer.
            if (asked is { Status: AskStatus.Expired, Told: false })
                return new(w.Get("approval.no_phone_told"), null, Asks: false, Busy: false, Cancel: false, AskAgain: true) { Others = asked.Others };
            var ended = cardInChat && asked.Status == AskStatus.Expired ? "approval.ask_no_answer_in_chat" : AskLines.EndKey(asked.Status);
            return new(ended is { } end ? PhoneLine(w, end, phone) : null, null,
                Asks: false, Busy: false, Cancel: false, AskAgain: AskLines.OffersAgain(asked.Status), Approved: asked.Status == AskStatus.Done,
                Unclear: asked.Status == AskStatus.Unclear) { Others = asked.Others };
        }
        if (ask.Refused is { } refused && AskLines.RefusedKey(refused) is { } key)
            // Waiting never ends a pause: what does stands right after it, with Ask again for whoever has just lifted it. KIFF never
            // tells this PC that it's lifted, and an ask it refuses for the pause is no miss. A phone that's signed out says it whole.
            return new(PhoneLine(w, key, ask.RefusedPhone) + (refused == AskRefused.Paused ? " " + w.Get("approval.ask_paused_how") : ""), null,
                Asks: false, Busy: false, Cancel: false, AskAgain: true);
        // The minute after KIFF's time, unless it's a whole one: at the minute it says, the phone can be asked.
        if (ask is { Refused: AskRefused.TooSoon, RetryAt: { } from })
            return new(w.Get("approval.ask_too_soon", ("time", Coach.ChatTime.Deadline(WholeMinute(from), now, zone, w))), null,
                Asks: false, Busy: false, Cancel: false, AskAgain: true);
        if (ask.Refused is { } no && SignDoor.After(no, ask.GoOn) is var next and not DoorAnswer.AskPhone)
            return new(next switch
                {
                    DoorAnswer.OnPhone => w.Get("approval.go_on_on_phone", ("place", w.Get(place))),
                    DoorAnswer.NotYet => w.Get("approval.go_on_not_yet", ("place", w.Get(place))),
                    _ => w.Get("approval.device_can_not_approve_approve"),
                }, null, Asks: false, Busy: false, Cancel: false, AskAgain: false,
                AddPhone: next == DoorAnswer.AddPhone);
        return new(w.Get("common.didnt_go_through", ("what", w.Get("approval.approve")), ("why", "")).TrimEnd(), null,
            Asks: false, Busy: false, Cancel: false, AskAgain: true);
    }

    static DateTimeOffset WholeMinute(DateTimeOffset at) =>
        at.Ticks % TimeSpan.TicksPerMinute is var over && over == 0 ? at : at.AddTicks(TimeSpan.TicksPerMinute - over);

    /// <summary>
    /// The lines that name the phone (<c>{device}</c>), each with its own whole line for a phone KIFF sends no name for
    /// (<c>&lt;key&gt;_unnamed</c>, "your phone"), since the ask only goes to the phone this PC pairs with.
    /// </summary>
    static readonly string[] NamesPhone =
        ["approval.sent_to_device", "approval.ask_no_answer_in_chat", "approval.ask_approved_on", "approval.ask_approved_finishing", "approval.ask_approved_not_done", "approval.ask_approved_unknown", "approval.ask_declined_on", "approval.ask_no_answer", "approval.ask_paused", "approval.phone_signed_out", "approval.ask_stale"];

    /// <summary>
    /// <paramref name="key"/>'s line for <paramref name="phone"/> (cleaned, <see cref="Asked.PhoneName"/>): with KIFF's name in it,
    /// or, with none, the line's own nameless one. "A device" (<c>settings.devices.unnamed</c>) is never put into a sentence.
    /// </summary>
    static string PhoneLine(Tafs.Core.Words.WordBook w, string key, string phone) =>
        phone.Length == 0 && NamesPhone.Contains(key) ? w.Get(key + "_unnamed") : w.Get(key, ("device", phone));
}
