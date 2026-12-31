using Tafs.Core.Connections;
using Tafs.Core.Approvals;
using Tafs.Core.Kiff;
using Tafs.Core.Words;

namespace Tafs.Core.Coach;

/// <summary>Where an approval card stands, as the iPad's <c>CardState</c> without its <c>working</c> (nothing approves here yet).</summary>
public enum ApprovalState { NeedsYou, Done, Declined, Failed, Noted }

/// <summary>
/// Coach's approval card, as the iPad's <c>SetupApproval</c>: planque's own words for the connection, KIFF's draft for the
/// taf's Cards, and where it stands. What it says is worked out here; the panel draws it.
/// </summary>
public static class ApprovalCard
{
    /// <summary>
    /// Where it stands, as the iPad's <c>setupCardState</c>: done only by its answer in the thread (approved, or already
    /// approved), never by planque's state alone, unless planque failed the grant since; declined, here or wherever the person
    /// said no to its connection (<see cref="PlanqueGrant.Declined"/>); failed, with why; a grant planque failed or
    /// disconnected, with planque's words for that; else it needs the person.
    /// </summary>
    public static (ApprovalState State, string? Why) State(CoachThread thread, CoachCard c, PlanqueGrant? grant)
    {
        var answer = thread.AnswerTo(c.Id);
        var grantFailed = grant is { Status: "failed" or "disconnected" };
        if (!grantFailed && answer is { Failed: false } a && (a.Text.StartsWith("approved", StringComparison.Ordinal) || a.Text.StartsWith("already approved", StringComparison.Ordinal)))
            return (ApprovalState.Done, null);
        if (answer?.Text is "declined" or "not now" || grant is { Declined: true }) return (ApprovalState.Declined, null);
        if (answer?.Text == CardReply.Noted) return (ApprovalState.Noted, null);
        if (answer is { Failed: true } f) return (ApprovalState.Failed, f.Text.StartsWith("failed: ", StringComparison.Ordinal) ? f.Text["failed: ".Length..] : null);
        if (grantFailed) return (ApprovalState.Failed, grant!.Said);
        return (ApprovalState.NeedsYou, null);
    }

    /// <summary>
    /// Whether this PC offers Approve on the card, as the iPhone's <c>offersApprove</c>: one that names planque's grant, the
    /// connection and its Card approved together, or a no-app taf's card (KIFF's Cards alone) with tafs cloud's words for it
    /// (<see cref="CoachCard.NoAppWords"/>). That one is on only once KIFF's draft agrees and what it holds is said
    /// (<see cref="CoachCard.NoAppApprovable"/>). A no-app card without those words draws the gate line where Approve
    /// would be, never "Reading the request…" for a grant that will never come.
    /// </summary>
    public static bool OffersApprove(CoachCard c) => c.Grant is not null || c.NoAppWords is not null;

    /// <summary>
    /// planque's re-ask of Setup's reads that this card is: a card naming no taf's Card (no <c>draft</c>), on a grant connected
    /// with a <c>setup_reads_ask</c>, as the phones decide (Android's <c>setupReadsAsk.takeIf { draftId == null }</c>). A card
    /// that approves a taf's Card on the same grant isn't the re-ask. Its approve takes the approval key itself, which this PC
    /// doesn't hold (a tap in KIFF's window never counts for it), so the card draws Setup's read Card by kind and points to
    /// the phone: no Approve here (<see cref="ApprovedHere"/>).
    /// </summary>
    public static SetupReadsAsk? Reask(CoachCard c, PlanqueGrant? grant) =>
        c.Draft is null && grant is { Connected: true, SetupReadsAsk: { } ask } ? ask : null;

    /// <summary>
    /// Whether this PC may draw Approve for the card: never on a re-ask of Setup's reads, even one planque sent in a shape this
    /// PC can't read (<see cref="PlanqueGrant.Reasked"/>), so it fails closed.
    /// </summary>
    public static bool ApprovedHere(CoachCard c, PlanqueGrant? grant) => !(c.Draft is null && grant is { Connected: true, Reasked: true });

    /// <summary>
    /// Whether the card's yes is the app's own sign-in, opened here by the person's session on any PC: planque's grant says that
    /// signing in gives nothing by itself (<see cref="PlanqueGrant.SignInTap"/>), and the card asks for that connection alone. It
    /// stands in Approve's place, and in the phone's. tafs cloud and planque are each asked again before a page opens.
    /// </summary>
    public static bool SignsInHere(CoachThread thread, CoachCard c, PlanqueGrant? grant) =>
        c is { Kind: "approval", Waits: "owner", Draft: null } && thread.AnswerTo(c.Id) is null or { Failed: true } && !Replaced(thread, c.Id)
        && grant is { SignInTap: true, DigestMatches: true } && grant.Id == c.Grant && Tafs.Core.Connections.ConnectFlow.Approvable(grant);

    /// <summary>How long a card may say that it's being read, from when it was first drawn unread; then it says that it couldn't be, as the iPhone's does.</summary>
    public static readonly TimeSpan ReadsFor = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Where the reading of <paramref name="c"/> stands (tafs's <c>vectors/cards-for-the-phone.json</c>, <c>late</c>). Three parts can
    /// come late: planque's request, which the card names; tafs cloud's mark of what approving signs, whose words are read before a yes,
    /// and KIFF's draft, where the card carries a taf's Card. Until they're all here nobody knows who can approve it, or what: the card
    /// says that it's being read, never that this device can't approve, and offers no yes. Never without an end: a part whose read
    /// failed, or a minute, and it says that it couldn't be read. A draft that came with no Cards in it isn't read. A card that waits on
    /// its app, or that tafs cloud marked as nothing to sign, has nothing to wait for. And a taf with no app whose draft holds Cards
    /// under tafs cloud's text, which is said of a draft with none, says two things of which one isn't so: it couldn't be read.
    /// </summary>
    /// <param name="grantsFailed">planque's list couldn't be read, the last time it was asked for.</param>
    /// <param name="draftFailed">Nor KIFF's draft.</param>
    /// <param name="unread">How long the card has been drawn with a part missing.</param>
    public static CardRead Reading(CoachCard c, PlanqueGrant? grant, AgentDraft? draft, bool grantsFailed, bool draftFailed, TimeSpan unread)
    {
        if (c.Waits is { } on && on != "owner" || c.UnsignableNoApp) return CardRead.Read;
        var carries = c is { Kind: "approval", Draft: not null };
        var noGrant = c.Grant is not null && grant is null;
        var noDraft = carries && (draft?.Id != c.Draft || draft?.Cards is null || OtherVersion(c, draft));
        if (!noGrant && !noDraft && !(carries && c.Signs is null))
            return c.NoAppWords is { Text: not null } && draft?.Cards is { Count: > 0 } ? CardRead.NotRead : CardRead.Read;
        return noGrant && grantsFailed || noDraft && draftFailed || unread >= ReadsFor ? CardRead.NotRead : CardRead.Reading;
    }

    /// <summary>
    /// Whether the draft read is another version than the one the card names (<c>draft_version</c>): its lines aren't the ones this card
    /// asks a yes for. A card that names none is asked for with the version read, as before.
    /// </summary>
    static bool OtherVersion(CoachCard c, AgentDraft? draft) => c.DraftVersion is { Length: > 0 } named && draft is not null && draft.Version != named;

    /// <summary>Whether a card that waits names a version of its draft that wasn't read yet, so that KIFF is asked for it again. One answered or drawn again needs no more reading.</summary>
    public static bool DraftsBehind(CoachThread thread, IReadOnlyDictionary<string, AgentDraft> drafts) =>
        thread.Shown.Any(s => s.Card is { Waits: "owner", Kind: "approval", Draft: { } id } && thread.AnswerTo(s.Card.Id) is null or { Failed: true }
            && !Replaced(thread, s.Card.Id) && OtherVersion(s.Card, drafts.GetValueOrDefault(id)));

    /// <summary>
    /// The line drawn where Approve would be when this PC doesn't approve the card. A re-ask of Setup's reads
    /// (<see cref="ApprovedHere"/> false) isn't approved on any device people have yet, so it never sends anyone to another
    /// device: it says the request can't be approved here and that they can decline it (<c>approval.ask_cant_approve_here</c>).
    /// Every other card keeps the iPad's gate line (<c>approval.device_can_not_approve_approve</c>), since a phone approves
    /// those. The "another device" line comes back on the re-ask's card with the phone line (<see cref="ToolKinds.LinesOnPhone"/>).
    /// </summary>
    public static string GateLine(WordBook w, CoachCard c, PlanqueGrant? grant) =>
        w.Get(ApprovedHere(c, grant) ? "approval.device_can_not_approve_approve" : ReaskCantApproveHere);

    /// <summary>
    /// Where this PC doesn't approve, the ask its phone is sent for a connection's card (3.1): planque's approve of the card's grant,
    /// its body the digest this PC shows, in its JCS bytes (<see cref="Asks.GrantApproveBody"/>). Only for a sign-in card not answered
    /// (or one that failed, to try again), or an approval card still waiting on the person and not replaced, whose grant planque lists with the digest this PC rebuilt (<c>DigestMatches</c>), still
    /// waiting on its approve (<see cref="AppConnections.WaitsOnApprove"/>: pending, and signed in already only with its tools chosen), not on the owner's own
    /// Chrome or a browser this PC can't read (<see cref="GrantBrowser"/>: that pairing is this PC's), not a re-ask of Setup's reads, on the session's own account. A grant with a profile is asked by the profile's own
    /// hash (<see cref="ProfileWords.Digest"/>): KIFF's words for it are in the phone's language, so the phone reads them, shows
    /// them and adds their hash when it signs, as on the Mac and Linux. A card whose approve covers the taf's Card (a draft) isn't
    /// asked: the phone's approve connects the app only, and the Card would stay unsigned. One tafs cloud marks as the
    /// connection's alone, its Card next (<see cref="CardSigns.ConnectionAlone"/>), is. None for anything else, and none KIFF wouldn't
    /// take as an ask.
    /// </summary>
    public static (string Path, byte[] Body)? PhoneGrantAsk(CoachThread thread, CoachCard c, PlanqueGrant? grant, string tenant)
    {
        // A sign-in card asks for the same approve: the phone that signs it opens the vendor's page and confirms.
        if (!(c.Kind == "sign_in" || (c.Kind == "approval" && c.Waits == "owner")) || (thread.AnswerTo(c.Id) is { } said && !(c.Kind == "sign_in" && said.Failed)) || Replaced(thread, c.Id) || (c.Draft is not null && c.Signs?.ConnectionAlone != true)
            || grant is null || grant.Id != c.Grant || !AppConnections.WaitsOnApprove(grant)
            || grant.Browser is not (GrantBrowser.None or GrantBrowser.Hosted) || grant.Reasked || !grant.DigestMatches
            || tenant.Length == 0 || Asks.GrantApproveBody(grant.Digest, grant.Profile is { } p ? ProfileWords.Digest(p) : null) is not { } body)
            return null;
        var path = ApprovalWindow.ApprovePath(tenant, grant.Id);
        return Asks.GrantApproveAskable(path, tenant, body) ? (path, body) : null;
    }

    /// <summary>
    /// Where this PC doesn't sign, whether the taf's own Card may be asked of the phone: an approval waiting on the person and not
    /// replaced, whose Card is drawn here whole, once its app is connected, or for a taf with no app only as the phones' own check
    /// passes it (<see cref="CoachCard.NoAppTapped"/>). Never on a grant asked again for Setup's reads. A Card signed already, on a
    /// card that still waits, keeps its Approve: tafs cloud never heard of it, and answers that tap before any phone is asked.
    /// <para>One card for the whole job (<see cref="AgentDraft.WholeJob"/>) is asked before its apps are connected, on a PC that signs
    /// too: its yes connects them. Only while the draft names this card's app as planque asks for it now, and the lines drawn
    /// here name every app. Signed, nothing is left to ask or to tell: tafs cloud goes on by itself.</para>
    /// </summary>
    public static bool PhoneCardAsk(CoachThread thread, CoachCard c, PlanqueGrant? grant, AgentDraft? draft) =>
        c.Kind == "approval" && c.Waits == "owner" && thread.AnswerTo(c.Id) is null or { Failed: true } && !Replaced(thread, c.Id)
        && draft is { Cards.Count: > 0 } && (draft.Signed || draft.Status == "draft") && draft.Id == c.Draft
        && (c.Grant is null ? c.NoAppTapped(draft) is not null
            : grant is { Reasked: false } && grant.Id == c.Grant
                && (draft.WholeJob ? draft.Status == "draft" && draft.NamesItsApps && grant.DigestMatches && draft.Connects(grant) : grant.Connected));

    /// <summary>
    /// Whether planque's grants as last read are behind the thread: a card that waits names one that wasn't read, or one tafs cloud says is
    /// connected and this PC still holds as waiting. A yes given on the phone changes the grant at planque and nothing tells this PC,
    /// so they're read again until they agree: the taf's own Card has its button only once its app is connected here too.
    /// </summary>
    public static bool GrantsBehind(CoachThread? thread, IReadOnlyList<PlanqueGrant>? grants) =>
        thread?.Shown.Any(s => s.Card is { Waits: "owner", Kind: "approval" or "sign_in", Grant: { } id } && thread.AnswerTo(s.Card.Id) is null or { Failed: true }
            && !Replaced(thread, s.Card.Id)
            && (grants?.FirstOrDefault(g => g.Id == id) is not { } held
                || s.Card.ConnectionDone is not null && held is { Connected: false, Status: not ("failed" or "disconnected") })) == true;

    /// <summary>Whether <paramref name="draft"/> is this card's, and one yes for the whole job: a phone's, never this PC's.</summary>
    public static bool WholeJob(CoachCard c, AgentDraft? draft) => draft is { WholeJob: true } && draft.Id == c.Draft;

    /// <summary>What a re-ask of Setup's reads says on this PC, in place of Approve or of its approve's answer.</summary>
    public const string ReaskCantApproveHere = "approval.ask_cant_approve_here";

    /// <summary>
    /// Whether this card is history: a newer approval in the thread names the same connection, as the iPad's <c>replaced</c>; or this
    /// one didn't go through and a newer one signed the same draft (a job with two apps names two connections), so nothing is left on it
    /// to approve or decline. "connected" isn't signed: tafs cloud says it of an app that's connected with its Card still to come.
    /// </summary>
    public static bool Replaced(CoachThread thread, string id)
    {
        if (thread.Shown.FirstOrDefault(s => s.Card.Id == id) is not { Card: var card } shown) return false;
        var failed = card is { Kind: "approval", Draft: not null } && thread.AnswerTo(id) is { Failed: true };
        return thread.Shown.Any(o => o.Card.Id != id && o.Card.Kind == "approval" && o.FirstAt > shown.FirstAt
            && (card.Grant is not null && o.Card.Grant == card.Grant || failed && o.Card.Draft == card.Draft && Signed(thread, o)));
    }

    /// <summary>
    /// Whether a no can still be said to a card, by the thread as just read: it's there, nobody has answered it since, and no newer one
    /// took its place. One that didn't go through can be declined. A yes given on the phone is shown, and no late no is sent over it:
    /// KIFF's draft (<paramref name="draft"/>, just read too) says that it's signed, or being confirmed, some seconds before the thread does. With no thread
    /// (<paramref name="now"/>), since it couldn't be read, the draft alone says it. Once the thread has an answer it's the one that
    /// counts: KIFF can have taken the signature of a yes whose taf then couldn't be set up, and that one can be declined.
    /// </summary>
    /// <param name="connectedSince">For a card that only connects its app, which has no draft: that the app wasn't connected as the
    /// no was pressed, and is now (<see cref="ConnectedSince"/>). It's the yes, before the thread says so.</param>
    public static bool CanDecline(CoachThread? now, string reference, AgentDraft? draft, bool connectedSince = false)
    {
        var open = !connectedSince && draft is not ({ Signed: true } or { Confirming: true });
        if (now is null) return open;
        return now.Shown.LastOrDefault(s => s.Ref == reference) is { Card.Id: var id } && !Replaced(now, id)
            && (now.AnswerTo(id) is { } answer ? answer.Failed : open);
    }

    /// <summary>
    /// Whether a connection was made between two readings. Unconnected has to have been read before: one that wasn't read then can have
    /// been connected all along, and its card asks for something else.
    /// </summary>
    public static bool ConnectedSince(PlanqueGrant? before, IReadOnlyList<PlanqueGrant>? now) =>
        before is { Connected: false } && now?.FirstOrDefault(g => g.Id == before.Id) is { Connected: true };

    /// <summary>Whether an approval's answer says its draft is signed, and not only its app connected.</summary>
    static bool Signed(CoachThread thread, ShownCard shown) =>
        shown.Answer?.Answer?.Trim() != "connected" && thread.AnswerTo(shown.Card.Id) is { Failed: false } a
        && (a.Text.StartsWith("approved", StringComparison.Ordinal) || a.Text.StartsWith("already approved", StringComparison.Ordinal));

    /// <summary>What a replaced card says, folded, as the iPad's <c>replacedLine</c>: what was done with it, then where to look.</summary>
    public static string ReplacedLine(WordBook w, CoachThread thread, string id) => thread.AnswerTo(id) switch
    {
        { Failed: false } a when a.Text.StartsWith("approved", StringComparison.Ordinal) => w.Get("coach.answer.approved_more_below"),
        { Text: "declined" } => w.Get("coach.answer.declined_again_below"),
        _ => w.Get("coach.setup_changed_request_see_below"),
    };

    /// <summary>What a card is about, by the name it has on screen: Coach's title, else the app it connects; none for a taf with no app and no title.</summary>
    public static string? Named(WordBook w, CoachCard c, PlanqueGrant? grant) =>
        c.Title?.Trim() is { Length: > 0 } title ? title : c.IsNoApp ? null : VendorOrThe(w, grant?.Vendor ?? c.Service);

    /// <summary>
    /// An answered approval in one line, as the iPad's <c>outcome</c>: a Card KIFF says it signed, named first; Coach's title
    /// for the card; the draft's Card; else the vendor ("Approved · Stripe is connected"). Signed earlier, "Already approved · …".
    /// One tafs cloud answered itself says its note, and neither approved nor declined.
    /// </summary>
    public static string Outcome(WordBook w, CoachThread thread, CoachCard c, ApprovalState state, PlanqueGrant? grant, AgentDraft? draft)
    {
        if (state == ApprovalState.Noted)
            return thread.AnswerTo(c.Id)!.NotedLine(w);
        var signed = state == ApprovalState.Done && draft is { Signed: true, NoTools: not true } ? draft.CardTitle(w) : null;
        var title = c.Title?.Trim() is { Length: > 0 } t ? t : null;
        var vendor = VendorOrThe(w, grant?.Vendor ?? c.Service);
        if (state == ApprovalState.Done && thread.AnswerTo(c.Id)?.Text.StartsWith("already approved", StringComparison.Ordinal) == true
            && !(c.IsNoApp && signed is null && title is null))
            return $"{w.Get("coach.already_approved")} · {signed ?? title ?? vendor}";
        if (signed is not null) return w.Get("coach.answer.approved_title", ("title", signed));
        // Approved words only for an approved card: any other state reads as not approved, never by default.
        var declined = state != ApprovalState.Done;
        string Titled(string what) => w.Get(declined ? "coach.answer.declined_title" : "coach.answer.approved_title", ("title", what));
        if (title is not null) return Titled(title);
        if (draft is { NoTools: not true }) return Titled(draft.CardTitle(w));
        // A taf with no app has no vendor: what was answered, alone.
        if (c.IsNoApp) return w.Get(declined ? "coach.answer.declined_short" : "coach.answer.approved_short");
        if (declined) return Titled(vendor);
        return grant?.Connected == true ? w.Get("coach.answer.approved_connected", ("vendor", vendor)) : w.Get("coach.approved_signed", ("vendor", vendor));
    }

    /// <summary>
    /// A waiting connect card's head: tafs cloud's own title for the card, as sent, above planque's line, as Linux and Android draw
    /// it. tafs cloud titles the card by the grant's own taf, so the card says which taf asks where planque's line names only the app.
    /// The card's text isn't drawn there: it is Coach's own words, which can name another taf or an older name beside a yes. None
    /// when tafs cloud sent no title.
    /// </summary>
    public static string? WaitingHead(CoachCard c) => c.Title?.Trim() is { Length: > 0 } title ? title : null;

    /// <summary>
    /// tafs cloud's words for a Card approved next, on a card with no draft (an app's first sign-in), as the iPad's
    /// <c>cardNextWords</c>: none when its mark says the Card is signed now, or the connection is already done.
    /// </summary>
    public static string? CardNextWords(CoachCard c) =>
        c.Draft is null && c.Signs?.Card != true && c.ConnectionDone is null ? c.Signs?.Words : null;

    /// <summary>The most of tafs cloud's words drawn above a Card: past it they're cut, never wrapped into the Card.</summary>
    public const int CardNowWordsCap = 160;

    /// <summary>
    /// tafs cloud's words for the Card this approval signs now (what the taf hands its result to, say), drawn above the Card and
    /// outside it, as the iPhone's <c>cardNowWords</c>, so they're read before signing and never taken for one of KIFF's lines:
    /// only on a card with a draft not marked next (that one's words stand in for its title), none that draws nothing, cut at
    /// <see cref="CardNowWordsCap"/> characters. Plain text; nothing signed reads it.
    /// </summary>
    public static string? CardNowWords(CoachCard c)
    {
        if (c.Draft is null || c.Signs?.CardNext == true || c.Signs?.Words is not { } words || !ServedWords.Shows(words)) return null;
        var each = new System.Globalization.StringInfo(words);
        return each.LengthInTextElements > CardNowWordsCap ? each.SubstringByTextElements(0, CardNowWordsCap) : words;
    }

    /// <summary>A vendor's host in words, as the iPad's <c>vendorWords</c>: "mcp.stripe.com" reads "Stripe".</summary>
    /// <summary>The vendor's words, or "the vendor" with none to name (`coach.the_vendor`).</summary>
    public static string VendorOrThe(WordBook w, string? vendor) => vendor is { } v ? VendorWords(v) : w.Get("coach.the_vendor");

    public static string VendorWords(string vendor)
    {
        var v = vendor.ToLowerInvariant();
        if (v.StartsWith("mcp.", StringComparison.Ordinal)) v = v[4..];
        foreach (var suffix in new[] { "-mcp", "_mcp", ".mcp" })
            if (v.EndsWith(suffix, StringComparison.Ordinal)) v = v[..^suffix.Length];
        if (v.IndexOf('.') is var dot and >= 0) v = v[..dot];
        return v.Length == 0 ? vendor : char.ToUpperInvariant(v[0]) + v[1..].Replace('-', ' ');
    }
}

/// <summary>Where the reading of a card's request stands (<see cref="ApprovalCard.Reading"/>).</summary>
public enum CardRead { Read, Reading, NotRead }
