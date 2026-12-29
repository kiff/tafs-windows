# Needs you

The iPad's Needs you (`NeedsYouView`, `HeldCallCard`), on Windows: each call KIFF held because it's
outside its Card, on its own card, or a panel saying nothing waits. What it says is in
`Tafs.Core.NeedsYou` (`NeedsYouScreen`), tested in the `approvals` part. `NeedsYouPage` places it.

**One list, in Home's order** (`NeedsYouOrder`, `NeedsYouPage.Arrange`): every kind below stands in one list, newest first,
in the order tafs cloud makes once for every app (`needs_you_order` on Home: each part by its list and its id there). Windows
sorts nothing itself. First comes what the order never names, as the newest: "Did this happen?", and a held call KIFF has that
the order doesn't name yet; then each part where the order puts it; then anything the order doesn't name. Home leaves the order
out while a part couldn't be read, and the kinds then stand in the page's own order, as below. Set all aside, for Coach's
waiting chats, stays above the list. A sign-in is keyed by Home's own id for it, a hand-over by its hand, a taf's held replies by
the run its door light carries.

## Your brief (`Brief`, `BriefPage`)

The iPad's `BriefView` (Missions design v2.1), in Needs you's place once tafs cloud has one.

- **When it shows:** tafs cloud's `GET /v1/brief` is read with each read of Home's list. A brief with a decision, something
  done or a next move takes Needs you's row, under tafs cloud's name for it ("Your brief"). A 404 or a brief with
  nothing in it keeps Needs you as today; one that couldn't be read leaves the last one. Signed out, it goes.
- **A page that's open isn't swapped while it's read** (`BriefPlace`): a first brief that comes while Needs you is open
  names the row, and Needs you stays, as if opened from the brief, until another screen is chosen. Needs you comes in the
  place of an open brief only once that has nothing left in it.
- **An open brief hears what was answered.** KIFF's held calls are read each minute: one the brief asks about that's over,
  answered on the phone or run out, leaves it with its buttons, and the brief is read again. A brief made before the answer
  doesn't bring it back. A label with nothing left has the whole brief read. What stays keeps its place under its reader, as on Needs you (`StandingCards`).
- **A taf's row in the sidebar hears of both.** Its words are Home's, so Home is read again, once, when a call that wasn't
  held at the last read has come (`HeldWatch.Came`), and when one is over. One that came just after Home had answered is
  told by its row, which Home had as not waiting (`HeldWatch.HomeMissed`).
- **What it draws,** every word, count and order tafs cloud's (`BriefPage`): the title and when; the label chips, each
  reading the brief again for that label; the decisions beside Done, then the next move and what needs nothing now under
  Done; the credits line. A recommendation is shown, never acted on.
- **A decision's answers open where it's answered, with nothing chosen and nothing signed here** (`Brief.Destination`):
  - a held call opens Needs you on its own card;
  - a step opens Needs you, with Your step;
  - a taf whose checks keep failing (`check`) opens its page, selected in the sidebar when it's listed there;
  - anything else opens Needs you.
- **Later** posts tafs cloud's unsigned `POST /v1/brief/decisions/{id}/later`; not taken, its words show in red.
- **"2 need you"** under Done counts what Needs you holds that the brief doesn't show, matched item by item
  (`hold:<id>`, `step:<handoff>`) plus every unproven call (`Brief.NeedsYouBeyond`); a click opens Needs you, which the row
  keeps until another screen is chosen. A held call's notification opens Needs you on its card, past the brief.
- **A mission's log** opens from Done (`MissionLog`, `GET /v1/missions/{id}/log`).
- **The next move's Start** opens Coach, for someone who may use it, with the move's words in its box to edit and send,
  as the iPad's `startNextMove`; nothing is sent. Not now dismisses it here.

## A held call's card

Top to bottom, as on the iPad:

- **The taf**, with its avatar (its initial on its colour, the iPad's six) and the time left,
  counted down every second: "9:37 left", "1:02:03 left" past an hour, then "expired". **At its end it leaves Needs you and
  its number:** KIFF's list is read again just after the soonest end (`NeedsYouScreen.NextEnd`), not at the minute's read,
  and what leaves is what KIFF stops listing, never what this PC's clock says has ended. One KIFF lists past its end is read
  each minute as before; nothing that still waits is dropped.
- **The amount**, when the call has one, at 44 bold, in the person's language ("€8,400",
  "8 400 €"). A money call's amount is KIFF's own when KIFF sends what it moves (`moves`, as Android's and the
  iPhone's): its text as KIFF wrote it ("€20.00"), never a figure worked out here; when KIFF couldn't read it in a
  currency (`"read": false`), "KIFF couldn't read the amount." in amber, 16 semibold, in its place, and no figure.
  Narrator says KIFF's amount as "Amount: €20.00", as Linux's, Android's and the iPhone's screen readers do.
  `moves` reads only in KIFF's shape (`minor` and `scale` whole numbers from 0, `currency` three capital letters,
  `text` not blank once its direction marks are gone). It fails closed: a `moves` in any other shape is unread too, so the
  figure from the parameters never comes back that way. Only no `moves`, or a null one (an older KIFF), leaves the card as
  before. Your brief draws
  the same under a held money call's question: "Amount: €20.00", 15 semibold, or the unread line in amber. Both lines
  are in every shipped language (`needs_you.moves`, `needs_you.moves_unread`).
- **The card somebody reads stays where it is** while the list is read again, whatever comes in or goes above it (`ReadersPlace`): the
  one with the keyboard's focus, else the first in sight with its Details open, else the first that's whole. Wherever in the
  window it stands, and not only at its top.
- **What it asks**, and the taf's context under it. With no money it leads, at 22 bold, so the action is the first
  thing read; under an amount it stays at 16. It wraps as long as it is, never cut short, and so does the taf's name.
- **A held mail send as it will leave**, when KIFF names it whole (`mail` on the held call, read from the call's own
  arguments; the iPad's `HeldMailView`, `HeldMail` and `HeldCallView.MailBlock` here): To, and Cc, Bcc and From when sent;
  the subject on one line; KIFF's flags as lines (replies in the thread, saves a draft, adds the signature); the body with
  its breaks, the disclosure line included, as plain text (HTML shown as written, never rendered); and each file as the
  taf's own label ("Attached by the taf: agenda.pdf") with the file it actually sends under it, whole, and its size in the
  person's language ("File it sends: … · 2 kB"), never as a checked file. Every line is selectable and never a link. A
  `mail` that doesn't read whole (no To, a field of the wrong shape, a file with no name or no `s3key`) is none, and the
  call is read only in part: Refuse only, as below.
- **The taf's own words**, when it sent some, under "The taf says", drawn as they are. They never
  stand in for KIFF's amount, rule or action above: they may come from a customer's text.
- **Why it was held**, in its own amber band after Details, right above "Nothing is sent" and the answers (the design book's page 3), every line of it, on a
  purchase too: KIFF's rule, such as "Over €5,000 each" or "Schema
  migrations: always asks you", in the reader's language (`reason_text`); else what the outcome means ("Over the Card's
  total"), never KIFF's reason as sent. This PC words none itself. KIFF's words are drawn as the shared held-shown table
  says (tafs's `vectors/held-shown.json`, read row by row by `HeldShownTests`): direction marks dropped and KIFF's own
  spaces as sent; on one line in lists (the sidebar row, the toast), each control character, a line break too, a space;
  on the card with its line breaks, a CR LF, a lone CR, U+2028 or U+2029 one break (a space on one line). A hold with no `reason_text`, or one with nothing
  left to show once drawn (blank, or only direction marks and control characters), is read only in part: the owner
  can't read why, so Refuse only, as below and as on the Mac.
- **"Nothing is sent until you approve."**, then the answers. Once it lapses, the line says KIFF
  refused it and nothing was sent, and the answers go.

The card has the iPad's amber edge (40%) and corners of 18, on the panel colour.

## The answers

As the iPad's `HeldCallCard.answers`, for how Windows signs (`HeldAnswers`, below):
- **Approve once with Windows Hello**, for a session that approves with this PC's passkey. Over a Card total, approving
  once can't pass it: the card says so ("Extra room lets only this call through." for someone who manages Cards, KIFF's
  `cards.manage`) and offers **Extra room with Windows Hello** to them.
- **A sealed fill** (KIFF's hold with a `browser` block carrying `sealed_fill` or `fill`, read as anything there but null; a `browser`
  block that isn't an object counts too)
  is allowed only with the paired phone's release (docs/chrome.md: "never an allowing answer without its release"), and
  a PC can't make one. So Windows offers no Approve once, no Extra room and no Allow this from now on for it, only
  "Approve on your phone instead", with no gate. `HeldAnswers.AnswerAsync` refuses an allowing answer on it too, behind
  the card, asking and sending nothing. Refuse and the next steps still go.
- **Coach's held install** (KIFF's hold for a `version_install`, the iPad's `beginCoachInstall` and
  `useVersion(approving:)`): its answer is **Install with Windows Hello**, never Approve once.
  1. The taf is found by tafs cloud's id, else by its name when exactly one taf has it (`CoachInstalls.Find`). With none: "Coach asked to install a
     version of a taf that isn't here."
  2. Its versions are read. A version it doesn't have says so. One already live is approved once at once, which only
     tells Coach so.
  3. Otherwise the taf's page opens on its versions and installs it as Install this version does, with what's in the way
     stopped, its Card read first when it brings one.
  4. Only once the version is live is the hold approved once, with its own approval (`HeldAnswers.AnswerAsync`'s
     `installed`). An Approve once on it before that is refused. Cancelled or refused, the hold stays and nothing is answered.
  Someone who can't install here (not managing the taf, or no passkey that signs) is told to answer in KIFF.
  - **Installed from anywhere else**, it's answered too (the iPad's fold-in, Android's tafs#2867). A version that goes live
    from the taf's Versions, the dial's card or its trial approves Coach's held install of that same version once, as
    installed, with its own approval (`TafOpening.AnswerHeldInstall`, `MainWindow.AnswerHeldInstallAsync`). It's matched on
    the taf's tafs cloud id and the version exactly, never a name (`CoachInstalls.HeldFor`). So it never waits in Needs you
    for a version that's live.
  - **Never Extra room:** that would change the Card on Coach's installs. The card offers Install with Windows Hello even
    when KIFF says it can't be approved once, and `HeldAnswers.AnswerAsync` refuses Extra room on it.
  - **Keyed on the action** (`HeldCall.IsInstall`): any held `version_install` is an install, whoever holds it and
    whatever its arguments say. One whose taf or version doesn't read has nothing to install from here: the card says to
    install it from the taf's card and offers no Approve once, Extra room or Allow this from now on (`HoldAllow.Allowable`), and `HeldAnswers.AnswerAsync` refuses both,
    sending nothing. Refuse still goes. The read taf and version are only what installing and the fold-in match on.
- **Change the limit in Coach mode** (the iPad's `changeLimit`), outlined: on a call over a total, after Extra room, and
  on one KIFF takes only this person's refusal for and approving once can't pass. Only for someone who may improve the
  call's taf in Coach (they manage it and may use Coach). Coach opens improving that taf: a lasting change is Coach's.
- **The Card's next steps and Refuse**, outlined, Refuse in red and last. Windows Hello asks for the person first (the
  iPad's Face ID or passcode for the device key), then the device key signs.
- **All of a call's answers stand in one row, together at its start**, each as wide as its words with 24 clear on each side, the yes 132 at
  the least (`PhonePanel.Row`), however wide the card is; what doesn't fit goes under them. While the phone is asked, its panel stands
  where the yes was and the others under it. Every other card on the page has the same buttons (`PhonePanel.Sized`).
- **A PC that doesn't approve** hands Approve once to the phone, for a call KIFF lets a phone answer (`HeldAskScreen.Offers`): the one
  button and panel of every card ([coach](coach.md), `PhonePanel`), which with no phone yet adds one. For any other answer it keeps the
  gate where Approve would be: why it can't, and **Add this Windows PC**. Only a
  Passkey session that knows its passkey approves (`HeldAnswers.Approves`); a Key session, a passkey session with no id
  and a view session keep the gate. Refuse and the next steps stay.
- **Someone without `holds.answer`** reads "Someone who approves on this account answers this." and no answers.
- **A hold this PC can't answer** (no device key, or no version from KIFF) says to answer in KIFF, with **Answer in KIFF**
  opening its page at app.kiff.dev in the app's language.
- **KIFF's lasting refusal** takes the answers away, with its words. `self_review` ("You asked for this…") leaves Refuse
  and the next steps.
- While an answer is on its way, the card's answers are off. Taken, the call leaves Needs you and Home is read again.
  A read of what's held that was asked for before the answer doesn't bring it back (`HeldWatch.StillHeld`).
  Not taken, why shows at the top of Needs you, in red.
- **The paused run goes on at once** (the iPad's `continueHeld`, kiff/tafs#206): once KIFF takes any answer, tafs cloud is
  asked to continue that taf's run (`POST /v1/tafs/{taf}/holds/{hold}/continue`, the taf found by its agent in Home),
  then Home is read again. A refusal isn't swallowed (`HeldContinue`): a run that had already ended says so at the top of
  Needs you, in tafs cloud's words (`run_ended`), and an unreached or other refusal says what didn't go through and why.
  A run KIFF's alert continued first answers 409 (`not_paused`): it went on, so nothing is said. KIFF's alert and the
  hold's expiry still continue a run this missed.
- **Allow this from now on, with the call let out too** (the confirm's body carries its `hold`, `HoldAllow.SendsHeld`): once
  the sheet closes, the paused run is asked to go on the same way (`GoOnAsync`), and from Needs you goes back as below.
- **Then back to the chat that asked** (`HeldContinue.AskingChat`, `HeldContinue.BackTo`, `BackToChat`): when the run went on and tafs cloud's
  answer names the chat (`chat: {taf, session}`, only for the person's own chat with that taf: not a trial, a job's run, a
  door's or another person's), an answer given on Needs you opens that taf on its chat, as the iPad goes back to the chat
  that asked. Only while Needs you is still shown (someone who moved on during the round trip stays where they went), only
  for the call's own taf, and only for a taf Home lists. With no `chat`, a 409, `run_ended` or a refusal, Needs you stays.
  An answer given from Coach or a taf's page doesn't move.
- **Allow this from now on**, below, for someone who manages Cards.
- **Not yet:** Change the limit in Coach mode, with improving a taf; and installing the version Coach's hold names.

## Allow this from now on (`HoldAllow`, `AllowSheet`, `AllowDialog`)

As the iPad's `HoldAllow`, `AllowSheetView` and `AppModel`'s `openAllow`, `loadAllow` and `confirmAllow`:
- **The button** ("Allow this from now on", outlined, under Approve once or Extra room) shows from the held call itself,
  with no request (`HoldAllow.Offers`). It needs all of these:
  - not a sealed fill (`HeldCall.NeedsRelease`, in `HoldAllow.Allowable`): a Card change lifting its breach would allow
    every later fill with no release, and "Let this one go out too" this one;
  - KIFF's `holds.allow` among the person's capabilities on `GET /v1/me`. No list means no button, so nobody taps into a
    route that isn't there yet.
  - `cards.manage`.
  - A listed taf's hold, its taf found in tafs cloud by its agent.
  - A KIFF hold whose every breach a Card change can lift: `per_action_exceeded`, `limit_reached` or
    `resource_not_on_card`.
  - Windows doesn't mark Coach's install hold yet, which the iPad leaves out (`call.install`). That waits for the install
    step.
- **The sheet**, a dialog:
  - **Opening it** asks tafs cloud for the offer on that tap: `POST /v1/tafs/{taf}/holds/{exception}/allow` with `{}`.
  - **No offer** (a `none`, whatever its reason): tafs cloud's words, and nothing to sign.
  - **An offer** shows each change before → after in tafs cloud's words, then KIFF's own lines for each Card that changes,
    then what it would have done.
  - **KIFF's draft**, `GET /v1/me/agent-drafts/{id}`, is read by this PC and signed only when it's what was offered
    (`HoldAllow.Matches`):
    - it's the hold's agent's and, when KIFF says, made from this hold;
    - it retires no Card and adds none;
    - each changed Card is one the offer names and reads exactly as the Card in force with the one change made. That's a
      cap on the held action or a total moved from its figure before to its figure after, in the same unit (and window
      when named), or one value added to the held action's scope;
    - every other term is the same, and so is a Card marked unchanged. What a grant opens (K4, its `opens`, each an
      opening `{class, argument, value}`) is a term too, compared opening by opening in any order: a draft that opens
      more, less or otherwise than the Card in force isn't what was offered.
    - every key of each of its Cards, as KIFF sent them, is one this check reads (`HoldAllowKeys.Known`), so a term KIFF
      adds later is never signed unseen. The keys are kiff/tafs' `vectors/agent-draft-keys.json`, by object (a Card, the
      Card in force, a grant, a per-call cap, a total, a scope, a `quantity_of`, an opening), the same on every app, and its cases are
      this PC's tests over KIFF's own draft (`contracts/kiff-agent-draft-from-hold.json`). A key set to null sets
      nothing; a Card's `id`, when sent, is the Card it revises; a `quantity_of` says what its `quantity` says.
    - Anything else reads "This change isn't what was offered.", with no button.
  - **"Let this one go out too"**, on unless the offer says. With it off, the sheet says the call still waits for its own
    answer.
  - **Round up to {amount}**, when the offer names a rounded figure: tafs cloud makes that draft (`{"round": true}`),
    shown and checked the same way, and the switch stays as it was. The app never rounds.
  - **A read that fails** says "Couldn't read this version's Card." with why.
- **One Windows Hello:** this PC's passkey asserts the draft's confirm itself (`KIFF-Passkey-Assertion` on
  `POST /v1/me/agent-drafts/{id}/confirm`). It signs the version this PC read and, with the switch on,
  `"hold": {"id", "accounting_version"}` at the version the person saw, which KIFF lets go under the same signature.
  - With the switch on and no version, nothing is signed ("KIFF doesn't take your answer to this one.").
  - A session that doesn't approve with this PC's passkey keeps the gate (why, and Add this Windows PC) where Approve would
    be.
  - Closing Windows Hello sends nothing and the sheet says "Cancelled. Nothing changed." (`approval.cancelled`).
- **Taken,** the sheet closes and Home and Needs you read again. **Refused,** why shows in the sheet in the app's plain
  words for KIFF's status (`KiffErrors.Words`, as the iPad's `PlainError`), never KIFF's own text. A sign-out meanwhile
  closes it.

## Your step (`YourSteps`, `YourStep`)

Ported from the iPad's `YourStepCard`, `TafsCloud.YourStep`, `KIFFClient.handoffMessage`/`handoff`/`answerHandoff` and
`AppModel.showSteps`/`canAnswerSteps`/`answerYourStep`/`answerRefusedWords`.
- **What it is:** a step a taf may never take itself, such as approving a bank transfer, which it prepared and handed to
  its owner. Every word on it is tafs cloud's.
- **Where it comes from:** Home's `your_steps`, with each read of Home. A step needs its hand-off; every other field
  reads leniently. A step without its hand-off makes the list unreadable: on the iPad Home then fails as a whole, here
  Home's own lines stay and the steps stay as they were.
- **Its card,** first on Needs you: tafs cloud's title as the eyebrow; the taf's name, 14 semibold; what, 16 semibold;
  why, 14 soft. The vendor's page is an outlined button only when tafs cloud vouched for the link (https, its host given
  apart and the link's own, compared as each reads in punycode, and the button's words), with the host under it, 12 mono
  dim, wrapped and never cut. The host shows as every app shows where a link goes (`PageLinks.HostShown`): one script as
  its letters with its punycode in brackets, a label mixing scripts or in a script not listed as punycode alone, ASCII as
  it is. Anything else is the words only. **Done** and **Skip** show only when this PC can answer: the session's device key is here, and the person
  answers the account's holds (KIFF's `holds.answer`). They're off while answering. "Nothing waiting" needs no step.
- **Windows Hello not ready** (`YourSteps.NotReady`, the iPad's `ApprovalNotReady`): once a step is listed, the window
  asks Windows whether Hello can confirm here (`UserConsentVerifier.CheckAvailabilityAsync`). Until it can, the card says
  "Set up Windows Hello (a PIN is enough) to answer here, or answer on your phone." in place of Done and Skip, with
  **Open Settings** (Windows' sign-in options) when Hello isn't set up for this person, and **Check again**, which asks
  again. A PC with no Hello it can use, or Hello off by policy, gets the line alone. Ready, Done and Skip as before.
  It's asked again when the window comes back to the front (Hello may have been set up meanwhile, as the iPad reads its
  readiness on return) and for each new session.
- **Answering:**
  1. The hand-off is read from KIFF (`GET /v1/me/handoffs/{id}`) for the version to sign. One KIFF no longer waits on
     says it ended and leaves the list.
  2. The person confirms with Windows Hello (a face, a fingerprint or the PIN), the prompt in tafs cloud's words: "Done ·
     Approve the transfer of €1,200 to Acme". Closed, it's "Cancelled, so nothing was approved…"; Hello not set up, or
     failing, it's "Not answered: it wasn't confirmed." Either way nothing is signed or sent, and the step stays.
  3. The session's device key (the TPM key) signs KIFF's `kiff.handoff.v1` (tenant, hand-off, done or skipped, version,
     signed-at), pinned by KIFF's vector. It grants nothing, so it's never an approval.
  4. `POST /v1/me/handoffs/{id}/answer` with `{answer, signature: {signed_at, value}}`. A 409 means it ended meanwhile.
     Taken, the step leaves the list and Home is read again.
  5. A refusal says why in the app's words: KIFF's `error`, else its `reason`, among its six, else "KIFF didn't take the
     answer:" with the app's line (signed out of KIFF for a 401). It shows at the top of Needs you, in red.
  6. A sign-out at any point ends it quietly, sending nothing more.
  7. Answered on Needs you, back to the chat that asked, as a held call's answer goes: Home's `session` on the step names
     it (`YourStep.Session`, `YourSteps.AskedIn`), only for the person's own chat with that taf. With none, or a step that
     ended meanwhile, Needs you stays; on a taf's page, the step's answer doesn't move.
- **Not here:** a step on its taf's page (the request view), and Needs you's count, which counts held calls only.

## A saved sign-in a taf needs (`SignInNeeds`, `MainWindow.SignIns.cs`)

Home's `needs_you` items `sign_in_soon` and `sign_in_stopped`, as the iPad's `SignInNeedCard`, after Coach's chats:
- **The card:** every word tafs cloud's. Its edge is amber when the sign-in needs the person soon and red when it stopped,
  and so is its eyebrow. Then the title, the line, Sign in, and Later (soon) or Skip this run (stopped).
- **Why?:** with a title from tafs cloud, it's a button that opens the answer; with none, the answer shows as it is.
- **Later and Skip this run** are tafs cloud's "not now", sent as the session with `{}`:
  - Later: `POST /v1/needs-you/sign-in/{grant}/{site}/later`;
  - Skip this run: `POST /v1/tafs/{taf}/held-sign-in/skip`.
  - The card goes at once, and Home is read again once tafs cloud says so. A refusal brings it back with tafs cloud's words.
- **Sign in** opens planque's live view (docs/connect-apps.md, "planque's live sign-in view"), once this PC is set up with
  planque. Why it didn't open shows on the card.
- Signed out, no need, problem or put-off is kept.

## An app that signed a taf out (`Reconnect`, `MainWindow.Reconnects.cs`)

Home's `reconnects`, asked for with `can=reconnect`, as the iPad's `ReconnectCard`, after the saved sign-ins: one row for each taf and
app, in tafs cloud's words, and never two for one.
- **Sign in again,** the row's and the brief's, opens that taf's own connection, never another taf's on the same app. With none named,
  Connect apps opens and nothing is started. One signed in elsewhere by now reads Home again, so its row goes.
- **Why it didn't go** stands on the row, or on the sheet that asked. No press ends without a word.
- **On a PC that can't approve,** the row, the taf's Setup, the app's sheet and the connection's own page say that it's done on the
  phone, with no button.

## What a taf handed the person in planque's hosted browser (`HeldSends`, `YourTurns`, `MainWindow.Hands.cs`)

Home's `held_sends` and `your_turns` (tafs cloud's `heldSendsOf` and `handsOf`), after the sign-ins: held sends first,
then "Your turn" steps, each in tafs cloud's order, at most 20 of each. Each is read on its own, and one that doesn't read (an id
or host that isn't one, no taf, or without the words its kind is drawn with) is left out, never Home.
- **The card:** every word tafs cloud's: the taf, the title, the line (a "Your turn" step's is the taf's ask, quoted),
  and until when it waits. A held send and a step have **Not now** and **Open**; a send that couldn't be shown has
  **OK** alone, since nothing can be sent.
- **Open** asks planque for the hand's view, signed as this PC in KIFF's approval window:
  `POST /v1/accounts/{tenant}/grants/{grant}/hands/{hand}/view` with `{}`. The view opens over the window, as Sign in
  does, only on planque's own views (`/browser/view/`). A held send's view is planque's own page: the page as it was at
  the hold, what would be sent (secret values masked), **Don't send** and **Send it**, and what happened, all in
  planque's words. The app never sends a held request itself: Send it is on the view, so trying again is always Open
  again, with a fresh view.
- **Not now**, and **OK** on a notice, is planque's decline, `…/hands/{hand}/decline` with `{}`, signed by this PC's
  device key alone (`HeldSendAsk.SignDeclineAsync`). It only ends the hand, so planque takes it as a sign-in's cancel,
  with no approval window: Windows Hello isn't asked, and a PC with no passkey can still say Not now.
- **A hand that no longer waits** (planque's 410) leaves at once, and Home is read again; closing a view reads Home again
  too. Why anything else didn't go through shows on the card.
- **This PC never asks planque to send.** `HeldSendAsk` builds only Open and Not now; Send it, and how it ended, are on
  planque's view. A row leaves once Home no longer lists its hand.
- Signed out, no hand, problem or ask is kept.

## A reply that waits to be sent (`HeldReply`, `MainWindow.HeldReplies.cs`)

A taf's newest reply that its person has to send is a row, from that door's light on Home: tafs cloud's line, which opens the taf at
that case, and Set aside in tafs cloud's words, which sends nothing and isn't signed. **Set aside takes the row and its number away at
the press,** since the taf's next reply can read word for word the same; that one shows once Home is read again. Refused, the row is
back and says why.

## A taf's question (`RepliesWaiting`, `MainWindow.RepliesWaiting.cs`, `TafQuestion`)

A taf that can't go on without a word or a choice from the person its run acts for asks with kiff/agents' `ask_owner`
card, and its run waits on it in its chat for a day at most (tafs `docs/chat.md`, "A taf's question"). tafs cloud turns
it on with `TAFS_ASK_OWNER`, once every app draws both halves below, as Android's `docs/android-app.md` sets them. The app
decides nothing about it.
- **In Needs you:** Home's `replies_waiting`, in tafs cloud's order, one per run, each a card after the refusals with every word
  but the eyebrow tafs cloud's: Needs you in amber, `words.line`, and `words.open`. Open opens the taf on Chat, whatever
  tab its page was left on. A row with no taf, run, chat or either of its words is left out, never Home, and a second for
  the same run too (`RepliesWaiting.Read`). Only a question whose taf this PC lists is drawn, since Open goes to its page.
  A question still waits on the person, so Needs you never says nothing does while one is there. Read with each Home read;
  signed out, none is kept.
- **In the taf's chat** (`TafPage.QuestionView`): the card where it was asked, on the panel with an amber edge: its title,
  its words, then one outlined button per choice in the taf's own labels (`TafQuestion.Choices`; a choice with no label
  or no value is no button). A choice is the option's value on the taf's own route, `POST /v1/tafs/{id}/components/{card}/answer`
  with `{answer, session}`, the question's own chat, which kiff/agents takes it only from (`TafQuestion.Answer`; none
  without that chat). The run goes on and is followed again; a 409 reads the chat again, and any other failure says why
  under the chat. With no choices it's the question alone: a message typed in that chat answers it. Answered, it shows
  kiff/agents' words for the answer and no buttons. It's words, never an approval: nothing is signed.

## A question that ran out

It isn't in Needs you and counts nowhere: nothing waits on an answer to it. It stands in its taf's own chat for its week
(A taf's page, "A question that ran out").

## Did this happen? (`DidThisHappen`, `Unproven`)

Ported from the iPad's `DidThisHappenCard` (NeedsYouView.swift), `KIFFClient.Unproven`/`didThisHappen` and
`AppModel.loadUnproven`/`mayAnswerHolds`.
- **What it is:** a money call whose outcome KIFF can't prove: its answer was lost, the app refused it with nothing
  showing it had no effect, or it's one of the first calls of a new money operation. The person says whether it
  happened.
- **The read:** `GET /v1/me/did-this-happen`, a plain read as the session, when Needs you opens and with F5, as the iPad reads it on
  open and on pull-to-refresh. Only for someone who answers held calls (KIFF's `holds.answer` in `GET /v1/me`'s capabilities; an account that
  lists none may). A call needs its proposal; its title is "" and its status unknown when not said; any other field of
  the wrong kind fails the read, which keeps the list. No `calls` is none. A sign-out clears it.
- **Its card,** before the held calls: the amber edge; "Did this happen?" in amber, 13 semibold; KIFF's words for the
  call, else its title, 15 semibold; the amount only without KIFF's words (two places unless KIFF says, and "725 (no
  currency)" with no unit); why KIFF asks, in its words, 13 soft.
- **"Nothing waiting"** only with no held call and no call to say about.
- **The answers:** the iPad's Yes and No are signed like an approval (`tafs.happened.v1|…`). On a view-only PC, for
  someone who answers held calls, the card says why it can't approve and offers **Add this Windows PC**, as the iPad's
  `ApprovalGate` shows `ApprovalNotReady` only while a device can't approve. A PC that approves (a key or passkey
  session) shows neither the line nor buttons until Yes and No are ported. The line about No goes with the buttons, so
  it isn't shown.

## Answering a held call (`HeldAnswers`), the signing

Ported from the iPad's `AppModel.answer(_:with:)`, `kiffAnswer`, `canAnswer`, `lastingRefusal`, `refusesOnly` and
`KIFFClient.answerMessage`/`approveOnce`/`reject`/`changeCard`, signed as KIFF's desktop spec says (§2.5, §2.6). The
card's buttons come with the passkey's wiring; this is what they send.
- **The message:** `kiff.answer.v1`: tenant, the hold's id, `approve-once`, `reject` (a next step too) or
  `change-card`, the next step or empty, sha256 of the note in hex or empty, KIFF's accounting version for the hold, and
  signed-at.
- **Which key:** approving once and extra room grant authority, so this PC's passkey signs them. One fresh Windows Hello
  assertion, its challenge base64url(sha256) of the message, checked before anything is sent: kiff.dev, the person
  verified, a passkey that can't leave this PC. It goes as `"signature": {"signed_at", "passkey": {credential_id,
  client_data_json, authenticator_data, signature}}`. A refusal, with a next step or not, grants nothing: the device key
  (TPM) signs it, as `"signature": {"signed_at", "value"}`.
- **The routes:** `POST /v1/me/card-exceptions/{id}/approve-once`, `…/reject` (with `next_step`) and `…/change-card`.
- **Who answers here:** the hold came from KIFF with its version, the tenant is known, and the session's device key is
  here. Approving takes a passkey session with this PC's own passkey besides.
- **What it comes to:** closing Windows Hello is "Cancelled, so nothing was approved…"; an assertion KIFF would refuse is
  "Not sent: it wasn't confirmed."; either way nothing is sent and the call stays. KIFF's refusal is worded as the iPad's
  (`self_review`, `role_forbidden`…), and a lasting one is kept for the card: `self_review` leaves Refuse and the next
  steps, any other takes the answers away. A sign-out at any point sends nothing more.

## Where the calls come from

**From KIFF** (`KiffHeld`), as the iPad's `KIFFClient.heldCalls` and `KIFFMapping.held`, with each read of Home's list:
at sign-in, when Coach asks for Home, and with **F5** on Needs you, the Windows form of the iPad's pull-to-refresh. It's
`GET /v1/me/card-exceptions?status=held`, a plain read as the session, as the iPad's.
- **Decoded as the iPad's synthesized `CardException` decoder:** a hold missing its id, subject, action, entity, status,
  breaches or time fails the read, and so does any field of the wrong kind where it's there and not null (a decimal
  parameter, a unit without its scale, a next step that isn't text, a string limit, `"kind": 1`, a time that isn't ISO
  8601 with an offset or Z). Needs you then stays as it was. Only the taf's words (left out when they aren't text, never
  the hold) and the arguments (written as text whatever they are) are read leniently. A Card unit's hold
  (`kind: card_unit`) is left to its own panel.
- **Under its holder,** as the iPad's `holderName ?? aTaf`: the taf by its agent in KIFF, from Home's list, with its
  avatar in its colour; Coach for Setup's agent, or Coach's own as tafs cloud names it; else "A taf", with no avatar.
  **One with no name here takes no yes** (`HeldCall.RefuseOnly`), by any way: no Approve, no ask of the phone, no next step and
  no "Allow this from now on", only Refuse, whatever the call says of itself. Home's list is read again for it at once
  (`HeldWatch.ReadsHomeFor`; for the same agent again after 15 minutes at the earliest), with "Loading your tafs…" meanwhile, and its
  Approve comes with the name: a taf made on another device a minute ago. Only a taf's calls are listed in the
  sidebar's NEEDS YOU (the iPad's `HomeSplitView`); all are on Needs you and in its count.
- **What it asks:** its title, with its action in words unless the title names the action's last word (`Says`).
  planque's four letters ending a tool's name never show. With no arguments kept, the entity follows.
- **The amount:** KIFF's `moves` text, when KIFF sends it (none when KIFF couldn't read it, or sent it in a shape that
  doesn't read: the card says so); else a
  parameter KIFF declares a unit for, written as money; else the parameter a breach sums, as a bare number; else none.
- **Why:** KIFF's own words for people when it sends them; else the Card's in money ("€150.00 is over the €100.00 limit
  for one call"); else in a count ("1 call a day for each invoice id: this would be the 2nd for in_42"); else the
  breach's or the hold's reason; else what the outcome means. A call over both a one-call limit and a total, and not
  approvable once, names the total.
- **The ordinal** ("the 2nd") is written as Apple's formatter writes digits in each shipped language (1st, 1er, 2.,
  2.º, 2º, 2e). .NET has no ordinal formatter.
- **Details:** what it's on, one line an argument as KIFF keeps them ("payment_intent: pi_…"), folded under Details as
  the iPad's. Not the amount, and not KIFF's own arguments (`kiff_operation_id`, `kiff_about`, `kiff_reason`). A list or
  object is written out in full, never "…": its items (1, 2, …) and fields below its name, two spaces deeper each level,
  keys in code point order at every level, an empty string below the top as `""`, a number exactly as sent, a direction
  mark dropped and a line break as a space (`KiffHeld.Details`), so a held browser call's `steps` are what the owner
  reads. Every app writes the same lines, from kiff/tafs `contracts/held-arguments.json`.
- **The taf's own words:** one plain line each, control and format characters and breaks as spaces, cut at 120 and 280
  with "…". They're never KIFF's amount, rule or action.
- **When it lapses:** KIFF's `expires_at`, else ten minutes after it was held.
- **"answer by":** its time in this PC's zone, 24-hour, with its day when it isn't today (`ChatTime.Deadline`): "answer by
  00:27" today, "answer by Tue, Nov 17 00:27" on another day, the day as the chat's own header writes it in the
  language's order, with the year when it isn't this one. A call can be held for days, and a time alone would read as
  today. The same goes for the sidebar row, the Overview row, the notification and a Coach card this app can't draw.
- **Drawn again with each read:** NEEDS YOU in the sidebar, Needs you's count, and Needs you or the Overview when open.
  A sign-out clears them.
- **Not like the iPad:**
  - A read that fails, or can't be read, is silent and keeps what's shown, as the Record's. The iPad's refresh says
    "Couldn't load from KIFF" and tries again.
  - Needs you's count is the held calls'. The iPad uses Home's `needs_you` count when tafs cloud sends it; that comes
    with Card units and steps.
  - Not yet: reading again at the next expiry and on return to the app.

## A Card unit's requests (`CardUnits`, `CardUnitPanel`, `MainWindow.CardUnits.cs`)

The iPad's `CardUnitExceptionPanel`, `discussCardUnit` and `dismissCardUnit`.
- **Where:** Home's `card_unit_exceptions` on Needs you, after Did this happen? (they count against "Nothing waiting"),
  and each taf's own on its Setup, first (tafs cloud's Setup read). One without its id, title or words is left out.
- **The panel:** tafs cloud's title (16 semibold), words (14, soft) and history (12, dim).
  - **Its Coach button** (tafs cloud's `action_title`), for whoever manages the taf and may use Coach: Coach opens
    improving that taf, with tafs cloud's `coach_text` in its box, nothing sent.
  - **Dismiss** (its `dismiss_title`, in the no colour), for someone who answers the account's holds on a PC with its
    device key. It's asked first ("Dismiss {title}"), then:
    1. KIFF's request is read again (`GET /v1/me/card-exceptions/{id}`). Only the same request (its id), a Card unit's,
       still held, for this taf's agent, with its version, goes on. Anything else says "This request changed. Read it again before dismissing it."
    2. Windows Hello over "Dismiss {title}". Closed or unconfirmed: "Not dismissed: it wasn't confirmed.", and nothing is
       sent.
    3. KIFF's `kiff.answer.v1` refusing it, at the version read, signed by this PC's device key, posted to `…/reject`.
  - **Dismissed:** it leaves Needs you and the taf's Setup at once, and Home is read again. Refused: "The request
    wasn't dismissed." with KIFF's words, under the panel. Off while it goes.
- A sign-out clears them.

`--sample` shows the iPad's two sample calls for screenshots, and never reads KIFF: Deploys' migration and Bill pay's
€8,400. Their words are the shared sample words, so they're in every shipped language. Needs you's row in the sidebar carries their count at its end, as
the iPad's sidebar list draws a row's badge: a plain number, 15 regular, in the soft colour (not the
tab bar's red pill). The row is named with it: "Needs you, 2".

The page is capped at 760 wide, from the leading edge. The iPad's has no cap; on a wide window, cards
that wide would put the amount far from the answers.

## Notifications (`HoldToast`, `Toasts`)

While tafs runs, a call KIFF holds gets a Windows notification, as the iPad's hold alert (`HoldNotification.words`,
`PushDelegate.open`), for someone who answers held calls (KIFF's `holds.answer` on `GET /v1/me`, none listed allows, as
the iPad's `canAnswerHolds`), once they turned alerts on for this account in Account › Alerts. With Sound off, it goes to
Notification Center without a banner or sound, as the iPad's passive alert (tafs cloud's `push.ts` `quietFor`, and
`PushDelegate.swift:81-82`):
- **Its words:**
  - "Rae needs you": a listed taf's name, "Coach" for Coach's own agent (`setup`), and "A taf needs you" for an agent no
    taf has, as the iPad's `HoldNotification.fill`;
  - then "Refund order 42, €150.00 · Over €50 each. Answer by 14:05. Nothing is sent until you approve.", answering by
    this PC's time, as every screen here shows it.
  - **While the PC is locked, only "A taf needs you"**, because Windows shows notifications on the lock screen by
    default: no taf, amount, reason or deadline, as the iPad's alert with previews hidden and Android's while locked. It
    still opens that hold. The PC counts as locked when the input desktop isn't the person's own, or can't be read.
    Locked is read when the notification is made: one shown while the PC was unlocked keeps its details in Notification
    Centre, and they show there if the PC is locked later, as a phone keeps an alert shown with previews on.
- **When it's read:** with each refresh of Home's list, and about every minute while a session is in use. The iPad
  hears of a new hold by push instead, which Windows doesn't have yet (a push or relay signal from KIFF would replace the
  timer; until then it's the slow fallback). Minimised for more than ten minutes, the minute's read stops; the window
  coming back reads once.
  - **The timer's read** (`HeldWatch`): each wait is a minute moved up to 20% either way, so windows don't read KIFF in
    step. It reads only the holds, reusing the capabilities already read (`GET /v1/me`), and reads them again only
    every 15 minutes. Sign-in, F5, Home's refresh and coming back to the window read both.
- **Which holds:** one KIFF has held since the last read of Needs you. A session's first read notifies nothing, so opening
  tafs doesn't announce what was already waiting: it's all in Needs you. A sample is never notified. A sign-out starts
  again. A hold at or past its time to answer (`expires_at` at or before now) is never notified, as on the phones: it
  can't be approved any more, though KIFF may still list it (`HoldToast.New`).
- **One per hold:** each is tagged with the SHA-256 of the hold's id (Windows keeps 64 characters), so it's never shown
  twice.
- **Gone when the hold is:** a hold no longer held at a read, answered elsewhere or lapsed, loses its notification, as the
  iPad's `removeAlerts(forHold:)`. A sign-out takes every notification of tafs's away, so the last account's calls never
  stay on a shared PC.
- **Clicking one** brings the window forward and opens Needs you with that hold's card in view, whether tafs was open or
  the click started it. The hold is kept until Needs you lists it, as the iPad's `requestedHold`: a click that started
  tafs lands on it after sign-in's first read, and one naming a hold not read yet reads KIFF again (`onHoldAlert`). A
  session starting keeps it (a click while signed out lands after signing in); only a sign-out forgets it. Starting a
  session clears tafs's notifications.
- **How:** the Windows App SDK's `AppNotificationManager`, which works for an unpackaged app. It's registered at start
  (never for a screenshot). On a PC that refuses it, there are no notifications, and Needs you still shows every hold.
- **Not yet:**
  - a notification while tafs is closed, which needs a push from tafs cloud, as the iPad's;
  - Approve and Refuse on the notification itself;
