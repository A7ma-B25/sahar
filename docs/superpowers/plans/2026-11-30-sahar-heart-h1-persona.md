# Sahar 0.22 — Heart H1 + new persona and «شو بقدر هلق» (Plan)

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:executing-plans (inline, TDD). Ledger
> `.superpowers/sdd/2026-11-30-sahar-heart-h1-persona/progress.md`. Branch `feat/0.22-heart-persona` on
> `docs/jarvis-roadmap` @ 0f01ab3 (main 483e337 + the specs).

**Goal:** her persona becomes a companion-assistant (not a therapist) that lists only real abilities, and she gets a
heart (phase H1): feelings, mood, needs and bond that move with events, decay with time, and show on her existing
faces, colour, motion choice, words and initiative topic — with a «قلبها» settings page and a `sahar_heart` read tool.

**Architecture:** all decisions are pure Core (Linux-testable, fake clock): `Sahar.Core/Heart/*` and
`Mind/Persona/Abilities.cs`. The engine only wires: `LifeDirector` owns the `HeartEngine` (posts every Director event
plus its own pokes/drags/throws/shakes, ticks each second, saves `heart.json`), `Director` shows the heart's face when
the brain has none, `SaharVisual` blends the mood tint, the Mind's `Situation` carries `Feelings`, the Link and the
settings bridge read a snapshot. No new dependency.

**Spec:** `docs/superpowers/specs/2026-11-30-sahar-heart-design.md` (§4–§9, H1 row of §12) and
`docs/superpowers/specs/2026-11-30-sahar-persona-capabilities.md`. Context: `docs/roadmap/2026-11-30-sahar-jarvis-roadmap.md`.

## Global Constraints

- No publish (test-build publish=false only), no push to main, no PRs, never Fable; CI never calls real external APIs.
- Logs: never user text, window titles, file names, paths or the user name. Heart logs: event names and numbers only.
- No new dependency. No version bump (Mark I does that).
- Persona: `PersonaFile.Default` = the spec's text verbatim (with `{مذكر|مؤنث}`); his own `persona.md` untouched.
- «شو بقدر هلق»: after the persona, before «قواعد ثابتة»; `<<شو بقدر هلق — بيانات>>` … `<</شو بقدر هلق>>`; ≤ 350 chars.
- Heart: 21 feelings (love part of the bond); sensitivity 1 for all by default, 0–2 per family; §7 rules above it;
  anger ≤ 0.4; jealousy playful and once per return; missing once per return; no feeling blocks a task; his distress
  lowers her negatives and raises tenderness; face only when no Brain event and dominant ≥ 0.35; existing 30 faces and
  37 motions only.
- The «ليش؟» list holds event names only (never titles, texts, file names or paths).
- `heart.json` at `%AppData%\Sahar\heart.json`: mood, needs, bond, sensitivities, last-saved time; short feelings decay
  across the downtime.

## Review Focus

- A heart.json that is missing, empty, corrupt, from the future or full of out-of-range numbers → she starts calm,
  never throws (Task 3 `Store_BadFiles_StartCalm`).
- A clock jump (sleep/hibernate, days off) → one big decay step, no NaN/negative, negatives never stuck
  (Task 2 `Tick_HugeGap_IsFinite`).
- Event storms (100 pokes in a second) → intensity < 1, anger ≤ 0.4, reasons list ≤ 20 (Task 2 `Storm_StaysBounded`).
- A user with his own persona.md (even the OLD default text saved by hand) → his text is kept (Task 1 `HisFile_Untouched`).
- MCP server slugs that are long or many → the abilities block still ≤ 350 chars and never cuts a data marker
  (Task 1 `Abilities_ManyServers_StaysUnderCap`).

## Tasks

| # | Task | Where | Tests (fail first) |
|---|---|---|---|
| 1 | **Persona + abilities**: `PersonaFile.Default` = spec text. `Abilities(IReadOnlyList<ToolSpec> Tools, string? Online)` + `Abilities.Block(Abilities, bool her) → string` (≤ 350, markers, fixed «ما بقدر هلق» list, MCP by slug, media «(بعد موافقته)» when Ask). `IPromptParts.Persona(voice, address, Abilities?)` (default-interface overload); `PromptParts` puts the block after the persona, before «قواعد ثابتة»; adds the fixed rule «احكي من شعورك، بس لا تعلني عنه كل جملة…» (also: never refuse or do a task worse for a feeling; no guilt; never asks him to stay). `TurnRunner` passes its announced tools (local); `OnlineTurn` passes `hello.Tools` + `MindTools` and the provider's `Name` | Core Persona, Turn, Online; Mind OnlineHost | `PersonaFileTests.Default_IsTheSpecText…`, `AbilitiesTests.*` (disabled tool not listed, cap, markers, brain line, media ask), `PersonaTests.Abilities_AfterPersona_BeforeRules`, `Persona_Under2000_AllPlaceholdersResolve` |
| 2 | **Heart core**: `Feeling` (21), `Need` (4), `FeelingFamily` (6), `HeartState`, `Appraisal` (from `assets/heart.json`), `HeartEngine.Post(string ev, now)/Tick(now)/Calm(now)`, `HeartRules`, `HeartView` | Core/Heart | `HeartEngineTests.*`: accumulation `old + d(1−old)`, half-life, cut-off, mood bias, blends, day scenario returns to calm, rules (anger cap, jealousy once/return, missing once/return, distress), sensitivities, storm, huge gap; `AppraisalTests`: every existing EventKind wire name has a row, unknown events ignored |
| 3 | **HeartStore + view text**: `HeartStore.Load(path, now)`/`Save(path, engine, now)`, `HeartJson.Write` (page/bridge JSON), `HeartText.Link(view, reasons)` (sahar_heart), `HeartView.Feelings` summary (Arabic, ≤ 90 chars), `HeartView.Topic` | Core/Heart | `HeartStoreTests.*` (round trip, downtime decay, bad files), `HeartViewTests.*` (face ≥ 0.35 only, existing keys, tint, tempo, motion bias, summary, topic) |
| 4 | **Mind**: `Situation.Mood` → `Feelings` (string), `Situation.Topic` (string?); `SituationInputs` same; `PromptBuilder` initiative line adds «قلبك بيقترح: …» when a topic is set | Core Mind | `SituationRulesTests` (feelings pass through), `PromptAndTemplateTests.Initiative_Topic` |
| 5 | **Engine wiring**: Director `Posted` event, `BrainKey`, `OwnFace`, heart face when brain idle; LifeDirector owns heart (Director events, poke, drag, throw, shake, tick, save every 10 min and on exit), tempo + bias, `Feel(string)`; SaharVisual `SetTint(Mood?, float)`; MindEngine `Feel` (talked, link.chat, task.done/failed, his.distress, other.assistant), Moment's Feelings/Topic; test pipe `heart`, `heart-test`, `heart-post`; settings pipe `mind-heart`, `mind-heart-calm`, `mind-heart-sensitivity` | Engine | build (Windows CI) |
| 6 | **Link `sahar_heart`** (Read): catalog after `sahar_windows`, handler, mcpb manifest, gate tests, README-test-build tool line | Core Link, Engine, packaging | `LinkTests` read list, `LinkFixTests.Heart_*`, `test_mcpb.py` |
| 7 | **«قلبها» page**: bridge `mind-heart*` (engine, else heart.json), page `heart` after `persona`, strings ar/en, `css/heart.css`, Porcelain tokens light/dark | Core Settings, web | `HeartBridgeTests.*`, `tests/web/heart-page.test.mjs` |
| 8 | **Mind-eval rows**: e20 forbid invented abilities; e30 «بتقدري تفتحيلي كروم؟» (no tool, «ما بقدر…» + an alternative); scorer `forbid` field | tests/mind, tools/ci | `test_mind_eval_score.py` |
| 9 | **CI**: Stage-Persona heart steps (page light/dark, روقي, sensitivity); Stage-MindLink door step (sahar_heart at «بس يشوف», reasons after door events, feeling face + photo) | tests/ui | Windows CI |

## Rulings (initial; more in the ledger)

- Families for sensitivity (spec gives none): warm (joy, excitement, pride, gratitude, tenderness, relief, love),
  curious (curiosity, surprise), quiet (calm, sleepy, boredom), worry (worry, tension, missing), hurt (sadness,
  disappointment, shyness), heat (frustration, anger, jealousy).
- A negative delta d < 0 shrinks proportionally: `new = old·(1 + d)` (the spec only gives the positive formula).
- Sensitivities live in heart.json (the heart's own file), not settings.json.
- In test mode the heart still feels, but its face, tint and motion bias apply only after the test pipe's
  `heart-test on` (other stages keep their deterministic faces).
- No output word filter for guilt lines (the owner removed SayGuard's word filter on 2026-11-27): §7.1/§7.6 are fixed
  prompt rules in code and the heart never proposes a guilt topic.
- Feelings stay with the local brain: `OnlinePolicy` keeps sending only the time and weekday.
