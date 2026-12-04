"""The three stage lists must agree (review minor 6): run.ps1's ValidateSet, test-build's full UI run, and the groups
"ui-test all" runs — or a stage could be missing from the full pass that lets a publish skip test-build's own run."""
import os
import re
import unittest

from ui_groups import ALL, OPT_IN

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))


def read(*parts):
    with open(os.path.join(ROOT, *parts), encoding="utf-8-sig") as f:
        return f.read()


class StageListsTests(unittest.TestCase):
    def test_run_ps1_knows_exactly_the_stages_ui_test_all_runs(self):
        names = re.search(r"\[ValidateSet\(([^)]*)\)\]\[string\[\]\]\$Stage", read("tests", "ui", "run.ps1")).group(1)
        self.assertEqual(sorted(ALL + OPT_IN), sorted(re.findall(r"'([a-z]+)'", names)))

    def test_opt_in_stages_never_run_in_ui_test_all(self):
        self.assertFalse(set(OPT_IN) & set(ALL))
        self.assertIn("-Stage mindeval", read(".github", "workflows", "mind-eval.yml"))

    def test_mind_eval_only_find_runs_the_probe_4_eval(self):
        # 0.32.1 G2: a branch cannot add a dispatch input before main has it, so the free-text `only` carries "find"
        yml = read(".github", "workflows", "mind-eval.yml")
        self.assertRegex(yml, r"only:\s*\n\s*description:[^\n]*\n\s*type: string")
        self.assertIn("inputs.only == 'find'", yml)   # the 20 long questions get more time than the chat rows
        ps1 = read("tests", "ui", "mind-eval.ps1")
        self.assertIn("$env:SAHAR_EVAL_ONLY -eq 'find'", ps1)
        method = re.search(r"-method '([\w.]+)'", ps1).group(1)
        cs = read("tests", "Sahar.Core.Tests", "Find", "FindEval.cs")
        self.assertIn("namespace " + method.rsplit(".", 2)[0] + ";", cs)
        self.assertIn("class " + method.rsplit(".", 2)[1], cs)
        self.assertIn("Task " + method.rsplit(".", 1)[1] + "()", cs)
        self.assertIn('"-c", "8192"', ps1)

    def test_test_build_full_run_is_every_stage(self):
        yml = read(".github", "workflows", "test-build.yml")
        full = re.search(r"name: UI tests \(all stages\)[\s\S]*?-Stage ([a-z,]+)", yml).group(1).split(",")
        self.assertEqual(sorted(ALL), sorted(full))

    def test_the_short_run_after_a_full_pass_names_known_stages(self):
        yml = read(".github", "workflows", "test-build.yml")
        short = re.search(r"name: UI tests \(smoke, gallery;[\s\S]*?-Stage ([a-z,]+)", yml).group(1).split(",")
        self.assertTrue(set(short) <= set(ALL), short)
        self.assertIn("gallery", short)   # the release attaches gallery.png


if __name__ == "__main__":
    unittest.main()
