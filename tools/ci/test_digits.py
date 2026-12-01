"""0.26.1 (#6): Western digits 0-9 everywhere the owner reads. No Arabic-Indic (U+0660-0669) or Persian
(U+06F0-06F9) digit may sit in a source file, except on a line of TimerInput.cs that PARSES what he types
and says so with the marker // accepts-indic. Code that maps or accepts them writes \\u escapes instead."""
import os
import re
import unittest

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
INDIC = re.compile("[\u0660-\u0669\u06F0-\u06F9]")
EXTS = (".cs", ".js", ".html", ".json")
ALLOWED = {os.path.join("src", "Sahar.Core", "Tools", "TimerInput.cs")}
MARKER = "// accepts-indic"


def sources():
    for base, dirs, files in os.walk(os.path.join(ROOT, "src")):
        dirs[:] = [d for d in dirs if d not in ("bin", "obj", "node_modules")]
        for name in files:
            if name.endswith(EXTS):
                yield os.path.join(base, name)


class DigitsTests(unittest.TestCase):
    def test_no_indic_digits_in_sources(self):
        found = []
        for path in sources():
            rel = os.path.relpath(path, ROOT)
            with open(path, encoding="utf-8-sig") as f:
                for n, line in enumerate(f, 1):
                    if INDIC.search(line) and not (rel in ALLOWED and MARKER in line):
                        found.append(f"{rel}:{n}")
        self.assertEqual([], found)

    def test_marker_is_only_where_allowed(self):
        for path in sources():
            rel = os.path.relpath(path, ROOT)
            with open(path, encoding="utf-8-sig") as f:
                if MARKER in f.read():
                    self.assertIn(rel, ALLOWED)


if __name__ == "__main__":
    unittest.main()
