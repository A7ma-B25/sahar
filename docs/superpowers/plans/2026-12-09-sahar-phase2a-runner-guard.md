# Sahar rework — Phase 2أ: one runner, the general task, the guard in Core (version 0.34)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The guard (allow / ask / refuse for every tool call) leaves `MindEngine.Chat.cs` for `Sahar.Core` with unit tests. Her background work (chat turns, the diary, study, «ادخلي أعمق», research) runs through one runner over one general task record. Bugs 3 and 4 have their Skip removed and pass. Sahar behaves exactly as before.

**Architecture:** This is a pure move and a re-hosting, so nothing she does changes.
- **The guard.** The composition in `HandleCall` (`MindEngine.Chat.cs:668–770`, steps Validate → class change → Decide → link → outside → gate → his timer) becomes `Guard.Check` in `Sahar.Core`. It runs over a plain input record. The engine still collects the Windows state (idle, battery, camera, prayer, menu…) and still shows the question (`AskDrill`). It only hands the state in as data.
- **The runner.** `TaskRunner` in `Sahar.Core` owns the lanes. Each lane keeps today's slot and today's capacity:
  - `turn` takes chat, life and study, one at a time, with today's replace rule;
  - `dig` takes «ادخلي أعمق», one at a time;
  - `research` takes the Hermes jobs, one at a time.
- **What the runner does.** It starts, cancels and stops work, and a stop cascades to child tasks.
- **What stays where it is.** `JobRunner`, `LifeRunner`, `StudyRunner` and `FindHost` stay as the workers under it (spec §5.2: «البحث موظف تحتها»).

**Tech Stack:** C# .NET 10, xUnit v3 (`tests/Sahar.Core.Tests`), the PowerShell UI stages on CI (`ui-test.yml`).

**Spec:** `docs/superpowers/specs/2026-12-06-sahar-rework-design.md`:
- §5.2: the guard row and the four runners row;
- §6.6: the general task and the one runner;
- §7: bugs 3 and 4, «فحوصاتهن بتنكتب هلق، ولازم تضل ناجحة عالمشغّل الجديد»;
- §3.3: the `PRODUCT.md` line, which is changed only on his word;
- §14 row 2أ: done when every old test is green and the bug 3 and 4 tests pass on the new runner.

Also `docs/superpowers/specs/2026-12-08-sahar-2j-smart-brain-design.md` §4: 2ج builds on the guard after it moves.

## Global Constraints

- **Branch and merging.**
  - Branch `phase2a/runner` is cut from `main` after phase 1 is merged on his word.
  - If phase 1 is not merged yet, cut it from `phase1/bugs` and rebase after the merge.
  - Nothing reaches `main` without his «إي». No publish, no tag, never `--force`.
- **No behavior change** (spec §14 2أ: «بلا تغيير بتصرّف سحر»). The following stay byte for byte:
  - every reply text, question text and reason string (`"link"`, `"outside"`, `"gate:"+closedBy`, `"his-timer"`, `"trust-ask"`, `"invalid"`, `"unavailable"`);
  - every log line;
  - every timeout (turns `3 min + eval + load`, reflect/dig `10 min`, life `10 min`, study `2 h`);
  - every "busy" answer.
- **Tests.** Every test that is green today stays green without being edited. A test may be edited only if it named a type that moved, and then only the name changes.
- **`Sahar.Core` stays `net10.0` and AOT-compatible.** The new Core code references nothing from Windows or the engine.
- **The task store.** It is encrypted (`ISecretBox`, prefix `task-`). Only research tasks are kept on disk; turn, dig, life and study tasks live in memory, as today.
- **Old job records.** They are indexed into tasks and never deleted or rewritten (spec §6.6: «سجلات الشغل القديمة بتنتقل للشكل الجديد بلا حذف»).
- **Logs** carry codes, counts and ms only (`tools/ci/test_log_privacy.py`). The task id may appear; a goal or text may not.
- **Version.** `Directory.Build.props` `<Version>` and `packaging/mcpb/manifest.json` `"version"` become `0.34.0` in the last task.
- **`PRODUCT.md` line** (spec §3.3): he gave his word on 08/12 («وسحر هي الباب الاساسي»), and the plan was approved («موافق»). It is changed in Task 7.

## Rulings made while writing this plan

Each ruling gives the decision, the reason, and what it costs if wrong.

1. **Lanes mirror today's slots** (turn, dig, research) instead of one local-brain lane.
   - *Why:* §6.6 «العقل المحلي وحدة بالبداية» while §14 says no behavior change; today a dig can run beside a turn.
   - *Cost if wrong:* merging dig into turn later is a one-line lane change.
2. **Only research tasks are persisted.**
   - *Why:* today only research survives a restart (`JobLedger` plus `ResumeAsync`); writing an encrypted record on every chat turn would add disk work to every reply.
   - *Cost if wrong:* other roles can be persisted later by changing `TaskStore.Kept(role)`.
3. **StudyHost's own background loops are not runner tasks in 2أ.** These are `_reading`, and `_fetching` for the index.
   - *Why:* they are not one of the four slots; a study run itself does go through the `turn` lane.
   - *Cost if wrong:* they get moved in 2ب.
4. **Bug 4 covers the day key only.**
   - The day key becomes: Groq counts by UTC day, like OpenRouter.
   - *Why:* the skipped test pins only that. The count resetting on restart (diagnosis "finding F") is a separate change, and goes to him as its own item.
   - *Cost if wrong:* the count may still reset after a restart until that item is done.

## Review Focus

1. **A chat arriving while the diary or a study runs.** Expected: same as today. His chat, voice or draft line cancels a running life or study turn and starts; a second chat while a chat runs answers "busy". Pinned by `TaskRunnerTests.Turn_ChatReplacesLife_ChatWhileChatIsBusy` (Task 4).
2. **«وقّف» on a research job that has a follow-up («ابحثي أعمق»).** Expected: the child stops too, and no question for the stopped job waits for him. Pinned by `TaskRunnerTests.Stop_StopsTheChildren` (Task 4) and `JobRunnerTests.Stop_ThenFinish_StillStops` (Task 5).
3. **Sahar restarts with a research job running, and old job records from 0.27–0.33 are on disk.** Expected: every old job shows up as a task with the same id and the same state, nothing is deleted, and the running job resumes as today. Pinned by `TaskStoreTests.FromJobs_IndexesEveryJob_DeletesNothing` (Task 3).
4. **A tool call from her own initiative while the moment is wrong (prayer, a call starting, his timer).** Expected: the same verdict and reason as before the move. Pinned by the table rows in `GuardTests` (Task 2).
5. **A Claude-link turn or an outside turn asks for an MCP or act tool.** Expected: MCP is refused; act is asked (link) or allowed only from the outside set (outside). Pinned by `GuardTests.LinkAndOutside` (Task 2).

---

### Task 1: Bug 4, Groq's day is the UTC day

**Files:**
- Modify: `src/Sahar.Core/Mind/Online/OnlineState.cs:34–37`
- Test: `tests/Sahar.Core.Tests/Mind/Online/OnlineStateTests.cs:27` (remove the Skip only)

- [ ] **Step 1:** Remove `Skip = "phase 2أ: bug 4"` from `Groq_UsageKeptAcrossLocalMidnight_SameUtcDay`. Run `dotnet test tests/Sahar.Core.Tests --filter FullyQualifiedName~OnlineStateTests`. Expected: FAIL. The recorded failure is: expected (100, 1000), got (0, null).
- [ ] **Step 2:** Change `DayOf(string provider)` so that `ProviderProfiles.GroqId` uses the UTC day, like `OpenRouterId`. Update the summary line to: "OpenRouter's and Groq's daily counters reset at midnight UTC; the others follow his day."
- [ ] **Step 3:** Run the same filter. Expected: PASS, with every other `OnlineStateTests` test still green.
- [ ] **Step 4:** Commit with the message `fix(online): Groq's daily count follows the UTC day (bug 4)`.

### Task 2: The guard in Core

**Files:**
- Create: `src/Sahar.Core/Mind/Autonomy/Guard.cs`
- Test: `tests/Sahar.Core.Tests/Mind/Autonomy/GuardTests.cs`

**Interfaces:**
- Consumes the existing types:
  - `ToolRegistry.Validate(ToolCall)`, `ToolRegistry.ClassOf(ToolCall)` and `ToolRegistry.Announced`;
  - `IAutonomyPolicy.Decide(ToolSpec, ToolCall, ActionClass, ActSource, AutonomyContext)` and `AutonomyPolicy.AsksOverHisTimer(string, ActSource)`;
  - `HandsRules.FromHim(...)`, `LinkTurns.Decide(Verdict, bool, ToolSource)` and `OutsideDoor.Guard(string, Verdict)`.
- Produces:
```csharp
public sealed record GuardInput(
    string TurnKind, ActSource Source, bool Tainted, bool LinkTurn, string? Line,
    AutonomyContext Context, bool HisTimerRunning, bool MusicPauseForCall,
    Func<string?> GateClosedBy,          // asked only when today's code asks it (Self, not refused, not the call pause)
    Func<string, bool> LinkFromHim);     // HandsRules.FromHim for web.open / watch.add, today's arguments
public sealed record GuardResult(Verdict Verdict, string? Reason, string? PointTo, ToolSpec? Spec, ActionClass Class, string? Error);
public static class Guard
{
    public static bool TurnRefuses(string? turnKind);                       // no turn, "draft" or "find"
    public static GuardResult Check(ToolRegistry registry, IAutonomyPolicy policy, ToolCall call, GuardInput input);
}
```
`Error` is `"invalid"` or `"unavailable"`. It is set when `Validate` fails, and then `Verdict` is `Refuse`.

- [ ] **Step 1: Write the table test.**
  - Add `GuardTests.Check_Table`, one row per path, each asserting `(Verdict, Reason, Error)`:
    - an invalid call → `Refuse, null, "invalid"`;
    - an unknown or unannounced tool → `"unavailable"`;
    - `web.open` to a link that did not come from him → class B, then the policy's answer;
    - a link turn with an MCP tool → `Refuse, "link"`;
    - a link turn with an act tool → `Ask, "link"`;
    - an outside turn with a tool outside `OutsideDoor.Tools` → `Refuse, "outside"`, with `PointTo = NeedsYou`;
    - a Self call with the gate closed by `"prayer"` → `Refuse, "gate:prayer"`;
    - a Self music pause while the gate is closed → not refused by the gate;
    - his timer running with `AsksOverHisTimer` true → `Ask, "his-timer"`;
    - a plain User act → `Act`.
  - Add `GuardTests.LinkAndOutside` for Review Focus 5.
  - Add `GuardTests.GateAskedOnlyWhenNeeded`: the `GateClosedBy` func is never called for a User call or for a refused call.
  - Add `GuardTests.TurnRefuses`: `null`, `"draft"` and `"find"` → true; `"chat"` → false.
- [ ] **Step 2:** Run `dotnet test tests/Sahar.Core.Tests --filter FullyQualifiedName~GuardTests`. Expected: build FAIL, because `Guard` is not defined.
- [ ] **Step 3: Implement `Guard`.** Copy steps 4–11 of `HandleCall` (`MindEngine.Chat.cs:679–713`) in the same order, with the same strings. Each engine read becomes a `GuardInput` field. Nothing else changes.
- [ ] **Step 4:** Run the filter. Expected: PASS. Then run the whole suite `dotnet test tests/Sahar.Core.Tests`. Expected: everything green.
- [ ] **Step 5:** Commit with the message `refactor(autonomy): the guard's composition as a pure Core function with its table (2أ)`.

### Task 3: The general task and its store

**Files:**
- Create: `src/Sahar.Core/Tasks/SaharTask.cs`, `src/Sahar.Core/Tasks/TaskStore.cs`
- Test: `tests/Sahar.Core.Tests/Tasks/TaskStoreTests.cs`

**Interfaces:**
- Consumes: `ISecretBox`, `JobLedger.All()`, `Job`, `JobState`, `JobBrain`.
- Produces:
```csharp
public enum TaskRole { Chat, Life, Study, Dig, Research }          // stored as a number: a new one goes last
public enum TaskState { Waiting, Running, Done, Failed, Stopped }
public enum TaskBrain { Local, Online, Hermes, None }
public sealed record SaharTask(string Id, string? ParentId, TaskRole Role, TaskState State, TaskBrain Brain,
    DateTimeOffset Created, DateTimeOffset? Due, string? Source = null, string? Error = null);
public sealed class TaskStore(ISecretBox box)
{
    public const string Prefix = "task-";
    public static bool Kept(TaskRole role) => role == TaskRole.Research;
    public void Save(SaharTask t);            // no-op for roles that are not kept
    public SaharTask? Get(string id);
    public IReadOnlyList<SaharTask> All();
    public int FromJobs(JobLedger jobs);       // indexes jobs that have no task yet; returns how many; never writes a job
    public static TaskState StateOf(JobState s); // Queued, PausedQuota → Waiting; Running, Verifying → Running;
                                                // Ready, Decided → Done; Failed → Failed; Stopped → Stopped
}
```
`ParentId` for a research task is the parent job's id. Today that link is implied by `SessionId` (follow-ups share their parent's session): the job that first used a session is the parent.

- [ ] **Step 1: Write the tests.**
  - `Save_Get_RoundTrip_Research`.
  - `Save_ChatIsNotWritten`: the box stays empty.
  - `FromJobs_IndexesEveryJob_DeletesNothing`:
    - 3 jobs, including a follow-up sharing a session;
    - each becomes a task with the same id and the mapped state, and the follow-up's parent is the first job;
    - every `job-` entry's bytes are unchanged;
    - a second call returns 0.
  - `StateOf_EveryJobState`: one row per `JobState`.
- [ ] **Step 2:** Run with `--filter FullyQualifiedName~TaskStoreTests`. Expected: build FAIL.
- [ ] **Step 3:** Implement. Serialise through a source-generated JSON context, as `JobLedger` does.
- [ ] **Step 4:** Run. Expected: PASS.
- [ ] **Step 5:** Commit with the message `feat(tasks): the general task and its encrypted store, old jobs indexed (2أ)`.

### Task 4: The one runner

**Files:**
- Create: `src/Sahar.Core/Tasks/TaskRunner.cs`
- Test: `tests/Sahar.Core.Tests/Tasks/TaskRunnerTests.cs`

**Interfaces:**
- Consumes: `TaskStore`, `SaharTask`.
- Produces:
```csharp
public sealed record Lane(string Name, int Capacity);
public sealed class TaskRunner(TaskStore store, Func<DateTimeOffset> now, Action<string> log)
{
    public static readonly Lane Turn = new("turn", 1), Dig = new("dig", 1), Research = new("research", 1);
    /// Starts work in a lane. Full lane: each running task there is offered to replaces(running);
    /// true → it is cancelled and the new one starts; false for any → null (the caller answers "busy").
    public SaharTask? Start(Lane lane, TaskRole role, TaskBrain brain, Func<CancellationToken, Task> work,
        CancellationToken outer, TimeSpan? timeout = null, string? id = null, string? parentId = null,
        string? source = null, DateTimeOffset? due = null, Func<SaharTask, bool>? replaces = null, Action? onStop = null);
    public bool Cancel(string id);          // today's "cancel": cancels this task only
    public bool Stop(string id);            // «وقّف»: this task and every descendant; calls each one's onStop; false if unknown
    public SaharTask? Get(string id);
    public IReadOnlyList<SaharTask> Running(Lane lane);
    public void Moved(string id, TaskState state, string? error = null);   // a worker reports its own state (research)
}
public static class TurnLane
{
    /// MindHost.cs:248 today, unchanged: his chat/voice/draft replaces a running turn that is not his chat,
    /// or any running turn when the new one is a find.
    public static bool Replaces(string newSource, string? newOp, string? runningSource);
}
```
- When a task's work ends, its state becomes `Done`.
- If the work throws, the state becomes `Failed` with the exception's type name.
- If it is cancelled, the state becomes `Stopped`.
- Each change goes through `store.Save`, which writes nothing for roles that are not kept.

- [ ] **Step 1: Write the tests.**
  - `Turn_ChatReplacesLife_ChatWhileChatIsBusy` (Review Focus 1):
    - a running Life task is cancelled when a chat starts with `TurnLane.Replaces`;
    - a second chat while a chat runs gets `null`.
  - `TurnLane_Replaces_Table`: the rows of `MindHost.cs:248` (chat over life, chat over chat, find over chat, reflect over chat, voice over study).
  - `Dig_BesideTurn`: one turn and one dig run together.
  - `Stop_StopsTheChildren`: a parent research task with a child. `Stop(parent)` cancels both, calls both `onStop`, and both end `Stopped`.
  - `Cancel_OnlyThatTask`.
  - `Timeout_CancelsTheWork`, using a fake clock-free short timeout.
  - `Failed_RecordsTheTypeName_NotTheMessage`.
  - `Logs_IdsAndCodesOnly`: no source text or goal appears in a log line.
- [ ] **Step 2:** Run with `--filter FullyQualifiedName~TaskRunnerTests`. Expected: build FAIL.
- [ ] **Step 3: Implement.**
  - A lock guards a `Dictionary<string, (SaharTask, CancellationTokenSource, Action?)>`.
  - The work runs on `Task.Run` with a CTS linked to `outer`, plus `CancelAfter(timeout)` when a timeout is given.
  - `ponytail: one lock for every lane; per-lane locks if a lane ever gets busy.`
- [ ] **Step 4:** Run. Expected: PASS. Then run the whole suite.
- [ ] **Step 5:** Commit with the message `feat(tasks): one runner with today's lanes and stop that reaches the children (2أ)`.

### Task 5: Bug 3, a stop is never overwritten

**Files:**
- Modify: `src/Sahar.Core/Jobs/JobRunner.cs:212–216` (`Finish`)
- Test: `tests/Sahar.Core.Tests/Jobs/JobRunnerTests.cs:464` (remove the Skip only)

- [ ] **Step 1:** Remove `Skip = "phase 2أ: bug 3"` from `Stop_ThenFinish_StillStops`. Run with `--filter FullyQualifiedName~JobRunnerTests`. Expected: FAIL. The recorded failure is: expected Stopped, got Failed.
- [ ] **Step 2:** In `Finish(id)`, leave a pending `_ask` of `(id, Kind.Stop)` as it is. A stop asked first wins.
- [ ] **Step 3:** Run. Expected: PASS, and `Stop_DuringFinishRun_StopsTheFinishRun` stays green.
- [ ] **Step 4:** Commit with the message `fix(jobs): a pending stop is not overwritten by finish (bug 3)`.

### Task 6: Wire the hosts through the runner

**Files:**
- Modify: `src/Sahar.Mind/MindHost.cs`:
  - the `_turn` and `_dig` fields (33, 35);
  - `StartTurn` (238–330);
  - `StartLife` (426–457);
  - the `cancel` cases (173–174, 231);
  - construction near line 60.
- Modify: `src/Sahar.Mind/Hermes/ResearchHost.cs`:
  - construction (82);
  - `PumpAsync` (563–584);
  - the `stop` case (234);
  - `Dispose` (620).
- Modify: `src/Sahar.Engine/Mind/MindEngine.Chat.cs` `HandleCall` (668–770), so that it calls `Guard`.

**Interfaces:**
- Consumes `Guard.TurnRefuses`, `Guard.Check` and `GuardInput` (Task 2), `TaskStore` (Task 3), and `TaskRunner`, `TurnLane` and the lanes (Task 4).
- `MindHost` makes one `TaskStore` over its personal box and one `TaskRunner`, and passes the runner to `ResearchHost`.
- At start it calls `store.FromJobs(ledger)` once.

- [ ] **Step 1: The engine.**
  - `HandleCall` keeps the turn lookup and the find routing, then calls `Guard.TurnRefuses` and `Guard.Check`.
  - It builds `GuardInput` from today's reads: `Context(turn.Kind) with {...}`, `_gate.Check(GateInputs()).ClosedBy` inside the func, `_tools.HisTimerRunning`, and `_cameraSince` for the call pause.
  - The rest of the method (acting on the verdict, `AskDrill`, `_selfAsks`, `_trustAsked`) stays as it is.
  - Run `dotnet build src/Sahar.Engine`. Expected: success.
- [ ] **Step 2: Turns and digs.**
  - `StartTurn` starts through `runner.Start(TaskRunner.Turn or TaskRunner.Dig, ...)`.
  - It uses `replaces: r => TurnLane.Replaces(source, turn.Op, r.Source)` and today's exact timeouts.
  - When `Start` returns null, it sends today's `error busy`.
  - `cancel` maps to `runner.Cancel(id)`.
  - `StartLife` uses the turn lane, with today's study and life timeouts.
  - The `_turn` and `_dig` fields go; `() => _turn is not null` becomes `() => runner.Running(TaskRunner.Turn).Count > 0`.
- [ ] **Step 3: Research.**
  - `PumpAsync` starts each job through `runner.Start(TaskRunner.Research, TaskRole.Research, brain, ct => jobs.RunAsync(id, ct), ..., id: job.Id, parentId: …, onStop: () => jobs.Stop(job.Id))`.
  - JobRunner's `changed` callback also calls `runner.Moved(job.Id, TaskStore.StateOf(job.State))`.
  - The `stop` case calls `runner.Stop(id)`.
- [ ] **Step 4:** Run `dotnet build` for `src/Sahar.Mind` and `src/Sahar.Engine`, then `dotnet test tests/Sahar.Core.Tests`. Expected: both builds succeed and every test is green.
- [ ] **Step 5:** Commit with the message `refactor: chat, diary, study, dig and research run through one runner; the engine asks the Core guard (2أ)`.

### Task 7: Version, the full check, and the identity line

**Files:**
- Modify: `Directory.Build.props`, `packaging/mcpb/manifest.json`, `PRODUCT.md` (on his word only)

- [ ] **Step 1:** Set the version to `0.34.0` in both files.
- [ ] **Step 2:** Run `dotnet test tests/Sahar.Core.Tests -c Release` and `node --test "tests/web/*.test.mjs"`. Expected: all green.
- [ ] **Step 3:** Push, then run CI: `build.yml`, and `ui-test.yml` with `stages=all`. Every UI stage must pass, because the guard and the runner touch chat, journal, life, jarvis and find. Read every failed stage's log before deciding anything.
- [ ] **Step 4: The identity line (his word already given, 08/12: «وسحر هي الباب الاساسي»).** Change `PRODUCT.md`'s «سحر هي الواجهة» to «سحر هي الباب الأساسي، والمقر هو العالم يلي بيصير فيه الشغل». Commit with the message `docs(product): Sahar is the main door; the HQ is where the work happens (his word)`.
- [ ] **Step 5:** Commit with the message `chore: 0.34.0 (2أ)`. Offer him the installer download, giving its name, source and size; install only on his «إي».
- [ ] **Step 6: Full experience on his laptop.** Cover:
  - a chat;
  - a chat during the diary;
  - «ابحثي أعمق», then «وقّف»;
  - a tool from her own initiative during prayer;
  - a Claude-link try.

  Compare each with 0.33: the same answers and the same questions. Report in one message.
