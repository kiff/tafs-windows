using System.Globalization;
using Tafs.Core.Coach;
using Tafs.Core.Pairing;
using Tafs.Core.Words;

namespace Tafs.Core.NeedsYou;

/// <summary>
/// A call KIFF held because it's outside its Card: what the taf asks, why it was held, and until when
/// it can be answered. <paramref name="Amount"/> is already in the person's money and language.
/// </summary>
public sealed record HeldCall(
    string Taf, int TafColor, string Summary, string? Amount, string Context, string Reason,
    DateTimeOffset ExpiresAt, IReadOnlyList<string> NextSteps, string? TafAbout = null, string? TafReason = null)
{
    /// <summary>What it's on, one line an argument as KIFF keeps them, under Details (the iPad's <c>details</c>).</summary>
    public IReadOnlyList<string> Details { get; init; } = [];

    /// <summary>
    /// Why it's held as its card draws it, KIFF's line breaks kept (<see cref="KiffHeld.ReasonLines"/>); none where the hold
    /// isn't KIFF's, and the card then draws <see cref="Reason"/>, which lists draw on one line.
    /// </summary>
    public string? ReasonLines { get; init; }

    /// <summary>KIFF's id for the hold, when it came from KIFF.</summary>
    public string? KiffId { get; init; }

    /// <summary>KIFF's id for the call the hold is on (<c>proposal_id</c>), which its Record line carries; none when KIFF doesn't say.</summary>
    public string? ProposalId { get; init; }

    /// <summary>KIFF's accounting version for the hold, signed with the answer.</summary>
    public int? AccountingVersion { get; init; }

    /// <summary>
    /// Whether approving it once can pass it (the iPad's <c>approvableOnce</c>, KIFF's <c>can_approve_once ?? true</c>): not when
    /// it's over a total the Card keeps across calls.
    /// </summary>
    public bool ApprovableOnce { get; init; } = true;

    /// <summary>
    /// A sealed fill (KIFF's <c>browser.sealed_fill</c> or <c>fill</c>): allowed only with the phone's release, so this PC offers
    /// no Approve once and no Extra room on it, only "Approve on your phone instead". Refusing still goes.
    /// </summary>
    public bool NeedsRelease { get; init; }

    /// <summary>
    /// A purchase (KIFF's <c>purchase</c> on the hold): answered on the phone alone, over what it drew, so this PC never asks the
    /// phone to approve it once (KIFF refuses that ask, <c>not_askable</c>).
    /// </summary>
    public bool Purchase { get; init; }
    /// <summary>KIFF says the phone may be asked to approve it once (<c>askable</c>): the only rule for an ask (<see cref="Tafs.Core.Kiff.HeldAskScreen.Offers"/>).</summary>
    public bool Askable { get; init; }

    /// <summary>The held browser step's place on the card (<see cref="BrowserStep"/>); none for any other call.</summary>
    public BrowserStep? Browser { get; init; }

    /// <summary>
    /// A held mail send as it will leave (<see cref="HeldMail"/>), drawn under KIFF's reason: none for any other call, or one KIFF
    /// couldn't name whole, which is then read only in part (<see cref="PartlyRead"/>).
    /// </summary>
    public HeldMail? Mail { get; init; }

    /// <summary>
    /// Something the owner must see before saying yes was sent but can't be read here (<see cref="KiffHeld.PartlyRead"/>): the
    /// card says so (<c>needs_you.held_unreadable</c>) and offers Refuse only, never Approve once, Extra room, a next step or Allow.
    /// </summary>
    public bool PartlyRead { get; init; }

    /// <summary>
    /// Whose call it is, as this PC can say it. Only a call with a name takes a yes: by its agent, from the account's own list of
    /// tafs or Coach's agent as tafs cloud says it, and never by anything the call says of itself. Where nobody said whose it is, it has none.
    /// </summary>
    public HeldFor For { get; init; }

    /// <summary>Refuse is its only answer, whoever draws it or sends it: what it is, or whose, can't be shown here.</summary>
    public bool RefuseOnly => PartlyRead || For != HeldFor.Named;

    /// <summary>What a money call moves, as KIFF read it (<see cref="HeldMoves"/>): its amount is then KIFF's own, or that KIFF couldn't read it.</summary>
    public HeldMoves? Moves { get; init; }

    /// <summary>KIFF's action for the call (the iPad's <c>proposed.action</c>), when it came from KIFF.</summary>
    public string? Action { get; init; }

    /// <summary>The agent in KIFF the call is held for, KIFF's <c>subject</c> (the iPad's <c>agent</c>).</summary>
    public string? Agent { get; init; }

    /// <summary>KIFF says a Card change can lift it (<c>allowable</c>), and every field read whole (<see cref="HoldAllow.Allowable"/>).</summary>
    public bool Allowable { get; init; }

    /// <summary>
    /// Coach's own hold of a version to install (the iPad's <c>install</c>): approving it once isn't how it goes live, so it's
    /// installed from its card. None for any other held call.
    /// </summary>
    public VersionInstall? Install { get; init; }

    /// <summary>
    /// A hold of a version to install, whatever its arguments say or whose agent holds it: KIFF's action <c>version_install</c>,
    /// or Coach's install read whole (<see cref="Install"/>). Approving it is installing it (kiff/tafs#206), so it's never
    /// approved once or given extra room as an ordinary call; arguments that don't read never make it one.
    /// </summary>
    public bool IsInstall => Install is not null || Action == "version_install";

    /// <summary>Whether it's a listed taf's: only those are in the sidebar's NEEDS YOU. Coach's and an unknown agent's aren't.</summary>
    public bool Listed { get; init; } = true;

    /// <summary>Whether the card draws an avatar: a taf's and Coach's; an unknown agent's has none.</summary>
    public bool Avatar { get; init; } = true;
}

/// <summary>
/// What a held call's card says where its answers go, as the iPad's <c>HeldCallCard.answers</c> for a PC that doesn't approve
/// yet: a line, and whether the gate (why, and Add this Windows PC) stands where the iPad's <c>ApprovalGate</c> would.
/// </summary>
public sealed record HeldAnswerLines(string? Line, bool Gate);

/// <summary>The version a hold of Coach's would install, as the iPad's <c>VersionInstall</c>: the taf and its version's number.</summary>
public sealed record VersionInstall(string Taf, int N);

/// <summary>What a held call's card says, top to bottom, as the iPad's HeldCallCard.</summary>
/// <summary>
/// A held browser step's place on the card, as the iPad's <c>BrowserStep</c> (docs/chrome.md, "The approval card"): the site,
/// drawn large, and its exact origin; the act, with the element's own label; the page's title and what it showed around the
/// element; the basket's lines when it's a checkout (its total is KIFF's amount); the paired Chrome it would run in. Every line
/// is planque's or the page's, drawn as it is: never markup, never a link.
/// </summary>
public sealed record BrowserStep(string Site, string? Origin, string ActionWords, string? PageTitle, string? PageText,
    IReadOnlyList<string> Basket, string? ChromeName);

public sealed record HeldCallLines(
    string Holder, string Initial, string Left, string? Amount, string Summary, string? Context, string Reason,
    string? TafSays, string? TafAbout, string? TafReason, string Footer, bool Answerable)
{
    /// <summary>
    /// "KIFF couldn't read the amount." in the amount's place, for a money call KIFF couldn't read in a currency
    /// (<c>moves.read</c> false): no figure is drawn then.
    /// </summary>
    public string? AmountUnread { get; init; }

    /// <summary>
    /// What Narrator says for the amount: "Amount: €20.00" when it is KIFF's own (as Linux's, Android's and the iPhone's
    /// screen readers say it); else the amount as drawn ("" with none, so Narrator reads the line itself).
    /// </summary>
    public string AmountSpoken { get; init; } = "";

    /// <summary>
    /// Whether the card leads with money: KIFF's amount, or its line that it couldn't read one, as the iPad's
    /// <c>leadsWithMoney</c>. Without either, the summary leads (<see cref="SummaryLeads"/>).
    /// </summary>
    public bool LeadsWithMoney => !string.IsNullOrEmpty(Amount) || !string.IsNullOrEmpty(AmountUnread);

    /// <summary>
    /// The summary leads, drawn at an action's size, so an identifier never reads as supporting text (the design book's
    /// page 3): a card with no money.
    /// </summary>
    public bool SummaryLeads => !LeadsWithMoney;

    /// <summary>
    /// Whether KIFF's ask is drawn in its own amber band above the footer and the answers (the design book's page 3): on every held
    /// call with words, a purchase too. The iPad leaves it off a purchase only because its purchase body draws KIFF's own
    /// lines; this card has no such body, so without the band nothing on a purchase would say why KIFF held it.
    /// </summary>
    public bool AsksInBand { get; init; }
}

/// <summary>
/// KIFF's held calls as this PC has them: whether they were read this session, and why the last read failed (none when it went).
/// </summary>
public sealed record HeldList(bool Read, string? Why = null);

/// <summary>Needs you (the iPad's NeedsYouView): the held calls, each on its card, or that nothing waits.</summary>
public static class NeedsYouScreen
{
    public static string Title(WordBook w) => w.Get("needs_you.title");

    /// <summary>"Nothing is waiting.": only once KIFF's held calls were read, the last read too, and nothing else is on the page.</summary>
    public static bool NothingWaits(HeldList list, int shown) => list is { Read: true, Why: null } && shown == 0;

    /// <summary>
    /// The line for held calls that couldn't be read, with why, over those read before; or for what Home couldn't read of the rest
    /// (<paramref name="homeUnread"/>), which is on our side. None when both went.
    /// </summary>
    public static string? NotRead(WordBook w, HeldList list, bool homeUnread = false) =>
        (list.Why ?? (homeUnread ? w.Get("error.down") : null)) is { } why ? w.Get("common.could_not_read_why", ("what", Title(w)), ("why", why)) : null;

    /// <summary>"Loading…" until held calls were read once, or couldn't be: an empty page would say that nothing waits.</summary>
    public static string? Reading(WordBook w, HeldList list) => list is { Read: false, Why: null } ? w.Get("common.loading") : null;

    /// <summary>With nothing waiting: the panel's two lines.</summary>
    public static (string Lead, string Hint) Empty(WordBook w) => (w.Get("needs_you.nothing_waiting"), w.Get("needs_you.empty_hint"));

    /// <summary>
    /// Under a second left counts as lapsed, so the countdown's "expired" and the answers giving way turn
    /// together. KIFF decides either way: this is only what the card shows.
    /// </summary>
    public static bool IsExpired(HeldCall call, DateTimeOffset now) => call.ExpiresAt - now < TimeSpan.FromSeconds(1);

    /// <summary>
    /// What Needs you holds and counts of KIFF's held calls: only those an answer can still change. One past its time leaves at its
    /// end, on every read and between them, since KIFF refused it then; nothing that still waits is dropped. In KIFF's order.
    /// </summary>
    public static IReadOnlyList<HeldCall> Standing(IReadOnlyList<HeldCall> calls, DateTimeOffset now) =>
        calls.Where(c => !IsExpired(c, now)).ToList();

    /// <summary>When the next of them reaches its end, for the list to be drawn again then; none when none stands.</summary>
    public static DateTimeOffset? NextEnd(IReadOnlyList<HeldCall> calls, DateTimeOffset now) =>
        Standing(calls, now) is { Count: > 0 } open ? open.Min(c => c.ExpiresAt) : null;

    /// <summary>"9:37 left", counted down every second; "expired" once it lapses. An hour or more reads 1:02:03.</summary>
    public static string Left(WordBook w, HeldCall call, DateTimeOffset now)
    {
        if (IsExpired(call, now)) return w.Get("needs_you.expired");
        var left = call.ExpiresAt - now;
        var seconds = (long)left.TotalSeconds;
        var time = seconds >= 3600
            ? $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}"
            : $"{seconds / 60}:{seconds % 60:00}";
        return w.Get("needs_you.left", ("time", time));
    }

    /// <summary>
    /// The card's lines. While it can be answered, "Nothing is sent until you approve." sits over the answers;
    /// once it has lapsed, the line says KIFF refused it, and there's nothing left to answer.
    /// The taf's own words, when it sent some, go under their own heading and never replace KIFF's.
    /// </summary>
    public static HeldCallLines Card(WordBook w, HeldCall call, DateTimeOffset now)
    {
        var expired = IsExpired(call, now);
        var tafSpoke = call.TafAbout is not null || call.TafReason is not null;
        return new(
            call.Taf, Initial(call.Taf), Left(w, call, now), call.Amount, call.Summary,
            string.IsNullOrEmpty(call.Context) ? null : call.Context, call.ReasonLines ?? call.Reason,
            tafSpoke ? w.Get("needs_you.taf_says") : null, call.TafAbout, call.TafReason,
            w.Get(expired ? "needs_you.expired_line" : "needs_you.nothing_sent"), !expired)
        {
            AmountUnread = call.Moves is { Read: false } ? w.Get("needs_you.moves_unread") : null,
            AmountSpoken = call.Moves is { Read: true, Text: { } said } ? w.Get("needs_you.moves", ("amount", said)) : call.Amount ?? "",
            AsksInBand = !string.IsNullOrWhiteSpace(call.ReasonLines ?? call.Reason),
        };
    }

    /// <summary>
    /// "answer by 00:27": when the call lapses, in this PC's time, 24-hour, as the iPad shows it, with its day when it isn't today
    /// (<see cref="ChatTime.Deadline"/>). <paramref name="now"/> decides what today is; none is now.
    /// </summary>
    public static string AnswerBy(WordBook w, HeldCall call, TimeZoneInfo zone, DateTimeOffset? now = null) =>
        w.Get("needs_you.answer_by", ("time", ChatTime.Deadline(call.ExpiresAt, now ?? DateTimeOffset.Now, zone, w)));

    /// <summary>
    /// A held call in the sidebar, under NEEDS YOU (the iPad's heldRow): "Deploys: Run migration…", then
    /// "Schema migrations: always asks you · answer by 00:27".
    /// </summary>
    public static (string Title, string Line) SidebarRow(WordBook w, HeldCall call, TimeZoneInfo zone, DateTimeOffset? now = null)
    {
        var time = ChatTime.Deadline(call.ExpiresAt, now ?? DateTimeOffset.Now, zone, w);
        return ($"{call.Taf}: {call.Summary}", w.Get("home.reason_answer_by", ("why", call.Reason), ("time", time)));
    }

    /// <summary>A held call on the Overview, under NEEDS YOU: "Deploys · Run migration…", and "answer by 00:27" at its end.</summary>
    public static (string Title, string AnswerBy) OverviewRow(WordBook w, HeldCall call, TimeZoneInfo zone, DateTimeOffset? now = null) =>
        ($"{call.Taf} · {call.Summary}", AnswerBy(w, call, zone, now));

    /// <summary>
    /// Where an answer this PC can't sign would go. A PC no phone has added: why it can't, and Add this Windows PC. One that a
    /// phone added already: that it's done on that phone, in Needs you, and nothing to add. Words, as the iPad's
    /// ApprovalNotReady, never buttons that can't work.
    /// </summary>
    /// <param name="added">Whether a phone added this PC (<see cref="Kiff.ApprovalModes.AsksPhone"/>). Not whether it may ask one:
    /// a sign-in through the browser may, with no phone anywhere, and would lose the way to add one.</param>
    public static GateLines Gate(WordBook w, bool added)
    {
        if (added) return new GateLines(w.Get("approval.go_on_on_phone", ("place", w.Get(Kiff.HeldAskScreen.InNeedsYou))), null);
        var v = PairingScreen.ViewOnly(w);
        return new GateLines(v.Lead, v.Add);
    }

    /// <summary>
    /// Where the answers go, as the iPad's <c>answers(refuseOnly:)</c>: someone without <c>holds.answer</c> reads who answers,
    /// and no gate; a call approving once can pass has the gate where Approve would be; one over a Card total says so
    /// ("Extra room lets only this call through." for someone with <c>cards.manage</c>), the gate only where a manager's Extra
    /// room would be. The gate stands exactly while this PC can't approve, as the iPad's <c>ApprovalGate</c>:
    /// <paramref name="approves"/> is <see cref="HeldAnswers.Approves"/>, a Passkey session that knows its passkey. A Key session,
    /// a passkey session with no id, a view-only one or none keep the gate.
    /// </summary>
    public static HeldAnswerLines Answers(WordBook w, HeldCall call, bool? mayAnswerHolds, bool managesCards, bool approves)
    {
        var gate = !approves;
        // The person's rights weren't read: neither line would be known to be so.
        return mayAnswerHolds is not { } may ? new(null, false)
            : !may ? new(w.Get("needs_you.someone_answers"), false)
            // Read only in part: nothing here approves it, so no gate; Refuse stays.
            : call.RefuseOnly ? new(RefuseOnlyWhy(w, call), false)
            // A sealed fill: the phone's release allows it, never this PC; no gate, since nothing here would approve it.
            : call.NeedsRelease ? new(w.Get("approval.security_key.on_phone"), false)
            : call.ApprovableOnce ? new(null, gate)
            : new(w.Get(managesCards ? "needs_you.over_total_manager" : "needs_you.over_total"), managesCards && gate);
    }

    /// <summary>Why a call has Refuse alone (<see cref="HeldCall.RefuseOnly"/>): it can't be read, its taf's name is on its way, or its taf has no name here.</summary>
    public static string RefuseOnlyWhy(WordBook w, HeldCall call) =>
        w.Get(call.PartlyRead ? "needs_you.held_unreadable" : call.For == HeldFor.BeingRead ? "home.loading" : "needs_you.held_unnamed");

    /// <summary>The letter on a taf's avatar: its name's first, in capitals.</summary>
    public static string Initial(string name) =>
        name.Length == 0 ? "?" : StringInfo.GetNextTextElement(name).ToUpper(CultureInfo.InvariantCulture);

    /// <summary>
    /// Euros in the language's own way: "€8,400" in English, "8 400 €" in French, each by `Locale.Culture` (pt as CLDR's
    /// pt, as on the iPad).
    /// </summary>
    public static string Euros(WordBook w, decimal amount)
    {
        var format = (NumberFormatInfo)Locale.Culture(w.Language).NumberFormat.Clone();
        format.CurrencySymbol = "€";
        return amount.ToString(decimal.Truncate(amount) == amount ? "C0" : "C2", format);
    }

    /// <summary>
    /// The iPad's three sample calls (TafTemplates), in the person's language: Deploys' migration, Late parcels' reship
    /// and Support replies' promise, each of which its Card always asks about. No sample call moves money. For
    /// screenshots, and the docs.
    /// </summary>
    public static IReadOnlyList<HeldCall> Sample(WordBook w, DateTimeOffset now)
    {
        var lapses = now + new TimeSpan(0, 9, 37);
        HeldCall Asks(string taf, int colour, string summary, string rule) =>
            new(w.Get($"sample.{taf}.name"), colour, w.Get($"sample.{taf}.{summary}"), null, w.Get($"sample.{taf}.{summary}_why"),
                w.Get("card.check.always_asks", ("rule", w.Get($"sample.{taf}.rule.{rule}"))), lapses,
                [w.Get($"sample.{taf}.next_step")]) { For = HeldFor.Named };
        return
        [
            Asks("deploys", 1, "migration", "migrations"),
            Asks("parcels", 3, "reship_5098", "reships"),
            Asks("support", 4, "promise_7802", "promises"),
        ];
    }
}

/// <summary>A taf's colour (the iPad's Theme.tafColors): bright, with white text at 4.5:1 or more.</summary>
public static class TafColors
{
    static readonly uint[] Colors = [0xC25100, 0xE51255, 0x7B4DFF, 0x2A64F5, 0x0B7DA4, 0x128462];

    /// <summary>The colour for a taf's index, wrapping around, as RGB.</summary>
    public static uint Of(int index) => Colors[((index % Colors.Length) + Colors.Length) % Colors.Length];
}

/// <summary>
/// The gate where this PC can't approve (the iPad's <c>ApprovalGate</c>): why, Add this Windows PC, and "Approve on your phone
/// instead", which puts the gate away: nothing is handed over, the call is answered on the phone.
/// </summary>
public sealed record GateLines(string Lead, string? Add);

/// <summary>Whether a held call's holder has a name here: the account's list hasn't it; it's being read again for it; or it has.</summary>
public enum HeldFor { Unknown, BeingRead, Named }
