# Signing this computer in

One signed-out window, as the Mac's: **Sign in with KIFF** in the person's browser (`AppSignIn`, `AppSignInFlow`), and
**Sign in with your phone** ([pairing](pairing.md)), both behind one tick for the terms (`SignedOutPage`). It's the only
place a sign-in starts: Account › Sign in with KIFF, in the sample, leaves the sample and opens it, and so does adding this PC
with a phone while no session is kept (`MainWindow.SignIn`).

## No sign-in without the tick

KIFF records a person's consent from the terms version a sign-in carries, so each way carries the one ticked: the app
token's body takes it (`AppSignIn.Attempt.TokenBody`), and the phone's makes no
claim for a first sign-in with no version (`PairingClaim.MayClaim`). KIFF's device code, a code checked on
KIFF's page, records no consent, so this app has no such way in, and a test
(`No_way_in_goes_round_the_terms_tick`) refuses one coming back.

Both ways take the version from one method, which reads the tick after its last wait (`SignedOutPage.AgreedAsync`). Taking the
tick back, or Cancel, stops the attempt wherever it is: a code isn't sent, and a session KIFF hands over meanwhile is ended,
never kept. Both ways end in the same step (`SessionLanding.KeepAsync`), and a claim already sent is heard to its end.
Adding this PC with the phone rests on the session it was started on: it stops with it (`ForgetSession`), and that's read again as
its own session lands (`PairingClaim.Stands`).

What both ways send and read is in `Tafs.Core/SignIn/DeviceSignIn.cs`: KIFF's address, this PC's key and name (the device key
as standard base64 of SPKI DER, "tafs on Reception", with the name Windows has for the PC, in the person's language, `platform: windows`, `kind: other`,
`"approval": "passkey"` with no approval key, `"key_store": "software"` when the device key isn't in hardware) and the
session's answer, whose token is never printed. Once an account has an approval device, a browser sign-in is **view-only**:
the PC gains approval authority only by [pairing](pairing.md) with a device that can already approve.

## Signed out, the whole window (`SignedOut`, `SignedOutPage`)

The approved mockup (16 Nov), as the iPad's and the
Mac's `SignInView`, on tafs's shared words.

- **When:** with no session at launch, and after a sign-out, the whole window signs in, over the app; never the app with
  nothing in it. Not over the sample, nor a screenshot of another screen (`SignedOut.AtLaunch`).
- **Two halves,** side by side, stacked under 860 wide:
  - **Sign in with KIFF,** with **Continue**: KIFF's sign-in in the person's browser (below).
  - **Sign in with your phone,** with **Show the code** and "Scan with tafs". Windows only: the code waits for this tap, so
    Windows Hello asks for this PC's passkey then, never as the window opens. The tap opens the pairing page in this half
    ([pairing](pairing.md)): one Windows Hello, then the QR and its check code. A new code is a tap too.
  - **One at a time:** starting one half stops the other (its page goes, and with it its code or its claim), so two
    sign-ins never land together and one never replaces the other's session.
- **The drawings** are shapes only, with no word, letter or number in them (rule 14): a screen with its button and a lock,
  and a phone scanning a code. Every word is a shared key.
- **After either way of signing in:** the first pages ([below](#the-first-pages-firstpages-firstpagesview)), then Coach. Never over the sample.
- `--page signed-out` opens it for screenshots.

## The legal pages (`SignInScreen`)

tafs's Terms and Privacy policy open in the app's language where kiff.dev has it, under KIFF's code (`kiff.dev/<code>/tafs/terms`; zh-Hant is `zh`, sr-Latn `sr`; pt-BR has its own lower-case `pt-br` pages, plain pt stays on `pt`; 40 codes, `SignInScreen.LegalCode`), and in English otherwise (`kiff.dev/tafs/terms`).

## The welcome's consent (`Onboarding`, `SignedOutPage`)

As the iPad's `OnboardingView` (kiff/tafs `docs/onboarding.md`), under both halves of the signed-out window:

- **One tick:** "I agree to KIFF's Terms of Service and the tafs Terms", each name a link to its page in the app's language (`Onboarding.ConsentTick`; KIFF's own pages are `kiff.dev/<code>/terms` and `/privacy`). The box is its own control, so a link never ticks it.
- **Privacy as two links,** KIFF's and tafs's, never ticked.
- **The age line:** the shared `ages.json` at the pin, by this PC's region (`GlobalizationPreferences.HomeGeographicRegion`): the country's own age where the law asks more than 16, else the line every country reads.
- **Continue and Show the code ask for the tick.** Both pills can always be tapped (except while KIFF's page is open, when they're dimmed). Tapped before the box is ticked, a tip at the box says "To continue, tick the box to agree to the Terms." (`onboarding.tick_to_continue`, a `TeachingTip` that blocks nothing and goes with a tap elsewhere or the tick), and the box takes the focus. The same line sits under each pill while the box is unticked, and is each pill's help text for a screen reader. The pills have their own template (`GatePill`): amber with white words in every state, a deeper amber when pointed at or pressed, never WinUI's default, which turned them the ground's colour on hover. The terms version in force (`GET /v1/auth/app/terms`) is read as the welcome shows; nothing is sent without one, and it goes with whichever way the person signs in.
- **Only the person ticks the box.** It's empty each time the welcome opens, for whoever is at the PC: nothing of an earlier sign-in ticks it, since KIFF records the tick as this person's own agreement. Versions 1.2.3 to 1.2.28 kept the version last ticked in `%LOCALAPPDATA%\tafs\terms-ticked` and ticked the box from it; a start now removes that file (`RetiredTick`).
- **The terms changed** (KIFF's 409 `terms_outdated`, on the token or the pairing claim): the box unticks, "The Terms changed…" shows, and the new version is read for the new tick.

## Signing in inside the app (K5, `AppSignIn`, `AppSignInFlow`)

Continue opens KIFF's sign-in in the person's browser, as tafs-linux does (kiff/cloud's `api/internal/appsignin/README.md`):

1. **The link:** `https://api.kiff.dev/oauth/authorize` with `client_id=tafs-app`, `redirect_uri=dev.kiff.tafs:/oauth`, a PKCE S256 challenge (a 43-character verifier from `RandomNumberGenerator`, checked against RFC 7636's vector), a fresh 256-bit `state`, and `ui_locales` where KIFF's page speaks the app's language. Neither the verifier nor the state is ever printed.
2. **The way back:** tafs registers `dev.kiff.tafs` with Windows (`RegisterForProtocolActivation`, as for planque's `tafs:`). The browser's launch is handed to the running tafs (`RedirectActivationToAsync`). That launch first lets the running tafs take the front (`AllowSetForegroundWindow` with its process id: only the process the person last used may), and the running tafs then restores its window if minimised and raises it (`Foreground.Bring`), so the sign-in ends in tafs, not behind the browser. It raises only for what it acts on: the waiting attempt's way back (`AppSignInFlow.Takes`), a door's link, a notification. A link it drops (a stale sign-in, a page opening `dev.kiff.tafs:` by itself) raises nothing. Only the waiting attempt's link is taken: `dev.kiff.tafs:/oauth` exactly, no host, no fragment, its `state`, each field once. Anything else is dropped, not even read as a refusal. Another app could register the scheme too; PKCE makes a code useless without this attempt's verifier.
3. **The token:** `POST /v1/auth/app/token` with the code, the verifier, the ticked terms version and this PC's key and name (`DeviceSignIn.StartBody`, its TPM key). The OAuth fields are written last, so no device field can stand in for one. The session is kept as the device sign-in keeps one, and the window celebrates.
4. **While it waits:** the KIFF half says "Waiting for your browser…" (`needs_you.waiting_for_browser`) with **Open the browser again** (`connect.open_browser_again`: the same attempt's page, for a browser that opened it out of sight, such as Chrome's profile picker behind tafs) and **Cancel** (`common.cancel`: the attempt is dropped, its link back never used, and the welcome is as it was, so Show the code is free again). An expired attempt's page links back with no `state` this attempt knows, so that link is dropped as any other, and Cancel is the way out.
5. **How it ends otherwise:** declined on KIFF's page, nothing is said; `unsupported_client`, KIFF's words or "isn't on yet"; `terms_outdated`, unticked and the code kept 50 of its 60 seconds for the new tick; anything else, "Signing in didn't work.", the tick kept.

## The welcome, once per person (`Welcome`)

The first pages are the first-run welcome, and tafs cloud keeps whether this person has seen them (kiff/tafs `docs/api.md`, `GET /v1/me/welcome`, `contracts/welcome.json`). So they show right after a person's first sign-in, on this PC or any other device, and never again, whoever else signs in here.

- **Asked first:** as soon as either way of signing in has kept the session, before the session's other reads, so the welcome never waits behind them. The sign-in screen stays until it answers, for at most 1.5 seconds (`Welcome.Wait`): later than that, no welcome, and the app opens.
- **Shown only on `show: true`.** An older tafs cloud (404), a read that failed or timed out, or an answer without `show` draws none, and the window opens on the app: missing it once is better than showing it again. An answer that comes after a sign-out or another sign-in is dropped (`Welcome.Decide`).
- **Leaving them,** by the last button or Skip, sends `POST /v1/me/welcome` and opens Coach, whatever tafs cloud answers. A `POST` that fails only means they may show once more.
- Never over the sample.
- **The shared flow:** `FlowsTests.The_welcome_follows_the_file` runs kiff/tafs `contracts/flows/welcome.json` at the pin. It covers each read's answer through `CloudRead.Answered`, the app's own read, and then `Welcome.Decide`, along with what leaving them sends. A part of the file it doesn't read fails it.

## The first pages (`FirstPages`, `FirstPagesView`)

"First you understand. Then you're asked.": "Hi, I'm a taf", then "Coach gets me ready", then Coach's box. Their order, words and where each button leads are kiff/tafs `contracts/flows/welcome.json`, carried in Core; no page's words are written here. They fill the window, over the app, and are no dialog: Windows shows one dialog at a time, and the AI-data consent a sign-in may ask waits until they're left (`firstPagesLeft`). **Account › How tafs works** and the first Home open them again, in a dialog; Skip and Escape close it there, and Talk to Coach opens Coach. Legal lists the four pages, KIFF's and tafs's, each titled as its page is. `--page cards-1` and `cards-2` show them for screenshots, and `cards-3` the page about the yes.

**"Your fingerprint is your yes"** shows once per person, on any device, before the first yes they're asked for: Windows Hello's (`NamedHello`, `ConfirmStepAsync`) or their phone's (`AskCalls`), through `MainWindow.YesFirstAsync`. It shows unless tafs cloud says, whole, that it's read. Its button goes on to the yes and records it; Not now and Escape end the approval as closing Windows Hello does, with nothing recorded and nothing sent. **"Why?"** beside each approval Windows Hello confirms here (`ApprovalGate`) opens it again with Back alone. Before **their first taf's Card,** Coach's Approve opens that Card on a page of its own first ("This is what I may do", `FirstCardAsync`), whatever they've read: Looks right goes on, Change something goes back to Coach's box. It's a layer over the window, since a yes is often asked from a dialog. Read for longer than two minutes, that approval is asked for again: what's signed carries its time.

## The link back, after an update

Windows App SDK registers tafs' schemes (`tafs`, `dev.kiff.tafs`) by the exe's path, and each version installs into its own folder, so every update left a registration whose exe is gone. Windows then asked which "tafs" opens KIFF's way back, and a gone one opened nothing. At start, tafs unregisters every `App.<hash>.Protocol` class of this user whose command runs a `Tafs.App.exe` that's no longer on disk (`LinkRegistrations.Gone`, `App.ForgetGoneInstalls`). One that still exists, or the running one, is left as it is, and so is any other app's class (it must be named `tafs` and run `Tafs.App.exe`). A saved "always open with" for `tafs` or `dev.kiff.tafs` that names a class no longer there is dropped too (`App.ForgetDeadChoices`), so Windows opens the installed tafs instead of nothing. KIFF's way back is still checked against the waiting attempt's `state` and PKCE verifier, so another app that registers the scheme gets nothing usable.
