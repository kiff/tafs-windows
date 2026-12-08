"""The Coach panel's "Taking shape" screenshot (--page coach-wide): tafs cloud's contracts, planque's grants and KIFF's
draft beside them (tests/fixtures/coach-shape), and the conversation's approval naming that draft, as one does once KIFF
has drafted the Card (the contract's names none). With --no-app, the approval names no grant either, as a no-app taf's
does (its Cards alone), and is drawn as approved on another device. With --no-app-words, it also carries tafs cloud's words
for it at KIFF's draft version, and KIFF's draft is tafs cloud's two item Cards (tests/fixtures/no-app), so this PC offers
Approve. Usage: python ci/coach-shape.py <folder> [--no-app | --no-app-words]."""
import json
import pathlib
import shutil
import sys

out = pathlib.Path(sys.argv[1])
no_app_words = "--no-app-words" in sys.argv[2:]
no_app = no_app_words or "--no-app" in sys.argv[2:]
out.mkdir(parents=True, exist_ok=True)
for source in ("shared/contracts", "tests/fixtures/coach-shape"):
    for f in pathlib.Path(source).glob("*.json"):
        shutil.copy(f, out)

conversation = out / "coach-conversation.json"
answer = json.loads(conversation.read_text(encoding="utf-8"))


def name_draft(node):
    if isinstance(node, dict):
        if node.get("type") == "approval":
            node["draft"] = "drf_s1"
            if no_app:
                node.pop("grant", None)
            if no_app_words:
                node.update({"draft": "drf_01KETTLE", "draft_version": "v1", "signs": {"card": True},
                             "title": "Set up Kettle cleaning reminder",
                             "text": "No app to connect. Approve the Card that lets it keep its own items."})
        for value in node.values():
            name_draft(value)
    elif isinstance(node, list):
        for value in node:
            name_draft(value)


def open_approval(node):
    """With --no-app, the approval waits for the person (no answer, no result after it), so its card is drawn open, and the
    questions before it are left out, so the whole card fits the screenshot."""
    if isinstance(node, dict):
        if isinstance(node.get("component"), dict) and node["component"].get("type") == "approval":
            node.pop("answer", None)
        for value in node.values():
            open_approval(value)
    elif isinstance(node, list):
        node[:] = [v for v in node if not (isinstance(v, dict) and (
            (isinstance(v.get("component"), dict) and v["component"].get("type") in ("result", "questions"))
            or (isinstance(v.get("card"), dict) and isinstance(v["card"].get("component"), dict)
                and v["card"]["component"].get("type") in ("result", "questions"))))]
        for value in node:
            open_approval(value)


name_draft(answer)
if no_app:
    open_approval(answer)
if no_app_words:
    kettle = json.loads(pathlib.Path("tests/fixtures/no-app/kiff-item-draft-view.json").read_text(encoding="utf-8"))
    (out / "kiff-draft.json").write_text(json.dumps({"about": "KIFF's draft for a no-app taf: tafs cloud's two item Cards.",
                                                     "answer": kettle}, ensure_ascii=False, indent=2), encoding="utf-8")
conversation.write_text(json.dumps(answer, ensure_ascii=False, indent=2), encoding="utf-8")
