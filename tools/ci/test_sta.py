"""WebView2's COM needs the settings app's Main to be [STAThread] (CI 46245295175: an inserted method took the attribute
and every WebView2 start — the settings app and her surfaces — failed with a COMException)."""
import os
import re
import unittest

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))


class StaThreadTests(unittest.TestCase):
    def test_settings_main_is_sta(self):
        with open(os.path.join(ROOT, "src", "Sahar.Settings", "Program.cs"), encoding="utf-8") as f:
            text = f.read()
        self.assertRegex(text, r"\[STAThread\][^\n]*\n\s*private static int Main\(string\[\] args\)")
        self.assertEqual(1, text.count("[STAThread]"))


if __name__ == "__main__":
    unittest.main()
