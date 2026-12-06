# 06 — Installed agent skills, mapped to Sahar's control center

Read-only inventory of 2026-12-06. Nothing was installed, edited, moved or run. Only frontmatter was read, plus the body or folder listing where a rating needed it.

## 0. How Sahar would take a skill in (this decides the portability ratings)

`Sahar.Core/Mind/Learn/SkillMd.cs` and `SkillStore.cs` on `feat/0.32.1-open`:

- Frontmatter keys: `name`, `description`, `slug`, `stage` (studying/understood/practiced), `origin` (taught/tried/**source**), `quiz`, `fails`, `his`.
- The parser keeps **only four body sections**: `## الخطوات` (numbered steps), `## الأدوات` (tools), `## شو زبط` and `## شو فشل`. Each item is collapsed to one line. Any other heading, prose, `references/`, `scripts/` or `assets/` is dropped.
- The slug must be lowercase hex of 40 characters or fewer. `SlugOf(name)` returns the first 12 hex characters of SHA-256. Skills are saved encrypted in a SecretBox under `%AppData%\Sahar\learn`. They are not plain files.
- An imported skill would arrive as `origin: source`, `stage: studying`. It becomes "understood" only after a 3–5-line summary plus a quiz score of at least 4/5. It becomes "practiced" only after a real task the owner approved succeeds.

**So no Claude skill can be dropped in as-is.** Each one needs a converter (or Sahar's own study pass) that turns the body into a short Arabic step list and a tool list. These skills are 45–890 lines long, so conversion means distilling them, not copying.

Ratings used below:
- **A**: the instructions alone carry the value. Sahar's brain can follow them once distilled into steps.
- **B**: needs a tool Sahar does not have yet (the tool is named).
- **C**: only useful to Claude Code or developer workflow (good for *building* Sahar, not as staff).

"Hermes Agent" uses the same SKILL.md format, according to Sahar's own comment. Two ECC skills, `unified-memory` and `hermes-imports`, already target Hermes. Hermes has 25 requests a day, so B-skills that do long multi-step web research would use that quota up quickly.

## 1. Count of unique skills, by source

I found 2,578 SKILL.md files. Most are duplicates:
- ECC alone ships 1,068: translations under `docs/ja-JP`, `zh-CN`, `es`, `tr`, `ko-KR`, `zh-TW`, plus `.kiro`, `.cursor`, `.agents` and `pi/core` copies, and an old `plugin-sources` clone.
- 177 copies sit in the desktop app's remote-plugin cache.

I kept only the active install of each plugin, using the versions in `installed_plugins.json`. That gives **593 entries and 490 unique skill names**:

| Source (path root) | Unique skills | License (plugin root, else per skill) |
|---|---|---|
| ECC "everything-claude-code" 2.2.3 (`.claude/plugins/cache/ecc`) | **314** (261 only here; 53 also installed as one-skill desktop plugins) | MIT |
| mattpocock-skills 1.3.1 (CLI cache and desktop) | 38 | MIT |
| agent-skills (addy) 0.6.12 (CLI and desktop) | 25 | MIT |
| Standalone desktop plugins, non-ECC (`Claude-Data/.../rpm`) | 25 | mostly **none**; beautiful-ui and ui-verification MIT; beautiful-ui-glass and ui-styling Apache-2.0 |
| aws-startup-advisor 2.2.0 | 19 | Apache-2.0 (manifest) |
| figma 2.2.211 (desktop) | 17 | none (Figma) |
| anthropic-skills (desktop built-ins) | 16 (+ deep-research, also in ECC) | docx/pdf/pptx/xlsx/skill-creator: LICENSE.txt says Apache-2.0; computer-use, built-in-browser, chrome-browser: "© Anthropic, all rights reserved"; the rest: no file |
| superpowers (desktop) | 14 (+ test-driven-development shared) | MIT |
| egm 0.2.0 | 8 | Apache-2.0 |
| ponytail 4.8.4 | 6 | MIT |
| user skills `~/.claude/skills` | 4 (agent-desktop, agent-desktop-windows, agent-reach, graphify) | no license file |
| cinematic-skill / diagram-design / rea-video / watch | 1 each | MIT / MIT / Apache-2.0 / MIT |

`~/.claude/skills/learned/` holds two session notes for another project, not skills. `~/.claude/scheduled-tasks` holds 2 task files, not skills. The marketplace catalog (`marketplaces/claude-plugins-official`, 56 entries) lists plugins that are **not installed**, so I left it out.

ECC is about 64% of everything. Most of it is language or framework coding patterns (Django, Spring, Kotlin, Laravel, Perl…) or unrelated domains (logistics, healthcare, homelab networking, prediction markets, crypto). None of that is relevant to Sahar's staff.

## 2. Department tables

### 2.1 Manager / control center (dispatch, approval, budget)
| Skill | Plugin | What it does | Port. | License |
|---|---|---|---|---|
| operator-approval-loop | ecc | Approval contract for agent drafts: hashed drafts, epoch-keyed approve/reject, receipts, baseline gate | **A**, a direct fit for "every action needs approval" | MIT |
| team-agent-orchestration | ecc | Work items with owners and scope, agent Kanban states, control-pane visibility, merge gates | A for the board model (git parts C) | MIT |
| council | ecc | Four-voice council for ambiguous trade-offs and go/no-go calls | A | MIT |
| loop-design-check | ecc | Designs and reviews agent loops for spinning, verifier-gaming and runaway; plan/build/judge skeleton | A | MIT |
| enterprise-agent-ops | ecc | Agent lifecycle (pause/stop/restart), kill switches, least privilege, audit log | A | MIT |
| cost-aware-llm-pipeline | ecc | Routes to a model by task difficulty, tracks budget, retries, caches | A (local brain vs Hermes 25/day) | MIT |
| counterparty-channel-discipline | ecc | When an agent may speak or must stay silent in shared channels; autonomy policy | A | MIT |
| agentic-os | ecc | Kernel + specialist agents + file memory + scheduled jobs on Claude Code | C (reference design) | MIT |
| chief-of-staff | mattpocock | Pursues a long goal by coordinating subagents | C | MIT |
| dispatching-parallel-agents | superpowers | Fans out independent tasks | C | MIT |

### 2.2 Research
| Skill | Plugin | What it does | Port. | License |
|---|---|---|---|---|
| deep-research | ecc (and anthropic) | Multi-source research with comparison and citations | B: web search + fetch | MIT (ecc copy) |
| research-ops | ecc | Current-state, evidence-first research and recommendations | B: web | MIT |
| market-research | ecc | Market, competitor and industry intelligence with sources | B: web | MIT |
| research | mattpocock | Answers a question from high-trust primary sources and writes a Markdown note | B: web fetch | MIT |
| exa-search | ecc | Neural web, code and company search | B: Exa MCP + API key | MIT |
| agent-reach | user | **Read-only** reader for X, Reddit, YouTube transcripts, Instagram, LinkedIn, GitHub | B: agent-reach CLI + platform cookies | none |
| competitive-platform-analysis → benchmark-methodology → competitive-report-structure | ecc | Scope a competitor set → score it on 9 dimensions → build a decision report | A (method) / B (web) | MIT |
| scientific-thinking-literature-review | ecc | Systematic literature review | A/B | MIT |
| watch | watch | "Watch" a video: yt-dlp download, ffmpeg frames, transcript | B: yt-dlp, ffmpeg | MIT |

### 2.3 Archive / knowledge (library of files)
| Skill | Plugin | What it does | Port. | License |
|---|---|---|---|---|
| knowledge-ops | ecc | Ingest, dedupe, sync and search across files, memory and vector stores | A (Sahar already has Library/VectorIndex/Chunker) | MIT |
| iterative-retrieval | ecc | Refines retrieval over several passes when context is missing | A (fits LibrarySearch) | MIT |
| regex-vs-llm-structured-text | ecc | Try regex first and fall back to the LLM for extraction | **A**, good for a small local LLM | MIT |
| content-hash-cache-pattern | ecc | SHA-256 content-hash cache for processed files | A | MIT |
| pdf | anthropic | Read, extract, merge, OCR and fill PDFs | B: Python pypdf/pdfplumber/pytesseract | Apache-2.0 (file) |
| nutrient-document-processing | ecc | OCR, convert, redact and sign via the Nutrient API | B: cloud API key | MIT |
| graphify | user | Turns any corpus into a knowledge graph with query tools | B: graphify CLI | none |

### 2.4 Memory
| Skill | Plugin | What it does | Port. | License |
|---|---|---|---|---|
| consolidate-memory | anthropic | Reflective pass: merge duplicates, fix stale facts, prune the index | **A** (34 lines) | none |
| import-memory | anthropic | Imports another assistant's memory additively, treating it as data | A | none |
| continuous-learning-v2 | ecc | "Instincts" with confidence scores, learned from sessions | A as concept (maps to stage/Works/Fails); B hooks | MIT |
| growth-log | ecc | Pulls reusable patterns from finished work | A | MIT |
| task-observer | desktop | Observation log of what went right or wrong, feeding skill improvement | A as concept | none |
| unified-memory | ecc | Shared handoff vault for Claude/Codex/**Hermes** | B: ECC memory-vault node script | MIT |
| ck | ecc | Per-project memory via /ck commands + SessionStart hook | C | MIT |

### 2.5 Routines / automation
| Skill | Plugin | What it does | Port. | License |
|---|---|---|---|---|
| morning | anthropic | Morning brief (calendar, mail, news) rendered as a styled page, can repeat on weekdays | B: calendar/mail connectors, renderer | none |
| automation-audit-ops | ecc | Lists every job, hook and connector, and finds overlaps | A | MIT |
| unified-notifications-ops | ecc | One notification flow across sources | B: GitHub/Linear/desktop alerts | MIT |
| data-scraper-agent | ecc | Scheduled public-data collector (prices, news, jobs) | B: Python, Playwright, a scheduler | MIT |
| continuous-agent-loop / autonomous-loops | ecc | Loop patterns with gates and recovery | A as concept; risky | MIT |
| agent-desktop + agent-desktop-windows | user | Operates Windows apps through accessibility trees (click, type, menus, windows) | **B: agent-desktop CLI**, a strong fit for a Windows companion's "hands" | none |
| windows-desktop-e2e | ecc | pywinauto-based Windows UI automation and testing | B: Python pywinauto | MIT |
| computer-use | anthropic | Screen-and-click app control | C | Anthropic, all rights reserved |

### 2.6 Security
| Skill | Plugin | What it does | Port. | License |
|---|---|---|---|---|
| agent-security-hardening | ecc | Hardening for agents that read untrusted content, call tools, write files, hold credentials | **A** | MIT |
| safety-guard | ecc | "Careful/Freeze/Guard" modes that intercept destructive actions | **A**, fits "never deletes" | MIT |
| mcp-dependency-review | ecc | Static review of MCP configs for mutable packages | B/C | MIT |
| opensource-pipeline | ecc | Sanitizer with 20+ secret/PII regex patterns | B; the patterns are reusable for "no secrets in chat" | MIT |
| security-review / security-and-hardening | ecc / agent-skills | Code security checklists | C | MIT |
| osint-investigation | ecc | Sparse-clue investigation | **Do not import** (privacy) | MIT |

### 2.7 Design (owner-facing visuals, not Sahar's own UI)
| Skill | Plugin | What it does | Port. | License |
|---|---|---|---|---|
| brand | desktop | Brand voice, identity, messaging frameworks, consistency | A (scripts optional) | none |
| design | desktop | Brand identity, tokens, logo generation (55 styles), CIP | B: Gemini/fal key, Python | none |
| banner-design | desktop | Social, ad and hero banners with several art directions | B: image generation + renderer | none |
| design-system | ecc | Three-layer tokens, component specs, slides | A | MIT |
| impeccable | desktop | Critique, polish and harden any design | A | none |
| diagram-design | diagram-design | Branded architecture, flow, sequence and ER diagrams | B: HTML/SVG renderer | MIT |
| figma-* (17) | figma | Figma design, FigJam, Slides, motion, shaders | B: Figma MCP (needs sign-in) | none |
| fal-ai-media | ecc | Image, video and audio generation (Nano Banana, Kling, Seedance…) | B: fal.ai MCP + key | MIT |

### 2.8 Voice
| Skill | Plugin | What it does | Port. | License |
|---|---|---|---|---|
| fal-ai-media (audio part) | ecc | Text-to-speech and audio generation via fal | B: fal key | MIT |
| videodb | ecc | Ingest audio/video, transcribe, search, live feeds | B: VideoDB API key | MIT |
| brand-voice | ecc | *Writing* voice profile (not audio) | A | MIT |

No skill covers speech-to-text, TTS voice design, wake words or Arabic speech. See section 5.

### 2.9 Video
| Skill | Plugin | What it does | Port. | License |
|---|---|---|---|---|
| video-editing | ecc | Cut, structure and augment real footage | B: ffmpeg, Remotion | MIT |
| remotion-video-creation | ecc | 29 rules for React-coded video | B: Node + Remotion | MIT |
| manim-video | ecc | Technical explainer animations | B: Manim + ffmpeg | MIT |
| cinematic-film | cinematic-skill | Narrated "one-camera" film made from code | B: skia-python, ffmpeg | MIT |
| rea-video | rea-video | Reverse-engineers how a video was made, shot by shot (Chinese text) | B: ffmpeg | Apache-2.0 |
| tasteforge-video, taste, taste-distillation, taste-application | ecc | Style packs (LUT, cut rhythm) from reference videos, then generation | B: ffmpeg + generation models | MIT |
| ui-demo | ecc | Records UI demo videos | B: Playwright | MIT |
| watch, videodb | (above) | Understand existing video | B | MIT |

### 2.10 Data / reports
| Skill | Plugin | What it does | Port. | License |
|---|---|---|---|---|
| dashboard-builder | ecc | Dashboards that answer operator questions (the method is generic) | A (method) / B (Grafana) | MIT |
| xlsx | anthropic | Builds and edits spreadsheets with formulas | B: Python openpyxl + recalc | Apache-2.0 (file) |
| competitive-report-structure | ecc | Decision-grade report layout | A | MIT |
| benchmark-methodology | ecc | Weighted scoring cards | A | MIT |
| docx / pptx / docs | anthropic | Word, PowerPoint and shared-doc output | B: Python/Node scripts, LibreOffice | Apache-2.0 / none |

### 2.11 Coding / review (a possible "workshop" department; today these serve Claude Code)
The main ones are:
- `code-review` (mattpocock), `code-review-and-quality` (agent-skills), `ponytail-review`/`ponytail-audit`
- `systematic-debugging`, `diagnosing-bugs`, `tdd`/`test-driven-development`, `verification-before-completion`
- `dotnet-patterns` and `csharp-testing` (ecc, which match Sahar's C#), `windows-desktop-e2e`, `generating-python-installer`
- `security-review`, `github-ops`

All are **C** for staff use, or **B** if Sahar ever gets a sandboxed shell, build and git. All are MIT.

### 2.12 Proposed extra departments
| Dept | Skills | Port. | Note |
|---|---|---|---|
| **Correspondence** (drafts only) | email-ops, messages-ops, investor-outreach, x-api (ecc, MIT) | B: mail/DM connectors | Sending must stay behind approval. messages-ops includes "recover a one-time code", which breaks "no secrets": strip that part. |
| **Paperwork / office** | docx, pptx, xlsx, pdf, docs, google-workspace, google-workspace-ops, investor-materials | B: Python/LibreOffice or Google connector | |
| **Business ops** | customer-billing-ops, finance-billing-ops, lead-intelligence, project-flow-ops, jira-integration (ecc, MIT) | B: Stripe, CRM, Linear | Refunds and charges move money: read and draft only. |

## 3. Top 15 skills for the *process* of re-planning and building Sahar

1. **spec-driven-development** (agent-skills): writes the spec before code. The control center is a large change, and this gives it one written contract.
2. **planning-and-task-breakdown** (agent-skills), with **writing-plans** (superpowers): turns the spec into small, verifiable, ordered tasks for the version-by-version roadmap.
3. **product-lens** (ecc): tests *why* each department exists before building it, which keeps the office from being decoration.
4. **domain-modeling** (mattpocock): builds a shared vocabulary (manager, department, staff, task, approval, brain) in a CONTEXT.md. Without it, the Arabic and English terms will drift apart.
5. **context-engineering** (agent-skills): decides what each staff agent sees. This matters most for a small local LLM with a tight context window.
6. **agent-harness-construction** (ecc): action spaces, tool definitions and observation formats, i.e. how each "face on a tool" is wired.
7. **agent-architecture-audit** (ecc): a 12-layer audit of an agent stack (wrappers, memory, tools, loops) to run against the current Sahar code before redesigning.
8. **cost-aware-llm-pipeline** (ecc): routes work between the local brain and Hermes (25 a day), with budget tracking and caching.
9. **operator-approval-loop** (ecc): hashed drafts, epoch-keyed decisions and receipts. It is the mechanism behind "every action needs approval".
10. **loop-design-check** (ecc): checks that the manager cannot spin, game its own checker or finish a wrong task.
11. **agent-security-hardening** (ecc): staff will read web pages, mail and files, which are prompt-injection surfaces. Covers tool and credential boundaries.
12. **continuous-learning-v2** (ecc), with **consolidate-memory** (anthropic): memory and learning design, covering confidence-scored instincts, pruning and dedupe. It maps onto Sahar's studying → understood → practiced stages.
13. **eval-harness** (ecc): capability and regression evals for each staff skill, needed to know if the local brain can really run a "department".
14. **ui-verification** (desktop, MIT), with **accessibility** (ecc, WCAG across platforms) and **impeccable**: the quality gate for the control-center UI (state coverage, a11y, polish).
15. **writing-skills** (superpowers), with **skill-creator** (anthropic): how to write and test SKILL.md files. These are the tools for writing Sahar's own staff skills and the Claude→Sahar converter.

Also worth knowing:
- `egm-*`: drafting a design doc, then reviewing it with several parallel reviewers.
- `doubt-driven-development` and `council`: adversarial checks on decisions.
- `windows-desktop-e2e` and `agent-desktop`: driving Sahar's Windows UI in tests.
- `observability-and-instrumentation`: needs adapting to "logs carry no user text or paths".
- `interview-me` and `grilling`: owner interviews.
- `idea-refine`.

## 4. Skills that encode the agency's business workflows (BOOM)

The agency in these skills is **BOOM**: Saudi UGC and influencer marketing, boomhub.io, founder @Ammarboom. Three skills are custom-built for it and have **no license file**, so treat them as the agency's private property:

| Skill | What it encodes | Port. |
|---|---|---|
| **boom-carousel** | Locked BOOM brand spec (palette, Rubik, bomb logo, retro halftone stickers), Khaleeji copy rules, slide wireframe, and a pipeline: Magnific stock fetch → recolor → HTML → Playwright → PDF/PNG. Ships 8 Python scripts + assets. | B: Playwright Chromium, Python, Magnific MCP, fonts |
| **ammar-carousel** | Founder's personal-brand carousels (lavender/circles template), separate from BOOM | B: same toolchain |
| **boom-infographic** | BOOM vertical infographics from a script or topic | B: same + img2pdf |

These generic marketing and content skills could staff the department (ECC, MIT unless noted):

| Skill | What it does | Port. |
|---|---|---|
| marketing-campaign | Audience → positioning → angle → landing, email, social and ad copy → calendar | A |
| content-engine | Native content for X, LinkedIn, TikTok, YouTube and newsletters; repurposing | A |
| brand-voice | Builds a writing-style profile from real posts and reuses it | A |
| brand-discovery | Multi-session brand identity interview | A |
| brand (desktop, none) | Messaging frameworks and consistency checks | A |
| article-writing | Long-form in a derived voice | A |
| crosspost | Adapts one piece per platform | A to draft; never auto-post |
| seo | Technical and on-page SEO audit and plan | A/B (site access) |
| competitive-platform-analysis / benchmark-methodology / competitive-report-structure | Competitor reports for clients | A/B |
| market-research | Market and industry intelligence | B: web |
| banner-design, design (desktop, none) | Ads and social banners, logos | B: image generation |
| frontend-slides / slides (desktop, none) | Pitch and report decks as HTML | B: renderer |
| investor-materials | Decks, one-pagers, memos | A |
| social-publisher | Schedules and publishes to 13 platforms via SocialClaw | B: SocialClaw API key. **Publishing needs approval.** |
| x-api | Posts, threads and analytics on X | B: X API keys; approval-gated |
| lead-intelligence | Scores leads and drafts outreach | B: data sources; privacy-sensitive |
| social-graph-ranker / connections-optimizer | Ranks warm intros; prunes follows on X and LinkedIn | B; pruning removes things, so it conflicts with "never deletes" |
| fal-ai-media, video-editing, tasteforge-video, remotion, manim | Ad, reel and UGC video production | B |

Related live connectors in this environment (MCP, not skills):
- Magnific stock and generation
- Meta Ads
- a social scheduler (createScheduledPost)
- a "boom_performance_data" / "boom_drive_files" source
- an Instagram/Facebook DM automation tool
- Pipedrive CRM

No skill describes how to use them yet. Client performance reporting is the clearest workflow without a skill.

## 5. Gaps: departments with no matching skill

1. **Voice**: nothing for speech-to-text, TTS voice design, wake word or barge-in, Arabic or Syrian dialect speech. The only audio-adjacent skills are fal-ai-media audio and videodb transcription.
2. **Arabic language**: no skill for Arabic writing quality, dialect control (Syrian for the owner, Khaleeji for BOOM copy), RTL text handling or Arabic OCR. `bengali-nlp` (ecc) could serve as a structural template.
3. **Running the local brain**: nothing on local-model selection, quantization, prompt design for small models, or local embeddings. cost-aware-llm-pipeline assumes cloud APIs.
4. **A general (non-coding) manager/dispatcher**: every orchestration skill (team-agent-orchestration, claude-devfleet, orch-*, dmux) assumes git branches or worktrees. Nothing routes a *life or agency* task to a department and back.
5. **Approval inbox UX**: operator-approval-loop gives the protocol, but nothing designs the owner-facing approve/reject surface.
6. **Privacy-safe logging**: observability-and-instrumentation is generic. No skill enforces "no user text or paths in logs".
7. **Windows housekeeping without deletion** (organizing files, downloads, disk, settings): only agent-desktop's raw UI control exists.
8. **Personal calendar / errands assistant**: only `morning`, and it depends on connectors.
9. **Client reporting for the agency** (campaign and influencer performance → monthly client report): no skill, even though the data connectors exist.
10. **Influencer/creator sourcing and UGC brief management** (BOOM's core business): none. lead-intelligence is B2B sales.
11. **WhatsApp / Telegram correspondence**: none.

**Do not import** (they conflict with Sahar's rules or are out of scope):
- agent-payment-x402, ito-*, llm-trading-agent-security, prediction-market-*, defi-amm-security, evm-token-decimals, nodejs-keccak256: money, trading, crypto.
- osint-investigation: compiles personal information.
- The one-time-code recovery part of messages-ops: handles secrets.
- connections-optimizer pruning: removes things.
- prefill-aws-activate-credits-application and the AWS migration set: out of scope.
