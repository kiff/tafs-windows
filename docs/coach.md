# Coach mode

Coach mode is the iPad's `CoachPanel`, as in the reference set's `coach.png`. It's where tafs are set up, connected and
changed, over whatever is open. The core is `Tafs.Core.Coach.CoachScreen`; the window hosts `CoachPanel`.

- **The panel:**
  - It slides in from the right, a third of the window wide, over what's open (which stays in view), the sidebar too.
    It eases out over 0.22 s, as the iPad's, and slides back out when it closes, while the backdrop fades.
    With Windows' animations off (Settings › Accessibility › Visual effects), it fades instead, as the iPad's does with Reduce Motion.
  - It's on the background, with a soft shadow at its left edge (the iPad's: black at 18%, 24 out). Resting full screen it has none: nothing is beside it, and the shadow would only reach past the window's edge (`CoachScreen.ShadowShown`).
    A 16-wide strip down its left holds the handle. Coach's own wash is only under the intro, padded 20.
  - Behind it, a backdrop of black at 12% closes it on a tap, as Back and Escape do.
  - ⤢ makes it full screen and brings it back to the width it had, its edge moving over the same 0.22 s.
  - **Its width,** as the iPad's handle: the left strip drags it wider (to the left) or narrower, never below a third, the
    width it opens at. Ending within 40 of the window's width makes it full screen; ending more than 60 narrower than a
    third closes it, and it opens again at the width it had. The arrow keys on the strip do the same, a tenth of the window
    at a time, without closing it. Narrator reads it as "Coach mode's width" with "Drag to make it wider or narrower", and
    the pointer shows a resize arrow over it (`CoachScreen.Dragged`, `CoachScreen.Dragging`).
  - **Kept for the next time,** as the iPad's `coach.width` and `coach.full`: the share of the window and full screen, in
    `%LOCALAPPDATA%\tafs\coach-width` (`CoachWidth`). Anything else there opens it at a third.
  - Focus moves to Back when it opens, and back to the sidebar's Coach when it closes.
- **The toolbar:** on the background, as the iPad's bar. Full screen and Back, in Coach's blue, on a pill; the title "Coach" in the middle.
  Back's tooltip says "Close Coach mode". Once Coach is there, for someone who may use it, New conversation (✎) and Coach's
  conversations (⋯) on a pill on the right, as the iPad's.
- **Before Coach starts,** the iPad's intro (`SetupChatView.introBefore`):
  - "Coach mode", 30 bold, in Coach's blue;
  - the line naming how this PC asks ("You approve with Windows Hello");
  - Start, the iPad's primary button (below); off, as the iPad's, the dim at 22% with the soft ink, 54 high, corners of 16;
  - the footnote "Starting asks for Windows Hello once."
- **Windows Hello** is the product's own name, the same in every language, as the iPad names Face ID or Touch ID.
  The word book has no word for it, so it's `CoachScreen.Biometry`.

## Starting Coach (`CoachStart`)

Ported from the iPad's `AppModel.startSetup`, which its Start calls (`SetupChatView.introBefore`), with `setUpPlanque` and
`enrolPlanque` as its first step (kiff/tafs `ios/Tafs`, at d14217f).

- **Who:** only a passkey session that knows its passkey (`CoachStart.MayStart`). The iPad signs Setup's draft only with
  its approval key under a biometric Face ID; this PC's TPM device key asks no one, so a key session never gives that
  authority. Any other signed-in session reads the iPad's gate line where Start would be ("This device can't approve.
  Approve on another device signed in to your account.", its `ApprovalGate` in `introBefore`); if Start is reached anyway,
  nothing is read, asked or sent.
- **The order, as the iPad's:**
  1. `GET /v1/setup`, as its `setupRead`. Here it comes first, so nothing is asked for what won't be sent.
  2. **One confirmation, before anything is sent.**
     - Windows Hello, once. With no Coach yet, the one Hello is Setup's draft's own `KIFF-Passkey-Assertion`, built in
       full first (body and `signed_at`, `SigningTime.Next`'s, milliseconds kept as written in the message and in `t=`),
       as the iPad's prepared requests are. With Coach already there, it confirms over `tafs.setup.v1|{tenant}`, the
       iPad's message.
     - Closing Windows Hello sends nothing and says "Cancelled. Nothing changed." under the intro (`approval.cancelled`).
       One that doesn't verify, or a sign-out meanwhile, stops quietly, as the iPad's failed Face ID.
  3. **planque**, unless this session set it up already (`planqueReady`, kept until sign-out): `PlanqueEnrolment` with
     the session's TPM key (`keys.md`).
  4. **Setup's draft**, as the iPad's `submitNoToolsDraft`: `POST /v1/me/agent-drafts` with
     `{"agent_id":"setup","label":"Setup","no_tools":true}`. It's signed as an approval, by the passkey's assertion only:
     anything else fails closed and signs nothing.
  5. **Its key, claimed by tafs cloud**, as the iPad's `TafsCloud.startSetup`: `POST /v1/setup` with `draft_id` and
     `claim_secret`, so the key never reaches this PC.
  6. Coach's thread is read again, as the iPad's `loadSetupThread`.
- **A sign-out meanwhile** stops it: after the confirmation, after planque's enrolment and after the draft, nothing more
  is sent once another session began (the iPad's `accountGeneration`). A late answer never sets the last account's device
  id for the next session's proofs.
- **What stops it says why**, under the intro, and what comes after isn't sent:
  - planque not set up (`keys.md`'s words);
  - KIFF's refusal of the draft, "Couldn't start." with why, read as the iPad's `KIFFClient.send`: KIFF's `error`, else
    "KIFF answered 500", and a 401 as signed out of KIFF;
  - the TPM key gone or refusing, "Couldn't start." with its code;
  - an answer with no claim secret, "KIFF didn't answer as expected";
  - tafs cloud's refusal.
- **While it runs,** Start says "Starting…" and is off, as the iPad's `startingSetup`. A sign-out meanwhile drops it.

**Coach talks first** (`FirstStart.TalksFirstStartable`, `CoachStart.TalkFirstAsync`, as the iPhone's
`talksFirstStartable` and `startCoachTalksFirst`; design `coach-talks-first-mockup`, frame 2). When tafs cloud's start
says `talks_first: true` (behind its `TAFS_COACH_TALKS_FIRST`), Coach's first start is its agent alone:

- **What's sent:** only that exact draft, as served, byte for byte: one `kiff.request.v1` request, `POST /v1/me/agent-drafts`
  to KIFF's API, for Coach's own agent (`setup`), with no Card in KIFF's words and no card title, whose body holds
  `agent_id: "setup"`, `no_tools: true` (a JSON `true`, never a `1`), an optional `label` in words, and nothing else, each
  key once. Anything more (a Card, a batch, another agent, another key, a second request, even one this PC can't read)
  isn't this: a key session starts nothing, and a passkey session goes the usual way, behind Windows Hello.
- **How:** signed by the session's TPM device key (`KIFF-Device-Signature`) with no Windows Hello, then claimed by tafs
  cloud. It grants nothing: KIFF's gateway offers an agent only the tools a Card of its own covers. No planque
  and no alerts here: those come with Coach's tools, under their own approval (`planqueReady` stays as it was).
- **The claim:** KIFF answers a session that approves with `claim_secret`, and a PC that approves nothing (a view session)
  with `sealed_claim`, sealed to tafs cloud (kiff/tafs docs/coach.md, "A device that approves nothing starts Coach too").
  Exactly one of them goes on to `POST /v1/setup`, as it came (`ClaimBody`, `SealedClaimBody`): this PC never opens a
  sealed claim, so it never holds what mints Coach's key. Both, or neither, is "KIFF didn't answer as expected", and
  nothing is claimed. Start's own way, behind Windows Hello, takes only a claim secret.
- **Who:** any session with a device key to sign the draft (`CoachStart.MayTalkFirst`), a view session too: talking to
  Coach is no act. Whether it's offered is tafs cloud's: it serves this start to a view session only while it holds the key
  KIFF seals that session's claim to. Without it, a view session keeps "This device can't approve" where Start would be.
- **The panel:** the box is there from the start, with no Start button. Send starts Coach's agent alone, then sends the
  words; not started, they go back in the box with why over it.
- **After:** Coach's box stays open while its tools are to give when tafs cloud's read says `tools.talks_first: true` (a
  JSON `true`, on this read only, never remembered): `CoachTools.LocksBox` is false then.
- **Tools another device gives:** when tafs cloud's read says `tools.approves_here: false` (a JSON `false` only), as it does
  for a view session, the tools row is the app's own line, "This device can't approve. Approve on another device signed in
  to your account." (`approval.device_can_not_approve_approve`, `CoachTools.ElsewhereLine`). It opens nothing, and no Give
  is offered here.

**tafs cloud's first start** (`FirstStart`, from `/v1/setup`'s `start` before Coach exists), as the iPad's
`TafsCloud.CoachStart`, `startCoachTogether` and `sendTogether`, with `RequestsTogether`:
- **Start's own screen** (`SetupChatView.startScreen`, the iPad's `oneScreen`), when tafs cloud gives its words (`lead`
  and `start`):
  - "Coach mode";
  - tafs cloud's line;
  - what's signed, as `CoachToolsGiven(start: true)`: Coach's Cards in KIFF's words from this PC's own preview
    (`SignCheck`, below: the card title, then each Card's title and lines), then every group and tool under the step's
    details, folded at first, or the batch's lines;
  - Start in tafs cloud's word;
  - `does` under it.
- **The Card step** (as the iPhone's `cardStepScreen`, kiff/tafs#2112, and Android's, #2115), in place of Start's own screen
  when every one of its lines came in tafs cloud's `start.words` (`FirstStartWords.CardStep`), this PC's button included:
  - the title, then four lines: what the approval allows, what always waits for the person, how this PC signs
    (`sign_passkey`: with its passkey, never the phone's line) and how to stop it;
  - the plain list: each group of Coach's tools, each tool with what it does and its limit a day;
  - folded under "Exactly what you sign", Coach's Cards in KIFF's own words from this PC's preview (`SignCheck`), as signed;
  - the box isn't drawn: tafs cloud's `locked` line stands in its place, else the app's own
    (`coach.tools.write_after`), so it never opens for want of words;
  - one button with the whole sentence for this PC: `buttons.passkey` ("Approve with your passkey").
  - **Shown = signed, failing closed** (`CardStepCheck`, a port of the iPhone's): the tools marked `in_draft`, each with its
    `tool`, `card`, `limit` and `asks`, are compared both ways with the draft the button signs. Each signed Card is read
    on an allowlist:
    - its id, `subject` (the draft's own agent) and `domain` (gateway);
    - `on_exceed` (owner or refuse, with a hold's expiry only on owner);
    - grants that name an action and nothing else;
    - exactly one aggregate, a count a calendar day, with a whole limit.

    The tools batch must connect only the step's tools, as Coach's own server at this app's tafs cloud (`{api}/v1/mcp`,
    `mode: verify`, `control: true`). Anything else, a tool twice, or a limit or `asks` that differs is a mismatch: no
    button, and "What you're asked to approve changed since it was shown. Nothing was approved."
  - **Only what it showed is sent:** at the tap, `/v1/setup` is read again before Windows Hello. If its requests aren't
    byte for byte the ones shown (`FirstStart.SignsAsShown`), or its list no longer matches, nothing is signed or sent,
    and the step is drawn again from that read (`StartOutcome.Changed`). A Card step the person never saw is never signed.
  - Without every line, Start's own screen is as before.
- **Shown = signed, from this PC's own read of KIFF** (`SignCheck`, `Tafs.Core/Coach/SignCheck.cs`, as Android's
  `SignCheck`, kiff/tafs#3663):
  - The PC makes the draft's canonical bytes (RFC 8785 JCS) and asks KIFF's preview of exactly those, as its own session:
    the draft alone at `POST /v1/me/agent-drafts/preview`, or `{connections, draft}` at the gateway's
    `POST /v1/connections/batch/preview` when the batch is signed with it. It signs nothing.
  - `SignCheck.Draft` holds the bytes to KIFF's answer and answers nothing for: a body that isn't its own JCS, a key a
    draft doesn't carry, another agent (in the body or the preview), a Card the preview doesn't word or one it words that
    the draft doesn't hold, a blank line, or a digest (`openings_digest`, `contract_digest`) other than the preview's.
  - Start's screen and the Card step draw Coach's Cards only from that answer. Start stays off while the preview runs,
    and the out-of-date line (`version.out_of_date_card`) stands in its place when it didn't hold.
  - At the tap, `CoachStart.StartAsync` previews again (`StartCalls.Preview`) and signs and sends those canonical bytes only
    if the check holds. A preview that words anything else is a changed start, read and drawn again; one that doesn't
    answer is "Couldn't start".
- **Startable, as the iPad's `startable`:**
  - it's `to_give`;
  - the draft is a `POST` to `/v1/me/agent-drafts`, not for the gateway;
  - it has KIFF's words for its Cards. Never Cards the person hasn't read;
  - and either the batch (`POST /v1/connections/batch`, for the gateway) with `kiff.requests.v1`, or the draft alone with
    `kiff.request.v1`.
- **Signed only as Start's screen draws it.** A first start without tafs cloud's words opens the iPad's tools step, which
  isn't on this PC yet. Here it asks and sends nothing, and Start turns off.
- **The pair** (`kiff.requests.v1`): the iPad signs it only with its approval key under a biometric Face ID, and this
  PC's only such key is its passkey. Its header is KIFF's passkey form for two requests under one approval,
  `KIFF-Passkey-Assertion: t=…,a=…,with=sha256:…`: the pair's `v3` header (`docs/secure-connection.md`) in its passkey
  form, its challenge base64url(sha256) of the same `kiff.requests.v1`, which KIFF's API and gateway both take. `PasskeyPairContractTests` checks each header the way
  KIFF does. How it goes:
  - Both requests are built in full, with one `signed_at` (`SigningTime.Next`'s, milliseconds kept as written), before
    anything is sent. The batch is exactly the bytes tafs cloud wrote (`GetRawText`); the draft is its canonical form,
    the bytes KIFF previewed (`SignCheck`).
  - One Windows Hello assertion signs once, its challenge base64url(sha256) of the scheme, the account, `signed_at` and
    the two `kiff.request.v1` messages' hashes, sorted. Each request carries it with the other's hash. Anything but a
    passkey session that knows its passkey fails closed.
  - Then planque, then the batch to KIFF's gateway (`https://mcp.kiff.dev`, the session's token on exactly that host),
    then the draft once the batch answered, then tafs cloud's claim. A sign-out after the signature, the enrolment, the
    batch or the draft sends nothing more.
  - A refused batch says why, read as KIFF's (`error`, else "KIFF answered 502"), and the draft isn't sent.
- **The draft alone** (every tool already connected): tafs cloud's draft in place of Setup's, signed and sent as Setup's
  is, so the one Windows Hello is its assertion. A draft with no claim secret says "Couldn't start. KIFF didn't answer as
  expected. Try again."
- **Not for Windows:** the iPad's separate approval key (`registerApprovalKey`, `approvalKeyUnheld`). A Windows session
  signs with one key.

## Coach's thread

Signed in, opening Coach reads its newest conversation (`CoachChat.LoadAsync`, from `AppModel.loadSetupThread`), through
Home's read, so the token goes only to the exact hosts: `GET /v1/setup` for Coach's id, `GET /v1/tafs/{id}/chats`, then
the newest by update's `GET /v1/tafs/{id}/conversation/{session}` (the whole thread without a list). The iPad's
`X-Time-Zone`, which can set a new account's zone, is left out, so opening Coach changes nothing.
Also: times are in this PC's zone, not the account's (not read yet); a `working` without its session reads as not at
work, where the iPad's decoder fails the thread.
- **Read as the iPad's decoders:** a message without its time, sender, text or session fails the thread, while work or a
  line it can't read is left off; a list entry without its session, title, start or update fails the list.
- **No Coach, or `/v1/setup` unread:** the intro stays. A conversation that can't be read or decoded says so under the
  intro, red at 13: "The conversation couldn't be loaded:" and why (for one that doesn't decode, the app's own words).
- **Drawn as `SetupChatView.thread`** (`CoachPanel.ShowThread`), each message once, in order: a header where a day starts and
  a small time under each message (`ChatTime`, as in a taf's chat, docs/taf.md); the person's words on the right in the brand bubble, an answer as what they chose (`ownerWords`), with
  "Answered the card above"; Coach's words full width at 16 under "Worked for 12 s ›", which opens the steps in Coach's
  words (`WorkLog.rows`: "2 tries", failures only when nothing worked); a run's start as a centred line of two lines at
  most; then **While you were away** and the handed tasks' lines ("↳ Rae: …").
- **Coach at work, as it goes** (`CoachLive`, as the iPad's `setupLive` and `LiveWork`): while the thread names a run of Coach's at
  work (`working.run`), its stream is opened again from its first step, on the route a taf's run takes
  (`TafChatStream.ResumePath`), once a run, and drawn under the thread as a taf's chat draws it (`ChatViews.LiveWork`): the live
  line with its spinner ("Thinking…", the step at work, "Waiting for you") and the steps done so far. A sent message, a card
  answered here or on the phone, and a chat opened while Coach works all show it. Once the stream ends the thread is read
  again, which has the answer. No run named, a stream that doesn't open or breaks, or another conversation opened: nothing is
  drawn, and the thread is read as before.
- **Coach's cards** are read with the thread, as the iPad's `SetupThread`: one it can't read is left out; one shown again
  replaces itself in place; a card its run waits on goes after Coach's words with it. Each field the iPad declares is read
  with its decoder's shapes: absent or null is none, another shape leaves the card out; an answer whose state or words
  aren't words leaves the card unanswered. A kind not drawn yet is left out, and
  an answer to one stays in its bubble, in the person's words ("Approve", a confirm's option).
- **A questions card** (`QuestionsCardView`, as `QuestionsCard`): Coach's words, its title as an eyebrow ("Setup needs"
  without one), "0 of 2 answered", each question numbered with its choices in a wrapping row (`WrapRow`, as `FlowRow`), then
  "Something else…", which opens a field for the person's own words; a multi question takes several. Send answers (the brand
  button) once every question is answered; Chat about this puts the card away ("You're talking these questions through…",
  Show them again). Answered, it's one line, "Your answers · Test mode · Weekdays", and the answer's bubble is folded in.
- **A notice** (as `SetupComponentView.notice`): its title at 14 in its tone's colour (error the red, warning the amber,
  success the green, else soft), its words in the ink, on that colour at 10%.
  - **KIFF's rows on a rules notice** (kiff/tafs docs/coach.md, "The notice's rows"; `CoachCard.AgreeableRows`, as the
    iPhone's `agreeableRows` and Android's `rowsByRule`): where tafs cloud serves the notice with `cards`, its text is only
    the lead-in. Under it, KIFF's `card_title`, then each rule's `title` with KIFF's `lines` for the Cards whose `rule` names
    it, then the Cards under no rule (or a rule the notice lacks), every Card drawn once. Words are drawn as served words are
    (`ServedWords.Drawn`): direction marks and characters that draw nothing out, a line left empty dropped. A notice with
    `lines_error`, no `rows_digest`, no Cards, a Card with no line that draws, or no rules list draws no rows, and its
    confirm offers no Agree. A row key of another shape fails the card, as the iPhone's decoder does; a rule's heading of
    another shape is none.
- **An approval** (as `SetupApproval`):
  - "NEEDS YOU · APPROVE", and planque's own words for the connection, read from planque as this device with its digest
    checked (`PlanqueGrants`); its exact terms under Details; "This request doesn't match what it shows" when the digest
    doesn't. A connection already connected says so in one line (tafs cloud's `connection`, else "Stripe is connected").
  - **What of it isn't here yet** (`ApprovalCard.Reading`, the shared table's `late` rows): planque's request, tafs cloud's mark of what
    approving signs (`signs`), or KIFF's draft with its Cards, on a card that carries a taf's Card. One line where Approve will be says
    "Reading the request…", with Approve off; a minute on, or once a read failed, "Couldn't read what to approve." with why where the
    read said it, and **Try again**, which reads all of it. Never that this device can't approve, and never a wait with no end. Each
    conversation counts its own cards from when they're drawn.
  - The taf's Card as KIFF drafted it (`KiffDrafts`), its title and lines; by tafs cloud's mark (`signs`), as the Card
    approved next, under its words and dimmed. A draft read before stays drawn.
  - What the taf may do for this job, by category, when the draft as shown carries KIFF's `category_lines` (a top-level `lines` is no longer read; `MayDo`,
    design/card-lines.md), in place of the Cards' lines, as the Apple frames draw it (frame 5): "What this taf may do",
    then two columns, Goes ahead and Asks you first, then Hands to you and Can't (one column, in the same order, in a panel
    under 520 wide). Each group is drawn only when it has a line, with its dot and title in its tone. Each line is in
    KIFF's words, and so are its group's title (`group_words`) and its category's name under Details (`category_words`), so a Card is
    read in one language, whatever the PC's; where KIFF sends none, `may_do.<group>` and `card.category.<id>` (an id KIFF adds later has none). Then
    `may_do.one_approval`, right above the buttons. The lines are read whole or not at all: if one line has a group KIFF
    doesn't name, no category or no words, none is kept and the Cards' lines are drawn. With the person's picks, once
    KIFF's preview for them is read, the lines are the preview's own, and a preview with none is drawn from its Cards
    (`MayDo.Drawn`); until it's read, they're the draft's as drafted, as its Cards' lines are, and Approve reads the
    preview again instead of signing. Approve signs the draft's version with Windows Hello, as before.
  - Where it stands (`ApprovalCard.State`): done only by its answer in the thread, never by planque's state alone;
    declined; didn't go through, with why, or planque's reason when it failed the grant.
  - Answered, one line ("Approved · Refunds' Card", "Declined · Stripe"), with the Card KIFF signed under it. One tafs cloud
    answered itself ("rules first", "asked again"), or with an answer this app doesn't know, says tafs cloud's note: neither
    approved nor declined, and no Approve. A newer
    request for the same connection folds the earlier one ("Approved · Setup asked for more below"). With two apps, a card that didn't go through
    folds too once a later card signed the same draft; while that later card's app is only connected, it stays, with Decline.
  - **Decline** is the card's own answer, `declined`, sent as any card's (`CoachChat.AnswerRequest`).
  - **Approve** (`CoachApproval.ApproveAsync`, as the iPad's `approve`) is given only once the person may use Coach (as
    the answers are), and only to a session that approves with this PC's passkey; any other reads the iPad's gate line in
    its place. Approve stays off until what's signed is drawn: the grant read, its digest matching (or the app
    connected), and the taf's Card read when the card names one. A grant with KIFF's profile words isn't approved here
    until it's connected, since those words aren't read on this PC.
    - **planque set up first:** as the iPad's `approveAsked`, nothing is sent until this session set planque up ("Start
      from Connected apps on this Windows PC first."). That isn't kept across launches here yet, so after one the person
      starts again.
    - **A request planque refused** (its grant failed) shows "Coach mode has to change this request…" in place of the
      buttons, as the iPad's `requestRefused`; the refused digests it keeps aren't on this PC yet.
    - **One approval at a time:** while one goes through, every approval card's buttons are off, as the iPad's
      `connecting`.
    - **tafs cloud's words for the Card signed now** (`signs.words` on a card whose Card isn't marked next, such as what
      the taf hands its result to) show above the Card and outside its box (`ApprovalCard.CardNowWords`), as the iPhone's
      `cardNowWords`: plain text, cut at 160 characters, never one of KIFF's lines and never in what's signed.
    - **A sign-in wider than the job**: where tafs cloud marks the card `wider: {words}` (planque couldn't
      narrow the sign-in, `usual_access`), its words show in amber after a warning mark, above the buttons, so they're read
      before anyone approves. Blank, or of another shape, is no line. tafs cloud marks it only on a conversation read that
      carries this PC's planque proof (`Planque-Device-Signature`, kiff/tafs `markSigns`, `markWider`), so Coach's
      conversation read sends it (`CoachChat.SignsRead`), as the iPad's and the Mac's: signed with the session's TPM key,
      which asks no one, since it only reads. Its chats list and `/v1/setup` go without it; with no proof (a key gone),
      the conversation reads unmarked.
  - **A request that's over** (`EndedAsk`, tafs cloud's `ended`): nobody answered it in time, it was turned down elsewhere, or a newer one
    took its place. tafs cloud's line stands in the card's place, not in red, and the card waits on nobody. Where its person may still
    want it, **Ask again** sends tafs cloud's words for it into the same chat as their own, and Coach asks anew. It connects nothing.
  - **A sign-in card** (`SignInCard`, the iPad's `SetupChatView.signIn`): "Needs you · sign in" (in red, "Didn't go
    through · sign in", after a failure, with why), "Sign in at Gmail" (the card's service, else planque's name for the
    app, else "the vendor"; a signed-out connection, planque's words), "The vendor's own page opens. No taf sees your
    sign-in.", tafs cloud's `wider` line where it sends one, the button in Coach's words else "Open Gmail", and under it
    where it goes, always the app's own words ("Opens Gmail", else "the vendor's page"). Then **Not now**, which answers the
    card. Done once answered, or once planque's grant is connected or holds the sign-in (`listed`): "Signed in at Gmail";
    Not now: "Not now: no sign-in at Gmail".
    - **Its button** (`SignInCard.Press`): where planque says that signing in gives nothing yet (`sign_in_tap`), it opens the
      vendor's page here on any PC, one that can't sign too, with no Windows Hello and nobody sent to the phone
      (docs/connect-apps.md). Otherwise a PC that approves with its own passkey signs in here, as Connect apps does
      (`ConnectFlow.ApproveAsync`): one Windows Hello, the vendor's page in the browser, then planque's confirm. planque gives
      that page only to the device that approved, and only that device may confirm. The card shows what is approved first:
      planque's words for the request, and KIFF's for its profile; the button waits until those are read.
    - **A PC that doesn't approve** asks its phone for planque's approve (`ApprovalCard.PhoneGrantAsk`), and the phone opens
      the sign-in. Only while nobody has approved the request: one approved and not signed in keeps the "another device" line.
    - **After it,** Coach is told "signed in", or "failed" with why, as the iPad does. The sign-in left, Windows Hello closed,
      a request that changed since, or anything that stopped it before the approve was sent: a note on the card, and Coach
      isn't told. If Coach isn't reached to hear it, the card keeps the answer and **Try again** tells it, never signing in again.
    - **While the app's own page is open,** the card says "If Stripe's sign-in page opened, finish it there and come back.", with
      "Open Stripe's sign-in again" and its own no, Not now or Decline (`VendorSignIn`). A closed page tells nobody, so that no ends
      the wait: nothing is confirmed or reported, and the no is the card's answer. Once the page has come back there's no no any
      more. The wait holds its own card alone (`ApprovalsUnderWay`): the others are answered and approved meanwhile.
    - **An approve that connects by itself,** when planque already holds the sign-in, is signed in, with no vendor page.
    - **A request planque ended** (failed or disconnected) has no button, since no approval moves it: the card says why, with
      **Not now** (`SignInPress.Over`).
    - **Windows Hello's dialog** doesn't show tafs cloud's `reason`, which the iPad's Face ID prompt shows; it names the
      app and the passkey, as for Start.
    - **Closed,** nothing is approved and the card says so: "Cancelled, so nothing was approved. The request is kept:
      approve again when you're ready.", as Refuse and Your step do. Start Coach's closed prompt says "Cancelled. Nothing
      changed." once that word is on the pin; until then it says nothing.
    - **tafs cloud decides first.** This PC sends what the card showed (the grant, the digest and the Card's version
      shown, its conversation) with planque's read proof (`POST …/components/{card}/approval`). If tafs cloud answers
      Coach itself (`answered`) or the card is out of date (`read_again`), the card shows its note and the thread is read
      again.
    - **Asked to sign the Card** (`cards`): the card's mark must say it signs the Card, or it's out of date. The message
      must be `tafs.cards.v1|{tenant}|{draft}|{version shown}`, rebuilt from what this PC holds, or nothing is signed
      ("…isn't this card's").
    - **One Windows Hello signs it:** this PC's passkey asserts KIFF's confirm of that version itself
      (`POST /v1/me/agent-drafts/{draft}/confirm`, `KIFF-Passkey-Assertion`), as Start signs Setup's draft. Closing
      Windows Hello sends nothing and says nothing; a refusal or a TPM error says why.
    - **What came of it is reported**, never an answer: `confirmed`, or `failed` with KIFF's words, to
      `…/approval/{ask}`. It's signed by the TPM device key (`KIFF-Device-Signature`, `kiff.request.v1` over that
      request), with a fresh read proof. tafs cloud's note then shows, and the thread is read again.
    - **Approved on another device:** an app's tools with the Card (`tools_and_cards`) and a key with its Card
      (`key_and_cards`), as on Linux, and connecting an app when KIFF's window can't open here. Asked for any of them, the
      card says "This device can't approve. Approve on another device signed in to your account."
      (`approval.device_can_not_approve_approve`), and nothing is signed, confirmed or reported. It never says the app
      needs an update, since no update changes it.
    - **A sign-in that gives nothing yet** (`ApprovalCard.SignsInHere`): a card for a connection alone, on a grant planque marks
      `sign_in_tap`, has "Sign in to Gmail" in Approve's place and in the phone's, on any PC (docs/connect-apps.md).
    - **The phone asked for a connection's approve** (3.1, `ApprovalCard.PhoneGrantAsk`, as the Mac's): where this PC
      doesn't approve a connection's card, a session that may ask its phone (`Asks.MayAsk`, with its TPM key) gets the
      same Approve as a PC that signs, with Decline beside it at one height. One place draws it for every card, a held call's and Coach's
      tools' too (`PhonePanel`, from `AskShown`), and with no phone yet that button adds one. It sends KIFF planque's approve of the card's grant as an ask
      (`POST /v1/me/asks`), signed by the TPM device key with nothing asked of the person, since the ask grants nothing.
      The body is the digest this PC shows, and for a grant with a profile the profile's own hash (`ProfileWords.Digest`),
      in JCS bytes (`Asks.GrantApproveBody`); AskFlow holds it to the session's own account. Only a card still waiting on the
      person, not replaced, not a re-ask of Setup's reads, with no taf's Card or marked as the connection's approval alone
      (`CardSigns.ConnectionAlone`), whose grant planque lists with the digest this PC rebuilt and which still waits on its
      approve (`AppConnections.WaitsOnApprove`: pending, and signed in already only with its tools chosen),
      with no browser or KIFF's hosted one: the owner's own Chrome is paired on this PC, and a browser it can't read is never
      asked (`GrantBrowser`, from `request.browser`'s `driver` alone). While it waits, one panel stands in the buttons' place, as
      high as they were: who it went to, the time left, and Cancel. Once it's over it says how it ended (`HeldAskScreen.Shown`): approved; approved and not done, or not known to be ([pairing.md](pairing.md)), with Ask again; or a
      decline, no answer or a change while it waited, with Ask again, and Decline under the panel (`AskShown.Declinable`). An end that
      couldn't be read is never said as no answer: Check again reads that same ask, and there's no Decline, since the yes may have gone
      through. Approved, the thread is
      read again (`CoachPanel.GrantAsk.cs`), planque's grants with it. While they're still behind it (`ApprovalCard.GrantsBehind`: tafs
      cloud says the app is connected and the grant held here waits, or a read of them failed), they're read again each time the
      thread is, so the taf's own Card gets its button with nothing to reopen.
    - **One yes for a whole job** (`ApprovalCard.WholeJob`: KIFF's draft names its connections) goes to the phone from every
      PC, one that signs too, since only the phone's key gives it. Asked only while the draft isn't signed and names this
      card's app by its request's own digest, worked out here (`PlanqueGrant.RequestDigest`: the listed one covers the words
      in the reader's language too, and the draft is one for every language), and KIFF's lines drawn on the card name every app it connects
      (`AgentDraft.NamesItsApps`, `ApprovalCard.PhoneCardAsk`). tafs cloud's `phone_only` answer asks it too.
    - **Setup's reads asked again** (planque's `setup_reads_ask` on a connected grant: the tools, in KIFF's names, and
      the digest; `ApprovalCard.Reask`), on the card naming no taf's Card, as on the phones (a card approving a taf's Card
      on the same grant isn't the re-ask): its approve takes the approval key itself, which this PC doesn't hold, and a tap
      in KIFF's window never counts for it. So the card has no Approve on any PC (`ApprovalCard.ApprovedHere`, which holds for
      any `setup_reads_ask` planque sends, even one in a shape this PC can't read: `PlanqueGrant.Reasked`), and the send
      path refuses it too (`CoachApproval.ApproveAsync`): the re-ask's own card asks nothing of tafs cloud, no card on that
      grant connects through KIFF's window, and no connect that takes the approval key (`key: "critical"`, as a re-ask's
      approve is sent) is tapped or sent. The Card step keeps its key, `critical` included: this PC signs it with its passkey.
      The button's place says "This device can't approve. Approve on another device signed in to your account."
      (`approval.device_can_not_approve_approve`). While it waits, the card reads KIFF's unsigned preview of Setup's read
      Card for exactly that re-ask (`GET /v1/me/setup-reads/preview?grant=…&tool=…`, `KiffDrafts.SetupReadsPreviewPath`)
      and draws its kinds (`approval.setup-reads`) only while the digest it was read for is still the re-ask's. No row
      offers "It only reads", and every unknown row just asks each time (`may_do.kind.unknown_why_write`,
      `ToolKinds.LinesOnPhone`). The line that sends the person to their phone or iPad (`may_do.kind.unknown_why_phone`)
      comes back only once an Android build and an iPhone/iPad build that approve a re-ask are both in customers' hands.
      A preview KIFF wouldn't give draws no kinds: the card says why in their place, as a draft read does
      (`coach.card_draft_not_read` with KIFF's reason or the app's plain words, and Try again,
      `approval.setup-reads-not-read`, `SetupReadsPreviews`). It isn't read again until Try again, and a reason kept for an
      earlier re-ask is never said.
    - **A sign-out meanwhile** sends nothing more and shows nothing.
    - **A taf with no app** (an approval naming KIFF's draft and no grant): Approve is offered only under tafs cloud's
      checked words (`signs.card` true, a title and `draft_version`: `CoachCard.NoAppWords`). Approve is on only once this
      PC's own read of KIFF's draft agrees (`CoachCard.NoAppApprovable`): the same draft, unsigned, at that version,
      connecting no app, its Cards for its own agent alone, with what it holds said (`CoachCard.NoAppRefusal`). A preview for "It only
      reads" that couldn't be approved so drops the pick, and says why (`CoachCard.NoAppPreview`). A draft that holds a Card is drawn by KIFF's
      lines for it (`category_lines`), and approved only with them whole: with none, or one this PC can't place, there's no
      Approve, and the card says that KIFF's words are missing. tafs cloud's text is drawn only when the draft holds no
      Card, and then it's needed. The conversation read says `?can=no_app_cards`: an app that doesn't say it gets such a
      card with nothing to sign. Until the draft is read the card says so, or that it's out of date. The ask carries no
      grant key and the words' version as the one shown, and only the Card is signed (`cards`): any other step is refused
      before Windows Hello. Without the words it's approved on another device (the gate line); marked by tafs cloud as
      nothing this PC can sign (`signs.card` false), it says so in tafs cloud's words.
  - Not yet: opening a folded card again, and the key sheet.
- **A confirm** (as `SetupComponentView.confirm`): Coach's question and its options as capsules; a tap answers the card with
  the option's value, as a questions card's answers go, and the options fade while it's sent. Answered, one line: "Live or
  test? · Test mode".
  - **Agree** is offered only under the rules notice it names (`agrees`: the newest with that id in its chat, at or before
    it), drawn here, and on tafs cloud's `agreeable`. Over a notice served with KIFF's rows, drawn means its rows are
    (`AgreeableRows`); over one served as before, that it's a rules notice (`RulesDrawn`): whether its
    text says each rule is tafs cloud's to check.
  - **Approve** on an approval that signs a Card waits for the rules it came with, since that one tap agrees to both: the
    newest rules notice in its chat, at or before it, drawn whole here (`CoachCard.ApprovedNoticeShown`, the same
    `RulesDrawn` as Agree's). Until then the card says the rules didn't come through, with Try again, and Decline stays. An
    approval of a connection alone, or with no rules notice before it, is tafs cloud's to answer.
  - **An Agree over KIFF's rows** sends the digest of the rows drawn when the confirm was drawn (`CoachCard.DrawnDigest`,
    `rows_digest`), never rows read in after, with a planque read proof signed for it then by this session's TPM key
    (`Planque-Device-Signature`, `CoachPanel.AgreeSigned`): tafs cloud builds the rows again from it. The card is marked as
    answering before the proof is signed, so a second click sends nothing. A 409 (`rows_changed`, `rows_none`) reads the
    thread again. No other answer carries a digest or the proof.
- **A result** (as `SetupComponentView.result`), on the panel with a green edge, its eyebrow in the green:
  - **a new taf's hand-over:** "SET UP · RAE", Coach's words, its tools in words (`toolWords`), then by tafs cloud's
    outcome: set up, Open (or Coach's own words, else "See it on Rae"), which closes Coach and opens the taf's page; with
    `plan_needed`, its words in the amber and Choose a plan, which opens Plan & usage; not set up, why in the red and "Coach
    knows, and hands it over again."; else "Setting up Rae…". The taf is found by its KIFF agent in Home's list.
  - **an improvement** (it names the taf it improves): "NEW VERSION · RAE", Coach's words and what changed, then "Version 3
    is made.", why it wasn't, or Preparing the new version… on a button that's off.
- **A dial card and a door card** (`CoachPanel.Knob.cs`, `CoachPanel.Door.cs`) are drawn in the thread like the kinds above:
  each kind the thread draws is in the panel's `Kinds`, and a kind left out of it is never drawn.
  A dial card has its yes and its no: **Decline** (`ChangeDecline`, `POST /v1/tafs/{id}/versions/{n}/decline`) ends the version on every
  device, with nothing signed, and is kept only where tafs cloud names that version among those it ended. Kept or not, the
  dial is read again. A card says how it ended: "It's on.", tafs cloud's word for the no, or that a newer card replaced it. The
  dial alone can't tell the last two apart, so the list of versions is read once for it.
- **An app-event card** (`CoachPanel.AppEvent.cs`, as Android's `AppEventCard`): once a version is live, Coach shows
  `{type: "app_event", taf_id, version, trigger}` for each app event it still waits on. The card is drawn from the live
  dial's stop named by `trigger` (`AppEventCard.Stop`), only while the dial's live version is the card's: the stop's label
  as the eyebrow in amber, the taf's name, the stop's words. **Approve event** opens the same filters sheet as Setup
  (`EventApprovalDialog`) and is the dial's own approval, for whoever manages the taf on a PC that signs; once it went
  through, the card is answered `approved`. **Not now** answers it `declined`. Approved already, it says Listening, as
  Setup does. With no version, another live version or no such stop, it says a newer dial replaced it and approves
  nothing. It never approves without naming whose event it is: until Home is read, a ring; a taf not on this PC's list
  approves nothing, as a replaced one. Approve reads the dial again before the sheet opens, so the sheet shows the stop as
  tafs cloud has it now and approves the live version; moved on since, the card draws that and no sheet opens. Answered,
  one line: Approved or Declined.
- **The plan** (as `SetupPlan`), pinned above the thread, never in it: "PLAN · 1 OF 4" and the step it's at with its mark
  (`StepMark`: a tick on the green, a cross on the red, a ring in the amber at work, a faint ring to do). A tap opens every
  step, the active one in bold, a skipped one struck through, those to come dimmed; another folds it. Narrator reads a
  mark's status as tafs cloud words it ("done"), as the iPad's does.
- **Who may answer** (`CoachAccess`, as `AppModel.mayUseCoach`): KIFF's access to Setup's agent (`GET /v1/me/access`),
  else the account's `members.manage` capability (`GET /v1/me`); nothing read is no. Without it, Send stays off.
- **Sending** (`AnswerAsync`, as `AppModel.answer`): `POST /v1/tafs/{id}/components/{card}/answer` with
  `{"answer": {…}, "session": …}`, only to the exact hosts, allowing 70 seconds, for the card waiting under that id
  (`cardRef`), every card under it busy meanwhile. Sent only when tafs cloud answers its session, run and status.
  Signing out drops the thread, what was answered and an answer in flight. Sent, the thread is read again; a 409
  (the card doesn't wait any more) reads it again too; refused for want of the AI-data consent (`ai_consent_required`), the
  card stays as chosen and the consent's screen says why (Account's `ConsentDialog`). Any other refusal says why under the
  card in tafs cloud's words (`CoachChat.NotTaken`), a 409's too: a taf's Start with no plan, on a taf that changed, or on a
  PC that only views. With no words, and when it wasn't reached: "Your answer didn't reach Setup. Tap it again."
- `--home` with `--page coach` reads tafs cloud's contracts beside the Home file: `setup-coach.json`, `coach-chats.json`
  and `coach-conversation.json`. CI saves Coach's thread that way (`coach-home`), and `CoachContractTests` read them.
- **A card this app can't draw** (`OtherDeviceCard`, `CoachPanel.OtherDevice`), as Android's `UnknownCard` (tafs#3607) and the
  Mac's: a card of a kind outside `CoachCard.Kinds` (`CoachCard.Known` is false; `ask_owner` and `phone_line`, say) is read
  and kept, never left out, since it may wait on the person. While unanswered (no answer recorded on it, none sent since it
  showed), the thread draws it as an amber frame: "This needs a newer tafs. Open it on another device, or update the app."
  (`coach.card_other_device`), and, when it carries `expires`, "answer by" its time in the account's zone
  (`needs_you.answer_by`, as Needs you words a held call). A time that doesn't read is none, and the card still reads. Once
  answered, it's left out, and an answer sent as a message keeps its bubble. A card whose `type` is empty, or with no id,
  doesn't read. It never drives the needs-you bar or Taking shape: only the kinds that ask do.

- **What somebody unfolded stays open** (`OpenFolds`, `ChatViews.Fold`): a chat is drawn whole again with each read of it, so every
  fold in it (Details on a card, a connection's terms, Coach's own tools, "Worked for 6 s") is made by the one way that remembers.
  Another conversation, or signing out, closes them. A taf's page keeps its own.
- **Its reader's place** (`ChatEnd`): opened, the chat goes to its end and follows it as it grows. Once somebody moves up to read, each
  read leaves them there; back at the end, after a message of theirs, or in another chat, it follows again.

## Taking shape (`CoachShape`, `CoachPanel.Shape.cs`)

As the iPad's `SetupShapePanel`: beside the conversation, once the panel is 780 across or more
(`CoachScreen.Shaping`, its edge's strip aside), a column 420 wide on Coach's deeper blue (`TafsCoachPanel`, the iPad's
`Theme.coachPanel`) says what the conversation has made so far. It needs Coach's thread and planque (the session's
grants); narrower, or without them, the conversation is alone. It's read only from what this PC already holds (the
thread, planque's grants and KIFF's drafts) and asks no server for more; the cards to answer stay in the conversation.

- **Its heading:** "Taking shape", then the taf's name from a result card, else the plan's title; with nothing yet, "As the
  conversation goes, the plan, the apps being connected and the taf's Card show here."
- **The plan:** "Plan · 2 of 4" and each step with its mark. With a plan from Coach, its steps; its step at work reads
  "Needs you" under it while a card waits on the person. With none, what Coach asked (approve, sign in, questions,
  confirm), each where it stands: done, waiting, failed, or struck through when declined or written past. The plan pinned
  above the thread isn't shown as well while the column is.
- **Tools:** each vendor a card names, then each the shown Card's draft connects (`connections`, in its order: a whole job's card names its first app alone), once each, from planque's grant: Connected (green, its tools in mono), Signed in or Waiting for
  you (amber), Not connected (red, with planque's reason); then "No taf sees your sign-ins."
- **The Card:** the latest draft an approval names that KIFF has shown, with tools: its title and lines in mono, a dashed
  edge and "A draft until you approve it in the conversation." until confirmed, then KIFF's green. A draft its person
  declined waits for nobody, so it isn't shown: the latest one they signed in this conversation is, if any.
- It's drawn again with the thread, when the panel crosses 780, and in the panel's theme when that changes.
- `--page coach-wide` opens Coach full screen; CI saves it (`coach-wide`) from the contracts with planque's grants and a
  KIFF draft beside them (`ci/coach-shape.py`, `tests/fixtures/coach-shape`). `coach-no-app` is the same with the approval
  naming no grant, as a no-app taf's Cards alone: it reads "approve on another device", with no request being read.
  `coach-no-app-approve` adds tafs cloud's words and KIFF's draft of two Cards (`tests/fixtures/no-app`): its title,
  KIFF's lines and Approve.
- **What the taf is for** (`AgentDraft.Heading`): where KIFF's draft says its job, the version that's signed holds those words. KIFF's own
  title, with the job quoted, stands over the lines in place of the name, never in capitals, here and on a version's sheets. A job
  that can't be shown is a Card with words missing, so there's no Approve; "Allow this from now on" signs no draft with one.
- **Coach's own tools on a new job's card** (`CoachWithJob`): a PC that approves by itself asks KIFF for them with the draft
  (`?coach=1`). Where KIFF offers them, a job with no app has one line more under its own, and each tool with its limit folded
  under it, every word KIFF's. The one yes names the digest of that list inside the body that's signed (`coach`). Nothing
  drawn, nothing named: a list that doesn't read whole, or a job with no Card, gives the job alone. A list that changed
  meanwhile is refused whole, and the card is read again. `python ci/coach-shape.py <folder> --coach-tools` makes the sample.

## Conversations and writing to Coach (`CoachChats`, `CoachSend`)

- **Which conversation shows,** as the iPad's `setupChat` and `setupFresh` (`CoachConversation`): at first the newest, by
  when it was updated (`…/chats`, then `…/conversation/{session}`); one reopened from the list, read alone by its session;
  or a new one, which has nothing to read until its first message.
- **Once Coach is there,** its conversation shows in place of the intro when it has messages, once Start started it here,
  or once a conversation is chosen. With nothing in it, what Coach is for: "Ask anything about your tafs" and "Set up a new
  taf, connect an app, or change how one works."
- **New conversation (✎),** as the iPad's `newConversation`: an empty one, its cards' state left behind. One that's already
  empty stays, with what's typed. Focus goes to the box.
- **Each conversation has its own box** (`ChatBoxes`), as on every device: its words, its files, the message waiting for
  Coach and the ones not sent, kept while the app runs and gone at sign-out.
  - **A send holds the box it left.** tafs cloud's answer alone says whether the message was taken; the conversation on
    screen by then decides only what's drawn. Words not taken go back in the box they came from, before what's been written
    there since. A message that was taken never comes back.
  - **Coach started by that send:** opened another conversation meanwhile, nothing goes, and the words are back in their box.
  - **Named by tafs cloud,** a conversation keeps its box. Two that turn out to be the same chat become one box, with both
    texts and both trays. Over five files, a message takes the first five and the rest wait for the next.
  - **A new conversation left before its answer** keeps its own box: the next new one is empty.
  - **Left while a message waits for Coach,** that message goes back in the words. It's never sent from another conversation.
  - **Set aside,** what was written for a chat goes on in the new conversation. Deleted, it goes with the chat.
- **Previous conversations (⋯),** as the iPad's `SetupChatsList`, in the panel with "‹ Back":
  - each conversation by what was asked first (two lines at most) and when it was last updated ("16 Oct 2026, 14:01", in
    this PC's zone and the app's language), the one shown marked; a click reopens it;
  - **Archive** beside each asks first ("Archive this conversation?", with the iPad's line), then
    `POST …/chats/{session}/archive`. The one shown, archived, gives way to a new conversation. Not taken: "Not archived."
    and why, at the top;
  - **Archived** at the end lists `…/chats/archived`, each reopened with a click or put back with **Put back**
    (`…/unarchive`); not taken: "Not put back." and why;
  - **Delete** (the bin beside each, in both lists) erases a conversation for good, only in tafs cloud's words: each list
    read's `delete` (`item`, `confirm_title`, `confirm_body`, `confirm_button`, `failed`), kept from the last read that sent
    them. Any word missing, or an older cloud that sends none: no Delete, and no stand-ins (`ChatDeleteWords`, as the
    iPhone's). It asks first, by name: tafs cloud's question, the conversation's title, what goes and what stays, its button or
    Cancel. Then `DELETE …/chats/{session}` (`CoachChats.DeleteAsync`), and tafs cloud decides:
    - taken, or 404 (not this person's, or already gone): it leaves the list, quietly; the one shown gives way to a new
      conversation. Gone, what this PC kept goes with it, as the iPhone's and as sign-out does: the files opened from a chat
      (`%TEMP%\tafs\attachments`) and the last chat export (`%TEMP%\tafs\export`), as far as they can be (a file held open
      stays until sign-out);
    - 409 (its run works or waits on a card): it stays, with the refusal's own words;
    - anything else, the network included: it stays, with tafs cloud's `failed` line, at the top;
- **The box,** as the iPad's composer, for someone who may use Coach: "Ask anything about your tafs" ("Write the next
  message" while Coach works); Enter sends; Shift+Enter is a new line. One rounded box: the words, then the paperclip and one
  round button (`ComposerSend`), an arrow in Coach's colour, faded with nothing to send. While Coach works and the box is
  empty, it's Stop. The iPad's microphone isn't here yet.
  - Checked first, as a taf's chat: nothing to send says nothing; past the longest message tafs cloud takes
    (docs/taf.md), "That's longer than 2000 characters."
  - Shown at once on the right, then `POST /v1/tafs/{coach}/messages` with `text`, and `session` for the conversation
    shown or `new_chat: true` for a new one, always with `new_chat_after_handover: true` (the iPad's `setupTarget`).
  - **Sent:** the conversation tafs cloud names (`session`) is the one shown from then on, a new one after a hand-over
    included. While the panel is open the thread is read again, fast while Coach works or a sent message waits and about every
    five minutes with nothing awaited, as a taf's chat is (`ChatFollow`, docs/taf.md). So a turn that Coach began by itself, or
    a line written on the phone, shows there. It's read by its own name (`CoachConversation.Standing`), never as "the newest".
  - **Not taken:** it stays after the thread as not sent, as a taf's chat does (`docs/taf.md`): "Not sent · why", Edit and
    Retry, with Copy and Delete in its menu. Refused because the account is halted, it offers Resume, which closes Coach mode
    and opens Halt all. It stays with its own conversation, there again on coming back to it.
- **A run that ended without an answer** (the conversation's `failed`, `RunFailed`): tafs cloud's words, in red, as the
  thread's last line, as in a taf's chat (docs/taf.md). **Try again** under it only when tafs cloud says it's safe
  (`FailedRetry`).
- **Words handed to Coach** (`CoachPanel.Write`): Coach opens with them in its box to edit and send, and nothing is sent.
  In a new conversation for a job's Try it with Coach (the iPad's `handRecipeToCoach`), in the one shown for a brief's
  next move (its `startNextMove`).
- **Signed out,** it's the newest conversation again, with nothing sent or chosen here.

## With no internet (`Internet`, `ChatBoxes.GoAsync`, `MainWindow.Waiting.cs`)

- **Whether there's any:** Windows' word, or, when it says there's none, any answer of tafs cloud's to a try with no session,
  since some offices' networks look cut off to Windows and work. Asked again every ten seconds until it's back. Nor is Windows believed when it says there is, once a call didn't reach tafs cloud: tafs cloud and KIFF are asked, and there's no internet when neither answers (`Reach`). A message cut off so waits, and isn't called failed.
- **One quiet line over the box,** in Coach's chat and a taf's: "No internet. You can keep writing.", and once something waits,
  "Your messages go by themselves when it's back."
- **What's sent then waits in its own chat** (`WaitingMessage`), with its photos, dashed, "Waiting to send", and Don't send, which
  puts it back in the box. One that was on its way as the internet went waits under the id it had, as it was, since it may have landed:
  joined from several, it's the one that waits from then on, whole, in their place.
- **It's back:** the files go up, then what waits goes, in every chat, on screen or not. What fits in one message goes as one. The
  rest goes one after the other, each once the chat has answered the one before, so two answers are never asked for at once;
  what's written meanwhile waits behind it. A new conversation shows the chat its message made.
- **Refused,** it's kept as not sent, with why, and so is what was written after it: "tomorrow at 9" doesn't go without "Call the
  plumber". With no internet again it waits on.
- **It lives as long as the app does:** closed, or signed out, tafs keeps none of it.
- **An approval never waits and never goes by itself.** Approve is off everywhere it stands (`ApprovalGate`), and says why.
- `--no-internet [seconds]` shows the app so ([docs/app.md](app.md)).

## Reporting an answer (`AnswerReport`, `ReportAnswerDialog`)

Ported from the iPad's `ReportAnswerSheet` and `reportable`, `AppModel.canReport`/`reportAnswer`/`ReportOutcome` and
`TafsCloud.ReportReason`/`reportAnswer` (Google Play's rule for content an AI generates).
- **Which answers:** Coach's, with words, not a run's start, with tafs cloud's id, for a KIFF account. Right-click (or
  the menu key) on one gives **Report this answer**, with its flag. Copy stays on Ctrl+C.
- **The dialog:** "What's wrong with it?" with Offensive, Harmful, Wrong and Other; the note ("Add a note (optional)"),
  with the red line past 1,000 characters (as a person counts them); the footer, that a person at KIFF reads it.
  Send is off with no reason, while sending, or past the limit.
- **The request:** `POST /v1/tafs/{coach}/messages/{id}/report` with `reason`, the note trimmed (left out when blank)
  and the answer's `session`.
- **What it comes to:** `{"report": {"id", "at", "new"}}`: new says "Thanks. Someone at KIFF will read your report.",
  else that it was reported already, each with Done. Not sent, it stays open with "Not sent:" and tafs cloud's `words`,
  or that the answer isn't on tafs cloud any more (404), or "It didn't reach KIFF. Try again.", never tafs cloud's codes.
  One answered after the person signed out says "You signed out."
- **Not yet:** a taf's and a trial's answers.

**Coach's tools still to give** (P8), as the iPad's `CoachToolsRow` and `CoachToolsSheet`, for a Coach that already exists:
- **Read** with each conversation read, from `GET /v1/setup`'s `tools` (`CoachTools.Read`): `given`, `to_give` or `taken`,
  the pair tafs cloud built (the batch for KIFF's gateway and Coach's Cards' draft, with KIFF's words for them), and the
  step's words. This PC builds none of the requests.
- **The row,** over the box, only while they're to give and only for a session that signs with this PC's passkey: tafs
  cloud's `row` words, else "Give Coach its tools".
- **The step,** opened from the row: its title and intro, each group, then under Details each tool with what it does and
  why, and Coach's Cards in KIFF's words. Give, or Not now.
- **Give** (`CoachToolsGive.GiveAsync`) reads tafs cloud again, then:
  - `given`: done; `taken`: which name holds it ("another tool in KIFF is named list_tafs"), nothing sent;
  - with the pair: one Windows Hello of this PC's passkey over both (`kiff.requests.v1`), the batch to KIFF's gateway,
    and Coach's Cards' draft only once the batch answered;
  - with Coach's Cards alone: one Windows Hello over the draft;
  - anything else is said, and nothing goes.
  Only what the step showed is signed (`CoachTools.SignsAsShown`): the read at the tap must ask for the same requests,
  byte for byte, with the same words for Coach's Cards. Otherwise nothing is signed, the step is drawn again from that
  read with "Setup changed this request: see below" above it, and Give asks again.
  Before Windows Hello too, once tafs cloud marks which tools the draft carries (`in_draft`), those must be exactly what
  the draft and the batch sign (`CoachTools.DraftSigns`, `BatchSigns`, the Card step's `CardStepCheck`); a mismatch signs
  nothing, with "What you're asked to approve changed since it was shown. Nothing was approved."
- **No typing until they're given** (as the iPhone's `composerLocked`, `CoachTools.LocksBox`): while the tools themselves
  are still to give (a batch to connect, alone or in the pair), the box is one locked line in tafs cloud's `row` words,
  else "Coach's tools", which opens the step; the row over it isn't drawn twice. When only Cards for newer tools are
  missing, typing stays open.
  Windows Hello closed says nothing. A refusal stays in the step, in KIFF's words. tafs cloud's read after says whether
  they're given, and the row goes once they are.

**Start's last steps,** as the iPad's `startSetup`:
- **KIFF's alerts** (`KiffAlerts`, the iPad's `keepKIFFAlerts`), behind Start's Windows Hello and before planque, for
  someone who may answer held calls: tafs cloud is asked whether it already holds KIFF's alert target
  (`GET /v1/alerts`). If it doesn't, KIFF points the account's held-call alerts at tafs cloud (`POST
  /v1/me/alert-targets` with tafs cloud's `/v1/kiff/alerts`, a setup call this session's TPM key signs), and the target
  it answers with goes straight to tafs cloud (`POST /v1/alerts`). Kept already, or tafs cloud not saying: nothing is
  made. A target tafs cloud didn't take waits in memory for the next Start, and is never registered twice or written
  anywhere. Best effort: none of it stops Start.
- **Coach's tools after Start:** when tafs cloud says they're still to give, the tools step opens at once, behind its own
  Windows Hello (the iPad's `coachToolsAsked`). Nothing is given inside Start's.

**The jobs in an empty conversation,** as the iPad's `SetupChatView.starts`: under "Ask Coach anything", tafs cloud's
recipes (the gallery's, `GET /v1/recipes/gallery`) by category, each category's title in capitals over its jobs, each by
what leads it (the problem it ends, else its title) over its line. A click puts the job's words in the box, to edit and
send; it never sends. Not while improving a taf, which has its own lines. Read with the gallery; gone at sign-out.

**A chat link opens only as a clean https page** (`PageLinks`, `MarkdownView`), as the iPad's `PageLinks`, `ChatLinks` and
`PageLinkGuard` (kiff/tafs docs/chat.md, "Links in an answer"), in Coach's chat and a taf's:
- **Any link that isn't clean `https`** (http, mailto, an address with a space, a control or a format character, as written
  or percent-decoded, an escape that doesn't decode, a user or password in it, or a host that hides a default-ignorable code
  point), in any answer: "This link won't open" and "tafs opens only secure web pages from a chat. This link goes to:
  {address}" (`chat.link_blocked_body`), with Cancel alone. A percent-encoded plain space in a path or query is clean.
- **A link to tafs itself** (the `tafs` scheme, or a host that is kiff.dev, tafs cloud's, its stream's or planque's, or under
  one, compared as a browser resolves it, as written and as parsed: escapes decoded, fullwidth letters folded, ignorable
  code points dropped, other full stops read as dots): the same title, with "A link in a chat never opens tafs itself. This link goes to: {address}"
  (`chat.link_blocked_self_body`).
- **A clean https link in a taf's answer** always asks, "Open this link?" then Open or Cancel: from a page the taf read, "It
  came from a page this taf read" (`chat.link_confirm_body_taf`); else "This link opens in your browser"
  (`chat.link_confirm_body_plain`), the answer still being written included.
- **In Coach's answer,** a clean link from a page Coach read (tafs cloud's `page_turn: true`) asks with "It came from a page
  Coach read" (`chat.link_confirm_body`); one in an answer still being written, which can't be told from a page turn's yet,
  asks with `chat.link_confirm_body_live`; any other opens in the browser at once, its address shown on hover.

The question and the refusal put the site the link really goes to on its own line first (the registrable domain, a label
before a shared host such as github.io kept; a label mixing scripts in punycode), then the address: the link's real one,
never its words, whole and isolated left to right (U+2066 … U+2069), so a right-to-left sentence can't reorder it. Its host
is written as tafs's shared table says (`vectors/link-hosts.json`, `PageLinks.Shown`): every label in one script shows its
letters with the punycode in brackets after the address, a label mixing scripts or in a script not listed shows punycode
alone, and ASCII as it is. The host is the one the parser found, after any user part, so `https://x@pаypal.com/` shows
`https://x@xn--pypal-4ve.com/`. Closed,
nothing opens; the final open checks the address again.

A written link whose words aren't its own host or address (`Markdown.LinkNote`) shows where it goes after them, dimmed and not
a link: the registrable domain, written as the iPad's `ChatLinks.linked` writes its note, with a label mixing scripts in
punycode (`PageLinks.Host`), so `[log in](https://paypal.com.evil.example)` reads "log in (evil.example)". A mail link shows
its address whole. Windows is stricter about when: it notes any words that aren't the host or the address, where the iPad
notes only words that name another site, and shows words naming the same site as the readable address.

A bare `https://…` address in an answer is a link too (`Markdown.BareAt`, the iPad's `ChatLinks.bare`): up to a space, an
angle bracket, a quote, a backtick or a bracket, without the sentence's own punctuation after it, and not inside inline code.
It's shown readable (`PageLinks.Readable`, the iPad's `ChatLinks.shown`): the host first, without "www.", the path
percent-decoded without its last slash, a query as "?…", no direction mark, and at most 64 characters as a reader counts
them (an accented letter written with a combining mark is one); a character with a hidden code point in it, such as a
joined emoji's joiner, is left out whole, as the iPad's filter does.
Those are display words only: what the question names and what opens is the address as written, through the same steps as
any link.

**Not yet:**
- **See version 3,** which opens the taf's Versions on the iPad: Versions aren't ported, so the made line shows instead,
  as the iPad does when it can't find the taf.
- **A drive's end** (what Coach did in the app, `DriveRecap`), placed in the thread on the iPad: with drives.
- **Writing to Coach, the rest:** Coach's words as it writes them (its steps are followed live; its words come with the thread, `ChatFollow`),
  steering, dictation, and `starts` and its recipes. A message refused for want of the AI-data
  consent goes back in the box, with no Not sent row, and the consent's screen says why, as the iPad's.
- **The backdrop as a button** for Narrator: it has its name, but a tap is the only way to use it. Back and Escape close Coach from the keyboard.
