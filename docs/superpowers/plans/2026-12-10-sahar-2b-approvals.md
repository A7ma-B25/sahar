# Sahar — Phase 2ب: the approval fingerprint and the box (version 0.36.0)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every «أكيد؟» from a tool call becomes a stored, fingerprinted request that runs at most once, survives a restart when it can still wait, and is listed and answerable on a new «الصندوق» settings page.

**Architecture:**
- **Core owns the logic.** `Sahar.Core.Mind.Approvals` holds the record, the fingerprint, the book (an encrypted `ISecretBox` file `approvals`), pinning time/target at ask time, and the late re-check through the existing `Guard.Check`. All of it is unit-tested with no engine.
- **The engine only wires.** `HandleCall`'s two ask branches open a record before the card shows; every answer goes through `ApprovalBook.Answer` (atomic: the first answer wins). A moment request dies with its turn; a waiting request moves to the box after 2 minutes (or when its turn dies) and can be answered for 24 hours.
- **The box page** asks the engine over the pipe (`approvals-list`, `approvals-answer`); the engine accepts a page answer only with the settings window in front, no Claude-door turn running, and a one-time token it handed out with the list.

**Tech Stack:** C# .NET 10, xUnit v3 (`tests/Sahar.Core.Tests`), the settings web UI (`src/Sahar.Settings/web/js`), the PowerShell UI stages (`tests/ui`).

**Spec:** `docs/superpowers/specs/2026-12-10-sahar-2b-approvals-design.md` (his two answers in §2, the design in §8, the tests in §9). Parent: `docs/superpowers/specs/2026-12-06-sahar-rework-design.md` §6.5 and §14 row 2ب.

## Global Constraints

- **Branch** `phase2b/approvals` (already cut from `main` at c863f0f, the design doc is its first commit). Nothing reaches `main` without his «إي». No publish, no tag, never `--force`.
- **The guard's verdicts do not change.** `Guard.Check` and `AutonomyPolicy` are untouched; this phase only decides what happens *after* a verdict of Ask.
- **Two kinds** (spec §2.1): `Wait` only when the tool has `Waits = true` **and** the request comes from him (`ActSource.User`) **and** it is not a Claude-door turn. Everything else is `Moment`.
- **Waiting tools, exactly:** `note.save`, `reminder.set`, `watch.add`, `watch.stop`, `shelf.tidy`, `shelf.clear` (spec §8.2). MCP and media tools are always `Moment`.
- **Times:** a moment request lives 2 minutes (`AskDrill.Wait`); a waiting request 24 hours from when it was asked; records show in the page's history 30 days; after that only `{fingerprint, state}` stays, forever.
- **Fingerprint:** lower-case hex SHA-256 over `"v1"`, the tool name, the args in canonical JSON (keys sorted by ordinal, recursively — reuse `McpSchema.Canonical`), the source, the turn id and the request id, joined by `\n`.
- **Nothing is deleted:** expired requests are marked `Expired`, never removed inside the 30 days. «انسي كل شي» shreds the box as it does today.
- **Logs** carry codes only (`tools/ci/test_log_privacy.py`): `approval: ask kind=wait|moment`, `approval: yes late`, `approval: expired`, `approval: dropped dead-turn`, `approval: refused changed`, `approval: to-box`. No tool text, no args, no request id.
- **Her new lines** are Syrian and pass `DialectScore` (the check `PromptAndTemplateTests` already uses).
- **No real-brain eval on CI**, ever. UI stages run only for what changed.
- **`Sahar.Core` stays AOT-clean** (source-generated JSON only).
- **Every test green today stays green.**
- **Version** becomes `0.36.0` in the last task, with honest news in both languages, the same files `0ac179b` touched.

## Review Focus

1. **A «إي» clicked on the card and on the page in the same instant** (two threads: UI and pipe) → the tool runs once; the second click gets "already answered". Pinned in Task 1 (`Answer_TwoThreadsAtOnce_RunsOnce`) and Task 3 (UI).
2. **Her own suggestion, or a Claude-door turn, asking to save a note** → a moment question that dies in 2 minutes, never a 24-hour one. Task 2 (`Kind_SelfOrLinkOrMcp_IsMoment`).
3. **«ذكّرني الساعة 8» asked at 7:50 and approved at 9:10** → «ما عاد إلو معنى», no reminder for tomorrow. Task 2 (`Reminder_AtPassed_Stale`).
4. **A box file that cannot be read** (locked, damaged, a forgotten key) → no request is answerable, nothing runs, her chat keeps working; never a crash. Task 1 (`Book_Unreadable_NothingPendingNothingRuns`).
5. **Sahar restarted with a moment card open** → after the restart that request is `Dropped`, and the old chat line has no live buttons (today's behavior). Task 1 (`Restarted_MomentDropped_WaitStaysPending`).

---

### Task 1: The approval record, its fingerprint and the book (Core)

**Files:**
- Create: `src/Sahar.Core/Mind/Approvals/Approval.cs` (enums, records, the JSON context)
- Create: `src/Sahar.Core/Mind/Approvals/ApprovalPrint.cs`
- Create: `src/Sahar.Core/Mind/Approvals/ApprovalBook.cs`
- Modify: `src/Sahar.Core/Mind/Tools/McpSchema.cs:153` — `Canonical` becomes `internal static`
- Test: `tests/Sahar.Core.Tests/Mind/Approvals/ApprovalBookTests.cs`

**Interfaces:**
- Produces:
  - `enum ApprovalKind { Moment, Wait }`
  - `enum ApprovalState { Pending, Approved, Done, Failed, Refused, Expired, Dropped }` — `Failed` carries `Reason` (`"stale"`, `"failed"`); `Refused` carries `Reason` (`"no"`, `"changed"`, `"guard"`).
  - `sealed record ApprovalTurn(string TurnId, string TurnKind, ActSource Source, bool Tainted, string? Line, bool LinkFromHim)`
  - `sealed record Approval(string Id, string Print, ApprovalKind Kind, ApprovalState State, string Tool, string Args, ApprovalTurn Turn, string Question, DateTimeOffset AskedAt, DateTimeOffset ExpiresAt, DateTimeOffset? AnsweredAt = null, bool InBox = false, DateTimeOffset? NotAfter = null, string? Target = null, string? Reason = null, string? Said = null)` — `Args` is the canonical JSON of the (pinned) args.
  - `static class ApprovalPrint { string Of(string tool, JsonElement args, ActSource source, string turnId, string id); string Canonical(JsonElement args); }`
  - `sealed class ApprovalBook(ISecretBox box, Func<DateTimeOffset> now)` with `const string File = "approvals"`, `static readonly TimeSpan Moment = 2 min, Wait = 24 h, Keep = 30 days`, and:
    - `Approval? Open(ToolCall call, ApprovalKind kind, ApprovalTurn turn, string question, DateTimeOffset? notAfter = null, string? target = null)` — null when the box cannot be written (then the engine asks the old way: see Task 3).
    - `(Approval? Request, bool First) Answer(string id, bool yes)` — under one lock: re-reads, applies expiry, and only a `Pending` request whose `Print` still equals `ApprovalPrint.Of(...)` of its stored fields moves to `Approved`/`Refused`; a mismatch → `Refused` reason `"changed"`, `First=false`.
    - `void Settle(string id, ApprovalState state, string? reason = null, string? said = null)`
    - `void ToBox(string id)`
    - `IReadOnlyList<Approval> Pending()` / `IReadOnlyList<Approval> Recent()` (newest first, 30 days)
    - `void Restarted()` — every `Pending` moment → `Dropped`; every past `ExpiresAt` → `Expired`.
    - `bool Used(string print)`

- [ ] **Step 1: Write the failing tests** (a real `SecretBox` over a temp folder with `TestKeyWrap`, as `ChatStoreTests` does; a settable clock)

```csharp
[Fact] public void Print_SameInputs_Equal()  // Of(t,a,s,turn,id) twice → equal, 64 hex chars
[Fact] public void Print_ArgsOrderDoesNotMatter()  // {"a":1,"b":2} vs {"b":2,"a":1} → equal
[Fact] public void Print_AnyFieldChange_Differs()  // tool, one arg value, source, turn, id: each → differs
[Fact] public void Print_IsVersioned()  // Of(...) == SHA-256 hex of "v1\n<tool>\n<canonical>\n<source>\n<turn>\n<id>"
[Fact] public void Answer_TwiceYes_RunsOnce()  // first → (Approved, First=true); second → First=false, state stays Approved
[Fact] public void Answer_TwoThreadsAtOnce_RunsOnce()  // 2 tasks, Barrier, both Answer(id,true) → exactly one First=true
[Fact] public void Answer_Tampered_RefusedChanged()  // rewrite the stored Args in the box → Answer → Refused, Reason "changed", First=false
[Fact] public void Wait_SurvivesReload_StillPending()  // Open(kind Wait), new ApprovalBook over the same folder → Pending() has it
[Fact] public void Restarted_MomentDropped_WaitStaysPending()
[Fact] public void Wait_After24h_Expired_NotDeleted()  // clock +24h+1s → Pending() empty, Recent() has it with State Expired; Answer → First=false
[Fact] public void Moment_After2Min_Expired()
[Fact] public void UsedPrint_KeptAfterBodyPruned()  // clock +31 days → Recent() lacks it, Used(print) is true
[Fact] public void Book_Unreadable_NothingPendingNothingRuns()  // box whose TryRead returns false / throws → Pending() empty, Answer → (null,false), Open → null; no throw
```

- [ ] **Step 2:** Run `dotnet test tests/Sahar.Core.Tests --filter FullyQualifiedName~ApprovalBookTests`. Expected: FAIL (missing types).
- [ ] **Step 3: Implement** the three files. The book follows `ActionLog`'s shape (one `object` lock, load → change → save, a box that is busy loses nothing it did not read). Ids are `Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16))`. Pruned records live in the same file as a `used` array of prints. Source-generated JSON context `ApprovalJson` (camelCase, string enums, like `ActionLogJson`).
  - `ponytail:` comment on the `used` list: one 64-char print per answered request, forever; move to its own file if it ever passes a few MB.
- [ ] **Step 4:** Run `dotnet test tests/Sahar.Core.Tests`. Expected: all green.
- [ ] **Step 5: Commit** `feat(2ب): the approval record, its fingerprint and the book`.

### Task 2: Which kind, pinning, and the late re-check (Core)

**Files:**
- Modify: `src/Sahar.Core/Mind/Tools/ToolContracts.cs:21` — `ToolSpec` gets `bool Waits = false` (last parameter)
- Modify: `src/Sahar.Core/Mind/Tools/ToolCatalog.cs` — `Waits: true` on exactly the six tools in Global Constraints
- Create: `src/Sahar.Core/Mind/Approvals/ApprovalRules.cs`
- Test: `tests/Sahar.Core.Tests/Mind/Approvals/ApprovalRulesTests.cs`

**Interfaces:**
- Consumes: Task 1's `Approval`, `ApprovalTurn`, `ApprovalKind`.
- Produces (`static class ApprovalRules`):
  - `ApprovalKind KindFor(ToolSpec spec, ActSource source, bool linkTurn)`
  - `(ToolCall Call, DateTimeOffset? NotAfter, string? Target) Pin(ToolCall call, DateTimeOffset now, Func<int, string?> watchIdAt)` — only for `Wait`:
    - `reminder.set` with `inMinutes`: becomes `{"at":"HH:mm","text":…}` for `now + m`; `NotAfter = now + m`.
    - `reminder.set` with `at`: unchanged; `NotAfter` = the next `at` after `now` (today, else tomorrow — what the tool would pick at ask time).
    - `watch.stop`: unchanged; `Target = watchIdAt(n)`.
    - Anything else: unchanged, nulls.
  - `ToolCall? Unpin(Approval a, DateTimeOffset now, Func<string, int?> watchIndexOf)` — null means stale («ما عاد إلو معنى»): `NotAfter` passed, or the watched page is gone (`watchIndexOf(Target)` null); for `watch.stop` it rewrites `n` to the current index.
  - `bool LateOk(IToolRegistry registry, IAutonomyPolicy policy, Approval a, ToolCall call, AutonomyContext now, bool hisTimerRunning)` — builds `GuardInput` from the **stored** `ApprovalTurn` (`LinkTurn: false`, `GateClosedBy: () => null`, `LinkFromHim: _ => a.Turn.LinkFromHim`, `MusicPauseForCall: false`) and today's `now`/`hisTimerRunning`; true unless the verdict is `Refuse`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Waits_ExactlyTheseTools()  // ToolCatalog.Core.Where(t => t.Waits).Select(Name) == the six, set-equal
[Fact] public void Kind_UserWaitingTool_IsWait()
[Fact] public void Kind_SelfOrLinkOrMcp_IsMoment()  // note.save from Self → Moment; from a link turn → Moment; an MCP spec with Waits=false → Moment
[Fact] public void Reminder_InMinutes_FixedAtAsk()  // now 10:00, inMinutes 20 → args at "10:20", no inMinutes; NotAfter 10:20
[Fact] public void Reminder_AtPassed_Stale()  // asked 07:50 at "08:00" → NotAfter 08:00 today; Unpin at 09:10 → null
[Fact] public void Reminder_AtTomorrow_StillGood()  // asked 21:00 at "08:00" → NotAfter tomorrow 08:00; Unpin at 23:00 → the call
[Fact] public void WatchStop_ByStableId_StaleIfGone()  // Pin n=2 → Target "w-b"; Unpin with w-b now at index 1 → n=1; with w-b gone → null
[Fact] public void LateOk_UsesStoredTurnInputs_AskCountsAsPass_RefuseBlocks()  // Ask verdict → true; «محلي فقط»/tool off making it Refuse → false; a tainted stored turn reaches the policy as tainted
```

- [ ] **Step 2:** Run `--filter FullyQualifiedName~ApprovalRulesTests`. Expected: FAIL.
- [ ] **Step 3: Implement** `ApprovalRules` and the flag. `Pin` writes args with `Utf8JsonWriter` (no reflection). `LateOk` calls `Guard.Check` unchanged.
- [ ] **Step 4:** Run `dotnet test tests/Sahar.Core.Tests`. Expected: all green.
- [ ] **Step 5: Commit** `feat(2ب): which requests wait, pinned at ask time, re-checked when late`.

### Task 3: The engine asks through the book

**Files:**
- Create: `src/Sahar.Engine/Mind/MindEngine.Approvals.cs` (partial: `_approvals`, `Open…`, `Answered`, `ToBox`, `RunLate`, `TurnGone`)
- Modify: `src/Sahar.Engine/Mind/MindEngine.Chat.cs` — `HandleCall` (the MCP/media ask at :716–733 and the engine ask at :740–755); `Forget` (:659) calls `TurnGone(id)`; `_approvals` is made where `_log` is made (:108) and again in `MindEngine.Memory.cs:70`
- Modify: `src/Sahar.Engine/Mind/AskDrill.cs` — `Ask(string question, Action<bool> answer, bool link = false, string? key = null, Action? timedOut = null)` and `void Withdraw(string key)`
- Modify: `src/Sahar.Core/Mind/Tools/ToolTemplates.cs` — her new lines
- Test: `tests/Sahar.Core.Tests/Mind/Turn/PromptAndTemplateTests.cs` — the new lines pass `DialectScore`

**Interfaces:**
- Consumes: Task 1 `ApprovalBook`, Task 2 `ApprovalRules`.
- Produces (used by Task 4): `IReadOnlyList<Approval> ApprovalsPending()`, `IReadOnlyList<Approval> ApprovalsRecent()`, `bool AnswerFromBox(string id, bool yes)` on `MindEngine`; constants `ToolTemplates.ToBox`, `ToolTemplates.ToBoxNamed(string what)`, `ToolTemplates.LateDone(string summary, DateTimeOffset askedAt)`, `ToolTemplates.Stale`.
- Behavior, in order:
  1. Verdict Ask → `kind = KindFor(...)`; for `Wait`, `Pin` (watch lookups from `_m.Watches`); `Open(...)`; log `approval: ask kind=…`. If `Open` returns null (box unwritable), ask exactly as today (a moment, in memory). The record stores the turn inputs `HandleCall` already has (`turn.Kind`, `source`, `tainted`, `turn.Line`, `LinkFromHim` for the call's url).
  2. Every answer callback starts with `var (a, first) = _approvals.Answer(id, yes); if (!first) return;`. A `Moment` yes whose turn is gone (`!_turns.ContainsKey(turnId)`) → `Settle(Dropped)`, log `dropped dead-turn`, nothing runs.
  3. `AskDrill` gets `key = approval id`. For a `Wait` request it gets `timedOut`: instead of «لا», `ToBox(id)`, log `to-box`, and `Reply(id, n, false, "in-box", ToolTemplates.ToBox)` so the brain's turn ends with her line.
  4. `TurnGone(turnId)` (from `Forget`): its `Pending` moment requests → `Settle(Dropped)` and `_ask.Withdraw(key)`; its `Pending` wait requests → `ToBox` and `_ask.Withdraw(key)`, plus the short line `ToBoxNamed(...)` in the chat.
  5. `RunLate(a)` (a yes from the box, or a card yes after the turn ended for a `Wait`): `Unpin` (null → `Settle(Failed,"stale")`, line `Stale`); `LateOk` (false → `Settle(Refused,"guard")`); else run the tool, `Append(...AskedYes...)` to `ActionLog`, `Settle(Done|Failed, said: summary)`, and her line `LateDone(summary, askedAt)` through `Chat?.Said` (or `Speech.Say` when there is no chat).
  6. On start, `_approvals.Restarted()`.
- `ponytail:` the newer-ask-replaces case in `ChatHub.Ask` (:421) is left as is: `AskDrill` queues its own asks, so a tool ask is only ever replaced by a non-tool card, and then ends as a timeout (moment: no; wait: to the box).

- [ ] **Step 1: Write the failing test** — `ToolTemplates_ApprovalLines_AreSyrian`: `ToBox`, `ToBoxNamed("الملاحظة")`, `LateDone("حفظت الملاحظة", <15:00>)`, `Stale` each pass `DialectScore` and contain no Latin letters.
- [ ] **Step 2:** Run `--filter FullyQualifiedName~ToolTemplates_ApprovalLines`. Expected: FAIL.
- [ ] **Step 3: Implement** the lines (e.g. «حطّيتها بالصندوق، بعملها لما توافق.», «حطّيت سؤال {what} بالصندوق.», «{summary} — يلي سألتك عنها الساعة {h}.», «ما عاد إلها معنى، فما عملتها.»), then the engine wiring above.
- [ ] **Step 4:** Run `dotnet build Sahar.sln -c Release` and `dotnet test tests/Sahar.Core.Tests`. Expected: build clean (no new warnings), all green.
- [ ] **Step 5: Commit** `feat(2ب): her asks go through the book; a dead turn's yes runs nothing`.

### Task 4: The pipe and the bridge, with the real-click check

**Files:**
- Modify: `src/Sahar.Engine/Mind/MindEngine.Approvals.cs` — `RegisterApprovalCommands()` (called beside `RegisterLogCommands`)
- Create: `src/Sahar.Core/Settings/MindBridges.Approvals.cs` (partial, like `MindBridges.Autonomy.cs`)
- Create: `src/Sahar.Core/Mind/Approvals/ApprovalView.cs` (the list JSON for the page)
- Modify: `src/Sahar.Core/Settings/SettingsBridge.cs:59` — `"approvals"` after `"today"`
- Modify: `src/Sahar.Core/Link/LinkContract.cs:120` — `"approvals"` in `LinkPages.Private`
- Test: `tests/Sahar.Core.Tests/Mind/Approvals/ApprovalViewTests.cs`, and the bridge test beside the other `MindBridges` tests

**Interfaces:**
- Consumes: Task 3's three `MindEngine` members.
- Produces:
  - Pipe `approvals-list` → `json64` of `ApprovalView.Json(pending, recent, tokens)`: `{pending:[{id, tool, question, askedAt, expiresAt, token}], recent:[{tool, question, state, reason, at}], count}`.
  - Pipe `approvals-answer {id, yes, token}` → `ok=true` | `ok=false&why=front|link|token|answered|stale|guard`.
  - Bridge `approvals` (`{}` → the list, `engine:false` when she is off) and `approvals-answer` (`{id, yes, token}`).
- The engine accepts `approvals-answer` only when: the foreground window belongs to a process named `Sahar.Settings` (`Native.GetForegroundWindow` + `GetWindowThreadProcessId`, as `Hands.cs:361` does), **and** no Claude-door turn is running (`_linkTurns.Count == 0`), **and** `token` equals the one-time token made for that id by the last `approvals-list` (consumed on use). In test mode (`TestMode`) the foreground check is skipped; the other two stay.

- [ ] **Step 1: Write the failing tests** — `ApprovalView_Json_HasNoArgs` (the args never leave the engine: the JSON has no `args` key and none of a planted arg's text), `ApprovalView_PendingFirst_RecentNewestFirst`, `LinkPages_ApprovalsIsPrivate`, `Bridge_EngineOff_EmptyAndSaysSo`.
- [ ] **Step 2:** Run them. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run `dotnet test tests/Sahar.Core.Tests` and `python -I -m pytest tools/ci -q`. Expected: green except `test_ui_jobs_get_the_installer`, which fails on `main` too (say so in the ledger).
- [ ] **Step 5: Commit** `feat(2ب): the box over the pipe; only his click in front of him answers`.

### Task 5: The «الصندوق» page

**Files:**
- Create: `src/Sahar.Settings/web/js/pages/approvals.js`
- Create: `src/Sahar.Settings/web/js/strings/approvals.js` (Arabic and English, like `strings/mind-autonomy.js`)
- Modify: `src/Sahar.Settings/web/js/pages/registry.js` — `{ id: 'approvals', group: 2, icon: 'tray', available: true, title: 'pageApprovals', fallback: { ar: 'الصندوق', en: 'Inbox' } }` after `today`
- Modify: the sidebar in `src/Sahar.Settings/web/js/app.js` — a small count beside «الصندوق» from `approvals` → `count` (hidden at 0)

**Interfaces:**
- Consumes: Task 4's bridge `approvals` / `approvals-answer`.
- Layout (spec §8.5 sketch): «ناطرين (n)» with each request's icon (`iconFor` from `today.js`), question, «من …» and «بيخلص بعد …», «إي» and «لأ»; a quiet line «أسئلة الموظفين — بتجي لما يجو الموظفين»; «السجل (آخر 30 يوم)» with state words: انوافق، انرفض، خلص وقتو، انلغى، ما عاد إلو معنى. Same controls and look as `today.js` (`h`, `item`, `meta`, `chip`).
- A click sends `{id, yes, token}`; on `ok:false` the row shows the reason in her words (`answered` → «انجاوب من قبل», `front` → «افتح الصفحة وكبّس من هون», `stale` → «ما عاد إلو معنى»), then the page re-renders.

- [ ] **Step 1: Write the failing test** — `tests/web/approvals-page.test.mjs`, shaped like `tests/web/mind-today.test.mjs`: on the page's pure functions (the tests there have no DOM): `stateWord(tx, e)` gives انوافق / انرفض / خلص وقتو / انلغى / ما عاد إلو معنى for each state and reason, `whyWord(tx, why)` gives the three refusal lines, and `leftText(tx, expiresAt, now)` gives «بيخلص بعد 22 ساعة».
- [ ] **Step 2:** Run it. Expected: FAIL.
- [ ] **Step 3: Implement** the page, strings, registry row and sidebar count.
- [ ] **Step 4:** Run `node --test "tests/web/*.test.mjs"` and `python -I -m pytest tools/ci -q`. Expected: green (same one known failure).
- [ ] **Step 5: Commit** `feat(2ب): «الصندوق» page in settings`.

### Task 6: The UI stage, then 0.36.0

**Files:**
- Modify: `tests/ui/mind-autonomy.ps1` — a new section «2ب: الصندوق»
- Modify: the six version files `0ac179b` touched (`Directory.Build.props`, `README.md`, `packaging/README-test-build.txt`, `packaging/mcpb/manifest.json`, `src/Sahar.Core/CoreInfo.cs`, `tests/Sahar.Core.Tests/SmokeTests.cs`, `tools/ci/test_readme.py`)

- [ ] **Step 1: Write the stage section** (fake brain, ask timeout shortened by the existing test command at `MindEngine.Chat.cs:1011`), each case a `Wait-Until` with a message:
  - «احفظي ملاحظة …» with trust «اسأل» → card → no answer → after the timeout `approvals-list` has it pending and her line says «بالصندوق» → `Restart-With` → still pending → `approvals-answer yes` → the note exists once.
  - Card `ask-yes` and `approvals-answer yes` sent back to back → one note, the second answer `ok=false why=answered`.
  - A moment ask, then a new line, then `ask-yes` on the old card → nothing ran; the request is `Dropped`.
  - A waiting ask, then a new line before the timeout → the request is in `approvals-list` at once and her short line says so.
  - A Claude-door turn running → `approvals-answer` → `ok=false why=link`.
- [ ] **Step 2:** Run the stage on CI with `stages=mind` only (`gh workflow run ui-test.yml -f stages=mind --ref phase2b/approvals`). Expected: green. Never `mind_eval`.
- [ ] **Step 3:** Bump to `0.36.0` with the news in both languages: what the box is, that a waiting question lasts 24 hours, and that a «إي» runs once.
- [ ] **Step 4:** Run `dotnet test tests/Sahar.Core.Tests` and `python -I -m pytest tools/ci -q`. Expected: green (the one known failure).
- [ ] **Step 5: Commit** `chore: 0.36.0, its news`.
