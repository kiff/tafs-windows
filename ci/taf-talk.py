"""Talk's screenshots (--page taf-talk, taf-talk-consent, taf-talk-call): tafs cloud's contracts, with the taf's thread as
coach-conversation.json's and tafs cloud's per-taf voice flag beside its messages ({"available": true}), as GET
/v1/tafs/{id}/conversation serves it to a taf that can take a call. The account's voice, consent A's yes and the call come
from voice-call.json, copied with the rest. Usage: python ci/taf-talk.py <folder>."""
import json
import pathlib
import shutil
import sys

out = pathlib.Path(sys.argv[1])
out.mkdir(parents=True, exist_ok=True)
for f in pathlib.Path("shared/contracts").glob("*.json"):
    shutil.copy(f, out)

thread = json.loads((out / "coach-conversation.json").read_text(encoding="utf-8"))
thread["answer"]["voice"] = {"available": True}
(out / "taf-conversation.json").write_text(json.dumps(thread, ensure_ascii=False, indent=2), encoding="utf-8")
