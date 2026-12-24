# Approving on this computer

Every approval signs the exact action. On Windows the signature comes from **Windows Hello as a
platform passkey** for kiff.dev: an ES256 (P-256) key in the TPM, and Windows itself asks for the
person (face, fingerprint or PIN) on **every** assertion. The app never holds the private key and
never decides on its own that the person was asked.

Why not a TPM key behind a prompt the app shows: the prompt would be the app's, so other software
running as the person could sign with the key without it. Windows Hello's own key store is RSA only,
and KIFF takes P-256 only.

**On** (`Features.WindowsPasskeyApprovals`) since KIFF accepts a computer's own passkey:
- a Windows sign-in asks for a passkey-only session (`"approval": "passkey"`), and KIFF refuses a Windows start with neither approval key nor that flag;
- a passkey session approves only with its passkey: a request with `KIFF-Passkey-Assertion`, and a held call's answer
  (approve once, extra room) with its assertion in the body, `"signature": {"signed_at", "passkey": {credential_id,
  client_data_json, authenticator_data, signature}}`, its challenge base64url(sha256) of that answer's `kiff.answer.v1`.

**Where this PC asks less than the iPad:** Windows Hello takes the PC's PIN as well as a face or a fingerprint, where the
iPad's approvals that grant (`grants: true`) take biometrics only. Windows' platform passkey has no biometrics-only mode;
the PIN is Windows Hello's own fallback, bound to this PC's TPM.

The Windows WebAuthn calls are built (`WindowsHello`, below). A session paired with this PC's passkey keeps its credential
id (`KeptSession.PasskeyId`). Two things assert with it: starting Coach, which signs Setup's draft with it (`coach.md`),
and setting planque up. Until approving is wired, this PC asserts with it for nothing else, so its approvals go to the
phone. Switched off, `PasskeyApprover` refuses before Windows Hello is asked.

## An approval (`PasskeyApprover`)

1. Build the request's `kiff.request.v1` message, as a device key would sign it.
2. `clientDataJSON` = `{"type":"webauthn.get","challenge":<base64url(sha256(message))>,
   "origin":"https://kiff.dev","crossOrigin":false}`. The challenge binds the assertion to this one
   request. The origin isn't a security boundary for a native app: the challenge is.
3. Windows (the WebAuthn API) asks for Windows Hello and returns authenticator data and a DER signature
   over authData ‖ sha256(clientDataJSON).
4. **Before sending,** the app refuses what KIFF would refuse: an rpIdHash that isn't sha256("kiff.dev"),
   no user presence or no user verification, and a passkey that is backup eligible or backed up (it can
   leave this computer, so it isn't this computer's own).
5. The header: `KIFF-Passkey-Assertion: t=<signed_at>,a=<base64url of {credential_id,
   client_data_json, authenticator_data, signature}>`, each field base64url.

`signCount` is never relied on: Windows may keep it at 0. KIFF records each request as used.

## Registering (`PasskeyRegistration`)

Reads a new passkey's authenticator data: the credential id and its ES256 COSE key, turned into the
SPKI DER KIFF stores. It refuses any other algorithm or curve, a point off the curve, another relying
party, and the flags above.

## The Windows calls (`WindowsHello`)

`webauthn.dll`, Windows' WebAuthn API. Windows draws its own prompt every time, and the private key never
leaves the TPM.

- **`IsAvailable()`:** the API is there and a platform authenticator that verifies the person. It never
  shows anything.
- **`CreateAsync(userId, userName, displayName)`:** makes this PC's passkey for kiff.dev.
  - The options: ES256 (`-7`) only, on this PC's platform authenticator (no phone, no security key),
    `userVerification` required, attestation `none`. The challenge is random, and nothing is kept: the
    pairing's check code and the phone's approval are what bind the credential to this PC.
  - The caller passes the user fields: the account's subject and email when it's signed in, otherwise
    random bytes and this PC's name.
  - The authenticator data goes through `PasskeyRegistration.Read`, so a passkey that could leave this
    PC (BE or BS set), another relying party, or another algorithm is refused before it's offered.
- **`GetAssertionAsync`** is `IPasskeyAuthenticator` for `PasskeyApprover`. It's one assertion with this
  PC's credential only, user verification required, over exactly the `clientDataJSON` this app built
  (`WEBAUTHN_CLIENT_DATA` with SHA-256). Windows hashes those bytes as they are, so the challenge, and the
  request it approves, are this app's.
- **Errors:**
  - Closing Windows Hello (`ERROR_CANCELLED`, `NTE_USER_CANCELLED`) is a cancel.
  - Anything else is refused with Windows' own name for the error.

**The creation proof, on** (`Features.PairingPasskeyProof`, built 15 Nov, on 16 Nov). KIFF refuses a passkey
computer's pairing claim without it from 1 Dec 2026, and never takes a bad proof as none:
- The pairing's passkey is made with the challenge `PairingClaim.PasskeyChallenge`: base64url(sha256 of
  `kiff.passkey.pair.v1`, the nonce and pub, joined by newlines, as the QR writes them). So each new code makes the
  passkey again.
- The claim also sends `credential_proof: {client_data_json, attestation_object}`, base64url:
  - `client_data_json` as Windows hashed it: `webauthn.create`, the challenge, `https://kiff.dev`, `crossOrigin` false;
  - `attestation_object` built here from the create's authenticator data, `{fmt: "none", attStmt: {}, authData}`
    (`PasskeyCreationProof.WithNoAttestation`), as WebAuthn's "none" conveyance writes it. KIFF takes only "none" and
    reads the key from authData, so whatever statement Windows' own object carries is never sent.
- KIFF also checks UP and UV, one ES256 key, and that the id and key are the ones the phone approved.

**Not decided yet:**
- `residentKey: preferred` needs the options' version 4. Version 1 asks for a non-discoverable
  credential, which "preferred" allows.

**Tests:**
- Each native structure is pinned at `webauthn.h`'s x64 offsets (`WindowsHelloLayoutTests`), on CI's
  Windows job, beside the TPM key.
- Windows Hello's prompt itself needs a person. It's checked by hand on a PC with Windows Hello: make a
  passkey, then assert with it. It's never run on CI.

## Windows Hello not ready (`HelloState`, `HelloGate`, `ApprovalGate`)

As the iPad's `ApprovalSetupView`: an approval's button, or, while Windows Hello can't confirm here, why and what to do
in its place, so the person learns it before the prompt, not from a failure after it.
- **One value for the app** (`HelloState`): Windows' `UserConsentVerifier.CheckAvailabilityAsync`, asked whenever the
  window is activated (at launch, and coming back from Settings), and on Check again, which answers for every gate at
  once. Ready until asked; a Windows that doesn't say leaves each approval to say what came of it. A sign-out forgets it.
- **The words** (`HelloGate.NotReady`), the iPad's `ApprovalReadiness.short` with Windows Hello for Face ID or Touch ID:
  - not set up: "Approving needs Windows Hello, and none is set up. Set it up in Settings → Accounts → Sign-in
    options." (`approval.settings_path.windows`, Windows 11's own names in each language); with **Open Settings**, which
    opens that very page (`ms-settings:signinoptions`), and **Check again**;
  - busy: "Windows Hello can't be used right now. Try again in a moment.", with Check again;
  - no Windows Hello it can use: "This device can't approve. Approve on another device signed in to your account.", alone.
- **Where** (`ApprovalGate.Wrap`, in a button's place, the iPad's `ApprovalGate`): Needs you's Approve once and Extra
  room, Allow from now on's Approve, Coach's Start, a halt's Resume, and Make live. A button that's hidden stays hidden.
- **In a dialog** (`ApprovalGate.Notice`, the iPad's `ApprovalNotice`): the line and its buttons above the dialog's
  content, and its approving button off until a check finds Windows Hello ready. Connect, Give the key, an app event's
  Approve, Install this version (a version's and a trial's), Share, Coach's tools, Remove for good, and Devices' Sign
  out and Remove.
- **Your step** keeps its own line ("…to answer here, or answer on your phone"), from the same value.
- **Nothing moves mid-approval.** Windows Hello's prompt is its own window, so tafs's window is activated again when it
  closes, in the middle of the approval that asked for it. A check then redraws only if the answer changed. And a
  dialog's notice only ever turns its button off, back on only where it turned it off itself, so a dialog busy approving
  (its button off while it signs) is never turned back on. Dialogs with their own redraw keep their busy state in it
  (Share's `sharingNow`, an app event's `signing`, Connect's and the key's `busy`).

## A taf's Cards before they're confirmed (`KiffDrafts`)

What a draft would issue, read from KIFF as the session (`GET /v1/me/agent-drafts/{id}`), as the iPad's
`KIFFClient.draft`, `AgentDraft` and `DraftCard`. It's drawn on Coach's approval cards in their own change; nothing
here confirms anything.

- **Read as strictly as the iPad's decoder:** its id, agent, status and version are required; each Card, grant, cap
  and total in its shape, or the draft isn't shown. A claim secret is checked for its shape and never kept.
- **A scale past 18** on a cap or a total (`KiffAmount.MaxScale`), where the figure would overflow: the draft isn't
  shown, so a Card is never confirmed with an amount the person couldn't read, and it never crashes.
- **The lines the person reads** (`DraftCard.Lines`): KIFF's own, in the reader's language. This PC words none of a
  Card's terms; a Card with terms and no KIFF lines is refused before it's drawn ("KIFF's words for this Card are
  missing"), unless it's signed already. So is a draft that takes a Card away and came without that Card's terms: what goes is
  said before it's signed.
- **The Card's name:** the name the draft was submitted with ("Refunds assistant's Card"), never its agent id; else
  "The taf's Card".

## What the Card may do, by kind (`ToolKinds`)

Under the Card being approved, Coach's approval says what the taf may do, by kind, as Android's and the iPhone's
`ToolKinds` (design `coach-tool-kinds`, §2), with "It only reads" on a tool KIFF doesn't know, KIFF's preview for it,
and the Card step's confirm carrying the person's kinds.

- **From KIFF's drafted grants, never from a tool's name:** `tool_class` (the tool's kind), `kind` (the kind the grant
  signs, when it isn't the class), `kind_floor` (the least strict kind the person may pick), `kind_known` (review
  covers the tool) and `kind_unknown` (no rule knows it). Each is read leniently: a field of another shape is none,
  and never stops the draft from showing. A grant with no class KIFF names isn't drawn, and a `kind` below the floor (one KIFF refuses) is drawn at the class.
- **The kinds, least strict first:** reads, changes, can't be undone, deletes, money.
- **Each heading's rule is the gate KIFF serves, never worked out here** (kiff/cloud `handlers/card_gate.go`; tafs
  `vectors/card-gate.json`, run case by case in `ToolKindsTests`). Each grant carries `gate`: `none` draws the kind's
  own rule ("Reads · always allowed"), then `closed`, `asks` ("asks you every time" for money), `limits` (KIFF's daily
  safety limit alone with `gate_limit: guard`), `open`, and `unknown`. A grant with no gate, or one this app doesn't
  know (`Gate.Missing`), reads "not known", never a softer line. With `gate_when` the rule is drawn inside
  `may_do.kind.rule_when`, with KIFF's own words for the values it holds for. With `gate_why: access`, `gate` is
  only what the calls that let somebody in get. The heading says what the tool's other calls get (`gate_else`,
  `ToolKindRow.HeadGate`), and the line under it says that those calls ask, or are closed (`ToolKinds.AccessLines`): a new
  sheet is under Changes, and asks only in a folder others share. With no `gate_else`, the heading is `gate`'s own, and the
  line says that every call can give someone access. While KIFF can't say `gate`, the heading reads "not known", and the
  line says what the other calls get. Rows of one kind with different gates
  are different headings: one heading never holds two rules. Nothing reads a grant's openings or the Card's counts for this.
- **How sure KIFF is:** "✓ known" from `kind_known`, "? guessed" where the floor is below the class, and no mark
  otherwise. "not known" from `kind_unknown`, or for any row whose gate is `unknown` or not served. Tapping a mark says
  why, by the heading's gate (`ToolKinds.UnknownWhyKey`): asks says it asks each time (on a read floor this PC offers the pick
  on, that the app marks it read-only), closed that KIFF refuses it, unknown that KIFF can't yet say whether a call
  hands out access, and no gate that it isn't known. A tool signed a read and counted (`limits`, `open`) has no why. The
  count of tools KIFF doesn't know (`kind_unknown`) is said under the heading.
- **The choices** (for the change sheet): from the floor up, never into money; a read floor offers "only reads" and the
  class and stricter, never a change.
- **"It only reads"** is offered on one row only: a tool KIFF doesn't know (`kind_unknown`) on a read floor above its
  class (`ToolKindRow.SaysReads`), never on one whose Card already signs it a read, where saying it again would change
  nothing. Pressed, KIFF's words for it (`may_do.kind.you_say_reads`, naming the tool) are said first, and OK alone
  keeps the pick. The row stays under its class, marked "you said it only reads", with its class's name to take the
  pick back. Picks are kept by the draft's id and version (`KindPicks`, `ToolKinds.PickKey`), so a changed Card asks
  again, and are cleared at sign-out, at an account switch and with the conversation.
- **Already signed "only reads".** Where KIFF serves `gate_from: person_read` beside a `limits` gate for every call
  (no `gate_why`; kiff/cloud `gateFrom`: the person's signed read is why its calls run within the Card's count), the
  row is marked "you said it only reads" in place of "not known", with no why and nothing to pick or take back, on a
  re-ask's card too (`ToolKindRow.SaidReads`). It goes under its class, as KIFF classes the tool, never under Reads
  (`ToolKindRow.FiledUnder`): the heading's rule is still true there, and the mark names the person's word; a signed read
  with no mark stays under Reads. It's read from that mark alone, never from `kind` and `kind_from`: with
  no mark, or a mark beside any other gate or one this app doesn't know, the row is drawn as its gate says.
- **KIFF's preview.** With picks, the draft is read again with them written in (`KiffDrafts.PickedPath`:
  `GET /v1/me/agent-drafts/{id}?kind=<action>:<kind>`, once for each, form-encoded, in the actions' order), and the Card
  is drawn from that read, "You said…" lines included. A preview is taken only for the picks it was read for, unchanged
  since (`KindPicks.Seq`): a late answer for picks since taken back and said again changes nothing. A refused preview, or
  one at another version, drops the picks, as on the iPhone and the Mac, and the reason is said under the kinds
  (`KindPicks.WhyFor`: KIFF's, or "the Card changed") until the person picks again. A tool KIFF doesn't know whose class
  is already a read is never offered "It only reads".
- **The confirm.** The Card step's confirm, signed with Windows Hello, carries `kinds` (each pick by tool) and
  `kinds_said` (each Card's digest from the preview, by the Card's `id`) beside `version` (`ToolKinds.ToConfirm`,
  `CoachApproval.ConfirmRequest`). Picks with no preview read for exactly them ask nothing: the card says the Card
  changed (`version.out_of_date_card`). With no picks the body is `{"version":…}` as before; half a pair signs nothing.
- **Never under the Card approved next**, which is dimmed and not signed now.

## Raise the limit and Decline: Windows Hello's passkey, then the device key

KIFF takes these two only signed by the device key (`KIFF-Device-Signature`, its signed routes), never
as a passkey's approval. A device key that signs with no prompt proves no one is there, so it signs
only after this PC's Windows Hello passkey checked the person, for that very request
(`Tafs.Core/Usage/DeviceSigned.cs`):
- **Decline on a PC with no passkey** takes no presence: it turns a request down and lets nothing more be spent, and KIFF
  takes the device key alone for it. The person is asked first, by Windows Hello where there is one, else by the sheet's own
  Decline, and then the key signs (`DeviceSigning.DeclineAsync`, which refuses a raise). What follows is every other case.
- **The request first, fixed.** Raise (`PUT /v1/me/usage/limit`, `{"raise":true,"from_cents":N}`) or
  Decline (`POST /v1/me/pack-requests/{id}/decline`, `{"note"}`) is made once, at a new `signed_at`,
  before Windows Hello is asked, and never changes until it's sent (`DeviceSignedRequest`). Its note is
  the one typed when Decline was pressed, and the field is off while Windows Hello is up; Raise's
  figure on the sheet is that request's `from_cents`.
- **What the passkey answers over.** `tafs.presence.request.v1`: the tenant, `signed_at`, and the
  SHA-256 of the request's `kiff.request.v1`. It's never sent anywhere, and its first line keeps it
  from ever being a message KIFF takes as an approval. Windows Hello is asked for this session's
  passkey alone (`allowCredentials`), with user verification required, and its title names the act.
- **The answer, checked here.** As KIFF checks one (kiff.dev's, present and verified, never a passkey
  that can leave this PC), from the credential asked (an answer naming another is refused; one
  naming none is the one asked), and by its signature against the passkey's public key kept when
  this PC paired (`KeptSession.PasskeyKey`), never a key from the answer. Only that makes a
  `Presence`: bound to that request, spent on use (a mismatch spends it too), and too old once its
  `signed_at` is past KIFF's window (60 s).
- **Then the device key, then KIFF.** The session's TPM key signs the request's `kiff.request.v1`,
  `t=<signed_at>,v1=<base64 DER>`, through the `Presence` alone, and the request goes to KIFF once.
  Tests pin the order by what's called: no signature before a checked presence, no send before the
  signature.
- **Closed or refused.** Windows Hello closed: nothing is sent, and the sheet stays to try again. Not
  confirmed (Windows Hello failed, or the check didn't hold): nothing is sent, "Not sent: it wasn't
  confirmed." KIFF's `409 limit_changed` and `limit_ceiling` are said in the app's words; anything
  else is "The limit wasn't raised. {why}" or "The request wasn't declined. {why}". A sign-out
  meanwhile stops it quietly.
- **Who can.** A passkey session that kept its passkey's public key, with its TPM key. A session
  paired before the key was kept, a key or view session, or one without its TPM key, keeps the
  can't-approve line and sends nothing; pairing again gives it the key.

## What a Windows passkey never does

Any program on the computer can ask Windows for a kiff.dev assertion, and Windows' prompt doesn't show
what is being approved. So **this passkey never counts as the second, independent device**: payments
and new money connections still need the phone. Raise the limit and Decline, above, are the one
exception, as on Linux: KIFF takes them signed by this computer's own device key, and the passkey is
only this computer's check that the person is there for that request.

## Tests

The `approvals` part checks the header the way KIFF's verifier does, step by step, and every refusal
above with a negative test. The Windows WebAuthn calls themselves come in the app, behind the same flag.
