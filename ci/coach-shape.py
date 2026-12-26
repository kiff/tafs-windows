"""The Coach panel's "Taking shape" screenshot (--page coach-wide): tafs cloud's contracts, planque's grants and KIFF's
draft beside them (tests/fixtures/coach-shape), and the conversation's approval naming that draft, as one does once KIFF
has drafted the Card (the contract's names none). With --no-app, the approval names no grant either, as a no-app taf's
does (its Cards alone), and is drawn as approved on another device. With --no-app-words, it also carries tafs cloud's words
for it at KIFF's draft version, and KIFF's draft is tafs cloud's two item Cards (tests/fixtures/no-app), so this PC offers
Approve. With --lines, KIFF's draft also carries its lines by category (design/card-lines-apple-mockup, frame 5: synthetic
words in all four groups), and the approval is drawn open, so the card shows them above Approve.
With --coach-tools, as --no-app-words, and KIFF offers Coach's own tools beside that draft (tests/fixtures/coach-with-job).
Usage: python ci/coach-shape.py <folder> [--no-app | --no-app-words | --coach-tools | --lines]."""
import json
import pathlib
import shutil
import sys

out = pathlib.Path(sys.argv[1])
coach_tools = "--coach-tools" in sys.argv[2:]
no_app_words = coach_tools or "--no-app-words" in sys.argv[2:]
no_app = no_app_words or "--no-app" in sys.argv[2:]
lines = "--lines" in sys.argv[2:]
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
                             "title": "Set up Kettle cleaning reminder", "text": ""})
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
if no_app or lines:
    open_approval(answer)
if lines:
    draft_file = out / "kiff-draft.json"
    draft = json.loads(draft_file.read_text(encoding="utf-8"))
    draft["answer"]["lines"] = [
        {"group": "goes_ahead", "category": "read", "words": "Looks up the payments the job needs"},
        {"group": "goes_ahead", "category": "search", "words": "Searches your payments by customer or order"},
        {"group": "asks_first", "category": "money",
         "words": "Refunds a payment, up to €50 each and €500 a day; any refund asks you first"},
        {"group": "asks_first", "category": "unclear", "words": "Anything it can't read clearly asks you first"},
        {"group": "hands_to_you", "category": "send", "words": "Writing to the customer is yours: it drafts the reply for you"},
        {"group": "cant", "category": "data_out", "words": "Can't send your payments' data anywhere else"},
    ]
    draft_file.write_text(json.dumps(draft, ensure_ascii=False, indent=2), encoding="utf-8")
if no_app_words:
    kettle = json.loads(pathlib.Path("tests/fixtures/no-app/kiff-item-draft-view.json").read_text(encoding="utf-8"))
    if coach_tools:
        kettle["coach"] = json.loads(pathlib.Path("tests/fixtures/coach-with-job/offer.json").read_text(encoding="utf-8"))["coach"]
    (out / "kiff-draft.json").write_text(json.dumps({"about": "KIFF's draft for a no-app taf: its two Cards, and KIFF's lines for them.",
                                                     "answer": kettle}, ensure_ascii=False, indent=2), encoding="utf-8")
conversation.write_text(json.dumps(answer, ensure_ascii=False, indent=2), encoding="utf-8")
