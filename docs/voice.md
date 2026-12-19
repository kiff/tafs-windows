# Talk (voice F)

A call to a taf, as tafs' `docs/voice.md` ("A call") and the voice F mockup (`design/voice-f-mockup`, 6 Dec 01:31) draw
it. The core is `src/Tafs.Core/Voice` (part `record`); the screens are `TafPage.Talk.cs`.

- **Talk** sits over the chat's foot, 56 across, at the composer's end side (the left in a right-to-left language), with
  its label (`voice.bubble.talk`). The composer's mic stays dictation. It is drawn only where tafs cloud's per-taf flag
  says `voice.available` (in `GET /v1/tafs/{id}/conversation`), where a tap does something for the account
  (`GET /v1/me/voice`: voice on, and consent A's words drawable while it isn't given), and never in a trial's chat.
- **Talk's room**: while Talk shows, the thread keeps 84 under its last message, inside what it scrolls, so at its newest
  the last message ends above Talk. The room comes once the voice read is in, after the chat landed at its newest: a chat
  at its end goes back to it once laid out (`ShowTalk`), and a pinned message keeps its place (`ChatPinner.Holding`).
- **Its face** is the Calling still, the one the call shows, floating slowly, whatever the taf's state
  (`MascotMotion.TalkButtonFace`), its cut-out 46 across inside the 56 (`Assets/Mascot`, tafs's `docs/brand/mascot`): no
  rings (`MascotView.Rings` off) and no bounce, what the design draws for the button and nothing more. The taf's state
  stays on its row.
- **The mascot moves** as `simple`, every number from tafs's `vectors/mascot-motion.json` (`MascotMotion`, drawn by
  `MascotView`): it floats and breathes (Idle three loops, then rests), and the call's mascot, 200 in its 220 frame, is
  Calling, two rings pulsing. It moves only while it's on screen and Windows animates; with Windows' animation effects
  off it's the still. Screenshots draw it at the float's top (`TAFS_MASCOT_AT_MS` for another moment); a mascot asked to
  stay still, a taf's row, stays still in them (`Motion.ShownFrozen`).
- **Consent A** is tafs cloud's sheet, word for word: its title, its body by paragraph, Allow as an ink pill and Not now
  as text. Allow posts `{version, sha256}` to `/v1/me/voice/consent`; a 409 `consent_changed` shows the words now in
  force. A start refused with `consent_a` asks it again, once.
- **The call** is dark in both themes: the taf's name, its face, the status right under it and the latest words under
  that, then three soft lines: where the voice goes (`voice.call.line`), the minutes (`voice.call.minutes_left` or
  `voice.call.uses_credits`) and tafs cloud's `language_line`. About voice opens consent A's words again. Under it,
  as the iPhone's `VoiceCallScreen`, in order: Mute, End call and Audio.
- **Mute and Audio on the call screen** (`TafPage.CallAudio.cs`, `CallOutputs`):
  - **Mute** is the call bar's Mute, one state: muting on either shows on both. Muted, it reads Muted, a screen reader
    hears Unmute, and the status under the face says `voice.call.muted_cant_hear` until the call is over
    (`CallMuteWords`, as the iPhone's). The bar keeps its own Muted.
  - **Audio** is named for the output in use: the one the call's audio opened on (picked, else Windows' default for calls
    when the graph was built, `VoiceAudio.PlayingOn`), so a default changed mid-call doesn't move the label to a device
    the voice isn't on. It uses the output's system name, with no direction characters and controls as spaces, and Audio
    (`voice.call.audio`) when the name shows nothing. Its icon is the output's: headphones when Windows' form factor
    (`PKEY_AudioEndpoint_FormFactor`, asked of the device watcher) is Headphones, Headset or Handset, else the speakers.
  - **Mute and Audio go once the call is over**, as the iPhone's (`CallOutputs.ControlsShown`), and a pick then does
    nothing.
  - **A tap on Audio** does nothing before the outputs are read, as Android's. With one output it shows
    `voice.call.only_output_headphones` (it names headphones, not AirPods) under the buttons for 4 s, read out: its peer raises a notification with the line as it
    shows (`RaiseNotificationEvent`, important, most recent).
    With more, a tap lists the enabled outputs in the system's order, with the one in use ticked.
  - **A pick** reopens the call's audio graph on that output (`VoiceAudio.UseOutputAsync`). The voice queued and the
    microphone's frames carry on across it. An output that can't open leaves the call where it was.
  - **The output picked going away** mid-call (unplugged, turned off, or the graph's `AudioDeviceLost`) takes the call
    back to the default once, and the label follows (`OutputFallback`). The watcher's removal of the output picked, or
    its update turning it off, is read again after 1.5 s before the call moves (`FallBackIfPickGone`,
    `OutputFallback.ReadAgainAfter`, as the Mac): a Bluetooth reconnect or a profile change that takes a headset off the
    list and puts it back keeps the call on it. The graph's own `AudioDeviceLost` doesn't wait. A loss counts only for the graph
    it was raised on (`VoiceAudio.Generation`): an unplug that both removes the device and loses the graph reopens the
    audio once, and a loss queued before a pick finished never undoes the pick, since the switch back runs only while
    that graph is still the one open. A way back that doesn't open is tried once more after 1.5 s
    (`OutputFallback.TryAgainAfter`, while Windows settles its new default). Failing twice, the call says
    `voice.call.unavailable` under the buttons, read out, and the line stays until a pick or a way back opens
    (`OutputFallback.After`). A pick, or the call ending, in between leaves nothing to say.
  - **No quantum reads a closed graph:** the new graph is the open one before the old one closes, and each graph's frame
    reads and its close share one lock (`QuantumGuard`). A close waits for a quantum already reading, both the
    microphone's frame and the speaker's, and none reads after it, so the graph is stopped and disposed with nothing
    inside it.
  Any other refused start says tafs cloud's own line under the thread, else `voice.call.unavailable`. A start waits at
  most 15 s for tafs cloud (`VoiceStart.Within`, `VoiceStart.AskWithinAsync`, as the iPhone's): one sent over a line
  that dropped says `voice.call.unavailable` then and Talk can be tapped again, never after the requests' 70 s.
- **The call's audio** (`VoiceAudio`, `VoiceLink`): the microphone is opened before a call is asked for, so a refused or
  missing one says so (`voice.call.mic_refused`) and spends no minutes. One audio graph at 24 kHz mono, for
  communications; the microphone goes out in 100 ms frames of 16-bit PCM; the voice is played as it comes, and a flush
  drops what's queued. The relay's socket opens only the start's `wss://` address. It has 30 s to open,
  each dial at most 25 s: a relay waking from zero takes about 24 s. A first dial that fails before it opens is dialled
  once more, 1 s later, and never again after a socket opened (its hello has used the ticket); the call says Connecting…
  throughout, and End call stops it before any hello. Each failure leaves `voice_socket_failed status=… opened=…
  after_ms=…` in the debugger's output, numbers only. Then the hello first, within 5 s. An
  `ended`, or a message that isn't one (not JSON, no type, or a named type not as the contract says), ends the call; a
  type the contract doesn't name is read and left, never a hang-up (`FromRelay.Other`), so a type the relay adds later
  can't end a call on an app built before it. End call sends `hangup`. Ended, why stays on screen a
  moment, then the chat, landed at its newest even if it was scrolled up before Talk (`CallLanding`, once; as Android and
  the iPhone); `consent` asks consent A again at the next tap; `signed_out` signs out.
- **A locked screen ends the call** (as on the Mac): while a call lasts, from before its socket opens to its end, the page
  listens for Windows' session changes, for sleep and for its window (`SystemEvents.SessionSwitch`,
  `SystemEvents.PowerModeChanged`, `MainWindow.HiddenChanged`). A lock, the session leaving the screen (another person's
  session takes it, a remote session drops), a log-off, the computer going to sleep, or the window minimised or hidden
  (`CallLock.OutOfView`) ends it as End call does: `hangup` sent and no microphone frame after it, the socket, microphone
  and speaker closed, the screen gone (`CallLock.Ends`, `EndCallForLock`). From the tap on Talk, a lock, sleep or the window
  out of view while the microphone or tafs cloud is asked is kept (`StartLock`): the start's answer then opens nothing, no
  call screen and no socket, and the microphone opened for it is closed; read once more once the call's own listeners are
  on, so nothing slips between the two. Unlocking, waking or the window back starts nothing; a new call is a new tap on
  Talk. Made small, or behind another app, it goes on, with End call in the bar.
- **The call made small** (design/voice-f-mockup, "During the call, made small"): the chevron at the call's top start
  (`voice.call.minimize`, drawn only once that line is in the app's words) makes the call a bar over the taf's chat; it
  never ends the call. The bar, dark in both themes: the taf's face calling, the status over the call's time (0:42,
  then 1:02:03 past the hour, `VoiceSocket.CallTime`), as one button named `voice.call.bar_label` that opens the full call again;
  Mute; and End call. Talk is hidden while a call is on, made small or not. The chat under the bar lands at its newest
  (`CallLanding.CallMadeSmall`) and is read again at each turn's end (`Call.TurnEnded`: the call went from the person's
  side to the voice's, or back), so the call's turns show as they're said.
  Its screenshots (`taf-talk-call-small`, `taf-talk-call-muted`) are of a call connected and listening, at the mockup's
  0:42 and 0:58, as no relay answers a screenshot.
- **Mute:** the microphone's frames go as silence of the same length, never none, and the relay is told once each way
  (`{type: mute, on: true | false}`, `VoiceSocket.Mute`), before the next frame or at the counts' next tick when no frame
  comes; a call never muted sends none. The relay then waits 5 minutes of quiet from the mute, not 30 s. The status says
  Muted (`voice.call.muted`), never Listening, until Unmute; a new call starts unmuted.
- **A call's zone and its microphone's counts:** the start's body carries this PC's zone (`time_zone`, IANA, as
  `AccountTimeZone.ThisPc` names it; none where Windows' zone has no IANA name), and every POST to tafs cloud's two hosts
  carries it as `X-Time-Zone` (a message to a taf, streamed or not, a card's answer), never a read and never KIFF:
  tafs cloud reads a call's zone from it, and sets the account's own zone only from a read of its setup. While the call
  is open, every 5 s the socket sends `{type: mic}` with the relay's keys (`MicCounts`, `VoiceSocket.Mic`): frames heard,
  those that were whole PCM and their bytes, those that weren't, the sends and failed sends, `processed` 1 (the
  microphone opens for communications), the loudest sample so far, and the taf's voice: frames the speaker took
  (`played`) and frames it couldn't (`play_dropped`: no speaker, or End call already tapped), each a whole number from 0
  to 2^31−1. So the relay's end says whether the taf was heard here, or whether no voice came.
- **This build, to tafs cloud** (`AppBuild`): every request to tafs cloud's two hosts, reads included, carries
  `X-Tafs-App: windows/<x.y.z>`, this build's three numbers as the update check sends them. tafs cloud gives Talk, and a
  call's voice turns in the chat, only to a Windows build at or past the one it names, and none to a request without it.
  Every `HttpClient` in the app is made over `AppBuild.Handler`, which puts it only on tafs cloud's hosts over https:
  never KIFF, storage, a download's link, GitHub or the relay. The handler sees the request as the app made it, and .NET
  carries every header but `Authorization` on a redirect. `KiffHttp`'s clients to KIFF and tafs cloud (`Client`,
  `Patient` and `Streaming`) follow no redirect, for the trace each request there carries
  ([The trace on each request](session.md#the-trace-on-each-request)), so a 3xx from tafs cloud reads as its status.
- **A call's turns in the chat:** a taf's own chat asks for them (`?spoken_turns=1`, `TafChat.Path`), the person's
  (`from: owner, spoken: true`) and the voice's (`from: voice`), and reads them as said in the call
  (`ChatFrom.OwnerSpoken`, `ChatFrom.Voice`), never as typed and never as the taf's. The person's are drawn in their own
  bubble, the voice's full width under "The voice" (`voice.turn.voice`), never the taf's name, and each under "Said in a
  call" (`voice.turn.said_in_call`), as plain text with no link, menu, report or pin (`TafChat.Said`,
  `ChatViews.SaidMark`). Nothing that reads the owner's messages or the taf's answer counts one: it never answers a card,
  never takes a message on its way's place, can't be reported and is never a run's start. Coach and a trial's thread
  never ask for them, and Coach leaves out a turn marked spoken. A sender this build doesn't know (one added later) is
  still left out of the thread, never the thread with it (`CoachThread.Known`): a newer tafs cloud can't empty this
  build's chat.
- **Not yet:** the face's motion with the voice's level, and a stop tap (no design draws one).
- CI's `taf-talk`, `taf-talk-consent` and `taf-talk-call` read the contracts with the taf's thread saying it can take a
  call (`ci/taf-talk.py`), and `voice-call.json` for the account, consent A's yes and the call. CI's `taf-talk-long` is
  Talk over a thread longer than the window (`ci/taf-talk.py --long`), opened at its newest: the last message ends above Talk.
- CI's `taf-chat-turns` draws a call's turns in the taf's chat, as the voice F mockup's "After the call" frame
  (11 Dec): the contracts, with the taf's thread holding that frame's turns (`tests/fixtures/taf-chat-turns`).
