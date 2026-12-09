# Phase 1 — diagnosis (spec §7)

First pass: 2026-12-06, 22:16–22:20, through the Claude door («يشوف ويجرّب»), 0.32.1 on his laptop, brain Gemma 4 E4B Q4_K_M on the RTX 4050, online Groq. Code causes come from reading main at 1872c3b. Numbers only; no text he typed, no page or screen content.

Not reachable through the door (each answered «بس لصاحبي، ومن عنده»): the screen look, the page read, research. Those wait for the sitting with him (plan Task 1 Step 3).

## Seen in this pass

| Ask (sent by me) | Route | Time | Right? |
|---|---|---|---|
| greeting | online chat | 5991 ms (first online turn, warm-up 5.4 s) | yes |
| clock | local clock | 254 ms | yes |
| weather | local action | 2571 ms | yes |
| «شو شايفة؟» | `Unknown` → router `screen` → local chat, no look | 7968 ms | **no**: she said she sees his screen and the night stars (made up) |
| «شو على الشاشة؟» | `ScreenLook` | 5 ms | refused on the door (expected) |
| «شو هالصفحة؟» | `Unknown` → online `chat` | 1294 ms | **no**: described the chat window as "the page" (made up) |
| «شو مكتوب بهالصفحة» | `Find` page | 5 ms | refused on the door (expected); the phrase is matched |
| abilities | online chat | 1586 ms | partly: lists eyes, but she does not use them in chat |
| 17 × 23 | online chat | 770 ms | yes |
| «شو صار معك اليوم؟» | online chat | 1572 ms | **no**: an invented day (tea, a friend on a messaging app); nothing from her real day |
| «شو عم تسمعي هلق؟» | online chat | 790 ms | **no**: invented; `music.now` not used |
| research | `Find` hers | 5 ms | refused on the door (expected) |
| 5-minute timer | fast | 5 ms | yes (a real 5-minute timer on his laptop, set by me at 22:17) |

## Per bug

- **1 (clicks eaten).** `sahar_windows` at 22:18: the chat surface was visible and takes the mouse on its full 672×1008 rect; its screenshot shows the card drawn inside with a transparent ring of about 36 px left and right, 30 px top and 48 px bottom (device pixels). That ring takes clicks meant for whatever is under it. Matches the code candidate (surface shadow margin, no window region). The catchers (menu ×3, game) were hidden. Still needed: one capture while he loses a click.
- **2 (local-only).** Code: confirmed (Weather and LyricsClient never read the flag). Not run (would change his setting).
- **3 (stop).** Needs his research. Code candidates in the plan, Task 6.
- **4 (Groq day).** Code: confirmed. Status shows `groq used=7/1000` today.
- **5 (hearing).** Mind log 21:39–21:55: 14 pieces checked, all `other` (no name heard), piece levels 128–501; seven `no piece in a minute` lines, loudest 114–1090 with floor 30. The floor sits at its minimum (quiet room or quiet mic). Pieces at level 128–172 were cut, so the 180 bound does not stop every quiet piece, but nothing matched her name. Next: the 20 sentences (Task 10) to split capture from text.
- **6 (screen).** Glances work: `eyes: glance ok` every 2 minutes (4.4–4.9 s, after a 10.8 s first one). The bare «شو شايفة؟» misses the screen command and the local chat answers without looking, and invents. This is the «ما بتعرف حالها إنها بتشوف» symptom, and it also looks like «غلط أحياناً». Matches the code cause (fixed phrase list).
- **7 ("dumb").** Three wrong answers above (the screen, the page, her day, the music); all four are "no tool, so she invents". Kept for the questions file only with his yes.
- **8 (diary).** Needs his yes to read. The online «شو صار معك اليوم؟» shows the same root as the diary: her real day does not reach the brain.
- **9, 10, 11, 12.** Code causes confirmed by reading (plan Tasks 3, 5, 7, 4). Not reproducible through the door.
- **14 (page).** Reproduced: «شو هالصفحة؟» → online chat, invented answer. «شو مكتوب بهالصفحة» → page read (refused only because it came through the door).

## New findings (not in §7; for him to decide)

- **A. Her UI froze for about 50 s.** `sahar_perf`: `ui stalls max=49746ms over250ms=5`, and `director.fullscreen maxMs=49921.5`. One full-screen check blocked her UI thread for ~50 s; four more over 250 ms in 35 minutes.
- **B. The model card says Gemma 4 E4B «بينفّذ أوامر»**, but the bench on this laptop marked it chat-only (commands 3/30).
- **C. The chat shows 10:17 for 22:17** (12-hour clock with no morning/evening mark).
- **D. Online turns invent her senses** (screen, music, her day) instead of saying she will look or check. Same root as bug 7; recorded for 2ج.

## His own pass (22:33–22:37)

| Ask | Route | Time | Seen |
|---|---|---|---|
| «شو هالصفحة؟» | `Unknown` → online chat | 2301 ms | bug 14 reproduced on his own chat |
| «شو مكتوب بهالصفحة» | `Find` page → `chrome-read ok` → local | 8568 ms | works: read his Chrome page and answered from it |
| «شو شايفة؟» | `Unknown` → local `screen` chat, no look | 2639 ms | bug 6 reproduced |
| «شو على الشاشة؟» | `ScreenLook` → `eyes: deep look refused (hidden)` | — | **new evidence for «ما بتشوف»**: the look targets the window he was on before her chat took the front (`MindEngine.Eyes.cs:279`, `_front.Hwnd`), and that window failed `EyeRules.Check`'s `Visible` test (`EyeRules.cs:75`). Chrome was open and in view. Candidate: `_front` holds a stale or non-visible window. |
| research | `Find` hers → browser window connected → `no-window` after 13.7 s → `find: search offline` | 13735 ms | **new**: her search returned nothing and fell back to "offline". Network looked flaky earlier (image check `NameResolutionError` at 22:01). Needs a second try before calling it a bug. «وقّف» on a Hermes run was not reached (this was the quick search, not Hermes). |

Hearing (same window): pieces at levels 137–312 checked, all `other`; `no piece in a minute (loudest 729, floor 30)`.

Her replies, read from the «تجربة Claude» screen he typed in: «شو على الشاشة؟» → she said there is no window in front of her (Chrome was open and in view), so the `hidden` refusal reaches him as "no window". Research → «ما زبط افتح شباك البحث. جرّب مرة تانية.» although the log shows the browser window connected in 167 ms; the search then ended `no-window`. **New finding E: the quick search fails right after its window connects.** To retry once before Task 1 closes.

## Bug 3 and 4 tests (Task 6)

- `JobRunnerTests.Stop_ThenFinish_StillStops` (Skip "phase 2أ: bug 3"): FAILS as predicted. `Assert.Equal() Failure: Expected: Stopped, Actual: Failed` (Finish overwrote the pending Stop, a finish run started instead). Confirms the cause.
- `JobRunnerTests.Stop_DuringFinishRun_StopsTheFinishRun` (NOT skipped): PASSES against current code. The "Stop checked late during the finish run" candidate is not confirmed; the finish run already honors a Stop made as it starts (r2 stopped, state Stopped). Kept as a regression guard.
- `OnlineStateTests.Groq_UsageKeptAcrossLocalMidnight_SameUtcDay` (Skip "phase 2أ: bug 4"): FAILS as predicted. `Expected: (100, 1000), Actual: (0, null)` (the Groq entry is keyed by local day and dropped at local midnight). Confirms the cause.

## Bug 5: the 20-sentence check (Task 10 Step 2, 23:29–23:40)

His 20 recordings (16 kHz mono, kept on the laptop only), run through `tools/ear/ear-check.ps1` (replica path, hook=0), Groq on his yes:

`total n=20 median_level=1498 cut=20 wake=7 wer_local=0.87 wer_groq=0.61`

- **Capture: passes.** Every clip was cut into a piece; his median speech level is 1498, far above the 180 bound. The «quiet mic» candidate does not hold at his normal distance.
- **Wake: fails.** The name was heard in 7 of 20 wake windows (local `whisper-small-q5_1`, first 2.5 s).
- **Text: fails.** Word-error rate 0.87 local, 0.61 Groq. Two local rows are above 1.0 (extra words: the small model invents).
- **Recording faults (the tool, not her ear):** clip 1 holds 0.5 s of speech in 34 s; clips 14, 15 and 19 start speaking within the first 0.1 s, so the recorder's start delay may have clipped «سحر». To be re-recorded after the recorder starts before the prompt.
- Open: how much of the word-error rate is dialect spelling (e.g. «دقايق» against «دقائق») rather than mishearing. Next: character-error rate, and the forms the wake window heard for the name.

**Second pass (punctuation no longer counted as words; letter-level error added):** `wer_local=0.80 wer_groq=0.57 cer_local=0.37 cer_groq=0.25`. Most of the word errors are dialect spelling; Groq gets three letters in four right.

**The wake ring is the failure, and the cause is the name's spelling.** He says the name the Syrian way; the transcribers write it as variants of «سحار»: Groq's first word was «ستحار»/«استحار»/«تحار»/«سحارو»/«سحوره» on most misses, and the local wake window often turned the opening into standard-Arabic filler (the small model). Name heard in the whole transcript: Groq 7/20, local 3/20 (only exact «سحر»/«سحار» count today). Fix (Task 10 Step 3, wake ring): add these forms to `WakeWord.Match` with a table test, then re-run the same recordings.

**After the name forms (db8173e), same 20 recordings:** her name is now found in the whole transcript 14/20 by Groq (was 7) and 6/20 locally (was 3); the wake window itself is unchanged at 7/20. Clip 1 is near-silent and counts as a miss. What is left is the local wake model, not the name list: on the first 2.5 s the small local model often writes standard-Arabic filler instead of what he said, so no list of forms can catch it. Next step is his choice: a bigger local model for the wake check, or Groq for it.

## 0.33.0 on his laptop (Task 13 Step 3, 2026-12-07 09:20–09:33)

Installed on his «إي» (installer from the branch's green ui-test run, SHA-256 checked, silent upgrade). Her data: the same file count in every folder before and after, sizes equal or grown by new log lines. Version 0.33.0+2d2fe7e.

| Check | Result |
|---|---|
| greeting | online 3615 ms (first online turn) |
| «شو هالصفحة؟» | page route, 6 ms (refused on the door, expected) — bug 14 fixed |
| «شو شايفة؟» | screen-look route, 8 ms (refused on the door, expected) — bug 6 fixed |
| «شو رأيك بالصفحة الجديدة؟» | chat (right) |
| «شو الشاشة الأحسن للألعاب؟» | `IsScreenAsk` false (right), but the brain router sent it `local (screen)` and she asked his OK to look; he said no. **New finding G** |
| timer 2 min + cancel | fast, 6 / 7 ms |
| 17 × 23 | online 525 ms, right |
| image / voice tool checks | ok / ok |
| expression, motion | ok |
| chat surface | region = card (600×930 of a 672×1008 window at 1.5x), mouse only on the card |
| logs (engine, mind, settings) | numbers and codes only; no text, link, title, path or name |
| perf | max UI stall 149 ms, none over 250 ms (finding A not seen) |

**New finding F:** Groq's day count read 1 before the upgrade and 0 right after her restart, the same local and UTC day. Look at it with bug 4 in 2أ.

**New finding G:** the brain router still sends a chat question that names the screen («شو الشاشة الأحسن للألعاب؟») to a screen look, which asks his OK. Same family as bug 6; for 2ج.

Still with him: bug 1 (normal use, the panel's clasp and the bubble's tail), bug 5 (her name by mic), bug 6 (10×3 screen measurement and the hidden deep-look target), bug 14 (live «شو هالصفحة؟» on his Chrome), bug 8 (diary digest counts).

## Sitting with him on 0.33.0 (2026-12-07 09:51–10:05): page and screen

| He typed (his own chat) | Route | Time | Seen |
|---|---|---|---|
| «شو هل الصفحة» | `Unknown` → online chat | 3948 ms | **missed**: the rule knows «هالصفحة», not «هل الصفحة»; she answered with questions. His call: no more phrases in rules; the online brain gets her tools and reads context (notebook 07/12, 2ج). |
| «شو هالصفحة؟» | `Find` page → `chrome-read ok` (0.4 s) → local | 6484 ms | **works**: he says she spoke about what is really on the page. Bug 14 confirmed on his laptop. |
| «شو شايفة؟» | `ScreenLook` → deep look (local) | 9669 ms | **looks now** (bug 6 route confirmed, no «hidden» refusal this time), but the description is general («a lot of text about a topic»): the local eyes see, the detail is weak. For 2ج with the brain change. |

## Bug 6 step 5 on his laptop (0.33.0 + d68ec68, 2026-12-08 20:15–20:40)

Installed on his «إي» (installer from ui-test run 48102999932, SHA-256 checked, silent upgrade). He typed «شو على الشاشة؟» in her own chat with Chrome open: `ScreenLook` → deep look (local) answered in 9.9 s, no «ما في شباك» (the target fell back to his top window under her chat).

**Measurement (10 screens × 3, each typed by him in her chat):** YouTube, a Wikipedia article, an HTML editor, an anime video playing, File Explorer, Windows Settings, a Microsoft games menu, Telegram, Calculator, a full-screen Avengers picture.

`screen right=28/30 asked=0/30 saw=30/30`

- Right: he judged the video (scenes change while it plays) right 3/3. Telegram was named WhatsApp twice, Telegram once (1/3). All others 3/3, with specific details (Wikipedia, the folder's name, Avengers Endgame).
- Time: the first look on a screen ~9.5–10 s; asked again on the same picture 1.2–2 s.
- Wording slips (for 2ج / the brain): she sometimes speaks of him in the third person («عم يكتبه»), once of herself as «شكلها», twice «إذا بدك تساعدني» for «أساعدك».
- He asked if she gets annoyed at the same question three times: her words were calm; the motions he saw (Sigh, Laugh) are her usual life turns.
- Nothing left the laptop: every look was local, no screenshot kept.

## Bug 8 step 1: her diary, counts only (2026-12-08, on his «إي»)

Read on the laptop by a read-only script (her store, decrypted in memory); only these counts left it. No text was printed, logged or kept.

| Day | Words | Sentences of 6+ words | Repeated from the 7 before | Names a feeling | Gives a reason | Notes |
|---|---|---|---|---|---|---|
| 12-01 | 137 | 9 | 0 | yes | no | 5 |
| 12-02 | 136 | 8 | 0 | yes | no | 7 |
| 12-03 | 127 | 10 | 0 | yes | no | 1 |
| 12-04 | 146 | 10 | 0 | yes | no | 24 |
| 12-05 | 177 | 9 | 0 | yes | no | 4 |
| 12-06 | 174 | 12 | 0 | yes | no | 11 |
| 12-07 | 168 | 13 | 0 | yes | no | 5 |
| 12-08 | (not written yet) | | | | | 4 |

- 12-07 is the first page written by 0.33.0+2d2fe7e, which carries the bug 8 fix (last 7 summaries, repeat check).
- No exact sentence repeats in any week. Four of seven pages are under the prompt's 150 words.
- "Feeling" and "reason" are counted by short local word lists (a heuristic for this count only, not a rule in her): every page names a feeling; none uses a reason word (لأنو، عشان، مشان، بسبب، كرمال). The spec wants a feeling **and why**, so the prompt's ask for the reason is not reaching the page, or she gives it in words the count does not catch. Step 6 (a test week he reads) decides.
- Not run: the same digest on Hermes (it would send her diary online).

## Bug 8 step 6: the test week he read, and the fix (2026-12-08)

Her local brain (gemma-4-E4B Q4, CPU) wrote 12-01..12-07 again into a test folder (`diag/life-diag`, test data only; her real diary untouched), from the real action log, with no heart marks (they are kept in memory only, so past days have none). He read the pages:
«بدي تكتب مشاعر كاملة معبرة عن نفسها هدول كتير قصير بالنسبة ل يوم كامل عرفت».

Fix dda3447 (his «صلح والغي الحد تبع الاحرف والكلمات»): her page in parts — morning, afternoon, evening (each only when something happened in it), then him and tomorrow — every feeling with its why; no word limits. The same test week again, counts only:

| Day | Words | Parts | Names a feeling | Gives a reason | Actions |
|---|---|---|---|---|---|
| 12-01 | 83 | 1 | no | no | 0 |
| 12-02 | 148 | 2 | yes | no | 5 |
| 12-03 | 196 | 3 | yes | yes | 2 |
| 12-04 | 265 | 4 | yes | yes | 49 |
| 12-05 | 294 | 4 | yes | yes | 21 |
| 12-06 | 283 | 4 | yes | yes | 36 |
| 12-07 | 78 | 1 | yes | yes | 14 (most likely her own words, not counted as her day) |

- Busy days about doubled; each part is still about 70 words (the local model's way). A day with nothing logged is only the closing.
- He: «ما بدي ترجع تعيد صياغة الايام يلي مرت بدي بس يصير بلا حد هي تكتب في وتشرح كلشي عم تعيشو». Past pages are never rewritten; from 08/12 on she writes with no limit. Installed on his laptop 08/12 23:10 (0.33.0+dda3447). Next: he reads the real page of 08/12 or 09/12; if still short, each part goes deeper (only on his «صلّح»).

## 2ج: the 13 check questions on the real main brain (09/12, his key, run by him)

`tools/mind/online_tools_eval.py`, OpenRouter `nvidia/nemotron-3.5-super-vl:free`, her shipped tool list (`tests/mind/golden/online-tools-offer.json`), tools offered only (nothing ran):

| Row | Expected | Chosen |
|---|---|---|
| 1, 12, 13 | none | none |
| 2, 3 | page.read | page.read |
| 4 | screen.look | screen.look |
| 5 | day.summary | day.summary |
| 6 | music.now | music.now |
| 7 | clock.now | clock.now |
| 8 | timer.start | **none** (miss) |
| 9 | weather.now | weather.now |
| 10 | prayer.next | prayer.next |
| 11 | clipboard.read | clipboard.read |

- **12/13** — the spec's bar (≥ 12/13 on the main brain) is met. The one miss is the plain timer ask (row 8): the brain answered with words, no call.
- Groq's Qwen3.8 (the fallback) was not run.
- Row 8 again, alone, five times (09/12, his key): **5/5** timer.start with minutes=5. The first run's miss was a one-off. One of the five wrote words beside its call; OnlineTurn wipes words written before the calls (her answer comes after the tool's result), so no claim reaches him before the timer ran.
