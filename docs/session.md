# The kept session

This PC keeps its KIFF session across launches (`Tafs.Core.Kiff.KeptSession`, and the app's `SessionStore`). Without it,
closing the window would sign the PC out while its device stayed at KIFF.

- **Where:** the current Windows user's local app data, sealed with Windows' data protection for that user (DPAPI).
  Another Windows user, or the file copied to another PC, can't open it.
- **What:** the token, tenant, subject, device id (from a pairing), `approval_mode`, its expiry, and the name of the TPM
  key it's bound to. The token is never printed.
- **Reading it:**
  - only for KIFF's exact API host (`api.kiff.dev`), and only until it expires;
  - an unreadable one reads as none.
- **Where its token goes** (`KeptSessions.MaySendTo`): https only, on exactly `api.kiff.dev` or tafs cloud's
  `cloud.tafs.kiff.dev`, on the default port, with no user in the link. tafs cloud asks KIFF who the session is, and gets
  only reads (`GET /v1/home`). `KiffHttp.GetAsync` refuses any other link before sending. On a redirect, .NET drops the
  `Authorization` header, so the token doesn't follow it.
- **`approval_mode`:** `view`, `key`, `passkey` or `phone`, from KIFF's answer. An unknown word, or none (`device_key`
  included), counts as view. `phone` (a PC added with a phone, its key not in a TPM) approves nothing here, as view
  (`ApprovalModes.IsViewOnly`), and may ask that phone instead ([Asking the phone](pairing.md#asking-the-phone-asks)). The
  view-only notice shows exactly when the kept session is view only.
- **Keeping one** (`KeptSessions.Replace`):
  - The session is written, then read back. A store that refuses throws, and the screen shows Windows' error code only,
    never a message that could hold a path.
  - `ISessionStore.CheckWritable` lets a flow stop before anything is sent.
- **Replacing one** (a view-only session by a paired one): the old session signs itself out at KIFF
  (`POST /v1/auth/device/logout`, bearer only, as the phones do), and its key leaves the TPM. If KIFF can't be reached,
  the old session ends with its 90 days, or from Devices on the phone. The same key's session again isn't signed out.
- **One KIFF no longer accepts:** a `401` on Home's read (revoked, expired, or a session left by an older build) means the
  kept session is dead. It goes as Sign out's does: KIFF is told, and the store and its TPM key are cleared, with a store
  that refuses left as it is. This PC's device key stays, as on Sign out: KIFF finds a signing-in key among the person's
  live devices only, so after an expired session it's the same device again, and after the device was removed it's a
  new one. A pairing's own key goes. Deleting the account clears every key (`KeptSessions.KeyGoes`, [Account](account.md)). Then the window signs in again. It never shows an error with Try again, which could never
  help it.
- **Screenshots** never read or write it.

**Tests** (the `pairing` part, `KeptSessionTests`):
- the modes;
- a relaunch reading the session;
- a replacement and what it signs out;
- which key a sign-out keeps;
- a store that refuses;
- the exact host;
- the expiry;
- an unreadable store.

## The trace on each request

Each request to our own hosts carries a fresh W3C `traceparent` (`TraceParent`), so one request can be followed through
tafs cloud, KIFF and the services behind them, as work's `design/what-may-be-logged.md` has it.

- **Its shape:** `00-<32 lowercase hex>-<16 lowercase hex>-01`, a new trace id and parent id for every request, from the
  system's secure random. An id that comes out all zeros is drawn again.
- **Where it goes:** only where the session's token may go (`KeptSessions.MaySendTo`): https, on exactly `api.kiff.dev`
  or tafs cloud's two hosts, on the default port, with no user in the link. Never to planque, storage, a download's link,
  GitHub or the relay. `AppBuild.Handler`, which every `HttpClient` in the app is made over, puts it on.
- **Never carried on:** a `traceparent`, `tracestate` or `baggage` set before is taken off every request, wherever it's
  going. A handler that follows redirects by itself, or one this code doesn't know, sends none, since a redirect keeps a
  request's headers;
  `KiffHttp`'s clients to KIFF and tafs cloud follow no redirect.
- **Never logged and never in a link:** only the handler makes or reads it. The id is a label: it proves nothing and
  authorizes nothing.
