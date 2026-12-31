"""ui-test `stages=auto`: changed paths → the stages that can see them (tools/ci/ui_stages.py)."""
import os
import re
import unittest

from ui_groups import ALL
from ui_stages import RUN_PS1, run_ps1_regions, select, touches_brain

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))


def read(*parts):
    with open(os.path.join(ROOT, *parts), encoding="utf-8-sig") as f:
        return f.read()


REGIONS = run_ps1_regions(read(*RUN_PS1.split("/")))


def line_in(stage, offset=2):
    start = next(a for s, a, b in REGIONS if s == stage)
    return start + offset


class UiStagesTests(unittest.TestCase):
    def test_a_no_op_change_runs_only_smoke(self):
        self.assertEqual(["smoke"], select({"docs/design/notes.md": None}))
        self.assertEqual(["smoke"], select({"README.md": None, "tools/ci/ui_groups.py": None, "tests/web/a.test.mjs": None}))
        self.assertEqual(["smoke"], select({}))

    def test_her_brain_runs_the_mind_stage(self):
        for path in ("src/Sahar.Mind/MindHost.cs", "src/Sahar.Core/Mind/Models/ModelCatalog.cs", "src/Sahar.Engine/Mind/X.cs",
                     "src/Sahar.Core/assets/mind/prompt.txt", "tools/mind/pins.json", "tests/ui/mind-runtime.ps1"):
            self.assertEqual(["smoke", "mind"], select({path: None}), path)

    def test_parts_with_one_owner(self):
        self.assertEqual(["smoke", "face", "games"], select({"src/Sahar.Engine/Games/GamePlayer.cs": None}))
        self.assertEqual(["smoke", "install"], select({"packaging/installer/Sahar.iss": None}))
        self.assertEqual(["smoke", "look"], select({"tests/ui/look.ps1": None}))
        self.assertEqual(["smoke", "menu", "quranbar"], select({"src/Sahar.Core/Quran/Q.cs": None}))

    def test_the_engine_the_settings_app_and_unknown_paths_run_everything(self):
        for path in ("src/Sahar.Engine/App.cs", "src/Sahar.Settings/Program.cs", "src/Sahar.Core/Art/Rig.cs",
                     "Directory.Build.props", "global.json", "something/new.txt", "tests/ui/pipe.ps1"):
            self.assertEqual(ALL, select({path: None}), path)

    def test_run_ps1_lines_map_to_the_stage_that_holds_them(self):
        self.assertEqual(["smoke", "senses", "games"],
                         select({RUN_PS1: [line_in("games"), line_in("senses")]}, REGIONS))
        self.assertEqual(["smoke", "face"], select({RUN_PS1: [line_in("face", 10)]}, REGIONS))

    def test_run_ps1_shared_helpers_or_unknown_lines_run_everything(self):
        first = min(a for _, a, _ in REGIONS)
        self.assertEqual(ALL, select({RUN_PS1: [first - 1]}, REGIONS))   # above every stage: Send, Start-Engine, ...
        self.assertEqual(ALL, select({RUN_PS1: None}, REGIONS))

    def test_every_stage_function_is_a_stage_the_groups_run(self):
        names = {s for s, _, _ in REGIONS}
        self.assertTrue(names <= set(ALL), names - set(ALL))
        # Stage-Look, Stage-Voice (0.23), Stage-Eyes (0.24) and Stage-MindEval live in their own files with their own rules.
        self.assertIn("function Stage-Look", read("tests", "ui", "look.ps1"))
        self.assertIn("function Stage-Voice", read("tests", "ui", "voice.ps1"))
        self.assertIn("function Stage-Eyes", read("tests", "ui", "eyes.ps1"))   # 0.24
        self.assertIn("function Stage-Journal", read("tests", "ui", "journal.ps1"))   # 0.26
        self.assertIn("function Stage-Jarvis", read("tests", "ui", "jarvis.ps1"))     # 0.27
        self.assertIn("function Stage-Door", read("tests", "ui", "door.ps1"))   # the first scene
        self.assertEqual(set(ALL) - {"look", "voice", "eyes", "journal", "jarvis", "learn", "reach", "find", "door"}, names)

    def test_reach_owns_the_outside_door(self):
        # 0.30 «بتوصلني من برا»
        self.assertIn("function Stage-Reach", read("tests", "ui", "reach.ps1"))
        for f in ("tests/ui/reach.ps1", "src/Sahar.Core/Mind/Reach/OutsideDoor.cs", "src/Sahar.Mind/Hermes/HermesSend.cs", "src/Sahar.Engine/Mind/MindEngine.Reach.cs", "src/Sahar.Engine/Mind/MindEngine.Work.cs"):
            self.assertEqual(["smoke", "reach"], select({f: None}))
        self.assertEqual(["smoke", "learn", "reach"], select({"src/Sahar.Engine/Mind/MindEngine.Watch.cs": None}))
        self.assertEqual(["smoke", "jarvis", "reach"], select({"src/Sahar.Core/Jobs/LocalRelay.cs": None}))

    def test_find_owns_open_and_search(self):
        # 0.32.1 «افتحي ودوّري»: her window, its gate, the loop and its fake web
        self.assertIn("function Stage-Find", read("tests", "ui", "find.ps1"))
        for f in ("tests/ui/find.ps1", "tests/ui/fake_find.py", "src/Sahar.Core/Find/FindCheck.cs", "src/Sahar.Core/Open/OpenAsk.cs",
                  "src/Sahar.Settings/Browser/BrowserHost.cs", "src/Sahar.Settings/web/browser/bar.js", "src/Sahar.Engine/Browser/BrowserClient.cs",
                  "src/Sahar.Mind/Find/FindHost.cs", "src/Sahar.Engine/Mind/MindEngine.Find.cs"):
            self.assertEqual(["smoke", "find"], select({f: None}), f)
        self.assertEqual(["smoke", "eyes", "find"], select({"src/Sahar.Engine/Glances/UiaPage.cs": None}))   # his Chrome, read like a glance
        self.assertEqual(ALL, select({"src/Sahar.Settings/Program.cs": None}))   # the rest of the settings app: every stage

    def test_learn_owns_what_she_studies(self):
        # 0.28 «مهاراتي»
        self.assertIn("function Stage-Learn", read("tests", "ui", "learn.ps1"))
        for f in ("tests/ui/learn.ps1", "tests/ui/fake_learn.py", "src/Sahar.Core/Mind/Learn/StudyRunner.cs", "src/Sahar.Mind/Learn/StudyHost.cs", "src/Sahar.Engine/Mind/MindEngine.Learn.cs"):
            self.assertEqual(["smoke", "learn"], select({f: None}))

    def test_jarvis_owns_the_job_loop_its_stage_and_its_fake(self):
        # 0.27 «جارفيس»: the research flow on Windows against the fake Hermes
        self.assertEqual(["smoke", "jarvis"], select({"tests/ui/jarvis.ps1": None}))
        self.assertEqual(["smoke", "jarvis"], select({"tests/ui/fake_hermes.py": None}))
        self.assertEqual(["smoke", "jarvis"], select({"src/Sahar.Core/Jobs/JobRunner.cs": None}))
        self.assertEqual(["smoke", "jarvis"], select({"src/Sahar.Core/Jobs/Hermes/HermesClient.cs": None}))
        self.assertEqual(["smoke", "jarvis"], select({"src/Sahar.Mind/Hermes/ResearchHost.cs": None}))   # not the mind stage
        self.assertEqual(["smoke", "jarvis"], select({"src/Sahar.Engine/Mind/MindEngine.Jobs.cs": None}))
        self.assertEqual(["smoke", "mind"], select({"src/Sahar.Mind/MindHost.cs": None}))   # the rest of her brain stays the mind stage
        self.assertEqual(ALL, select({"src/Sahar.Core/Link/LinkContract.cs": None}))   # the rest of Core: every stage

    def test_order_is_the_groups_order_and_smoke_first(self):
        stages = select({"tests/ui/look.ps1": None, "packaging/installer/build.ps1": None, "tools/mind/pins.json": None})
        self.assertEqual(["smoke", "install", "mind", "look"], stages)

    def test_brain_paths(self):
        self.assertTrue(touches_brain(["src/Sahar.Mind/Program.cs"]))
        self.assertTrue(touches_brain(["tools/mind/pins.json"]))
        self.assertTrue(touches_brain(["src/Sahar.Core/Mind/Models/ModelCatalog.cs"]))
        self.assertTrue(touches_brain(["tests/mind/golden/eval.jsonl"]))
        self.assertFalse(touches_brain(["src/Sahar.Engine/App.cs", "docs/x.md", "tests/ui/mind-runtime.ps1"]))

    def test_the_rules_name_only_known_stages(self):
        import ui_stages
        for prefix, stages in ui_stages.RULES:
            self.assertTrue(set(stages) <= set(ALL), prefix)
        self.assertTrue(re.match(r"^[\w./-]+$", "".join(p for p, _ in ui_stages.RULES)))


if __name__ == "__main__":
    unittest.main()
