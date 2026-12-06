# Sahar rework — Phase 1: the bugs (§7), version 0.33

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every bug in spec §7 is diagnosed. Bugs 1–6, 9–12, 14 and the diary are fixed, each with a test that failed before the fix and passes after. Bugs 3 and 4 get their tests now and their fixes in 2أ. Bug 7's real questions are collected. The final full experience is clean, and 0.33 is on main on his word.

**Architecture:** Same codebase, no restructuring (that is phase 2). Each fix goes where all callers route through: one gate, one decoder, one parser. Pure rules live in `Sahar.Core` with unit tests. Engine and window fixes get a scripted check (`tests/ui/*.ps1` or a `sahar_*` tool run), because `Sahar.Core.Tests` cannot reach a window (spec §7: «يلي بالمحرّك ما إلو مكان لفحص وحدة، فبيصير فحص تشغيل مكتوب»). Code-reading already found the cause for bugs 2, 9, 10, 11, 12 and 14; the full experience (Task 1) confirms them and finds the causes that need his laptop (1, 5, 6, 8).

**Tech Stack:** C# .NET 10 (xUnit, `Sahar.Core.Tests`), JS (`node --test tests/web/*.test.mjs`), PowerShell 5.1 UI stages (`tests/ui/*.ps1`, `ui-test.yml`), the Claude door tools (`sahar_chat`, `sahar_windows`, `sahar_logs`, `sahar_perf`, `sahar_screenshot`) at level «يشوف ويجرّب».

**Spec:** `docs/superpowers/specs/2026-12-06-sahar-rework-design.md`: §7 (the bugs, how each is diagnosed, when each counts as fixed), §1 (rules), §14 row 1 (done when every bug has its test and the full experience is clean), §13.3 (reply-time baseline).

## Global Constraints

- Branch `phase1/bugs` from `main` (1872c3b) in a worktree. Nothing reaches `main` without his «إي». No publish, no tag, no release. Never `--force`.
- Version: `Directory.Build.props` `<Version>` and `packaging/mcpb/manifest.json` `"version"` become `0.33.0` in the last task (spec §14: «0.33، و0.34، وهيك»; each phase gets a number).
- Every fix: a test that fails on the current code first, then the fix, then the test passes (spec §7 «الفحص»). Engine and window fixes: a scripted check that fails before and passes after.
- Logs carry no text, link, address, file name, path, key or his name. Transcripts, screenshots, page text and diary text never enter logs (spec §1, §7).
- His data and her memory are never deleted. Diary reading for diagnosis only with his «إي» at that moment, and it never leaves the laptop (spec §7, problem 8).
- Voice recordings and test screenshots stay on the laptop under `%LOCALAPPDATA%\Sahar\diag\` and are kept only with his «إي»; they never enter the repo or logs (spec §7, problems 5 and 6).
- Bug 7 questions are saved as plain text in the repo, with nothing personal, only after he says yes to each (spec §7).
- Any download (a bigger whisper model, anything else) only on his «إي», with name, source and size.
- No ElevenLabs spending. No accounts. No sign-ins. Chrome is view-only.
- Bugs 3 and 4: tests now, marked `[Fact(Skip = "phase 2أ: bug N")]` so main stays green; 2أ removes the Skip and must pass them (spec §7: «فحوصاتهن بتنكتب هلق، ولازم تضل ناجحة عالمشغّل الجديد»).
- Bug 7 is not fixed here (spec: «ما منبني التوجيه مرتين»). Bugs 6 and 14 widen exactly one phrase rule each, nothing more.
- On his laptop `core.autocrlf=true` breaks `tools/ci` and `tools/art` tests locally; those run on CI (Linux). Not a finding.

## Review Focus

1. **A widened phrase rule steals ordinary chat** (bug 14's page rule catches «شو رأيك بصفحتي عالفيسبوك؟», bug 6's screen rule catches «شوفي شو بدك»). Expected: only requests about the open page / the screen route there. Pinned by the negative rows in Task 8's and Task 9's table tests.
2. **The local-only gate blocks the brain's local tools too** (`music.now`, `weather.now` read local state and must keep working). Pinned by Task 2's test that the local tools still answer with local-only on.
3. **The encoding fix turns real garbage into wrong text** (a page lying about its charset). Expected: an unknown name still gives ⚠, a known legacy name decodes. Pinned by Task 3's table (windows-1256, iso-8859-6, shift_jis, `x-bogus`).
4. **Bare-link fix opens an injection** (a page title with `](javascript:` or a URL with `)`). Pinned by Task 4's escape tests.
5. **The approval fix stops a run that was about to get a readable control** (Hermes sends the control one poll later). Pinned by Task 5's grace test: a readable control on poll 2 still reaches the normal approval branch.

## الوقت وكيف منختصرو

التقدير بلا وقت انتظار جوابك. «موظف ومراجع» يعني موظف بيكتب الفحص والتصليح، ومراجع بيفحصهن.

| المهمة | الوقت إذا كل شي مشي | من وقتك إنت |
|---|---|---|
| 1. الفرع والتجربة الكاملة والتشخيص الأول | ساعة ونص لـ ساعتين | حوالي 45 دقيقة: بتجرّب معي وبتقلي إي/لأ على كل سؤال غلط |
| 2. «محلي فقط» للأغاني والطقس | 40 دقيقة | — |
| 3. الترميز القديم ⚠ | 30 دقيقة | — |
| 4. الروابط العارية | 30 دقيقة | — |
| 5. «ناطر موافقة» للآخر | 40 دقيقة | — |
| 6. فحوصات الغلطين 3 و4 (بلا تصليح) | 30 دقيقة | — |
| 7. ملاحظة «انحفظ المفتاح» | 30 دقيقة | — |
| 8. صفحة كروم | 45 دقيقة | 5 دقايق: بتجرّبها |
| 9. الشاشة | ساعة للتصليح، ونص ساعة لقياس الـ10 شاشات × 3 | 15 دقيقة |
| 10. السمع | 3 لـ 4 ساعات | حوالي 30 دقيقة: بتقرا 20 جملة، وبعدين بتحكي معها |
| 11. النوافذ بتاكل الكبسات | ساعتين لـ 3 | 10 دقايق: بتقلي إيمت انأكلت كبسة |
| 12. المذكرات | ساعتين لـ 3 | 20 دقيقة: بتقرا المذكرات وبتقول رأيك |
| 13. التجربة الأخيرة والمراجعة والضم | ساعتين | 15 دقيقة: كلمتك عالضم |
| **المجموع** | **حوالي 16 لـ 20 ساعة شغل** | **حوالي 3 ساعات** |

وكل جولة تصليح بعد المراجعة بتزيد حوالي نص ساعة.

**كيف منختصر الوقت:**
1. الأغلاط يلي لقينا سببها من قراية الكود (2، 3، 4، 5، 6، 7) بتبلّش فحوصاتها الفاشلة وقت التجربة الكاملة، لأنو كتابة الفحص مش تصليح. التصليح بيستنى نتيجة التجربة بس.
2. شغل المحرّك (النوافذ)، وشغل الصفحات (ملاحظة المفتاح)، وشغل `Sahar.Core` ما بيلمسو نفس الملفات. فبيمشو بتلات فروع شغل بنفس الوقت، كل واحد بموظف لحالو، وبينضمّو عالفرع قبل التجربة الأخيرة. هيك بيوفّر حوالي 4 ساعات.
3. الأغلاط الصغيرة الواضحة (3، 4، 6) بياخدها موظف رخيص وسريع. والسمع والنوافذ لموظف أقوى.
4. تسجيلات الجمل العشرين منسجّلها مرة وحدة، ومنستعملها قبل التصليح وبعدو. فما بتعيد القراية.
5. المذكرات: بدل ما تستنى أسبوع، منكتب مذكرات آخر 7 أيام من أحداثها الحقيقية مرة وحدة (بموافقتك، بمحل تجربة ما بيلمس مذكراتها الحقيقية)، وبتقراهن بقعدة وحدة.
6. بعد كل تصليح ما منعيد كل الفحص الآلي (25 دقيقة). منشغّل بس الأقسام يلي انلمست (`stages=auto`)، حوالي 10 دقايق. والكامل مرة وحدة بالآخر.
7. وقت منطفّي سحر لقياس المكتبتين، منعمل فيه قياس المرحلة 1 كمان. فبتسكّر مرة وحدة.

---

### Task 1: Branch, full experience, first diagnosis (with him)

**Files:**
- Create: `docs/perf/2026-12-06-phase1-diagnosis.md`: one section per bug: what was seen, numbers, confirmed cause or the candidates left.
- Create: `docs/superpowers/bugs/2026-12-06-bug7-questions.md`: each wrong answer he said yes to keep: the question as he asked it, what she answered (summarised), what was expected. Nothing personal.

**Interfaces:** Produces for later tasks: the confirmed cause per bug (or the candidates), his answer on the 7-day usage rule, the `sahar_windows` output while a click is eaten (Task 11), his mic's speech level (Task 10), his active model and whether `EyesReady` is true (Task 9).

- [ ] **Step 1:** `git worktree add ../sahar-phase1 -b phase1/bugs main`. In it: `dotnet test tests/Sahar.Core.Tests` and `node --test tests/web/` → green (CRLF-only `tools/` failures excepted, see constraints).
- [ ] **Step 2: Full experience, all of it in one go** (his rule: «تعمل تجربة كاملة وتشوف كلشي ما تسالني كل شوي»). Through the door tools: chat (local and online routes), tools, songs, weather, research with «وقّف» and «اكتب يلي عندك», the Chrome page, the screen, the settings pages, the menus and cards, the quick chat. Re-check laptop bugs 1–8 from 0.27 (bug 13). Every wrong answer is noted with the question.
- [ ] **Step 3: With him, one short sitting.** (a) Bug 1: he works normally; when a click is eaten he says «هلق»; I run `sahar_windows` at once and save the output (roles, rects, flags, z-order, hers-under-cursor; no titles). (b) Bug 7: I read him the wrong answers from Step 2 one by one; each he says yes to goes in the questions file. (c) One question, plain words, options: her usage days are deleted after 7 days (`LocalSources.KeepDays = 7`, `src/Sahar.Core/Activities/LocalSources.cs:87`), which goes against «ما بتنمسح». Keep forever / keep N days / leave it. His answer goes in notebook §3 in his words; a «keep» answer adds one step to Task 2's commit list (`KeepDays` removal, with a test that a 30-day-old file is still there).
- [ ] **Step 4:** Write the diagnosis doc. Commit both docs on the branch: `docs: phase 1 diagnosis and bug 7 questions`.

---

### Task 2: Bug 2: songs and weather go online under «محلي فقط»

**Cause (code):** `Weather` (`src/Sahar.Engine/Senses/Weather.cs`: `FindAsync` :58, `CheckAsync` :82–112, timer :33–35) and `LyricsClient.GetAsync` (`src/Sahar.Core/Activities/Lyrics.cs:65–67`) never read `SaharSettings.MindLocalOnly`. The existing rule `WebRule` (`src/Sahar.Core/Jobs/WebRule.cs`) is used only by jobs, Find and Study.

**Files:**
- Modify: `src/Sahar.Core/Jobs/WebRule.cs`: one pure gate both use.
- Modify: `src/Sahar.Core/Activities/Lyrics.cs`, `src/Sahar.Engine/Senses/Weather.cs`, `src/Sahar.Engine/App.cs` (where `Weather` and the media source are built, :369–370, :854–864).
- Test: `tests/Sahar.Core.Tests/Jobs/WebRuleTests.cs`, `tests/Sahar.Core.Tests/Activities/LyricsTests.cs`.

**Interfaces:** Produces `WebRule.NetAllowed(SaharSettings s): bool` (false when `MindLocalOnly`). `LyricsClient.GetAsync` gains a `Func<bool> netAllowed` (constructor) checked before any request; when false it returns `LyricsStatus.Off`. `Weather` takes the same `Func<bool>` and skips `FindAsync`/`CheckAsync` network calls when false, keeping the last reading.

- [ ] **Step 1: Failing tests.** `WebRuleTests.NetAllowed_LocalOnly_False` / `_Online_True`. `LyricsTests.LocalOnly_NoRequest_Off`: a counting fake `HttpMessageHandler`, `netAllowed = () => false` → 0 requests, status `Off`. `LyricsTests.LocalOnlyOff_Fetches` → 1 request. Weather is `internal` to the engine: its gate is the same `Func<bool>`; its run check is Step 4.
- [ ] **Step 2:** `dotnet test --filter "FullyQualifiedName~WebRuleTests|FullyQualifiedName~LyricsTests"` → FAIL (no `NetAllowed`, no parameter).
- [ ] **Step 3:** Implement as in Interfaces. App passes `() => WebRule.NetAllowed(settings)` read at call time, so flipping the setting takes effect without restart.
- [ ] **Step 4:** Tests PASS. Run check: with local-only on, `sahar_tool_check` for `weather.now` and `music.now` still answers (local state), and the engine log shows no weather or lyrics fetch line for 11 minutes (one weather timer period + 1).
- [ ] **Step 5:** Commit `fix(local-only): weather and lyrics respect «محلي فقط» (bug 2)`.

---

### Task 3: Bug 9: legacy-encoded pages show ⚠

**Cause (code):** `PageFetcher.DecodeBody` (`src/Sahar.Core/Jobs/PageFetcher.cs:95–107`) tries legacy code pages and the meta sniff only when `codePages` (= `study`) is true; research, browse and fetch use `TextAsync` with `study:false`. `CodePagesEncodingProvider` is never registered, so `GetEncoding("windows-1256")` throws → null → ⚠.

**Files:** Modify `src/Sahar.Core/Jobs/PageFetcher.cs`. Test `tests/Sahar.Core.Tests/Jobs/PageFetcherTests.cs`.

- [ ] **Step 1: Failing tests.** Change `UnsupportedCharset_Unreachable` (:224–229): windows-1256 on the non-study path now decodes. Add a table `LegacyCharset_Decoded(charset, bytes, expected)` for `windows-1256`, `iso-8859-6`, `shift_jis`, header and `<meta charset>` both, on both `TextAsync` and `HtmlAsync`. Add `UnknownCharset_StillUnreachable` with `x-bogus`.
- [ ] **Step 2:** `dotnet test --filter FullyQualifiedName~PageFetcherTests` → FAIL.
- [ ] **Step 3:** Register `CodePagesEncodingProvider.Instance` once (static constructor of `PageFetcher`), run the meta sniff on both paths, drop the `codePages` parameter from `DecodeBody`. Unknown names stay null.
- [ ] **Step 4:** PASS, whole `PageFetcherTests` green. AOT: `dotnet publish src/Sahar.Engine -c Release` still builds (the provider is in the BCL; confirm no trim warning).
- [ ] **Step 5:** Commit `fix(fetch): legacy charsets decode on every path (bug 9)`.

---

### Task 4: Bug 12: bare links in saved reports

**Cause (code):** `ReportMarkdown.From` (`src/Sahar.Core/Jobs/ReportMarkdown.cs:51`) writes each source as `<url>`; `ReportSource(Url, Quote)` (`ResearchReport.cs:6`) has no label.

**Files:** Modify `src/Sahar.Core/Jobs/ReportMarkdown.cs`. Test `tests/Sahar.Core.Tests/Jobs/ResearchReportTests.cs`.

**Interfaces:** Produces `ReportMarkdown.Link(string url): string` → `[host](url)`, host without `www.`; a URL that does not parse stays as escaped plain text with no link.

- [ ] **Step 1: Failing tests.** `Source_HasHostLabel`: `https://www.example.org/a?b=1` → `[example.org](https://www.example.org/a?b=1)`. `Link_EscapesParen`: a `)` in the URL is written `%29`. `Link_NotHttp_NoLink`: `javascript:alert(1)` and `file:///c:/x` give no link. `Quote_StillNoLink`: a quote containing `[x](http://y)` stays escaped (existing `NoLink`).
- [ ] **Step 2:** `dotnet test --filter FullyQualifiedName~ResearchReportTests` → FAIL.
- [ ] **Step 3:** Implement `Link` with `Uri.TryCreate(..., UriKind.Absolute)`, `http`/`https` only; use it at :51. Card and chat lines (`ResearchCardView.cs`, `ResearchLine.cs`) are not saved reports: unchanged.
- [ ] **Step 4:** PASS. Commit `fix(report): sources saved as labelled links (bug 12)`.

---

### Task 5: Bug 10: «ناطر موافقة» with no readable control waits to the deadline

**Cause (code):** `HermesClient.StatusAsync` (`src/Sahar.Core/Jobs/Hermes/HermesClient.cs:204–209`) drops a pending control without `prompt_id` or integer `execution_generation`. `JobRunner` (:775, and :432 in `ContinueAsync`) then sees `waiting_for_approval` with no pending control and polls again until the 20/40-minute deadline; the `Kind.Approval` branch (:771) never runs.

**Files:** Modify `src/Sahar.Core/Jobs/Hermes/HermesClient.cs`, `src/Sahar.Core/Jobs/JobRunner.cs`. Test `tests/Sahar.Core.Tests/Jobs/JobRunnerTests.cs`, `tests/Sahar.Core.Tests/Jobs/Hermes/HermesClientTests.cs`.

**Interfaces:** `HermesRun` gains `int Unreadable` (count of pending controls dropped). `JobRunner` constant `UnreadableApprovalPolls = 3`.

- [ ] **Step 1: Failing tests.** `HermesClientTests.PendingWithoutPromptId_CountedUnreadable` → `Unreadable == 1`, `Pending` empty. `JobRunnerTests.WaitingApproval_Unreadable_FailsAfterGrace` (`[Fact(Timeout = …)]` like its neighbours): `StatusOf` returns `waiting_for_approval`, no pending, `Unreadable = 1` every poll → after 3 polls the job is `Failed` with error `approval`, `_online.Stopped` contains `r1`. `JobRunnerTests.WaitingApproval_ReadableOnPoll2_NormalApproval`: poll 1 unreadable, poll 2 readable → the normal approval branch runs (Review Focus 5).
- [ ] **Step 2:** `dotnet test --filter "FullyQualifiedName~JobRunnerTests|FullyQualifiedName~HermesClientTests"` → FAIL.
- [ ] **Step 3:** Count drops in `StatusAsync`; in both runner loops, `waiting_for_approval` with `Pending.Count == 0` increments a per-run counter (reset when the status changes); at 3 take the same path as the `Kind.Approval` branch (deny, stop, fail `approval`).
- [ ] **Step 4:** PASS. Commit `fix(jobs): unreadable approval fails after 3 polls, not at the deadline (bug 10)`.

---

### Task 6: Bugs 3 and 4: tests now, fixes in 2أ

**Files:** Test `tests/Sahar.Core.Tests/Jobs/JobRunnerTests.cs`, `tests/Sahar.Core.Tests/Mind/Online/OnlineStateTests.cs`.

- [ ] **Step 1: Bug 3 tests** (cause candidates from code: `Finish()` overwrites a pending Stop at `JobRunner.cs:213`; Stop during the finish run is checked late, :601–620). `Stop_ThenFinish_StillStops`: `OnStart = () => { _runner.Stop(id); _runner.Finish(id); }` → state `Stopped`, exactly one `Start`, `_online.Stopped == ["r1"]`. `Stop_DuringFinishRun_StopsTheFinishRun`: Stop on the second start (`r2`) → `Stopped` contains `r2`, state `Stopped`.
- [ ] **Step 2: Bug 4 test** (cause: `OnlineState.DayOf`, `OnlineState.cs:36–37`, keys Groq by his local day while Groq counts by UTC). `Groq_UsageKeptAcrossLocalMidnight_SameUtcDay`: `now` = 2026-12-06 23:30 +03:00; `Seen("groq", limit 1000, remaining 900)`; move `now` to 2026-12-07 01:00 +03:00 (22:00Z, same UTC day) → `Usage("groq") == (100, 1000)`.
- [ ] **Step 3:** Run each without Skip → FAIL (record the failure text in the diagnosis doc, which confirms the cause). Then add `Skip = "phase 2أ: bug 3"` / `"phase 2أ: bug 4"`.
- [ ] **Step 4:** Commit `test(jobs, online): bug 3 and 4 tests, fixed in 2أ`.

---

### Task 7: Bug 11: the «انحفظ» key note vanishes

**Cause (code):** `src/Sahar.Settings/web/js/hermes-ui.js`: `drawKeys` (:116–129) writes `hmKeyStored`, then its S1 block (:124–128) calls `reload()`, which runs `hermesSection` again; `sent` and the result span are per-call (:77), so the new draw finds `sent` empty and the note is gone.

**Files:** Modify `src/Sahar.Settings/web/js/hermes-ui.js`. Test `tests/web/hermes-section.test.mjs`.

- [ ] **Step 1: Failing test** `stored note survives the reload`: save a key, poll until `keys[p]` is true with `reload` firing, redraw → `hm-result-online` text equals `hmKeyStored`.
- [ ] **Step 2:** `node --test tests/web/hermes-section.test.mjs` → FAIL.
- [ ] **Step 3:** Keep the just-stored profiles in a module-level `Set` (beside `sidebarAsked`, :14); `drawKeys` writes the note for any profile in it; the set is cleared when he leaves the page (`hermesLeave`).
- [ ] **Step 4:** PASS, all `tests/web` green. Commit `fix(settings): «انحفظ» stays after the page redraws (bug 11)`.

---

### Task 8: Bug 14: «شو هالصفحة؟» goes to online chat

**Cause (code):** the only trigger for reading his Chrome page is `FindAsk.PageAsks` (`src/Sahar.Core/Find/FindAsk.cs:20`), a fixed list («شو مكتوب بهالصفحة», «اقريلي الصفحة», …). «شو هالصفحة؟» misses it, `FindGateRules.Route` leaves it `Unknown` (:111), `BrainRouter.Decide` sends it online as `chat`, and the online brain has no tools.

**Files:** Modify `src/Sahar.Core/Find/FindAsk.cs`. Test `tests/Sahar.Core.Tests/Find/FindAskTests.cs`.

**Interfaces:** Produces `FindAsk.IsPageAsk(string line): bool`, used by the existing `PageAsks` match. Rule: after the existing normalising, a line of at most 8 words that has a page word (صفحة/صفحه with any of ال، هال، بهال، بال prefixes; الموقع، هالموقع) and an ask word (شو، اقري، اقريلي، لخص، لخصيلي، فيها، مكتوب، what, read). The list stays as extra positives.

- [ ] **Step 1: Failing table test** `PageAsk_Phrasings`. True: «شو هالصفحة؟», «شو بهالصفحة», «شو مكتوب هون بالصفحة», «لخصيلي هالصفحة», «اقريلي الموقع», «شو في بهالصفحة يا سحر». False: «افتحيلي صفحة جديدة», «شو رأيك بصفحتي عالفيسبوك», «الصفحة الأولى من الكتاب حلوة», «سكري الصفحة», a 12-word line with صفحة.
- [ ] **Step 2:** `dotnet test --filter FullyQualifiedName~FindAskTests` → FAIL on the new true rows.
- [ ] **Step 3:** Implement `IsPageAsk`. Nothing else in the route changes (bug 7 is 2ج).
- [ ] **Step 4:** PASS, whole `Find` folder green. Run check with him: Chrome open on any page, he asks «شو هالصفحة؟» → she reads and answers from the page. `tests/ui/find.ps1` still green.
- [ ] **Step 5:** Commit `fix(find): «شو هالصفحة» reads his page (bug 14)`.

---

### Task 9: Bug 6: the screen

**Cause (code, three symptoms):**
- «ما بتعرف حالها إنها بتشوف»: `ChatCommands.ScreenAsks` (`src/Sahar.Core/Chat/ChatCommands.cs:53–69`) is a fixed list; bare «شو شايفة؟» and «شو على الشاشة» miss it, and `Normalize` does not fold ة/ه. Her persona (`Abilities.Eyes`, `src/Sahar.Core/Mind/Persona/Abilities.cs:31`) teaches one phrase, and says «ما بقدر أشوف الشاشة» whenever `EyesReady` is false.
- «ما بتشوف»: glances are skipped unless the active model is Gemma 4 E4B (`ModelCatalog.cs:54`, log `eyes: glance skipped (model)`); Task 1 records his model and `EyesReady`.
- «صح أحياناً وغلط أحياناً»: measured here.

**Files:** Modify `src/Sahar.Core/Chat/ChatCommands.cs`, `src/Sahar.Core/Mind/Persona/Abilities.cs`. Test `tests/Sahar.Core.Tests/Senses/SensesTests.cs`, `tests/Sahar.Core.Tests/Mind/Persona/AbilitiesTests.cs`.

**Interfaces:** Produces `ChatCommands.IsScreenAsk(string line): bool`, same shape as Task 8's rule: at most 8 words, a screen word (شاشة/شاشه with prefixes) or «شو شايفة/شايفه», plus an ask word; ة/ه folded in this rule only.

- [ ] **Step 1: Failing tests.** `ScreenAsk_Phrasings`. True: «شو شايفة؟», «شو شايفه», «شو على الشاشة», «شو عالشاشه», «شوفي الشاشة وقليلي شو فيها». False: «شوفي شو بدك», «الشاشة تبعي مكسورة», «شايفة الفيلم امبارح؟». `Abilities_EyesNotReady_SaysWhy`: when `EyesReady` is false because the model does not fit, the line says she can see once her local brain is the one that sees (no «ما بقدر أشوف» alone).
- [ ] **Step 2:** `dotnet test --filter "FullyQualifiedName~SensesTests|FullyQualifiedName~Abilities"` → FAIL.
- [ ] **Step 3:** Implement both. Abilities lists the three common phrasings, not one.
- [ ] **Step 4:** PASS. **Measurement (spec §7 problem 6, 3):** 10 fixed screens (a desktop, a Chrome page, a code editor, a video, a file window, a settings window, a game menu, a chat app, an empty desktop, a full-screen picture), each asked 3 times «شو على الشاشة؟». Count right descriptions. Screenshots stay on the laptop, kept only with his «إي». Result line in the diagnosis doc: `screen right=<n>/30 asked=<n>/30 saw=<n>/30`. The «fixed» number is agreed with him from this first count (spec).
- [ ] **Step 5:** If `saw < 30`: the cause is in the shot or the hand-off to the brain (the skipped-model path first). Fix with its own failing test (same task, new commit). He tries it and says it is good.
- [ ] **Step 6:** Commit `fix(eyes): she knows when he asks her to look (bug 6)`.

---

### Task 10: Bug 5: hearing (with him)

**Diagnosis, three rings, each measured on its own (spec §7):**

1. **Capture.** `EnergyVad` (`src/Sahar.Core/Mind/Voice/EnergyVad.cs:25`): a frame is voice only when RMS > max(`MinRms` 180, floor × 3), and the floor clamps at 30. The log line `no piece in a minute (loudest N, floor 30)` (`EarHost.cs:209–212`) means sound was there but no piece was cut. A quiet mic below 180 RMS is never heard: the strongest candidate.
2. **Speech to text.** Wake check: local `whisper-small-q5_1`, first 2.5 s, prompt «سحر» (`EarHost.cs:260–307`). The rest: Groq `whisper-large-v3-turbo` with `Lexicon.Prompt()`, local fallback (`Whisper.cs:213–247`).
3. **The answer.** Right text but a wrong answer → bug 7 (2ج), not hearing.

**Files:**
- Create: `tools/ear/sentences-ar.txt`: 20 everyday Syrian sentences, each starting with «سحر» (nothing personal).
- Create: `tools/ear/ear-check.ps1`: feeds each WAV through the existing test hook (`voice-feed`, `kind=none`, `MindEngine.Voice.cs:63` → `EarHost.Feed`) and through `WhisperHost.TranscribeAsync` local and Groq; compares with the sentence; prints only `n=<i> level=<rms> cut=<0|1> wake=<0|1> wer_local=<x> wer_groq=<x>` per sentence and a total line. Never prints text.
- Modify (expected, per Step 3's result): `src/Sahar.Core/Mind/Voice/EnergyVad.cs` and/or `WakeEar.cs`.
- Test: `tests/Sahar.Core.Tests/Mind/Voice/VoiceTests.cs` (EnergyVad cases) and `WakeEarTests.cs`.

- [ ] **Step 1 (GATE: his «إي» to record and keep):** He reads the 20 sentences once, at his normal distance and voice, into 16 kHz mono WAVs under `%LOCALAPPDATA%\Sahar\diag\ear\`. Never in the repo.
- [ ] **Step 2:** Run `ear-check.ps1` on the recordings. Record in the diagnosis doc: his median speech RMS, how many pieces were cut, how many wakes, word-error rate local and Groq.
- [ ] **Step 3: Fix the ring that fails, with a failing test first.**
  - Capture fails (cut < 20): `VoiceTests.QuietMic_SpeechCut`: synthetic PCM, floor 30, speech at the measured median RMS (if below 180) → one piece. Fix: `MinRms` becomes the lower of 180 and half his measured median, never below 60 (`ponytail:` comment: fixed bound, a calibration button if mics vary). Also `WakeEar`: the 2.5 s wake window starts at the piece's pre-roll, so «سحر» is not clipped; test `Wake_NameAtStart_NotClipped`.
  - Wake fails with good capture: `WakeWord.Match` forms from the recordings' misses go into its table test.
  - Text fails (WER high) with good capture: Groq first (prompt from `Lexicon`); a bigger local model only as a question to him with name and size (download gate).
- [ ] **Step 4:** Re-run `ear-check.ps1` on the same recordings → better on the failing ring. The «fixed» WER number is agreed with him from Step 2's count (spec).
- [ ] **Step 5:** He talks with her the way he talks with any voice assistant for a few minutes and says whether it is good (spec: «أحمد بيحكي معها متل ما بيحكي مع أي مساعد صوتي، وبيقول إنو صار منيح»). `tests/ui/voice.ps1` green.
- [ ] **Step 6:** Commit `fix(ear): she hears his voice at his mic's level (bug 5)` (and `tools/ear/`).

---

### Task 11: Bug 1: her windows eat other programs' clicks

**Candidates (code; Task 1's `sahar_windows` capture decides):**
- Surface windows (`SaharSurface`: cards, settings, quick chat) are rectangles with a transparent shadow margin of 24/20/24/32 DIP (`src/Sahar.Settings/Surfaces/SurfaceHost.cs:22, 343–344`), `WS_EX_TOPMOST` (`VisualWindow.cs:53`), no window region, no `WM_NCHITTEST`. Transparent WebView2 pixels still take the mouse. The 0.27 shaping (`InputWindow.Shape`, `src/Sahar.Engine/Host/Windows.cs:297–311`) never covered surfaces.
- Surface hide is lazy (300 ms, `SurfaceHost.cs:357–372`): a lost hide leaves an invisible window up.
- Full-screen catchers (`MenuCatcher`, `GameCatcher`) left visible after an exception between `Show` and `Hide`.
- The bubble input (`SpeechBubble.cs:246–248`) is a body-sized rectangle while shown.

**Files:** per the confirmed cause: `src/Sahar.Settings/Surfaces/SurfaceHost.cs` / `VisualWindow.cs` (region = the card's drawn rect, margins excluded), and/or the catcher `Show`/`Hide` paths (`try/finally`). Add a pure rule in Core: `LinkWindows.SurfaceOverhang(LinkWindow w, int cardWidth, int cardHeight): bool` (in `src/Sahar.Core/Link/LinkDial.cs`, beside `TakesMouse`) so `sahar_windows` flags a visible surface whose hit area is larger than its card. Test `tests/Sahar.Core.Tests/Link/LinkFixTests.cs`.

- [ ] **Step 1: Failing checks.** Unit: `Bug1_SurfaceOverhang_Flagged` (a surface rect 48×52 DIP larger than its card → flagged). Scripted: new stage step in `tests/ui/reach.ps1` (or the stage that opens cards): open a card, click a point inside the shadow margin with `SendInput`, and assert the window under that point (`WindowFromPoint`) is not hers. Fails today.
- [ ] **Step 2:** Run both → FAIL.
- [ ] **Step 3:** Fix the confirmed cause(s): `SetWindowRgn` to the card rect on every surface resize (same helper as `InputWindow.Shape`), and `try/finally` around catcher show/hide if the capture showed a catcher.
- [ ] **Step 4:** Both PASS; `ui (reach)` and `ui (menu)` stages green. With him: he works as usual for a while; no click is eaten. If one is, `sahar_windows` again and back to Step 3.
- [ ] **Step 5:** Commit `fix(windows): her cards take clicks only on the card (bug 1)`.

---

### Task 12: Bug 8: the diary

**Cause candidates (code):** `LifeRunner` (`src/Sahar.Core/Mind/Life/LifeRunner.cs`) gives the brain heart marks, action counts, perf counts and up to 8 chat gists, plus **only yesterday's summary**; no earlier entries, no repetition check. Temperature 0.8 on a thin digest repeats itself. The prompt asks 150–400 words; `LifeParse` accepts 80–600. It runs on the local brain only.

**Files:** Modify `src/Sahar.Core/Mind/Life/LifeRunner.cs`, `LifePrompt.cs`, `LifeParse.cs`. Test `tests/Sahar.Core.Tests/Mind/Life/LifeParseTests.cs` (and a `LifeRunnerTests.cs` beside it if none exists).

**Interfaces:** `LifeRunner` reads the last 7 entries' summaries (from `JournalStore`, already decrypted in memory, never logged). `LifeParse.Repeats(string entry, IReadOnlyList<string> last7): bool`: true when any sentence of ≥ 6 words appears in one of the last 7.

- [ ] **Step 1 (GATE: his «إي» to read her real diary on the laptop):** read what reached the brain for the last few entries (the digest) and the entries' lengths. Record in the diagnosis doc only counts: words per entry, repeated sentences, how many named a feeling and a reason. Run the same day's digest on the local brain and on Hermes once each (spec) and record the same counts.
- [ ] **Step 2: Failing tests.** `Prompt_HasLast7Summaries`. `Prompt_AsksFeelingAndWhy` (the prompt names one real event of the day and asks for her feeling and why). `Repeats_SentenceFromLast7_True` / `_NewText_False`. `Runner_Repeat_RetriesOnce_ThenStores` with a fake `ILlm` (first answer repeats, second is new → the second is stored). `Prompt_MinWords` = the number agreed from Step 1 (spec: «الرقم منتفق عليه بعد ما نشوف الطول الحالي»).
- [ ] **Step 3:** `dotnet test --filter FullyQualifiedName~Life` → FAIL.
- [ ] **Step 4:** Implement. If Step 1 showed the digest is empty on most days, the fix adds the day's real events the brain is missing (which ones: from Step 1's counts), with their own test.
- [ ] **Step 5:** PASS, `tests/ui/journal.ps1` green.
- [ ] **Step 6 (GATE: his «إي»):** Write diaries for the last 7 days from their real events into a test store (`SAHAR_LIFE_DIAG` folder under `%LOCALAPPDATA%\Sahar\diag\`, never her real diary), and he reads the week in one sitting. He says whether they are good (spec).
- [ ] **Step 7:** Commit `fix(life): diary about the real day, with feelings and no repeats (bug 8)`.

---

### Task 13: Final full experience, review, 0.33 (GATE: his «إي» to merge)

- [ ] **Step 1:** Bump `Directory.Build.props` `<Version>` and `packaging/mcpb/manifest.json` `"version"` to `0.33.0`. Commit `chore: 0.33.0`.
- [ ] **Step 2:** Push the branch (`phase1/bugs`; a branch push, not main). `ui-test.yml` dispatch on the branch with `stages=all` → green. `build.yml` green.
- [ ] **Step 3:** Install the branch build on his laptop (GATE: his «إي» for the download and for the install; the installer keeps his data: counts before and after, as phase 0 Task 4). Full experience again, all of it in one go. Every bug of §7 checked; bug 7 questions asked once more and recorded as «before 2ج».
- [ ] **Step 4:** Measurement left from phase 0 (spec §13.3: «القياس بالمرحلتين 0 و1»): reply time on the same three fixed-route questions → within 20% of 262 ms; the local-brain reply time (not measured in phase 0); Qwen only if he says «إي» to its download (about 20 GB). Results appended to `docs/perf/2026-12-06-phase0-baseline.md` as a phase 1 section.
- [ ] **Step 5:** Final whole-branch review on the most capable model, with this plan's Review Focus. One fix pass for Critical/Important.
- [ ] **Step 6 (GATE):** Ask him once: fast-forward `main` to the branch tip. On «إي»: `git merge-base --is-ancestor origin/main HEAD` then `git push origin HEAD:main`. No tag, no release.
