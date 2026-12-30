# Connect apps

Connect apps as drawn (tafs' `design/connect-apps-mockup`): three tabs, one row for each app, and an app's own page beside the
list. It draws tafs cloud's words and counts nothing. The core is `ConnectAppsScreen`, `AppPage`, `BrowserPages` and `ConnectWays`
(`Tafs.Core/Connections`); the app's pages only draw it.

## The page (`ConnectAppsPage`)

- **Three tabs, one thing in each** (`ConnectTab`): **Apps**, what the tafs use; **Browsers**, where they browse; **All**, both. The line under
  the page's name says what the tab holds.
- **Add,** at the top: Connect an app, which goes to the apps with the search ready to type in; and Pair a Chrome, which opens Account › Chrome,
  only where planque lists the account's Chromes.
- **A page beside the list** where both fit (`ConnectLayout.ListBeside`): the list has a third of the width, 340 to 460, and the page at least 520. The
  first of theirs is open by itself, and the open one's row is marked. Narrower, one stands at a time: the list, or the page that the person opened, with its Back.
  Nothing opens by itself there.
- **A row** (`AppPage.RowLine`) is one thing to press: the logo or the name's letter, the name, and one line. The line says who needs their person, in tafs cloud's
  words (`needs`) and in red; else who uses it; else how it connects, or tafs cloud's words for an app to set up. It has no button and no status of its own.
- **Yours, then Discover** (`ConnectAppsScreen.Split`). An app under Yours isn't under Discover in another catalog form: the forms match by the entry's last part
  without its version, and by vendor, folded.
- **Not listed? Ask Coach** shows with `by_key`. An app with no `entry` is left out, never the list.
- **Browsers** (`ShowBrowsers`): each paired Chrome with the tafs that use it, and the cloud browser once a taf opens a site in it, with a site that needs
  its person first, else how many sites. What they don't have yet stands under Add: the cloud browser, which Coach sets a taf up in, with tafs cloud's reason
  and no button where this account can't have it (`available: false`); and a first Chrome.

- **tafs cloud's list** (as the iPad's `loadConnectApps`): `GET /v1/connect/apps`, as the session, with this PC's signed
  grants read (`Planque-Device-Signature`, as Setup sends it). A spinner until it's read; if it can't be, "The apps couldn't
  be read." and why, in red under the search.
  - **Search apps:** read again as the person types, 0.3 s after the last key, at once when emptied (`?q=`). Only the
    newest search replaces the list.
  - **More apps** (`next_cursor`): the same search's next page from its catalog (`provider`, `cursor`), with a fresh signed
    grants read as the iPad's `loadMoreConnectApps` sends (planque takes each once; with it, the page's apps say which tafs
    need them by their Cards too, and which connections were made under a taf that doesn't), added under the list; "Loading…" meanwhile; "More apps couldn't be listed:" and why if it fails.
  - **One row per app** (tafs cloud's `app`, `route` and `routes`; `ConnectAppsScreen.Merged`, as the iPhone's
    `ConnectApps.merged`): when planque lists two routes to one app (our own registered app and the managed sign-in), tafs
    cloud sends one row, whose fields are the chosen route's, so Connect starts that route. A later page can bring an app
    again, by another route: its row takes the earlier one's place, unless the earlier row is the person's own (connected,
    signed in, or to sign in again) and the later one isn't, so a connection already made keeps its row. Either way the row
    keeps every route both pages listed. The apps new to the list go under it. A row from a tafs cloud before it is keyed
    by its `entry`.
  - **The logos,** 24 across beside the name, only from tafs cloud's own `/v1/logos/` with a 32-character hex key, fetched
    as images with no token.
  - For a screenshot, `--home` with `--page connect-apps` reads `connect-apps.json` beside the Home file, and planque's Chromes from `chromes.json`;
    `connect-browsers` opens the Browsers tab, `connect-connections` the first app of theirs, `connect-new` the first that nobody has connected.

## A browser's page (`BrowserPage`)

- **A paired Chrome:** the day it was paired (`paired_at`), its tafs with the sites of each, and Remove access on each for whoever manages the taf's Card; then
  Pair another Chrome and Unpair, asked first with what it ends.
- **The cloud browser:** each site once (`cloud_sites`; from a tafs cloud before them, the saved sign-ins, `BrowserPages.Sites`), with the taf whose sign-in there has
  something to say under it: its health, why, and that taf's own Sign in again where tafs cloud says that it asks for one. Then each taf's browser once, with Watch.
- Account › Chrome's own Pair a Chrome says where to pair it: tafs on the phone, Account › Chrome › Pair a Chrome
  (`chrome.pair_on_phone`, `PlanqueChromes.PairLine`), since the extension trusts only the phone's approval key. Until
  those words are shared, it says this PC can't approve, as before.
- Account › Chrome also draws **Pictures of pages** once its words are pinned (`PlanqueChromes.Lines`: all six of
  `chrome.pictures_*`, never half a section) and a Chrome is paired. On the person's own Chrome (`yours`), its switch
  (`keep_pictures`) only goes off here: `{"keep": false}` to `…/chromes/{chrome}/pictures`. An off switch is greyed, with
  why (`GreyedReason`): an admin's off for every Chrome, else where it turns on again (`chrome.pictures_on_from_phone`,
  once shared). An admin (`account.settings`) gets **Turn off for every Chrome**, asked first in place, which sends
  `{"off": true}` to `…/chromes/pictures`. While planque still deletes kept pictures (`deleting`), it says so. Turning
  pictures on is the phone's. Both offs are planque's safe routes (planque#915), signed by this PC's device key, with no
  window (`ChromesDialog.cs`, `Tafs.Core/Kiff/PlanqueChromes.cs`).

## planque's live sign-in view (`SiteSignIn`, `SiteSignInSheet`, `MainWindow.SiteSignIn.cs`)

Sign in again on a saved sign-in, from Connect apps or Needs you, as the iPad's `openSiteSignIn`:
- **Asked for fresh each time** as this device: `POST https://planque.kiff.dev/v1/accounts/{tenant}/grants/{grant}/sign-in`
  with `{}`, signed with `Planque-Device-Signature` by the TPM key, which asks no one. KIFF's token doesn't go with it.
- **planque answers** `{view, expires, words}`: a one-time page. A view that isn't written as an address (a space, an
  angle bracket, a stray `%`: the contract's `<one-time token>` placeholder is one), off planque's https origin, or outside
  `/browser/view/`, isn't opened and reads as planque down. A refusal is planque's `words` when it sends them, else the
  plain line by status (planque's `error` is for the log).
- **The sheet** covers the window: Close, planque's words, then the page. Close is the only way out; it reads Home and
  Connect apps again for the sign-in's health and sends nothing to planque.
- **The web view** (WebView2, the app's only one) runs in private, in a folder made for this view and deleted once its
  browser has exited after Close (any left behind, as when the app quit first, go with the next view), so nothing of the
  sign-in stays on this PC. The page may go only to planque's own https origin, checked before each
  navigation, redirects and frames included; pop-ups, downloads, permissions, other apps' links and browser sign-in boxes
  are refused. No script is added and nothing of the app is offered to the page.
- Without the WebView2 Runtime, or when its web view can't start, it says so under the row. On a PC planque doesn't know
  yet, it says to start connected tools here first.

## Watch a hosted run (`RunWatch`, `RunWatchSheet`, `MainWindow.RunWatch.cs`)

Watch, on a saved sign-in's row, as the Mac's `RunWatchSheet`: the cloud browser's page, as pictures, while a taf works in it.
- **Asked for fresh each time** as this device: `POST https://planque.kiff.dev/v1/accounts/{tenant}/grants/{grant}/watch`
  with `{}`, signed as Sign in again's is (inside the approval window with a passkey, else by the TPM key). KIFF's token
  never goes to planque.
- **planque answers** `{watch, words}`. A link that isn't planque's own `/browser/watch/{token}` (one token, on planque's
  https origin, no query or fragment) is never asked and reads as planque down.
- **Each look** is `GET {watch}/frame`, unsigned, with no cookies, no redirects and no cache: a JPEG of at most 300 KB with
  the step in `Watch-Step` (base64 UTF-8, read as `BrowserWays.Shown`) and its time in `Watch-At`; a bigger picture, or
  one that isn't a JPEG, isn't drawn. planque's held, idle and ended answers say so; 404 is ended.
- **Every 1.5 s**, and only while tafs is in front: behind another window the sheet is covered and nothing is fetched.
  Three failed looks in a row say why, with Try again; ended offers Watch again. The window is kept out of screen
  capture while the sheet is open. Done or Escape closes it.

## An app's page (`AppPage`, `AppConnectionsPage`)

- **The account's connections** are read with the list: planque's grants, signed by this device as Setup's read is
  (`Planque-Device-Signature`), never with KIFF's token. An app's are those whose `entry` is one of the app's routes', or a grant tafs
  cloud names for it or for one of its routes, and not ended (`disconnected`, `failed`): a connection made through the
  route not chosen is listed too, and can be ended.
- **Which rows open it** (`AppPage.Has`): an app of theirs, signed in or out, one that somebody began, and one this PC holds a connection of, such as a sign-in kept
  after its card was declined. Any other row opens the way to connect it.
- **Under the name:** who needs their person, else how many tafs use it, each once (`AppPage.Head`).
- **Its rows** (`AppPage.Rows`): tafs cloud's own (`connections`, `unfinished`) where it sent them, else worked out from planque's connections as this PC read them.
  Each connection stands once, so each can be ended:
  - a taf over its own connections, those that need their person first: the account, where it stands with the day it was made (`since`), and beside it what this
    person can do;
  - **Not finished:** the taf it was for and planque's words for where it stands, with Go on and Remove;
  - **From removed tafs:** connections whose agent tafs cloud names in `removed_tafs`, with the removed taf's name as
    planque keeps it, and "Kept: Chargebacks' Card uses it" where tafs cloud says a live Card uses it;
  - **Other connections:** those no taf here can name, never claimed as removed.
- **What a row offers** (`AppPage.Acts`): Sign in again only where tafs cloud says that this person is needed (`needs_you`), and Remove access on every row, signed out or
  not: leaving an app never needs a sign-in. A key that works has Replace the key. Nothing for somebody who doesn't manage the taf's Card. On a PC that can't
  approve, the row says that signing in is done on the phone.
- **At the end, once:** how its tafs connect and who keeps the sign-in or the key, in tafs cloud's words (`route.holder_words`, `AppPage.Ways`); then Connect for another
  taf, where a taf can have it. This PC never works out who keeps it.
- Without this PC's read: "Start from Connected apps on this Windows PC first."
- **The other tafs whose Card draws on a connection's tools** (the iPad's `alsoOnCards`, `tafsUsing`), from Home's Cards
  (`card.tools` and each rule's action, `HomeTaf.CardDraws`): "Also on Ana's Card", or "Also on the Cards of Ana and Bo",
  under the connection's account. Its tools are planque's `tools`, else the request's tafs' tools (not Setup's reads). The taf
  it was made for, a revoked one, and one that never had a Card (Home's `card.issued` false, `HomeTaf.Issued`), are left
  out (`AppConnections.AlsoStops`). Remove access's question and its Windows
  Hello name them too ("…It also stops Ana."), as the iPad's `DisconnectWords`.
- **Ending one,** for whoever manages Cards (KIFF's `cards.manage`):
  - **Remove access** asks first, naming the taf it ends ("Remove access to Stripe for Rae?") and what stops and stays
    (a key's own line for a key); **Cancel** for a sign-in that waits ("Cancel the sign-in to Stripe?", Keep waiting), and
    **Cancel the request** for a request nobody answered;
  - then Windows Hello in the question's words, then planque's `DELETE /v1/accounts/{tenant}/grants/{id}`, signed by this
    device (`AppConnections.EndAsync`). Closed: "Not done: it wasn't confirmed.", and nothing is sent. Refused: "Access not
    removed." and why. A sign-out meanwhile sends nothing more;
  - then the connections and the list are read again.
- **Fixing one,** for whoever manages Cards, under its lines (not while its sign-in waits or its request is unanswered):
  - **Sign in again** opens the connecting sheet over the connection, titled "Sign in again · Gmail": the grant read now,
    in planque's words and KIFF's for its profile, so nothing added since is approved unseen (the iPad goes straight to Face
    ID; a re-approval that adds tools is always shown first). Then the same approval as connecting: Windows Hello, planque's
    approve in KIFF's window, the vendor's own page, planque's confirm (`ConnectFlow.ApproveAsync`, `again`). A connected one
    is signed in again in place: planque keeps the sign-in in use until this PC confirms the new one. Where planque says
    `reconnect: fresh`, it's a new sign-in instead (`…/grants/{id}/connect-fresh`). Before anything is signed, the grant is
    read alone (`GET …/grants/{id}`), and where planque lists what the new sign-in brings back (`fresh_moves`) the person
    reads it, each by its taf's name, then Sign in again or Not now; the yes sends that list's hash (`with_sha256`,
    `FreshSignIn`, by `vectors/fresh-moves.json`). A list never read, or that can't be read, sends nothing; none served goes
    on with no hash; an empty list, which planque never serves, and one served that can't be read whole, are stopped as unread. Every way in comes through `ConnectFlow.ApproveAsync`, so each holds. Why it didn't go stays on the sheet;
  - **Replace the key,** for a key-based connection, opens the key sheet over it, as connecting does;
  - a provider's connection, connected, says "{vendor} signs in through its connection provider. To sign in again, remove
    access and connect it again." in place of Sign in again (planque can't tell which account a new sign-in there is);
  - connected again, the connections and the list are read again.
- **planque's own ending** (`actions`, `AppConnections.KnownActions`): where planque sent one for a connection, Remove access asks in its words, naming what stops.
- **A connection made under a taf that doesn't need the app** (tafs cloud's `misplaced` on the app, read with this PC's
  grants) says so in amber: "Made for Bookings, which doesn't use Stripe.", so it can be removed.
- **Clear these connections,** under From removed tafs, for whoever manages Cards: only those tafs cloud lists with no live
  Card using them (`AppConnections.ClearPlan`). Asked first ("Clear 2 connections from removed tafs?"), then one Windows Hello
  for all of them, then each one's DELETE. Then how it went: "Cleared 2. Kept 1 for Chargebacks, whose Card uses it.", and
  what couldn't be, to try again.

## The way to connect an app (`ConnectScreenPage`, `ConnectWays`)

- **For, first:** the tafs that can have it, none picked, even with one; and "A new taf", which opens Coach with the app named. No way can be pressed before a taf is picked: a
  connection is for the taf its person picks, never a guess.
- **The way that leads** is tafs cloud's chosen route; **the other ways** are its other `routes`, in its order, each with who keeps the sign-in or the key. One that isn't set up
  for anybody yet is left out; with none at all, tafs cloud's words for it stand alone.
- With no taf that can have it, Coach is asked. On a PC that can't approve, it says that it's done on the phone, and there's no button.

## Connecting an app (P9: `ConnectFlow`, `ApprovalWindow`, `ProfileWords`, `ConnectDialog`, `MainWindow.Connect.cs`)

The iPad's `startConnect`, `ConnectApprovalSheet.signIn` and `connect(grantID:shown:)`, for whoever manages a taf, on a PC that
approves with its own passkey. Anyone else sees Connect dimmed.

- **Starting:** where the route says that its key goes with the person's own login at the vendor (`login`), that's asked first, in one field (`LoginDialog`); a login
  tafs cloud can't take (`login_invalid`) is said on the page, and nothing started. Then `POST /v1/connect/apps/{entry}` with `{"taf", "login"?}` and this PC's grants read proof. A taf that doesn't use the app
  gets tafs cloud's words (`not_needed`); nothing starts. It needs planque set up by this session, as the iPad's.
- **The approval sheet:** "Connect Gmail", the connection's own words as planque keeps them, and KIFF's words for its profile
  (`POST /v1/profiles/words?v=2`, `kiff.words.v2`), each checked: for exactly that profile, and the words their digest names. What KIFF can't
  check shows in amber. Approve with Windows Hello is off until KIFF's words are read.
- **The words' language:** asked as `&lang=<the app's language>` when the app speaks one KIFF writes (its word folders: `fr`,
  `pt-BR`, `zh-Hant`, `sr-Latn`, ...) and not English; English asks with no `lang` (`ProfileWords.AskedLang`, `PathFor`). KIFF's
  words then carry `"lang"` inside them, so `words_sha256` covers it, and the app reads it from KIFF's answer only, never from
  what it asked; a `lang` that isn't text is no words. A 400 to a request with a `lang` is asked again with none, and those
  English words are drawn and signed (`ProfileWords.AskAgainInEnglish`). The app never rebuilds or translates a line.
- **Coach's connect step** (`CoachApproval.AskBody`): the words go to tafs cloud as `words: {profile_sha256, words_sha256}`,
  with `words_lang` when KIFF's words carried a `lang`, and this PC signs planque's approve body only when tafs cloud's
  `kiff_profile` is exactly those fields (`ApproveBodyShown`): tafs cloud puts `words_lang` into `kiff_profile` as sent, so
  Coach's connect step and Connect apps (`ConnectFlow`) both ask in the app's language.
- **Approving** (`ConnectFlow.ApproveAsync`):
  1. The grant is read again, approved only as shown: the same digest (else it's shown again), its digest the hash of what it
     covers, a state an approval moves.
  2. **The approval window:** the open one (`GET /v1/me/window`), else one Windows Hello opens it, this PC's passkey asserting
     `POST /v1/me/window` (`kiff.window.v1`, 5 minutes). The passkey signs the exact body, so its `expires` is set before Hello opens
     (the phones set theirs after the touch, which a passkey can't). A touch with less than a minute of that left
     (`ApprovalWindow.TouchTooLate`) sends nothing and says "That took too long. Try again."
     (`settings.devices.passkey_too_slow`), and the card stays to approve again.
     KIFF ends a window after 5 minutes with no use, with no other cap. The app keeps the window it read or opened
     (`WindowKeeper`): a tap, a key or a scroll in the window renews it (`POST /v1/me/window/{id}/renew`, at most once in
     30 s, taking KIFF's new end), and the screen locking or the PC going to sleep closes it (`…/close`). Both are signed by
     the TPM key (`kiff.request.v1`, empty body). A window KIFF says is gone (404, or 409) is forgotten; offline, it's tried
     again at the next use. Signing out forgets it.
  3. **planque's approve** as a tap: the TPM key signs `planque.request.v2` with the window's id (`t,v2,w,d`), over
     `{"digest", "kiff_profile": {profile_sha256, words_sha256}}`, with `words_lang` in `kiff_profile` only when KIFF's words
     carried a `lang` (English signs none). A window that ended meanwhile (`window_required`) is opened
     again, once.
  4. **The vendor's sign-in** in the browser; planque sends it back through `tafs://planque/signed-in` with a one-use code
     for this account and grant (up to 15 minutes; on a card of Coach's, until its Decline or Not now). Or planque holds a sign-in already and gives the code.
  5. **planque's confirm** with that code, as a tap; connected only once planque's grants say so. The list is read again.
- **A sign-in that gives nothing yet opens by a tap,** with no window and no Windows Hello, where planque's grant says
  `sign_in_tap: true` and only there: the same body goes to `…/grants/{id}/sign-in/open`, then the code to `…/sign-in/confirm`,
  with the person's own session (`KiffHttp.PlanqueSignInAsync`). These two are the only planque calls that carry KIFF's token
  (`PlanqueProof.IsSignInTap`). planque never says it of an app that reaches only picked files: those are named and signed, as
  below, whatever opened the sign-in. The sign-in is held (`listed`): the tools still wait for the person's yes on their taf. Where planque answers 409 `signature_required`, it's signed from step 1,
  or, on a PC that can't sign, says where it's approved. The mark counts only on a request for the sign-in alone (no tool, browser,
  profile or Setup's read in it).
- **On Coach's approval card too** (`ApprovalCard.SignsInHere`): a connection asked for alone has "Sign in to Gmail" where Approve,
  or the phone's button, would stand, on any PC. tafs cloud is asked first, as for Approve, and has to answer `tap: true` for the
  very request shown (`CoachApproval.ApproveAsync` with `ApproveCalls.OnTap`); then planque's two steps
  (`ConnectFlow.AskedByTapAsync`); then the report, unsigned, since nobody signed. Where either wants a signature, nothing is
  opened or reported, and the card asks for it as for any other connection.
- Windows Hello closed, or the sign-in that never came back, changes nothing and says nothing.

**An app that reaches only the files the owner picks** (Google Sheets with `drive.file`, when planque's `PLANQUE_PICKED_FILES`
is on; planque's docs/connections.md "Picked files"; the iPhone's `confirmSignIn` and `changePicked`):
- **What it reaches:** a grant's `picked` (`[{id, title}]`) and a pick waiting for this PC (`picking: {files, by, change?}`), read
  leniently; anything else is none and never fails the grant's read. Its row and its page say "Reaches only: {files}", each
  title without direction marks (the id when none is left), in planque's order.
- **Connecting it:** after the vendor's sign-in, planque's picker page hands back the usual code. Before the confirm, the grant
  is read again; the files picked for this sign-in (`picking` without `change`) are signed under a Windows Hello whose prompt
  says "Let {app} reach only: {files}" (`ConnectCalls.SignPicked`, `ConfirmStepAsync`), then the confirm carries `picked`:
  exactly their ids, each once. Refused, nothing is confirmed. For any other app the confirm is as above. Coach's connect step
  does the same.
- **Choose which files it reaches** (a connected one, for whoever manages Cards; `ConnectFlow.ChangePickedAsync`): KIFF's
  window, then planque's `POST …/grants/{id}/picking` with `{}` as a tap. Its `pick_url` is opened in the browser only when it's
  planque's own page (`/oauth/pick`, same scheme, host and port, no query: `ApprovalWindow.PickLink`); its one-use key is in the
  fragment, so the link is never written anywhere. Done here, once picked (Cancel changes nothing): the grant is read again,
  the files picked (`picking.change`) are signed under a Windows Hello naming them, and `POST …/grants/{id}/picked` replaces the
  grant's files. Nothing picked says "No files were picked. Nothing changed."; until it's signed, the old files stay.

**An app connected by its key** (`needs_key`; `KeySheet`, `KeyDialog`, `ConnectFlow.GiveKeyAsync`; the iPad's `keySheet` and `giveKey`):
- **The sheet is tafs cloud's words** (`GET /v1/connect/grants/{grant}/sheet`, with this PC's grants read proof): its title, its
  host with a lock, its lines, what to paste, the legal line, its Connect, and Details (its lines and the grant's own words).
  KIFF's words for the profile are shown too. A sheet that can't be read shows why, with nothing to paste: the app's own
  fallback lines speak of a phone. A "reads only" line that isn't true of the grant this PC read shows nothing to paste or sign.
- **Paste** reads the clipboard on that click only, then clears it; only the key's last 4 characters are ever shown.
- **Connect:** the grant read again and given its key only as shown, in KIFF's window (one Windows Hello when none is open),
  planque's `POST …/grants/{id}/key` as a tap over `{"digest", "key_sha256", "kiff_profile"}` (`words_lang` as on approving): the key's SHA-256 is signed,
  and the key itself goes only in planque's `Planque-Vendor-Key` header. Connected only once planque says so; then the receipt,
  "connected with …last4", and Done. The key is forgotten with the sheet.

**Not yet:**
- **A failed read's words** show on the page; the iPad shows them in its app-wide error line.

- **On an app's connections:** a connection's last failed call.
