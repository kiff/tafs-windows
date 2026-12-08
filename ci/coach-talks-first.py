"""The Coach panel's box before Coach is there (--page coach-talks-first, design/coach-talks-first-mockup frame 2): tafs
cloud's contracts, with GET /v1/setup answering as it does with TAFS_COACH_TALKS_FIRST on for a session that approves:
no Coach yet, and a start that is Coach's agent alone (runtime/src/cloud/handler.ts, coachTalksFirst). The rest of
setup-start.json's answer stays as tafs cloud wrote it. Usage: python ci/coach-talks-first.py <folder>."""
import json
import pathlib
import shutil
import sys

out = pathlib.Path(sys.argv[1])
out.mkdir(parents=True, exist_ok=True)
for f in pathlib.Path("shared/contracts").glob("*.json"):
    shutil.copy(f, out)

contract = json.loads((out / "setup-start.json").read_text(encoding="utf-8"))
contract["answer"]["start"] = {
    "state": "to_give",
    "scheme": "kiff.request.v1",
    "agent_id": "setup",
    "talks_first": True,
    "requests": [{"id": "draft", "method": "POST", "path": "/v1/me/agent-drafts",
                  "body": {"agent_id": "setup", "label": "Coach", "no_tools": True}}],
}
# The panel reads Coach's setup from setup-coach.json when it isn't the Card step's screenshot.
(out / "setup-coach.json").write_text(json.dumps(contract, ensure_ascii=False, indent=2), encoding="utf-8")
