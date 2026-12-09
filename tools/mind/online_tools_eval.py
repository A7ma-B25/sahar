"""2ج spec §6.1: does the online brain pick the right tool (or none) for the 13 check questions?

Her shipped tool list (tests/mind/golden/online-tools-offer.json), offered only: nothing runs. The key comes from SAHAR_EVAL_KEY and is never printed; nothing personal is sent.
Prints one line per row (number, expected tool, chosen tool) and then passed/13.

  SAHAR_EVAL_KEY=... python tools/mind/online_tools_eval.py
  optional: SAHAR_EVAL_BASE (default OpenRouter), SAHAR_EVAL_MODEL (default the 2ج main brain)
"""
import json
import os
import sys
import urllib.request
from pathlib import Path

ROWS = Path(__file__).resolve().parents[2] / "tests" / "mind" / "golden" / "online-tools.json"
BASE = os.environ.get("SAHAR_EVAL_BASE", "https://openrouter.ai/api/v1/").rstrip("/") + "/"
MODEL = os.environ.get("SAHAR_EVAL_MODEL", "nvidia/nemotron-3.5-super-vl:free")

# Final review I5: what ships, written by a Core test (GoldenFileTests.Offer_FileIsWhatShips): her tools by their wire
# names (timer.start -> timer__start) and the real tool rules.
OFFER = json.loads((ROWS.parent / "online-tools-offer.json").read_text(encoding="utf-8"))


def wire(name):
    return name.replace(".", "__")


def chosen(ask, key):
    body = json.dumps({"model": MODEL, "messages": [{"role": "system", "content": OFFER["system"]}, {"role": "user", "content": ask}],
                       "tools": OFFER["tools"], "max_tokens": 400}).encode()
    req = urllib.request.Request(BASE + "chat/completions", body, {"Authorization": "Bearer " + key, "Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=90) as r:
        msg = json.load(r)["choices"][0]["message"]
    calls = msg.get("tool_calls") or []
    return calls[0]["function"]["name"] if calls else None


def main():
    key = os.environ.get("SAHAR_EVAL_KEY")
    if not key:
        sys.exit("SAHAR_EVAL_KEY is not set")
    rows = json.loads(ROWS.read_text(encoding="utf-8"))
    passed = 0
    for i, row in enumerate(rows, 1):
        try:
            got = chosen(row["ask"], key)
        except Exception as e:  # the row fails; the reason's kind only
            got = "error:" + type(e).__name__
        want = row["expectTool"] and wire(row["expectTool"])
        ok = got == want
        passed += ok
        print(f"{i:2} {'ok  ' if ok else 'MISS'} expected={row['expectTool']} got={got}")
    print(f"passed {passed}/{len(rows)}")


if __name__ == "__main__":
    main()
