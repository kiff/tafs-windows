# AGENTS.md

For AI assistants working on tafs-windows.

## Before you remove, rename or change a signature

Before deleting, renaming or changing a function's signature, run

```bash
DO_NOT_TRACK=1 TRAIL_CLOUD=0 trail callers <symbol>
DO_NOT_TRACK=1 TRAIL_CLOUD=0 trail blast
```

and name what you checked in the pull request: who calls it, and what would break.

Trail-Code is a local code map. Set it up once per machine, and run it only this way:

- Install exactly `npm i -g --ignore-scripts @trailhq/trail-code@0.30.5`.
- Build the map with `trail build` at the start of a session. Never `trail init`: it writes hooks and instruction files into the repository.
- Every run has `DO_NOT_TRACK=1` and `TRAIL_CLOUD=0` set, so nothing is reported and the repository isn't linked to any cloud.
- Never use `--deep`, `share`, `init --connect` or `init --team`. `--deep` sends code summaries to an AI service.
- Don't run it in a directory whose `.env` holds secrets: the CLI reads `.env` from where it runs.
- Nothing it generates is committed: `.trail/`, `graft/` and `.ignore` are in `.gitignore`. `trail build` also adds a `/graft/` line to `.gitignore` itself: check `git status` after a build, and commit none of trail's edits.
