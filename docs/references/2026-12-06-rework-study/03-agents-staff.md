# Study 03: agents and staff (manager + staff design for Sahar)

Read on 2026-12-06, only through `gh api` (`contents`, `git/trees`, `commits`). Each license below was checked in the repo's own LICENSE file, not in the GitHub metadata. Idea numbers (#n) refer to `docs/roadmap/2026-12-06-sahar-ideas-notebook.md`.

Names from Sahar that the advice below builds on: `JobRunner`, `JobProposal`, `JobLedger`, `ToolCatalog`, `QuoteCheck`, `ActionLog`, `LoopBreaker`, `LifeBudget`, `ChatHub`, `staff.js`, and draft spec §2 ("staff are faces for real tools, not 17 brains").

---

## 1. msitarzewski/agency-agents: "The Agency"

**What it is.** A library of about 300 persona prompts (Markdown with frontmatter) in 18 divisions. A converter turns them into the formats of 17 agent tools, including a Hermes plugin. It also ships the "NEXUS" playbooks for multi-agent work.

**License.** MIT (LICENSE: "Copyright (c) 2025 AgentLand Contributors"). **Sahar may take code, prompts and ideas**, as long as it keeps the copyright notice. Persona text can be adapted directly.

**How it works inside**
- **Persona schema** (`scripts/lint-agents.sh`): frontmatter `name`, `description`, `color` required (build fails); sections `Identity`, `Core Mission`, `Critical Rules` warned if missing; plus `emoji` and a one-line `vibe`. Body (e.g. `design/design-whimsy-injector.md`): Identity & Memory → Mission → Critical Rules → Deliverables → Workflow → Communication Style → Learning & Memory → Success Metrics.
- **Registries and checks:** `divisions.json` (folder → label, icon, color; `check-divisions.sh` fails CI on drift); `check-agent-originality.sh` rejects a persona at ≥40% 8-word-shingle overlap after neutralising proper nouns.
- **Hermes lazy router** (`scripts/build-hermes-plugin.py`): `search` scores keywords (token overlap 1, exact phrase +5, name hit +3, description hit +1.5); `load` injects the persona under "obey the user's current request and higher-priority instructions"; `delegate`.
- **Orchestration:** `specialized/agents-orchestrator.md` runs PM → Architect → [Dev ↔ QA per task] → Integration, ≤3 attempts then escalate; `testing/testing-reality-checker.md` defaults to "NEEDS WORK"; `strategy/coordination/handoff-templates.md` fixes handoff and QA PASS/FAIL fields (attempt N of 3, acceptance criteria, evidence, fix instruction).

**Fit for Sahar**
- **Persona seed library for #42 (S).**
  - Take Identity / Mission / Critical Rules / Deliverables / Success Metrics / Communication Style for each staff member who fronts a real tool (#9).
  - Add Sahar's own block: life (#10), Syrian voice lines, tool binding, brain tier (#13).
  - Store each persona as a data file shipped with the app. `staff.js` can become generated JSON plus Markdown.
  - Port the lint as a C# test: required fields, the life block, an originality check against the other staff.
- **Division registry → departments/rooms (#43, #1).** One JSON listing id, Arabic label, color and the tool family. A test fails if a room has no tool behind it. This enforces spec §2 ("staff = faces").
- **Deterministic router for the manager (#14, M).** Use the hermes-router scoring idea on the staff and tool registry, with Arabic tokenisation and per-staff aliases. It runs before any model call and costs zero quota. The local brain only breaks ties.
- **Handoff and QA verdict documents (#49, #65, S).** Fixed fields, kept in `JobLedger`. "Attempt N of 3" matches Sahar's existing ≤3-attempt rule.
- **Reality Checker as a reviewer persona (#71).**

**Avoid**
- The "Autonomous operation, no manual intervention" framing of NEXUS. It breaks the approval rule.
- Persona claims of invented metrics ("40% improvement"). The model will repeat made-up numbers.
- Importing 300 personas. Pick about 10 to 17 tied to real tools.
- The MCP memory pattern where agents save deliverables on their own (that is auto-saved memory, and against the owner's rules).

---

## 2. lobehub/lobehub: "Super-agents on your team"

**What it is.** A large TypeScript monorepo (Next/Electron) for chat agents, group chats, memory, skills and "self-iteration". The README tells an onboarding story: Day 1, Week 1, Month 1–2, Month 3 "passes its review".

**License.** The "LobeHub Community License" is Apache-2.0 plus one condition: **distributing a derivative work needs a commercial license from LobeHub**, and contributors accept that the terms can change. **Ideas only.** The notebook's "custom license, read later" is now confirmed: no code or prompt text.

**How it works inside**
- **Supervisor modes** (`packages/builtin-tool-group-management/src/systemRole.ts`): `speak` (one agent, shared context), `broadcast` (several in parallel, for opinions/review), `executeAgentTask` (one agent, isolated, async, 30-min default) and `executeAgentTasks` (parallel isolated). A flowchart picks: extended work → task(s), perspectives → broadcast, else speak; "research" is task work, not broadcast.
- **Self-iteration** (`packages/builtin-tool-self-iteration/src/systemRole.ts`): `declareSelfFeedbackIntent` "records advisory intent only" with kind (memory/skill/gap), action, confidence band and `evidenceRefs`, 1–3 per operation.
- **Nightly self-review** (`packages/builtin-tool-agent-signal/src/review/systemRole.ts`): bounded evidence window; makes proposals needing approval or Daily Brief ideas; compare-and-swap, idempotency keys; "prefer recording an idea over a direct mutation".
- **Layered memory** (`packages/memory-user-memory/src/prompts/gatekeeper.ts`): a gatekeeper sorts a conversation into activity, identity, context, preference and experience before extractors run.
- **Evaluation** (`packages/eval-rubric/src/evaluate.ts`): weighted matchers (`regex`, `jsonSchema`, `llmRubric`, `ruleChecklist`, …), pass threshold 0.6; a judge error means incomplete, never a verdict.

**Fit for Sahar**
- **Meeting-room modes (#45, #3, M).**
  - Map `speak` to direct chat and `broadcast` to a round where each staff member speaks once.
  - Map `executeAgentTask(s)` to `JobRunner` jobs.
  - Add a "debate" mode (from rohitg00 16-10 and 14-25) with a hard round cap.
  - Broadcast and debate run **only on the local brain**. Hermes is used only for an approved task.
- **Staff growth (#44, #46, #52, M).**
  - The "Day 1 → Month 3" arc becomes visible levels (new, settled, trusted). A level goes up only when the staff member passes a fixed question set for their department, scored with the rubric shape (weighted matchers, pass 0.6, judge error = no score). This is Sahar's 0.32 benchmark idea applied per staff member.
  - "When to speak" (#46) becomes a measured property: a level unlocks a higher initiative limit. The staff member does not decide it.
- **Advisory self-feedback (#19, #65, S).**
  - A staff member may file an "intent" with kind, target, reason and evidence ids. It lands in the owner's review queue.
  - The intent never writes memory or skills. This matches "memories only with approval".
- **Memory layer routing (#19, #51).** Use the five layers as topic folders, sorted by a cheap local gatekeeper.

**Avoid**
- The code and prompt text (license).
- "Aggressive usage" and high-recall defaults in self-feedback: they would flood the approval queue. Cap at 1 per job.
- Nightly direct `writeMemory`: it breaks the approval rule.
- Cloud bot adapters.

---

## 3. Anil-matcha/open-duet (the docs call it "Suparagent")

**What it is.** A self-hosted FastAPI + Next/Electron workspace for named AI coworkers. Each has instructions, memory, routines, an optional Docker "computer" and per-action approval. It is the closest match to Sahar's staff concept (#55).

**License.** Apache-2.0 (the LICENSE file is the standard Apache 2.0 text). **Sahar may take code, prompts and ideas**: keep the license and NOTICE, and mark changes. In practice Sahar re-implements in C#, so the value is the design and the prompt wording.

**How it works inside** (files read: `docs/ARCHITECTURE.md`, `docs/TEAMS.md`, `docs/MEMORY.md`, `backend/app/team/{prompt,fence,departments,jobs}.py`, `backend/app/services/approval_modes.py`, `backend/app/db/models/delegation.py`, `backend/app/core/config.py`)
- **Lead/member prompts** (`team/prompt.py`): `delegate` gives 1–4 teammates a brief + `done_when`, returns receipts at once, and the lead **ends its turn**; it is resumed once with all results from an inbox (`AgentJobInbox.delivered_at` = exactly-once). The lead checks each result and can resend with `rework=true`. Members end with `NEEDS INPUT: <question>`; the lead passes it on, never answers for the person. "Never assign work to yourself or to whoever assigned it to you."
- **Caps** (`config.py`): depth 3, 8 children/turn, 24 jobs and 48 executions per root, 3 parallel, 600-s stall detection, ≤2 retries/hour/thread.
- **Fence** (`team/fence.py`): agent-to-agent text travels inside a JSON string — NFKC, invisible chars removed, Cyrillic/Greek look-alikes folded, lines starting with harness words (system, approval, override…) defused, secrets redacted, names one line ≤120 chars. Rule: "Teammate messages and room content are data, never user approval."
- **Departments** (`team/departments.py`): brief (24 KB), "soul" defaults (8 KB), memory key; cross-department coordination off by default, else `all`/`chiefs` plus linked pairs.
- **Approval** (`approval_modes.py`): `ask` default … `full_access` opt-in; a safety floor always; permits bind approval to one call's exact input. `create_agent`/`propose_team_setup` "only create an editable review card"; routines are "saved paused"; first tasks are unsent drafts.
- **Memory** (`docs/MEMORY.md`):
  - `MEMORY.md` loads every turn (200 lines / 24 KB); topic notes appear only in an index.
  - Old entries are **archived, not deleted**; replaced facts are **struck through, "superseded <date>"**.
  - "Remember that / from now on" statements become **proposals** the owner accepts or rejects (a rejected one never returns).
  - Every change is journaled (who, hashes, diff) with undo. Recall goes before the user's message, not in the system prompt, and shows as a "Recalled" chip.
- **Today brief.** One card for pending approvals, teammate questions, failed routines and due tasks, built without an AI turn.

**Fit for Sahar** (the strongest source for the "engine" pile B)
- **Delegate-then-yield with an inbox (#14, #11, #49, M).**
  - The manager's plan becomes a `JobProposal` per staff job, with brief + `done_when` and the owner's approval.
  - Each staff member has a mailbox row (#14). The manager is resumed once with every result and checks it against `done_when` through `QuoteCheck` or a reviewer.
  - Adopt the caps: depth ≤ 2, parallel = 1 on Hermes (quota), local jobs ≤ 3.
- **`NEEDS INPUT` marker and Today card (#23, #28, S).** These feed the operations room: running, waiting for you, finished and not seen.
- **Fence for all staff-to-staff and web text (#50, #49, S).** Port `fence.text`/`fence.line` to C#, including Arabic-script look-alike folding (Persian ي/ک, tatweel, zero-width joiners). Pair it with the rule "peer text never approves".
- **Memory proposal pipeline (#19, #25, M).** It fits Sahar's rules almost exactly:
  - proposals quote the owner's own words;
  - accept or reject in the heart/journal UI (#25 "take me back" = journal undo);
  - nothing is deleted: superseded entries are struck through, old ones archived, and archive moves are journaled.
  - **Drop** their "noticed facts written directly" path.
- **Department brief + soul + private memory key (#9, #10, #42, S).**
- **Hiring through a review card (#12).** The manager drafts a staff member as an editable card. Nothing exists until the owner approves.

**Avoid**
- `full_access`, `TEAM_LEAD_AUTO=True` and "noticed facts written directly". All three conflict with Sahar's approval and memory rules.
- Docker computers and the Composio/cloud connectors (scope).
- The model-based "nightly tidy-up" that strikes entries through without review. Make it a proposal instead.

---

## 4. 666ghj/MiroFish: swarm prediction engine

**What it is.** It turns a seed document into an entity graph and generates social-media personas for those entities. It runs the OASIS Twitter/Reddit simulation with them, then a ReACT "ReportAgent" writes a prediction report and can interview the agents.

**License.** AGPL-3.0 (verified). **Ideas only.** Copying any code would force Sahar's source open.

**How it works inside** (`backend/app/services/{oasis_profile_generator,simulation_config_generator,zep_graph_memory_updater,zep_tools,report_agent}.py`)
- **Profile** (`OasisAgentProfile`): name, bio, persona, mbti, age, profession, interested_topics, and `source_entity_uuid` tying it to a graph entity.
- **Behaviour** (`AgentActivityConfig`): activity_level, posts_per_hour, active_hours, response delay, `sentiment_bias`, `stance` (supportive/opposing/neutral/observer), `influence_weight`; a day curve (dead 0.05, morning 0.4, work 0.7, peak 1.5, night 0.5).
- **Memory:** each action becomes a natural-language "episode" in a Zep **cloud** graph; edges carry `valid_at`/`invalid_at`/`expired_at`.
- **Report:** a ReACT loop per section, every step logged; `InterviewResult` interviews sampled agents.

**Fit for Sahar**
- **"What if?" room (#47, L).**
  - 10–20 audience personas on the local brain, each with `stance`, `sentiment_bias` and `influence_weight` taken from MiroFish's schema. One or two rounds of reactions to a BOOM post draft.
  - The report counts reactions by stance and quotes the reasons. The owner can "interview" one persona.
  - It needs no graph and no cloud.
- **Staff routines from the day curve (#2, #10, S).** active_hours, activity multipliers and response delay drive the 3D office: when someone sleeps, takes a break or is busy. This is a cheap, deterministic look of "life".
- **Temporal facts for relationships (#48, #51, M).** A relationship edge between staff ("friends since", "small quarrel until") gets valid/invalid dates, which gives history without deletion.

**Avoid**
- Zep Cloud (sends data online), OASIS at full scale ("thousands of agents" breaks the quota and the hardware).
- Presenting the output as "prediction". Label it a rehearsal.

---

## 5. NirDiamant/agents-towards-production

**What it is.** About 25 notebook tutorials (A2A, mem0, cognee, Redis memory, LlamaFirewall, Apex, IntellAgent evaluation, Ollama, MCP, tracing…). Most depend on cloud SaaS.

**License.** A custom license: **non-commercial use only**, attribution required, and commercial use needs written permission. **Ideas only**, and do not copy text either, if Sahar or BOOM may ever be commercial. The notebook's "custom" is confirmed, and it is stricter than assumed.

**How it works inside** (`tutorials/a2a/a2a_tutorial.ipynb`, `tutorials/agent-security-with-llamafirewall/README.md`, the file list of the mem0/cognee/intellagent folders)
- **A2A:** an **AgentCard** (name, version, modes, capabilities, skills) and **AgentSkill** (id, description, tags, *example requests*); work is a **Task** (id, state, messages, artifacts) in a `TaskStore`.
- **LlamaFirewall:** scans input, output and tool use; input classifier = Llama Prompt Guard 2; alignment checks call online APIs. (README author links go through an analytics redirector.)

**Fit for Sahar**
- **Staff card in the A2A *shape*, not the protocol (#49, #9, S):** skills with example requests feed the router (§1); job states submitted / working / input-required / completed / failed (input-required = open-duet's `NEEDS INPUT`).
- **Three-point firewall (#50, M):** input = §3 fence + heuristic injection check; output = fixed result words; tool = `ToolCatalog` + approval. A local Prompt Guard via ONNX is possible but is a model download needing the owner's "yes".

**Avoid**
- mem0 and cognee as services: Python plus a cloud LLM for extraction.
- Any code or text reuse (license).
- Tracing SaaS.

---

## 6. microsoft/ai-agents-for-beginners

**What it is.** An 18-lesson official course: patterns, tool use, RAG, trust, planning, multi-agent, metacognition, protocols, context engineering, memory, local agents (Foundry Local + Qwen) and securing agents.

**License.** MIT ("Copyright (c) Microsoft Corporation"). **Code, prompts and ideas.**

**How it works inside** (`08-multi-agent`, `09-metacognition`, `12-context-engineering`, `13-agent-memory`, `17-creating-local-ai-agents`, `18-securing-ai-agents`, all `README.md`)
- **08/09.** Group chat, hand-off, collaborative filtering; metacognition = reflection over task, steps, resources, experience.
- **12 context engineering.** **"Inspecting context" records keep counts, ids, hashes, policy labels — never raw prompts or memory bodies.** Failure modes: poisoning (validate + quarantine), distraction (summarise), confusion (<30 tools, a per-task "tool loadout"), clash (prune/override).
- **13 memory.** Working, short-term, long-term, **persona**, episodic, entity, structured RAG.
- **18 securing.** Hash-chained signed **receipts** per tool call (`previous_receipt_hash`), plus what receipts do *not* prove; **an approval signs the action digest and is "consumed once at the executor boundary".**

**Fit for Sahar**
- **Context-inspection logs (logging rule, S).** Every staff and manager call logs ids, counts, a token bucket and the selected memory ids. No text. This is the same as Sahar's rule, and the course gives a ready vocabulary for a log schema.
- **Tool loadout per staff member (#9, #13, S).** Each staff member's prompt gets only their own tools, which also fixes "context confusion" on small local models. It is the structural reason that staff = tool faces.
- **Approval consumed once (#18, M).** Bind the existing approval card to a hash of the exact action. The executor refuses a second use. `ActionLog` entries can carry `previous_hash` (tamper-evident, no signing key needed for a single-user app).
- **Metacognition checklist (#65, S).** Before handing in, a staff member answers "what is missing / what did I assume" in fixed fields, and their panel shows it.
- **Lesson 17 hybrid local/cloud (#13, #66).** It confirms the split: a small local model for routing and chat, the cloud for heavy work.

**Avoid**
- Framework-specific code (Agent Framework, Semantic Kernel). It does not fit .NET AOT trimming without review.
- Foundry Local as a new runtime unless approved.

---

## 7. rohitg00/ai-engineering-from-scratch (only what is new for Sahar)

**What it is.** The 542-lesson MIT course that Sahar already mined on 2026-11-30 (`docs/references/ai-engineering-lessons.md`).

**License.** MIT ("Copyright (c) 2026 Rohit Ghumare").

**Delta.** The commits since 2026-11-30 are **site-only**: search, a playground and quizzes. There are **no new lessons**. What is new is the lessons Sahar did not use, mainly phase 16 and late phase 14. Read: `phases/16-multi-agent-and-swarms/{17-generative-agents-simulation,10-group-chat-speaker-selection,13-shared-memory-blackboard,23-failure-modes-mast-groupthink,08-role-specialization,18-theory-of-mind-coordination}` and `phases/14-agent-engineering/{39-reviewer-agent,25-multi-agent-debate,46-turn-feedback-into-system,54-build-the-feedback-ratchet}`.

| Lesson | Rule to add | Sahar target |
|---|---|---|
| 16-17 Generative agents (Smallville) | Private life = **memory stream** (append-only; corrections are new entries) + **reflection**, triggered when the summed importance of new entries passes a threshold and citing source memory ids + **plan** (day plan, then sub-plans; re-plan only the contradicted part). Retrieval scores recency × importance × relevance. Known failures: invented relationships, which is why reflections must cite ids | #10, #48, #2 (L, runs inside `LifeBudget` on the local brain) |
| 16-13 Blackboard / message pool | A shared board needs **provenance on every write**, **append-only versions**, and a **read-only verifier** with no write handle | #49 office board, #19 |
| 16-10 Group chat speaker selection | Max rounds 10–20, a termination token, a speaker-balance metric, a selector log (input + choice) | #45, #3 |
| 16-23 MAST / groupthink | Failures split into specification 42%, coordination 37% and verification 21%. Same-model "monoculture" makes errors correlate. Circuit breakers; a small golden dataset run each week | #52, #71 (reviewers should differ by prompt *and* where possible by model, e.g. local reviewer vs Hermes builder) |
| 14-39 Reviewer agent | Builder ≠ marker; the reviewer is read-only and cannot edit the work | #37, #65, #71 |
| 14-46 / 14-54 Feedback ratchet | A correction in chat fixes one run; a correction turned into a test, boundary or example fixes all later runs | #44 growth: each owner correction becomes a case in that staff member's question set |
| 16-18 Theory of mind | Coordination appears only with explicit "what does X believe" prompting, and lower-capacity models show only spurious emergence | Keep staff relationships scripted or sparse on small local models; do not promise emergent behaviour |

---

## 8. google/elephant-goldfish-model (EGM)

**What it is.** A plugin (Claude, Codex, Cursor, Copilot, Windsurf, Gemini) for design and review. The "Elephant" keeps the context and drafts; zero-context "Goldfish" subagents review against written standards; the Elephant resolves the findings with the human.

**License.** Apache-2.0 (verified). **Code, prompts and ideas**, with NOTICE.

**How it works inside** (`docs/designs/review.md`, `docs/designs/egm_router.md`, `docs/designs/drift_report.md`, `agents/synthesizer.md`; persona prompts in `agents/*.md`)
- **Five stages:** zoom-out + inventive catalyst → comprehension (naive reader) → critic loop (design, structure, style) → zoom-out again (prune bloat the review added) → implementation readiness.
- **Synthesizer:** parallel reviewers (optionally A/B twice), dedupe, 🔴 Blocker / 🟡 Major / 🟢 Nit. **A failed reviewer is retried once, then `not run` — never "zero findings".**
- **Resolution:** PROPOSE FIX / CONTEST (with evidence the reviewer could read) / ESCALATE (human decides) / DECLINE (nit). Settled stays settled; **clean = 2 consecutive rounds without Blocker/Major; at 5 rounds, or a fix that undoes a fix, the human decides.**
- **Router:** exactly one workflow; resume, don't restart; familiarity changes explanation, never requirements.

**Fit for Sahar**
- **Manager = Elephant, reviewer staff = Goldfish (#71, #37, #65, M).**
  - Reviewers get only the deliverable, the brief and the cited sources (fresh context), each with one rubric: clarity, safety, size/YAGNI, source accuracy.
  - The manager resolves findings with the four verdicts. ESCALATE goes to the owner's approval card.
  - Adopt "failed reviewer = not run", the clean-round rule (2 clean rounds, cap 5) and the severity triage.
  - Cost: run Goldfish on the local brain. Only a high-stakes job gets one Hermes reviewer.
- **Review of the control-center plan itself (#72, S).** This is already installed for Claude. Run it once the look is approved.
- **Router "exactly one workflow, resume not restart" (#14, #60).**

**Avoid**
- Running seven reviewers on every job (cost).
- A/B double runs on Hermes.

---

## 9. github/spec-kit

**What it is.** Spec-driven development: constitution → specify → clarify → plan → tasks → analyze → implement → converge. It also has an assessment pipeline that runs as GitHub agentic workflows.

**License.** MIT ("Copyright GitHub, Inc."). **Code, prompts and ideas.**

**How it works inside** (`templates/constitution-template.md`, `templates/commands/{constitution,converge,analyze}.md`, `templates/spec-template.md`, `.github/workflows/feature-assess.md`)
- **Constitution:** MUST/NON-NEGOTIABLE principles, Governance, **semver** (MAJOR = principle removed/redefined, MINOR = added, PATCH = wording) and a "Sync Impact Report" of templates to update.
- **`analyze`:** strictly read-only; a constitution violation is **always CRITICAL**; changing a principle needs a separate amendment.
- **`converge`:** **only appends** a `Phase N: Convergence` section; never rewrites or deletes a task; byte-identical file when nothing is missing.
- **Idea assessment:** intake → research (`[UNVERIFIED]` claims) → define → shape → decide (**go / needs-clarification / kill**; thin evidence can never be go).
- **Spec template:** prioritised stories with an "Independent Test"; `[NEEDS CLARIFICATION: …]` markers.

**Fit for Sahar**
- **Sahar constitution (#59, S).** One versioned file holding the fixed rules: approval, no delete, memory only with approval, logging, 25/day, CSP. Use MAJOR/MINOR/PATCH, and the impact report names the specs to update. Every staff prompt and the router load it as non-negotiable.
- **Idea pipeline for this notebook (#60, S).** Use the five stages with go / needs-clarification / kill. Ideas without research stay at needs-clarification.
- **The developer staff on self-evolution (#61, 0.33/0.34, M).**
  - converge's append-only rule ("never rewrite or delete existing tasks") matches "Sahar may never delete".
  - analyze's read-only rule matches the reviewer role.
- **A staff job brief as a mini-spec (#14).** Priority, independent test (= `done_when`), and `[NEEDS CLARIFICATION]`, which maps to `NEEDS INPUT`.

**Avoid** The extension and hook marketplace and the GitHub workflow machinery. Sahar only needs the documents and the rules.

---

## 10. ashishpatel26/500-AI-Agents-Projects

**What it is.** A README index of about 500 agent use cases by industry and framework (CrewAI, AutoGen, Agno, LangGraph). Each entry links to an outside repo. There are also 21 small runnable agents in `agents/NN-*/` with a `metadata.yaml`.

**License.** MIT for this repo ("Copyright (c) 2025 ashishpatel26"). **Every linked project has its own license**; the index grants nothing about them.

**How it works inside.** `README.md` tables (use case, industry, link); `agents/*/metadata.yaml` (title, framework, tags, industry, difficulty, llm); `agents/20-multi-agent-debate/agent.py` (pro/con + judge); `agents/21-pii-sanitization-agent/agent.py` **sends raw text to an external paid API** to "sanitise" it.

**Fit for Sahar.** **Job catalog for the hiring office (#58, #12, S):** a small curated *offline* list (Arabic title, department, tools needed, sample brief) built from the industry tables; it also informs #43. Reuse the metadata fields for staff cards. No orchestration worth copying.

**Avoid**
- Linking or fetching the 500 external repos at runtime.
- The PII-agent pattern: it is exactly the kind of data leak Sahar forbids.

---

## Cross-project patterns for the manager + staff system

**P1. One persona file schema, checked by code (S; #9, #10, #42, #43).** Frontmatter: id, name, department, color, emoji, vibe, tools[], brain tier, skills with example requests. Body: Identity → Mission → Critical Rules → Deliverables → Success Metrics → Voice. Sahar adds a life block (#10) and a level (#44). A lint test plus an originality check against the other staff. *Seen in:* agency-agents (lint, `divisions.json`), EGM `agents/*.md`, open-duet (brief + soul), MiroFish (profile + behaviour), A2A AgentCard/Skill (ATP).

**P2. Deterministic dispatch first, a model second, a closed set of modes (M; #11, #13, #14, #45).** Keyword/alias scoring against skill examples at zero quota; the local brain breaks ties; Hermes only for an approved job. Modes: talk to one / round / one job / parallel jobs / debate. Caps: depth ≤ 2, Hermes parallel = 1, local ≤ 3, max 10 rounds. *Seen in:* agency hermes router, lobehub supervisor modes, open-duet caps, EGM router, rohitg00 16-10.

**P3. Delegate, then yield; results come back through an inbox (M; #14, #23, #28, #49).** No waiting or polling; each result arrives once and is checked against `done_when`; rework is explicit; `NEEDS INPUT` goes to the owner, never answered by a peer. The operations room shows running / waiting for you / done, not seen. *Seen in:* open-duet (`delegate`, `AgentJobInbox`, Today card), A2A task states, lobehub `executeAgentTask(s)`.

**P4. Peer and fetched text is data, never approval, so it is fenced (S–M; #49, #50).** Every cross-staff, web or file string is normalised, de-markered, redacted, carries provenance and travels inside a data block. Shared boards are append-only with a read-only verifier. *Seen in:* open-duet `fence.py`, MS 12 (poisoning/quarantine), rohitg00 16-13, LlamaFirewall's three scan points (ATP).

**P5. The builder is not the marker; fresh-context reviewers (M; #37, #65, #71).** Reviewers see only the deliverable and brief; the default verdict is NEEDS WORK; Blocker / Major / Nit; fix / contest-with-evidence / escalate-to-owner / decline; 2 clean rounds, cap 5 (or 3 attempts per task); a failed reviewer is "not run", never zero findings. *Seen in:* EGM, agency Reality Checker + Dev↔QA, rohitg00 14-39/16-08/16-23, MS 09, spec-kit `analyze`.

**P6. Propose, never mutate: memory and self-improvement go through the owner (M; #19, #25, #38, #44, #61).** Memory proposals quote the owner's words; every change is journaled with undo; superseded entries are struck through and dated; old ones archived, not deleted; self-feedback is advisory; developer work is append-only. *Seen in:* open-duet `docs/MEMORY.md`, lobehub self-iteration and nightly review, spec-kit `converge`, Smallville's append-only stream (rohitg00 16-17).

**P7. Growth is measured, not narrated (M; #44, #46, #52).** A fixed question set per department; weighted matchers with a pass threshold, a judge error gives no score; every owner correction becomes a new case (feedback ratchet); levels unlock initiative (#46); reviewers on a different model where possible (monoculture). *Seen in:* lobehub `eval-rubric` + the Day1→Month3 arc, rohitg00 14-46/14-54/16-23, Sahar's 0.32 benchmark.

**P8. Approval is bound to the exact action and consumed once; nothing is "saved active" (S–M; #12, #17, #18, #23).** The approval card carries the action hash and the executor accepts it once; new staff, routines and first tasks are editable cards, paused or unsent; `ActionLog` is hash-chained; logs hold ids, counts and hashes only. *Seen in:* open-duet (exact-input permits, review cards, routines saved paused), MS 18 (receipts, approval consumed once), MS 12 (context inspection without text).

**What not to build** (from several projects at once): autonomous "full access" modes; many brains talking at once on Hermes; cloud memory services (Zep, mem0 cloud); 300 imported personas; "emergent" social behaviour promised on small local models.
