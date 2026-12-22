"""1أ (13): the update signing key is seen by one small job only: no build, no tool from outside, no write access elsewhere."""
import re
import unittest
from pathlib import Path

TEXT = (Path(__file__).resolve().parents[2] / ".github" / "workflows" / "test-build.yml").read_text(encoding="utf-8")
HEAD, BODY = TEXT.split("\njobs:\n", 1)
_parts = re.split(r"(?m)^  ([\w-]+):\n", BODY)
JOBS = dict(zip(_parts[1::2], _parts[2::2]))


class SigningJob(unittest.TestCase):
    def test_only_the_publish_job_sees_the_key(self):
        self.assertEqual([n for n, b in JOBS.items() if "secrets.SAHAR_UPDATE_KEY" in b], ["publish"])

    def test_only_the_publish_job_may_write(self):
        self.assertNotIn("write", re.sub(r"#.*", "", HEAD.split("permissions:", 1)[1].split("concurrency:")[0]))
        self.assertEqual([n for n, b in JOBS.items() if "contents: write" in b], ["publish"])

    def test_it_runs_nothing_from_outside(self):
        job = JOBS["publish"]
        self.assertIn("needs: windows", job)
        for tool in ("npm ", "npx ", "pip ", "dotnet ", "agent-desktop", "run.ps1", "actions/cache"):
            self.assertNotIn(tool, job)

    def test_every_action_is_pinned_to_a_commit(self):
        uses = re.findall(r"uses: (\S+)", TEXT)
        self.assertTrue(uses)
        for u in uses:
            if not u.startswith("./"):
                self.assertRegex(u, r"@[0-9a-f]{40}$")

    def test_what_is_published_is_packed_before_the_tool_from_outside(self):
        win = JOBS["windows"]
        self.assertLess(win.rindex("name: Sahar-mcpb-"), win.index("npm i -g agent-desktop"))


if __name__ == "__main__":
    unittest.main()
