# Connect apps

Connect apps is the iPad's `ConnectAppsView`, at its full width and, in a narrow window, as on a phone. It lists what tafs cloud offers to connect, in its
order and words. The core is `ConnectAppsScreen`; the app's `ConnectAppsPage` only draws it.

- **Browsers**, first, as the Connect apps mockup groups it: "Browsers", its line "Where your tafs browse." (`connect.v2.browsers`,
  `connect.v2.browsers_subtitle`), then one panel with the ways and the sites under their browser (`ConnectAppsPage.ShowBrowsers`).
  It's drawn whenever tafs cloud sends a way or a saved sign-in.
- **The two ways a taf can use websites** (`ways`, the iPad's `BrowserWayRow`; `BrowserWays.Ways`), in Browsers: the cloud browser and the person's Chrome, each with tafs cloud's
  title, its state on this account as a pill when sent, its line and its facts. A way this app doesn't know, or one
  without its title and line, is left out.
  - **The cloud browser not offered** on this account (`available: false`): tafs cloud's `words.reason` under its facts,
    where Connect would be.
  - **No Chrome paired** (`paired: false`): the Chrome way offers **Pair a Chrome**, which opens Account › Chrome. It's offered
    only where Account offers Chrome (planque lists the account's Chromes). When tafs cloud leaves `paired` out (it couldn't
    read the pairing, or is a tafs cloud before it), nothing is offered on a guess.
    Account › Chrome's own Pair a Chrome says where to pair it: tafs on the phone, Account › Chrome › Pair a Chrome
    (`chrome.pair_on_phone`, `PlanqueChromes.PairLine`), since the extension trusts only the phone's approval key. Until
    those words are shared, it says this PC can't approve, as before.
    Account › Chrome also draws **Pictures of pages** once its words are pinned (`PlanqueChromes.Lines`: all six of
    `chrome.pictures_*`, never half a section) and a Chrome is paired. On the person's own Chrome (`yours`), its switch
    (`keep_pictures`) only goes off here: `{"keep": false}` to `…/chromes/{chrome}/pictures`. An off switch is greyed, with
    why (`GreyedReason`): an admin's off for every Chrome, else where it turns on again (`chrome.pictures_on_from_phone`,
    once shared). An admin (`account.settings`) gets **Turn off for every Chrome**, asked first in place, which sends
    `{"off": true}` to `…/chromes/pictures`. While planque still deletes kept pictures (`deleting`), it says so. Turning
    pictures on is the phone's. Both offs are planque's safe routes (planque#915), signed by this PC's device key, with no
    window (`ChromesDialog.cs`, `Tafs.Core/Kiff/PlanqueChromes.cs`).
- **The saved sign-ins** (`saved_sign_ins`, the iPad's `SavedSignInRow`; `BrowserWays.SavedSignIns`,
  `ConnectAppsPage.SavedSignInRow`), set in under the cloud browser's way, each once (`BrowserWays.SignInsAfter`: tafs cloud
  lists only cloud connections' sites, so that's their browser); with no cloud way sent, after the ways, never dropped. Each
  site signed in to on a cloud browser connection, with its
  initials, its health line and who uses it in one line (amber when it needs the person soon, red when it stopped), Why?
  when tafs cloud says why, and Sign in again when tafs cloud offers it, in the accent when the sign-in needs the person.
  Sign in again opens planque's live view (see below). Why it didn't open shows under the row.
  Watch, beside it, opens the run watch (see below).

## planque's live sign-in view (`SiteSignIn`, `SiteSignInSheet`, `MainWindow.SiteSignIn.cs`)

An app that signed a taf out has its own row on Needs you (Home's `reconnects`, asked for with `can=reconnect`), as the iPad's
`ReconnectCard`: its Sign in again, and the brief's, open that taf's own connection, never another taf's on the same app
(`MainWindow.Reconnects.cs`). On a PC that can't approve, that row, the taf's Setup and the app's sheet say what happened and that it's
done on the phone, with no button.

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
- **Yours, then Discover.**
  - Yours holds the person's own apps: connected, signed in, or to sign in again. Discover holds the rest.
  - An app under Yours isn't under Discover in another catalog form (`stripe@3` beside `connector:composio:stripe`).
    The forms match by the entry's last part without its version, and by vendor, folded.
- **The table:** App, How it connects, Whose, Status, with the column names over the first table shown. App gets its room
  first (at least 200); the other three keep 150, 130 and 230, then give way down to 96, 84 and 180 (the iPad's `ConnectColumns`).
- **A narrow window** (the iPad's compact width): where the four columns don't fit at their least (`ConnectAppsScreen.Narrow`),
  each row is the logo, the name and its subtitle, then one line under them (`ConnectRow.Second`, the iPad's `second`): an
  app to set up says tafs cloud's `words`; else tafs cloud's `line`, as sent; else how it connects, whose it is, where it
  stands and who uses it, joined by " · ", in amber for an app to sign in to again. Then the ✓ or Connect, and the ›. No
  column names. The search narrows with the window.
- **The list** is drawn as the reference set's `account.png` measures it: a radius of 26, 20 in, section labels at 17 semibold.
- **A row:**
  - **App:** the name (`name`, else `title`) on one line, soft for an app to set up, the subtitle under it.
  - **How it connects:** `method` where sent, else `how`.
  - **Whose:** tafs cloud's `whose`, as sent.
  - **Status:** Connected in green, or Sign in again in amber. The words wrap, never cut. Under it, "Used by …" from `used_by`, for the person's
    own apps only, joined with CLDR's "and" list for the language (`Lists.And`, as the iPad's ListFormatter).
  - **At the end:** a ✓, or Connect / Sign in again as wide as its words. With words in the Status cell (Sign in again, or
    what to set up), the button goes under them instead (`ConnectAppsScreen.ButtonUnder`): side by side, a button as wide
    as "Ask Coach" left the words no room and cut them.
  - **Sign in again** starts nothing by itself: it opens the app's connections (`AppConnections.OpensToSignIn`), the signed-out ones
    first, each with its taf and its own Sign in again, on a PC that can't approve too, which says there that it's done on the phone.
  - `needs_setup` shows tafs cloud's `words` and no button.
- **"Apps connect for a taf. Make one first"** heads Discover, in 13 dim, while no taf can have an app (this PC reads
  no tafs yet), as the iPad says it (`SaysMakeATaf`). It's why Connect is dimmed.
- **Not listed? Ask Coach** shows with `by_key`, in the accent. The sample sends no `used_by`, as the iPad's
  (the reference set's `connect-apps.png`). **Reading:** an app with no `entry` is left out, never the list.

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
  - `--home` with `--page connect-apps` reads `connect-apps.json` beside the Home file. tafs cloud has no contract for this
    read yet; the tests use answers shaped as the iPad's decoder.

## An app's connections (`AppConnections`, `AppConnectionsPage`)

The iPad's `AppConnectionsView` and its model (`refreshConnections`, `connectionGroups`, `clearPlan`, `disconnect`).

- **The account's connections** are read with the list: planque's grants, signed by this device as Setup's read is
  (`Planque-Device-Signature`), never with KIFF's token. An app's are those whose `entry` is one of the app's routes', or a grant tafs
  cloud names for it or for one of its routes, and not ended (`disconnected`, `failed`): a connection made through the
  route not chosen is listed too, and can be ended.
- **Which rows open them** (`AppConnections.Opens`, as Android's and the iPad's `opensConnections`): a
  connected app always does, and so does one this PC holds a connection to that isn't connected, such as a sign-in kept
  after its card was declined (planque's `listed`), so it can be ended. `connected` keeps its meaning. Such a row ends in a ›
  named "Your Stripe connections"; it opens in the same place, with ‹ Back.
- **The page,** "Your Stripe connections":
  - a section per taf each was made for, by its agent in KIFF, those needing attention (a sign-in that waits, or to sign
    in again) first, then by name; each connection with planque's name for it (else the app's) and planque's status words,
    or "Waiting for the sign-in at Stripe";
  - **From removed tafs:** connections whose agent tafs cloud names in `removed_tafs`, with the removed taf's name as
    planque keeps it, and "Kept: Chargebacks' Card uses it" where tafs cloud says a live Card uses it;
  - **Other connections:** those no taf here can name, never claimed as removed;
  - for whoever manages Cards, "Removing access takes its tools from that taf only…" under them;
  - without this PC's read: "Start from Connected apps on this Windows PC first."
- **The other tafs whose Card draws on a connection's tools** (the iPad's `alsoOnCards`, `tafsUsing`), from Home's Cards
  (`card.tools` and each rule's action, `HomeTaf.CardDraws`): "Also on Ana's Card", or "Also on the Cards of Ana and Bo",
  under the connection's name. Its tools are planque's `tools`, else the request's tafs' tools (not Setup's reads). The taf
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
    `reconnect: fresh`, it's a new sign-in instead (`…/grants/{id}/connect-fresh`, the same body). Why it didn't go stays on
    the sheet;
  - **Replace the key,** for a key-based connection, opens the key sheet over it, as connecting does;
  - a provider's connection, connected, says "{vendor} signs in through its connection provider. To sign in again, remove
    access and connect it again." in place of Sign in again (planque can't tell which account a new sign-in there is);
  - connected again, the connections and the list are read again.
- **A connection's page,** as the iPad's `ConnectionDetailView`: where planque sends a connection's actions (`actions`,
  the iPad's `rowFromPlanque`), its row is planque's (its name, "Used by …", its health in planque's words, amber when not
  ok, and the misplaced line) with a chevron, and opens its page: the health, Used by, and for whoever manages Cards
  planque's known actions in its words and order (`AppConnections.KnownActions`: Sign in again by approve or by a key;
  Remove and Remove unfinished by delete; any other left out). Remove asks first in planque's words, naming what stops
  (`stops`), then Windows Hello in the same words and planque's DELETE; removed, it's back to the app's connections, read
  again. Sign in again is the sheet above; by a key, the key sheet. Back returns to the app's connections.
- **A connection made under a taf that doesn't need the app** (tafs cloud's `misplaced` on the app, read with this PC's
  grants) says so in amber: "Made for Bookings, which doesn't use Stripe.", so it can be removed.
- **Who keeps a connection's sign-in or key** (2.8, custody served), as the iPad's `holderLine`: tafs cloud's
  `connections[].route.holder_words` on the app ("Composio holds it", "tafs keeps it encrypted"), read with this PC's grants,
  by grant (`ConnectApp.Holders`, `AppConnections.Holder`). It's drawn under the connection's name, before its status or
  health, on both rows, made visible (no direction characters, controls as spaces). A connection tafs cloud names nobody
  for says nothing: this PC never works out who keeps it.
- **Clear these connections,** under From removed tafs, for whoever manages Cards: only those tafs cloud lists with no live
  Card using them (`AppConnections.ClearPlan`). Asked first ("Clear 2 connections from removed tafs?"), then one Windows Hello
  for all of them, then each one's DELETE. Then how it went: "Cleared 2. Kept 1 for Chargebacks, whose Card uses it.", and
  what couldn't be, to try again.
- `--page connect-connections` with `--home` opens the first app with connections, from a `planque-grants.json` beside the
  contract; there, ending one says it wasn't confirmed.

## Connecting an app (P9: `ConnectFlow`, `ApprovalWindow`, `ProfileWords`, `ConnectDialog`, `MainWindow.Connect.cs`)

The iPad's `startConnect`, `ConnectApprovalSheet.signIn` and `connect(grantID:shown:)`, for whoever manages a taf, on a PC that
approves with its own passkey. Anyone else sees Connect dimmed.

- **Which taf is this for?** Among the tafs tafs cloud says need the app (`needed_by`), else every taf the person manages;
  asked only when there's more than one.
- **Starting:** `POST /v1/connect/apps/{entry}` with `{"taf"}` and this PC's grants read proof. A taf that doesn't use the app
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
