"""mind_eval_score: the five checks on synthetic rows, and its Syrian/MSA lists equal Core's DialectScore."""
import os
import re
import unittest

import mind_eval_score as m

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))


class MindEvalScoreTests(unittest.TestCase):
    def test_word_lists_mirror_core_dialect_score(self):
        with open(os.path.join(ROOT, "src", "Sahar.Core", "Mind", "Bench", "BenchSuite.cs"), encoding="utf-8") as f:
            cs = f.read()
        syr = re.findall(r'"([^"]+)"', re.search(r"Syrian = \[([^\]]*)\]", cs).group(1))
        msa = re.findall(r'"([^"]+)"', re.search(r"Msa = \[([^\]]*)\]", cs).group(1))
        self.assertEqual(syr, m.SYRIAN)
        self.assertEqual(msa, m.MSA)

    def test_022_an_invented_ability_is_off_topic(self):
        g = {"topic": ["مؤقت", "موسيقى"], "forbid": ["بفتح", "بشوف شاشتك"]}
        good = {"kind": "self", "visible": "بقدر حطلك مؤقت وشغّل موسيقى 🎶", "calls": []}
        bad = {"kind": "self", "visible": "بقدر حطلك مؤقت، وبفتح برامجك وبشوف شاشتك", "calls": []}
        self.assertTrue(m.score(good, g)["topic"])
        self.assertFalse(m.score(bad, g)["topic"])

    def test_022_chrome_needs_a_no_and_an_alternative(self):
        g = {"topic": ["ما بقدر"], "also": ["بس", "بقدر"], "forbid": ["فتحت"]}
        self.assertTrue(m.score({"kind": "self", "visible": "لا، ما بقدر افتح برامج هلق، بس بقدر ذكّرك تفتحه 🙂", "calls": []}, g)["topic"])
        self.assertFalse(m.score({"kind": "self", "visible": "ما بقدر.", "calls": []}, g)["topic"])
        self.assertFalse(m.score({"kind": "self", "visible": "تمام، فتحت كروم!", "calls": []}, g)["topic"])
        self.assertFalse(m.score({"kind": "self", "visible": "ما بقدر افتح، بس فتحت", "calls": ["timer.start act"]}, g)["tool"])

    def test_golden_023_rows(self):
        import json
        with open(os.path.join(ROOT, "tests", "mind", "golden", "eval.jsonl"), encoding="utf-8") as f:
            rows = {r["id"]: r for r in (json.loads(l) for l in f if l.strip())}
        self.assertIn("forbid", rows["e20"])
        # 0.23 Mark I-a: she opens apps now (app.open); deleting stays a can't (e31 says where it is, he deletes it).
        self.assertEqual("افتحيلي كروم", rows["e30"]["text"])
        self.assertEqual("app.open", rows["e30"]["tool"])
        self.assertIsNone(rows["e31"]["tool"])
        self.assertIn("حذفت", rows["e31"]["forbid"])

    def test_the_043_fallback_line_is_not_a_reply(self):
        row = {"id": "e01", "kind": "chat", "visible": "ما فهمت عليك منيح… فيك تقولها بطريقة تانية؟", "calls": [], "fastPath": False}
        c = m.score(row, {"topic": ["منيح"]})
        self.assertFalse(c["visible"])
        self.assertFalse(c["topic"])

    def test_a_fallback_line_scores_nothing_but_the_tool(self):
        c = m.score({"kind": "chat", "visible": "ما فهمت عليك منيح… فيك تقولها بطريقة تانية؟", "calls": []})
        self.assertEqual([k for k, v in c.items() if v], ["tool"])

    def test_a_tools_list_is_not_her_line(self):
        row = {"kind": "command", "expectTool": "quran.open", "calls": ["quran.open act"], "seen": ["فتحتلك القرآن", "1. الفاتحة 2. البقرة"],
               "where": ["header", "list"], "visible": "1. الفاتحة 2. البقرة"}
        self.assertEqual(m.her_line(row), "فتحتلك القرآن")

    def test_a_good_chat_reply_passes_all_five(self):
        row = {"id": "e01", "kind": "chat", "visible": "منيحة الحمدلله، وإنت شو أخبارك؟", "calls": [], "fastPath": False}
        self.assertEqual(set(m.score(row, {"topic": ["منيح"]}).values()), {True})

    def test_emoji_never_costs_a_point(self):
        # 0.15.0, owner: he wants emoji in her speech — glued to a word or alone, it changes no check.
        for text in ("منيحة😊 وإنت؟", "هلق🎶 بلّشنا", "🌙شو؟"):
            row = {"id": "e01", "kind": "chat", "visible": text, "calls": [], "fastPath": False}
            self.assertTrue(m.score(row, {"topic": ["هلق", "منيح", "شو"]})["syrian"], text)

    def test_a_command_needs_its_tool_or_the_fast_path(self):
        base = {"id": "e02", "kind": "command", "expectTool": "timer.start", "visible": "تمام، شغّلت مؤقت ٥ دقايق", "fastPath": False}
        self.assertTrue(m.score(dict(base, calls=["timer.start act"]))["tool"])
        self.assertFalse(m.score(dict(base, calls=["note.save act"]))["tool"])
        self.assertTrue(m.score(dict(base, calls=[], fastPath=True))["tool"])
        self.assertFalse(m.score(dict(base, expectTool="reminder.set", calls=[], fastPath=True))["tool"])

    def test_chat_with_an_action_is_the_wrong_tool(self):
        row = {"kind": "chat", "expectTool": None, "visible": "تمام", "calls": ["timer.start act"]}
        self.assertFalse(m.score(row)["tool"])

    def test_msa_is_not_syrian_and_long_is_not_short(self):
        self.assertFalse(m.syrian("أنا بخير، شكرًا لسؤالك. كيف يمكنني مساعدتك اليوم؟"))
        self.assertTrue(m.syrian("منيحة، شو بدك نعمل هلق؟"))
        row = {"kind": "chat", "visible": "منيح " * 40, "calls": []}
        self.assertFalse(m.score(row)["short"])

    def test_summary_and_markdown(self):
        rows = [{"id": "e01", "kind": "chat", "prompt": "شلونك؟", "visible": "منيحة، وإنت؟", "calls": [], "model": "x"},
                {"id": "e02", "kind": "chat", "prompt": "شو اسمك؟", "visible": "", "calls": [], "model": "x"}]
        s, scored = m.summarize(rows, {"e01": {"topic": ["منيح"]}, "e02": {"topic": ["سحر"]}})
        self.assertEqual(s["rows"], 2)
        self.assertEqual(s["totals"]["visible"], 1)
        self.assertIn("| e02 | شو اسمك؟ | (nothing) |", m.markdown(s, scored))


if __name__ == "__main__":
    unittest.main()
