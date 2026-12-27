using Tafs.Core.Connections;
using Tafs.Core.Kiff;
using Tafs.Core.Words;

namespace Tafs.Core.Coach;

/// <summary>
/// What a sign-in card's button does on this PC: signs in here with this PC's passkey, asks the phone, or neither, when the card
/// says where it's approved instead. Over: planque ended the request, so no button could move it; the card says why, and Not now.
/// </summary>
public enum SignInPress { Here, Phone, Elsewhere, Over }

/// <summary>
/// Coach's sign-in card, as the iPad's <c>SetupChatView.signIn</c>: the app by name, where it stands, its words, and who its
/// button asks (<see cref="Press"/>).
/// </summary>
public static class SignInCard
{
    /// <summary>
    /// Where it stands, as the iPad's <c>setupCardState</c> for a sign-in: done once answered (signed in), or once planque's
    /// grant is connected or holds the sign-in (<c>listed</c>); declined with Not now, or wherever the person said no to it
    /// (<see cref="PlanqueGrant.Declined"/>); failed, with why; a grant planque failed or disconnected, with planque's words
    /// for that; else it needs the person.
    /// </summary>
    public static (ApprovalState State, string? Why) State(CoachThread thread, CoachCard c, PlanqueGrant? grant)
    {
        var answer = thread.AnswerTo(c.Id);
        if (answer?.Text is "declined" or "not now" || grant is { Declined: true }) return (ApprovalState.Declined, null);
        if (answer?.Text == CardReply.Noted) return (ApprovalState.Noted, null);
        if (answer is { Failed: true } f) return (ApprovalState.Failed, f.Text.StartsWith("failed: ", StringComparison.Ordinal) ? f.Text["failed: ".Length..] : null);
        if (answer is not null || grant is { Connected: true } or { Listed: true }) return (ApprovalState.Done, null);
        if (grant is { Status: "failed" or "disconnected" }) return (ApprovalState.Failed, grant.Said);
        return (ApprovalState.NeedsYou, null);
    }

    /// <summary>
    /// Who the card's button asks, for a card still to sign in. A PC that approves with its own passkey signs in here: planque
    /// gives the vendor's page only to the device that approved, and only that device may confirm. A PC that doesn't asks its
    /// phone for planque's approve (<see cref="ApprovalCard.PhoneGrantAsk"/>), and the phone opens the sign-in itself; only while
    /// nobody has approved the grant yet. Never here for a grant this PC can't show as it is: no digest it rebuilt itself, the
    /// owner's own Chrome, or a browser it can't read. Where planque says that signing in gives nothing yet
    /// (<see cref="PlanqueGrant.SignInTap"/>), it's here on any PC, and nobody is sent to the phone for it.
    /// </summary>
    /// <param name="taps">Whether this session may open such a sign-in here: someone who may use Coach.</param>
    public static SignInPress Press(CoachThread thread, CoachCard c, PlanqueGrant? grant, bool approves, string? askTenant, bool taps = false)
    {
        if (grant is not null && !ConnectFlow.Approvable(grant)) return SignInPress.Over;
        if (approves || (taps && grant is { SignInTap: true }))
            return grant is { DigestMatches: true, Browser: GrantBrowser.None or GrantBrowser.Hosted } ? SignInPress.Here : SignInPress.Elsewhere;
        return askTenant is { } tenant && ApprovalCard.PhoneGrantAsk(thread, c, grant, tenant) is not null ? SignInPress.Phone : SignInPress.Elsewhere;
    }

    /// <summary>
    /// What the sign-in came to, as the iPad's <c>signInAgain</c>: Coach's answer ("signed in", or "failed: why"), or a note on the
    /// card with nothing answered: the grant changed since it was shown, it takes no approval now, nothing was tried at the
    /// vendor's yet, or the person left the sign-in.
    /// </summary>
    public static (string? Answer, string? Note) Came(WordBook w, ConnectResult result) =>
        result.Connected ? ("signed in", null)
        : result.Changed is not null ? (null, w.Get("version.out_of_date_card"))
        : result.NotApprovable || result.Untried ? (null, result.Why)
        : result.Why is { } why ? ("failed: " + why, null)
        : (null, w.Get("connect.nothing_signed_in"));

    /// <summary>The app it names, as the iPad's <c>signInApp</c>: the card's service, else the connection's app as planque names it.</summary>
    public static string? App(CoachCard c, PlanqueGrant? grant) =>
        new[] { c.Service, grant?.VendorName }.Select(s => s?.Trim()).FirstOrDefault(s => !string.IsNullOrEmpty(s));

    /// <summary>"Sign in at Gmail", and "Sign in at the vendor" only when no app is known; a signed-out connection, planque's words.</summary>
    public static string Title(WordBook w, CoachCard c, PlanqueGrant? grant) =>
        grant is { NeedsReconnect: true, StatusWords: { Length: > 0 } words } ? words
        : App(c, grant) is { } app ? w.Get("coach.sign_in.at", ("vendor", app)) : w.Get("coach.sign_in.at_vendor");

    /// <summary>Its button: Try again after a failure, Sign in again for a signed-out connection, else Coach's words or "Open Gmail".</summary>
    public static string Button(WordBook w, CoachCard c, PlanqueGrant? grant, bool failed) =>
        failed ? w.Get("common.try_again")
        : grant is { NeedsReconnect: true } ? w.Get("connect.sign_in_again")
        : c.Yes ?? (c.Service is { } service ? w.Get("coach.sign_in.open", ("service", service)) : w.Get("coach.sign_in.open_sign_in"));

    /// <summary>While the app's own page is open in the browser: what to do there, and the button that opens it again.</summary>
    public static (string Line, string OpenAgain) Waits(WordBook w, CoachCard c, PlanqueGrant? grant) =>
        App(c, grant) is { } app
            ? (w.Get("coach.waiting_for_app", ("app", app)), w.Get("coach.sign_in.open_again_app", ("app", app)))
            : (w.Get("coach.waiting_for_vendor"), w.Get("coach.sign_in.open_again"));

    /// <summary>Where it goes, always the app's own words, never Coach's: the card's service, else the vendor's page.</summary>
    public static string Opens(WordBook w, CoachCard c) =>
        w.Get("coach.sign_in.opens", ("destination", c.Service ?? w.Get("connect.the_vendors_page")));

    /// <summary>Answered, one line: "Signed in at Gmail", or "Not now: no sign-in at Gmail".</summary>
    public static string Outcome(WordBook w, CoachCard c, PlanqueGrant? grant, ApprovalState state)
    {
        var vendor = App(c, grant) ?? w.Get("coach.the_vendor");
        return state == ApprovalState.Done ? w.Get("coach.answer.signed_in_at", ("vendor", vendor)) : w.Get("coach.not_no_sign", ("vendor", vendor));
    }
}
