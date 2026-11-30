"""Exports Sahar's rig, palette and her expressions from design.py to the Core assets.

Run from the repo root:  python3 tools/art/export_rig.py [--out DIR]   (default src/Sahar.Core/assets)
"""
import argparse, json, os, re, sys
import xml.etree.ElementTree as ET

sys.path.insert(0, os.path.dirname(__file__))
import design as D

OUT = os.path.join("src", "Sahar.Core", "assets")
SCAN_EYES = ('<ellipse cx="100" cy="124" rx="10" ry="12" fill="#2A2350"/><ellipse cx="140" cy="124" rx="10" ry="12" fill="#2A2350"/>'
             '<circle cx="100" cy="124" r="5" fill="#7FE3D8"/><circle cx="140" cy="124" r="5" fill="#7FE3D8"/>'
             '<circle cx="102" cy="120" r="2" fill="#FFFFFF"/><circle cx="142" cy="120" r="2" fill="#FFFFFF"/>')

def shapes(fragment, inherited=None):
    """SVG fragment -> list of rig shapes (animations stripped, group paint inherited)."""
    root = ET.fromstring(f'<g xmlns="http://www.w3.org/2000/svg">{fragment}</g>')
    out = []
    def walk(el, paint):
        tag = el.tag.split('}')[-1]
        p = dict(paint)
        for k in ("fill", "stroke", "stroke-width", "stroke-linecap", "opacity"):
            if k in el.attrib: p[k] = el.attrib[k]
        if tag in ("animate", "animateTransform", "animateMotion"): return
        if tag in ("g", "svg"):
            for c in el: walk(c, p)
            return
        s = {"kind": tag}
        if tag == "path": s["d"] = el.attrib["d"]
        elif tag == "ellipse": s.update(cx=float(el.attrib["cx"]), cy=float(el.attrib["cy"]), rx=float(el.attrib["rx"]), ry=float(el.attrib["ry"]))
        elif tag == "circle": s.update(cx=float(el.attrib["cx"]), cy=float(el.attrib["cy"]), r=float(el.attrib["r"]))
        else: return
        fill = p.get("fill"); stroke = p.get("stroke")
        if fill and fill != "none": s["fill"] = fill
        if stroke and stroke != "none":
            s["stroke"] = stroke
            s["strokeWidth"] = float(p.get("stroke-width", "1"))
            s["lineCap"] = p.get("stroke-linecap", "butt")
        s["opacity"] = float(p.get("opacity", "1"))
        out.append(s)
    for c in root: walk(c, inherited or {})
    return out

EYES = {"Open": "open", "Happy": "happy", "Closed": "closed", "Focus": "focus", "Sparkle": "sparkle", "Mystic": "mystic",
        "Worried": "worried", "Wide": "wide", "Look": "look", "Up": "up", "Wink": "wink", "Half": "half", "Dizzy": "dizzy",
        "Heart": "heart", "Sad": "sad", "Joy": "joy"}
MOUTHS = {"Smile": "smile", "Grin": "grin", "Flat": "flat", "O": "o", "Sleepy": "sleepy", "Mystic": "mystic",
          "Wobble": "wobble", "BigO": "bigo", "Frown": "frown", "Tongue": "tongue", "Puff": "puff", "Sing": "sing", "Yawn": "yawn", "Joy": "joy"}

def rig():
    eyes = {k: shapes(D.eyes(v)) for k, v in EYES.items()}
    eyes["Scan"] = shapes(SCAN_EYES)
    mouths = {k: shapes(D.mouth(v)) for k, v in MOUTHS.items()}
    mouths["None"] = []
    parts = {
        "body": [{"kind": "path", "d": D.BODY, "fill": "$body", "opacity": 1.0}],
        "bodyHem2": [{"kind": "path", "d": D.BODY2, "fill": "$body", "opacity": 1.0}],
        "pleats": shapes('<g fill="none" stroke="$bottom" stroke-width="1.8" stroke-linecap="round" opacity="0.4"><path d="M120 62 q-9 3 -16 10"/><path d="M120 62 q9 3 16 10"/></g>'),
        "highlight": shapes('<path d="M58 104 C 70 78, 92 66, 112 64" fill="none" stroke="#FFFFFF" stroke-width="7" stroke-linecap="round" opacity="0.75"/>'),
        "blushL": [{"kind": "ellipse", "cx": 78, "cy": 142, "rx": 12, "ry": 6.5, "fill": "$blush", "opacity": 0.55}],
        "blushR": [{"kind": "ellipse", "cx": 162, "cy": 142, "rx": 12, "ry": 6.5, "fill": "$blush", "opacity": 0.55}],
        "leafStem": shapes('<path d="M120 60 C 120 48, 121 38, 124 28" fill="none" stroke="#5E9E70" stroke-width="4" stroke-linecap="round"/>'),
        "leafA": [{"kind": "path", "d": "M123 38 C 106 40, 94 30, 92 16 C 108 14, 120 24, 123 38 Z", "fill": "$leaf", "opacity": 1.0}],
        "leafVein": shapes('<path d="M123 38 C 112 34, 102 26, 96 18" fill="none" stroke="#8CC795" stroke-width="1.2"/>'),
        "leafB": [{"kind": "path", "d": "M124 32 C 138 30, 150 20, 152 8 C 136 8, 126 18, 124 32 Z", "fill": "$leaf", "opacity": 1.0}],
        "bud": [{"kind": "circle", "cx": 124, "cy": 27, "r": 4, "fill": "$bud", "opacity": 1.0},
                {"kind": "circle", "cx": 123, "cy": 26, "r": 1.4, "fill": "#FFFFFF", "opacity": 1.0}],
        "headphones": shapes('<path d="M50 128 C 48 74, 192 74, 190 128" fill="none" stroke="#2F3363" stroke-width="7" stroke-linecap="round"/>'
                             '<path d="M36 123 a9 9 0 0 1 9 -9 h2 a9 9 0 0 1 9 9 v16 a9 9 0 0 1 -9 9 h-2 a9 9 0 0 1 -9 -9 Z" fill="#2F3363"/>'
                             '<path d="M184 123 a9 9 0 0 1 9 -9 h2 a9 9 0 0 1 9 9 v16 a9 9 0 0 1 -9 9 h-2 a9 9 0 0 1 -9 -9 Z" fill="#2F3363"/>'),
    }
    return {"canvas": 300, "offsetX": 30, "offsetY": 30, "bodyWidth": 160,
            "leafGradient": ["#C4ECC2", "#6FB683"], "parts": parts, "eyes": eyes, "mouths": mouths, "sky": sky()}

def sky():
    """The 0.10a sky as shape data (not SVG): outer-star edge, the night wash, inner stars and dots, wash colours."""
    spot = lambda t: {"x": t[0], "y": t[1], "scale": t[2], "period": t[3], "begin": t[4]}
    dot = lambda t: {"x": t[0], "y": t[1], "r": t[2], "period": t[3], "begin": t[4]}
    names = palette_names()
    return {"star": {"d": D.STAR_D, "fill": "#FFE7A8", "edge": D.STAR_EDGE, "edgeWidth": D.STAR_EDGE_W},
            "outerStars": [spot(t) for t in D.OUTER_STARS],
            "innerStar": {"d": D.INNER_STAR_D, "fill": "#FFFFFF", "edge": None, "edgeWidth": 0},
            "innerStars": [spot(t) for t in D.INNER_STARS],
            "innerDots": [dot(t) for t in D.INNER_DOTS],
            "wash": dict(D.WASH),
            "washStops": {names[k]: [v[0], v[1], D.MOODS[k]["bot"]] for k, v in D.WASH_STOPS.items()}}

def palette_names():
    return {"calm": "Calm", "happy": "Happy", "focus": "Focus", "excited": "Excited", "sleepy": "Sleepy", "mystic": "Mystic",
             "alert": "Alert", "dim": "Dim", "error": "Error", "online": "Online", "hot": "Hot", "cold": "Cold", "love": "Love", "night": "Night",
             "sick": "Sick", "angry": "Angry"}

def palette():
    names = palette_names()
    return {names[k]: {"top": v["top"], "mid": v["mid"], "bottom": v["bot"], "glow": v["glow"], "bud": v["bud"], "blush": v["blush"]}
            for k, v in D.MOODS.items()}

# (id, key, mood, eyes, mouth, orbGlyph, orbTop, orbBottom, extras) — expressions board 1–25 (spec §5), then 26–29, then 30–42 (0.22 H2)
EXPR = [
    (0, "idle", "Calm", "Open", "Smile", None, None, None, []),
    (1, "music", "Happy", "Happy", "Smile", "🎵", "#C77AD6", "#5A2468", ["Headphones", "Notes"]),
    (2, "claude-working", "Focus", "Focus", "Flat", "•••", "#4A50A0", "#171A40", []),
    (3, "claude-permission", "Alert", "Open", "O", "؟", "#F7C29E", "#D77E50", []),
    (4, "claude-done", "Happy", "Happy", "Grin", "✓", "#9FE6DF", "#3E9C94", ["Hearts"]),
    (5, "timer-done", "Excited", "Open", "O", "🔔", "#FFE6A6", "#D9A23A", []),
    (6, "celebrate", "Excited", "Sparkle", "Grin", "🎆", "#8FD6A0", "#2F8A4C", ["Squish", "Confetti"]),
    (7, "rain", "Focus", "Open", "Flat", "🌧️", "#8FB4E2", "#3E5A86", ["Rain"]),
    (8, "battery-low", "Dim", "Closed", "Sleepy", "🪫", "#4A4D70", "#2A2D48", ["Grounded"]),
    (9, "charging", "Calm", "Open", "Smile", "🔋", "#4A50A0", "#171A40", []),
    (10, "download", "Calm", "Open", "Smile", "📥", "#4A50A0", "#171A40", []),
    (11, "sleep", "Sleepy", "Closed", "Sleepy", "🌙", "#3A3F7A", "#1E2350", ["Zzz"]),
    (12, "back", "Happy", "Open", "Grin", "☀️", "#FFF0B8", "#FFB45E", []),
    (13, "notification", "Happy", "Wide", "O", "📩", "#FFC7A6", "#E07A52", []),
    (14, "dnd", "Sleepy", "Closed", "Flat", "🔕", "#E36A6E", "#A9343A", []),
    (15, "offline", "Dim", "Worried", "Wobble", "📵", "#9A9DB5", "#5A5D78", ["Grounded"]),
    (16, "online", "Online", "Happy", "Grin", "🛜", "#9FE6DF", "#3E9C94", []),
    (17, "screenshot", "Calm", "Closed", "Smile", "📸", "#4A50A0", "#171A40", []),
    (18, "copied", "Calm", "Open", "Smile", "📋", "#8FB4E2", "#3E5A86", []),
    (19, "reminder", "Excited", "Open", "Smile", "📅", "#FFE6A6", "#D9A23A", []),
    (20, "error", "Error", "Worried", "BigO", "✕", "#F58A8E", "#B8343A", []),
    (21, "hot", "Hot", "Focus", "Flat", None, None, None, ["Steam"]),
    (22, "poked", "Happy", "Happy", "Grin", None, None, None, ["Squish"]),
    (23, "dragged", "Calm", "Wide", "BigO", None, None, None, []),
    (24, "break", "Happy", "Happy", "Smile", "☕", "#C9966A", "#7A4E2E", []),
    (25, "late-night", "Mystic", "Mystic", "Mystic", "✨", "#6E58C9", "#2A1C66", ["Stars"]),
    (26, "quran", "Calm", "Closed", "Smile", "📖", "#5FB38A", "#1F5A3E", ["Headphones"]),
    (27, "dizzy", "Calm", "Dizzy", "Wobble", "💫", "#FFE89A", "#C9A43A", ["Stars"]),
    (28, "sick", "Sick", "Dizzy", "Puff", "🤢", "#CDEFC2", "#5E9E4E", ["Sweat"]),
    (29, "angry", "Angry", "Half", "Puff", "💢", "#FFB3AC", "#B3261E", ["Steam"]),
    # 0.22 heart H2: the owner's original sheets (31/10/2026) E4 #77–85, 89, 90, 100 and E3 #60 — every part is one the
    # rig already has (eyes, mouth, mood colours, the moon's glyph and colours, particles), copied from the sheet.
    (30, "loves-you", "Love", "Heart", "Grin", "💗", "#FFEAF0", "#D25A7A", ["Hearts"]),          # 77 بتحبك
    (31, "sad", "Sleepy", "Sad", "Frown", "💧", "#E3EEFB", "#3E5A86", []),                      # 78 زعلانة
    (32, "bored", "Calm", "Half", "Flat", "💤", "#EEEFF4", "#5A5D78", []),                      # 79 ضجرانة
    (33, "surprised", "Alert", "Wide", "BigO", "❗", "#FFE9DD", "#E07A52", []),                  # 80 متفاجئة
    (34, "scared", "Dim", "Worried", "Wobble", "😨", "#EEEFF4", "#5A5D78", ["Shiver"]),         # 81 خايفة
    (35, "proud", "Excited", "Sparkle", "Grin", "🏅", "#FFF4D2", "#D9A23A", []),                # 82 فخورة فيك
    (36, "shy", "Love", "Closed", "Smile", "🌸", "#FFEAF0", "#D25A7A", []),                     # 83 خجلانة
    (37, "laughing", "Happy", "Happy", "Tongue", "😂", "#FFF4D2", "#D9A23A", ["Squish"]),       # 84 عم تضحك
    (38, "wink", "Happy", "Wink", "Smile", "😉", "#FFEAF0", "#D25A7A", []),                     # 85 بتغمزلك
    (39, "thinking", "Calm", "Up", "Flat", "🤔", "#E6E0FF", "#2A1C66", []),                     # 89 بتفكّر
    (40, "singing", "Happy", "Closed", "Sing", "🎤", "#F2E4F7", "#5A2468", ["Notes"]),          # 90 عم تغني
    (41, "missed-you", "Love", "Heart", "Grin", "🤗", "#FFEAF0", "#D25A7A", ["Hearts"]),        # 100 رجعت بعد غياب
    (42, "worried", "Alert", "Worried", "Wobble", "🧘", "#FFE9DD", "#E07A52", ["Sweat"]),       # 60 ساعتين بلا استراحة (قلقانة عليك)
    # 0.22 her own work states (for Mark I): the owner's sheet E2 #26–35, drawn for Claude Code, built as HER states
    # (Core WorkState / WorkFaces). The existing Claude Code activity faces (claude-*) stay as they are.
    (43, "work-thinking", "Focus", "Up", "Flat", "💭", "#8C92D8", "#232860", []),               # 26 بتفكّر
    (44, "work-wrote", "Focus", "Open", "Smile", "💻", "#8C92D8", "#232860", []),               # 27 كتبت كود / ملف
    (45, "work-reading", "Calm", "Look", "Smile", "📄", "#E3EEFB", "#3E5A86", []),              # 28 فتحت ملف
    (46, "work-searching", "Focus", "Look", "Flat", "🔎", "#E3EEFB", "#3E5A86", []),            # 29 عم تبحث بالويب
    (47, "work-running", "Focus", "Focus", "Flat", "⌨️", "#8C92D8", "#232860", []),             # 30 عم تشغّل أداة
    (48, "work-long", "Sleepy", "Half", "Flat", "⏳", "#FFF4D2", "#D9A23A", []),                # 31 طوّلت كتير
    (49, "work-asking", "Alert", "Wide", "O", "💬", "#FFE9DD", "#E07A52", []),                  # 32 عندها سؤال إلك
    (50, "work-done", "Excited", "Sparkle", "Grin", "🏆", "#FFF4D2", "#D9A23A", ["Confetti"]),  # 33 خلّصت مهمة كبيرة
    (51, "work-stopped", "Alert", "Worried", "Wobble", "⏸️", "#FFE9DD", "#E07A52", []),         # 34 وقفت بنص الشغل
    (52, "work-new", "Happy", "Happy", "Grin", "✨", "#E6E0FF", "#2A1C66", []),                 # 35 شغلة جديدة
    # 0.25 «حياتها»: the owner's sheets E3 #51–59, 61–75 (time, weather, media) and E4 #91–99 (occasions), part for part.
    # Every part is the rig's own; wind (#64) and fireworks (#96) are design.py's particles, new to the engine.
    (53, "morning", "Happy", "Open", "Grin", "🌅", "#FFF4D2", "#D9A23A", []),                   # 51 صباح الخير
    (54, "noon", "Happy", "Open", "Smile", "☀️", "#FFF4D2", "#D9A23A", []),                     # 52 الضهر
    (55, "asr", "Calm", "Open", "Smile", "🌤️", "#FFF4D2", "#D9A23A", []),                      # 53 العصر
    (56, "maghrib", "Night", "Open", "Smile", "🌇", "#E6E0FF", "#2A1C66", []),                  # 54 المغرب
    (57, "midnight", "Night", "Half", "Smile", "🕛", "#E6E0FF", "#2A1C66", ["Stars"]),          # 55 صار نص الليل
    (58, "week-start", "Focus", "Focus", "Smile", "📆", "#E3EEFB", "#3E5A86", []),              # 56 بداية الأسبوع
    (59, "friday", "Calm", "Happy", "Smile", "🕌", "#E0F5E4", "#2F8A4C", []),                   # 57 يوم الجمعة
    (60, "weekend", "Excited", "Happy", "Grin", "🎉", "#FFF4D2", "#D9A23A", ["Confetti"]),      # 58 الويكند
    (61, "work-hour", "Happy", "Open", "Smile", "⏱️", "#D6F5F1", "#3E9C94", []),                # 59 ساعة شغل متواصلة
    (62, "sunny", "Happy", "Happy", "Smile", "☀️", "#FFF4D2", "#D9A23A", []),                   # 61 مشمس
    (63, "cloudy", "Calm", "Half", "Smile", "☁️", "#EEEFF4", "#5A5D78", []),                    # 62 غايم
    (64, "snow", "Cold", "Sparkle", "Grin", "❄️", "#E3EEFB", "#3E5A86", ["Snow"]),              # 63 عم تتلج
    (65, "windy", "Cold", "Wide", "BigO", "🌬️", "#E3EEFB", "#3E5A86", ["Wind"]),                # 64 في هوا قوي
    (66, "storm", "Dim", "Worried", "Wobble", "⛈️", "#8C92D8", "#232860", ["Rain"]),            # 65 عاصفة رعدية
    (67, "heat", "Hot", "Half", "Tongue", "🌡️", "#FFE9DD", "#E07A52", ["Sweat"]),              # 66 حر كتير
    (68, "freezing", "Cold", "Closed", "Wobble", "🥶", "#E3EEFB", "#3E5A86", ["Shiver"]),       # 67 برد كتير
    (69, "rainbow", "Happy", "Sparkle", "Grin", "🌈", "#E6E0FF", "#2A1C66", []),                # 68 قوس قزح
    (70, "watching", "Calm", "Open", "Smile", "🎬", "#8C92D8", "#232860", []),                  # 69 عم تحضر فيديو
    (71, "gaming", "Excited", "Focus", "Grin", "🎮", "#F2E4F7", "#5A2468", []),                 # 70 عم تلعب
    (72, "podcast", "Focus", "Open", "Smile", "🎙️", "#F2E4F7", "#5A2468", ["Headphones"]),     # 71 عم تسمع بودكاست
    (73, "sad-song", "Sleepy", "Sad", "Frown", "🎻", "#E3EEFB", "#3E5A86", ["Headphones"]),     # 72 أغنية حزينة
    (74, "upbeat-song", "Excited", "Happy", "Grin", "🎸", "#F2E4F7", "#5A2468", ["Headphones", "Notes"]),  # 73 أغنية حماسية
    (75, "song-ended", "Calm", "Open", "Smile", "⏹️", "#EEEFF4", "#5A5D78", []),                # 74 الأغنية خلصت
    (76, "reading", "Focus", "Open", "Flat", "📖", "#F6E8DA", "#7A4E2E", []),                   # 75 عم تقرا
    (77, "birthday", "Excited", "Sparkle", "Grin", "🎂", "#FFEAF0", "#D25A7A", ["Confetti"]),   # 91 عيد ميلادك
    (78, "ramadan", "Night", "Happy", "Smile", "🏮", "#FFF4D2", "#D9A23A", ["Stars"]),          # 92 رمضان كريم
    (79, "iftar", "Happy", "Happy", "Grin", "🌙", "#FFF4D2", "#D9A23A", []),                    # 93 وقت الإفطار
    (80, "suhoor", "Night", "Half", "Smile", "🌟", "#E6E0FF", "#2A1C66", []),                   # 94 السحور
    (81, "eid", "Excited", "Happy", "Grin", "🎁", "#E0F5E4", "#2F8A4C", ["Confetti"]),         # 95 عيد مبارك
    (82, "new-year", "Excited", "Sparkle", "Grin", "🎆", "#E6E0FF", "#2A1C66", ["Fireworks"]),  # 96 راس السنة
    (83, "big-day", "Alert", "Open", "O", "⭐", "#FFF4D2", "#D9A23A", []),                      # 97 يوم مهم بالرزنامة
    (84, "one-year", "Love", "Sparkle", "Grin", "🥇", "#FFF4D2", "#D9A23A", ["Confetti"]),     # 98 سنة مع بعض
    (85, "first-hello", "Happy", "Wide", "Grin", "👋", "#FFE9DD", "#E07A52", []),               # 99 أول تعارف
]

def expressions():
    return [{"id": i, "key": k, "mood": m, "eyes": e, "mouth": mo, "orbGlyph": g, "orbTop": t, "orbBottom": b,
             "extras": ", ".join(x) if x else "None"} for i, k, m, e, mo, g, t, b, x in EXPR]

def write(name, data):
    with open(os.path.join(OUT, name), "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=1)
        f.write("\n")

if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default=OUT)
    OUT = ap.parse_args().out
    os.makedirs(os.path.join(OUT, "art"), exist_ok=True)
    write("art/sahar-rig.json", rig())
    write("palette.json", palette())
    write("expressions.json", expressions())
    print("exported rig, palette, expressions")
