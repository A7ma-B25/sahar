"""Keeps the exported rig, palette and expressions in step with design.py and with Core's enums.

Run from the repo root:  python3 -I -m unittest discover -s tools/art -p 'test_*.py' -v
"""
import json, os, re, subprocess, sys, tempfile, unittest

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
ASSETS = os.path.join(ROOT, "src", "Sahar.Core", "assets")
FILES = ["art/sahar-rig.json", "palette.json", "expressions.json"]
sys.path.insert(0, HERE)
import design as D  # noqa: E402
import export_rig as E  # noqa: E402


def core_enum(path, name):
    text = open(os.path.join(ROOT, path), encoding="utf-8").read()
    m = re.search(r"public enum " + name + r"\s*\{([^}]*)\}", text)
    return [x.strip().split("=")[0].strip() for x in m.group(1).split(",") if x.strip()]


class ExportTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory()
        os.makedirs(os.path.join(cls.tmp.name, "art"))
        subprocess.run([sys.executable, "-I", os.path.join(HERE, "export_rig.py"), "--out", cls.tmp.name], check=True, cwd=ROOT)
        cls.out = {f: open(os.path.join(cls.tmp.name, f), "rb").read() for f in FILES}
        cls.rig = json.loads(cls.out["art/sahar-rig.json"])
        cls.palette = json.loads(cls.out["palette.json"])
        cls.exprs = json.loads(cls.out["expressions.json"])

    @classmethod
    def tearDownClass(cls):
        cls.tmp.cleanup()

    def test_export_matches_committed_assets(self):
        for f in FILES:
            committed = open(os.path.join(ASSETS, f), "rb").read()
            self.assertEqual(json.loads(committed), json.loads(self.out[f]), f)
            self.assertEqual(committed, self.out[f], f + " (bytes)")

    def test_palette_has_every_core_mood(self):
        # Compared as sets: the committed palette keeps design.py's order, not the enum's.
        self.assertEqual(set(core_enum("src/Sahar.Core/Art/Palette.cs", "Mood")), set(self.palette))
        self.assertEqual(16, len(self.palette))

    def test_rig_has_every_core_eyes_and_mouth(self):
        for e in core_enum("src/Sahar.Core/Expressions/Expression.cs", "Eyes"):
            self.assertIn(e, self.rig["eyes"])
            self.assertTrue(self.rig["eyes"][e], e)
        for m in core_enum("src/Sahar.Core/Expressions/Expression.cs", "Mouth"):
            self.assertIn(m, self.rig["mouths"])
            if m != "None":
                self.assertTrue(self.rig["mouths"][m], m)
        self.assertEqual([], self.rig["mouths"]["None"])

    def test_expressions_are_contiguous_and_valid(self):
        moods = set(core_enum("src/Sahar.Core/Art/Palette.cs", "Mood"))
        eyes = set(core_enum("src/Sahar.Core/Expressions/Expression.cs", "Eyes"))
        mouths = set(core_enum("src/Sahar.Core/Expressions/Expression.cs", "Mouth"))
        self.assertEqual(list(range(len(self.exprs))), [e["id"] for e in self.exprs])
        self.assertEqual(86, len(self.exprs))   # 0.22: 13 heart faces, then 10 work states, after the 30; 0.25: 33 life faces
        self.assertEqual(len(self.exprs), len({e["key"] for e in self.exprs}))
        for e in self.exprs:
            self.assertIn(e["mood"], moods, e["key"])
            self.assertIn(e["eyes"], eyes, e["key"])
            self.assertIn(e["mouth"], mouths, e["key"])
        self.assertEqual(["quran", "dizzy", "sick", "angry"], [e["key"] for e in self.exprs[26:30]])


    # ---- 0.10a: the sky (L1–L3) and the joy face (L4) ----

    def test_rig_sky_matches_the_design(self):
        sky = self.rig["sky"]
        spots = lambda xs, k: [tuple(d[f] for f in k) for d in xs]
        self.assertEqual([(150, 22, 0.9, 2.6, 0), (272, 120, 0.6, 3.4, 0), (46, 70, 0.7, 2.2, 0), (240, 236, 0.5, 3, 0), (36, 214, 0.55, 2.8, 0)],
                         spots(sky["outerStars"], ("x", "y", "scale", "period", "begin")))
        self.assertEqual({"d": "M0 -8 L2 -2 L8 0 L2 2 L0 8 L-2 2 L-8 0 L-2 -2Z", "fill": "#FFE7A8", "edge": "#C9963A", "edgeWidth": 1.3}, sky["star"])
        self.assertEqual({"d": "M0 -8 L1.6 -1.6 L8 0 L1.6 1.6 L0 8 L-1.6 1.6 L-8 0 L-1.6 -1.6Z", "fill": "#FFFFFF", "edge": None, "edgeWidth": 0}, sky["innerStar"])
        self.assertEqual([(84, 176, 0.55, 2.8, 0), (108, 192, 0.42, 3.4, 1.1), (138, 182, 0.5, 2.5, 0.5), (162, 170, 0.38, 3.8, 1.8), (124, 168, 0.32, 3.1, 2.4), (178, 188, 0.4, 2.9, 0.9)],
                         spots(sky["innerStars"], ("x", "y", "scale", "period", "begin")))
        self.assertEqual([(96, 168, 1.3, 2.2, 0.3), (150, 194, 1.1, 2.9, 1.4), (70, 186, 1.0, 3.3, 0.7), (118, 200, 1.2, 2.6, 2.0), (190, 176, 0.9, 3.1, 1.0)],
                         spots(sky["innerDots"], ("x", "y", "r", "period", "begin")))
        self.assertEqual({"cx": 120, "cy": 196, "rx": 86, "ry": 44, "gradCx": 0.5, "gradCy": 0.7, "gradR": 0.6, "offsets": [0, 0.6, 1], "opacities": [0.55, 0.28, 0]}, sky["wash"])

    def test_wash_stops_are_one_reviewed_table(self):
        stops = self.rig["sky"]["washStops"]
        self.assertEqual(set(self.palette), set(stops))
        self.assertEqual(["#8E7BE0", "#A897EA", "#CBC1F0"], stops["Calm"])   # the spec's L2, never darkened
        for mood, (inner, mid, outer) in stops.items():
            for c in (inner, mid, outer):
                self.assertRegex(c, r"^#[0-9A-F]{6}$", mood)
            self.assertEqual(self.palette[mood]["bottom"], outer, mood)
            self.assertNotEqual(inner, mid, mood)

    def test_joy_face(self):
        eyes = self.rig["eyes"]["Joy"]
        self.assertEqual(["M90 127 Q 100 115 110 127", "M130 127 Q 140 115 150 127", "M86 119 l-4 -3 M154 119 l4 -3"], [s["d"] for s in eyes])
        for s in eyes[:2]:
            self.assertEqual(("#2A2350", 3.6, "round", 1.0), (s["stroke"], s["strokeWidth"], s["lineCap"], s["opacity"]))
            self.assertNotIn("fill", s)
        self.assertEqual(("#2A2350", 2.0, "round", 0.55), (eyes[2]["stroke"], eyes[2]["strokeWidth"], eyes[2]["lineCap"], eyes[2]["opacity"]))
        mouth = self.rig["mouths"]["Joy"]
        self.assertEqual([("M110 138 Q 120 152 130 138", "#2A2350", 2.6, "round")], [(s["d"], s["stroke"], s["strokeWidth"], s["lineCap"]) for s in mouth])
        self.assertNotIn("fill", mouth[0])

    def test_moods_sheet_is_current(self):
        with tempfile.TemporaryDirectory() as tmp:
            subprocess.run([sys.executable, "-I", os.path.join(HERE, "moods_sheet.py"), "--out", tmp, "--no-png"], check=True, cwd=ROOT)
            made = open(os.path.join(tmp, "06-moods-sheet.svg"), "rb").read()
        committed = open(os.path.join(ROOT, "docs", "design", "character", "06-moods-sheet.svg"), "rb").read()
        self.assertEqual(committed, made)

if __name__ == "__main__":
    unittest.main()


class HeartFacesTests(unittest.TestCase):
    """0.22 H2: the 13 heart faces are the owner's original sheets (E4 #77–85, 89, 90, 100; E3 #60), part for part.
    The sheet fragments below were copied from those sheets (face: eyes then mouth; body: top/mid/bottom stops)."""
    SHEET = {
        "loves-you": ('<path d="M100 132 c-7 -6 -14 -12 -9 -18 c3 -4 8 -3 9 1 c1 -4 6 -5 9 -1 c5 6 -2 12 -9 18 Z" fill="#E5486D"/><path d="M140 132 c-7 -6 -14 -12 -9 -18 c3 -4 8 -3 9 1 c1 -4 6 -5 9 -1 c5 6 -2 12 -9 18 Z" fill="#E5486D"/><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>', ("#FFFFFF", "#FFEFF4", "#FFC2D3")),
        "sad": ('<ellipse cx="100" cy="127" rx="8.5" ry="9.5" fill="#2A2350"/><ellipse cx="140" cy="127" rx="8.5" ry="9.5" fill="#2A2350"/><circle cx="102" cy="123" r="3" fill="#FFFFFF"/><circle cx="142" cy="123" r="3" fill="#FFFFFF"/><path d="M89 114 l17 -6 M151 114 l-17 -6" stroke="#2A2350" stroke-width="2.4" stroke-linecap="round"/><path d="M92 138 q-3 6 0 9 q3 -3 0 -9" fill="#8CC8F2"/><path d="M114 145 q6 -5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>', ("#E9E6F7", "#C9C3E6", "#8E88B8")),
        "bored": ('<path d="M91 122 h18 M131 122 h18" stroke="#2A2350" stroke-width="3" stroke-linecap="round"/><path d="M92 123 a8 6 0 0 0 16 0 Z M132 123 a8 6 0 0 0 16 0 Z" fill="#2A2350"/><path d="M115 142 h10" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>', ("#FFFFFF", "#F1ECFF", "#CBC1F0")),
        "surprised": ('<ellipse cx="100" cy="124" rx="10.5" ry="13" fill="#2A2350"/><ellipse cx="140" cy="124" rx="10.5" ry="13" fill="#2A2350"/><circle cx="104" cy="118" r="4" fill="#FFFFFF"/><circle cx="144" cy="118" r="4" fill="#FFFFFF"/><ellipse cx="120" cy="144" rx="5" ry="6.5" fill="#2A2350"/>', ("#FFFFFF", "#FFF0E6", "#FFC7A6")),
        "scared": ('<ellipse cx="100" cy="126" rx="8.5" ry="10" fill="#2A2350"/><ellipse cx="140" cy="126" rx="8.5" ry="10" fill="#2A2350"/><circle cx="103" cy="122" r="3" fill="#FFFFFF"/><circle cx="143" cy="122" r="3" fill="#FFFFFF"/><path d="M90 110 l16 -5 M150 110 l-16 -5" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/><path d="M112 143 q4 -3 8 0 q4 3 8 0" fill="none" stroke="#2A2350" stroke-width="2.4" stroke-linecap="round"/>', ("#F1EEF8", "#DCD6EE", "#ABA3CC")),
        "proud": ('<ellipse cx="100" cy="124" rx="10" ry="12" fill="#2A2350"/><ellipse cx="140" cy="124" rx="10" ry="12" fill="#2A2350"/><path d="M103 113 l1.6 4 l4 1.6 l-4 1.6 l-1.6 4 l-1.6 -4 l-4 -1.6 l4 -1.6Z M143 113 l1.6 4 l4 1.6 l-4 1.6 l-1.6 4 l-1.6 -4 l-4 -1.6 l4 -1.6Z" fill="#FFFFFF"/><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>', ("#FFFFFF", "#FFF6DE", "#FFD889")),
        "shy": ('<path d="M91 125 q9 6 18 0 M131 125 q9 6 18 0" fill="none" stroke="#2A2350" stroke-width="3.6" stroke-linecap="round"/><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>', ("#FFFFFF", "#FFEFF4", "#FFC2D3")),
        "laughing": ('<path d="M91 127 q9 -10 18 0 M131 127 q9 -10 18 0" fill="none" stroke="#2A2350" stroke-width="4.2" stroke-linecap="round"/><path d="M111 139 q9 9 18 0 Z" fill="#2A2350"/><path d="M116 143 q4 6 8 0 Z" fill="#FF8FA3"/>', ("#FFFFFF", "#FFF0EA", "#FFC9B5")),
        "wink": ('<ellipse cx="100" cy="124" rx="9" ry="11" fill="#2A2350"/><circle cx="103" cy="119" r="3.4" fill="#FFFFFF"/><path d="M131 127 q9 -10 18 0" fill="none" stroke="#2A2350" stroke-width="4.2" stroke-linecap="round"/><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>', ("#FFFFFF", "#FFF0EA", "#FFC9B5")),
        "thinking": ('<ellipse cx="100" cy="124" rx="9" ry="11" fill="#2A2350"/><ellipse cx="140" cy="124" rx="9" ry="11" fill="#2A2350"/><circle cx="104" cy="116" r="3.6" fill="#FFFFFF"/><circle cx="144" cy="116" r="3.6" fill="#FFFFFF"/><path d="M115 142 h10" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>', ("#FFFFFF", "#F1ECFF", "#CBC1F0")),
        "singing": ('<path d="M91 125 q9 6 18 0 M131 125 q9 6 18 0" fill="none" stroke="#2A2350" stroke-width="3.6" stroke-linecap="round"/><ellipse cx="120" cy="143" rx="5" ry="6" fill="#2A2350"/>', ("#FFFFFF", "#FFF0EA", "#FFC9B5")),
        "missed-you": ('<path d="M100 132 c-7 -6 -14 -12 -9 -18 c3 -4 8 -3 9 1 c1 -4 6 -5 9 -1 c5 6 -2 12 -9 18 Z" fill="#E5486D"/><path d="M140 132 c-7 -6 -14 -12 -9 -18 c3 -4 8 -3 9 1 c1 -4 6 -5 9 -1 c5 6 -2 12 -9 18 Z" fill="#E5486D"/><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>', ("#FFFFFF", "#FFEFF4", "#FFC2D3")),
        "worried": ('<ellipse cx="100" cy="126" rx="8.5" ry="10" fill="#2A2350"/><ellipse cx="140" cy="126" rx="8.5" ry="10" fill="#2A2350"/><circle cx="103" cy="122" r="3" fill="#FFFFFF"/><circle cx="143" cy="122" r="3" fill="#FFFFFF"/><path d="M90 110 l16 -5 M150 110 l-16 -5" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/><path d="M112 143 q4 -3 8 0 q4 3 8 0" fill="none" stroke="#2A2350" stroke-width="2.4" stroke-linecap="round"/>', ("#FFFFFF", "#FFF0E6", "#FFC7A6")),
    }

    def test_each_heart_face_is_its_sheet_part_for_part(self):
        names = {v: k for k, v in E.palette_names().items()}
        by_key = {e[1]: e for e in E.EXPR}
        self.assertEqual(list(self.SHEET), [e[1] for e in E.EXPR[30:43]])
        for key, (face, body) in self.SHEET.items():
            _, _, mood, eyes, mouth, *_ = by_key[key]
            self.assertEqual(E.shapes(face), E.shapes(D.eyes(E.EYES[eyes]) + D.mouth(E.MOUTHS[mouth])), key)
            m = D.MOODS[names[mood]]
            self.assertEqual(body, (m["top"], m["mid"], m["bot"]), key)

    def test_the_first_30_are_unchanged(self):
        self.assertEqual(["idle", "music"], [e[1] for e in E.EXPR[:2]])
        self.assertEqual("angry", E.EXPR[29][1])
        self.assertEqual(list(range(86)), [e[0] for e in E.EXPR])


class WorkFacesTests(unittest.TestCase):
    """0.22: her own work states (Mark I) are the owner's sheet E2 #26–35, part for part: face (eyes then mouth), body
    stops (top/mid/bottom), and the moon's glyph with its two colours — copied from the sheet."""
    LOOK = '<ellipse cx="100" cy="124" rx="9" ry="11" fill="#2A2350"/><ellipse cx="140" cy="124" rx="9" ry="11" fill="#2A2350"/><circle cx="103" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="143" cy="119" r="3.4" fill="#FFFFFF"/>'
    SHEET = {
        "work-thinking": ('<ellipse cx="100" cy="124" rx="9" ry="11" fill="#2A2350"/><ellipse cx="140" cy="124" rx="9" ry="11" fill="#2A2350"/><circle cx="104" cy="116" r="3.6" fill="#FFFFFF"/><circle cx="144" cy="116" r="3.6" fill="#FFFFFF"/><path d="M115 142 h10" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>', ("#FFFFFF", "#EAF2FF", "#AFC9F2"), ("💭", "#8C92D8", "#232860")),
        "work-wrote": (LOOK + '<circle cx="97" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/><circle cx="137" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>', ("#FFFFFF", "#EAF2FF", "#AFC9F2"), ("💻", "#8C92D8", "#232860")),
        "work-reading": (LOOK + '<path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>', ("#FFFFFF", "#F1ECFF", "#CBC1F0"), ("📄", "#E3EEFB", "#3E5A86")),
        "work-searching": (LOOK + '<path d="M115 142 h10" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>', ("#FFFFFF", "#EAF2FF", "#AFC9F2"), ("🔎", "#E3EEFB", "#3E5A86")),
        "work-running": ('<ellipse cx="100" cy="126" rx="8" ry="8" fill="#2A2350"/><ellipse cx="140" cy="126" rx="8" ry="8" fill="#2A2350"/><circle cx="103" cy="123" r="2.6" fill="#FFFFFF"/><circle cx="143" cy="123" r="2.6" fill="#FFFFFF"/><path d="M90 111 l17 3 M150 111 l-17 3" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/><path d="M115 142 h10" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>', ("#FFFFFF", "#EAF2FF", "#AFC9F2"), ("⌨️", "#8C92D8", "#232860")),
        "work-long": ('<path d="M91 122 h18 M131 122 h18" stroke="#2A2350" stroke-width="3" stroke-linecap="round"/><path d="M92 123 a8 6 0 0 0 16 0 Z M132 123 a8 6 0 0 0 16 0 Z" fill="#2A2350"/><path d="M115 142 h10" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>', ("#E9E6F7", "#C9C3E6", "#8E88B8"), ("⏳", "#FFF4D2", "#D9A23A")),
        "work-asking": ('<ellipse cx="100" cy="124" rx="10.5" ry="13" fill="#2A2350"/><ellipse cx="140" cy="124" rx="10.5" ry="13" fill="#2A2350"/><circle cx="104" cy="118" r="4" fill="#FFFFFF"/><circle cx="144" cy="118" r="4" fill="#FFFFFF"/><ellipse cx="120" cy="142" rx="3.5" ry="4" fill="#2A2350"/>', ("#FFFFFF", "#FFF0E6", "#FFC7A6"), ("💬", "#FFE9DD", "#E07A52")),
        "work-done": ('<ellipse cx="100" cy="124" rx="10" ry="12" fill="#2A2350"/><ellipse cx="140" cy="124" rx="10" ry="12" fill="#2A2350"/><path d="M103 113 l1.6 4 l4 1.6 l-4 1.6 l-1.6 4 l-1.6 -4 l-4 -1.6 l4 -1.6Z M143 113 l1.6 4 l4 1.6 l-4 1.6 l-1.6 4 l-1.6 -4 l-4 -1.6 l4 -1.6Z" fill="#FFFFFF"/><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>', ("#FFFFFF", "#FFF6DE", "#FFD889"), ("🏆", "#FFF4D2", "#D9A23A")),
        "work-stopped": ('<ellipse cx="100" cy="126" rx="8.5" ry="10" fill="#2A2350"/><ellipse cx="140" cy="126" rx="8.5" ry="10" fill="#2A2350"/><circle cx="103" cy="122" r="3" fill="#FFFFFF"/><circle cx="143" cy="122" r="3" fill="#FFFFFF"/><path d="M90 110 l16 -5 M150 110 l-16 -5" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/><path d="M112 143 q4 -3 8 0 q4 3 8 0" fill="none" stroke="#2A2350" stroke-width="2.4" stroke-linecap="round"/>', ("#FFFFFF", "#FFF0E6", "#FFC7A6"), ("⏸️", "#FFE9DD", "#E07A52")),
        "work-new": ('<path d="M91 127 q9 -10 18 0 M131 127 q9 -10 18 0" fill="none" stroke="#2A2350" stroke-width="4.2" stroke-linecap="round"/><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>', ("#FFFFFF", "#FFF0EA", "#FFC9B5"), ("✨", "#E6E0FF", "#2A1C66")),
    }

    def test_each_work_face_is_its_sheet_part_for_part(self):
        names = {v: k for k, v in E.palette_names().items()}
        by_key = {e[1]: e for e in E.EXPR}
        self.assertEqual(list(self.SHEET), [e[1] for e in E.EXPR[43:53]])
        for key, (face, body, orb) in self.SHEET.items():
            _, _, mood, eyes, mouth, glyph, top, bottom, _ = by_key[key]
            self.assertEqual(E.shapes(face), E.shapes(D.eyes(E.EYES[eyes]) + D.mouth(E.MOUTHS[mouth])), key)
            m = D.MOODS[names[mood]]
            self.assertEqual(body, (m["top"], m["mid"], m["bot"]), key)
            self.assertEqual(orb, (glyph, top, bottom), key)

    def test_claude_codes_own_faces_are_untouched(self):
        by_key = {e[1]: e for e in E.EXPR}
        self.assertEqual((2, "Focus", "Focus", "Flat", "•••"), (by_key["claude-working"][0], *by_key["claude-working"][2:6]))
        self.assertEqual((4, "Happy", "Happy", "Grin", "✓"), (by_key["claude-done"][0], *by_key["claude-done"][2:6]))


class LifeFacesTests(unittest.TestCase):
    """0.25 «حياتها»: the owner's sheets E3 #51–59, 61–75 and E4 #91–99, part for part: the face (eyes then mouth), the
    body stops (top/mid/bottom), the moon's glyph and its two colours, and the particles the sheet draws around her —
    every fragment copied from the sheets."""
    SHEET = {
        "morning": ('<g><animateTransform attributeName="transform" type="scale" values="1 1;1 1;1 0.1;1 1" keyTimes="0;0.92;0.96;1" dur="6s" repeatCount="indefinite" additive="sum"/><ellipse cx="100" cy="124" rx="9" ry="11" fill="#2A2350"/><ellipse cx="140" cy="124" rx="9" ry="11" fill="#2A2350"/><circle cx="103" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="143" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="97" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/><circle cx="137" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/></g><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>',
                ('#FFFFFF', '#FFF0EA', '#FFC9B5'), ('🌅', '#FFF4D2', '#D9A23A'), []),   # 51 صباح الخير
        "noon": ('<g><animateTransform attributeName="transform" type="scale" values="1 1;1 1;1 0.1;1 1" keyTimes="0;0.92;0.96;1" dur="6s" repeatCount="indefinite" additive="sum"/><ellipse cx="100" cy="124" rx="9" ry="11" fill="#2A2350"/><ellipse cx="140" cy="124" rx="9" ry="11" fill="#2A2350"/><circle cx="103" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="143" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="97" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/><circle cx="137" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/></g><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>',
                ('#FFFFFF', '#FFF0EA', '#FFC9B5'), ('☀️', '#FFF4D2', '#D9A23A'), []),   # 52 الضهر
        "asr": ('<g><animateTransform attributeName="transform" type="scale" values="1 1;1 1;1 0.1;1 1" keyTimes="0;0.92;0.96;1" dur="6s" repeatCount="indefinite" additive="sum"/><ellipse cx="100" cy="124" rx="9" ry="11" fill="#2A2350"/><ellipse cx="140" cy="124" rx="9" ry="11" fill="#2A2350"/><circle cx="103" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="143" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="97" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/><circle cx="137" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/></g><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>',
                ('#FFFFFF', '#F1ECFF', '#CBC1F0'), ('🌤️', '#FFF4D2', '#D9A23A'), []),   # 53 العصر
        "maghrib": ('<g><animateTransform attributeName="transform" type="scale" values="1 1;1 1;1 0.1;1 1" keyTimes="0;0.92;0.96;1" dur="6s" repeatCount="indefinite" additive="sum"/><ellipse cx="100" cy="124" rx="9" ry="11" fill="#2A2350"/><ellipse cx="140" cy="124" rx="9" ry="11" fill="#2A2350"/><circle cx="103" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="143" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="97" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/><circle cx="137" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/></g><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>',
                ('#E9E4FF', '#B6A9EC', '#6E5CC0'), ('🌇', '#E6E0FF', '#2A1C66'), []),   # 54 المغرب
        "midnight": ('<path d="M91 122 h18 M131 122 h18" stroke="#2A2350" stroke-width="3" stroke-linecap="round"/><path d="M92 123 a8 6 0 0 0 16 0 Z M132 123 a8 6 0 0 0 16 0 Z" fill="#2A2350"/><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>',
                ('#E9E4FF', '#B6A9EC', '#6E5CC0'), ('🕛', '#E6E0FF', '#2A1C66'), ['Stars']),   # 55 صار نص الليل
        "week-start": ('<ellipse cx="100" cy="126" rx="8" ry="8" fill="#2A2350"/><ellipse cx="140" cy="126" rx="8" ry="8" fill="#2A2350"/><circle cx="103" cy="123" r="2.6" fill="#FFFFFF"/><circle cx="143" cy="123" r="2.6" fill="#FFFFFF"/><path d="M90 111 l17 3 M150 111 l-17 3" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>',
                ('#FFFFFF', '#EAF2FF', '#AFC9F2'), ('📆', '#E3EEFB', '#3E5A86'), []),   # 56 بداية الأسبوع
        "friday": ('<path d="M91 127 q9 -10 18 0 M131 127 q9 -10 18 0" fill="none" stroke="#2A2350" stroke-width="4.2" stroke-linecap="round"/><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>',
                ('#FFFFFF', '#F1ECFF', '#CBC1F0'), ('🕌', '#E0F5E4', '#2F8A4C'), []),   # 57 يوم الجمعة
        "weekend": ('<path d="M91 127 q9 -10 18 0 M131 127 q9 -10 18 0" fill="none" stroke="#2A2350" stroke-width="4.2" stroke-linecap="round"/><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>',
                ('#FFFFFF', '#FFF6DE', '#FFD889'), ('🎉', '#FFF4D2', '#D9A23A'), ['Confetti']),   # 58 الويكند
        "work-hour": ('<g><animateTransform attributeName="transform" type="scale" values="1 1;1 1;1 0.1;1 1" keyTimes="0;0.92;0.96;1" dur="6s" repeatCount="indefinite" additive="sum"/><ellipse cx="100" cy="124" rx="9" ry="11" fill="#2A2350"/><ellipse cx="140" cy="124" rx="9" ry="11" fill="#2A2350"/><circle cx="103" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="143" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="97" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/><circle cx="137" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/></g><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>',
                ('#FFFFFF', '#FFF0EA', '#FFC9B5'), ('⏱️', '#D6F5F1', '#3E9C94'), []),   # 59 ساعة شغل متواصلة
        "sunny": ('<path d="M91 127 q9 -10 18 0 M131 127 q9 -10 18 0" fill="none" stroke="#2A2350" stroke-width="4.2" stroke-linecap="round"/><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>',
                ('#FFFFFF', '#FFF0EA', '#FFC9B5'), ('☀️', '#FFF4D2', '#D9A23A'), []),   # 61 مشمس
        "cloudy": ('<path d="M91 122 h18 M131 122 h18" stroke="#2A2350" stroke-width="3" stroke-linecap="round"/><path d="M92 123 a8 6 0 0 0 16 0 Z M132 123 a8 6 0 0 0 16 0 Z" fill="#2A2350"/><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>',
                ('#FFFFFF', '#F1ECFF', '#CBC1F0'), ('☁️', '#EEEFF4', '#5A5D78'), []),   # 62 غايم
        "snow": ('<ellipse cx="100" cy="124" rx="10" ry="12" fill="#2A2350"/><ellipse cx="140" cy="124" rx="10" ry="12" fill="#2A2350"/><path d="M103 113 l1.6 4 l4 1.6 l-4 1.6 l-1.6 4 l-1.6 -4 l-4 -1.6 l4 -1.6Z M143 113 l1.6 4 l4 1.6 l-4 1.6 l-1.6 4 l-1.6 -4 l-4 -1.6 l4 -1.6Z" fill="#FFFFFF"/><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>',
                ('#FFFFFF', '#EEF7FF', '#BFDDF7'), ('❄️', '#E3EEFB', '#3E5A86'), ['Snow']),   # 63 عم تتلج
        "windy": ('<ellipse cx="100" cy="124" rx="10.5" ry="13" fill="#2A2350"/><ellipse cx="140" cy="124" rx="10.5" ry="13" fill="#2A2350"/><circle cx="104" cy="118" r="4" fill="#FFFFFF"/><circle cx="144" cy="118" r="4" fill="#FFFFFF"/><ellipse cx="120" cy="144" rx="5" ry="6.5" fill="#2A2350"/>',
                ('#FFFFFF', '#EEF7FF', '#BFDDF7'), ('🌬️', '#E3EEFB', '#3E5A86'), ['Wind']),   # 64 في هوا قوي
        "storm": ('<ellipse cx="100" cy="126" rx="8.5" ry="10" fill="#2A2350"/><ellipse cx="140" cy="126" rx="8.5" ry="10" fill="#2A2350"/><circle cx="103" cy="122" r="3" fill="#FFFFFF"/><circle cx="143" cy="122" r="3" fill="#FFFFFF"/><path d="M90 110 l16 -5 M150 110 l-16 -5" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/><path d="M112 143 q4 -3 8 0 q4 3 8 0" fill="none" stroke="#2A2350" stroke-width="2.4" stroke-linecap="round"/>',
                ('#F1EEF8', '#DCD6EE', '#ABA3CC'), ('⛈️', '#8C92D8', '#232860'), ['Rain']),   # 65 عاصفة رعدية
        "heat": ('<path d="M91 122 h18 M131 122 h18" stroke="#2A2350" stroke-width="3" stroke-linecap="round"/><path d="M92 123 a8 6 0 0 0 16 0 Z M132 123 a8 6 0 0 0 16 0 Z" fill="#2A2350"/><path d="M111 139 q9 9 18 0 Z" fill="#2A2350"/><path d="M116 143 q4 6 8 0 Z" fill="#FF8FA3"/>',
                ('#FFFFFF', '#FFE6DA', '#FFAE8E'), ('🌡️', '#FFE9DD', '#E07A52'), ['Sweat']),   # 66 حر كتير
        "freezing": ('<path d="M91 125 q9 6 18 0 M131 125 q9 6 18 0" fill="none" stroke="#2A2350" stroke-width="3.6" stroke-linecap="round"/><path d="M112 143 q4 -3 8 0 q4 3 8 0" fill="none" stroke="#2A2350" stroke-width="2.4" stroke-linecap="round"/>',
                ('#FFFFFF', '#EEF7FF', '#BFDDF7'), ('🥶', '#E3EEFB', '#3E5A86'), ['Shiver']),   # 67 برد كتير
        "rainbow": ('<ellipse cx="100" cy="124" rx="10" ry="12" fill="#2A2350"/><ellipse cx="140" cy="124" rx="10" ry="12" fill="#2A2350"/><path d="M103 113 l1.6 4 l4 1.6 l-4 1.6 l-1.6 4 l-1.6 -4 l-4 -1.6 l4 -1.6Z M143 113 l1.6 4 l4 1.6 l-4 1.6 l-1.6 4 l-1.6 -4 l-4 -1.6 l4 -1.6Z" fill="#FFFFFF"/><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>',
                ('#FFFFFF', '#FFF0EA', '#FFC9B5'), ('🌈', '#E6E0FF', '#2A1C66'), []),   # 68 قوس قزح
        "watching": ('<g><animateTransform attributeName="transform" type="scale" values="1 1;1 1;1 0.1;1 1" keyTimes="0;0.92;0.96;1" dur="6s" repeatCount="indefinite" additive="sum"/><ellipse cx="100" cy="124" rx="9" ry="11" fill="#2A2350"/><ellipse cx="140" cy="124" rx="9" ry="11" fill="#2A2350"/><circle cx="103" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="143" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="97" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/><circle cx="137" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/></g><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>',
                ('#FFFFFF', '#F1ECFF', '#CBC1F0'), ('🎬', '#8C92D8', '#232860'), []),   # 69 عم تحضر فيديو
        "gaming": ('<ellipse cx="100" cy="126" rx="8" ry="8" fill="#2A2350"/><ellipse cx="140" cy="126" rx="8" ry="8" fill="#2A2350"/><circle cx="103" cy="123" r="2.6" fill="#FFFFFF"/><circle cx="143" cy="123" r="2.6" fill="#FFFFFF"/><path d="M90 111 l17 3 M150 111 l-17 3" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>',
                ('#FFFFFF', '#FFF6DE', '#FFD889'), ('🎮', '#F2E4F7', '#5A2468'), []),   # 70 عم تلعب
        "podcast": ('<g><animateTransform attributeName="transform" type="scale" values="1 1;1 1;1 0.1;1 1" keyTimes="0;0.92;0.96;1" dur="6s" repeatCount="indefinite" additive="sum"/><ellipse cx="100" cy="124" rx="9" ry="11" fill="#2A2350"/><ellipse cx="140" cy="124" rx="9" ry="11" fill="#2A2350"/><circle cx="103" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="143" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="97" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/><circle cx="137" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/></g><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>',
                ('#FFFFFF', '#EAF2FF', '#AFC9F2'), ('🎙️', '#F2E4F7', '#5A2468'), ['Headphones']),   # 71 عم تسمع بودكاست
        "sad-song": ('<ellipse cx="100" cy="127" rx="8.5" ry="9.5" fill="#2A2350"/><ellipse cx="140" cy="127" rx="8.5" ry="9.5" fill="#2A2350"/><circle cx="102" cy="123" r="3" fill="#FFFFFF"/><circle cx="142" cy="123" r="3" fill="#FFFFFF"/><path d="M89 114 l17 -6 M151 114 l-17 -6" stroke="#2A2350" stroke-width="2.4" stroke-linecap="round"/><path d="M92 138 q-3 6 0 9 q3 -3 0 -9" fill="#8CC8F2"/><path d="M114 145 q6 -5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>',
                ('#E9E6F7', '#C9C3E6', '#8E88B8'), ('🎻', '#E3EEFB', '#3E5A86'), ['Headphones']),   # 72 أغنية حزينة
        "upbeat-song": ('<path d="M91 127 q9 -10 18 0 M131 127 q9 -10 18 0" fill="none" stroke="#2A2350" stroke-width="4.2" stroke-linecap="round"/><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>',
                ('#FFFFFF', '#FFF6DE', '#FFD889'), ('🎸', '#F2E4F7', '#5A2468'), ['Headphones', 'Notes']),   # 73 أغنية حماسية
        "song-ended": ('<g><animateTransform attributeName="transform" type="scale" values="1 1;1 1;1 0.1;1 1" keyTimes="0;0.92;0.96;1" dur="6s" repeatCount="indefinite" additive="sum"/><ellipse cx="100" cy="124" rx="9" ry="11" fill="#2A2350"/><ellipse cx="140" cy="124" rx="9" ry="11" fill="#2A2350"/><circle cx="103" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="143" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="97" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/><circle cx="137" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/></g><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>',
                ('#FFFFFF', '#F1ECFF', '#CBC1F0'), ('⏹️', '#EEEFF4', '#5A5D78'), []),   # 74 الأغنية خلصت
        "reading": ('<g><animateTransform attributeName="transform" type="scale" values="1 1;1 1;1 0.1;1 1" keyTimes="0;0.92;0.96;1" dur="6s" repeatCount="indefinite" additive="sum"/><ellipse cx="100" cy="124" rx="9" ry="11" fill="#2A2350"/><ellipse cx="140" cy="124" rx="9" ry="11" fill="#2A2350"/><circle cx="103" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="143" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="97" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/><circle cx="137" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/></g><path d="M115 142 h10" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>',
                ('#FFFFFF', '#EAF2FF', '#AFC9F2'), ('📖', '#F6E8DA', '#7A4E2E'), []),   # 75 عم تقرا
        "birthday": ('<ellipse cx="100" cy="124" rx="10" ry="12" fill="#2A2350"/><ellipse cx="140" cy="124" rx="10" ry="12" fill="#2A2350"/><path d="M103 113 l1.6 4 l4 1.6 l-4 1.6 l-1.6 4 l-1.6 -4 l-4 -1.6 l4 -1.6Z M143 113 l1.6 4 l4 1.6 l-4 1.6 l-1.6 4 l-1.6 -4 l-4 -1.6 l4 -1.6Z" fill="#FFFFFF"/><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>',
                ('#FFFFFF', '#FFF6DE', '#FFD889'), ('🎂', '#FFEAF0', '#D25A7A'), ['Confetti']),   # 91 عيد ميلادك
        "ramadan": ('<path d="M91 127 q9 -10 18 0 M131 127 q9 -10 18 0" fill="none" stroke="#2A2350" stroke-width="4.2" stroke-linecap="round"/><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>',
                ('#E9E4FF', '#B6A9EC', '#6E5CC0'), ('🏮', '#FFF4D2', '#D9A23A'), ['Stars']),   # 92 رمضان كريم
        "iftar": ('<path d="M91 127 q9 -10 18 0 M131 127 q9 -10 18 0" fill="none" stroke="#2A2350" stroke-width="4.2" stroke-linecap="round"/><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>',
                ('#FFFFFF', '#FFF0EA', '#FFC9B5'), ('🌙', '#FFF4D2', '#D9A23A'), []),   # 93 وقت الإفطار
        "suhoor": ('<path d="M91 122 h18 M131 122 h18" stroke="#2A2350" stroke-width="3" stroke-linecap="round"/><path d="M92 123 a8 6 0 0 0 16 0 Z M132 123 a8 6 0 0 0 16 0 Z" fill="#2A2350"/><path d="M114 141 q6 4.5 12 0" fill="none" stroke="#2A2350" stroke-width="2.6" stroke-linecap="round"/>',
                ('#E9E4FF', '#B6A9EC', '#6E5CC0'), ('🌟', '#E6E0FF', '#2A1C66'), []),   # 94 السحور
        "eid": ('<path d="M91 127 q9 -10 18 0 M131 127 q9 -10 18 0" fill="none" stroke="#2A2350" stroke-width="4.2" stroke-linecap="round"/><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>',
                ('#FFFFFF', '#FFF6DE', '#FFD889'), ('🎁', '#E0F5E4', '#2F8A4C'), ['Confetti']),   # 95 عيد مبارك
        "new-year": ('<ellipse cx="100" cy="124" rx="10" ry="12" fill="#2A2350"/><ellipse cx="140" cy="124" rx="10" ry="12" fill="#2A2350"/><path d="M103 113 l1.6 4 l4 1.6 l-4 1.6 l-1.6 4 l-1.6 -4 l-4 -1.6 l4 -1.6Z M143 113 l1.6 4 l4 1.6 l-4 1.6 l-1.6 4 l-1.6 -4 l-4 -1.6 l4 -1.6Z" fill="#FFFFFF"/><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>',
                ('#FFFFFF', '#FFF6DE', '#FFD889'), ('🎆', '#E6E0FF', '#2A1C66'), ['Fireworks']),   # 96 راس السنة
        "big-day": ('<g><animateTransform attributeName="transform" type="scale" values="1 1;1 1;1 0.1;1 1" keyTimes="0;0.92;0.96;1" dur="6s" repeatCount="indefinite" additive="sum"/><ellipse cx="100" cy="124" rx="9" ry="11" fill="#2A2350"/><ellipse cx="140" cy="124" rx="9" ry="11" fill="#2A2350"/><circle cx="103" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="143" cy="119" r="3.4" fill="#FFFFFF"/><circle cx="97" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/><circle cx="137" cy="129" r="1.6" fill="#FFFFFF" opacity="0.8"/></g><ellipse cx="120" cy="142" rx="3.5" ry="4" fill="#2A2350"/>',
                ('#FFFFFF', '#FFF0E6', '#FFC7A6'), ('⭐', '#FFF4D2', '#D9A23A'), []),   # 97 يوم مهم بالرزنامة
        "one-year": ('<ellipse cx="100" cy="124" rx="10" ry="12" fill="#2A2350"/><ellipse cx="140" cy="124" rx="10" ry="12" fill="#2A2350"/><path d="M103 113 l1.6 4 l4 1.6 l-4 1.6 l-1.6 4 l-1.6 -4 l-4 -1.6 l4 -1.6Z M143 113 l1.6 4 l4 1.6 l-4 1.6 l-1.6 4 l-1.6 -4 l-4 -1.6 l4 -1.6Z" fill="#FFFFFF"/><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>',
                ('#FFFFFF', '#FFEFF4', '#FFC2D3'), ('🥇', '#FFF4D2', '#D9A23A'), ['Confetti']),   # 98 سنة مع بعض
        "first-hello": ('<ellipse cx="100" cy="124" rx="10.5" ry="13" fill="#2A2350"/><ellipse cx="140" cy="124" rx="10.5" ry="13" fill="#2A2350"/><circle cx="104" cy="118" r="4" fill="#FFFFFF"/><circle cx="144" cy="118" r="4" fill="#FFFFFF"/><path d="M111 139 q9 10 18 0 Z" fill="#2A2350"/>',
                ('#FFFFFF', '#FFF0EA', '#FFC9B5'), ('👋', '#FFE9DD', '#E07A52'), []),   # 99 أول تعارف
    }

    def test_each_life_face_is_its_sheet_part_for_part(self):
        names = {v: k for k, v in E.palette_names().items()}
        by_key = {e[1]: e for e in E.EXPR}
        self.assertEqual(list(self.SHEET), [e[1] for e in E.EXPR[53:]])
        for key, (face, body, orb, parts) in self.SHEET.items():
            _, _, mood, eyes, mouth, glyph, top, bottom, extras = by_key[key]
            self.assertEqual(E.shapes(face), E.shapes(D.eyes(E.EYES[eyes]) + D.mouth(E.MOUTHS[mouth])), key)
            m = D.MOODS[names[mood]]
            self.assertEqual(body, (m["top"], m["mid"], m["bot"]), key)
            self.assertEqual(orb, (glyph, top, bottom), key)
            self.assertEqual(parts, extras, key)

    def test_new_particles_are_in_core_and_in_design(self):
        extras = core_enum("src/Sahar.Core/Expressions/Expression.cs", "Extras")
        self.assertIn("Wind", extras)
        self.assertIn("Fireworks", extras)
        self.assertTrue(D.particles("wind"))
        self.assertTrue(D.particles("fireworks"))

    def test_the_first_53_are_unchanged(self):
        self.assertEqual("work-new", E.EXPR[52][1])
        self.assertEqual(list(range(86)), [e[0] for e in E.EXPR])
