# Account

Account is the iPad's `SettingsView`, as in the reference set's `account.png`. The core is
`Tafs.Core.Account.AccountScreen`; `AccountPage` builds it from rows in the grouped list's style (see
[connect apps](connect-apps.md)).

The sections, in the iPad's order:
- **Your account:** Mode, as Sample data, Signed in with KIFF, or Signed out.
  - **The KIFF account**, once `GET /v1/me` is read (`KiffAccount`, as the iPad's `KIFFClient.Account` and `AccountView`):
    KIFF account (its name, else its slug), Account id (only when it differs from the name), Signed in as (the email,
    left out when the account is named after it, as `AccountLines.signedInAs`), and Time zone (KIFF's, else UTC).
  - **Use this Windows PC: Europe/Paris,** under Time zone when the account's differs from this PC's (Windows' zone as its
    IANA name), for a session KIFF lets change it (`account.settings`, or a KIFF that lists none) and never a view-only
    one (`KiffAccount.Offered`), as the iPad's "Use this iPad": Windows Hello asks first ("Set your account's time zone to Europe/Paris"),
    then this session's TPM key signs KIFF's `PUT /v1/me/time-zone` as a signed setup call (`KIFF-Device-Signature` over
    `kiff.request.v1`). On a PC with no passkey and no Windows Hello, the same words are asked in the app
    (`DeviceConfirm`), since that key asks nobody. Closed or failing, nothing is sent ("The time zone didn't change."); KIFF refusing says the app's
    line.
  - **Then tafs cloud moves the schedules,** as the iPad's `syncTimeZone`: once KIFF has the zone, `POST /v1/account/time-zone`
    (no body) moves every recurring schedule of the account's tafs to it. If it can't yet, the zone is still changed and
    "The account's zone changed. Its schedules couldn't be updated yet:" says why. Then the account and Home are read again.
  - **Any zone** (the iPad's `TimeZonePicker`): for the same sessions, Time zone opens its list, "Use this Windows PC: …" first,
    then tafs cloud's zones (`GET /v1/time-zones?q=`), searched there a moment after the last key ("Find a time zone"),
    the account's marked with a check. One chosen is set as this PC's is, behind the same Windows Hello and signature. A
    list that can't be read says so in red ("Time zone couldn't be read:" and why).
  - **Delete account…,** in red, for someone KIFF lets delete it (`account.delete`, or a KIFF that lists none) on a session
    that isn't view-only, as the
    iPad's `DeleteAccountView` (App Store guideline 5.1.1(v)): its warning, what goes (tafs, runs, chats and notes; Cards
    and keys; app sign-ins; KIFF records after 30 days), and "You confirm with Windows Hello. Other devices sign out too."
    Then, in the iPad's order (`AccountDeletion`): Windows Hello ("Delete your account"); KIFF's approval window that
    planque's erase is signed in, opened now, before anything is erased (the open one, else one Windows Hello with this PC's
    passkey; `ConnectFlow.OpenDeleteAsync`); tafs cloud erases every taf (`POST /v1/account/delete`, `{done}`); planque
    forgets the connections (`DELETE /v1/accounts/{tenant}`, signed `v2` by this device in that window, opened again once if
    it ended meanwhile; KIFF refusing that second window leaves the connections, with KIFF's words); KIFF, last (`POST /v1/me/delete`, signed by the TPM key as a setup call). Windows Hello closed on
    the window, or KIFF refusing it, erases nothing anywhere ("not erased" with KIFF's words for a refusal). A PC with no
    passkey can't open a window, and planque refuses a computer's erase outside one, so it says this device can't approve,
    before Windows Hello, and sends nothing. Each later step that fails says which part is left (only the owner can, not
    erased yet, connections left, KIFF didn't delete), and trying again goes on from there. Deleted, this PC forgets the
    session as a sign-out does and opens sign-in.
  - **In the sidebar,** under Account: the person's email, else the account's name, once read. Narrator reads both.
  - **View only**, with Add this Windows PC, shows exactly when the kept session's `approval_mode` says view ([the session](session.md)).
- **People & apps,** for a KIFF account: People & groups, Devices, and Connect apps, which opens the sidebar's screen.
- **Plan:** Plan & usage, which opens its screen, and Buying, which opens Settings → Buying (below).
- **Coach,** once tafs cloud's setting is read (`Suggestions`, `GET /v1/me/suggestions`): Show suggestions, a switch with
  tafs cloud's words for what it does now. Only someone who manages the account's tafs (`cards.manage`) can change it
  (`PUT {show}`); refused, why shows in red.
- **Your data and the AI,** after Theme, once read (`AiConsent`, `GET /v1/me/ai-consent`), every word tafs cloud's: given,
  its line and Withdraw in red (`DELETE`); not given, its title, which opens its screen (its lines, Allow for the version
  read with `POST {version}`, and Not now). A change that isn't taken says why in red.
- **The consent's screen, outside Account** (`ConsentDialog`, as the iPad's `AIConsentView`):
  - **Read with each session:** not given, its screen is put up, unless Not now was answered this session (the iPad's
    `loadAIConsent` and `aiConsentPutOff`). A tafs cloud without the route asks nothing.
  - **A yes at an earlier version** (`given_version`, with tafs cloud's `upgrade`): asked again once, as Android's, with what's
    new on top and the current version's lines under it (`AiConsent.UpgradeDrawable`). Allow gives the yes at the current
    version; Not now keeps the earlier yes and posts `POST /v1/me/ai-consent/upgrade-seen {version}`, so no device asks
    again for it. Nothing is refused meanwhile, so only this brings the screen up for it.
  - **On a refused turn:** any route tafs cloud refuses with `ai_consent_required` and a consent it can draw
    (`CloudRead.ConsentRequired`, the iPad's `.aiConsentRequired`) puts the screen up there and then, whatever was put off.
    This covers a message to a taf or to Coach, and a card's answer.
  - **Allow** sends the version on the screen. An older screen's yes is refused (409) with the new words, which show in
    its place. Any other refusal says why.
  - **One at a time:** a screen already up, or another dialog, leaves the next one to the next turn that asks.
- **Alerts:** a row that opens. The alerts themselves aren't built yet.
- **Theme:** Light, Dark or System, the iPad's segmented control. It sets the window's theme, and it's kept for the
  next launch (`ThemeChoices`), as the iPad keeps `tafs.theme`.
  - **Where:** one word (`light`, `dark` or `system`) in `%LOCALAPPDATA%\tafs\theme`, beside the session. It's written
    beside the file and moved over it, so it's whole or not there.
  - **What can't be read** is the system's. A theme that can't be kept still shows now.
  - **At launch,** `--theme light|dark` wins, for CI's screenshots. A screenshot never reads what this PC kept, so the
    same command gives the same picture anywhere.
- **Language:** the app's language, by its own name ("Français"), and Change language, which opens the app's own picker,
  as Android's:
  - **"Language"**, with "This Windows PC's language" first (`settings.language_device`), then English, Deutsch, Français,
    Español, Italiano, Português, Nederlands and Polski, each named in itself (`AppLanguage.Named`), the current one marked.
  - **Choosing one** keeps it in `%LOCALAPPDATA%\tafs\language` (a bare code; this PC's language removes it) and starts tafs
    again at once in it (`AppInstance.Restart`, else a new process), still signed in, since the session is kept. The one in
    use changes nothing. A choice that can't be kept says so and changes nothing.
  - **At launch,** `--lang` wins (screenshots), then the kept choice, then Windows' languages (`AppLanguage.Resolve`). A
    kept code tafs doesn't ship is ignored. tafs cloud and KIFF follow at once, through `Accept-Language`.
- **How it works:** one section: the sign-in's line for this Windows PC, then the first pages again, each
  opening where it's tapped.
- **Each explanation sits beside its action, the same on every app** (`HelpSections`): what a Chrome does for tafs under
  People & apps' Chrome row, only where planque offers Chromes; "Never give this code to anyone" in the sign-in section,
  under the emailed-code setting, only where KIFF can send one. No section of explanation alone, with nothing to do there.
- **Legal:** Terms and Privacy policy. They open tafs's pages, which are in English only for now, so outside English each
  row says so ("Conditions (en anglais)", from `settings.legal_in_english`).
- **About:** Version, "1.0 (1)" from the app's version, and the tagline.
- **Account actions:**
  - over the sample: Sign in with KIFF, and Clear the sample in red, which starts the app again without it;
  - signed in: **Sign out**, in red, asked first ("Sign out of KIFF?", with what it does to this Windows PC). Signing out
    ends the session at KIFF (`POST /v1/auth/device/logout`) and forgets the kept session, once KIFF has ended it: a 2xx, or
    a 401 (it had ended it already), as the shared flow says (`contracts/flows/sign-out.json`, `KeptSessions.Forgets`).
    Any other answer (KIFF refused or failed), or none (not reached), keeps this PC signed in, with its session and key, and
    says "Sign out didn't go through." with KIFF's answer in the app's own words (`KeptSessions.NotSignedOut`), so a session
    KIFF still holds is never forgotten here while it goes on working. It ends the session, never the
    device: this PC's device key stays in the TPM, as the phones and the Mac keep theirs, so signing in again here is the
    same device to KIFF, never a new one. A pairing's own key goes, whatever the store did (in a `finally`), since KIFF never
    takes a key that's already a device's again (`KeptSessions.KeyGoes`). Then everything read as that session goes, as the iPad's `forgetSession`
    (`MainWindow.ForgetSession`, the same reset a new sign-in runs first): Home's list on the Overview and under Your
    tafs, the pages' reads and Setup's proof, this device's id, the Record's lines and its KIFF read, and Coach's
    thread, answers, sending, and the grants and drafts its approvals read. A read the
    session started that lands afterwards is dropped. The window then opens sign-in. If Windows refuses to forget the session, it
    says "Sign out didn't go through" with Windows' error code only, and stays here to try again.
  - signed out: Sign in with KIFF.

## Buying (`BuyingProfile`, `BuyingPlaces`, `BuyingPage`)

The account's buying profile, as tafs cloud keeps it (`GET` and `PUT /v1/me/buying`, kiff/tafs `docs/buying.md`). It's
what a buying taf's Card is drafted from, and it gives no taf anything on its own.

- **Who orders are for:** the buyer's name, the email shops write to, and a phone.
- **Deliver to:** 1 to 5 addresses, each removable, with Add an address.
- **Invoices:** the name, the address (or the same as the first delivery address) and a tax ID, with the help line
  for a company or for a person.
  - The tax ID is checked as tafs's `contracts/tax-ids.json` says (`TaxIds`): by the invoice country's shape, read as ASCII
    where a phone typed it otherwise (full-width forms, the ideographic space, Arabic-Indic digits), with the table's
    separators left out and its letters upper-cased as in English, as tafs cloud does (the dotless ı as I, ß and the ﬀ to
    ﬆ ligatures as their letters: `TaxIds.English`), and kept as typed. A company in a country the table says has no business tax ID (`name: null`,
    such as the Cayman Islands) isn't asked for one; a country the table doesn't list still asks.
- **Where the shop's documents go:** Files, a drive (a connected app and a folder), an accounting app, or another taf.
  - The taf and the connected app are chosen from tafs cloud's list (`GET /v1/me/buying/places`, kiff/tafs
    `contracts/buying-places.json`), by id and by grant, never typed. Whether the account is a company comes from that
    list too.
  - The profile and the list are read together: a form drawn without both could name a place the `PUT` refuses.
  - An empty list says so under its choice (`buying.documents_no_taf`, `buying.documents_no_connection`). A list tafs
    cloud couldn't read says `buying.unavailable`, never "none".
  - With the connections unread, a kept drive or accounting place keeps its grant while its kind is unchanged
    (`BuyingPlaces.GrantToSend`), so a
    change elsewhere in the form still saves. A list that was read is the whole choice.
  - A name is drawn without the code points that don't show (`BuyingProfile.Hidden`).

**Who.** Only whoever manages billing (`billing.manage`) gets the form. Anyone else, and a 403 from tafs cloud, reads
why (`buying.error.forbidden`).

**A profile kept by a newer tafs.** A Save sends the whole profile, so the form is drawn only over one this app reads whole:
sent back unchanged, it's the same, field for field (`BuyingProfile.Whole`). With an address, a place or a field it can't
read, the page says a newer tafs is needed (`coach.card_other_device`) and draws no form, so nothing unread is erased.

**Saving.** Save checks the whole profile first, as tafs cloud does: every case of kiff/tafs
`vectors/buying-profile.json` is walked by the tests. A refusal shows in the app's words (`buying.error.<code>`). The
`PUT` carries the version the form was read at. A change drafted on an older version is refused (409 `stale`): the form
is read again as it now stands, and says so (`buying.error.stale`). It never sends the older draft over the newer one.

## Alerts (`AlertPrefs`, `AlertsScreen`, `AlertsPage`)

Ported from the iPad's `NotificationSettingsView` and `LockScreenAlert`, for this PC's own alerts (the notifications a
held call raises while tafs runs, `needs-you.md`).
- **What an alert looks like:** the iPad's two, on the raised colour with corners of 18. Each has the mascot, its title
  and line, and the sound mark: "Chargebacks needs you" with sound, and "Refunds answered maria@…" silent. Narrator reads
  "With sound: …" or "Silent: …".
- **For a KIFF account:**
  - **"Alerts on this Windows PC"** is on only when the person turned it on for this account and Windows allows tafs's
    notifications.
  - **Turning it on** checks Windows first, as the iPad asks the system. Refused, it says "Allow notifications for tafs in
    Settings, then try again." with a link to Windows' notifications settings, and stays off.
  - **The choice is kept for each account** (off until turned on, as the iPad's `alertsEnabledKey`), so an account never
    inherits another's.
  - **Needs you offers it too** (the iPad's `AlertsCard`, as Windows has it): while this account's alerts are off here,
    for someone who answers the account's holds on a PC with the session's device key (`AlertsScreen.Offers`), a card at
    the top says "Know the moment a taf needs you" and "Get an alert when a taf needs you", never "even with tafs closed".
    Turn on alerts is this switch: Windows is asked first, and if it refuses, the card says where to allow it (Open
    settings). On, the card goes. There's no offer sheet after sign-in.
  - Both choices are kept beside the session, in `alerts.json`.
  - **Sound** ("For a hold or a halt only") is the PC's, on until turned off. It's off and greyed while alerts are off,
    and keeps its choice for when they're back. With Sound off, it goes to Notification Center without a banner or sound,
    as the iPad's passive alert (`PushDelegate.swift:81-82`).
- **Not here, as on macOS:**
  - the footer, which says this device tells you "even with tafs closed": on Windows an alert comes only while tafs
    runs;
  - "What alerts you", which tafs cloud keeps per phone's push token, and this PC has none;
  - Haptics, the phone's.
## People & groups (`People`, `PeoplePage`)

Ported from the iPad's `PeopleGroupsView`, `GroupNameSheet`, `AddToGroupSheet`, `refreshPeople` and `changePeople`, first
in **People & apps**.
- **The read:** `GET /v1/groups`, `GET /v1/tenant/members` and `GET /v1/me` as the session, when it opens and every 20
  seconds while open. A group needs its id, name, members and agents; a person their subject, role and status. A field
  of the wrong kind fails the read, which says "People and groups couldn't be read." with why, over what was shown.
- **The account line:** "Acme · 2 people", counting only the people on the account now, or the count alone when the
  account is named after the person's email.
- **Each group:** KIFF's default group first, as "Everyone" in the app's language, then by name. Its name, 15 semibold,
  over what it uses, 12 dim: "Uses Invoices and Refunds", only the agents that are the account's tafs, or "Uses no taf
  yet".
- **Each person:** managers first, then by email. Their initial on a raised circle, their email (else KIFF's id for
  them), and "Manager" in amber or "Member".
- "No groups yet." once read, with no groups and no error.
- **The changes** (P24, `PeopleChanges`), on a PC that approves; elsewhere People only reads. Who sees what, as the
  iPad's and as KIFF allows:
  - **+ Group** by the title, and each group's ⋯ with **Rename** and **Delete**, for whoever manages people (KIFF's
    `members.manage`). Never on KIFF's default group, which is everyone on the account.
    Create and Save stay off while the name, as typed, holds a character from the shared `hidden` list (one that
    draws nothing or can't be seen), as KIFF refuses them in its shown name.
  - **+ Add someone to Support** under a group, for whoever manages it (they manage people, or they're its manager),
    on a PC whose passkey approves (see below).
    It opens the account's people not in it yet, each one tap, with **As the group's manager** first for whoever
    manages people; or "Everyone on the account is here."
  - **Each person's ⋯** (and right-click): **Make the manager** or **Make a member**, for whoever manages people on a
    PC whose passkey approves;
    **Remove from Support**, for a group's manager over its members, or for whoever manages people over anyone.
  - Naming asks for a name (Create or Save only with one, trimmed). Delete asks first, with what deleting does.
- **Adding someone, and a role change** (`PUT /v1/groups/{id}/members/{subject}`) are approved as a share is, since
  they give someone the use of every taf shared with the group, and a manager can add others in turn. This PC's
  passkey asserts over exactly that request behind Windows Hello naming it ("Add cy@x to Support"), and it goes with
  `KIFF-Passkey-Assertion`, never this session's key in its place. On a PC with no passkey, neither is offered, as
  Share isn't.
- **Every other change** (`POST /v1/groups`, `PATCH` or `DELETE /v1/groups/{id}`, and `DELETE
  /v1/groups/{id}/members/{subject}`) is the person's act behind Windows Hello, naming it ("Rename Support to Help"), as
  Your step asks it. Then this session's TPM key signs exactly that request (`KIFF-Device-Signature`,
  `kiff.request.v1`), as KIFF asks of a phone for these routes. A removal sends and signs no body. **On a PC that
  doesn't approve,** making and renaming a group are asked and signed the same way (in the app's own words where there's no
  Windows Hello, `DeviceConfirm`); deleting one and taking somebody out KIFF takes from an approver alone, and aren't offered.
- **Then** everything is read again. Windows Hello closed says nothing. A refusal says "Rename Support to Help didn't
  go through." with KIFF's reason in plain words, over the list. One change at a time.

## Export my chats (`ChatsExport`, `ShareFiles`)

Ported from the iPad's `ExportChatsSection` (ExportChatsView.swift), `AppModel.exportChats` and `TafsCloud.exportChats`
/ `splitExport`, for a KIFF account, after Language.
- **The read:** `GET /v1/me/chats/export` from tafs cloud, as the session. `readable` is the text file; the rest is the
  JSON file, indented, its keys sorted at every level, slashes and letters left as they are. A refusal that says why in
  the person's words (tafs cloud's `words`, as for more chats with one taf than one export takes, 503
  `export_too_many_chats`) says those. A refusal with no `words` says what its status means after "Your chats weren't
  exported.", as Android's `ErrorWords.of` and the Mac say it (`SiteSignIn.Plain`): a 5xx "It isn't working on our side
  right now", a 401 "You're signed out. Sign in again", a 403 not allowed, a 429 busy, else ours; tafs cloud's `error`,
  English and for the code, is never shown. An answer that isn't an export is ours. Only a read that didn't reach tafs
  cloud says "Your chats weren't exported. Check your connection and try again."
- **The files:** `tafs-chats.json` and `tafs-chats.txt`, in tafs's folder under Windows' temporary folder. It's removed
  and made again at each export, and removed at every session change (sign-in, pairing, sign-out), so a person's chats
  don't stay on this PC after them. Files Windows won't write say "this Windows PC couldn't save the files."
- **The row:** "Export my chats", with a spinner and "Preparing your chats…" while it's made, and "Try again" after a
  failure, with why in red. Once made, Windows' share sheet opens with both files, and "Ready: tafs-chats.json,
  tafs-chats.txt. Share again" opens it again. The footer says what's in it and that only they can export it.
- **Differences:**
  - The iPad's share and save sheet is Windows' share sheet, which shares to apps and nearby devices.
  - The JSON's layout is .NET's indented one (`"key": value`), where Apple writes `"key" : value`; the content and key
    order are the same.
  - The iPad writes with iOS's file protection, which Windows has no counterpart for in the temporary folder.

## Download my data (`DataExport`)

Built to `design/download-my-data-mockup`, as the phones' row. tafs cloud builds the .zip (`POST`/`GET /v1/me/data-export`),
and this PC shows what tafs cloud says.
- **Where:** for a KIFF account, "Download my data" takes Export my chats' place once tafs cloud answers the read. A 404
  (`data_export_off`, or a tafs cloud from before it) keeps Export my chats, and so does a first read that didn't go
  (offline, a 500): until tafs cloud says where the download stands, Export my chats stays (`DataExport.KeepsExport`).
  With it, Delete account says first that the data can't be downloaded once the account is deleted.
- **The tap:** `POST /v1/me/data-export` with planque's read proofs, `{"planque_signatures": {"mine", "account"?}}`. Each is
  signed now by this PC's TPM device key, with no Windows Hello, over planque's own request: `GET
  /v1/accounts/{t}/export/mine` always, and `GET /v1/accounts/{t}/export` only for someone KIFF gives `account.export`. A
  view-only session or a key that can't sign sends none, as the phones', and tafs cloud leaves planque's part out. This PC
  never calls planque's export itself.
  - For that admin, the tap also carries `kiff_signature` (`DataExport.KiffSignatureAsync`), as Android's from 192: the same
    key, with no Windows Hello, over KIFF's `GET /v1/me/export` with no body (`kiff.request.v1`, `t=…,v1=…`). It's signed
    last, after planque's proofs, so its time is fresh when it goes, and on its own, so a key that can't sign it leaves
    planque's part as signed. tafs cloud passes it to KIFF as it came, and the .zip gets the account's KIFF part. A
    view-only session signs it too: it approves nothing, and KIFF refuses a view-only desktop's export unsigned and serves
    it signed. A member or a key that can't sign sends none, and README.txt says that part is exported on kiff.dev. This
    PC never calls KIFF's export itself.
- **The row, by status:** Preparing, with a spinner and "You can leave this screen", read again every 5 s while Account
  shows (`DataExport.KeepsReading`). A read refused while it's preparing (401 or 403, `DataExport.Refused`) says why
  under the row and stops reading: 5 s later it would get the same answer. It reads again when Account shows again. A
  read that didn't go for another reason (offline, a 500) adds nothing under the row (what was there stays) and keeps
  reading, as the phones and the Mac do: one missed read is noise, and words under "Preparing…" would read as the
  download failing (`DataExport.PolledWhy`). A Save that finds it preparing again reads every 5 s too. Ready, with its size and Save. Failed, or a
  ready whose link isn't plain https, says it couldn't be prepared, with Try again. A status this PC doesn't know reads
  as none, and the tap is offered again.
- **A tap that got no answer** (offline, or timed out, `DataExport.StartAsync`) may still have reached tafs cloud, so the
  state is read once: preparing shows as preparing, and the offline line only when that read gets no answer either.
- **A refusal** (`DataExport.Why`): tafs cloud's `words` when it sends them, in the person's language. With none, the
  status's plain line, as the phones and the Mac say it: an expired session (401) is "You're signed out. Sign in again."
  (`error.youre_signed_out`), 403 is not allowed (`error.not_allowed`), not reached is the offline line, and anything else
  (a 410 for an account being deleted, a 500) says the download couldn't be prepared (`export.download_failed`). Never
  tafs cloud's `error`, which is English and for the code.
- **Save:** it's under way from the tap, as on the phones and the Mac: Save shows its ring while the dialog is up, the link
  is read and the file comes, so a second tap opens no second dialog and no second download, and every way out offers Save
  again (`SaveDataAsync`). Windows' save dialog comes first. Then a fresh read gives the link (it lasts a minute), and the .zip streams
  into `<name>.part` beside the file picked: https only, no session, no redirect, never held in memory and written
  nowhere else. The part replaces the picked file only once the download is whole and the session that started it is
  still the one signed in. A save that doesn't finish removes the part and leaves the picked file as it was. If that fresh
  read finds the download no longer kept (its 24 hours are over, or a new one replaced it), the row shows the tap again with
  the shared line "This download is no longer kept. Start a new one from Download my data." (`export.download_gone`), as
  the phones and the Mac say (`DataExport.SaveRefused`). A save that had its link and didn't finish says why in the
  shared lines (`DataExport.SaveFailed`): a download that stopped (a link run out, no network, a sign-out) is "Your data
  didn't download. Check your connection and try again." (`export.download_stopped`), and a file this PC couldn't write
  (a full disk, a place it may not write) is "Your data wasn't saved: this Windows PC couldn't save the file…"
  (`export.download_not_saved`). `KiffHttp.DownloadToAsync` keeps the two apart: its own failures come back as false, and
  a write that fails is thrown to the page. Never `error.ours`, and never the system's own message.
- **Differences:** there's no Share, which would write the .zip somewhere before the person picks where it goes.

## Devices (`Devices`, `DevicesPage`)

Ported from the iPad's `DevicesView` and `KIFFClient.Device`, opened from **People & apps**, which shows for a KIFF account
(the iPad's `SettingsView`):
- **The read:** `GET /v1/me/devices` as the session, as the iPad's `refreshDevices`. Each device needs its id. Its name is
  KIFF's `display_name` in the app's language, else the name it gave at sign-in, else "A device". Last used is
  `last_used_at`, else `last_seen_at` for a session from before devices. A field of the wrong kind fails the read, which
  says "Couldn't load your devices." with why, in the iPad's plain words (`KiffErrors`, its `KIFFError` and `PlainError`):
  signed out of KIFF for a 401, else the app's line for the status, never KIFF's own reason.
- **Each row:** the name, 15 semibold, and "Last used 3 hours ago" or "Not used yet", 13 dim. On the right, "This device"
  for this PC.
- **Last used** is written as Apple's `RelativeDateTimeFormatter` writes a past time in full, in each shipped language
  ("3 hours ago", "il y a 3 heures", "3 godziny temu"). .NET has no such formatter (`RelativeTime`). The unit is the
  largest with at least one, counted from the time elapsed: a month is 30 days and a year 365, where Apple counts
  calendar units.
- **The footer:** what signing a device out does, and that this PC signs out with Sign out of KIFF.
- **Sign out, for another device** (P11), is an approval at KIFF (`DELETE /v1/me/devices/{id}`, in its phone approval
  rules), as the iPad's `prepareRemoveDevice` behind Face ID. On a PC whose own passkey approves, each other device has
  Sign out in red. It asks first, "Sign Laptop out?" ("Sign this device out?" for one with no name). Then this PC's
  passkey approves exactly that `DELETE` behind Windows Hello (`KIFF-Passkey-Assertion`, `AccountRemoval`), and the list
  is read again. Windows Hello closed: "Cancelled. Nothing changed." A refusal: "Sign Laptop out of your account didn't go
  through." with KIFF's reason, at the top. A PC that can't approve shows no Sign out, and Android's line says why under
  the list: "To sign another device out, use a device that can approve."
- **Passkeys** (P11, `Passkeys`), as the iPad's section, from `GET /v1/me/passkeys`: each by its name, else "A device";
  a computer's own (with a `device_id`) says "Goes with its computer" and has no Remove, since it's removed with its
  computer. Remove, for the person's own, shows for an owner or an admin (`GET /v1/me`'s `role`) on a PC that approves.
  It asks "Remove iPhone?", then approves `DELETE /v1/me/passkeys/{id}` the same way. When removing it leaves no passkey
  that can approve (every one KIFF lists counts, a computer's own included), the question says so under it
  (`settings.devices.passkey_remove_last`): it warns and
  never refuses, since a lost or stolen passkey is when Remove is most needed. Sign out's question shows the device's last
  use under it, so two devices with one name read apart. A failed read says "Couldn't load
  your passkeys." with why. **Add a passkey** stays the phone's, by KIFF's rule (`approval_key_required`): registering one grants approval authority, which starts on the phone, so KIFF refuses it from a computer's passkey.
- **Not for Windows:** the iPad's **Add a device** (`PairComputerView`), where a phone adds a computer by its code. On
  Windows, this PC is the computer, and it's added from the phone.

- **Read again** when it opens, after each change, and when the window comes back (the iPad's on its scene's return), so a
  device or passkey added on the phone meanwhile shows without leaving Devices.

**Not yet:**
- **The KIFF account's rows**, from `GET /v1/me`:
  - KIFF account (its name, opening its details);
  - Signed in as (the email), as its own row, shown only when the account isn't named after it;
  - the plan, from `plan_line` in `plan_tone`'s colour.
- **View only from `GET /v1/me`** itself: today it comes from the token's `approval_mode`, kept with the session.
- **The KIFF-only sections:** the rest of People & apps (Connect apps), Coach's suggestions, the AI-data consent, the time zone and Your chats.
