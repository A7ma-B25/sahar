# Sahar rework — Phase 0: 0.32.1 on main, on his laptop, first measurement

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** main holds 0.32.1 with every check green, 0.32.1 runs on Ahmed's laptop, and the first measurement (hardware, brain speed, her smoothness, her reply time) is saved.

**Architecture:** No product code. `main` (44b4a8e) is an ancestor of `feat/0.32.1-open` (90618ed, 247 commits ahead), so the merge is a fast-forward push, no merge commit, no tag. Measurement reuses what exists (the in-app benchmark «جرّبيني», `perf.txt` / `sahar_perf`, the Claude door's chat tools) plus one small script for the 1-vs-3 slot test.

**Tech Stack:** git + `gh` (read, and one workflow dispatch), PowerShell 5.1, the pinned llama.cpp b12207 runtime already in her install.

**Spec:** `docs/superpowers/specs/2026-12-06-sahar-rework-design.md` — §14 row 0, §13.3, §1 (rules), §16.

## Global Constraints

- Nothing is merged, pushed to main, downloaded, installed or committed to main without Ahmed's own «إي» in chat for that step. Each gate below asks once, in Syrian Arabic, in plain words.
- No publish, no tag, no release. `test-build` is never dispatched with `publish: true`.
- Never `--force`, never rewrite history, never delete a branch.
- Logs and printed numbers carry no text, link, address, file name, path, key or his name (spec §1).
- His data and her memory are never deleted; the install must keep them.
- Phase 0 gets no new version number (spec §14: «المرحلة 0 ما إلها رقم جديد»).
- Git Bash mangles `branch:path` arguments: prefix `MSYS_NO_PATHCONV=1` or use PowerShell.

## Review Focus

1. **main moved since 44b4a8e** (a bot or another session pushed): the plain push is refused as non-fast-forward. Expected: stop and tell him; never force, never merge locally without asking. Pinned by Task 2 Step 1 (`merge-base --is-ancestor` before the push).
2. **A push to main publishes something.** `build.yml` and `ui-test.yml` only upload artifacts today, but a release appearing would break «ما في نشر». Pinned by Task 2 Step 3 (releases list before and after).
3. **The install loses his data or memory** (an older Sahar with real memories is on his laptop). Pinned by Task 4 Steps 1 and 4 (counts before and after must match or grow).
4. **The slot script prints a path or a model name** (the model's file name is a path piece). Pinned by Task 5's self-test, which fails on any `\`, `/` or `.gguf` in output.
5. **Her own brain holds the GPU while the slot test runs**, so both numbers are wrong. Pinned by Task 5 Step 3's refusal when another `llama-server` is running.

## الوقت وكيف منختصرو

التقدير مبني على مدة جولات الفحص الآلي القديمة. وقت انتظار جواب أحمد مو محسوب.

| المهمة | الوقت إذا كل شي مشي | إذا في تصليح |
|---|---|---|
| 1. الفحوصات | حوالي 25 دقيقة: الفحص الآلي الكامل بياخد 20 لـ 25 دقيقة، وفحوصات جهازي بيخلصو قبلو | كل تصليح بياخد 30 لـ 60 دقيقة: موظف ومراجع، وإعادة الفحص يلي فشل |
| 2. الضم | 5 دقايق. والفحص الآلي يلي بيشتغل بعدو (حوالي 25 دقيقة) ما منستناه | — |
| 3. نسخة الجهاز والوثايق | 5 دقايق | — |
| 4. التنزيل والتثبيت والتجربة | 30 لـ 40 دقيقة | — |
| 5. أداة القياس والقياس | الأداة 30 لـ 40 دقيقة، والقياس حوالي 45 دقيقة | — |
| **المجموع** | **حوالي 3 لـ 4 ساعات** | **بيزيد ساعة تقريباً عن كل تصليح** |

**كيف منختصر الوقت:**
1. فحوصات جهازي والفحص الآلي بيشتغلو بنفس الوقت.
2. فحص العقل الحقيقي مطفي بهالجولة، لأنو ما في تغيير بعقلها. هاد بيوفّر حوالي 50 دقيقة.
3. أداة القياس (المهمة 5) بيكتبها موظف وقت منستنى الفحص الآلي، لأنها ما بتعتمد عليه.
4. بعد أي تصليح، ما منعيد كل الفحص الآلي. منشغّل بس الأقسام يلي لمسها التصليح (`stages=auto` من آخر نسخة خضرا) مع الفحص السريع. هيك بياخد حوالي 10 دقايق بدل 25.
5. ملف التثبيت منجيبو من جولة الفحص يلي عالفرع نفسو، لأنو نفس النسخة بالضبط يلي بتصير بالنسخة الرئيسية. هيك ما منستنى الفحص يلي بيشتغل بعد الضم.

---

### Task 1: Every check green on the 0.32.1 tip

**Files:** none unless a check is red; then the failing code and its test, on `feat/0.32.1-open`.

**Interfaces:** Produces: a commit `TIP` on `origin/feat/0.32.1-open` with green `core` (local) and a green `ui-test all` run. Task 2 pushes exactly `TIP`.

Known state (2026-12-06): no green full run exists for 90618ed. `test-build` on it was cancelled; `core` failed on 0f67f06 (fixed by 90618ed); `ui (find)` failed on rounds 4–7, and 0f67f06 moved his Chrome page to a by-hand check after install.

- [ ] **Step 1: Worktree on the tip**

Run: `git -C D:/dev/projects/sahar fetch origin && git -C D:/dev/projects/sahar worktree add ../sahar-phase0 origin/feat/0.32.1-open`
Expected: a detached worktree at 90618ed (or newer if the branch moved — note the sha).

- [ ] **Step 2: Local checks**

Run, in `../sahar-phase0`:
```
dotnet test tests/Sahar.Core.Tests -c Release
node --test "tests/web/*.test.mjs"
python -I -m unittest discover -s tools/ci -p "test_*.py"
python -I -m unittest discover -s tools/art -p "test_*.py"
```
Expected: all pass, 0 failed.

- [ ] **Step 3: Full UI run on CI** (a test run; it publishes nothing)

Run: `gh workflow run ui-test.yml --ref feat/0.32.1-open -f stages=all -f mind_eval=no`
Expected: one run whose jobs all end `success`. Check its result once when it ends (`gh run view <id> --json jobs`), no polling loop.

- [ ] **Step 4: If anything is red**

Use superpowers:systematic-debugging. Each fix gets a test that fails before and passes after, one commit per fix on a branch from the tip, pushed to `feat/0.32.1-open` (never main). Repeat Steps 2–3 on the new tip. If `ui (find)` still fails only on the page now checked by hand, that is a ruling for Ahmed, not a skip: tell him which check and why, and wait.

---

### Task 2: Fast-forward main (GATE: his «إي»)

**Files:** none.

**Interfaces:** Consumes `TIP` from Task 1. Produces `origin/main == TIP`.

- [ ] **Step 0: Ask him** — «كل الفحوصات خضرا على 0.32.1. بحطها بالنسخة الرئيسية هلق؟ ما في نشر ولا رقم نسخة.» Continue only on «إي».

- [ ] **Step 1: Still a fast-forward?**

Run: `git fetch origin && git merge-base --is-ancestor origin/main TIP; echo $?`
Expected: `0`. Anything else: stop, tell him main moved.

- [ ] **Step 2: Push**

Run: `gh api repos/:owner/:repo/releases --jq length` (note N), then `git push origin TIP:refs/heads/main`
Expected: `44b4a8e..<TIP> TIP -> main`, no `+`, no `forced update`.

- [ ] **Step 3: Verify**

Run: `git fetch origin && git rev-parse origin/main` and `gh api repos/:owner/:repo/releases --jq length`
Expected: the sha equals `TIP`; the count equals N. When the push-triggered `build` and `ui-test` runs on main end, read each once: `success`.

---

### Task 3: His checkout on main, the docs (GATE: his «إي» for the docs commit)

**Files:** commit only — `docs/superpowers/specs/2026-12-06-sahar-rework-design.md`, `docs/roadmap/2026-12-06-sahar-ideas-notebook.md`, `docs/superpowers/plans/2026-12-06-*.md`, `docs/references/2026-12-06-*.md`, and the other untracked files under `docs/` that `git status` lists (show him the list first).

- [ ] **Step 1: Switch** — in `D:/dev/projects/sahar`: `git switch main && git pull --ff-only`. Expected: on `main` at `TIP`; the untracked docs are still there (`git status` lists them).
- [ ] **Step 2: Clean stale worktree records** — `git worktree prune -v`. Expected: only entries whose folders are already gone are listed; no folder is removed.
- [ ] **Step 3: Ask him** — show the file list, «بحفظ هالوثايق بالنسخة الرئيسية؟». On «إي»: `git add <the listed files>`, `git commit -m "docs: rework design, ideas notebook, phase 0 plan"`, `git push origin main`. Expected: plain fast-forward push. On «لا»: leave them untracked.

---

### Task 4: 0.32.1 on his laptop, one full test (GATE: his «إي» for the download and for the install)

**Files:** none.

The `installer` artifact (`Sahar-Setup-0.32.1.exe` + `.sha256`) comes from Task 1's green `ui-test all` run on the branch: the same commit main gets by fast-forward, so no wait for main's run. It is kept 3 days: do this task within 3 days of that run, or dispatch `ui-test` again.

- [ ] **Step 1: Before** — `sahar_status`: note her version and the counts it reports (memories, diary entries, notes; if it reports none, read them from the memory and diary pages in settings). Expected: a version below 0.32.1.
- [ ] **Step 2: Ask him, then download** — «بنزّل ملف التثبيت (حوالي <size from `gh api .../artifacts`>) من فحوصات النسخة الرئيسية؟». On «إي»: `gh run download <run-id> -n installer -D <scratchpad>/installer-0.32.1`, then compare the file's SHA-256 to the `.sha256` beside it. Expected: equal.
- [ ] **Step 3: Ask him, then install** — «بثبّتها هلق؟ ذاكرتها وبياناتك بيضلّو». On «إي»: run the setup; he clicks through the installer himself if Windows asks.
- [ ] **Step 4: One full test, one report** (his rule: test everything in one go, no question per step) — `sahar_status` (version 0.32.1; every count ≥ Step 1), `sahar_chat` three turns (a greeting; «حطيلي مؤقت دقيقتين» then cancel it; a short question) with `sahar_chat_wait`, `sahar_tool_check`, `sahar_screenshot`, `sahar_expression` + `sahar_motion` once each, `sahar_windows`, `sahar_logs`. Read the logs against spec §1: no text, link, address, file name, path, key or his name. Then the by-hand check from 0f67f06: he opens a Chrome page and asks her about it. Expected: all work; one Arabic report listing anything that did not.

---

### Task 5: First measurement

**Files:**
- Create: `tools/perf/brain-slots.ps1`
- Create: `docs/perf/<date>-phase0-baseline.md`

**Interfaces:** Produces the baseline file. Later phases read its «رد سحر» number for the 20% rule (spec §13.3) and its brain numbers for the brain test.

My call (spec §13.3 names a frame counter inside the page): there is no HQ page in phase 0, and her character is drawn natively, whose lateness `perf.txt` already records (UI late max/p95). The in-page counter is built with the first page that has frames to count (the library bake-off and 3أ).

- [ ] **Step 1: Write the self-test first**

`tools/perf/brain-slots.ps1 -SelfTest` feeds two canned llama-server `/completion` replies (`{"timings":{"predicted_per_second":21.5,"predicted_n":128}}`) through `Format-Result` and throws unless: the output is exactly `slots=1 requests=1 tok_s=21.5` style lines; no line contains `\`, `/` or `.gguf`.

- [ ] **Step 2: Run it — fails** (`Format-Result` not defined).

- [ ] **Step 3: Implement** `brain-slots.ps1 -Server <llama-server.exe> -Model <gguf> [-Port 8655] [-Tokens 128]`:
  - Refuse with exit 2 and the line `another llama-server is running` if `Get-Process llama-server` finds one.
  - For slots in 1, 3: start the server with `--parallel <slots> -c <4096*slots> --port <Port>`, wait for `/health` ok, send `<slots>` requests at once (`Start-Job` or `Invoke-RestMethod` in runspaces) with one fixed Arabic prompt and `n_predict=<Tokens>`, stop the server.
  - Print, numbers only: `slots=<n> requests=<n> tok_s_each=<median> tok_s_total=<sum> ram_mb=<peak WorkingSet64 of the server>`.

- [ ] **Step 4: Self-test passes** — `powershell -File tools/perf/brain-slots.ps1 -SelfTest`. Expected: `self-test ok`.

- [ ] **Step 5: Measure** (Sahar quit, so her brain is not loaded):
  - Hardware: `Get-CimInstance Win32_Processor` (name, cores, threads), `Win32_ComputerSystem.TotalPhysicalMemory`, and `dxdiag /t <scratchpad>/dx.txt` → card name and «Dedicated Memory».
  - Slots: `brain-slots.ps1` with her installed runtime's `llama-server.exe` and her active model. Expected: two lines, no refusal.
  - Start Sahar. In-app benchmark «جرّبيني» on the active model (models page): tok/s and memory from the card and `mind.log` (`mind: bench N tok/s`).
  - Smoothness: `sahar_perf` after 5 minutes idle, then again after 5 minutes during which three chat turns ran. Record UI-late p95 and max for each.
  - Reply time: five fixed short prompts through `sahar_chat` + `sahar_chat_wait`, time from send to reply; record the median. This is «القياس الأول» for the 20% rule.

- [ ] **Step 6: Write `docs/perf/<date>-phase0-baseline.md`** — one table per block above, numbers and hardware names only, plus the model's catalog id (not its file name). Brain numbers are for her current model; Qwen4 is measured in the brain test after its download gets his «إي».

- [ ] **Step 7: Commit (GATE: his «إي», same ask style as Task 3)**

```
git add tools/perf/brain-slots.ps1 docs/perf/
git commit -m "perf: phase 0 baseline and the 1-vs-3 slot script"
git push origin main
```
