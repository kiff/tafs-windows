# The Record

The iPad's Record (`RecordView`, `RecordRow`), on Windows: everything the tafs did, were refused, or
asked, newest first, by day. The reference set's `record.png` is what it's matched
against. What it says is in `Tafs.Core.Record` (`RecordScreen`), tested in the `record` part.
`RecordPage` places it.

## The screen

- **The title** at 34 bold, and the lead under it: "Everything your tafs did, were refused, or asked
  you. Newest first."
- **The tafs' chips:** All tafs, then each taf with its colour's dot, the one started last first, as
  the iPad lists them. On a narrow window the row scrolls sideways.
- **The filters' chips,** by the iPad's rules (`RecordFilter.keeps`):
  - All;
  - Money moved: an amount that went, done or approved;
  - Stopped: refused, not done or revoked;
  - Waiting: held, sending, handed to you or unknown.
  A taf's start shows under All only.
- **The chips:** 13 in a capsule, on the panel with a line around. The chosen one inverts: the ink's
  fill with the ground's colour on it. They have their own template, so pointing at the chosen one never
  washes its colours out.
- **Each day:** its eyebrow, "TODAY · NOV 15", "YESTERDAY · NOV 14", else the weekday and date, 11 medium
  monospaced, in capitals by the language's own rules. Then its lines.
- **Each line,** on a panel with corners of 14:
  - the status dot: green done, approved or started; amber held, sending, handed to you or unknown; red refused, not
    done or revoked. Those are tafs cloud's kinds (`done`, `approved`, `held`, `refused`, `not_done`,
    `sending`, `unknown`) and KIFF's `revoked`. Any other value reads as unknown, so it waits under
    Waiting rather than passing as done (`EntryKinds.Parse`);
  - the taf's dot and "Chargebacks · Accept dispute on #3342" in 14 semibold;
  - the time, "00:17", 12 monospaced, 24-hour, this PC's;
  - the detail in 13 soft: "€35, within the Card", the rule that held it, or "Card issued by You".
- **With nothing to show:** "Nothing yet." for the whole Record, and "Nothing here." once it's narrowed.

## Where the lines come from

Signed in, the lines are KIFF's activity (`KiffActivity`), read with each refresh of Home's list, as
the iPad's `refresh` does:

- **The read:** `GET /v1/me/activity?limit=100` on KIFF, as the session (`KIFFClient.activity`). It's
  read as strictly as the iPad's decoder (`ActivityCall`): every field it requires, in its shape, and any
  other absent, null or of its shape; times in ISO 8601 with their offset. One call it can't read fails
  the whole read, and a read that fails leaves the Record as it was. One that lands after another
  sign-in is dropped. A sign-out empties it.
- **Whose calls:** only those of a taf on Home's list, matched by the taf's agent in KIFF
  (`kiff_agent`), in KIFF's order (`KIFFMapping.record`).
- **What KIFF decided:** allowed; held for the person ("Waiting for you"); anything else refused, in
  KIFF's words when it has them ("Not sent · over the €200.00 limit for one refund").
- **What the tool did,** for an allowed call (`KIFFMapping.executed`), kept apart from the decision: done
  only when the tool said so ("Done, within its Card", "Approved by you, then done"); refused by the tool,
  saying it still counts against the Card when it moved money or another unit; not sent, sending, answer
  lost, or not recorded. A status this app doesn't know reads as not recorded, never done. A connection
  that refused it before sending says so.
- **Handed to you** (`held_for_person`): the connection held the call's send and handed it to the
  person, who sends it from planque's view exactly as held, or not. It reads in KIFF's own line
  ("Allowed by its Card, and handed to you: its send waits for you to send it from its view, or
  not"), else "Waiting for you", amber under Waiting. Nothing is sent yet, so it never says "sent":
  with an answer or a receipt it's "within its Card · nothing sent yet", and its receipt's head is
  "Held for you" with KIFF's line as the Outcome. It's allowed within its Card, never held by it
  (`EntryKind.Handed`, not `Held`). A status this app doesn't know still reads as not recorded.
- **The title:** the tool's title from KIFF, else the action in words, then its amount: "Refund a payment
  · €150" (`titleWithAmount`). Money is written as the app writes it everywhere; another unit as KIFF
  wrote it ("3 seats"); a value that isn't a number, or can't be written as the money it is (more than
  18 decimals, or more minor units than a whole number holds), none: never a crash on KIFF's answer. Money moved counts it.
- **The detail,** once there's an answer or a receipt: who decided and what became of it, "approved by
  you · done", "refused by an admin · nothing sent" (`decidedLine`, `resultLine`). Otherwise what the tool
  did.

For a screenshot, `--home` reads `kiff-activity.json` beside the Home file, if there is one, in place
of KIFF. With neither, the Record is empty; `--sample` shows the reference set's Record in every
shipped language: what the five sample tafs did today, the two held calls, and each taf started with its
Card. The sample's words are the shared sample words.

## Search and cases (`RecordSearch`)

As the iPad's `RecordSearchBox`, `RecordResults`, `RecordHitRow` and `RecordCaseSheet`, across the person's tafs, from
tafs cloud (`GET /v1/record?q=`, kiff/tafs `docs/api.md`): tafs cloud finds, words and decides; the app sends what's
typed or tapped.
- **The box,** under the lead, only signed in: tafs cloud's words as its placeholder (`hint`, read once with an empty
  search), else "Search by order, invoice, amount or action". What's typed is searched 400 ms after the last key, so a
  word typed letter by letter is one search; Enter searches at once; words already searched aren't searched again; an
  emptied box shows the Record again.
- **The results,** in place of the Record's chips and days while there's a search: tafs cloud's groups under their titles
  (or every entry as one, when it sends none), each call under its taf's name, in capitals, as its Activity draws it: its
  dot, what it was, the words under it, any money, its time. Nothing found says so in tafs cloud's words (`none_words`).
  More reads the next page; a cursor tafs cloud refuses (409, a call made since) searches again from the top. At the end,
  tafs cloud's words (`end_words`).
- **A case** (`GET /v1/record/cases/{about}`): a call's "Order 42 ›" opens every call about the same thing, oldest first,
  with the step that didn't go through first, in red, in tafs cloud's words. The Record never sends anything again itself.
- **A session change** clears the search, what was typed and found; an answer, a hint or a case that lands after it
  (read as another session than the one now) is dropped, and an open case closes.
- For a screenshot, `--page record-search` with `--home` opens the Record with "42" searched, answered from a
  `record-search.json` beside the Home file (a case from `record-case.json`).

## Export receipts (`ReceiptsExport`)

As the iPad's `ExportReceiptsRow` and `exportReceipts`, for an accountant, under the Record's lead, only for someone who
sees every taf's Record (every taf on Home managed by them, as KIFF says; tafs cloud still decides, 403):
- **Export receipts** opens the ranges: the last 7, 30 or 90 days, today among them (`GET /v1/record/receipts?from=&to=`,
  92 days at most). One exports them, "Preparing receipts…" meanwhile.
- **Two files**, `receipts-{from}-to-{to}.json` and `.csv`, shared through Windows' share sheet: the JSON is tafs
  cloud's answer byte for byte, so KIFF's receipts are exactly as issued, never re-encoded; the CSV as tafs cloud wrote
  it. How many calls have no receipt yet is said under the row. They're written under the temporary folder, replaced at
  each export and removed at every session change, as Export my chats' are.
- **Its names** come from the range this PC asked for (`YYYY-MM-DD`), never from the answer, so a file is only ever
  written inside its folder. The JSON is read as bytes (`KiffHttp.GetBytesAsync`), never decoded and encoded again.
- **A session change** drops an export still on its way (no file, no share sheet) and clears what the row said.
- Not exported: "They couldn't be exported." and why, in red, in the app's or tafs cloud's words, never Windows'.
- For a screenshot, `--home` shows the row, answered from a `receipts-export.json` beside the Home file.

## A line's sheet

A tap on a line opens its sheet (`ReceiptSheet`), as the iPad's `ReceiptView`; Narrator reads the line
as one, with "Shows the receipt". In `Tafs.Core.Record` (`Receipt`):

- **The head:** the dot and who answered it ("Approved once by an admin"), else what became of it
  ("Done within the Card"), then the title with its amount at 30 bold.
- **The facts:** Taf; When, with seconds; Outcome ("Done. €150 moved.", "Not sent. Its Card refused
  it."); Why, in KIFF's words when it said; Decided by ("You, approving once", "An admin, signed on iPad",
  "KIFF, against the Card", or "The Card" for the sample's lines).
- **KIFF's receipt,** for a line that has one: `GET /v1/receipts/{trace_id}` on KIFF, as the session,
  kept as KIFF wrote it. Its chain (`causal_chain`) is taken as written, never decoded and written again
  (`RawJson`, as the iPad's `RawJSON`), since that's what KIFF signed.
  - **Checked on this PC** (`ReceiptCheck`, as iOS's and Android's): the signed digest is
    keccak256(ascii(sha256hex(causal_chain))), and the signer recovered from the 65-byte secp256k1
    signature must be the one the receipt declares and KIFF's (`ReceiptCheck.KiffSigner`, one key for
    every account; a rotation ships in a new build first). A receipt that doesn't read, or writes a key
    twice at its top or in its attestation, isn't one KIFF wrote. Keccak-256 and the key's recovery are
    BouncyCastle's (`BouncyCastle.Cryptography`, pinned to 2.5.1 with its hash in Tafs.Core's
    `packages.lock.json`, which CI restores locked), the library Android's check uses. While it's read
    and checked: "Checking KIFF's receipt on this Windows PC…".
  - **What happened:** each step KIFF signed, its message (else its kind in words) and its time, on a
    line of dots, drawn only once the receipt checks out here and matches the line
    (`Receipt.ShowsWhatHappened`).
  - **The receipt's panel,** by the check:
    - **Checked:** "KIFF's receipt · checked on this Windows PC" in green, "Signed by KIFF, unchanged
      since.", the decision in the receipt's words and when it was issued ("held → approved once by you ·
      issued …"), **Show the full receipt** (its id and signer shortened, each step with its hash, and
      the signature), and Copy receipt.
    - **Not signed yet:** "KIFF's receipt · not signed yet", KIFF signs within a minute; after ten
      minutes, "If this stays, tell us the receipt id below." with its id.
    - **Doesn't check out:** "KIFF's receipt doesn't check out", "This receipt was changed after KIFF
      signed it, or it wasn't signed by KIFF. Don't rely on this line.", the facts, the full receipt with
      no signer, and Copy.
  - **A line the steps contradict,** once checked, says KIFF's receipt doesn't check out, and why: the decision step
    signed another amount, or the hold was settled with another answer (KIFF writes a refusal "reject").
    Amounts are compared as numbers with their unit, so "150.00" and "150" agree. The iPad compares
    the strings, which would call that a contradiction. One that isn't a number is compared as written.
  - **Not read:** why, and Try again.
- For a screenshot, `--home` reads `kiff-receipt.json` beside the Home file as the receipt.

## The picture before a Chrome step (`ChromeShots`)

The iPad's `ChromeShotView`. A line whose operation a paired Chrome, or planque's hosted browser, acted for lists **See the page before this step** on
its sheet, one per picture planque kept (`GET /v1/accounts/{t}/chromes/screenshots?op={proposal_id}`). Each opens its step's
picture (`…/chromes/screenshots/{step}`) in the sheet's place, with Done back to the receipt.
- **Both reads are planque's safe routes,** signed by this PC's device key; no session token goes. None kept, planque's
  switch off (404), a failed list or no device key to sign with: no link.
- **A picture is shown only if it checks out:** base64url with no padding; a WebP, or, marked `hosted: true` with
  `type: "image/jpeg"`, a JPEG (the hosted browser's covered picture, never taken for the other kind); at most 120 KB; the
  SHA-256 planque kept; the step asked for; and a time it was taken. It's shown with that time and "Kept for 30 days, then
  deleted." Both kinds use the same words: none says which browser took it.
- A 404 says no picture is kept for the step. Anything else, or a picture Windows won't decode, says "The picture
  couldn't be loaded." It's never blank.

## Not yet

- **The tafs' chips are the tafs in the lines.** On the iPad they're the account's tafs, so a taf with no
  line yet still has its chip. They switch when the tafs list arrives.
- **Share** beside Copy on a checked receipt, as the iPad's ShareLink.
- **Open in the taf's chat,** at the sheet's foot on the iPad.
- **From the iPad's Record, still to come:**
  - what happened in tafs itself beside KIFF's calls (its events);
  - answers given on this PC folded in (`withDecisions`);
  - what a call acted on, by its tafs' call refs and KIFF's hash ("payment …QbstR", `onText`);
  - a held call KIFF no longer holds reading "no longer waiting";
  - the vendor's name when its tool refused a call (it says "The app" for now).
- **No contract for KIFF's activity yet.** The tests use answers in the iPad decoder's shape.
- **Search and export**, which the iPad shows when signed in.
- **Reads folded into one line a day,** and the day's "€640 spent" in its eyebrow: both need the real
  lines.
