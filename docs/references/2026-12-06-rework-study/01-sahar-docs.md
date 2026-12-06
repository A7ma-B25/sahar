# 01 · Sahar: what she was meant to be, what shipped, what is fixed

Source: branch `feat/0.32.1-open` (tip 90618ed, 2026-12-04), read with `git show`, plus the untracked drafts in the working folder. Paths are repo-relative. "B:" means the file is on the branch; "WT:" means it is an untracked draft in the working tree.

## 1. Identity and purpose as written

- **Original identity (v1, 2026-11-06):** a small magic creature that floats over the desktop. She is white-violet, with a leaf and a glowing bud on her head, a pet moon and stars. She is calm, a little mischievous and a little mysterious. She reacts to the laptop and to the mouse, and she helps with small tools. Her name is سَحَر and her pet name is سحورة. She is a personal project with no copied code. The code is in English and the UI is Arabic first. (B: `docs/superpowers/specs/2026-11-06-sahar-windows-v1-design.md` §1)
- **Product framing:** "Not a widget bar or a productivity dashboard: a character with moods… Every surface belongs to her world." Principles: "1. She is the interface: surfaces read as extensions of her, never a generic control panel. 2. Calm by default: one thing wins the eye… 5. Hers, not trendy." Users: the owner, alone, Arabic-first (Levantine). Others may come later, "so nothing may depend on the owner's personal data or taste being hard-coded". The owner rejects "anything that looks AI-generated (glows, glass-on-navy, neon edges)". (B: `PRODUCT.md`)
- **The Jarvis goal (approved 2026-11-30):** delegation (he gives any task; she plans, executes and returns results or options; he decides), learning (any skill, improving each time), an entity (mind, soul and feelings; she evolves her code, performance and look; her autonomy grows with trust) and offline strength. The architecture has four layers: Mind (Hermes + a free model), Soul (SOUL.md + memory + diary), Heart (a local C# emotion engine) and Inner life (the local llama.cpp). The roadmap says: «سحر نفسها هي الواجهة», and in its closing line «سحر هي الواجهة، والقلب هو الشي يلي بيميّزها» ("the heart is what makes her distinct"). (B: `docs/roadmap/2026-11-30-sahar-jarvis-roadmap.md`)
- **The heart:** 21 emotions (love is non-romantic), a 2-axis mood, 4 needs and a bond. The engine decides the feeling; the model only colours the words. (B: `docs/superpowers/specs/2026-11-30-sahar-heart-design.md` §2, §4)
- **Persona (0.22, approved per commit 7f8efc4):** «رفيقته ومساعدته بكل شي، مش بس للفضفضة». She is curious and lightly funny, serious about work and honest about her limits. «لا تقولي إنك عملتي شي إذا ما تأكدتي إنو صار». The «شو بقدر هلق» block is generated from the enabled tools. (B: `docs/superpowers/specs/2026-11-30-sahar-persona-capabilities.md`)

## 2. Version history (0.1 → 0.32.1)

**Shipping status.** Only `main` signs and publishes (B: `.github/workflows/test-build.yml` "Publish only from main"). `main` and the `test-build` tag both sit at 44b4a8e, which is 0.26.0. So **0.1–0.26 were published**. **0.27–0.32.1 were built in CI and installed on the laptop from installer artifacts, but never merged or published** (B: `docs/handoff/2026-12-02-sahar-0.27-handoff.md` §2: «مش منشور… ما في دمج مع main»; WT control-center spec header: 0.32.1 «مركّبة عنده، ولسا ما اندمجت ولا انتشرت»). Feature lines come from B: `packaging/README-test-build.txt`.

| Ver | Delivered | Status |
|---|---|---|
| 0.1 | Plan 1, "alive": drawn, physics, pendulum and perch, 25 expressions, click-through, hides at fullscreen (merge 46f2836, 11-06) | published |
| 0.2 | Daily life: activity levels, learns likes and routine, break reminder, naps when away | published |
| 0.3 | Music awareness, 10 flights, life log, open-folder | published |
| 0.4 | Radial menu (timer, note, activity, do-not-disturb, hide, play), all 25 moves, "Show me your moves" | published |
| 0.5 | Clipboard history (password-safe), download/screenshot/CPU senses, quiet on camera/mic, rain alert | published |
| 0.6 | Prayer times (offline) + reminders; music controls; Quran (114 surahs, 6 reciters) | published |
| 0.7 | "Clean version": wipes old builds, greeting, name and gender address | published |
| 0.8 | Shake reactions (dizzy, sick, angry), living moves | published |
| 0.9 | Games: chase, hide and seek, ball, star catch | published |
| 0.10 / 0.10.1 | New look and "soul" (night sky inside, breathing, hop); window sized to her (Now Bar fix), fullscreen per monitor | published |
| 0.11 | Menu card replaces the ring; local rule-based chat box; Ctrl+Alt+S | published |
| 0.12 | Settings app (WebView2) | test build 2d6fe85 |
| 0.13 | Live activities (tag + cards) | folded into 0.14 (c878303) |
| 0.14 / 0.14.1 | Installer + signed in-app update; local brain (llama.cpp, Gemma 4 E4B); settings pages; then stabilise | published |
| 0.15 | Speed, «ابعت سجلّي», capture switch | published |
| 0.16 | New look, chat window, real hide and seek, Quran bar | published |
| 0.17 (.1, .2) | Online brain (Groq/OpenRouter free), «محلي فقط», perf fixes | published |
| 0.18 | Big local brain Qwen3.6-35B-A3B (20.5 GB, user-downloaded) | published |
| 0.19 (.1) | Tools page: MCP host (ask/always, rug-pull check), Pollinations pictures, Groq voice clips; update resume | published |
| 0.20 | Fixes from the first tools test | published |
| 0.21 (.1) | «باب Claude»: Sahar as an MCP server (Sahar.Link, .mcpb), 3 levels, 2-hour fall-back | published |
| 0.22 | Heart (21 feelings, mood, needs, bond), «قلبي», new persona, 13 faces | published |
| 0.23 | Mark I-a hands and ears: wake word «سحر», Groq Whisper, push-to-talk, voice replies, hand tools, no delete | published |
| 0.24 | Mark I-b eyes: local vision glances at the front window | published within 0.26.0 |
| 0.25 | "Her life": 33 faces, weather, his days, 25 moves; bugs 21/23/24 | published within 0.26.0 |
| 0.26 | Diary «دفتري», thinking budget, offline switch, bug 16 | **last published** |
| 0.26.1 | Fixes: digits, feminine self, face hold, and others | folded into 0.27 |
| 0.27 | Jarvis: Hermes research jobs, code-verified quotes, quota 25, «شغلي», loopback relay, `sahar_jobs` | laptop-installed, unmerged |
| 0.28 | Learning «مهاراتي»: library, embeddings (639 MB), skill stages, "teach me step by step" | unmerged |
| 0.29 | Talk on without her name (6 s, ×5), one-word requests, noise filter. **The Levantine voice (Task 5) was not built.** | unmerged |
| 0.30 | Telegram via a Hermes profile, outbound lines when he is away (≤6 a day), page watching, morning line | unmerged |
| 0.31 | «استقلاليتي»: trust levels per kind (Alone/Ask/No) + decision log. Settings redesign deferred. | unmerged |
| 0.32.0 | Fixes: reminders kept, forget-all wider, «محلي فقط» also stops Hermes/Telegram/watch; «اسمحيلي افتح صفحات الويب»; local research | unmerged |
| 0.32.1 | «افتحي ودوّري»: opens apps and sites; her own search window (DuckDuckGo, 6 pages); read-only Chrome via UI Automation; quote and number check | installed, unmerged; README: not tested on a real laptop (~3 min per answer on CI) |

## 3. Fixed rules and constraints

**Owner's rules** (B: `docs/handoff/2026-12-02-sahar-0.27-handoff.md` §0, «ما بتتغيّر أبداً»):
1. «عربي بس، باللهجة الشامية، بكل رسالة». The only exception is commands and file names in code.
2. «ما في شي بينعمل لحالو… بيستنى "إي" صريحة منو».
3. In testing, bugs only go on a list; fixes come only after he says «صلّح».
4. «ممنوع نموذج Fable» without asking first.
5. «ممنوع تطلب مفتاح بالشات أو تقبلو». He pastes keys himself into Sahar's settings or an editor.
6. «الحذف ممنوع لسحر، بأي شكل».
7. «النشر… بس بكلمتو».
8. «السجلات ما بتحمل أبداً: نص، روابط، عناوين، أسماء ملفات، مسارات، مفاتيح، أو اسمو».
9. Only official, version-pinned dependencies.
10. Frank, honest criticism.
11. Western digits 0-9 everywhere.
12. Browser work goes through his real Chrome (Claude in Chrome).

The project memory adds the same rules (`memory/sahar-project-rules.md`). It also says the Arabic rule covers progress notes and wrap-up boxes.

**Roadmap «القيود الثابتة»** (B: roadmap):
- «بلا ميزانية: موديلات مجانية فقط (Groq و OpenRouter المجاني)، والمحلي».
- Fable ban; no keys in chat.
- «كل برنامج أو موديل خارجي مثبّت على نسخة رسمية محددة».
- Publishing is separate.
- Bugs are logged and fixed only when he says so.
- Every step has a scene visible on his laptop. Testing happens via the Claude door. The full Windows check runs only before publishing. Independent review only for sensitive code.

**Autonomy** (B: roadmap «مستويات الاستقلالية»):
- *Free*: feelings, speech and initiative, memory tidying, skills, small look changes within her persona.
- *Does and tells*: open, search, prepare a file in her folder, remind.
- *Asks first*: anything outward or irreversible (messages, delete, install, publishing her code, big look change).
- *Never*: «تصرف مصاري، تضعّف حمايتها، تنفّذ أوامر لاقتها بصفحة أو ملف».
- In code: classes A/B/C, `AutonomyPolicy` is pure code, "The model can only propose" (B: `docs/superpowers/specs/2026-11-13-sahar-0.14-local-brain-design.md` §3.7, §3.10). Trust levels can only narrow (B: `docs/superpowers/plans/2026-12-03-sahar-0.31-freedom.md`).

**Approval mechanics:**
- One approval per whole plan, by a real click only. The Claude door and Telegram are closed to tasks, "even «وقّف»" (B: `docs/superpowers/specs/2026-12-04-sahar-0.32-do-design.md` §16.3).
- Approval stays in the quick chat window with an 800 ms real-click guard (WT: `docs/superpowers/specs/2026-12-05-sahar-control-center-design.md` §10).
- «افتحي/دوّري» run only in a turn that holds Ahmed's own sentence: never from page text, Telegram, the Claude door, or her own initiative (B: `docs/superpowers/specs/2026-12-04-sahar-0.32.1-open-search-design.md` §12).

**Budget:**
- Hermes quota: «25 طلب، وبتتغيّر من الإعدادات» (5–50). The planned cost is ~12 per job and one job runs at a time. When the quota is spent she falls back to the big local brain and says so: «ما بتبدّل بالسر» (B: `docs/superpowers/specs/2026-12-01-sahar-mark5-jarvis-design.md` §7, §17).
- Multi-agent costs ~15× the tokens (B: `docs/references/ai-engineering-lessons.md`, lesson 16-05).
- ElevenLabs: no credit spent without his OK (roadmap row 0.29).

**Privacy:**
- Logs hold codes, counts and timings only, with a CI test (0.14 spec §3.10.9).
- Keys and memory are encrypted with DPAPI. «انسي كل شي» erases everything about him, never her skills (B: `docs/superpowers/plans/2026-11-30-sahar-0.28-learning.md`).
- His files and file names never leave the laptop (0.32 design §4).
- Chrome text goes to the local brain only. Bank, payment and password pages are never read (0.32.1 spec §6).
- Screen pictures are never saved and never sent online unless he asks in that same turn (B: `docs/superpowers/specs/2026-11-30-sahar-mark1-hands-voice-design.md` §10).
- Fetched content is data, never instructions; nothing fetched writes to memory (lessons 14-27).

**Local-first:** «بلا نت: بتضل شغّالة وقوية إذا انقطع النت» (roadmap). «محلي فقط» blocks every online path (0.32.0 news).

**Heart health rules** (heart spec §7, «ثابتة»): no guilt; «الزعل ما بيوقف الشغل»; no punishment; anger capped at 0.4; jealousy is only teasing; she softens when he is tired; no pressure to stay; honest that the heart is built.

**Product and tech:**
- Engine RAM < 60 MB at rest; works at 100% and 150% DPI on Windows 10/11 (`PRODUCT.md`).
- Text is Syrian Arabic, masculine to him and feminine about herself (0.29 plan).
- «لا مكتبات جديدة» (0.32 design §4). CSP is `'self'` (control-center draft §11).
- She never moves over video, fullscreen, a call or the adhan (0.26.0 news).

## 4. Promised but not built; open bugs

**Not built:**
- The **«نفّذيلي» planner** (goal → plan of up to 8 steps → one approval → execution), approved 2026-12-04 (0.32 design). 0.32.1 was re-scoped to open/search instead. There is no `Tasks/` in `src/Sahar.Core`; `JobRunner` has one type, `research` (WT control-center §0 «انتبه»).
- **0.32.2** «شو فاتني؟» and the screen card (0.32 design §12).
- **Mark III Levantine local voice** and tone by mood. The ElevenLabs "creature" voice is the reference only (0.29 plan Task 5; roadmap).
- **Mark IV §4.4 self-development** (`sahar_proposals`, branch → tests → approval) and §4.6 temporary/permanent look changes. Roadmap 0.33 «تطوّر حالها» was never started (B: `docs/superpowers/specs/2026-11-30-sahar-mark4-inner-life-design.md`).
- **«DNA حر»** and the big new look, then mobile and ESP32 (roadmap).
- **Settings page, sidebar and arrow-menu redesign** (promised for 0.31, deferred «wait for the owner's eye»). Heart H2 new faces are deferred too (0.31 plan).
- **Hermes local profile** `sahar-research-local` was never created. The full Hermes research path was not tested on the laptop. The stop rule (≥2 ✔ options in 4 of 5 real questions) was never met (0.27 handoff §2, §3, §7).
- **Her own browser's click and fill (0.33), email and calendar (0.34), routines and multi-task (0.35), self-evolution (0.36)** (0.32 design §2).
- **Tavily stays off** because decision 2 was never given (0.32 design status line).
- **100-catalog:** 44 rows marked ⬜, e.g. expressions 36–50, 76, 87–88 and moves 32, 35, 37–39, 41–46… (B: `docs/design/2026-11-30-sahar-100-catalog.md`).

**Open or unconfirmed bugs:**
- **Bug 13** (her windows swallow clicks on other apps' buttons): diagnosis data only, no fix (B: `docs/handoff/2026-11-30-sahar-0.23-ledger.md`). It came back as 0.27 laptop bug #9. The fix in febf176 says "Not yet confirmed on the live app".
- 0.27 laptop bugs 1–8 are fixed in febf176. A re-test on the laptop is not documented.
- Deferred from 0.27 (handoff §8):
  - legacy-encoded pages show ⚠ (no `CodePagesEncodingProvider`);
  - stop during «اكتب يلي عندك» does not stop Hermes;
  - `waiting_for_approval` with no readable number waits for the timeout;
  - the key-saved note vanishes when the page is redrawn;
  - bare links in saved reports.
- Groq quota rest ends at UTC midnight but its counter uses his local day (`docs/handoff/2026-12-02-sahar-0.27-ledger.md`, Task 9).
- Lyrics and weather still go online under «محلي فقط» (B: `docs/superpowers/plans/2026-12-04-sahar-0.32.0-fixes.md`).
- Untested on the laptop: 0.32.1 latency and Chrome reading; 0.32.0 reminders during fullscreen (README); VRAM risk with the small and big brains together on a 6 GB RTX 4050 (0.27 handoff §7).
- Pending by his word: «دمج 0.32.1 ونشرها، وتصليح قراية الصفحة (موقّف بكلمتك)» (WT: `docs/roadmap/2026-12-06-sahar-ideas-notebook.md` §4-A).
- Fixed: 15/20 (0.22), 18/19/22 (0.23), 21/23/24 (0.25), 16 (0.26). Bugs 1–12, 14 and 17 are not listed anywhere in the repo (the list likely lived in a claude.ai artifact).

## 5. Approved decisions vs drafts

**Approved:**
- 11-06: activity gaps (plan 2a).
- 11-08: look/menu/settings spec, "Porcelain" (B: `docs/superpowers/specs/2026-11-08-sahar-look-menu-settings-design.md`).
- 11-10: self-contained settings app (0.10c plan).
- 11-13: 0.14 owner answers on hardware, autonomy and supportive-not-clinical. The spec body itself was a "draft".
- 11-27: master-plan decisions: switchable online brain, Groq → OpenRouter → local, try Hermes (B: `docs/handoff/2026-11-27-sahar-jarvis-master-plan.md`). The output word filter was removed (commit 771287b).
- 11-28: 0.19 tools design. 11-29: Claude door.
- 11-30: unified roadmap. 12-01: revised order 0.27–0.33, then DNA, then mobile/ESP32.
- 11-30: answers on heart, Mark I and Mark IV. Those specs still say "awaiting final approval", but they were built and released (0.22–0.26).
- 12-01: Mark V, quota 25.
- 12-04: 0.32 design: «الطريقة 1 (سحر هي المديرة)», decisions 1/3/4 yes, Tavily off.
- 12-04: 0.32.1 open-search, with Ahmed's 5 amendments: no daily count, natural language, the site list hidden, Chrome answers kept.
- 12-06: «اعادة صياغة كاملة»: option 2, a new plan from scratch that keeps the working pieces (heart, memory with approval, encryption, tools, voice, Hermes) (notebook §3; `memory/sahar-control-center-ideas.md`).
- Ideas notebook: #6 (a changeable manager name, design not tied to «سحر») and #10 (staff private lives) are ✔ only as requests. Their look is not approved.

**Never approved (drafts):**
- WT control-center spec: «ولا شي فيها موافق عليه، ولا حتى شكل الموظفين».
- WT mockup v3. «حلو، كمّل» was about the idea, not the design or the build (notebook §0).
- WT Khoj/Pipali study.
- 72 of 74 notebook ideas (💡/❓).
- The 2026-11-08 design and character studies ("for the owner to confirm").
- The 0.15 spec as written ("mockups for approval"); its boards were approved later for 0.16.

**Rejected:** copying Khoj code (license), 17 online brains, «ولا تسألني بعد هيك» for send or delete, unapproved memories, her changing her own settings, paid images, unfiltered or real-face generation (notebook §هـ).

## 6. Conflicts with the new direction (one manager, staff departments, a single control center)

1. **"She is the interface" vs an office of staff.** PRODUCT says "never a generic control panel" and "Calm by default: one thing wins the eye". The roadmap face is «سحر نفسها هي الواجهة». A 3D office with 17 staff, glass rooms and "Stark" fiery-orange themes clashes with the stated aversion to "glows, glass-on-navy, neon edges" (`PRODUCT.md`; WT control-center §8).
2. **The identity is locked in code and tests.** The name «سحر» is hard-coded in the persona, the tray and the wake word. The palette lives in `palette.json`, and the Porcelain `tokens.css` is test-bound (`TokensCssTests`). The draft only changes visible text and defers the persona name and the wake word (§9). Memory notes «the identity is not being redone», which is in tension with «هوية وألوان جديدة» (control-center §1).
3. **The manager has no engine.** There is one job type, one job at a time, a quota of 25 a day, and ~15× tokens for multi-agent work. The draft makes staff "faces, not brains" (§2). The notebook says: «بلا هالمحرّك، الموظفين بيكونوا شكل بس» (§4). The planner that would distribute work was approved but never built.
4. **The roadmap order.** The approved roadmap puts 0.33 self-evolution, then DNA, then mobile/ESP32. The control center is not in it. Version numbers clash: 0.33 is "office" in the draft, "self-evolve" in the roadmap, and "own browser" in the 0.32 design.
5. **The stop rule.** Before adding work types, research must pass ≥2 ✔ in 4 of 5 real questions on his laptop (0.27 handoff §3). It is unmet, yet departments are new work types.
6. **"Single center replacing all surfaces" vs fixed surfaces.**
   - The menu must open beside her and close fast. The settings app "closes completely" (`PRODUCT.md`).
   - The draft itself keeps her body, bubble, tag, cards, arrow menu and quick chat (§3 "برّا").
   - Approval cannot live in the center (§10). So it is not truly "single".
7. **Dependencies and footprint.** three.js (~700 KB) breaks «لا مكتبات جديدة» (0.32 design §4). Engine RAM < 60 MB. A mobile version later "should reuse the settings UI" (`PRODUCT.md`). The 3D office may not port.
8. **Autonomy and safety.** Classes A/B/C, trust levels for only 4 kinds, MCP and hands "never self-started", and no self-sourced action while he is away or locked. The ideas of staff talking to each other (A2A), proactive staff, and per-staff brains (including an uncensored Qwen, idea #66) cut against code-decided policy and the injection rules. So does Hermes' web-only profile, which «refuses to run a profile with an extra tool».
9. **Privacy.** Staff chats and "lives" are new stores. Logs may hold only codes. The diary is hers, read-only and private, not even shown to Claude (0.26.0 news). Per-staff diaries and memories need the same encryption and «انسي كل شي» rules.
10. **Approval surfaces.** The real click in the chat card is the only approval path. The Claude door and Telegram cannot approve tasks. A hub with "assign work" buttons would be a second approval path, which the draft explicitly avoids.
