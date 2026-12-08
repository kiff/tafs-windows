"""Download my data's row for a screenshot (--page account-data-<state>): tafs cloud's contracts, with
data-export.json beside them answering GET /v1/me/data-export in that state, as tafs cloud's data-export job writes it
(status, at, and for ready its size, minute's link and expiry). Usage: python ci/data-export.py <folder> <state>."""
import json
import pathlib
import shutil
import sys

out = pathlib.Path(sys.argv[1])
state = sys.argv[2]
out.mkdir(parents=True, exist_ok=True)
for f in pathlib.Path("shared/contracts").glob("*.json"):
    shutil.copy(f, out)

answers = {
    "none": {"status": "none"},
    "preparing": {"status": "preparing", "at": "2026-12-08T17:40:00Z"},
    "ready": {"status": "ready", "at": "2026-12-08T17:40:00Z", "size": 48234496,
              "url": "https://tafs.test/v1/me/data-export/file", "expires": "2026-12-09T17:41:00Z"},
    "failed": {"status": "failed", "at": "2026-12-08T17:40:00Z"},
}
about = "GET /v1/me/data-export for a screenshot of Download my data's row, " + state + "."
(out / "data-export.json").write_text(json.dumps({"about": about, "answer": answers[state]}, indent=2), encoding="utf-8")
