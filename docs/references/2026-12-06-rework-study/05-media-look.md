# Study 05: media and look (three.js, design, voice, video)

Date: 2026-12-06. Method: GitHub via `gh api` only (repo meta, `git/trees/HEAD?recursive=1`, raw `contents/`). voxavocals.com via `curl -s` (public pages: `/`, `/credits`, `/studio`, `/podcast`, `/book`). Hugging Face via `/api/models/<id>` and raw README/LICENSE. Nothing was cloned, downloaded or installed. Licenses were read from each LICENSE file. Idea numbers (#) refer to `docs/roadmap/2026-12-06-sahar-ideas-notebook.md`.

## 0. What the office mockup really is today

`docs/design/2026-12-05-control-center-mockup.html` is **not CSS-only. It already runs on three.js**:
- **Pinned release:** three r170, pulled at runtime from `unpkg.com` through an inline `<script type="importmap">` (line 10). OrbitControls and CSS2DRenderer come from `three/addons`.
- **Other online loads:** Google Fonts (Alexandria, IBM Plex Sans Arabic) and the Phosphor icon script, both from CDNs.
- **The office:** an orthographic camera with OrbitControls and CSS2D labels, plus hemisphere and directional light. Glass walls are transparent `MeshStandardMaterial` at opacity 0.1 with edge lines.
- **Characters:** fluffy staff drawn with **shell fur**. Each body is 7 stacked translucent spheres (N=6; the manager uses N=9). Eyes, cheeks, feet, a mouth and an accessory are separate meshes.
- **Second WebGL renderer:** bakes 17 portraits at N=14 to `toDataURL` once.
- **Third WebGL renderer:** draws the "brain" sphere (Points + LineSegments).
- **Failure handling:** if loading fails, a message appears: «المكتب التلاتي الأبعاد ما حمّل هون، بس كل اللوحات شغّالة».
- **Calm mode:** stops auto-rotate and shortens paths.

### Static count (my estimate from the `mk()` calls)
- Each character is about 22 meshes, so 17 staff come to about 375. The manager, the 3 helper bots and the 12 "packets" add about 90.
- The 6 rooms are about 50 meshes each: walls, edges, desks, a shelf of 7 boxes, plants and props. That is about 300 more.
- The meeting room and "my desk" add about 40.
- **Total: about 800 draw calls per frame.** No geometry is shared (every desk calls `new BoxGeometry`). There is no instancing, and many layers are transparent. The loop renders every frame, even when nothing moves.

### Two hard conflicts with Sahar's real pages
1. **Online loads.** The pages are served from the local virtual host with `script-src 'self'` and `connect-src 'self'/'none'` (`src/Sahar.Settings/web/index.html`, `surfaces/*.html`). The unpkg, Google Fonts and Phosphor loads would all be blocked.
2. **Inline scripts.** The inline `importmap` and the inline module script are also blocked by `script-src 'self'`.

So the question in #7 and #67 is not "three.js or not". The mockup is three.js already. The real question is how to vendor it legally and safely, and make it cheap enough for an integrated GPU.

One more fact: WebView2's GPU is not disabled in Sahar. `SettingsAppPolicy.BrowserArguments` only turns off network features and does not pass `--disable-gpu`, so WebGL2 is available wherever the driver allows it.

---

## 1. three.js (github.com/mrdoob/three.js)

**What it is:** the standard WebGL/WebGPU 3D library. 120k stars, latest release r187 (2026-10-30), default branch `dev`.

**License (verified, `LICENSE`):** MIT, "Copyright © 2010-2026 three.js authors". Sahar may vendor and modify it, including the `examples/jsm` addons (same repo, same license). The only obligation is to keep the notice: add it to Sahar's third-party notices.

**How it is built (files read):** `package.json@r187`, `build/` listing, `build/three.module.js`, `examples/jsm/capabilities/WebGL.js`, `src/renderers/WebGLRenderer.js`, `test/treeshake/index.js`, and the size-bot comment on a recent PR.

**Package layout:**
- `exports["."]` → `build/three.module.js`.
- **Since r171 the WebGL entry is split.** `three.module.js` (659 KB unminified) starts with `import {…} from './three.core.js'` (1.47 MB unminified). **Both files must be vendored together.**
- `three.webgpu.js` (1.35 MB) and `three.tsl.js` are a separate path, not needed.
- The repo's `build/` holds only unminified files. Minified files exist only in the npm package, which I did not download.

### Bundle size (from three.js's own size bot)

| Build | Minified | Gzipped |
|---|---|---|
| Full ESM, core + WebGL | **784 KB** | **196 KB** |
| Minimal tree-shaken WebGL (renderer + camera + empty scene) | **520 KB** | **125 KB** |
| Full WebGPU, for comparison | 1131 KB | 305 KB |

The minimal build is defined by `test/treeshake/index.js`. Addons used by the mockup, unminified: OrbitControls.js 41 KB, CSS2DRenderer.js 8 KB. Gzip does not matter for a local virtual host; parse size does.

**Vendoring under Sahar's CSP:**
- **Problem 1:** import maps must be inline, so `script-src 'self'` blocks them. A CSP hash would work but is brittle.
- **Problem 2:** the addons import the bare specifier `'three'`.
- **Option A (simplest robust path):** a build-time bundle (esbuild as a dev-only tool, never shipped) of `office.js` + three + the two addons into **one file** under `web/vendor/`, loaded by `<script type="module" src="office.bundle.js">`. Expect about **550–600 KB minified**: the 520 KB baseline plus the classes actually used. No runtime downloads, and the license header kept.
- **Option B (zero tooling):** copy `three.core.min.js` + `three.module.min.js` from the release tarball by hand. Rewrite the addons' `from 'three'` to `from './three.module.min.js'` with a one-line sed. Import by relative path. That is about 784 KB plus addons.
- Either way, the fonts and icons in the mockup must also be bundled: Alexandria and IBM Plex Sans Arabic are OFL, Phosphor is MIT.

### Integrated GPU in WebView2
- WebView2 renders WebGL through ANGLE on D3D11.
- **WebGL 1 is gone:** `WebGLRenderer.js` throws "WebGL 1 is not supported since r163", so WebGL2 is required. Any D3D11 iGPU from the last ~8 years has it.
- **The cost to watch is draw calls, not triangles.** About 800 draws with transparency sorting, every frame, is the mockup's real problem on an iGPU. It also competes with Sahar's own D2D/DComp character engine for the same GPU.
- **Budget I recommend (all achievable with stock three.js):**
  - **Merge static furniture** per room with `BufferGeometryUtils.mergeGeometries` (39 KB addon). That turns about 50 meshes per room into 2–4.
  - **Instance the characters.** Every body shell layer k becomes one `InstancedMesh` across all staff, with colour via `instanceColor`. Eyes, cheeks and feet get the same treatment. That turns about 375 character draws into about 20.
  - **Target under 150 draw calls.** Keep `setPixelRatio(min(dpr, 1.25))`, as the mockup already does. No shadows, no post-processing.
  - **Render on demand:** only while the camera moves or a character animates. Idle blink and breathe can run at 20–30 fps.
  - **Dispose the portrait renderer** after baking (`renderer.dispose()` + `forceContextLoss()`), so only one live context exists per page.
  - **Handle `webglcontextlost`.**
- **Measure before deciding.** Sahar has a `sahar_perf` tool: measure frame time on the owner's laptop with the merged and instanced scene.

### Many characters
- `InstancedMesh`: one geometry and material, N transforms and colours. This fits the fur shells exactly.
- `BatchedMesh`: different geometries in one draw, for the accessories.
- Both are in core (they appear in the `three.module.js` export list), so neither needs an addon.
- Per-character animation (bob, blink, walk paths) becomes a matrix update per instance, which is cheap.

### Fallback when WebGL is unavailable
- `examples/jsm/capabilities/WebGL.js` (2.5 KB) is just a `canvas.getContext('webgl2')` probe. The renderer throws "Error creating WebGL context" on failure.
- From my own knowledge (not verified in this study): recent Chromium no longer silently falls back to SwiftShader for WebGL. On a blocklisted driver there is no WebGL at all.
- **Recommended fallback ladder:**
  1. **Live three.js.**
  2. **Last good snapshot.** On every successful run, save `renderer.domElement.toDataURL()` to app data and show it with the DOM labels positioned from a stored layout.
  3. **CSS-only isometric card grid.** The mockup's panels already work without 3D.

**Fit for Sahar:** ideas #1–#5, #7, #67 (office), #24 and #62 (brain sphere, same library), and #8 (per-tool panel visuals). Effort: **vendoring S, scene optimisation M, fallback S.** Risks: GPU contention with the native engine (mitigated by render-on-demand), parse cost of about 0.6 MB per page open (load the office page lazily), and look approval still pending (§3 of the notebook).

**Avoid:** CDN loads, the WebGPU build (bigger, needs WebGPU), unbounded rAF loops, shadow maps, per-object geometry allocation, and more than one live WebGL context per page.

---

## 2. Canvix (github.com/mir-ashiq/canvix)

**What it is:** a self-hosted Canva alternative. 905 stars, pushed today, 845 files. Next.js 16 + React 19 + Konva 10 (`react-konva`) + Prisma/PostgreSQL + sharp.

**License (verified, `LICENSE`):** MIT, © 2026 Ashiq Hussain Mir. Sahar may copy code and the template data with attribution.
- **Trap:** its dependency `@imgly/background-removal` is **AGPL-3.0** (verified on `imgly/background-removal-js`). Do not take the background-removal path.

**How it works inside (files read):** `package.json`, `docs/ASSETS-AND-TEMPLATES.md`, `docs/AI-CAPABILITY-MATRIX.md`, `src/lib/templates/collection-v07.ts`, `src/lib/agent/tools.ts`, `packaging/windows/README.md`, plus the tree.
- **Templates are data, not images.** `TemplateDef` = `{slug, name, category, width, height, accent, pages:[{background:{type:'gradient'|'solid',…}, elements:[tx(), sh(), ln(), gr()…]}]}` across 17 files in `src/lib/templates/`.
  - Elements are text, shape, line and graphic, with exact pixel boxes, `fontFamily`, `fill` and `align`.
  - "Smart templates" have named fields filled via `POST /api/templates/[slug]/fill`, from CSV or REST.
- **A design agent with ~40 validated tools** (`src/lib/agent/tools.ts`): `get_page_state`, `plan_layout`, `add_text`, `add_shape`, `set_background`, `recolor`, `fix_overlaps`, `balance_layout`, `translate_texts`, `add_chart`, `add_qr`, `set_brand_kit` and more.
  - Each maps to a `DesignAction` that is **undoable**, and destructive ones need confirmation (`AI-CAPABILITY-MATRIX.md`).
  - This is exactly the "code fixes the road, the mind thinks inside it" pattern from #37.
- **Export:** `pdf-export.ts`, `pptx-export.ts`, `gif-export.ts`, `svg-export.ts`.
- **Fonts:** 369 Google families loaded at runtime (online). The offline icon pack is 562 Lucide icons (ISC).
- **Windows build:** a C# launcher that starts a bundled Node 22 + **PostgreSQL 17** on localhost and the Next server on :3000. That is far too heavy to embed in Sahar.

**Fit for Sahar (design department, #20, #34, #54):**
- **Adopt the format, not the app.** Port `TemplateDef` to a small JSON schema. Render it as **SVG inside a WebView2 page** (no library), then export:
  - **PNG** via canvas `drawImage` of the SVG;
  - **PDF** via WebView2's own `CoreWebView2.PrintToPdfAsync` (native, no JS library).
- **Adopt the agent-tool idea.** The "design" staff member edits a template through a fixed, validated, undoable action list, not free-form code.
- **Bundle Arabic OFL fonts** (Alexandria, IBM Plex Sans Arabic, Cairo) and test RTL. Canvix's font catalog has essentially no Arabic: one match for "arabic".
- **Optional later:** vendor Konva (MIT, ~150 KB min, my estimate) only if drag-and-drop editing becomes a requirement.

**Effort:** M for templates + render + export, L for a full editor. **Avoid:** running Canvix locally (Node + Postgres), `@imgly` (AGPL), online Iconify and Google-Fonts proxies, and its BYOK paid image APIs.

---

## 3. Square UI (github.com/zerostaticthemes/square-ui)

**What it is:** about 20 dashboard templates (employees, tasks, calendar, habit-tracker, files, projects-timeline, leads, payrolls, marketing…), each a separate Next.js 16 + React 19 + shadcn/Radix + Tailwind 4 + recharts + zustand app. There is also a `templates-baseui/` twin set.

**License (verified, `LICENSE.md`): "ln-dev UI License", proprietary.**
- **Allowed:** use and modify in unlimited end products.
- **Forbidden:**
  - "Redistribute… as standalone resources";
  - build a "UI kit, component library, template collection, or design system based on" them;
  - make them "available in any repository".
- Sahar is an end product, so using derived screens inside Sahar is allowed. But copying their files into Sahar's repo as a reusable component set, or into a design system doc, edges into the forbidden clauses, and the code is React that Sahar can't run anyway.

**How it works inside (read):** `templates/habit-tracker/components/habits/contribution-heatmap.tsx` and the `templates/employees/` layout. Note that `mock-data/` + `store/*-store.ts` (zustand) feed `stats-cards`, `hires-exits-chart`, `employees-table`.
- The heatmap is about 60 lines of logic: 365 days are bucketed into week columns with month label positions, and each cell is a coloured div with a tooltip. Any vanilla JS reimplementation is trivial.

**Fit (#57, plus #23 ops room, #17 routine calendar, #10 mood and energy):** **visual reference only.**
- Re-draw the layouts (KPI row → chart → table, kanban columns, week calendar, heatmap) in Sahar's own vanilla HTML/CSS with its own tokens. Effort S per page.
- **Avoid:** copying TSX or CSS files, or the `ln.png` branding. If an exact replica is ever wanted, ask the owner first because of the license.

---

## 4. Open-Generative-AI (github.com/Anil-matcha/Open-Generative-AI)

**What it is:** a Next.js + Electron studio front end. 38k stars. 14 "studios" (`packages/studio/src/components/*Studio.jsx`: Image, Video, Audio, Cinema, LipSync, Layers, Marketing, AiInfluencer…), with model catalogs per vendor (`klingModels.js`, `ltxModels.js`…).

**License (verified, `LICENSE`):** MIT, © 2026 Open Generative AI Contributors.

**How it works inside (files read):** `README.md`, `build/local-ai/README.md`, `electron/lib/modelCatalog.js`, `electron/lib/localInference.js`, `electron/lib/wan2gpLocal.js`, and the tree.
- **Cloud path:** all studios call **MuAPI**, a paid service. The README is largely a sales funnel, with "White Label… $49/mo", and advertises "Uncensored (Spicy)… Real Faces" and "No content filters".
- **Local path (desktop only):**
  1. **Bundled `stable-diffusion.cpp`** (verified MIT). `localInference.js` spawns it with `-m/--diffusion-model`, `-p`, `--steps`, `--cfg-scale`, `-H/-W`, `--sampling-method`. It probes `nvidia-smi` for GPU. sd.cpp itself supports CUDA, **Vulkan** and CPU.
     - Catalog: Z-Image Turbo/Base (2.5–3.5 GB + 2.7 GB aux: Qwen3-4B text encoder + FLUX VAE), Dreamshaper 8, Realistic Vision 5.1, Anything v5 (SD1.5, 2.1 GB each), and SDXL 6.9 GB.
  2. **Wan2GP**, user-installed Python + PyTorch, CUDA/ROCm only. Video. Not usable on the owner's laptop.

**Fit (#54 studios as small rooms, #20 "images coming soon"):**
- **Take the "studio per medium" information architecture** and the local-engine pattern: a native binary as a child process with a model catalog and an explicit download step.
- **sd.cpp with its Vulkan build is the one realistic free local image path on a non-NVIDIA laptop.** It fits Sahar's existing precedent (whisper.cpp bundled under `runtime\whisper` and run as a child process).
- **Start with an SD1.5-class illustration model** (about 2 GB, 512 px). Expect minutes per image on an iGPU; I have not benchmarked this. Every model download needs the owner's yes.
- **Effort:** M for the engine wrapper, plus the owner's download decision.

**Avoid:**
- MuAPI and all paid generation (rule "صور مولّدة مدفوعة ✖").
- The "uncensored / real faces" features and **photoreal face models** (Realistic Vision): they conflict with the no-real-face rule.
- Wan2GP (needs CUDA).
- Note that SD1.5 checkpoints carry CreativeML OpenRAIL-M use restrictions. Read each model card before offering it.

---

## 5. claude-video / "watch" (github.com/bradautomates/claude-video)

**What it is:** a Claude/Codex plugin skill (22.9k stars, 51 files) that lets an agent "watch" a video.

**License (verified):** MIT, © 2026 Bradley Bonanno.

**How it works inside (files read):** `skills/watch/scripts/watch.py`, `frames.py`, `download.py`, `transcribe.py`, `whisper.py`, `local_whisperx.py`.
1. **Fetch:** `yt-dlp` fetches **native captions first** (VTT, parsed and de-duplicated). It downloads media only when needed, into an isolated per-run folder, with optional cookies.
2. **Frames:** `ffmpeg` extracts frames on a **frame budget, not a fixed rate**:
   - `MAX_FPS = 2.0`;
   - `auto_fps()` targets about 12–100 frames by duration;
   - a scene-detection pass is kept when it finds enough distinct shots;
   - a frame-delta dedup uses downscaled thumbnails, colour-aware so flat slides aren't merged;
   - every frame keeps its timestamp, and the script refuses to mislabel.
3. **Transcript fallback chain:** native captions → Groq or OpenAI Whisper API → local WhisperX (CPU, int8, "Small needs at least 8 GB").
4. **Output:** frames + timestamped transcript go to the agent.
5. **Optional `--engine gemini`:** uploads the whole video to Google instead of steps 2–3.

**Fit (#68, "the staff member who watches"; video department):**
- Reimplement the pipeline in C# with **bundled ffmpeg** (an LGPL build) and **Sahar's existing whisper.cpp ear** (already Arabic, `-l ar`) instead of Groq or WhisperX.
- Frames go to whichever vision model Sahar's brain uses.
- Keep: caption-first, the frame budget, dedup, and timestamps.
- **Downloads are per-request with the owner's yes** (#68 already says so).
- **Effort:** M.

**Avoid:** the Gemini upload path by default (privacy), the cookies-from-browser option (credential exposure), and Python as a Sahar dependency.

---

## 6. rea-video (github.com/JuneYaooo/rea-video)

**What it is:** a video "teardown" toolkit and skill (16.6k stars, 947 files, 785 of them case artefacts under `docs/cases`). It splits a video shot by shot, classifies **how each shot was made**, and plans a remake.

**License (verified):** Apache-2.0. Sahar may take code with NOTICE and attribution.

**How it works inside (files read):** `pyproject.toml`, `rea_video/classify.py`, `rea_video/vlm.py`, `rea_video/speech.py`, `rea_video/capabilities/routing.yaml`, plus the module list (`shots`, `transitions`, `camera`, `grade`, `lighting`, `overlay`, `speakers`, `stems`, `remake`, `code_remake`…).
- **Classification = deterministic forensics + optional VLM, fused.**
  - Labels: `live_action`, `ai_video`, `avatar`, `cg_3d`, `code_render`, `screen_capture`, `still_motion` (Ken Burns), `static_hold`, `anim_2d`, `stop_motion`, `film_footage`, plus overlays.
  - Pixels decide **temporal** questions (is anything moving, is it a rigid zoom of one still). The VLM decides live-action vs AI vs 3D.
- **VLM:** Gemini, or **any OpenAI-compatible endpoint** (`REA_VLM_BASE_URL/MODEL`), so it can point at a local model.
- **Dependencies:** numpy, opencv-headless, Pillow, onnxruntime (UVR MDX-Net 67 MB + BandIt 149 MB stem separation, auto-downloaded), optional RapidOCR.
- **ASR:** sherpa-onnx **SenseVoice (zh/en/ja/ko/yue) only. No Arabic.**
- **Remake routing:** `routing.yaml` maps detected signals (`text_or_ui_dominant`, `talking_head_frontal`, `product_hero`…) to primitive chains and candidate generation models, filtered by license and region.

**Fit (#69 now, #8 and the design department later):**
- Keep it **on Claude's side** for #69 (analysing the reels the owner likes before designing the office). It is already installed there.
- For Sahar later, take two ideas:
  1. The **production-method taxonomy** as the vocabulary for a "how was this made?" answer;
  2. **Forensics first, model second.**
- **Swap the ASR to whisper.cpp for Arabic.**
- **Effort:** L to port, S to reuse as reference.

**Avoid:** shipping its Python, OpenCV and onnxruntime stack inside Sahar; its auto-downloads; and trusting its ASR on Arabic speech.

---

## 7. cinematic-skill (github.com/Moh4696/cinematic-skill)

**What it is:** a skill that builds short narrated documentary-style films entirely from code (1.5k stars, 50 files).

**License (verified):** MIT, © 2026 exploraX.

**How it works inside (files read):** `requirements.txt`, `scripts/engine.py` (header), `scripts/tts_say.py`, `scripts/build_narration.py`, `scripts/build_sfx.py`, `scripts/fetch_commons.py`, `references/voice.md`.
- **Engine:** **skia-python** film engine. One continuous camera over one world; items draw themselves at time t. Then a spotlight dim, a film finish (glow, grade, vignette, grain) and motion-blur sub-frames. Performance rules are baked in: tile instead of repeating shaders, bounds culling, cached vector art, photos capped at 2200 px.
- **The film is timed to the voice-over:**
  - `tts_say.py` makes a free scratch track (macOS `say` or espeak-ng, or `--cmd` for any CLI TTS such as Piper);
  - `build_narration.py` trims clips and solves one tempo change within 0.90–1.15×, loudness −16 LUFS;
  - the scene re-times itself when the final voice replaces the scratch.
- **Sound effects are synthesised with numpy** ("nothing to license").
- **Archival photos** come from Wikimedia Commons, with licences and auto-generated `credits.md`.
- **Captions** are burned with ffmpeg.

**Fit (#70, "Sahar makes a short film": weekly report, office intro; combines with #29–#33):**
- The architecture transfers well: **voice-first timing, numpy SFX, credits tracking.**
- The `--cmd` TTS hook means a local Arabic TTS (Supertonic, section 8) can be the narrator, with no ElevenLabs.
- **Implementation choices for Sahar:**
  - either run the skill on Claude's side (it is installed there);
  - or re-create a small renderer in the WebView: canvas + WebCodecs `VideoEncoder` → MP4 muxed with ffmpeg;
  - or render natively with Sahar's D2D engine plus ffmpeg.
- Sahar ships no Python of its own (Hermes runs as an external gateway), so do not adopt skia-python inside Sahar.
- **Effort:** M via WebView canvas + ffmpeg.

**Avoid:** Windows lacks `say` and espeak-ng by default. Do not make Commons fetching automatic: each download needs a yes.

---

## 8. Voxa (voxavocals.com) and the open TTS models it names

**What it is:** a closed-source TTS site. I read public pages only.
- **Features:**
  - "Make a podcast": two hosts, script format "Name: line", one MP3 **with chapter marks**.
  - "Make an audiobook": Voxa "finds the chapters and removes page headers, footers and page numbers", using pdf.js.
  - A "Studio" that is literally **Zyphra's Zonos Voice Studio** ("design a voice, direct a cast… **fix a word inside a recording**").
  - An MCP & API.
  - Paid Studio voices on their servers.
- **On-device voices run in the browser via onnxruntime-web:**
  - Supertonic 3, Hojo, tiny-voca, Kale, Phonon, SmollerTTS, Pocket TTS;
  - ZONOS3 Mini via **WebGPU** (desktop only);
  - Kokoro-82M (English).
- Its `/credits` page names each model with its license.

**Supertonic 3** (`Supertone/supertonic-3`; HF API + raw README + LICENSE read):
- **Languages:** 31, **`ar` included** in card metadata and in the C# helper's `Languages.Available`.
- **Size:** about **99M parameters**, 4 ONNX files (duration predictor, text encoder, vector estimator, vocoder) plus `unicode_indexer.json`. Voxa says "About 111 MB".
- **Runs on CPU:** "does not require a GPU". Fits the laptop.
- **Text input:** character-based (NFKD + `<ar>…</ar>` tags, no phonemizer). Arabic quality depends on undiacritised text. **I expect Modern Standard Arabic, not Syrian dialect. Must be listened to before any decision** (#33 already says this).
- **Voices:** the open weights ship **10 preset voices only** (F1–F5, M1–M5). Zero-shot custom voices are demo-only.
- **License:**
  - **Weights: OpenRAIL-M.** Attachment A use restrictions include (g) "impersonate… (e.g. deepfakes) others without their consent" and (l) medical advice. Sahar must pass these restrictions on, e.g. in its notices and terms.
  - **Sample code: MIT** (`supertone-inc/supertonic`, 13.8k stars). It includes a `csharp/` example on `Microsoft.ML.OnnxRuntime 1.20.1`, net9.0. Plugs straight into Sahar's C# core. Native-AOT compatibility of the ORT package still needs checking.
- **Effort:** S–M as an offline Arabic voice next to the current Groq Orpheus voice (`Sahar.Mind/Voice/VoiceHost.cs`).

**ZONOS3 Mini** (`Zyphra/ZONOS3-Mini`; HF API + README read):
- **License:** **Apache-2.0** weights. The Studio is MIT.
- **Languages:** 44, **Arabic included**.
- **Size:** about 800M total / **~100M active** parameters (MoE).
- **Controls:** emotion, pace (speaking-rate buckets), loudness. **Voice cloning** from a sample.
- **Runtimes:** CUDA, MLX, a **C++/ggml server and CLI for CPU or Vulkan**, and WebGPU. GGUF files are about 1 GB.
- **Fit:** #31 (expressiveness and speed knobs), #32 (fix one word), and two distinct podcast hosts for #29.
- **Risks:**
  - CPU speed on the laptop is unknown; Vulkan on the iGPU is the likely path.
  - **Cloning must be locked to voices the owner owns** (consent rule; same spirit as no real faces).
  - Dialect quality is unknown.
- **Effort:** M.

**Map to ideas:**

| # | Idea | Recipe |
|---|---|---|
| 29 | Podcast | script "Name: line" → two voices → one MP3 with chapter marks (ffmpeg metadata) |
| 30 | Audiobook | PDF text → chapter detection → strip headers, footers and page numbers → narrate |
| 31 | Expression and speed | Supertonic `speed`/`totalStep`; Zonos rate, emotion |
| 32 | Fix one word | Zonos Studio |
| 33 | Supertonic | test the Arabic first |

For #30, PDF text in .NET means a library (e.g. PdfPig, Apache-2.0, unverified here). That is a new dependency, so it needs the owner's yes.

**Avoid:** Voxa's servers and paid plan (nothing to take but ideas); any cloning of voices that aren't the owner's; and spending ElevenLabs credits without the owner's OK.

---

## 9. Closing recommendations

### (a) Office rendering tech

| Option | Library bytes | Draw and CPU cost | Look | Effort | Verdict |
|---|---|---|---|---|---|
| **three.js, vendored** (one esbuild bundle in `web/vendor/`, WebGL2) | **about 550–600 KB min** (520 KB tree-shaken baseline by three.js's own bot; 784 KB if both full ESM files are copied untouched) | **under 150 draws possible** with merged rooms + instanced fur shells. Today about 800 | Real lighting, occlusion, orbit camera, fur, glass. The mockup already looks like this | S to vendor, **M to optimise**, S fallback | **Recommended** |
| CSS-3D (`preserve-3d`, isometric divs, pre-baked character sprites) | 0 KB; about 17 portrait PNGs × ~30 KB (my estimate) | No draw calls. But many `backdrop-filter` glass layers are expensive on iGPU compositors. No depth sorting between characters and walls | Flat, card-like; fur only as images | M | **Use as the fallback**, not the primary |
| Native D3D/DComp in the C# engine | 0 web bytes | Best control, shares the GPU and frame clock with Sahar's character | Could match the desktop Sahar look exactly | **L (weeks)**: new 3D pipeline in AOT C#, plus hit-testing and labels against a WebView UI | Not now. Revisit only if WebGL proves too slow on the owner's laptop |

**Conditions for the recommendation:**
1. One WebGL context per page, render-on-demand, pixel ratio ≤ 1.25, no shadows.
2. **Measure the frame time with `sahar_perf` on the owner's laptop before committing.**
3. A three-step fallback: live 3D → last-good snapshot PNG → CSS card grid.
4. Fonts and icons bundled locally. No CDN anywhere. The CSP stays `script-src 'self'`.
5. Everything waits for the owner's approval of the look (#1, #2 are still 💡). The library choice is independent of the art direction, so it can be decided first.

### (b) Free, local pipeline per department

**Design (#20, #34, #54, #57):**
1. **Templates** as JSON in Canvix's `TemplateDef` shape (MIT, attribute). Render as SVG in WebView2 with bundled Arabic OFL fonts.
2. **Export:** PNG via canvas; **PDF via `CoreWebView2.PrintToPdfAsync`** (built in).
3. **The "designer" staff member** edits through a fixed, undoable action list (Canvix's agent-tool pattern). Confirmation for destructive actions.
4. **Images, later:** **stable-diffusion.cpp (MIT) Vulkan build** as a child process, like whisper.cpp today. One illustration-style SD1.5 model (about 2 GB, downloaded only on the owner's yes). No photoreal-face models, no MuAPI, no paid APIs.
5. **Background removal:** never `@imgly` (AGPL). If needed, an Apache- or MIT-licensed segmentation ONNX model on the same ONNX Runtime as the voice (verify the model license first).

**Voice (#29–#33):**
1. **Ear:** keep the bundled whisper.cpp small model (Arabic).
2. **Mouth, online:** current Groq Orpheus stays as is.
3. **Mouth, offline:** **Supertonic 3** via ONNX Runtime in C#, using the MIT sample. CPU, about 99M parameters, Arabic, 10 preset voices, OpenRAIL-M restrictions carried into the notices. **Listen test for Syrian dialect first.**
4. **Expressive and editing tier:** **ZONOS3 Mini** (Apache-2.0) via its C++/ggml CLI on CPU or Vulkan. For podcast hosts, emotion and speed, and fix-a-word. Cloning only of the owner's own voice.
5. **ElevenLabs:** only for a final premium render, and only after the owner's explicit OK per use.
6. **Podcast and audiobook assembly:** ffmpeg (chapters metadata, −16 LUFS like cinematic-skill).

**Video (#68–#70):**
1. **Watch (#68):** C# port of the claude-video pipeline. yt-dlp with a per-video yes → captions first → bundled ffmpeg frames (≤2 fps, budget 12–100, scene detection + dedup) → whisper.cpp Arabic → frames + transcript to the brain. No Gemini upload by default.
2. **Teardown (#69):** run rea-video on Claude's side now. Borrow its production-method taxonomy for Sahar later. Swap its ASR for whisper.cpp for Arabic.
3. **Make a film (#70):** cinematic-skill's method:
   - voice-over first (Supertonic or Zonos narrator);
   - code-drawn scenes (WebView canvas or the native engine);
   - numpy-style synthesised SFX;
   - burned captions;
   - ffmpeg mux;
   - credits file for any Commons image, each fetched only on a yes.
4. **No AI video generation:** Wan2GP needs CUDA, and the paid APIs are excluded.

**Shared runtime footprint:** ffmpeg (LGPL build), ONNX Runtime (MIT), sd.cpp (MIT, optional), the Zonos ggml CLI (optional). Every model download needs the owner's yes.
