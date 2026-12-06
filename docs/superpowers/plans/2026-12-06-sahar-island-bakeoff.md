# Sahar rework — Island bake-off: three.js vs Babylon, he picks one

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The same island is built in three.js and in Babylon, both are measured on Ahmed's laptop against §13.3, and he picks one library.

**Architecture:** The work lives in a sandbox folder outside the Sahar repo (`D:\dev\projects\sahar-bakeoff\`), so nothing enters Sahar (spec §13.2: «بمحل لحالو ما بيدخل بسحر أبداً»). One shared harness owns everything except the drawing: the page shell with Sahar's exact CSP, the island description (one data file both builds read), the frame counter, the network check and the results. Each library gets one file that turns the island description into a scene. A 20-line Node static server serves the folder on localhost; Edge opens it. Only the results doc and the choice come back into the Sahar repo.

**Tech Stack:** Node 24 (already installed, `http` module only, no npm packages besides the two libraries), Edge (Chromium, the same engine as Sahar's WebView2), three.js and `@babylonjs/core` as single ES-module files, PowerShell 5.1, `tools/perf/brain-slots.ps1` (to keep the brain busy).

**Spec:** `docs/superpowers/specs/2026-12-06-sahar-rework-design.md`: §13.1 (what the island holds), §13.2 (the bake-off and its limits), §13.3 (the numbers), §14 row «تجربة المكتبتين» (done when he picked one).

## Global Constraints

- Nothing is downloaded without his «إي» for that download, with name, source and size stated (spec §13.2: «وتنزيل المكتبتين بموافقتو»).
- The sandbox is never imported, copied or linked into the Sahar repo or her install. Only `docs/` files come back, on his «إي».
- The page runs under Sahar's own CSP, copied verbatim from `src/Sahar.Settings/web/index.html:5`: `default-src 'self'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; font-src 'self'; script-src 'self'; connect-src 'self'`. A library that needs more (blob, wasm, a CDN) is a finding, written in the results, not a CSP change.
- No inline import map and no inline script (`script-src 'self'`).
- Zero requests leave `localhost`. The harness counts them; any count above 0 fails the run.
- Under 150 draw calls per frame (spec §13.2).
- Scene colours come only from CSS variables, read with `getComputedStyle`. No colour literal in either library file.
- Targets from §13.3: at most 30 fps idle and 20 fps while the brain runs. 95% of frames under 33 ms. Zero frames drawn while the page is hidden.
- Same island in both: the same objects, counts, positions, colours, camera path and duration, all from one island file. A library file adds no object of its own.
- No procedural asset is fetched: geometry is built in code (boxes, cylinders, spheres, tori). No `.glb`, no textures, no fonts loaded by the scene.
- Logs and the results file carry no path, file name, link, address, key or his name (spec §1). Numbers and library names only.
- Quitting Sahar for the busy-brain run needs his «إي» at that step (his earlier permission was for phase 0's measurement).

## Review Focus

1. **A library reaches the network on its own** (Babylon's loaders and default environment can fetch from its CDN). Expected: the run fails with `external=1+` in the results, never a silent pass. Pinned by Task 2's network check and its test with a fake outside request.
2. **The two builds are not the same island** (one adds a light, a shadow, more segments), so the numbers are not comparable. Pinned by Task 2's `islandStats()` in the results line: object, triangle and light counts must match between the two runs; Task 5 compares them before he looks.
3. **The frame counter measures the wrong thing** (counting rAF calls while the library skips frames, or including the first-load hitch in p95). Pinned by Task 2's counter test: synthetic frame times in, known p95 out; the first 2 s are excluded.
4. **Hidden page still draws** (rAF stops when hidden, but a library timer or a render loop on `setInterval` does not). Pinned by Task 5 Step 3: `hiddenFrames` must be 0 for both.
5. **The fps cap is missing**, so a 144 Hz screen shows great fps and burns the GPU. Pinned by Task 2's cap test: at 30 fps cap, 60 simulated vsyncs give 30 drawn frames.

## الوقت وكيف منختصرو

التقدير بلا وقت انتظار جواب أحمد.

| المهمة | الوقت إذا كل شي مشي | إذا في تصليح |
|---|---|---|
| 1. دراسة «بابيلون» القصيرة | 30 لـ 45 دقيقة، بلا تنزيل: قراية الوثايق وأرقام الحجم والرخصة | — |
| 2. الأساس المشترك: الصفحة والعدّاد والجزيرة | ساعة لـ ساعة ونص: موظف ومراجع | 30 دقيقة لكل جولة تصليح |
| 3. تنزيل المكتبتين (بكلمتو) | 10 دقايق | — |
| 4. الجزيرة بـ«ثري جي إس» | ساعة ونص لـ ساعتين | 30 دقيقة لكل جولة |
| 5. الجزيرة بـ«بابيلون» | ساعة ونص لـ ساعتين | 30 دقيقة لكل جولة |
| 6. القياس على لابتوبك | حوالي ساعة: كل مكتبة 3 مرات × 3 حالات × دقيقة، مع التحضير | — |
| 7. بتشوفهن وبتختار | حوالي 20 دقيقة من وقتك | — |
| 8. حفظ النتيجة | 10 دقايق | — |
| **المجموع** | **حوالي 6 لـ 8 ساعات** | **بيزيد نص ساعة عن كل جولة تصليح** |

**كيف منختصر الوقت:**
1. الدراسة (1) والأساس (2) ما بيحتاجو تنزيل، فبيمشو وقت منستنى كلمتك عالتنزيل.
2. الجزيرتين (4 و5) بيمشو بنفس الوقت عند موظفين اتنين، لأنو كل وحدة بملف لحالها وما بيلمسو نفس الشي. هيك بيوفّر ساعة ونص تقريباً.
3. كل التجربة بتمشي جنب المرحلة 1، مش قبلها. ونفس فترة إطفاء سحر للقياس منستعملها لقياسات المرحلة 1 كمان، فبتسكّر مرة وحدة بس.
4. ما في رسم نهائي ولا موظفين ولا قوارب بكل تفاصيلها: جزيرة سحر وجزيرتين أقسام وقاربين بس. هاد بيكفي لنقارن، والشكل الأخير إلو بوابة لحالو قبل المرحلة 3.
5. القياس بيشتغل لحالو (سكربت بيفتح الصفحة وبيقرا النتيجة)، فما بتحتاج تقعد قدامو.

---

### Task 1: Babylon short study (no download)

**Files:**
- Create: `docs/references/2026-12-06-babylon-study.md` (in the Sahar repo, committed only on his «إي» together with the results in Task 8)

**Interfaces:**
- Produces: for Task 3, the exact npm package names and versions to ask him about, with sizes; for Task 5, the list of Babylon features that fetch from the network and how to switch each off.

- [ ] **Step 1: Read, do not download.** Sources: the npm registry metadata (`https://registry.npmjs.org/@babylonjs/core/latest` and `.../three/latest`: `dist.unpackedSize`, `license`, `version`), the Babylon docs pages on ES6 imports and on offline use, and `gh api repos/BabylonJS/Babylon.js/contents/...` for any file the docs point at. Never clone.
- [ ] **Step 2: Answer these, one short paragraph each, with the source next to each answer:**
  1. Licence of `@babylonjs/core` and of `three`.
  2. Size: the smallest single-file build of each that draws meshes with standard materials (the size a page loads, not the package).
  3. Can Babylon be one file under `script-src 'self'` with no import map? (Which bundle: `babylon.js` UMD global, or an ES build.)
  4. Every place Babylon loads something from the network by default (CDN base URL for loaders, Draco/KTX2 decoders, the default environment texture, the inspector, `Tools.ScriptBaseUrl`, shader includes) and the setting that turns each off.
  5. Does Babylon need `blob:`, `wasm`, workers or `eval` for what the island uses? (Same question for three.js, from §10 of the study.)
- [ ] **Step 3: Verdict line at the top:** `Babylon fits Sahar's limits: yes | yes with <change> | no because <reason>`. A «no» stops the bake-off: tell him, and three.js wins by default only if he says so.

---

### Task 2: Shared harness (page, island, counter, network check, server)

**Files (all in `D:\dev\projects\sahar-bakeoff\`):**
- Create: `serve.mjs`: static server on `127.0.0.1:8765`, folder root only, refuses `..`, serves `.html .js .mjs .json .css` with the right types and the CSP above as a response header too.
- Create: `index.html`: shell; CSP meta verbatim; a `<canvas>`; loads `harness.js` then the library file named in `?lib=three|babylon` via a `<script type="module" src>` chosen by `harness.js` (no inline script).
- Create: `tokens.css`: the colour variables the island uses, copied from Sahar's tokens (names kept, values copied once; the copy is noted in the results as a snapshot).
- Create: `island.json`: the one island description.
- Create: `harness.js`: frame loop, fps cap, counter, network check, hidden check, results.
- Create: `harness.test.mjs`: `node --test` for the pure parts.

**Interfaces:**
- Produces, as globals on `window.bakeoff` (the library files use nothing else):
  - `island`: the parsed `island.json`.
  - `color(name: string): [r, g, b]` in 0..1, read from the CSS variable `--<name>`.
  - `start(draw: (dtMs: number) => {calls: number, triangles: number}, stats: {objects: number, triangles: number, lights: number}): void`: the harness owns the loop; the library never calls `requestAnimationFrame` itself.
- Produces, pure and exported for tests (`harness.js` is an ES module that also sets `window.bakeoff`):
  - `p95(frameMs: number[]): number`
  - `capGate(capFps: number): (nowMs: number) => boolean`: true when a frame may be drawn.
  - `summary(run): string`: the one results line.
- The results line, printed to the page and to `console.log` with the prefix `bakeoff`:
  `lib=<three|babylon> mode=<idle|brain|hidden> fps=<n> p95_ms=<n> max_ms=<n> calls_max=<n> tris=<n> objects=<n> lights=<n> load_ms=<n> heap_mb=<n> external=<n> hidden_frames=<n>`

`island.json` holds (spec §13.1, reduced for the bake-off):
- Sahar's island: a floating rock (cylinder + cone), her tower (stacked cylinders), the meeting hall (box + dome), the approvals box (small box).
- Two department islands: the observatory (research: rock + dome + thin cylinder) and the books island (memory: rock + 12 thin boxes).
- Two flying boats moving on two closed paths between the islands.
- A star field: 800 points.
- Camera: one 60 s orbit path (positions at 0/15/30/45/60 s, linear between).
- Lights: one ambient + one directional. No shadows.
- Every object has a `color` field naming a CSS variable.

- [ ] **Step 1: Write the failing tests** in `harness.test.mjs`:
  - `p95` of 1..100 is 95; of `[10, 10, 10, 50]` is 50; the first 2 s of frames are dropped by the caller (`trimWarmup(frames, 2000)` → frames whose start ≥ 2000 ms).
  - `capGate(30)` fed 60 timestamps 16.67 ms apart lets 30 through (±1).
  - `summary` of a fixed run prints exactly the line format above, and contains no `/`, no `\` and no `http` (no path, no address).
  - Network check: `countExternal([{name: 'http://127.0.0.1:8765/a.js'}, {name: 'https://cdn.babylonjs.com/x.js'}], 'http://127.0.0.1:8765')` is 1.
- [ ] **Step 2: Run** `node --test harness.test.mjs` → FAIL (functions missing).
- [ ] **Step 3: Implement** `harness.js` and `serve.mjs`. The loop: `requestAnimationFrame` → `capGate` (30 idle, 20 when `?mode=brain`) → `draw(dt)` → record frame time (`performance.now()` around `draw` plus the gap to the previous drawn frame), and `calls` from the draw's return. Hidden: on `visibilitychange` to hidden, keep counting rAF callbacks that still fire as `hidden_frames` and draw nothing. External: `performance.getEntriesByType('resource')` at the end of the run, counted with `countExternal`. Load: from `performance.timeOrigin` to the first drawn frame. Heap: `performance.memory.usedJSHeapSize` (Chromium). A run lasts 60 s after a 2 s warm-up, then prints the line and sets `document.title = 'done'`.
- [ ] **Step 4: Run** `node --test harness.test.mjs` → PASS. Then `node serve.mjs` and open `http://127.0.0.1:8765/?lib=none` in Edge: a `lib=none` stub (draws nothing, returns `{calls: 0, triangles: 0}`) completes and prints a line with `external=0`.
- [ ] **Step 5:** `git init` in the sandbox (local only, never pushed) and commit: `bakeoff: shared harness`.

---

### Task 3: Download both libraries (GATE: his «إي»)

- [ ] **Step 1:** Ask him once, in Syrian Arabic, with the two exact packages and versions from Task 1, the source (npm registry), and the single-file size of each.
- [ ] **Step 2 (on his «إي» only):** `npm pack three@<v>` and `npm pack @babylonjs/core@<v>` into a new empty folder `D:\dev\projects\sahar-bakeoff\_downloads\`; extract with `tar` into the same folder; copy only the single build file each into `vendor/` (`vendor/three.module.min.js`, `vendor/babylon.js` or the ES build Task 1 chose). Write `vendor/SHA256.txt` with `Get-FileHash -Algorithm SHA256` of each file and the version. No `npm install`, no install scripts run.
- [ ] **Step 3:** Commit `bakeoff: vendor three <v>, babylon <v>`.

---

### Task 4: The island in three.js

**Files:** Create `lib-three.js` (sandbox). Nothing else changes.

**Interfaces:** Consumes `window.bakeoff.{island, color, start}` from Task 2 and `vendor/three.module.min.js` from Task 3. Produces nothing for other tasks.

- [ ] **Step 1:** Build every object in `island.json` with `three` primitives and `MeshStandardMaterial`; same-material static pieces of one island merged into one geometry (`BufferGeometryUtils.mergeGeometries` only if it is inside the single vendored file; otherwise merge by hand: concatenate position/normal/index arrays); the 12 books as one `InstancedMesh`; stars as one `Points`. Boats move along their path by `dt`. Camera follows the island's path.
- [ ] **Step 2:** `draw(dt)` renders once and returns `{calls: renderer.info.render.calls, triangles: renderer.info.render.triangles}`; `renderer.info.autoReset` stays true. `stats` counts objects from `island.json`, triangles from the built geometry, lights = 2.
- [ ] **Step 3:** Run `?lib=three&mode=idle` for one full minute. Expected: `calls_max` < 150, `external=0`, no console error. If `calls_max` ≥ 150, merge more; never drop an object.
- [ ] **Step 4:** Commit `bakeoff: island in three.js`.

---

### Task 5: The island in Babylon

**Files:** Create `lib-babylon.js` (sandbox). Nothing else changes.

**Interfaces:** Same as Task 4, with `vendor/` Babylon. Consumes Task 1's list of network features to switch off.

- [ ] **Step 1:** Same island, same rules as Task 4 Step 1, with Babylon's `MeshBuilder`, `PBRMaterial` or `StandardMaterial` (whichever matches three's look closest without an environment texture), `Mesh.MergeMeshes` for static pieces, thin instances for the books, a `PointsCloudSystem` or one points mesh for the stars. Switch off every network default from Task 1 before creating the engine. Use `engine.runRenderLoop` nowhere: the harness owns the loop and calls `scene.render()` from `draw`.
- [ ] **Step 2:** `draw(dt)` returns `{calls: engine._drawCalls.current ?? <the instrumentation counter Task 1 names>, triangles: <active indices / 3>}`. Use `SceneInstrumentation`/`EngineInstrumentation` if `_drawCalls` is not public in the chosen version.
- [ ] **Step 3:** Run `?lib=babylon&mode=idle` for one full minute. Expected as Task 4 Step 3, plus `objects`, `tris` and `lights` equal to three's line (within 5% on `tris`, since primitives tessellate differently; equalise segment counts until they are).
- [ ] **Step 4:** Commit `bakeoff: island in babylon`.

---

### Task 6: Measure on his laptop

**Files:** Create `measure.ps1` (sandbox): starts `serve.mjs`, opens Edge with `--new-window` on each URL, waits for `document.title == 'done'` through the remote-debugging port (`--remote-debugging-port=9333`, read with `Invoke-RestMethod http://127.0.0.1:9333/json`), collects the `bakeoff` console line, closes the window, and appends the line to `results.txt`. Prints only the result lines.

- [ ] **Step 1:** Idle: each library, 3 runs, `mode=idle`. Sahar may stay running; her brain must be idle.
- [ ] **Step 2 (GATE: ask him before quitting Sahar):** Brain busy: quit Sahar (`Sahar.Engine.exe --quit`), in a second window, loop `tools/perf/brain-slots.ps1 -Server <her llama-server> -Model <Gemma> -Tokens 2048` for the whole run, and run each library 3 times with `mode=brain`. Bring Sahar back after.
- [ ] **Step 3:** Hidden: each library once with `mode=hidden`: the script minimises the window 5 s in and restores it at 55 s. Expected `hidden_frames=0`.
- [ ] **Step 4:** Reply time while the island runs: with Sahar back and the three.js page open (`mode=idle`), send the same three fixed-route questions as phase 0's baseline and compare with its 262 ms local route. Repeat with Babylon. Spec: no more than 20% slower.

---

### Task 7: He looks and picks (GATE)

- [ ] **Step 1:** Open both islands side by side in Edge for him. Show one table: per library, the median of the 3 runs for fps, p95, max, calls, heap, load, reply-time change, `external`, `hidden_frames`, and whether each §13.3 target passed.
- [ ] **Step 2:** Ask once, plain words, three options: «ثري جي إس» / «بابيلون» / «بدي شوف شي تاني قبل ما اختار». If he picks a mix, propose a concrete one and ask him to confirm. Write his answer in notebook §3 in his words.

---

### Task 8: Save the result (GATE: his «إي» for the commit)

**Files (Sahar repo):**
- Create: `docs/perf/2026-12-06-island-bakeoff.md`: hardware line from phase 0, versions and SHA-256 of both files, the table from Task 7, every finding (CSP needs, network defaults switched off, anything that failed), his choice in his words.
- Modify: `docs/superpowers/specs/2026-12-06-sahar-rework-design.md` §13.2: one line with the chosen library and the date.
- Modify: `docs/roadmap/2026-12-06-sahar-ideas-notebook.md` §3: his words.
- Also commit: `docs/references/2026-12-06-babylon-study.md` from Task 1.

- [ ] **Step 1:** On his «إي»: commit `docs: island bake-off result` on `main`. Push only on its own «إي».
- [ ] **Step 2:** The sandbox stays where it is, uncommitted to Sahar, for phase 3's reference. Nothing from it is copied in.
