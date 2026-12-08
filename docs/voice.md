# Talk (voice F)

A call to a taf, as tafs' `docs/voice.md` ("A call") and the voice F mockup (`design/voice-f-mockup`, 6 Dec 01:31) draw
it. The core is `src/Tafs.Core/Voice` (part `record`); the screens are `TafPage.Talk.cs`.

- **Talk** sits over the chat's foot, 56 across, at the composer's end side (the left in a right-to-left language), with
  its label (`voice.bubble.talk`). The composer's mic stays dictation. It is drawn only where tafs cloud's per-taf flag
  says `voice.available` (in `GET /v1/tafs/{id}/conversation`), where a tap does something for the account
  (`GET /v1/me/voice`: voice on, and consent A's words drawable while it isn't given), and never in a trial's chat.
- **Consent A** is tafs cloud's sheet, word for word: its title, its body by paragraph, Allow as an ink pill and Not now
  as text. Allow posts `{version, sha256}` to `/v1/me/voice/consent`; a 409 `consent_changed` shows the words now in
  force. A start refused with `consent_a` asks it again, once.
- **The call** is dark in both themes: the taf's name, its face, the status right under it and the latest words under
  that, then three soft lines: where the voice goes (`voice.call.line`), the minutes (`voice.call.minutes_left` or
  `voice.call.uses_credits`) and tafs cloud's `language_line`. About voice opens consent A's words again; one End call.
  Any other refused start says tafs cloud's own line under the thread, else `voice.call.unavailable`.
- **The call's audio** (`VoiceAudio`, `VoiceLink`): the microphone is opened before a call is asked for, so a refused or
  missing one says so (`voice.call.mic_refused`) and spends no minutes. One audio graph at 24 kHz mono, for
  communications; the microphone goes out in 100 ms frames of 16-bit PCM; the voice is played as it comes, and a flush
  drops what's queued. The relay's socket opens only the start's `wss://` address, the hello first, within 5 s. An
  `ended`, or a message the contract doesn't name, ends the call; End call sends `hangup`. Ended, why stays on screen a
  moment; `consent` asks consent A again at the next tap; `signed_out` signs out.
- **Not yet:** the face's motion with the voice's level, and a stop tap (no design draws one).
- CI's `taf-talk`, `taf-talk-consent` and `taf-talk-call` read the contracts with the taf's thread saying it can take a
  call (`ci/taf-talk.py`), and `voice-call.json` for the account, consent A's yes and the call.
