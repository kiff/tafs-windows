# CI, parts and the shared pin

## Words and contracts come from one pinned commit

The words (`app/strings/<lang>/*.json`) and the contract fixtures (`contracts/*.json`) belong to
the shared repository. This app never copies them by hand and never commits them.

- `shared-pin.json` names the repository, a **full 40-character commit sha** (never a branch or a
  tag) and the paths to read.
- `dotnet run --project tools/Tafs.Ci -- sync` fetches those paths at that commit into `shared/`
  (ignored by git). It does nothing when `shared/` is already at the pin.
  It fetches again when a path the pin names is missing, as after a path is added to the pin.
- **Bumping the pin is one small PR** that changes only `shared-pin.json`, unless the new pin's contracts or vectors need
  the app to change: then the pin and that change are one PR, so main is never at a pin its own tests fail (tafs's tax-ID
  table, whose `name: null` countries the app had to spare). It runs **every part**: new words can change any screen, and
  a pin bump that ran only strings and contracts once left a pairing test red on main.

### The drift check

The `pin-drift` job fails when main of the shared repository is **more than 20 commits or more than
7 days** ahead of the pin. "Days behind" is how long this app has gone without main's first commit
past the pin (from that commit to now, in whole days), the same rule as the other desktop apps': neither the pin's
own age nor one commit landing on main a minute ago fails it, and a pin that is at main is never
behind, however old that commit is. A pin main doesn't hold (a branch's or a pull request's head: the
compare's `behind_by` above 0) fails whatever its distance, since it isn't words anyone merged. GitHub's compare answer is
read in Core (`PinDrift.FromCompare`), and tests feed it saved answers, `behind_by` included. The job runs on every PR
and push, and nightly, so a stale pin turns the nightly run red even when nobody pushes.

```
dotnet run --project tools/Tafs.Ci -- drift
```

## Tests are grouped by part

A test says which part it belongs to with `[Part("approvals")]` on its class or method.

| Part | What it covers |
| :- | :- |
| pairing | adding a computer, the view-only sign-in |
| approvals | the signed action digest, the approval window, Needs you |
| home | the sidebar and the Overview |
| coach | Coach chat, creating a taf, connecting an app |
| record | the Record and a taf's page (`Record/`, `Taf/`, `Voice/`) |
| connections | Connect apps, connection rows, health, actions |
| calendar | Calendar, Plan and usage |
| account | Account, Devices, Legal, sign out |
| strings | the words: every key, every shipped language |
| contracts | the pinned contract fixtures |
| ci | this tooling: pin, drift, part selection |

`ci/parts.json` says which paths each part owns. A test that names a part missing from that file
fails (`Every_part_named_on_a_test_is_declared`), so a typo can't hide a test.

### What a change runs

- The parts whose paths it touches, **plus strings and contracts, always**.
- **Everything**, when it changes something build-wide (`*.csproj`, `Directory.Build.props`,
  `global.json`, the solution, `.github/`), or code under `src/`, `tests/` or `tools/` that no part
  owns. A new folder therefore errs on the side of running too much until it is added to
  `ci/parts.json`.
- Docs and images touch no part of their own. **The pin file runs every part**, as above.

The `plan` job works this out with `Tafs.Ci parts --base <ref>`, then `test` runs one job per part.

The `app` job runs `Tafs.Ci xaml-keys` before it builds: a key given twice in one of the app's resource dictionaries
fails it with the file and the key. WinUI's XAML compiler stops on one with no message at all.

A pull request that changes `src/Tafs.Core/` but not the app still runs the `app` job, to build only: `dotnet build
src/Tafs.App` on Windows, with no screenshots (`DRAWS` false). The parts' tests build the Core and the tests, never the
app's code, so a Core type, name or signature the app uses would otherwise break the app only on main's `zip` and `msix`.
`app` is a required check, so a build that fails holds the merge.

### Running one part alone

On a laptop:

```
dotnet run --project tools/Tafs.Ci -- test approvals
dotnet run --project tools/Tafs.Ci -- test pairing record
dotnet run --project tools/Tafs.Ci -- test all
```

On GitHub: Actions → CI → Run workflow → `part: approvals` (or `all`). Leave it empty to run the
parts the branch changes.

A part with no tests yet passes with a "no test matches" note; the parts fill in as screens land.

## The full suite

Runs nightly (02:17 UTC) and is what a release is cut from (a release job joins this workflow when
packaging lands). `test all` runs **with no filter**, so even a test that names no part runs there.
That is a backstop: `Every_test_names_its_part` already fails, naming the method, when a `[Fact]` or
`[Theory]` has no `[Part]` on itself or its class, because no part's job would ever run it.

A dispatched `part` goes through `Tafs.Ci parts --only`, which accepts only a declared part or `all`.
The actions are pinned by commit sha, with the version in a comment.

## Budget

The organisation shares 20 parallel jobs. This repo uses no macOS job. Part jobs run on Linux while
they only need the portable core; jobs that need Windows (the app build, the TPM key) will be a
separate job that runs only when its paths change. NuGet packages are cached: every run restores,
only main saves.

## Dead code, reported

The `dead-code` job lists the private members and fields nothing reads or calls (IDE0051, IDE0052 and CA1823, set in
`ci/dead-code.globalconfig`) in the core, the app, the tests and `Tafs.Ci`, in its summary. It's report-only: it never
fails a pull request, and a normal build doesn't run these rules. It runs where the app's job does (the app's paths, a
build-wide change, and nightly), since the app builds only on Windows. A project that doesn't build is said as not
checked, by name, never counted as nothing unused. Locally, for the projects that build on any
system: `dotnet build tests/Tafs.Core.Tests -c Release -p:DeadCodeReport=true -v m`. Once the list stays empty, making it
fail a pull request is its own change.

## The team's download, and the MSIX

Both run on Windows (`docs/install.md`):
- **`zip`:** the unpackaged app, self-contained, for x64 and ARM64, with no debug symbols, stamped `0.1.<run number>.0`
  with its commit. It waits for `test` and `app` (a part the run skipped counts as passed). The x64 build must open its
  sign-in screen and save it, or the job fails. It's kept as `tafs-windows-x64` and `tafs-windows-ARM64` only from
  main, the nightly run and on demand; a PR that changes the app only checks that it publishes and starts, and keeps
  nothing, since a PR from a fork runs its own code.
- **`msix`:** the MSIX for x64 and ARM64, kept as `tafs-msix-x64` and `tafs-msix-ARM64`, for the day it's signed, from
  main and on demand only. Its version is `0.1.<run number>.0`, stamped into the manifest before the build.
