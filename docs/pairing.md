# Pairing this computer from a phone

Adding a computer gives it approval authority, so only a device that can already approve adds it.
This app follows KIFF's desktop client contract (§2 signatures, §5 pairing). This page covers the
portable core in `Tafs.Core` and the screen.

## The keys

| Key | Signs | Where it lives |
| :- | :- | :- |
| Device key | setup calls, the pairing claim, taps inside an approval window | the TPM, no prompt |
| This PC's passkey | anything that grants authority, one assertion each time | the TPM, Windows Hello's own (ES256), Windows asking on every use ([approvals](approvals.md)) |

`IKiffSigner` is all `Tafs.Core` sees of a key: its public half (SPKI DER) and DER signatures.
**No private key is ever in this app's memory.** The software signer in the tests exists only there.
Windows Hello can't hold a P-256 approval key, so a Windows PC never sends `approval_pub`: it pairs as
`passkey`, with its own passkey as `credential` when it has one. With no TPM, or a TPM that refuses, it doesn't pair
(or sign in) at all: the page says it wasn't added, and nothing is kept. The contract's software-keyed view device
(`key_store: "software"`) is built in `PairingOffer` but never used by the app.

## Signatures (`Tafs.Core.Kiff`)

P-256, SHA-256, ECDSA **DER** (never raw r‖s) in standard base64, over fields joined by `\n`
(`kiff.request.v1`: tenant, method, path and query, sha256(body) hex, signed_at). The tests check
this against KIFF's worked example (§2.4), down to verifying its signature.

## The flow

1. **The offer.** `PairingOffer.Create` takes the two public keys, the name ("tafs on this
   Windows PC", in the person's language) and makes the QR's `kiff.pair.v1` JSON: base64url without
   padding, a 32-byte random nonce, `exp` 4.5 minutes ahead (KIFF allows 5). `kind` is `hello`
   with an approval key and `passkey` without one. A device key in the TPM sends no `key_store`; a
   PC with no TPM sends `"key_store": "software"` (passkey only), and KIFF never lets that key approve.
   - **This PC's own passkey** goes in as `"credential": {"id", "public_key"}`, base64url, the key
     as SPKI DER (§5.1). Only with `kind: "passkey"`: never with `approval_pub` or a software device
     key, never equal to the device key, its id 1 to 1023 bytes. The phone's one pairing approval
     registers it for this PC, and removing the PC removes it.
2. **The check code.** Both screens show `CheckCode()`, the first 6 characters of
   base32(sha256(device key ‖ approval key)). With a credential, its key takes the approval key's
   place, so the code covers the passkey the phone registers. It's tested on the vector the phones and
   KIFF pin (the public keys of private keys 1 and 2: `H6SJNU`, the second as an approval key or as
   the credential's; the first alone: `LTJFF6`). The phone asks whether the computer shows it, so a
   page showing its own QR can't get the phone to add someone else's key.
3. **The phone approves** with its approval key and the person's fingerprint (`POST /v1/me/pairings`,
   the phone's side).
4. **The claim.** `PairingClaim.PollAsync` posts to `/v1/pair/claim` with no auth, proving with the
   device key that it holds the key the QR showed (`kiff.pair.claim.v1`: nonce, sha256(key) hex). It
   polls every 3 s, adds 3 s on `slow_down`, and stops on expiry, `expired_token`, `invalid_proof`,
   `pairing_refused`, `already_paired` or the session. `already_paired` (409) means this code's device key is
   already the account's device: the phone approved an earlier code from this page, and that claim never landed.
   It's read as a refusal (`key_registered`'s words), so the page drops the key and the next code is a new
   key's, which pairs. Read as a failure, the page would keep the key and meet the same answer on every code.
5. **The session** (`PairedSession`) is handed over once. Its `ToString()` never shows the token, and
   an unreadable answer is never echoed, since a 200 holds the token.

## One attempt (`PairingAttempt`)

The page makes its own device key in the TPM, a new one for each pairing (`TpmKey.NewPairingKeyName`), and asks Windows Hello for this
PC's passkey (`WindowsHello.CreateAsync`, ES256, the person verified), then shows the offer and claims it.

- **Optional, said first** (the rule for every optional security step: what it is, that it's optional, what happens
  without it, before it asks). The card before Windows Hello says what the passkey does (`pair.passkey_why_*`); once
  tafs's words have them, it also says it's optional and that without it the phone approves
  (`pair.passkey_why_optional`), with a second button that pairs without one (the shared `approval.security_key.use_phone`, "Use my phone"), so Windows asks
  nothing (`PairingScreen.PasskeyOptional`). The line and the button show together or not at all. Closing Windows
  Hello's prompt also pairs without a passkey, as before.
- **A new code keeps the passkey** while its code is live. Show a new code makes a new nonce and reuses the passkey from
  the last attempt, so a retry asks for no new Windows Hello prompt and leaves no extra passkey in Windows' list.
- **An unused passkey is removed** (`PairingAttempt.Replaced`, `LeftOver`, `Discard`): KIFF registers a passkey only when
  the pairing goes through, so one the QR offered and no session holds is taken out of Windows' list
  (`WindowsHello.DeletePlatformCredential`, `WebAuthNDeletePlatformCredential`, Windows' WebAuthn API 4 and up), asking
  the person nothing:
  - when its code expires (a new code then makes another, on the person's tap);
  - when a new code made another one (with the creation proof on, each attempt makes its own);
  - when the page closes without pairing.
  A paired session's passkey is never removed: it's claimed (`OfferedPasskey.Claim`) the moment KIFF hands over the
  session, before it's kept, so a code that expires or a page that closes while the session is being kept removes nothing. An older Windows that can't, or a refusal, leaves it in the list, as before,
  and never stops the pairing.
- **The passkey's user id** is sha256 of the device key: the same on every attempt with that key.
- **With the creation proof on** (`Features.PairingPasskeyProof`), the challenge holds the nonce, so each
  attempt makes the passkey again. `PairingOffer.Create` then checks the proof's challenge is
  `PasskeyChallenge(nonce, pub)` and refuses a mismatch before the QR is shown, not at the claim.
- **No Windows Hello, or the person closes it:** the QR carries no credential. The PC then pairs as
  `passkey` without its own (it approves through the phone or the account's passkeys), and Added says so.
- **No TPM:** the screen says it wasn't added, in Windows' own words. A software-keyed view pairing
  isn't built.
- **For screenshots** (`--screenshot`), the page asks nothing of the TPM, Windows Hello or KIFF: its
  QR's key has no private half anywhere (a point found from a random x, not from a secret).

## The screen

`PairingScreen` says what the screen shows at each step; the app's `PairingPage` only draws it.

| Step | Shows |
| :- | :- |
| Waiting | the QR, the steps on the phone (its own menu names, from the shared words: Account, Devices, Add a device), the check code, "Waiting for your phone…" |
| Expired | "This code expired." and Show a new code |
| Failed | why, as KIFF's status only (`KIFF answered 403`), and Show a new code |
| Refused | "Your phone didn't add this Windows PC", why by KIFF's `reason` ("already paired with your account" for `key_registered`, else "couldn't add"), and Show a new code |
| Offline | KIFF wasn't reached, and Show a new code |
| Added | added; or, with neither an approval key nor its own passkey, that approvals go through the phone or a passkey |

The QR is black on white in both themes, so any phone camera reads it. The code is counted down and
expires with the offer. A view-only session shows a notice above every screen, with Add this
Windows PC opening this screen.

## The kept session

A pairing must never leave a device at KIFF that this PC can't use. So, with [the session](session.md) kept across launches:
- **Before the code,** the store is checked (`CheckWritable`). A store that refuses stops the pairing with nothing sent.
- **Before Added,** the claimed session is kept, with its `approval_mode` (unknown is view) and the pairing key's name. If
  it isn't kept, the screen says it wasn't added, with Windows' error code only.
- **The view-only sign-in it replaces** is signed out at KIFF, and its key leaves the TPM.
- **A relaunch after pairing** opens this screen on Added (`PairingScreen.Opening`), never a new code.
- **The key is this pairing's own** (the owner's test, 17 Nov). It was once one fixed name, so a PC whose device was removed,
  or that paired again beside the device it has, put a registered key in the QR, and the phone was refused with "That computer
  is already paired." while the PC waited. Now every pairing page makes a new key. Show a new code keeps it while the page is
  open, the session keeps its name once KIFF hands one over, and a key no session took leaves the TPM with the page.
- **A phone that refuses the pairing** (KIFF's `409 key_registered` on its approve) is told to this PC: KIFF keeps
  the refusal against the code and the refused key, and the claim answers `403 {"error":"pairing_refused","reason":…}`, only to the PC that proves the refused key
  (`ClaimStatus.Refused`, `ClaimResult.Reason`; KIFF's `message` is never shown). The screen says so in tafs's words
  (`pair.refused_title`, `pair.refused_key_registered`, `pair.refused_other`), and the refused key leaves the
  TPM with the passkey offered beside it, so Show a new code makes a new key. Until those words are pinned, it reads as Failed with KIFF's 403. With a key of its own per pairing,
  `key_registered` shouldn't come; a KIFF that doesn't keep refusals still answers `authorization_pending` until the code expires.

## Asking the phone (`Asks`)

A PC that doesn't approve may ask its person's phone to sign one act (KIFF's `POST /v1/me/asks`).

- **KIFF says which acts a phone is asked for,** and this PC keeps no list of them: each screen names the service its act
  goes to (`AskService`). Where KIFF asks no phone, its refusal says how the act goes on (`go_on`, read as `GoOn`): `sign`
  here, `ask` the phone, `add_phone`, `not_yet` (the phone's app doesn't show this one yet) or `on_phone`. The last two name
  the phone's own screen for it (`HeldAskScreen.InHome` and those beside it). No word, or one this app doesn't know, says
  that it didn't go through, and never that it's done.
- **What's held here is the ask's form:** a path under `/v1/` with no escape, query, fragment, empty, `.` or `..` segment,
  each part 1 to 128 URL-safe characters (letters, digits, `.`, `_`, `~`, `-`); a held call approved once with no body; and a
  batch of connections or a grant's approve only in the form that KIFF and the phone read alike.
- **Outside a card, the press is the asking** (`MainWindow.AskedOfPhoneAsync`): a taf's doors, their keys and a held reply
  open one window named by the act, with the panel a card draws. Closed while the phone is asked, it cancels the ask.
- **The ask is the act's own request** (`Ask.Of`): `{"method", "url", "body"}` in that order, the url `https://` on the
  act's service (`api.kiff.dev` or `cloud.tafs.kiff.dev`), the body as text byte for byte, at most 64 KB, the whole ask at
  most 68 KB.
- **Any paired PC may ask** (`Asks.MayAsk`), with a tenant and a device id: KIFF says whether it has a phone.
- **Signed by the device key with nothing asked of the person** (`Ask.SignAsync`), over `kiff.request.v1` for
  `POST /v1/me/asks` and the ask's bytes: the ask grants nothing; the phone's signature does.
- **KIFF's answers** (`Asked.Read`, `Asks.RefusedOf`): the ask's id, status and end, a time KIFF always says (an answer
  with none isn't KIFF's, so no wait goes on with no end); a status of `open`, `done`,
  `declined`, `expired` or `ended`, and any other word as not known, never as done, and still waited on until the ask's
  end; refusals `409 ask_open`, `403 asks_paused`, `403 view_only` (its phone removed: the screen that asks keeps the session
  as view from then on), `400 not_askable` and `503 ask_unavailable`.
- **What a yes came to** (`Asks.CameTo`): `done` says that the phone signed, and not that its act was done. Beside it KIFF's
  `came_to` says `acting`, `taken`, `refused` or `unknown`. While it's `acting` the ask is read on, with nothing to cancel, for the
  minute KIFF gives it at most, and then it isn't known. Only `taken` is said as approved and done; a word this app doesn't know is
  taken as not known. With no `came_to`, from an act whose service doesn't say it yet, `done` stands as before. Not known, the screen
  is read again for what's true, no Decline stands, and nothing is marked as done (`PhoneAskEnd.Unclear`). Not done and not known both have Ask again: a new ask
  needs a new yes, and can be pressed only where the act still waits. A window closed while the
  act is being done cancels nothing, and isn't told that it was done.
- **Sending and waiting** (`AskFlow.AskAsync`, `AskFlow.CheckAsync`, over the app's `IAskCalls`): nothing is sent for a
  session that may not ask or an ask that isn't in its form. KIFF's `201` must name an id this PC can read again (an id the
  phone reads, so its path is the ask's own), or it isn't an ask. Each read goes to that ask's own path, and an answer about another ask, or a failed read, is no answer: the wait
  goes on, never shown as done. A `401` ends the session.
- **Which held calls offer it** (`HeldAskScreen.Offers`): only one KIFF serves as `askable: true` on
  `GET /v1/me/card-exceptions`, read whole, with its id and accounting version. KIFF says why not in
  `askable_reason` (`not_held`, `expired`, `not_approvable_once`, `install`, `phone_only`, `unchecked`; a new version of a taf is askable where the
  phone draws one), and
  `POST /v1/me/asks` checks the same rule, so this PC keeps no copy of it. A hold KIFF says nothing about is
  never offered.
- **A paused PC** (`403 asks_paused`) says how the pause ends, on the phone in Devices, with Ask again beside it: KIFF never
  tells this PC that it was lifted, and an ask refused for the pause doesn't count against it.
- **A phone that's signed out** (`403 no_phone_to_ask` with a `phone_name`, by somebody or by its time) is named, with to sign in
  there again and Ask again beside it (`AskRefused.PhoneSignedOut`). KIFF may say `add_phone` beside the name, for apps that don't
  read it: nobody is sent to add a phone they have.
- **Ask another phone** (`PhonePanel.OtherPhones`): once an ask ran out, and only then, KIFF lists the person's other phones that can
  answer it (`other_phones`, `Asked.Others`). The button opens them where it stands, in KIFF's order, each with its name and the day it was
  added, a new one marked; none is chosen, focused or put forward. A press sends that same act on, once, with the ask that ran out and
  the phone (`other_phone`, `PhoneAsk.SendOnAsync`), and what follows its yes is what follows any. A card that asks for something else by then
  sends nothing (`PhoneAsk.Outrun`). With no list, there's no button.
- **An ask that no phone was told of** (`told: false`) says so, while it stands and once it ran out, and never that it was sent. Where
  KIFF doesn't say, nothing is claimed either way.
- **The lines that name the phone** (`HeldAskScreen.PhoneLine`): sent, approved, being finished, not done, not known, declined, no answer, paused and signed out each
  name the phone as KIFF gives it (`phone_name`, cleaned). With no name, each takes its own whole line (`<key>_unnamed`,
  "your phone"), since the ask only goes to the phone this PC pairs with; "A device" is never put into a sentence.

**Not yet:**
- Closing Windows Hello's prompt when the attempt is stopped (`WebAuthNCancelCurrentOperation`).
