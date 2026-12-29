# The Windows app (`src/Tafs.App`)

WinUI 3 on .NET 8, unpackaged (`WindowsPackageType=None`): team builds only, until the signing
certificate is decided. It builds with plain `dotnet build`, no Visual Studio:

```
dotnet run --project tools/Tafs.Ci -- sync
dotnet build src/Tafs.App -c Release -p:Platform=x64
```

The build refuses to start without the words: they're copied from `shared/` (the pin) into the app's
`Strings/` folder, never into the repository.

## The shell

One sidebar for the whole app, as on the iPad ([the sidebar and the Overview](home.md)):
- the mascot and "tafs", which open the Overview;
- Needs you, Record, Calendar, Plan & usage, Connect apps;
- Your tafs;
- Coach and Account at the foot.

The chosen screen opens beside it. The colours are the iPad's `Theme.swift`, light and dark (`Theme.xaml`), and they follow Windows' setting. The chosen row is a rounded fill, as on the iPad.

What a page draws in code takes the page's own theme (`ChatViews.ThemeBrush(ActualTheme, …)`), never the app's, and the page draws it again on `ActualThemeChanged`. So a page that turns dark after it drew (a dark screenshot, or Account's Appearance) never keeps a light panel or dark ink. That includes a taf's whole Activity, an item open over it and the tab shown (Chat, Card or Setup), Files, Calendar and Usage. `ThemeBrushTests` fails any page that draws in its own theme with no redraw.

The app's icon is the mascot (`Assets/tafs.ico`, 16 to 160 px, made from `mascot.png`), in Start, the taskbar and the title bar.

The shared controls are the iPad's:
- **An outline button** (Pause, Connect, Add this Windows PC, Revoke) is the iPad's `OutlineLook`: its edge in the ink at 40% (`TafsInkLine`), 48 high. Revoke's edge is the red at 40% (`TafsNoLine`).
- **A segmented control** (Day / Week / Month, Last / This period, Theme, a taf's tabs) is the system's: a capsule track in the system grey (radius 17), and a capsule segment (radius 15). In dark the chosen segment is the system's #636366, so it stands out from the track.

Built so far:
- [Sign in with KIFF](sign-in.md), its session kept across launches ([the session](session.md));
- the sidebar and the Overview's empty state, as on the iPad ([home](home.md));
- Add this Windows PC, with its view-only notice ([pairing](pairing.md));
- Needs you's cards, as on the iPad ([needs you](needs-you.md));
- the Record, as on the iPad ([record](record.md));
- Calendar, Day, Week and Month, as on the iPad ([calendar](calendar.md));
- Plan & usage, as on the iPad ([plan & usage](usage.md));
- Connect apps, as on the iPad ([connect apps](connect-apps.md)), with planque's live sign-in view, the app's only web view;
- Account, as on the iPad ([account](account.md));
- Coach mode, as on the iPad ([coach](coach.md));
- a taf's page, on its Activity, Card and Setup, as on the iPad ([a taf's page](taf.md)).

Signing in is the only screen that reaches KIFF so far. Other screens show only their title until they're built, in the order of the desktop spec. 

**Each page's width:** its content sits in a column placed by what the page is (`PageColumn`, `Tafs.Core/Home/PageWidths.cs`).
A list or a table (Overview, Needs you, Connect apps, an app's connections, Plan & usage, the purchases, Calendar) begins beside the
sidebar and takes the window's width, up to 1680, as on the web. The rest is centred and capped, so its lines can be read: 720 for
Account, Devices, People, Alerts and Block all, 980 for cards side by side (Choose a plan), 640 for the gallery and 1100 for the
Brief. A window narrower than the cap gives the column all of its width.

## Illustrations

The owner's approved boards (rows S37–S48 of the parity list), drawn in code from iOS's `Illustrations.swift`, number for
number, on each board's own grid (`Illustrations`). Rule 14: shapes only, never a letter, a number or a word; the
screen's own shared words say what it means, and every drawing is hidden from Narrator (`IllustrationsRuleTests`). Each
paints itself in its own theme once it's in the window, and again when the theme changes. A card's shadow is a hairline
in the theme's line colour on Windows.

| Board | Where on Windows | Shown when |
|---|---|---|
| 1 First run | the KIFF half of the signed-out window, in place of its old drawing | signed out |
| 2 No tafs yet | the Overview, above the empty table's words | no taf, and tafs cloud lists no recipes |
| 3 Brief, nothing to decide | Your brief, where decisions go | the brief has none |
| 4 All halted | the Halt screen for every taf | every taf reads halted |
| 6 Needs you, nothing waiting | Needs you's empty panel | nothing waits |
| 7 Coach, nothing or one taf | Coach's empty conversation | the account has no taf or one |
| 8 New taf, small | the gallery's create mode, in Say it in your own words | Start a new taf |
| 9 Coach starting | Coach's start, above its words | before Coach is started |
| 10 Overview | the Overview, under its title | always (a desktop is the iPad's regular width) |

- **Board 5 (an app connected):** drawn, and placed once connecting an app with a key
  comes to Windows. **Boards 11 and 12** are the watches'.

## One tafs, and its scheme

- **One window holds the session** (`Program.cs`, as Windows App SDK's single-instance guide): a second start hands its
  activation to the tafs already running, which comes to the front, and ends. A screenshot (`--screenshot`) always runs
  on its own. CI checks it on x64: a second start with a `tafs://` URL ends, and the first keeps running.
- **The `tafs:` scheme** is registered for the person on each start (`ActivationRegistrationManager`), so planque's return
  from a vendor's sign-in (`tafs://planque/signed-in?tenant=…&grant=…&confirm=…`, `PlanqueSignIn`) comes back to the
  window that's waiting (`App.SignedInReturned`). The URL alone connects nothing: this PC confirms its one-use code
  with planque, signed, and the connection counts only once planque says so. Connecting an app is built on this next.

## A new version

The app says when a newer tafs for Windows is out, and only says so, as tafs for Linux does (`NewVersions`,
`MainWindow.NewVersion.cs`).

- **When:** at start, then once a day while the app stays open. Never with `--screenshot`, `--sample` or `--home`.
- **What it reads:** `GET https://api.github.com/repos/kiff/tafs-windows/releases/latest`, GitHub's public API. It
  answers only the latest *published* release.
- **What it shows:** if that release is newer than this app, one line at the sidebar's foot, above Coach, in the phones'
  words (`update.available`, "A new version of tafs is out."), underlined like a link. It opens the release's page in the
  browser.
- **Rules:**
  - **Drafts and prereleases never count:** the answer must say `draft: false` and `prerelease: false`, and a missing
    one counts as not published.
  - **Versions compare by number:** 1.10.0 is after 1.9.3. A tag that isn't `v` plus three numbers (`v1.0.2-rc1`,
    `nightly`, `v1.0`) isn't a version. This app's version is its first three numbers, so a release build's run number
    (1.0.0.763) never counts as newer.
  - **Only our own page opens:** `github.com/kiff/tafs-windows/releases/tag/<tag>`. Any other `html_url` falls back to
    the releases page.
  - **Offline, refused, rate-limited or not a release:** no line and no message. The next check tries again, and a line
    already shown stays.
- **What it doesn't do:** download, install or run anything.
- **Privacy:** no token and no cookie, and no redirect is followed. Nothing about the person, the account or this PC is
  sent: only the app's User-Agent with its version, `tafs-windows/1.0.0`. GitHub still sees the PC's IP address, as for
  any web request, at start and once a day.

## Language

The app speaks the first of the person's Windows languages that tafs ships (`AppLanguage.Pick`), otherwise English. Every line comes from `WordBook`: nothing is written in code.

## Options

| Option | What |
| :- | :- |
| `--lang fr` | speak a shipped language |
| `--theme light` or `dark` | force the appearance |
| `--page pair`, `sign-in`, `signed-out`, `needs-you`, `record`, `record-search`, `calendar`, `calendar-week`, `calendar-month`, `usage`, `connect-apps`, `connect-connections`, `connect-new`, `connect-browsers`, `account`, `coach`, `coach-chats`, `coach-start`, `gallery`, `gallery-job`, `new-taf`, `taf`, `taf-setup` or `taf-card` | open Add this Windows PC, Sign in with KIFF, the signed-out window, the celebration, Needs you, the Record (with a search typed and answered from a `record-search.json` beside `--home`'s contract with `record-search`), Calendar in Day, Week or Month, Plan & usage, Connect apps (on its first app's page with `connect-connections`, on the way to connect one with `connect-new`, on its Browsers tab with `connect-browsers`), Account, Coach mode over the Overview (on its Previous conversations with `coach-chats`; on its first start, the Card step from `setup-start.json`, with `coach-start`), the jobs' gallery (to create with `new-taf`, on its first job's sheet with `gallery-job`, read from a `gallery.json` beside `--home`'s contract), or the sample's Refunds on its Activity, Setup or Card (`taf`, `taf-setup`, `taf-card`, with `--sample`) |
| `--view-only` | show the session as view-only |
| `--sample` | show the iPad's sample held calls, Record, Plan & usage and Connect apps |
| `--home contract.json` | read Home's list from a contract file (`shared/contracts/home.json`) in place of tafs cloud, and each taf's runs, report, Activity and Setup from the contracts beside it (Your brief from a `brief.json` beside it, if there is one); with `--page taf` or `taf-setup`, open the first taf there |
| `--sample`, `--home` | on either, nobody is signed in, whoever this PC keeps: nothing pressed there is sent |
| `--no-internet 60` | start as with no internet for that many seconds, or for a day with no number: what's written waits, and goes when they're over |
| `--no-hello` | start as on a PC with no Windows Hello: a phone is added by its guide, and this PC makes no passkey |
| `--no-phone` | start as a person with no phone added, until one is: an ask of the phone is refused here, and none is sent |
| `--new-version v1.0.2` | show the sidebar's "a new version is out" line for that release, without reading GitHub |
| `--screenshot out.png` | save the window (1280×800) as a PNG and quit |
| `--size 1920x1080` | with `--screenshot`, the window's size in pixels in place of 1280×800, to see a page on a big screen |

CI's `app` job builds the app on Windows when `src/Tafs.App/**` changes, and nightly. It saves sign-in, the signed-out welcome with its tick, the first pages (`cards-1`, `cards-2`) and the page about the yes (`cards-3`), the first Home (`first-home`), the Overview, Needs you, the Record, Plan & usage, Connect apps, Account and a taf's Activity, Setup and Card (with the samples), Coach mode (with the sample, and Coach's thread from the contracts), Calendar in Day and Week, the view-only notice, the pairing screen and the sidebar's new-version line (`sidebar-new-version`) in en, fr, ar (right to left) and ja, light and dark, as the `screenshots` artifact of the run. The job fails if any of the 240 is missing: a crash at launch, or a word missing at the pin, stops the app before it saves.
