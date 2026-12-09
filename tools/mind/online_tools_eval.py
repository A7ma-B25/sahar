"""2ج spec §6.1: does the online brain pick the right tool (or none) for the 13 check questions?

Fake tools only: nothing runs. The key comes from SAHAR_EVAL_KEY and is never printed; nothing personal is sent.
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

# name, Arabic description, args (name -> json schema); the same words her catalog uses
TOOLS = [
    ("page.read", "اقري الصفحة يلي فاتحها هلق بكروم", {}),
    ("screen.look", "شوفي الشباك يلي قدامه هلق", {}),
    ("day.summary", "شو عملتي اليوم (من سجلّك)", {}),
    ("clock.now", "قديش الساعة وشو اليوم", {}),
    ("music.now", "شو عم يشتغل هلق", {}),
    ("weather.now", "كيف الطقس هلق", {}),
    ("prayer.next", "شو الصلاة الجاية وبعد قديش", {}),
    ("clipboard.read", "شو منسوخ هلق عنده", {}),
    ("timer.start", "شغّلي مؤقت", {"minutes": {"type": "integer", "minimum": 1, "maximum": 180}}),
    ("timer.cancel", "وقفي المؤقت", {}),
    ("note.save", "احفظي ملاحظة", {"text": {"type": "string", "maxLength": 300}}),
    ("web.search", "دوري عالنت", {"query": {"type": "string", "maxLength": 200}}),
]
SYSTEM = ("انتي سحر، رفيقة على جهازه، بتحكي سوري. إذا طلب شي بتقدري تعمليه أو تعرفيه بأداة، استعملي أداتك. "
          "إذا سؤال عام أو حكي، جاوبي بلا أداة. ما تخترعي شي ما شفتيه.")


def spec(name, desc, args):
    return {"type": "function", "function": {"name": name.replace(".", "_"), "description": desc, "parameters": {
        "type": "object", "properties": args, "required": list(args), "additionalProperties": False}}}


def chosen(ask, key):
    body = json.dumps({"model": MODEL, "messages": [{"role": "system", "content": SYSTEM}, {"role": "user", "content": ask}],
                       "tools": [spec(*t) for t in TOOLS], "tool_choice": "auto", "max_tokens": 400}).encode()
    req = urllib.request.Request(BASE + "chat/completions", body, {"Authorization": "Bearer " + key, "Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=90) as r:
        msg = json.load(r)["choices"][0]["message"]
    calls = msg.get("tool_calls") or []
    return calls[0]["function"]["name"].replace("_", ".", 1) if calls else None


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
        ok = got == row["expectTool"]
        passed += ok
        print(f"{i:2} {'ok  ' if ok else 'MISS'} expected={row['expectTool']} got={got}")
    print(f"passed {passed}/{len(rows)}")


if __name__ == "__main__":
    main()
