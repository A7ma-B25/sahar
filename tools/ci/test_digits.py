"""0.26.1 (#6): Western digits 0-9 everywhere the owner reads. No Arabic-Indic (U+0660-0669) or Persian
(U+06F0-06F9) digit, nor the Arabic percent (U+066A) or decimal separator (U+066B), may sit in a source file or packaging/*.txt, except on a line of TimerInput.cs that PARSES what he types
and says so with the marker // accepts-indic. Code that maps or accepts them writes \\u escapes instead."""
import os
import re
import unittest

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
INDIC = re.compile("[\u0660-\u0669\u06F0-\u06F9\u066A\u066B]")
EXTS = (".cs", ".js", ".html", ".json")
ALLOWED = {os.path.join("src", "Sahar.Core", "Tools", "TimerInput.cs")}
MARKER = "// accepts-indic"


def sources():
    pack = os.path.join(ROOT, "packaging")
    for name in sorted(os.listdir(pack)):
        if name.endswith(".txt"):
            yield os.path.join(pack, name)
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

    def test_no_arabic_numbering_locales(self):
        """toLocale*String / Intl.*Format with an 'ar' locale must pin Latin numbering; nu-arab is never allowed."""
        call = re.compile(r"(toLocale\w*String|Intl\.\w+)\(.*?['\"](ar-[^'\"]*)['\"]")
        bad = []
        for path in sources():
            if not path.endswith(".js"):
                continue
            rel = os.path.relpath(path, ROOT)
            with open(path, encoding="utf-8-sig") as f:
                for n, line in enumerate(f, 1):
                    if "nu-arab" in line:
                        bad.append(f"{rel}:{n} nu-arab")
                    for m in call.finditer(line):
                        if "-u-nu-latn" not in m.group(2):
                            bad.append(f"{rel}:{n} {m.group(2)}")
        self.assertEqual([], bad)


if __name__ == "__main__":
    unittest.main()
