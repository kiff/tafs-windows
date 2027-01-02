# A taf's page

A taf's page is the iPad's `TafDetailView`, as in the reference set's `taf.png`, `taf-card.png` and `taf-setup.png`. It opens on the
Activity. The core is `Tafs.Core.Taf` (`TafScreen`, `TafActivity` and `TafSetup`), and the window shows it as `TafPage`.

- **The head:** the avatar (34, corners of 10, the name's first letter in white on the taf's colour), the name in 20
  bold, and its state's chip ("Working"), green on the same green at 15%.
- **The tabs:** Chat, Activity, Card and Setup, in the iPad's order, on the system grey track (`taf.section.*`, named
  "View"). Activity, the Card and Setup are built and open on every taf, as the iPad's: a real taf's Cards as Home
  read them from KIFF (`TafCards.Shown`: with none listed, one merged from its rules, as `Taf.shownCards`), its Setup
  read from tafs cloud; each sample taf with its own Card (its template's rules, as the iPad's `TafTemplates`) and job.
  A real taf whose Card KIFF revoked (`card.active` false) opens revoked, as the iPad's `card.revoked`: every Card
  says Revoked and fades, and the chip says Stopped. Chat opens on a sample taf and on one tafs cloud runs, as the
  iPad's `canChat`, and a taf's page opens on it, as the iPad's, unless it's opened on another tab.
  The Card bar is above the Chat and the Activity, and its chevron opens the Card tab.
- **Refreshing** (`TafPage.Refresh`, the iPad's `.refreshable` on a taf's Activity): F5 or Ctrl+R reads the tab shown
  again, ahead of Home's own keys: Activity's newest page with the taf's work and runs (`loadActivityPage`,
  `loadRunPage`), the chat's thread, or Setup. The Card tab draws what Home and the dial already hold. A held key
  repeats; a refresh while the last one still reads is ignored, so it stays one read of the tab per press.
- **The Chat** (`TafChat`, the iPad's `TafChatView`): the taf's thread, read from tafs cloud each time it shows
  (`GET /v1/tafs/{id}/conversation`, Coach's thread's shape, so `CoachThread.Read` reads it), in a column 720 wide.
  Each message once, by time. **When each was sent** (`ChatTime`, kiff/tafs docs/chat.md): a header where a day starts, in the account's zone (Today, Yesterday, then the date with its weekday in the language's own order, with the year only when it isn't this one), and a small time under each message, in this PC's 12- or 24-hour setting (Windows' clock setting) and the app's language; a run's start keeps its own line. It replaces the time between parts an hour apart. The person's words on
  the right in the brand bubble, with "Answered the card above" under an answer; the taf's full width at 16, with
  "Worked for 12 s ›" above them, which opens its steps in the taf's words (`TafChat.ActivityWords`, the iPad's
  `tafActivityWords`: "Reading its notes…", "Asking KIFF to run stripe refund…"); where its result went above its words
  and what the run did under them, tafs cloud's lines in 13 soft; a refused connection's lines, the first in red. A
  run's start is a centred line, "Run started 08:00 · …"; tafs cloud's lines are only ever around the taf's own words
  (`ChatMessage.RunLines`, `RefusedLines`, the iPad's `runLines`, `refusedLines`). A message through one of the taf's
  doors keeps its stamp (`ChatDoor`, the iPad's `DoorMark` and `DoorStamp`, mono 10, blue, red when not sent back): "BY
  EMAIL · who" over it, on the right, and under the taf's answer how it went back ("↩ SENT BACK BY EMAIL · SAME
  THREAD", "NOT SENT BACK · why", "GOES BACK BY EMAIL WHEN DONE"). The files sent with a message are drawn above its
  words, each its name with its kind's mark, as `MessageFiles`; a message with only files keeps them. With nothing in it, `chat.empty_named`; a read that doesn't
  come keeps the thread there was and says "The thread couldn't be loaded." and why, in red at 13. A sample taf's
  thread is its greeting (`sample.hello`), with what it's doing as its Overview line says it. Coach's thread draws
  its bubbles, run starts and work the same way (`ChatViews`).
  **A run at work picked back up** (the iPad's `resumeChat`): opened on a taf whose thread says a run is at work, with
  nothing streaming it here (the page opened after it began, after a relaunch, or a stream that dropped), its stream is
  opened again from its first step (`GET /v1/tafs/{id}/runs/{run}/stream?after=0`, tafs cloud's stream host) and drawn as
  the live answer, then the thread is read again when it ends. Each run once; never a trial's chat. A stream that doesn't
  open says nothing, and the thread is read again as before.
  **While it works** (P34, the iPad's `submitChat` and `steer`), words alone go to the run at work, once
  (`POST /v1/tafs/{id}/steer` with `{run, text, hold: true}`): the run streaming here, else the thread's `working.run`.
  Taken, it shows on the right with "Refunds reads this at its next step" ("…when it carries on" for a paused run).
  Kept by tafs cloud: sent at once as the next message, or held with "Waits until it's done, then goes as your next
  message", and tafs cloud sends it then, never the app. More than tafs cloud holds (`409 held_full`): its words, and
  the words stay in the box. Not reached: kept as not sent, with Retry. What a stopped run never read shows with tafs
  cloud's why. A message with files goes on its own, never into the run; a trial's chat doesn't steer.
  A taf's answer, or a trial's, is reported with a right-click, as Coach's (the iPad's `reportable`): the reasons, the
  note, Send, and tafs cloud's answer, sent against this taf with the message's session
  (`POST /v1/tafs/{id}/messages/{message}/report`), for a KIFF account, on an answer tafs cloud has an id for.
  While the taf works, the step running is on the live line, and the steps done are under it (`TafChatStream.DoneRows`,
  the iPad's `LiveWork`): tries of one step as one row, and failures left out until it's done.
- **What it's handling** (`HandlingCount`, `HandlingList`, `TafPage.Handling.cs`; kiff/tafs `contracts/taf-handling.json`, the
  running list): one line at the top of a tafs cloud taf's chat, in tafs cloud's words whole (the thread's `handling_count`,
  "Handling 11 · 2 need you"), marked in amber only while something needs the person. The app joins no words and applies no
  plural or zero rule of its own; no line with nothing open, or in a trial. A tap opens the whole list in the chat's place,
  with Back (`GET /v1/tafs/{id}/handling`): tafs cloud's groups (Needs you, Today, This week, Earlier) in its order and words,
  so the app computes no day or week. Each row is titled "From {door}" for a case or "A scheduled run" for a run
  (`chat.handling.case_from`, `chat.handling.run`), then tafs cloud's line; a row whose target this build can't read isn't
  drawn. A case opens its thread on Activity, a run waiting on others its run on Activity, and a run waiting on the person
  (`needs_you`) opens Needs you, at the card of KIFF's hold when tafs cloud names one (`hold`). The next 20 are read with tafs
  cloud's cursor as the list is scrolled to its end, under one quiet "Loading…" line; each item shows once, the newest kept,
  in the group it's in now. A page that can't be read says why, with Try again, and keeps what was shown.
  CI's `taf-chat-handling` (the line) and `taf-handling` (the list opened over the chat) read `taf-conversation.json` and
  `taf-handling.json` from `tests/fixtures/taf-handling` beside the Home file (synthetic, shaped as tafs cloud's
  `contracts/taf-handling.json`), one page.
- **The Card bar:** a small Card in the taf's colour with the Card's mark, its Card's figure and words ("€1,960 left
  today of €2,000"), and under it the Card's name, its environment when it isn't production, and "· 3 Cards" when the
  taf holds more than one (`TafCard.Bar`).
- **The Card tab** says what the taf may do now, by all its Cards in force (`CardsInForce`, `TafPage.CardTab.cs`), from KIFF's
  `GET /v1/me/agents/{agent}/card-lines?include=use`: the lines its approval was read in, and what's left of each limit.
  - In order: its job and hours; the band, warm, with what asks its person first in the tab's largest type, a meter for each limit
    that says what's left (`left_words`, only where its `status` is `ok`), and the Cards' own terms small under it; what goes ahead,
    four lines and the rest behind "6 more"; at the foot, small, what it can't, its apps, who issued its Cards and until when.
    From 760 wide the band stands on the left and the rest on its right. Then Halt, its versions, its usage and Revoke, as before.
  - Each line's heading is the one it comes with (`group_words`), so a Card is read in one language. What's folded keeps its group's
    name in front, so a tool that asks never reads as one that goes ahead.
  - That nothing asks (`asks_none`) is said only where KIFF says it, never worked out from an empty list. The band is calm then. Where
    KIFF's own stop for a taf that loops would ask, KIFF's sentence says so, and the stop's lines stand small under it.
  - That it only reads (`only_reads`) stands by itself, whatever asks.
  - Where KIFF says that nothing asks, "Halt it any time below." stands under it, for whoever has Halt's row on the tab, until that row
    reads that the taf is halted. "Change it with Coach" opens Coach on the taf.
  - Under each meter stands what the limit is of (`of_words`), the Card's own line for that total.
  - It's read whole or not at all. With no answer, one that KIFF couldn't read or word (`unread`), or a line this app can't read, the
    tab draws the Cards as before: stacked, the one in front with its signed lines. KIFF's sentence for it (`unread_words`) stands
    above them in the calm band.
  - It's read as the tab opens and as Home says that something moved, since what's left moves with each run.
  - Pictures: `--page taf-card --home <file>`, with `kiff-card-lines.json` beside the Home file.
- **The Activity:** the filters as chips, the chosen one inverted (Done is the iPad's own word on a taf's page,
  `taf.halt.part_held`, not the Record's), then the days, "TODAY · NOV 15". Each line is drawn as the Record draws it:
  its dot (green done, approved or started; amber held, sending or unknown; red refused, not done or revoked), what it
  was, the words under it, its time, and `amount_text` when tafs cloud sends it. Under All with nothing to show it says
  "Nothing yet.", once narrowed "Nothing here.", and tafs cloud's `end_words` go under the last line.

**tafs cloud's Activity:** `TafActivity.Read` reads `GET /v1/tafs/{id}/activity` (`contracts/taf-activity.json`).
- It reads the days, the lines, the filters with the one applied, the end words and the revision, in tafs cloud's words
  and order.
- A kind this app doesn't know reads as Unknown, so it waits under amber rather than passing as done. An entry with no
  id or title is left out.
- The filters are tafs cloud's. The app sends the chosen one back.
- **A Card unit's requests** (the iPad's `TafActivityList`): the page's `card_unit_exceptions`, else Home's for this taf,
  drawn before the work as on Needs you (with Coach and Dismiss where this person may; one dismissed here is gone), then
  tafs cloud's `card_unit_exceptions_notice`, 13 dim.
- **A line's next step** (`next`, the iPad's `NextStepRow`, `NextSteps`, `TafPage.NextStep.cs`): tafs cloud's words under
  the line. Without its kind or words, there's none.
  - For whoever manages the taf it's an outlined button: a `reconnect` always, an `ask_coach` for someone who may use
    Coach (`NextSteps.Offered`). For anyone else, or any other kind, it's its words, 13 soft.
  - **A reconnect** signs in again the connection whose tools include tafs cloud's `tool` (the taf's own first, by its KIFF
    agent, else the account's; not one ended), when it needs it, over its Sign in again sheet. Otherwise it opens Connect
    apps. So do a provider's connection, which planque can't sign in again, and a PC that can't approve.
  - **Ask Coach** opens Coach improving the taf, with tafs cloud's `message` in its box, else the line's title and detail,
    nothing sent. The button is off while it goes.

**A taf that's gone** (the iPad's `LateNote`, `TafPage.Gone.cs`): when Home is read again and no longer lists the taf on
the page (removed, here or on another device), the page shows only "This taf is gone.", dim, in the middle, fading in
after 1.2 s, so a read in passing never flashes it. If Home lists it again, the page shows as it was. A sample taf and a
trial's page aren't Home's, so they never read as gone.

**A taf from tafs cloud** (opened from the Overview or Your tafs) reads its Activity there, page after page
(`ActivityPages`, ported from `SourcePages` and `AppModel.loadActivityPage`, and drawn as `TafPresentationViews.swift`'s
Activity):
- **The read:** `GET /v1/tafs/{id}/activity?filter=…`, with tafs cloud's selection when it gives one and `&cursor=…` for
  the next page, escaped as the iPad's `escaped` and `query`. It goes through the same read as Home's, so the session's
  token goes only to the exact hosts.
- **When it reads:** on opening, and each time a filter is chosen (that filter's newest page); the next page when its
  ring comes into view, as the iPad's `.task` on its ProgressView. One asked for while a read is going waits for it.
- **What it draws:** the first page's filters, every page's days (a day going on from the page before has no title),
  then what ends them, in the iPad's order: why a read failed, in red, with Try again (the next page when some are in);
  the next page's ring; a read going; tafs cloud's end words; or, with no line at all, "Nothing here.".
- **A more read refused with 409** (its history moved on) starts again from the newest page; any other failure keeps the
  pages and says why, as `CloudRead` words it.
- `--home shared/contracts/home.json --page taf` opens the first taf, its Activity from `taf-activity.json` beside it.

**What the taf made** (`TafItems`, `TafPage.Items.cs`; the Mac's `TafItemsPanel`): `GET /v1/tafs/{id}/items?cursor=`
(`contracts/taf-item.json`), read with the work. A 404 means the taf has none, and nothing is drawn.
- **Each card laid out by the fields its item fills,** drawn before the work, never by its kind or look
  (`design/typed-items-mockup`, frame 2; `TafItems.Layout`): the head (its icon and kind, the state as a pill in its tone),
  the title, the note; a picture preview leads here, as a file's first page; then the headline drawn large (its label
  small over its `display`), any other preview at the card's full width, the steps folded into a bar (one segment per
  step in its tone, with tafs cloud's `steps_line` and the first step that isn't done), the facts in two columns, and the
  source line last. An item that waits on the person (`waiting_on_you`) is outlined in the amber. An item that fills only
  a title and a state draws its head, its title and its source line, as before. Every fact is on the card, in the order
  served, until tafs cloud marks which ones the card shows; the items keep tafs cloud's order. The tests read the sources
  to keep the kind out, and plant a card with each field missing.
- **The whole card opens the item** (frame 3), over the taf's page: all of it, the picture, the headline, every fact,
  every step with its time, its links and its source, with Close (and Esc). A picture is read through tafs cloud as the
  session (`TafPage.PreviewBytes`), only from the path it serves (`/v1/tafs/{taf}/items/{item}/preview`,
  `TafItems.PreviewPath`). tafs cloud answers where its bytes are for a minute (`{url, url_expires}`,
  `TafItems.PreviewUrl`: https with a host and no credentials), and they're read there bare, as a sent file is
  (`TafPage.PreviewFetch`): no bearer, no redirect, nothing cached, and never more than a sent file may weigh
  (`DeliveredFiles.ReadBareAsync` with `Attachments.MostDownloaded`, as a file on Files is read). Its words stand for it
  while it loads or when it fails, and name it to a screen reader.
- **As served:** every display is drawn character for character, in the reading order its words take. What the taf
  quoted stays marked as quoted. An icon or tone this app doesn't know is `item` and `neutral`; a preview type it doesn't
  know is left out; an action it doesn't know draws no button (none yet).
- **A link** opens only over https to the host the item names, with that host as its tip.
- **Products** (`preview.type: "products"`, tafs cloud's own search for the taf; the product-cards mockup's frames 2 and
  9): each product a light card of its own, the picks by rank (`#1`…`#8`) and the late finds after them, at most 12. A
  card draws the shop's title, the price's `display` (`commerce.price_from` when a choice changes it), the shop's earlier
  price only in the price's currency and as the shop's words (`commerce.price_was`, never a saving), and the shop. Its
  picture is read through tafs cloud as the session (`TafPage.ThumbBytes`), only from a `/v1/thumbs/` path the contract
  allows; nothing stands in for it while it loads or when it fails, and its words name it to a screen reader. tafs
  cloud's `how` line follows the cards. No Buy button: buying is the taf's offer in the chat. A product that breaks the
  contract (a rank and `late`, neither, a rank out of 1 to 8, a rank already drawn, no price or shop) is left out,
  never the preview.
- **More** (`common.more`) reads tafs cloud's next page while there is one. An item missing its id, title, state or
  source line is left out, never the page.
- CI's `taf-items` draws the first three scenarios of `items-fixtures.json`, copied as `taf-items.json` beside the Home
  file. Without that copy a screenshot draws none, so the other taf screens keep what they show. CI's `taf-products` copies tafs
  cloud's `items-products.json` there instead, and draws its one item (no picture: a screenshot reads nothing). CI's
  `taf-items-typed` draws the mockup's frame 2 items (a case waiting on you, a purchase, a week's sales) from
  `tests/fixtures/taf-items-typed`, and `taf-item-opened` opens frame 3's invoice from `tests/fixtures/taf-item-opened`.

**Its Setup from tafs cloud** (`SetupRead`, ported from `AppModel.loadTafSetup`; drawn as `TafDetailView.setup`,
`ConnectedToolsRing` and `MemorySummaryPanel`): `GET /v1/tafs/{id}/setup`, read as the page opens and on Try again.
- **With planque's proof,** as the iPad: its signed grants read (`Planque-Device-Signature`), signed with the session's
  TPM key, so tafs cloud can read its connected apps ([keys](keys.md#planques-proof-for-a-tafs-setup)). When it can't be
  signed, Setup reads without it, as the iPad's `try?`, and tafs cloud says so where the connections would be ("Connect
  this phone to read its connected apps", its word "phone"): no app on the ring, and no Connect again.
- **In the iPad's order:** the Card-unit exceptions (title, words, history, with Coach and Dismiss where this person may,
  as on Needs you: [Needs you](needs-you.md#a-card-units-requests-cardunits-cardunitpanel-mainwindowcardunitscs)); the job (Home's `job_summary`, else "Works
  under 2 KIFF Cards."); the connected apps; what it remembers ("3 notes" and the latest, two lines at most).
- **The connected apps:** why they couldn't be read, in red, with Try again; a ring while it's read; then the ring, 280
  high: each app on a circle round the taf, joined by a dashed line, its name and its actions' words, a running one with a
  green arc and green words. One node an app (`TafSetup.Nodes`): the connection with actions in front, else one to sign in
  again, else the first. The taf in the middle shows its job. Under it, the workflow folded: its title and summary, then
  each step's number (green while it runs), label, words and app.
- **An app on the ring opens its sheet** (the iPad's `ConnectedAppSheet`, `TafPage.AppSheet.cs`), titled with its name:
  - its status in tafs cloud's words, amber when it's to sign in again, with **Sign in again** for whoever manages the taf
    on a PC that approves (that connection's sheet, then Setup read again);
  - **its last failed call** ("Last failed: {title} · {detail}", in red): the newest Record line KIFF says wasn't done on
    one of the connection's tools, the taf's own before another's (`AppConnections.LastFailure`, the iPad's `lastFailure`);
    and for whoever manages the taf, on a connection that's connected or to sign in again, **Replace the key** (a key's
    sheet) or **Sign in again**, or for a provider's connection why it can't be signed in again in place;
  - **What it may do:** each action's title (16 semibold), its limits and its `step_words`;
  - **Workflow:** its `workflow_words` with no saved workflow, then its own `workflow_steps` ("2 · Reply" and their words);
  - the last seven days in tafs cloud's words, which opens the Activity on this app (off with no actions): tafs cloud's
    `activity_query` is the selection, only when it's a plain query (`ActivityPages.Plain`): any other query leaves the
    week as words, so All apps never stands over every app; and
    **All apps** beside the filters clears it;
  - **Other connections** to the same app, each with its status and Remove access;
  - for whoever manages the taf, **Add actions with Coach** (Coach improving it) and **Remove access**. Remove access asks
    "Remove access to Gmail?" and that its actions stop for this taf, then planque ends it behind Windows Hello, as Connect
    apps' does; Setup is read again. Why it didn't go shows on the sheet when it's opened again.
  - **A browser connection** (the iPad's `ConnectionBrowsingSection`), before What it may do: its way's title and line,
    each site with its initials, its sign-in's health line in its tone (amber soon, red stopped) and Why? behind an ⓘ
    (`SiteHealthRow`), and, for whoever manages the taf, tafs cloud's Sign in again words and button. The button closes
    the sheet and opens planque's live view (docs/connect-apps.md); why it didn't open shows when the sheet opens again.
  - **A connection no version uses** (`unused`), for whoever manages the taf: tafs cloud's line in amber, and its
    Disconnect in Remove access's place. Disconnect asks tafs cloud's question, then tafs cloud checks again that it's still
    unused (`POST /v1/tafs/{taf}/connections/{grant}/disconnect-check`, with the grants proof). Still unused, planque ends it
    behind Windows Hello, as Remove access; in use now, nothing is ended and tafs cloud's words say why (`UnusedConnection`).
    Setup is read again either way. Other connections keep Remove access.
- A failed read keeps the page read before, as the iPad keeps `tafSetups` beside `tafSetupErrors`.
- `--page taf-setup` with `--home` opens the first taf on Setup, from `taf-setup.json` beside the Home contract (CI's
  `taf-home` and `taf-setup-home`).

**Its work and its runs** (S17, S18; `TafWork`, `TafHealth`, `TafPage.Work.cs`; the iPad's `WorkPanel`, `HealthLines`
and `RunsPanel`): above a tafs cloud taf's record on Activity, from `GET /v1/tafs/{id}/work`, read as the page opens and
after each change.
- **Its work:** tafs cloud's line (unless its health's first reason says it); its health's lines in amber, red when
  failing, each with tafs cloud's fixes (Coach with its words in the box, nothing sent, for whoever manages it and may use
  Coach; Plan & usage for credits); its oldest waiting case, amber past the promise; Answer within (`PUT …/promise`,
  whole hours or Not set) for whoever manages it; then its requests and skipped firings, newest first: needing you amber,
  failed red, skipped dim, what a run used, where its result went, and Send again on one given up on
  (`POST …/requests/{run}/deliveries/{place}/send`, the place's key URL-encoded). A read that fails says so in red.
- **Its runs:** that it works from its chat, or when it runs next (Paused when it is), and Run now for whoever manages it
  (`POST …/run`), "Starting a run…" until tafs cloud answers; a firing that started nothing says tafs cloud's words.
- **The runs it kept** (`RunPage`, `TafPage.Runs.cs`; the iPad's `RetainedRuns`): under its runs, tafs cloud's title for
  them and its latest three (`GET …/work/runs?limit=3`), each with what it used and where its reply went, the firings that
  started no run in their place, dim; "see them all" in tafs cloud's words lists every page kept, 20 at a time with More,
  and tafs cloud's end words.
- **A run's own page** (S19, `RunDetail`; the iPad's `KnobRequestDetail`): a tap on a run opens it in place of the Activity,
  with Back: where it came from, its line, each step with its mark (done in green, else amber) and its line, Try the reply
  now on a reply given up on (for whoever manages the taf), and Ask Coach.

**Starts when and Results go to** (P40, `TafKnob`, `ResultPlaces`, `TafPage.Starts.cs`; the iPad's `StartsWhenView`,
`ResultsGoToView` and `KnobPendingPanel`): two rows under the job, each its own screen with Setup to go back, read from
the taf's dial (`GET /v1/tafs/{id}/knob`, read as strictly as the iPad's decoder) each time one opens and after each change.
- **Starts when:** its schedule (each line, its size, "Next run Fri 12:30 · UTC" unless paused, and If busy as set), or
  "No schedule starts it." ("When you tell it, in its chat." for one that works from its chat); the app events it listens
  to, "Listening" in green once approved; the follow-ups it set itself, each with Remove (`DELETE …/follow-ups/{id}`);
  Change when it starts with Coach; then Pause every start or Resume every start (`POST …/pause`, `…/resume`), not for a
  taf that works from its chat.
- **Results go to:** "At least one place stays on."; tafs' own places (reply to the sender, alert our phones, email me),
  switched at once (`PUT …/results`) from the live taf's (Home's `results`, then each answer's), the last one on never
  off; then the places in the person's connected apps as the dial has them, and Add a place from a connected app with Coach.
- **What makes a next version** (`TafKnob.SettingBody`, the iPad's `changeKnob` and `adjustKnob`): a schedule's − and +
  through the choices tafs cloud offers, If it is still working (Skip it or Run after), and Stop on an app event it
  listens to. Each sends the live setting whole with one thing changed (`PUT …/knob`, `when: {busy}`), only from the
  newest draft this PC knows; "The dial didn't change:" and why when it isn't taken.
- **A change waiting as the next version:** "DRAFT · V4 · NOT LIVE" and its words, for whoever manages the taf, and
  "Make 1 change live with Windows Hello" on a PC whose passkey signs: the versions and the dial read again, then the
  same install as Versions' Install this version, to that version.
- **An app event's Approve** (P4, `KnobEvent`, `TafPage.Event.cs`; the iPad's `AppEventApprovalSheet` and
  `approveKnobEvent`), for whoever manages the taf on a PC whose passkey signs:
  - **The sheet:** "Approve event", the stop's label and words, "Listen only for events matching these filters.", then every
    filter tafs cloud wrote, in mono, keys sorted, nothing added or left out; Approve with Windows Hello, or Cancel.
  - **Approve** reads the dial again first. Another version, grant, event or filters (compared canonically) signs nothing:
    "This event changed. Read the dial again before approving it." Already approved elsewhere is done.
  - **Then:** planque set up by this session, this taf's own connection with its account ("Connect this app for the taf
    before approving its event." otherwise), a window opened with Windows Hello each time (a window already open isn't
    enough, as the iPad asks Face ID for each), and planque's `POST …/grants/{grant}/triggers` with the account, the event
    and the filters as written, signed by this PC's key. tafs cloud then records the subscription
    (`POST /v1/tafs/{id}/knob/subscriptions` with `{trigger, subscription, version}`), and the dial it answers must say
    approved with that subscription.
  - **A subscription tafs cloud didn't record** is kept, by taf and stop, and recorded on the next Approve without
    subscribing again. It's kept in memory only: after a restart, or once the dial moves to another version, the next
    Approve subscribes again, and the one before stays at planque with no record until it's cleaned up there. Windows
    Hello closed says nothing.
  - **Filters that repeat a key**, at any depth, aren't shown or signed ("This event changed…"): what's shown here and
    what planque keeps could differ. A character that can't be seen (a right-to-left override, a zero-width space) shows
    as its `\uXXXX`. Approve needs the taf's agent: with none, no connection is this taf's own.
- **Not here yet:** an app's places (their planque approval); Not sent with the taf's work (S17).
- Only whoever manages the taf changes anything; a change goes one at a time, and why one didn't go through is said in red.
- `--page taf-starts` or `taf-results` with `--home` opens them as whoever manages the first taf, its dial from
  `taf-knob.json` beside the Home file (`tests/fixtures/taf-knob`; CI's `taf-starts` and `taf-results`).

**Setup**, as `taf-setup.png`:
- **The job,** under "THE JOB".
- **Starts when and Results go to:** shown, off until their screens are built.
- **What it remembers:**
  - each note with its line under it, its file's path as words and its time ("customers · regulars · 02:57");
  - Forget, which asks first, as the iPad does ("Forget this note?"), since it can't be undone;
  - the footnote on what notes do.
- **Pause and Resume,** the state chip turning from "Working" to the soft "Paused".

**tafs cloud's Setup:** `TafSetup.Read` reads `GET /v1/tafs/{id}/setup` (`contracts/taf-setup.json`,
`taf-setup-connected.json` and `taf-setup-reconnect.json`), as the iPad's `SetupView`.
- It reads the connections, with their status words, actions and limits, and their week with its Activity query. When
  the connections couldn't be read, it reads why (`connections_error`).
- It also reads the workflow and its steps, the memory and versions in short, the Card-unit exceptions waiting, and the
  taf's own Connect again.
- What can't be read is left out, never the page with it. A Connect again without its connection, title or words reads
  as none, as the iPad's `usable`.
- **Its own Connect again** (the iPad's `ConnectAgainPanel` and `connectAgain`, `TafPage.ConnectAgain.cs`): first in
  Setup after the Card-unit exceptions, for whoever manages the taf on a PC that approves. It shows tafs cloud's `words` in
  amber, in a panel stroked amber, and its `title` as the button ("Opening the sign-in…" meanwhile, one at a time).
  - The button opens that same connection's Sign in again sheet: what's approved is shown first, then Windows Hello, then
    the vendor's page in the browser. It never goes through every app.
  - Where tafs cloud says `fresh` (or planque says `reconnect: fresh`), it's a new sign-in at planque's `connect-fresh`
    (`ConnectFlow.ApproveAsync`'s `fresh`, as the iPad's `fresh || grant.reconnectsFresh`).
  - A provider's connection says why it can't be signed in again (`connect.through_provider`), under the button, and nothing
    is asked.
  - Connected: Setup is read again. After a fresh sign-in, the read names that connection (`?connected_again=`) so tafs cloud
    can say which account it went to and which tafs use it now (`connected_again`). The panel gives way to those words with
    a ✓, else to its `done_words` (`ConnectAgain.Done`).

- **How it uses websites** (`browsing`, the iPad's `BrowsingPanel`; `BrowserWays.Read`, `TafPage.BrowsingPanel`), after
  its connected apps: the way's title and line, Coach's reason (`why`), every word tafs cloud's, direction characters taken
  out. Only the ways `cloud` and `chrome` are known; any other, or a way without its words, shows nothing.
  - **The switch** (`switch`): its button, for whoever manages the taf and may use Coach, writes tafs cloud's `ask` in
    Coach's box on a new conversation. Nothing changes until Coach does it.
  - **A refused route** (`refused`): tafs cloud's line and the sites, in the switch's place, and no button. A refusal in any
    shape, even one with no words to draw, means no switch: it fails closed.

**The sample:**
- `--page taf --sample` opens Refunds, as the reference set does; `--page taf-setup --sample` opens it on Setup.
- Its Activity is Refunds' own lines of the sample Record: the credit on #2290, the refund of #4471, and its start.
- The iPad's filters narrow them: Done keeps done and approved; Held, held; Refused, refused, not done and revoked.
- Its Card is €2,000 a day, €40 of it used today.

**The Card tab**, as `taf-card.png`:
- **The stack:** its Cards as in a wallet. The front one is whole, and each one behind shows a 28 band of its top edge
  (the iPad's is 26; 2 more keeps a band's name whole in Segoe),
  a shade darker the further back, with the furthest on top. A tap brings one to the front, and Narrator reads the
  front one figure first.
- **A Card's face:** 300 wide, a payment card's shape, corners of 18, in white on the taf's colour (a test Card in
  grey), with the iPad's ring at its corner. It shows its name and environment pill, its figure with its words in 12
  medium at 0.9, its facts, who issued it, and "No end date" when it has none. A long fact shrinks to 80% at most, as
  the iPad's `minimumScaleFactor(0.8)`, then ends in "…". Each Card casts the iPad's shadow up onto the one behind it
  (black at 16%, radius 4, 2 up), drawn as a soft band over its top edge.
- **Under the stack:** every rule of the front Card, its name and what happens outside it on the left, and its limits
  on the right in mono ("never" in red).
- **Revoke,** in red, asks first ("Revoke Refunds' Card?", Revoke and stop). In the sample, the chip turns to a red
  "Stopped", the Cards fade, and Revoke and Pause go.

**Cards** (`TafCard`, the iPad's `TafCard` and `CardRule`): a taf holds one KIFF Card or several, each with its own
rules and totals.
- **Amounts are KIFF's:** an integer with its unit and scale (`KiffAmount`), shown in the app's language. A currency
  keeps its own symbol as that language writes it ("€12.50"; the code itself where the language has no region using
  it), another unit follows the number ("1,500 credits"), and a bare number says so ("30,000 (no currency)").
- **Extra room stays apart:** tafs cloud's limit and a rule's `per_window` include it. With `extra_room` and
  `base_limit`, the Card's own limit and the room show apart: "left today of €2,000 + €30 extra room until 00:00",
  "€2,000 in total a day, then it asks you · +€30 extra room today", never "of €2,030". With room but no `base_limit`,
  no total shows at all: neither the figure nor the rule's total, since KIFF's has the room folded in.
- **Its figure** (`Hero`) is what's left of its money total, else of its calls. What's left shows only when the use is
  known in the limit's own unit and scale. Otherwise the limit shows alone, "€2,000 a day · use unavailable". No figure is
  worked out here beyond KIFF's limit less KIFF's use.
- **A rule's limits** read as KIFF's Cards say them: "up to €150 each; more asks you first · €2,000 in total a day,
  then it asks you" when past them it asks; "≤ €150 each · €2,000 a day" when it refuses; "never", "always asks you".
  Under its name: "Outside: held for you" or "Outside: refused", from KIFF's `outside` (`hold` or `refuse`).
- **Its lines on the Card tab are KIFF's own** (`TafCard.Signed`), as its owner signed them and as the iPad's
  `card-signed-lines`: what it opens and its purchase rule among them, which its rules can't say. One block for each KIFF
  Card it shows, and only when each has its own; without them, its rules in the app's words.
- **What it carries for the Card tab:** a total's pending use and why it has no currency, in KIFF's words as sent.
  Both are drawn under How this is counted, as the iPad's: what a vendor's refusal still counts against its totals
  (`TafCard.PendingLines`, the money total's then the calls'), in 13 soft, for a live, active Card only (a test Card's
  totals aren't what the taf may do); and why its total has no currency (`TafCard.UnitWords`), with **Reconnect it in
  Coach** for whoever manages the taf and may use Coach, a new conversation on it, as Improve in Coach.
- **Its facts:** its main rule and how many tools, or without a figure its first two rules and how many more.
- **A window** is KIFF's (`calendar_day`, `rolling_24h`, `rolling_7d`, `rolling_1h`, `lifetime`). tafs cloud's words
  come first, and one this app doesn't know reads as sent, never as a day.
- **The sample's Card** is Refunds' own: refunds up to €150 each and €2,000 a day, credits up to €100 and €1,000, never
  a payout, with €40 used today.

**Halt** (`Halt`, `HaltPage`), as the iPad's `HaltScreen`, `HaltRow` and `TafsCloud.Halt`:
- **Who sees it:**
  - **A taf's halt** is a row on its Card tab, after its rules and before Revoke, as the iPad's `card(_:)`. It shows only
    for whoever manages the taf, as KIFF says (`GET /v1/me/access`, the iPad's `manages`, read again with each read of
    Home's list, as its `refreshAccess`, and kept as it was when it can't be read), and nothing shows until that's read.
    It never shows for a revoked taf, as the iPad's `taf.state != .revoked`: tafs cloud's `stopped`, or any state it
    doesn't know (`Halt.HasRow`), nor once it's revoked on its page. A tafs cloud taf's Card tab opens for that row even before its Cards
    are drawn here.
  - **Every taf's halt** is a row in the sidebar, under the screens, as the iPad's `haltAllRow`. It shows to someone who
    manages the account's Cards (`cards.manage`, or when KIFF doesn't say, from `GET /v1/me`, read with each read of Home's
    list, every taf's halt then read too, whatever order KIFF's reads land in), while a taf runs, and
    whenever the account is halted or halting, tafs or not (`showsAccountHalt`). Its second line, in red, is its state
    once it isn't running.
  - The access and capabilities are read with each session, and kept as they were when a read fails.
- **The screen:**
  - the taf's name, or "All your tafs", dim while running and red after;
  - Running, Halting… or Halted, and what halting does or since when it holds, in this PC's time;
  - once halting, who holds it, each part Done or Waiting: no run starts (kiff/agents), KIFF refuses its calls, the
    connection sends nothing (planque).
- **Halt now / Halt all now:** one click with no Windows Hello, since halting only takes authority away. `POST` to
  `/v1/tafs/{id}/halt`, or `/v1/halt` for every taf, as the session.
  - A halt tafs cloud answers reads Home's list and every taf's halt again at once.
  - It's read again every 2 seconds while halting, for up to 2 minutes.
  - Halt again re-asks a part that didn't take it.
  - A refusal says "tafs couldn't halt it." with why.
- **Resuming gives authority back,** so it's signed (KIFF first, behind Face ID on the iPad). Until this PC can sign it,
  where the iPad has Resume the screen says this device can't approve, and to approve on another device. A taf halted
  with every taf is resumed from every taf's screen, as the iPad's.
- **Decoded as the iPad's `Halt`:** its state one of the three and its four flags true or false, or the read fails;
  `halted_at` and `stopped` absent or null when not given. There's no halt fixture at the pin yet, so the shape is the
  iPad's reader.

**A question that ran out** (`RanOuts.Of`, `RanOutCard`, `MainWindow.RanOut.cs`; design: a question that ran out, as redrawn
on 29 December): Home's `ran_out`, this taf's alone, in its chat at the hour each ran out, for its week. The card says what was
asked with its amount, the taf, the taf's own words in italics, that nothing was done or paid, when it was asked and when it
ran out, and two buttons: **Do it now** (`…/holds/{id}/again`), which opens the taf's chat once tafs cloud took it, and
**Leave it** (`…/holds/{id}/leave`). It goes when the question is over, or when tafs cloud says it was over already; that
word stands under the chat of the taf it's about until the next press. Any other refusal is said on the card, which stays.
A chat that's open is drawn again when the list or a press changes (`TafPage.RanOutChanged`). Never in Needs you.

**Writing to the taf** (`TafChatSend`, ported from the iPad's `sendChat`, `SentMessages` and `stopChat`):
- **The composer** sits under the thread for a taf tafs cloud runs: "Message Refunds", or "Send to Refunds while it
  works" while a run of its is at work. Enter sends; Shift+Enter is a new line. One rounded box: the words, then the paperclip and one
  round button (`ComposerSend`, as Coach's), Send, faded with nothing to send or while it's held.
- **Sending:** an empty message sends nothing and says nothing; one longer than tafs cloud takes says "That's longer than
  2000 characters…" and sends nothing. The figure is the one Home serves (`limits.text`), never one of the app's, and the
  length is counted as tafs cloud counts it, an emoji as two or more; with no figure read, tafs cloud's own check decides.
  Otherwise it shows at once, never above the thread's latest, and goes to tafs cloud
  (`POST /v1/tafs/{id}/messages`, `{text}`). One at a time: Send is off while it goes.
- **Until the thread has it,** it stays on screen after the thread, matched once by its id, else its words, for two
  minutes at most.
- **A run that ended without an answer** (the conversation's `failed`, contracts/conversation-failed.json; `RunFailed`):
  tafs cloud's words (never the agent's), in red, as the chat's last line, in a taf's chat and in Coach's; not while a run
  is followed live, nor twice when the live end already said them. **Try again** under it, in tafs cloud's `retry_label`
  (else Retry), only when (`FailedRetry`, as Android's `failedRetry`):
  - tafs cloud says it's safe (`failed.retry` is `true`: nothing the run did had an effect; the app decides nothing);
  - the code is one it sends (`ai_unavailable`, `no_credits`, `ai_consent_required`, `timeout`, `failed`);
  - the run's own message (`<run>.in`, the person's) is in the chat as plain words: not one with files, nor a card's answer;
  - nothing is sending or at work, and it wasn't pressed for that run already.
  Pressed, the words go again as a new message, once, and the button goes for that run; not tried, they go back in the box.
- **How a silent run ended** (the conversation's `ended`, tafs docs/chat.md, "Stop, caps and failures"; `RunEnded`): a run
  that ended done with no answer while a call wasn't sent or its outcome isn't known. tafs cloud's `words` as they are
  (Activity's line for that run), the last line of a taf's chat, in the soft colour, with nothing to press. Not while
  `failed` is served, the taf is at work, a message is sending or a run is followed live, nor twice when the live end
  already said them. None without its `run` or its `words`.
- **Each chat has its own box** (`ChatBoxes`, the one store Coach's conversations are in): what's typed, its files, the messages
  not sent and the one being edited, kept while the app runs and gone at sign-out. A trial's chat is another than its taf's. The
  page keeps none of them, so another taf or page opened in the middle of a sentence loses nothing. A send that ends after its
  page went ends in the box it left.
- **Not taken:** it stays in the thread where it was written, as the iPad's `UnsentBubble` (`Unsent`): the bubble faded,
  "Not sent · Too busy." in red under it (tafs cloud's words for why, else not reached), then **Edit**, which puts its
  words back in the box and takes it out of the thread, and **Retry**, which sends it again once. Its menu has Copy and
  Delete. Not tried at all (another message going), Retry leaves it where it was.
  - **Its id** (`client_message_id`): kept wherever the message may have been taken, an answer this app can't read included
    (`Refusal.KeepsMessageId`). Retry goes under it, and so does Edit when the words and files are sent as they were
    (`SentBefore`), here and in Coach: tafs cloud acts on it once. A trial's chat and an improvement's first message have none.
  - **Refused for a halt** (tafs cloud's `halted`: the `account`, or the `taf` on its own), as the iPad's: a raised hand in
    place of the error mark, and **Resume** before Retry, which can't pass a halt. Resume opens Halt's screen, the
    account's or this taf's, where resuming is the person's act behind Windows Hello; nothing resumes by itself. Retry
    sends it once that's done.
  - **Refused for want of the AI-data consent** (`ai_consent_required`), as the iPad's: no Not sent row. The words go
    back in the box, and the consent's screen says why (`docs/account.md`); sent again once it's allowed.
  - **Retry is a new send.** tafs cloud doesn't take an idempotency key for a message yet, so
    a send that reached it but whose answer was lost can show twice after Retry.
- **An open chat is read again by itself,** while Chat or Activity shows (`ChatFollow`), fast while the taf works or a sent message waits:
  - every 2 s for the first minute after the thread last changed (new words, a new message or run, a message sent);
  - then every 15 s, and every minute once it's been quiet 10 minutes, each wait moved up to 20% either way so windows
    don't read in step;
  - and about every five minutes once it's been quiet 30 minutes, or with nothing awaited: opening the tab again, F5, writing, or
    coming back to the window reads again and starts over.
  - Activity hears from the same read that a run began or ended, and is read again then: nothing else tells it.
  - With the window minimised it waits, and reads at the next tick after it comes back. Coach's thread is read the same way.
- **Stop,** in Send's place while the taf works and the box is empty, for whoever manages the taf (KIFF's `cards.manage`
  access, once read): the run at work is cancelled
  (`POST /v1/tafs/{id}/stop`, `{session}`), then "You stopped Refunds.", or "Not stopped." and why.
- A sample taf has no composer yet; the iPad's answers its own words in sample mode.
- **The answer as it comes** (`TafChatStream`, `ServerSentEvents`, `LiveAnswer`): a message goes with its answer streamed
  (`POST /v1/tafs/{id}/messages/stream`). Under it, the live line with a spinner: tafs cloud's `state` ("Thinking…", the
  step's words or Coach's note with "…", "Waiting for you"), and before that the step at work, else "Thinking…". The
  steps follow, a failed one in red with tafs cloud's why, then the words as they come. The model's thinking text is
  never drawn. At the end the thread is read again and its stored answer takes the live one's place; a stop with words
  (an `ai_unavailable` stop, say) says them, whole. A stream that doesn't open (not reached) sends the message plainly; a
  refusal is said and never sent again; a stream that breaks leaves the rest to the thread. Narrator reads the live line
  politely as it changes.

**Resume** (`HaltResume`, ported from the iPad's `resumeHalt`), on a taf's Halt screen or every taf's:
- **Who:** only a passkey session that knows its passkey, the same rule as Approve once (`HeldAnswers.Approves`). Any other
  session reads "This device can't approve. Approve on another device signed in to your account." in its place.
- **One Windows Hello:** "Resume with Windows Hello". This PC's passkey asserts KIFF's resume itself
  (`KIFF-Passkey-Assertion` over `kiff.request.v1`, `POST /v1/agents/{agent}/resume`, or `/v1/resume` for every taf),
  since resuming gives authority back and KIFF takes it only signed by the approval key.
- **Then tafs cloud** releases its halt (`DELETE` on the halt), which lets the taf run only once KIFF says it's resumed.
  Taken, the screen reads Running, and the list and the sidebar are read again.
- **Not taken:** closing Windows Hello says "Cancelled, so nothing was approved…"; any other failure to sign, "Not resumed:
  it wasn't confirmed."; KIFF not taking it, "KIFF didn't resume Rae." with the app's line for its status; tafs cloud not
  taking it after KIFF did, "KIFF resumed Rae, but tafs cloud didn't yet." with why. A sign-out meanwhile sends nothing
  more. A taf halted with every taf is resumed from every taf's screen.

**Changes to how it runs, and Usage** (`TafVersions`, `TafCredits`, `TafPage.Versions.cs`; the iPad's `card(_:)` rows,
`VersionsPanel` and `TafCreditsView`): two rows on the Card tab after the halt row, for whoever manages a tafs cloud taf,
each its own screen with Back.
- **Changes to how it runs:** its title and summary from its Setup (`versions`). Its screen lists its versions
  (`GET /v1/tafs/{id}/versions`) newest first: "Version 2" and Live now in green, what changed, who made it and when ("By
  Coach mode · 12 Nov 2026, 15:30 · brings a new Card"), each ended trial in a line ("Tried 11 Nov · 3 calls, 1 held ·
  installed"), and a switch under way. One version says so. Trying one is below.
- **After an install,** made here or by the phone's yes, the page that's open is brought up to date by itself: its versions and
  this row are read again, and its Cards, the bar over the chat and the side column take what Home's next read says
  (`TafPage.HomeRead`, only where a line changed). An install under way holds to what the page opened with.
- **One its person said no to** (`declined`) stands in the list with tafs cloud's word for it, and has neither Try it nor Install.
- **Install this version** (`TafSwitch`, `TafPage.Install.cs`; the iPad's `prepareSwitch`, `VersionCardSheet` and
  `useVersion`), under a version that isn't live, for whoever manages the taf on a PC whose passkey signs; off while
  another switch is under way or a trial is open:
  - **On a PC that asks a phone,** what the yes is for is read first: `POST /v1/tafs/{id}/versions/{n}/ready`, with nothing in
    it, answers the draft, KIFF's lines of it are drawn, and only that sheet's button asks (`TafSwitch.ReadyAsync`,
    `InstallByPhoneAsync`). No switch begins by it, so Not now has nothing to drop, but
    for Finish on one that's under way, whose switch it drops as before. A phone that takes the version and its Card
    on one yes ends it; where the Card is still waited for, that very draft is asked for next, and one that changed since is
    shown again.
  - The switch begins (`POST /v1/tafs/{id}/versions/{n}/switch`): from here the taf doesn't run. A run in the way is said
    in tafs cloud's words, with Stop it and install (`stop_blocking`).
  - **A task Stop it and install stopped while it waited on the owner's answer** (its held call withdrawn, its message
    never carried out): tafs cloud's answer names it (`stopped: [{run, session}]`, with `words`), and Windows says so in
    those words under the versions, and in the taf's chat with **Retry** on the owner's last message of that session. One
    click sends it again as a new message, never by itself (`TafSwitch.RetryText`). With none of that session's messages
    loaded, only the words show, so a message that already ran is never sent twice. A switch that stopped nothing waiting
    says nothing.
  - **With a Card:** Its Card, KIFF's draft as read, and that the taf doesn't run while it switches. What it
    changes is KIFF's own lines, what goes and what stays among them, drawn as on the card in Coach's chat
    (`TafPage.DraftCards.cs`, `AgentDraft.OnSheet`, `MayDoView`), here, on the try sheet and where a version is installed
    after a try. A draft that takes a Card away with no such lines this app reads, or that would draw nothing at all, takes no
    yes: the sheet says that it needs a newer tafs, and where to answer it (`AgentDraft.GoesUnsaid`, `Blank`,
    `KiffDrafts.ReadVersions`). **A draft that connects an app** (KIFF's `connections`, a site among them) is one yes for the
    whole job, as on Coach's card: its sheet takes it only while KIFF's lines drawn name every app it connects, else "This needs
    a newer tafs. Open it on another device, or update the app.", as for a draft whose lines go unsaid; and only from a PC that
    asks a phone, else "This device can't approve this. Approve it on
    your phone.", never with this PC's own key (`TafSwitch.NoYesOnSheet`, `AgentDraft.NamesItsApps`, `WholeJob`). Needs you's held
    install opens this same sheet, so it's held there too. New and changed Cards with none stand each by their own lines (`AgentDraft.Shown`):
    - its new Cards as one panel, "A new Card", each new Card's lines whole, in the draft's order. Only a whole Card that
      reads exactly as one already shown is left out, never a line: a Card's totals can be bare ("20 calls a day"), and
      the owner never sees less than they sign;
    - each Card it revises as "Changes a Card", Now and its lines, then After and the new lines;
    - one re-issued as it is, "Unchanged", its terms once.

    Install this version signs exactly what was shown: one Windows Hello, this PC's passkey asserting KIFF's confirm, unless KIFF has it
    already. A Card changed meanwhile is shown again and the switch dropped; KIFF's `card_revised` offers Draft its Card
    again (`redraft`). Cancel drops the switch (`DELETE /v1/tafs/{id}/switching`).
  - **Without:** the install is this PC's signed act, as a removal is: one Windows Hello ("Use version 2 of Rae"), this
    PC's passkey asserting over `POST /v1/tafs/{id}/versions/{n}/live` and its exact body (`{}`), sent with
    `KIFF-Passkey-Assertion`; tafs cloud has KIFF check it. Windows Hello closed sends nothing and drops the switch. tafs
    cloud's refusal (a signature it can't check, or none once it requires one) is said in its words.
  - Then `POST /v1/tafs/{id}/versions/{n}/live` (with a Card, unsigned: its Card was confirmed), and the versions, the dial and Home are read again. A switch under way
    says the taf doesn't run until it's done, with Finish and Cancel.
  - **On a PC that asks a phone** (`TafInstalling.AskPhone`), nothing is begun here: the switch is what the phone is asked to sign
    (`TafSwitch.Asked`), so the taf goes on running until its person says yes. Then the versions are read again
    (`TafSwitch.AskAsync`). A version that changes what the taf may do waits there for its Card: the Card is shown as above, and
    Install asks the phone for KIFF's confirm of it (`AskCardAsync`), a second yes; tafs cloud goes live at the next read. Not now, or
    no yes to the Card, drops the switch. Finish on one that waits goes to its Card. Cancel needs no approval.
- **Usage:** its credits this period in tafs cloud's words (`GET /v1/usage/credits/tafs/{id}`), then its runs newest first,
  each with tafs cloud's words and when it ended, and More while there are more (`?after=`).
- **Trying a version** (`TafTrials`, `TafPage.Trial.cs`, `MainWindow.Trials.cs`; the iPad's `TrialViews`),
  for whoever manages the taf as KIFF says, on a PC that signs with its passkey:
  - **Try it** under each version that isn't live; off while another trial is open (one a taf). Its sheet: "Try version 2:
    what changed", While you try it (the four lines), and Its Card, KIFF's draft as read
    (`POST /v1/tafs/{id}/versions/{n}/try?can=cardless`, then `GET /v1/me/agent-drafts/{draft}`).
  - **A version with no Card of its own to try** (a taf that works only from its doors): tafs cloud answers
    `{draft: null, cardless: true, words}` (`contracts/taf-try-cardless.json`). The sheet shows its `words` in place of the
    four lines, and no Card. Start trying opens the trial with `PUT /v1/tafs/{id}/trial {n}`, no draft: nothing to confirm in
    KIFF, so no Windows Hello. Only a trial tafs cloud opens with `cardless: true` is taken for one. Its guide is tafs
    cloud's `words`; Go back ends it in tafs cloud alone (nothing in KIFF to end); Install asks first with those lines,
    then is signed as a version with no Card is (one Windows Hello, the passkey over `POST /v1/tafs/{id}/trial/install`
    and `{}`). The shared lines for those two questions come with the next pin.
  - **Start trying:** the draft read is the one signed: read again by its id, never drafted again, and signed only at the
    same id and version (else it's shown again to read, nothing signed). One
    Windows Hello: this PC's passkey asserts KIFF's confirm `{"version", "as": "trial"}`. Only KIFF's "trying" opens
    the trial (`PUT /v1/tafs/{id}/trial`); "confirmed" or anything else says KIFF didn't start one. Its chat opens.
  - **The trial:** its own row under its taf in the sidebar ("Rae · v2", "Trying version 2 · ends 24 Nov if unused",
    from Home's `trial`), and Resume the trial on its version. The taf's page on the trial's chat: its bar in the tabs'
    place ("Trying version 2", not live), tafs cloud's guide before the first message, and its own thread
    (`/trial/conversation`, `/trial/messages`, words only).
  - **Go back** asks first, then ends the trial's Card in KIFF (`DELETE /v1/me/agent-drafts/{draft}/trial`, signed by the
    session's TPM key, no Windows Hello; 404 or 409 is ended already), then tafs cloud (`DELETE /v1/tafs/{id}/trial`).
    **Install** asks first, with the trial's Card as KIFF keeps it now; only the version shown is confirmed live, with one
    Windows Hello (another is shown again, nothing signed; KIFF having it confirmed already needs none), then
    `POST /v1/tafs/{id}/trial/install`. Either, done, goes back to the taf; not, why under the bar.
- `--page taf-versions` or `taf-usage` with `--home` opens them, from `taf-versions.json` or `taf-credits.json` beside it.

**Doors** (P13, `TafDoors`, `TafPage.Doors.cs`; the iPad's `DoorsList` in Starts when, and `DoorsView.only`): where work reaches
the taf from outside the app, the answer going back the same way. For whoever manages the taf, read with the session
(`GET /v1/tafs/{id}/doors`) when Starts when opens.
- **On Starts when:** a Doors panel, each door with where it stands (tafs cloud's words, else Open, Resting until tomorrow or
  Closed) and Edit; Add a door…; strangers' knocks waiting; and that only paired people can give work.
- **Add a door:** the apps that can still have one (one door of each kind a taf), those that know who's writing first. Email
  is added at once (`POST …/doors`) and its screen opens. WhatsApp's sign-up and a Slack channel's subscription aren't on
  Windows yet: picking one says where it's added.
- **A door's screen:** Open (`PATCH …/doors/{door}`), its address with Copy address for email, its day ("3 of 20 from you
  and paired senders today…", anyone else's). Who's paired, "You" on this person's own key, each with Unpair (`DELETE
  …/keys/{sender}`), and Pair someone (`POST …/keys`, their address or number and a name); or that this door can't tell who
  writes, so everything knocks. Remove door, asked first (`DELETE …/doors/{door}`).
- **Knocks:** by which app, who wrote and about what, their words, attachments not opened, a sender check that failed or a
  door that can't tell; Do it (the person's own words, the message only information), Pair them when the check passed,
  Ignore (`POST …/doors/knocks/{knock}`). A day's line says how many were dropped, with OK. Too many at once is said in
  the app's words.

**Its mail threads** (`DoorCases`, `TafPage.Cases.cs`; tafs cloud's case route, kiff/tafs docs/doors.md "Cases"): a door's
messages kept as threads, one case each, for whoever manages the taf, read once after the doors (`GET /v1/tafs/{id}/cases`).
While tafs cloud keeps no cases, the list is empty and nothing shows.
- **On Activity, above the knocks:** each thread in tafs cloud's order, who wrote and the subject, amber while it waits on the
  owner. tafs cloud marks a knock a case covers with that case (`case`, kiff/tafs `contracts/doors-covered.json`); one on a
  thread drawn here is left out of the knocks, on Activity and on the doors' screens, and any other is shown, so nothing
  shows twice and nothing waiting goes unseen. Until the threads are first asked for, a marked knock waits for them.
  A list that can't be read, or holds one case that doesn't read, keeps the last one and says it wasn't read: a covered
  knock, or a case waiting on the owner, would otherwise vanish unsaid.
- **A thread** opens in their place, with Back (`GET …/cases/{case}`): each message as mail, its text plain and selectable,
  nothing in it a link, attachments only named; the taf's own one-line reason under its label, only when tafs cloud marks it
  as the taf's (`by: "taf"`); why tafs cloud held the draft (the proposal's `concerns`, kiff/tafs
  `contracts/door-case-concerns.json`), each line amber as served, and "Held for a reason this app couldn't read" when one
  can't be read, so Send is never drawn without them; the draft that would go, amber-edged.
- **Its handle** ("Case 12", tafs cloud's `handle`) shows above who wrote. A long thread opens on its newest 20 messages; the
  20 before are read (`GET …/cases/{case}?older=…`) only as the person scrolls up to its top, under one quiet "Loading…" line,
  until the thread is whole. Each message is kept once, by its id.
- **Buttons come only from the case's `actions`**, in their order and words, and only the ones this build knows (Send, Edit,
  Reply myself, Close, Archive, Keep, Undo, Pair, Do it, Connect an app); the app decides nothing from the status or the reason
  (`POST …/cases/{case}/actions`, then everything is read again; one refused because the case moved on shows where it is now).
  - **Send and Reply myself are signed** with this PC's passkey behind one Windows Hello, under tafs cloud's prompt words,
    over the exact bytes sent (`KIFF-Passkey-Assertion`, as a door's signed changes). Send of the draft as drawn carries
    only `text_sha256`, the hash this PC made of the text it showed; Edit opens it in a box and Send then carries the edit
    and its hash; Reply myself, the owner's own words and their hash. A draft whose hash isn't tafs cloud's is never signed:
    the case is read again. An action marked signed, or one this build always signs, is never sent unsigned, nor drawn
    without tafs cloud's prompt.
  - **A PC that doesn't approve** draws the same buttons, and its phone is asked for the same request, as for a door's signed
    changes ([asking the phone](pairing.md)). One that can't ask either draws none of them, nor Edit, and says "This device can't
    approve. Approve on another device signed in to your account."
  - **Do it** asks what to tell the taf, as a knock's, and sends it as `say`; the rest go unsigned as they are.
  - **Connect an app** (`connect_app`, on a writer the taf couldn't answer for want of an app) opens Connect apps and is never
    posted: tafs cloud answers it with 400, as it does Edit. It's drawn only for whoever manages the taf's Cards, as on the
    other apps; without that it isn't drawn and the rest of the case's buttons still are.
- `--page taf-cases` or `taf-case` with `--home` opens the Activity with the threads from `cases-list.json` beside it, or Ben's
  thread open (`door-case.json`) on a PC that signs.

**Its record** (`RecordSection`, `TafPage.Sections.cs`; `GET /v1/tafs/{id}/activity/sections/{cases|unknown}`): where tafs
cloud serves them, a managed taf's Activity is its record, a **Cases** section and an **Unknown senders** section above its runs.
- **Each section:** its title as tafs cloud gives it, then its rows under tafs cloud's day titles (`day_title`), in its order.
- **Each row** says what happened and when, in tafs cloud's words: a case's handle or a knock's title, its subject, its time,
  its line with where it came from (`source_line`), and its link in amber where it has one. The record has no buttons: the
  whole row only opens where its item is, a case's thread on Activity, or the door's screen for a knock, where it's answered.
- **20 at a time:** the next 20 are read as the section's end comes into view, under one quiet "Loading…" line; rows are kept
  once by id, the newest kept. A page that can't be read says why with Try again and keeps what was shown. A section tafs
  cloud doesn't serve yet (404), or one with no rows, isn't drawn.
- **Nothing twice:** once a section is served with rows, its cases and knocks are listed there only, and the threads and
  knocks above step aside (an open case's thread still shows).
- `--page taf-record` with `--home` opens that Activity with both sections from `taf-sections-cases.json` and
  `taf-sections-unknown.json` beside it (`tests/fixtures/taf-record`); with neither, nothing is served, as tafs cloud's 404.

**Remove for good** (`TafRemoval`, ported from the iPad's `removeTaf` and `removalWords`): "Remove for good" (Narrator: "Remove Rae"),
outlined in red, last on Setup as the iPad's (a revoked taf too), for whoever manages the taf as KIFF says, on a PC that signs with its passkey, as Resume (a removal
is the approval key's act, never the device key's); a revoked taf can still be removed.
1. **The confirmation:** "Remove Rae for good?", what always goes (`taf.remove_body`), then what goes with it and what
   stays, in tafs cloud's words (`GET /v1/tafs/{id}/removal`, which ends nothing). Cancel changes nothing.
2. **Signed first,** behind one Windows Hello: this PC's passkey asserts `kiff.request.v1` over `DELETE /v1/tafs/{id}`
   and its empty body, sent as `KIFF-Passkey-Assertion` (read by tafs cloud). Closed or refused:
   "Not removed. Nothing changed.", and nothing is sent.
3. **Its Cards revoked in KIFF** (Home's `card.ids`, `POST /v1/me/mandates/{id}/revoke`), unless it's revoked already;
   one KIFF doesn't revoke is counted and said.
4. **tafs cloud removes it** (`DELETE /v1/tafs/{id}`): done, what went ("Its Cards are revoked in KIFF. Its access to apps
   is removed. Its schedule, chats, run reports, memory and key are deleted, and the name Rae is free."), then Home is
   read again and the Overview opens; not finished, which steps are left, tried again on each refresh; not answered,
   why, and that it finishes on the next refresh if it began. A sign-out at any point ends it quietly.

**Not yet:**
- **The revision as If-None-Match:** the server's ETag is the quoted form of `revision`; each read is whole for now. Its
  days are titled as sent, in 12 semibold, not in the sample's capitals. Pull to refresh has no Windows gesture yet.
- **Chat's other items:** held calls in the thread and the Needs you pill, what became of an approved call, a door's
  knocks, a setting handed to Coach, a run stopped at its cap, opening a sent file full size
  (it's named only, until its bytes are read), and a connected tool's title
  in its steps ("Asking KIFF: Create refund…", from planque's grants). The taf's words are drawn as written, not as
  Markdown, as Coach's are.
- **What acts in Setup:** a connected app's sheet, the + to connect one, Improve in Coach, Change the workflow with Coach, Starts when and Results go
  to. They need Coach, signing or sign-in, and whether the person manages the taf. The
  sample's Forget and Pause change its page only.
- **The real Revoke:** `POST /v1/me/mandates/{id}/revoke` for each of its Cards, shown only to whoever KIFF says manages
  the taf, and Stopped only once KIFF has revoked them all (`card.revoke_failed` otherwise). How it's signed, and
  whether a view-only session may send it, is settled in its own PR with the security review. Today's Revoke reaches
  nothing, so it's shown on the sample's Card tab only, never on a real taf's.
- **The rest:** the head's second line (the version); held calls, Card-unit exceptions, its work and its runs
  at the top of the Activity; a line's receipt.

## Sharing a taf (P32, `Shares`, `TafPage.Share.cs`)

As the iPad's `ShareTafSheet`: **Share** in the taf's head, for whoever manages it (KIFF's `manage`) on a PC whose own
passkey approves.
- **The reads:** the account's groups and people (as People & groups), and who uses it now (`GET
  /v1/agents/{agent}/grants`: each a group or one person). One that fails says "People and groups couldn't be read." with why.
- **Step 1 of 2, "Who uses Refunds?":** GROUPS, each with its people ("Maria (manager), Ana", or "No one yet"), then ONE
  PERSON, each one chosen or not, and "Choose someone on the account." Next once something changed.
- **Step 2 of 2, "Who gets Refunds"** ("Refunds won't be shared" when no one): what it means, in the app's words, as the
  iPad's `consequences`: each person's own chats and notes when it's shared at all; who uses it ("Support uses Refunds:
  Maria (manager), Ana.", "Everyone uses…" for KIFF's default group); who stops ("Luis stops using Refunds. Their chats
  stay theirs."). Share, or Back to step 1 with what's chosen kept.
- **Share:** each new share is an approval at KIFF (`POST …/grants` with `{"group"}` or `{"subject"}`), so this PC's
  passkey approves exactly that request behind Windows Hello (`KIFF-Passkey-Assertion`). Then each one taken away
  (`DELETE …/grants?group=` or `?subject=`, with no body) is signed by this session's TPM key (`KIFF-Device-Signature`).
  With nothing new to share, one Windows Hello names the change first ("Share Refunds"). Windows Hello closed says
  nothing; a refusal says "Share Refunds didn't go through." with KIFF's reason, in the sheet. New shares go first, then
  removals, as the iPad's: one that fails midway leaves the earlier ones done, and the next read shows where it stands.
  A share that names no group and no person (or both) is never signed or sent.
  **On a PC that doesn't approve,** only taking a share away is done here: the sheet's own Share is the person's yes where there's no
  Windows Hello, then the TPM key signs; a new share is an approval, and isn't sent from it.
- **Who uses it,** under the taf's name, for anyone signed in, as the iPad's `ShareLine`: "Sharing…" while KIFF is read,
  then "Shared with Support and ana@acme.com", "Shared with everyone" for KIFF's default group alone, or "Not shared". The
  person reading it is never named (KIFF's `you`, else their email), so a taf only they use is "Not shared". A read that
  fails, any of the three (groups, people, shares), shows nothing rather than something untrue. Read again after Share.

## Photos and files on a message (P5, `FilePrep`, `Attachments`, `TafPage.Attach.cs`)

As the iPad's `AttachViews` and docs/attachments.md, in a taf's chat:
- **The paperclip** beside the box picks up to five files a message: photos (JPEG, PNG, GIF, WebP, HEIC, BMP, TIFF), PDF,
  text, CSV, Markdown, Word and Excel. A kind tafs doesn't take, or one over its limit (images 10 MB, PDF 25 MB, the
  rest 2 MB), is refused in the tray with why, and never goes up.
- **Every image is redrawn on this PC** as a JPEG: turned the way it was taken, its long edge at most 2,576, drawn on
  white, by a new encoder, so only its pixels go: no location, camera or other metadata. Named for it, as .jpg.
- **Each file goes up as soon as it's picked:** declared to tafs cloud (`POST /v1/tafs/{id}/attachments`,
  `{media_type, name, size, sha256}`), then its bytes straight to storage through the link it answers (https only,
  `KiffHttp.UploadAsync`), on its own client: no session ever goes with them.
- **The tray** above the box shows each: Uploading, Ready, or why in red, with Remove. **A message never goes without a file
  that's in it** (`PickedFiles.HoldsSend`): Send, Retry and Try again wait while one is going up, and while one couldn't,
  until it's up or taken away. One that didn't go up keeps its bytes: Retry sends it up again, and so does the network coming back, by itself. Send
  takes the ready ones (`{text, attachments: [ids]}`, words or files or both) out of the tray as the message leaves
  (`PickedFiles.Take`), so a chat opened again meanwhile never sends them twice; not taken by tafs cloud, they're back.
- **A sent file** opens again on a tap: tafs cloud's one-minute link (`GET …/attachments/{att}`, https only), downloaded
  with no session into `%TEMP%	afsttachments` under its own name only, opened in Windows' app for its kind. The folder
  goes at every sign-out.
- Coach mode's paperclip comes next.

