# 02 — Sahar code map (branch `feat/0.32.1-open`, HEAD 90618ed)

Read-only study via `git show`/`git grep` on `feat/0.32.1-open`. All paths below are on that branch. Line counts are
`git grep -c ''` (physical lines, comments included — this codebase is ~40% doc comments).

---

## 1. Process / module map

| Project | Kind | Files / lines | Responsibility |
|---|---|---|---|
| `src/Sahar.Core` | net10 library, OS-neutral, **all testable logic** | 364 / ~37k (of which `Mind/` 141 files ~14.4k, `Jobs/` 33 ~4k, `Settings/` 22 ~3k) | Contracts, pure rules, stores, protocol records, prompts, routing, job loop, heart, art geometry |
| `src/Sahar.Engine` | WinExe, **Native AOT** (`Sahar.Engine.csproj`: `PublishAot`, `InvariantGlobalization`) | 143 / ~28k (11k are assets) | The always-on process: DirectComposition + Direct2D character, tray, senses, hands, activities, the authority that validates/decides/runs every tool call; spawns Mind and the surface host; owns the `sahar` pipe |
| `src/Sahar.Mind` | Exe (child of engine) | 27 / ~6k | LLM runtime host (llama-server child), online brain, Hermes/research, MCP client, voice (whisper, Groq), eyes, study/embeddings, find |
| `src/Sahar.Settings` | WinExe, the **only WebView2 process** | 22 .cs ~3k + `web/` 81 files ~8k | Two modes: settings window (`WebHost.cs`) and `--surfaces` host for the chat window + panel/pickers (`Surfaces/SurfaceHost.cs`); also a sandboxed browser window (`Browser/`) |
| `src/Sahar.Link` | Exe, MCP stdio server | 2 / 270 | «باب Claude»: exposes a closed allow-list of tools to Claude Desktop/Code over MCP, forwards to the engine's link pipe (`Sahar.Link/Program.cs`) |
| `tests/Sahar.Core.Tests` | xUnit | 264 files ~37k, **2,795 test methods** (handoff reports ~4,000 cases incl. theories) | Core only |
| `tests/web` | node:test | 33 files, 206 tests | settings/surface JS |
| `tests/ui` | PowerShell + Python fakes | 25 files ~13.7k | Windows CI stages (fake Hermes, LLM, GitHub, MCP…) |
| `tests/mind/golden`, `tools/ci` | Python | eval scorer, stage selection, log-privacy, digits, installer | |

**IPC (all named pipes, JSON lines, `PipeOptions.CurrentUserOnly`):**
- `sahar` — engine server (`src/Sahar.Engine/Pipe/PipeServer.cs:15`). Clients: settings app (`src/Sahar.Settings/EngineLink.cs:107`), hook mode / quit-running / engine tools. Records `PipeRequest{Type,Name,Args}` → `PipeReply{Ok,Error,State}` (`src/Sahar.Core/Protocol/Messages.cs`). ~174 `pipe.Register("…")` commands (106 in `App.cs` alone, rest in `MindEngine.*.cs`, `ActivityPipe.cs`, `SurfaceTests.cs`); replies are `key=value` text.
- `sahar-mind-<random hex>` — engine is server, Mind connects (`src/Sahar.Engine/Mind/MindEngine.Runtime.cs:153`, `src/Sahar.Mind/Program.cs:43`). One flat envelope `MindMsg {v,t,id,…}` with ~68 `t` types (`src/Sahar.Core/Mind/Protocol/MindMsg.cs`); dispatch switch in `src/Sahar.Mind/MindHost.cs:152-202` (hello, turn, tool-result, answer, cancel, download, ear, speak, eyes, life, job-op, learn, reach, watch, model…). 256 KB line cap (`McpCatalog.Fit`).
- `sahar-surfaces-<session>` — settings `--surfaces` host is server (`src/Sahar.Settings/Surfaces/SurfacePipe.cs`), engine client (`src/Sahar.Engine/Surfaces/SurfaceClient.cs`); `SurfaceMsg` show/update/hide/event (`src/Sahar.Core/Surfaces/SurfaceMsg.cs`).
- `sahar-link-<SID>` — engine server, only while the door is open (`src/Sahar.Engine/Link/LinkServer.cs`, `src/Sahar.Core/Link/LinkContract.cs:192`).
- Browser pipe — settings browser host ↔ engine (`src/Sahar.Settings/Browser/BrowserHost.cs:128`, `src/Sahar.Engine/Browser/BrowserClient.cs`).
- Page ↔ host: `chrome.webview.postMessage` JSON `{id,type,…}` with 10 s timeout (`src/Sahar.Settings/web/js/bridge.js`) → `SettingsBridge.HandleAsync` (`src/Sahar.Core/Settings/SettingsBridge.cs`) + `MindBridges.*` table (`src/Sahar.Core/Settings/MindBridges.cs`). **No live push** except `focus`: pages poll every 1.5 s (`web/js/poll.js`).
- Loopback HTTP: llama-server (random port+key, `src/Sahar.Mind/RuntimeHost.cs`), embedding server (`Core/Mind/Learn/Embedder.cs`), `LocalRelay` on `127.0.0.1:8650` for Hermes→her big model (`Core/Jobs/LocalRelay.cs`), Hermes gateway `127.0.0.1:8642`.
- Shared state on disk: `SecretBox` files under `%AppData%\Sahar\{mind,jobs,learn,life,voice}` guarded by **one** global mutex `Local\Sahar.Mind.Store` (`Core/Mind/Memory/SecretBox.cs:129`); the settings app opens these boxes directly (`MindBridges.*`, `SettingsBridge.HermesSetUp`).

**Authority model** (important for any redesign): the Mind only *proposes* (`MindMsg call`); the engine re-validates (`ToolRegistry.Validate`), decides (`AutonomyPolicy.Decide`), asks him if needed (`AskDrill.cs`), runs builtin tools on the UI thread (`ITool.Run`), and only then lets the Mind run Mind-side tools (`ToolSpec.MindSide`, `ToolContracts.cs`). See `Core/Mind/Turn/TurnContracts.cs`, `Engine/Mind/MindEngine.cs:17-24`.

---

## 2. Subsystems inventory

Tests = `[Fact]/[Theory]` methods in `tests/Sahar.Core.Tests/<area>`. Engine/Mind/Settings/Link projects have **no unit tests**; they are covered only by `tests/ui/*.ps1` CI stages.

| Subsystem | Where | What | Solidity | Verdict |
|---|---|---|---|---|
| Engine / character rendering | `Engine/Render/*` (13 files, 2.6k: `SaharVisual`, `PartRenderer`, `OrbRenderer`, `SoulLayer`, `SwapSurface`), `Engine/Host/CompositionHost.cs`, `Engine/Interop/{D2D,Com}.cs`, `Engine/Motion/*`, `Core/Art`, `Core/Motion`, `Core/assets/art/sahar-rig.json`, `tools/art/design.py` | DComp visual tree + D2D parts from a JSON rig matching the Python design generator; device-lost recovery; waitable-timer ticker that sleeps when idle | Art 27, Motion 70, Geometry 15 tests; AOT; mature | **KEEP** — the desktop presence is the product's soul and costs ~0 CPU idle; don't rebuild it in web/3D |
| Heart / emotions | `Core/Heart/*` (8 files, ~1k), `Core/assets/heart.json`, `Engine/Motion/MotionController.Heart.cs`, `Core/Brain/Brain.cs` (expression priority) | 21 feelings, mood (valence/energy), needs, bond; table-driven appraisal of fixed event names; `FaceHold` | 57 + Brain 35 tests; pure | **KEEP** — reusable as the manager's (or each staff face's) mood source |
| Memory | `Core/Mind/Memory/{MindStore,MemoryContracts,StyleSummary,MusicLearner}.cs`, `Engine/Mind/MindEngine.Memory.cs`, `MindBridges.Memory.cs` | Profile items Proposed→Confirmed/Edited/Rejected (rejected kept as hash), confirmed memories, style samples; only confirmed shape prompts; consent per call | 34 tests | **KEEP** — the proposed→confirmed lifecycle is exactly what an "archive/memory" staff needs |
| Library / embeddings | `Core/Mind/Learn/{Embedder,VectorIndex,Library,LibrarySearch,Chunker,Readers/*}.cs`, `Mind/Learn/{EmbedHost,SourceReader}.cs` | Qwen3-Embedding 0.6B on a CPU llama-server, float16 flat scan index, readers for PDF (PdfPig)/DOCX/VTT/web/YouTube (yt-dlp) | Learn 158 tests (shared with skills) | **KEEP** — good "research/archive" backend; flat scan fine to ~10k chunks |
| Skills | `Core/Mind/Learn/{SkillStore,Skill,SkillMd,StudyRunner,Teach,StudyPrompt}.cs`, `MindBridges.Learn.cs`, `web/js/pages/skills.js` | SKILL.md per skill in encrypted box, stages Studying→Understood→Practiced with evidence (quiz ≥4/5), fail streak → needs help | (in Learn 158) | **KEEP-BUT-REFACTOR** — becomes the per-staff competence record; `StudyRunner` is a second background-job engine parallel to `JobRunner` |
| Secrets | `Core/Mind/Memory/SecretBox.cs` (388 lines) | AES-GCM files, 256-bit key wrapped with DPAPI (entropy `Sahar.Mind.v1`), crypto-shred, refuses writes rather than lose data | Memory tests | **KEEP** — but the single global mutex is a throughput risk once many staff write (see §6) |
| Tools | `Core/Mind/Tools/{ToolCatalog,ToolRegistry,ToolContracts,ToolSafety,McpCatalog,ToolsBox,ToolsLedger}.cs`, `Core/Mind/Hands/HandsCatalog.cs`, `Engine/Mind/Tools/EngineTools.cs`, `Engine/Tools/*` | Typed `ToolSpec` (class Read/A/B/C, grant, source Builtin/Mcp/Media/Hermes), grammar built from the same `ArgSpec`s that re-validate; no delete/send/pay tool by design | Mind/Tools 135, Hands 26 | **KEEP** — this is the "staff toolbelt" registry already |
| Jobs | `Core/Jobs/{JobRunner,JobLedger,JobBudget,JobContracts,BrainChooser,JobBoard,JobWire,JobWatch,Velocity,LoopBreaker,KillSwitch,QuoteCheck,PageFetcher,UrlGuard}.cs`, `Mind/Hermes/ResearchHost.cs`, `Engine/Mind/MindEngine.{Jobs,Work}.cs` | Encrypted ledger with legal state machine, resume after restart, 3 attempts, idempotency keys, kill switch 1 s tick, reserve/settle budget (12/job, 25/day default) | **Jobs 370 tests** (largest area) | **KEEP-BUT-REFACTOR** — the safety machinery is excellent; the types are research-only (see §3) |
| Hermes integration | `Core/Jobs/Hermes/{HermesClient,HermesEvents,HermesGateway,HermesProfiles,HermesCheck}.cs`, `Mind/Hermes/{GatewayProcess,HermesSend,ResearchHost}.cs`, `docs/hermes/*` | Runs API (health, capabilities, toolsets, runs, SSE events, stop, approval), profiles `sahar-research(-local)`, `ToolsetInvariant` (web only), gateway started hidden in the Mind's job object; Telegram outside door (`Core/Mind/Reach/OutsideDoor.cs`) | in Jobs tests + `tests/ui/jarvis.ps1`, `fake_hermes.py` | **KEEP** as one staff backend (research). Note `JobBrain.Inside` (her own loop) is **not wired**: `ResearchHost.cs:178` passes `InsideReady: false` |
| Local brain / LLM routing | `Core/Mind/Runtime/*`, `Core/Mind/Models/*` (tiers, HF resolver), `Core/Mind/Online/{BrainRouter,OnlineChain,OnlinePolicy,ProviderProfile}.cs`, `Mind/{RuntimeHost,OnlineHost}.cs`, `Core/Mind/Turn/TurnRunner.cs` | llama-server child (Vulkan/CPU pinned b12207), OpenAI-compatible client, provider chain with quotas; deterministic router (no LLM routing); TurnRunner ≤3 steps × ≤3 actions, 20 s budget | Runtime 49, Models 49, Online 128, Turn 84 | **KEEP-BUT-REFACTOR** — runtime/online clients keep; routing is word-list based (`Intents`, `ChatCommands`, `DirectCalls`) and must be replaced by the manager's planner |
| Voice | `Core/Mind/Voice/*` (WakeWord, EnergyVad, TalkOn…), `Mind/Voice/{EarHost,VoiceHost,Whisper,Audio}.cs`, `Engine/Mind/MindEngine.Voice.cs` | Local whisper.cpp for the wake word only, then Groq Whisper (his key) for STT; TTS = Groq Orpheus "temporary voice"; voice store encrypted | Voice 47 | **KEEP** (TTS is a placeholder; local Syrian voice still open per roadmap) |
| MCP client | `Mind/Tools/{McpHost,McpLink,McpProbe,JobProcess}.cs`, `Core/Mind/Tools/{McpCatalog,McpConfig,McpSchema}.cs` | Per-server Job Object sandbox (CreateProcessW, memory cap), rug-pull hash guard, ≤12 enabled tools, per-tool grants | in Tools 135, `tests/fakes/McpFake` | **KEEP** — natural plug-in surface for new staff |
| MCP server (door) | `Sahar.Link/Program.cs`, `Core/Link/*` (70 tests), `Engine/Link/*`, `packaging/mcpb/*` | Closed allow-list, levels off/see/try, own pipe per SID | Link 70 | **KEEP** |
| Settings UI (21 pages) | `web/js/pages/*.js` (21 + registry), `web/js/strings/*`, `web/css/*` (15 sheets), `SettingsBridge.Pages` (`SettingsBridge.cs:59`), `MindBridges.*.cs` (11 partials) | Vanilla ES modules, no framework, poll-based | 206 web tests + Settings 201 C# tests | **REPLACE (shell) / KEEP (bridges)** — the page set is what the control center supersedes; `SettingsBridge`/`MindBridges` handlers and `bridge.js` are reusable as the control center's backend API |
| Chat window | `web/surfaces/{chat.html,chat.js,chatviews.js,md.js}`, `Engine/Surfaces/ChatHub.cs`, `Core/Chat/*` (ChatStore encrypted, ChatCommands fast path), `Settings/Surfaces/*` (transparent DComp WebView2 windows) | Separate warm hidden WebView2 window, driven by the engine over `sahar-surfaces` | Chat 42, Surfaces 19 | **REPLACE (UI) / KEEP (ChatStore, ChatHub logic)** — fold into control center; keep the bubble/panel surfaces for quick asks near her body |
| Logging | `Engine/Diagnostics/{Log,Perf,StateReporter,DiagExport}.cs`, `Mind/MindLog.cs`, `Settings/SettingsLog.cs`, `Core/Diagnostics/{LogRules,DiagBundle,ErrorTally,PerfCounters}.cs`, `tools/ci/test_log_privacy.py` | Three separate text logs, 1 MB rotate-by-half, codes/counts only — never text, URL, path | Diagnostics 43 + privacy CI | **KEEP-BUT-REFACTOR** — privacy discipline is right; three ad-hoc loggers should become one structured event stream (the control center needs a task timeline) |
| Update / packaging | `Core/Update/*` (61 tests), `Engine/Tools/{Updater,UpdateTool}.cs`, `packaging/installer/{Sahar.iss,build.ps1,manifest.ps1}`, `.github/workflows/{build,test-build,ui-test,mind-eval}.yml` | Inno Setup per-user, ECDSA P-256 signed manifest, release-download URLs only, redirects checked per hop | strong | **KEEP** |
| Also present | `Core/Find` + `Mind/Find/FindHost.cs` (189 tests, Chrome/her browser "دوّري"), `Core/Mind/{Eyes,Initiative,Autonomy,Life,Log,Import,Safety,Drafts}`, `Core/{Activities,Prayer,Quran,Games,Senses,Life,Menu}` | Screen look (VLM projector), proactive gate, action log «شو عملت اليوم», diary, distress replies, prayer/Quran, games | 40–190 tests each | KEEP (each becomes a department/face candidate: Find→research, Eyes→security/observer, Life/Journal→memory, ActionLog→audit) |

---

## 3. Where a "manager that plans and dispatches to staff" plugs in

**What already resembles planning/dispatch (layered, but scattered across 3 processes):**
1. Engine fast path — `Core/Chat/ChatCommands.cs` parses timers/open/find/stop before any brain (`MindEngine.cs:78-81`, called from `App.cs` chat row).
2. Mind certain-tool path — `Core/Mind/Turn/DirectCalls.cs` (research verbatim, time/prayer).
3. Brain routing — `Core/Mind/Online/BrainRouter.cs` `Decide(RouteInput)` + `Intents` word lists (local vs online, no LLM routing).
4. Planner-lite — `Core/Mind/Turn/TurnRunner.cs` (621 lines): grammar-constrained decision JSON, ≤3 steps × ≤3 actions, 20 s budget (`DecisionSchema` in `ToolRegistry.cs:127`).
5. Gate — `Core/Mind/Autonomy/AutonomyPolicy.cs` `Decide(spec, call, class, source, ctx)` + `AskDrill.cs` in the engine.
6. Long work — `JobRunner` (one job at a time, research only), `StudyRunner` (study queue), `FindHost` (dig slot), `LifeRunner` (diary): **four separate background runners**, each with its own loop and slot in `MindHost` (`_turn`, `_dig`, `_research`, `_study`).
7. Propose-then-commit — `JobProposal(Intent, Source, Touches, WorstCase, Rollback)` (`JobContracts.cs:15`) — the right shape for a manager's plan card, but only one static instance exists (`JobProposal.Research`).
8. Staff roster seed — `ToolSpec.Source` (`Builtin|Mcp|Media|Hermes`) + `ActionClass` + `ToolGrant`; `MindParts.cs` is already a composition seam.
9. Audit — `Core/Mind/Log/ActionLog.cs` (30 days, undo tokens).

**What is missing:**
- A generic task model. `Job` (`JobContracts.cs:32-36`) hard-codes `ResearchReport? Report, VerifiedReport? Verified, string? Choice`; `JobRunner.Type = "research"`; `JobLedger.cs:35` always stamps `JobProposal.Research`.
- A planner that decomposes one request into sub-tasks across departments and survives longer than a 20 s turn.
- A dispatcher with per-department queues/concurrency (today: one turn + one dig + one job, serialized in `MindHost`).
- Per-department budgets: `JobBudget` is a single Hermes request counter in one box (`budget`), UTC day, reserve 12.
- A staff registry (id, face, tools allowed, brain allowed, budget, autonomy ceiling). `BrainChooser` picks a *brain*, not a *worker*.
- A push/event channel to the UI: settings polls every 1.5 s; `JobBoard` is an engine-side mirror refilled by a «list» op.
- `JobBrain.Inside` is declared and chosen by `BrainChooser` but never enabled (`Mind/Hermes/ResearchHost.cs:178`).

**Classes that would change:**
- Generalize: `Core/Jobs/JobContracts.cs` (Job → Task with typed payload/result + assignee), `JobLedger.cs` (legal moves per type), `JobWire.cs`/`JobBoard.cs` (UI view), `JobBudget.cs` (per staff/resource), `BrainChooser.cs` (→ staff/brain selection).
- Split: `JobRunner.cs` (1,022 lines) into a generic runner (ledger, resume, attempts, kill switch, budget settle) + `ResearchWorker` (Hermes runs, report parse, `QuoteCheck`). `StudyRunner`, `FindHost`, `LifeRunner` become workers under the same runner.
- Host: `Mind/Hermes/ResearchHost.cs` → generic staff host; `Mind/MindHost.cs` dispatch switch gets `task-*` ops; `MindMsg.cs` new fields (it is one flat envelope — easy to extend, but it is already ~60 fields).
- Entry: `Engine/Mind/MindEngine.Chat.cs` (1,042 lines) + `ChatCommands`/`DirectCalls`/`BrainRouter.Intents` — the manager replaces these as the single intake; keep `AutonomyPolicy` and `ToolRegistry.Validate` as the non-negotiable gate after it.
- Engine side: `MindEngine.Jobs.cs`, `MindEngine.Work.cs` (morning news), `McpHost.cs` (the `research` queue hook), `ToolCatalog`/`ResearchTool.cs` (research.start becomes "hand to manager").
- UI: `SettingsBridge.Pages`, `MindBridges.Jobs.cs`, `web/js/pages/{jobs,registry}.js`.

---

## 4. The name «سحر» hard-coded

- `git grep 'سحر|سَحَر|سحورة' -- src`: **132 lines** (80 outside comments). Top files: `Mind/Voice/EarHost.cs` (10), `web/js/strings/voice.js` (9), `web/js/i18n.js` (6), `Engine/Surfaces/TrayMenu.cs` (5), `Core/Mind/Voice/WakeWord.cs` (4), `Core/Link/LinkContract.cs` (4).
- English "Sahar" inside string literals: **211 lines** (pipe names, folders, mutex, DPAPI entropy, MCP server name, UA, AppId) — these are product identifiers and should **stay**.

What making the name configurable touches:
- Prompts: default persona `Core/Mind/Persona/PersonaFile.cs:33` (already user-editable via `%AppData%\Sahar\persona.md`), but the non-editable rule `Core/Mind/Persona/PromptParts.cs:51` («إنتِ سحر») and `Core/Find/FindPrompt.cs:23`.
- Wake word: `Core/Mind/Voice/WakeWord.cs:19` (hand-made spelling variants list), whisper prompt `Mind/Voice/EarHost.cs:269`, `VoiceLexicon.cs`, `TalkOn.cs`, `EarPhase.cs` — a new name needs generated variants and re-tuning; this is the hardest part.
- UI strings: `web/js/i18n.js:6-7,64,204` (brand, window title, about), `Settings/HostWindow.cs:13`, `Engine/Host/Tray.cs`, `Engine/Surfaces/TrayMenu.cs`, `Engine/App.cs:466` (greeting), `Core/Update/UpdateText.cs`, `Core/Link/LinkContract.cs:201-223`, `web/js/strings/{voice,link,persona}.js`, `registry.js` fallback «سحورة».
- Grammar/gender: everything assumes a female speaker («إنتِ», feminine verbs) and the CI eval gate fails on masculine forms (`tools/ci/mind_eval_score.py`, handoff §4). A configurable name that is not feminine also needs a gender switch — larger than the name itself.
- Recommendation: one `Identity {DisplayName, Gender, WakeVariants}` in `SaharSettings` read by PromptParts, WakeWord, i18n (inject at runtime), tray; keep all technical identifiers.

---

## 5. UI tech constraints and what three.js would need

Constraints today:
- CSP in `web/index.html:5`: `default-src 'self'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; font-src 'self'; script-src 'self'; connect-src 'self'`. Surfaces have their own pages under `web/surfaces/`.
- Virtual host `https://sahar.settings/` → `web\` with `DenyCors` (`Settings/WebHost.cs:9,67`); every other request 403 and counted, other navigation cancelled, new windows refused, host objects off. Surfaces add `https://sahar-pictures.example` (`SurfaceHost.cs:143-146`).
- WebView2 flags (`Core/Settings/SettingsAppPolicy.cs:15-30`) disable background networking etc.; **GPU is not disabled**, so WebGL works.
- No bundled JS libraries at all; `THIRD-PARTY.txt` lists only native runtimes (llama.cpp, whisper.cpp, PdfPig, models). Owner rule: official, version-pinned deps only.
- `tests/web/no-network.test.mjs` fails on any `https?://` in any web file other than `sahar.settings` / `sahar-pictures.example` / w3.org namespaces.
- `tests/Sahar.Core.Tests/Design/TokensCssTests.cs`: `web/css/tokens.css` must equal `Core/Design/Tokens.cs` for both themes and contain no other colour literals; `app.css` has no letter-spacing/min-size violations.
- `tests/web/pages-load.test.mjs` imports every `pages/*.js` in Node with a stub `document`.
- `tools/ci/test_digits.py` scans every `.js` under `src/` for Arabic-Indic digits; `tools/design/check_settings.sh` runs the impeccable detector over all of `web/` (0 findings required).
- `Sahar.Settings.csproj:30` copies `web\**` → a new file ships automatically (no installer manifest edit).

Adding three.js (local copy) requires:
1. Vendor a pinned build, e.g. `web/vendor/three/three.module.min.js` (+ addons used), imported as an ES module — fine under `script-src 'self'` (WebGL needs no `unsafe-eval`).
2. Add a `THIRD-PARTY.txt` entry (MIT, version, SHA-256) per the pinned-deps rule.
3. Exempt `web/vendor/` in `no-network.test.mjs` (three's license header contains `https://threejs.org/…`), in `check_settings.sh` (detector would scan a 600 KB minified file), and confirm `test_digits.py` passes on it.
4. CSP widening only if used: `.glb` with embedded textures → `img-src … blob:`; Draco/KTX2/meshopt decoders → `worker-src 'self' blob:` and `script-src 'wasm-unsafe-eval'`. Prefer uncompressed glTF + PNG to keep CSP unchanged.
5. Scene colours from CSS variables at runtime (`getComputedStyle`) so `TokensCssTests` stays the single source; a page that imports three at top level must not crash in `pages-load` (guard on `document.createElement('canvas').getContext`).
6. GPU/perf budget: the settings/control window is one WebView2; the chat/panel surfaces are transparent DComp windows — keep 3D out of them. Pause the render loop when hidden/minimised (`WebHost.Fit` already hides the controller when minimised).

---

## 6. Top technical debts / risks

1. **God files**: `Engine/App.cs` 1,663 lines with 106 pipe commands; `MindEngine.Chat.cs` 1,042; `JobRunner.cs` 1,022; `MindHost.cs` 728; `TurnRunner.cs` 621. Every new feature has been bolted on as another partial/`case`.
2. **Research-shaped job system**: `Job` carries research fields, one `JobProposal`, one budget, one job at a time; four parallel background runners instead of one.
3. **Untested Windows projects**: Engine (~28k lines), Mind, Settings, Link have zero unit tests; only slow Windows CI stages (`tests/ui/*.ps1`) cover them. The authority (tool decisions) lives in `MindEngine.Chat.cs`, i.e. in the untested layer.
4. **Word-list routing**: `BrainRouter.Intents`, `ChatCommands`, `DirectCalls`, `FindWords` decide local vs online and which tool runs; brittle in Syrian Arabic and a privacy boundary (a mis-route sends a line online).
5. **Single global mutex** `Local\Sahar.Mind.Store` for every SecretBox, and both settings app and Mind open the same boxes; read-modify-write of whole boxes per call (`ActionLog`, `MindStore`) — will contend once several staff write concurrently.
6. **Poll-based UI + key=value replies**: ~174 stringly-typed engine commands, 10 s request timeout, 1.5 s polling; no event stream for live task progress.
7. **Dead/partial paths**: `JobBrain.Inside` never enabled (`ResearchHost.cs:178`); hidden pages `sounds` (registry `available:false`); Groq Orpheus TTS labelled temporary.
8. **External dependency fragility**: Hermes must be installed and its gateway running (`GatewayProcess.cs`), profiles configured by hand (`docs/hermes/sahar-research-profiles.md`); Groq keys for STT/TTS.
9. **Protocol envelope bloat**: `MindMsg` is one flat record with ~60 optional fields for ~68 message types; adding staff will make it worse — consider typed sub-envelopes.
10. **Name/gender baked in** (§4), including the CI eval gate.
