"""Needs you with a refusal card (--page needs-you-refusal, design/refusal-actions-mockup frame 4): tafs cloud's
contracts, with Home's answer given the refusals tafs cloud's contracts/home-refusals.json sends. This app's pin doesn't hold
that contract yet, so it's read from the copy in tests/fixtures/refusals/. Usage: python ci/needs-you-refusal.py <folder>."""
import json
import pathlib
import shutil
import sys

out = pathlib.Path(sys.argv[1])
out.mkdir(parents=True, exist_ok=True)
for f in pathlib.Path("shared/contracts").glob("*.json"):
    shutil.copy(f, out)

home = json.loads((out / "home.json").read_text(encoding="utf-8"))
refusals = json.loads(pathlib.Path("tests/fixtures/refusals/home-refusals.json").read_text(encoding="utf-8"))
home["answer"]["refusals"] = refusals["answer"]["refusals"]
(out / "home.json").write_text(json.dumps(home, ensure_ascii=False, indent=2), encoding="utf-8")
