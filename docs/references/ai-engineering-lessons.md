# Course lessons behind Jarvis (read before any Jarvis / Hermes / jobs task)

Source: **rohitg00/ai-engineering-from-scratch** (MIT) — https://github.com/rohitg00/ai-engineering-from-scratch
(the owner's course, 542 lessons; reviewed 01/12/2026 at commit of 2026-11-30). Each lesson below is under
`phases/<phase>/<lesson>/docs/en.md`. Ideas and short patterns may be reused (MIT); keep our own code style.

Also learned from (ideas only, license CC BY-NC — never copy code): **fatihmakes/Mark-LVI** (Mark 57 README).

| Lesson | Rule we took | Where it lives in Sahar 0.27 |
|---|---|---|
| 14-45 Delegate with isolation | Every delegated job is a contract: one goal, proof, hand-off; delegate only independent work | `Sahar.Core/Jobs/JobContracts.cs` (`Job`, `JobProposal`), spec §5.2 |
| 15-15 Propose-then-commit | A proposal is persisted with intent, source, touches, worst case, rollback, idempotency key; a human commits; verify after | `JobProposal`, `Job.IdempotencyKey`, decisions in `ActionLog`, spec §5.5 |
| 15-12 Durable execution | Every model/tool step is an activity; resume from the last checkpoint, never re-run done work | `JobLedger` (persist every transition), `JobRunner.ResumeAsync`, spec §8 |
| 15-16 Checkpoints & rollback | Idempotency key + precondition + post-verify; attempts are bounded | `Idempotency-Key` header, ≤ 3 attempts, spec §8 |
| 15-13 Cost governors | A stack of caps: per-job turns, per-day budget, velocity, kill on breach | `JobBudget`, `Velocity`, profile `agent.max_turns: 12`, spec §7 |
| 15-14 Kill switches & breakers | An off switch the agent cannot write; a breaker on repeated identical calls | `HermesEnabled` (only the settings op writes it), `LoopBreaker`, spec §10 |
| 14-38 Verification gates | The agent never marks its own work done; a deterministic check decides | `QuoteCheck.Verify` (no model judge), spec §9 |
| 14-27 / 18-15 Prompt injection | Retrieved content is data; memory poisoning — nothing fetched writes to her memory | research profile has no memory; reports never auto-saved; data markers, spec §10 |
| 15-08 Bounded self-improvement | Invariants checked by code the agent cannot edit | `ToolsetInvariant` before every job, spec §6 |
| 16-05 Supervisor pattern | Multi-agent costs ~15× tokens — only when the value justifies it | one job at a time on the free quota, spec §2 |
| 14-26 Failure modes | Hallucinated success, scope creep, cascading errors | fixed result words, no "done" without the gate, spec §10 |
| 14-08 Sleep-time compute | Consolidate memory off the critical path | already Mark IV inner life (0.26) |
| 14-10 Skill libraries (Voyager) | Named, retrievable, refined skills | next: 0.28 «بتعلّم» |
| 18-04 Sycophancy | Agreement is not helpfulness | persona: honest, not flattering |

From Luke's Jarvis Starter Kit: start with one real workflow (research), draft → approve → learn, keep memory focused,
don't poll too often, an agent that signs up for accounts or reads verification codes is a decision the owner makes.
