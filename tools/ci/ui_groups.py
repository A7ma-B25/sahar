"""Turns the ui-test `stages` input into the matrix of parallel Windows jobs (GitHub Actions output `groups=<json>`).

Groups are balanced from the stage times of run 42868496323 (seconds): motion 285 | smoke 2 + idle 10 + gallery 31
+ life 198 + face (new, ~30) | events 28 + menu 109 + prayer 112 + install (new, ~120) | perf 92 + senses 75 + games 49 + shell (new, ~90) + diag (0.15, ~90: «ابعت سجلّي», «اسمح بتصويرها»)
| settings (0.12, new: the settings app and the engine applying settings live, its own job)
| activities (0.13, new: every tag and card in light and dark, the knock, Claude Code's hooks; its own job)
| mind (0.14, new: her brain with a tiny pinned model; its own job)
| look (0.16, new: every new surface in light and dark, with screenshots; its own job)
| bubble (0.16, new: her speech bubble in light and dark, ~60 s; its own job)
| voice (0.23, new: the wake word, voice turns and her hands, with a WAV for the mic and fake Groq; its own job)
| eyes (0.24, new: her glances at real windows, the forbidden ones, «شو عالشاشة؟», with the fake brain; its own job)
| journal (0.26, new: «دفتري» — her diary by the fake brain, the page in light and dark, offline said plainly; its own job)
| jarvis (0.27, new: «جارفيس» — research handed to a fake Hermes end to end, restarts, the kill switch; its own job)
| learn (0.28, new: «مهاراتي» — a page and a PDF studied end to end, cited, never obeyed; its own job)
| reach (0.30, new: «بتوصلني من برا» — a line from outside answered by a fake brain, a fake hermes; its own job)
| find (0.32.1, new: «افتحي ودوّري» — open by name, her search window, its gate, his Chrome; fake web and fake brain; its own job).
0.16: persona («شخصية سحر» page) joins settings; quranbar (the native Quran bar, light and dark) joins activities.
"""
import json
import sys

GROUPS = [
    ("motion", ["motion"]),
    ("life", ["smoke", "idle", "gallery", "life", "face"]),
    ("menu", ["events", "menu", "prayer", "install"]),
    ("senses", ["perf", "senses", "games", "shell", "diag"]),
    ("settings", ["settings", "persona"]),
    ("activities", ["activities", "quranbar"]),
    ("mind", ["mind"]),
    ("look", ["look"]),
    ("bubble", ["bubble"]),
    ("voice", ["voice"]),   # 0.23 Mark I-a: her ear, her voice and her hands (its own job: whisper on the CPU)
    ("eyes", ["eyes"]),     # 0.24 Mark I-b: her eyes (real windows and pictures, the fake brain; its own job)
    ("journal", ["journal"]),   # 0.26 «دفتري»: her diary, the page, offline (the fake brain and fake Groq; its own job)
    ("jarvis", ["jarvis"]),     # 0.27 «جارفيس»: research through a fake Hermes (scene §1, restarts, kill switch; its own job)
    ("learn", ["learn"]),       # 0.28 «مهاراتي»: a page and a PDF studied end to end (fake brain and search model; its own job)
    ("reach", ["reach"]),       # 0.30 «بتوصلني من برا»: the outside door and her line out (fake brain, fake hermes; its own job)
    ("find", ["find"]),         # 0.32.1 «افتحي ودوّري»: open by name, her search window and its gate (fake web, fake brain; its own job)
    ("door", ["door"]),         # the first scene: a visit inside her, 20 times over (software 3D is slow: its own job)
]
ALL = [s for _, stages in GROUPS for s in stages]
# 0.14.1: stages run.ps1 knows but "ui-test all" never runs (mind-eval.yml runs the real 5 GB model by hand).
OPT_IN = ["mindeval"]
SMALL = 3  # this many stages or fewer run in one job: a second Windows job would cost more than it saves


def plan(arg):
    asked = [s.strip() for s in arg.split(",") if s.strip()]
    if not asked or asked == ["all"]:
        asked = ALL
    unknown = [s for s in asked if s not in ALL]
    if unknown:
        raise SystemExit(f"unknown stage(s): {', '.join(unknown)}")
    if len(asked) <= SMALL:
        return [{"name": "-".join(asked), "stages": ",".join(asked)}]
    groups = []
    for name, stages in GROUPS:
        mine = [s for s in stages if s in asked]
        if mine:
            groups.append({"name": name, "stages": ",".join(mine)})
    return groups


if __name__ == "__main__":
    print("groups=" + json.dumps(plan(sys.argv[1] if len(sys.argv) > 1 else "all"), separators=(",", ":")))
