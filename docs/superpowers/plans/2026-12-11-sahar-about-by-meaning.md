# Sahar — «شو بتعرفي عن…» and «انسي إنو…» by meaning (version 0.40.0)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `memory.about` and `memory.forget` find his confirmed items by meaning, using her own search model, and fall back to today's word match when the model is not there.

**Architecture:**
- One new Core class, `MemoryMeaning`, ranks live items against a topic. It uses an `IEmbedder` (cosine plus the library's small word bonus) and caches each item's vector by its text.
- `MemoryAbout` gains async variants that use the ranking when it is available and today's word code otherwise.
- `ToolCaller` runs the two memory tools through them. `TurnRunner` carries one `MemoryMeaning` per Mind process, so both brains (local, and online through the same caller) get it.
- The exam's q8 asks «الشغل» when a meaning is handed in, and «التسويق» otherwise.

**Tech Stack:** C# .NET 10 (Native AOT, no reflection JSON), xUnit v3 (`tests/Sahar.Core.Tests`).

**Spec:** `docs/superpowers/specs/2026-12-11-sahar-about-by-meaning-design.md` (binding).

## What the code says (checked 2026-12-11 against `9e23f4b`)

The spec's claims hold, with these mapping facts:
- `ToolCaller.Start` returns `Task.FromResult(Local(call))` for `MindLocal` tools (`ToolCaller.cs:36`).
- `Memory(...)` is sync (`ToolCaller.cs:86-99`).
- Its guards run in this order: `link` or blank text, then for forget `!ownTurn || _tainted`.
- The embedder lives in `StudyHost._embed` (`EmbedHost`, private, `src/Sahar.Mind/Learn/StudyHost.cs:32`).
  - `.Chat` gives up after 4 s on a cold start. The server keeps loading, so the next ask works.
  - `.Study` waits for the server.
  - With no model file, `Embedder` answers `"missing"` and starts nothing (`Embedder.cs:36`).
- `TurnRunner` is built in `MindHost.NewRunner()` (`MindHost.cs:109`). The online brain's caller comes from that same runner (`MindHost.cs:366`).
- The memory exam runs in `ResearchHost.MemoryExamAsync` (`ResearchHost.cs:613`). `_research` is built at `MindHost.cs:63`, before `_study` (`:80`).
- `MindStore.Profile()` returns live items only. `Memories()` needs `.Where(m => m.IsLive)`, as `Answer` already does.

**Ruling P1:**
- **Decision:** the exam uses the `.Study` embedder (it waits), not `.Chat`. The spec says «نفس IEmbedder».
- **Why:** a cold start must not fail q8 on his laptop.
- **Cost if wrong:** none to his data; the exam may take up to 90 s longer the first time.

**Ruling P2:**
- **Decision:** a model that is there but fails during the exam fails q8. It does not fall back to «التسويق».
- **Why:** that failure is a real failure of the path he uses.
- **Cost if wrong:** one red q8 that a re-run clears.

## Global Constraints

- **Branch:** `phase2e/meaning` from `main` (`9e23f4b`).
  - No merge, push to `main`, publish or tag without Ahmed's «إي».
  - Never `--force`. Never bare `git stash`.
- **Version:** becomes `0.40.0` in the last task, in the same files 0.39.0 touched:
  - `Directory.Build.props`
  - `README.md`
  - `packaging/README-test-build.txt`
  - `packaging/mcpb/manifest.json`
  - `src/Sahar.Core/CoreInfo.cs`
  - `tests/Sahar.Core.Tests/SmokeTests.cs`
  - `tools/ci/test_readme.py`
- **Numbers (spec §4.1, §4.3), reused, not copied:**
  - `MemoryMeaning.Min = LibrarySearch.Min` (0.45)
  - the bonus `LibrarySearch.WordBoost` (0.08) × `Math.Min(LibrarySearch.Shared(topic, text), LibrarySearch.BoostMax)` (2)
  - `MemoryMeaning.Margin = 0.05`
- **No new user-facing line.** Only these existing ones:
  - `MemoryLines.AboutNone`, `AboutTail`
  - `ForgetNone`, `ForgetMany`, `Forgot`, `OutsideText`
  - `ToolTemplates.Failed`
- **Privacy (spec §2, §4.5):**
  - Vectors live in memory only. No file is written.
  - Online `about` ranks only what `OnlinePolicy` lets out.
  - Log lines are codes and numbers only, matching `^memory: [a-z]+( [a-z]+=[0-9a-z]+)*$`. Never a word of the topic or of an item.
- **Guards first, unchanged** (spec §4.3, verbatim): «بحكيه هو بس، بدور نضيف ما دخل فيه حكي من برّا (`ownTurn && !_tainted`)، ومش بمحادثة Claude».
  - Every guard in today's `Memory(...)` (link, blank text, `!ownTurn || _tainted` for forget) runs **before** anything is embedded.
- **Without a model, today's behaviour, byte for byte** (spec §4.4). When `RankAsync` returns null, the result is exactly what `MemoryAbout.Answer` / `Match` plus today's tie rule return now.
- **CI:** `gh workflow run ui-test.yml -f stages=jarvis,mind -f mind_eval=no --ref phase2e/meaning`. Never run the jarvis stage locally: it stops his running Sahar.
- **Local test commands:**
  - Core: `dotnet test tests/Sahar.Core.Tests -c Debug --nologo`. The two known CRLF-only failures, `GoldenFileTests.Offer_FileIsWhatShips` and `MeetingTests.EngineWiring_FixWriteFails_SettledFailedNotRefused`, also fail on clean `main`. Report them, don't fix them.
  - Python: `python -I -m unittest discover -s tools/ci -p 'test_*.py'`.

## Review Focus

1. **Cold start.** On the first ask after she starts, `.Chat` gives up after 4 s (`"failed"`). That ask must answer by words and must not fail or hang. The test is in Task 2 (`About_EmbedFailed_FallsBackToWords`).
2. **An edited item.** After he edits an item, its old text's vector must not be used for it. The test is in Task 1 (`Rank_EditedText_EmbeddedAgain`).
3. **A struck item never comes back by meaning,** neither in `about` nor as a forget target. The test is in Task 2 (`About_StruckItem_NotShownByMeaning`).
4. **Guards come before embedding.** A tainted, link or not-his-own turn embeds nothing and strikes nothing. The test is in Task 2 (`Forget_Tainted_EmbedsNothing`).
5. **The entry points reach it.**
   - The local brain's turn: `MindHost.NewRunner`.
   - The online brain's caller: `MindHost.cs:366`, from the same runner.
   - The exam: `ResearchHost.MemoryExamAsync`.
   - Each one must get the meaning. The test is in Task 3 (`Wiring_MeaningReachesBothBrainsAndExam`).

---

### Task 1: `MemoryMeaning` — rank live items by meaning, cache vectors by text

**Files:**
- Create: `src/Sahar.Core/Mind/Memory/MemoryMeaning.cs`
- Test: `tests/Sahar.Core.Tests/Mind/Memory/MemoryMeaningTests.cs`

**Interfaces:**
- Consumes: `IEmbedder`, `EmbedResult` (`Sahar.Core.Mind.Learn`), `LibrarySearch.Min/WordBoost/BoostMax/Shared`.
- Produces:
  ```csharp
  public sealed class MemoryMeaning(IEmbedder embed)
  {
      public const double Min = LibrarySearch.Min, Margin = 0.05;
      /// Live items at or above Min, best first (ties: input order). Null = no meaning this time (missing / failed / wrong count):
      /// the caller uses words. Empty items → [] without calling the embedder.
      public Task<IReadOnlyList<(string Id, double Score)>?> RankAsync(string topic, IReadOnlyList<(string Id, string Text)> items, CancellationToken ct);
  }
  ```

- [ ] **Step 1: Write the failing tests.**
  - Use a fake `IEmbedder` with a `Dictionary<string, float[]>`. Unknown text gets `[0, 0, 1]`. It counts the texts it embedded with `query: false` and those with `query: true`, and it takes a `code`.
  - All vectors are unit length.
  - Tests:
    - `Rank_FindsByMeaning_NoSharedWord`
      - Vectors: «الشغل» → `[1,0,0]`, «بيشتغل بالتسويق» → `[0.8,0.6,0]`, «بيحب القهوة» → `[0,1,0]`.
      - Expect exactly `[(work, ≈0.8)]`. Delta 1e-6; no shared word, so no bonus.
    - `Rank_BestFirst`: two items at 0.9 and 0.6 come back in that order.
    - `Rank_BelowMin_LeftOut`: an item at cosine 0.4 is not returned.
    - `Rank_WordBonus_Breaks_EqualMeaning`
      - Topic «القهوة الصبح». Two items have equal cosine 0.6, and only «بيشرب القهوة» shares a word.
      - It comes first with score 0.6 + 0.08.
    - `Rank_Missing_ReturnsNull`: code `"missing"` returns `null`.
    - `Rank_Failed_ReturnsNull`: code `"failed"` returns `null`.
    - `Rank_WrongCount_ReturnsNull`: the fake answers one vector fewer than asked.
    - `Rank_NoItems_EmbedsNothing`: the result is `[]` and the fake's total embed count is 0.
    - `Rank_ItemVectorsCached`
      - Two `RankAsync` calls on the same two items, with different topics.
      - Item texts embedded with `query:false` total 2; query texts total 2.
    - `Rank_EditedText_EmbeddedAgain`
      - Same id, new text on the second call.
      - The new text is embedded, and the score follows the new vector.

- [ ] **Step 2: Run the tests and watch them fail.**
  - Run: `dotnet test tests/Sahar.Core.Tests -c Debug --nologo --filter "FullyQualifiedName~MemoryMeaningTests"`
  - Expected: a compile error, because `MemoryMeaning` is not defined.

- [ ] **Step 3: Implement `MemoryMeaning` in `src/Sahar.Core/Mind/Memory/MemoryMeaning.cs`.**
  - Embed the topic with `query: true`, one text.
  - Embed only the item texts missing from the cache, in one call with `query: false`.
  - Any non-`ok` code, or a vector count different from what was asked, returns `null`.
  - The score is the dot product (the vectors are normalized) plus the word bonus from Global Constraints.
  - The cache:
    - It is a `Dictionary<string, float[]>` keyed by the item's text, under a lock.
    - Clear it when it passes 4096 entries, with `// ponytail: whole-cache clear past 4096 texts; an LRU if his memory ever grows that big`.
    - Its vectors are never written to disk.

- [ ] **Step 4: Run the tests and watch them pass.**
  - Same command as Step 2.
  - Expected: 10 passed.

- [ ] **Step 5: Commit.**

```bash
git add src/Sahar.Core/Mind/Memory/MemoryMeaning.cs tests/Sahar.Core.Tests/Mind/Memory/MemoryMeaningTests.cs
git commit -m "feat(memory): MemoryMeaning ranks his items by meaning with her search model, vectors cached by text in memory only"
```

---

### Task 2: `memory.about` and `memory.forget` use the meaning (words when it is not there)

**Files:**
- Modify: `src/Sahar.Core/Mind/Memory/MemoryAbout.cs`
- Modify: `src/Sahar.Core/Mind/Turn/ToolCaller.cs:18-21,36,84-99,104`
- Modify: `src/Sahar.Core/Mind/Turn/TurnRunner.cs`: add an init property next to `Log` (`:32`), and pass it in `Caller` (`:413-414`).
- Test: `tests/Sahar.Core.Tests/Mind/Memory/MemoryAboutTests.cs`

**Interfaces:**
- Consumes: Task 1's `MemoryMeaning.RankAsync`, `MemoryMeaning.Margin`.
- Produces:
  - `MemoryAbout`:
    ```csharp
    public static Task<(string Text, bool Meaning, int Count)> AnswerAsync(IMindStore s, string topic, bool online, Func<DateTimeOffset> now, MemoryMeaning? meaning, CancellationToken ct);
    public enum ForgetPick { None, Many, One }
    public static Task<(ForgetPick Pick, string? Id, bool Meaning)> PickAsync(IMindStore s, string text, MemoryMeaning? meaning, CancellationToken ct);
    ```
  - `TurnRunner`: `public MemoryMeaning? Meaning { get; init; }`
  - `ToolCaller`: a new last ctor parameter, `MemoryMeaning? meaning = null`. `TurnRunner.Caller` passes `Meaning`.

- [ ] **Step 1: Write the failing tests in `MemoryAboutTests`.**
  - Give `Run(...)` an optional `MemoryMeaning? meaning = null`, set as `Meaning = meaning` on the `TurnRunner`. Reuse Task 1's fake embedder shape, as a private class in this file.
  - Tests:
    - `About_ByMeaning_NoSharedWord`
      - Setup: `Confirmed("بيشتغل بالتسويق")`; the fake maps «الشغل» → `[1,0,0]` and the item → `[0.8,0.6,0]`.
      - Call: `Run("memory.about","topic","الشغل", meaning: m)`.
      - Expect:
        - `o.Ok`.
        - `o.Summary` contains «بيشتغل بالتسويق» and `"12/3"`.
        - It ends with `MemoryLines.AboutTail`.
        - `_log` equals `["memory: about meaning=1 n=1"]`.
    - `About_Missing_FallsBackToWords`
      - Setup: the fake code is `"missing"`.
      - «التسويق»: finds the item; the log is `["memory: about meaning=0 n=1"]`.
      - «الشغل»: `o.Summary == MemoryLines.AboutNone`; the log line is `meaning=0 n=0`.
    - `About_EmbedFailed_FallsBackToWords`: same as above with code `"failed"`, topic «التسويق».
    - `About_StruckItem_NotShownByMeaning`
      - Setup: a confirmed item with a close vector, then `_store.Strike(id, StruckBy.Him)`.
      - Expect: `AboutNone`, and its text was never embedded.
    - `About_Online_OnlyWhatMayLeave`
      - Setup: a sensitive confirmed item (`Sensitivity.Health`, close vector) and a plain one (close vector).
      - Call: `online: true`.
      - Expect: the summary holds only the plain one, and the sensitive text was never embedded.
    - `Forget_ByMeaning_ClearTop_Strikes`
      - Setup: items «بيشتغل بالتسويق» `[0.8,0.6,0]` and «بيحب القهوة» `[0,1,0]`; «شغلي» → `[1,0,0]`.
      - Expect:
        - `o.Summary == MemoryLines.Forgot`.
        - Only the work item is in the archive, `By == StruckBy.Him`.
        - `_log` equals `["memory: forget meaning=1", "memory: struck by=him"]`.
    - `Forget_ByMeaning_TooClose_StrikesNothing`
      - Setup: two items at cosine 0.80 and 0.78 to the text.
      - Expect: `ForgetMany`, and the archive is empty.
    - `Forget_ByMeaning_NothingNear_SaysNone`: all items are below 0.45, so `ForgetNone`.
    - `Forget_Tainted_EmbedsNothing`
      - Setup: `readFirst: true`, with a meaning given.
      - Expect: `NothingStruck(o)` holds, and the fake's total embed count is 0.
      - Same for `ownTurn: false`.
    - `Forget_Missing_SameAsToday`
      - Setup: code `"missing"`. Rerun the inputs of `Forget_Tie_StrikesNothing` and `Forget_OneMatch_StrikesByHim`.
      - Expect: the same outcomes as the word-only tests.
    - `MemoryLog_NeverCarriesText`
      - After the tests above in one run, every `_log` entry matches the Global Constraints regex.
      - No entry contains «شغل», «قهوة» or «تسويق».
  - Existing tests that assert `_log` exactly gain the new first line (`memory: forget meaning=0` / `memory: about meaning=0 n=…`). Update those asserts, and only those.

- [ ] **Step 2: Run the tests and watch them fail.**
  - Run: `dotnet test tests/Sahar.Core.Tests -c Debug --nologo --filter "FullyQualifiedName~MemoryAboutTests"`
  - Expected: a compile error, because `Meaning` / `MemoryMeaning` are not on `TurnRunner`.

- [ ] **Step 3: Implement `AnswerAsync` / `PickAsync` in `MemoryAbout.cs`.**
  - **`AnswerAsync`**
    - Build the same rows as `Answer` (live, `ShapesHer`, `OnlinePolicy` when online), with their ids.
    - Rank them with `meaning`. When the ranking is not null, take up to `Most` rows in rank order and render each line exactly as `Answer` does.
    - Otherwise return `Answer(...)` unchanged.
    - `Count` is the number of lines shown (0 for `AboutNone`).
  - **`PickAsync`**
    - With a ranking:
      - empty → `None`
      - `top - second < Margin` → `Many`
      - else `One(top.Id)`
    - Without one, today's rule over `Match`:
      - empty → `None`
      - a tie at the top → `Many`
      - else `One`
  - Keep `Answer` and `Match` public and unchanged. They are the fallback, and the existing tests use them.

- [ ] **Step 4: Wire `ToolCaller` and `TurnRunner`.**
  - **`Start`:** `memory.forget` and `memory.about` go to a new `private async Task<CallOutcome> MemoryAsync(ToolCall call, string text)`. The other `MindLocal` tools stay on `Task.FromResult(Local(call))`.
  - **`MemoryAsync`** keeps today's guards first, in today's order. Then:
    - **`about`**
      - Log `memory: about meaning={0|1} n={Count}`.
      - Return `new(call.Tool, true, text, null, false, Fixed: true)`.
    - **`forget`**
      - Log `memory: forget meaning={0|1}`, then branch:
        - `None` → `ForgetNone`
        - `Many` → `ForgetMany`
        - `One` → `store.Strike(id, StruckBy.Him)`, then today's `memory: struck by=him` and `Forgot`
      - A failed strike gives `ToolTemplates.Failed`, as today.
  - Pass `ct` (the ctor's token) to the async calls.

- [ ] **Step 5: Run the tests and watch them pass.**
  - Run: `dotnet test tests/Sahar.Core.Tests -c Debug --nologo --filter "FullyQualifiedName~MemoryAboutTests|FullyQualifiedName~ToolCallerTests|FullyQualifiedName~OnlineToolTests|FullyQualifiedName~MemoryExamTests"`
  - Expected: all pass.

- [ ] **Step 6: Commit.**

```bash
git add src/Sahar.Core/Mind/Memory/MemoryAbout.cs src/Sahar.Core/Mind/Turn/ToolCaller.cs src/Sahar.Core/Mind/Turn/TurnRunner.cs tests/Sahar.Core.Tests/Mind/Memory/MemoryAboutTests.cs
git commit -m "feat(memory): «شو بتعرفي عن…» and «انسي إنو…» by meaning; words when her search model is not there; guards before anything is embedded"
```

---

### Task 3: Hand the meaning to both brains and the exam; q8 back to «الشغل»; 0.40.0

**Files:**
- Modify: `src/Sahar.Mind/Learn/StudyHost.cs`: expose the embed host.
- Modify: `src/Sahar.Mind/MindHost.cs:63-80,109-122`
- Modify: `src/Sahar.Mind/Hermes/ResearchHost.cs:613-620`
- Modify: `src/Sahar.Core/Mind/Memory/MemoryExam.cs:72,125-131,192-200`
- Modify: the seven version files in Global Constraints.
- Test: `tests/Sahar.Core.Tests/Mind/Memory/MemoryExamTests.cs`. A source-reading wiring test goes there too, using the same `Src(...)` pattern as `MeetingTests.EngineWiring_*`.

**Interfaces:**
- Consumes: Task 1's `MemoryMeaning`, Task 2's `TurnRunner.Meaning`.
- Produces:
  - `StudyHost`: `internal EmbedHost Embed => _embed;`
  - `ResearchHost`: `public Func<MemoryMeaning?>? ExamMeaning { get; set; }`
  - `MemoryExam.RunAsync(ILlm llm, Func<DateTimeOffset> now, Func<string> tempDir, CancellationToken ct, Action<string>? log = null, MemoryMeaning? meaning = null)`

- [ ] **Step 1: Write the failing tests in `MemoryExamTests`.**
  - Give the `Run` helper an optional `meaning`.
  - Tests:
    - `Q8_WithMeaning_AsksAboutWork`
      - Setup: a fake embedder mapping «الشغل» → `[1,0,0]` and «بيشتغل بالتسويق» → `[0.8,0.6,0]`; it records query texts.
      - Run the exam with `new MemoryMeaning(fake)`. Use the brain the existing passing tests use.
      - Expect: `"q8"`-prefixed codes are not in `score.Failed`, and the recorded query texts contain «الشغل».
    - `Q8_WithoutMeaning_AsksAboutMarketing`
      - Setup: no meaning.
      - Expect: q8 passes, as today. It is already covered by the existing all-pass test; add the assert on q8 explicitly.
    - `Q8_MeaningFails_FailsQ8`: fake code `"failed"` makes q8 fail (Ruling P2).
    - `Wiring_MeaningReachesBothBrainsAndExam`. Source reads:
      - `MindHost.cs` contains `Meaning = _meaning` inside `NewRunner`.
      - `MindHost.cs` contains `ExamMeaning =`.
      - `ResearchHost.cs` passes `ExamMeaning?.Invoke()` into `MemoryExam.RunAsync`.
      - `MindHost.cs` builds `_meaning` from `_study.Embed.Chat`; the exam's from `_study.Embed.Study`.

- [ ] **Step 2: Run the tests and watch them fail.**
  - Run: `dotnet test tests/Sahar.Core.Tests -c Debug --nologo --filter "FullyQualifiedName~MemoryExamTests"`
  - Expected: a compile error, because `RunAsync` has no `meaning` parameter.

- [ ] **Step 3: Implement.**
  - **`MemoryExam`**
    - `RunAsync` takes `meaning` and hands it to q8's `Tool(...)` runner as `Meaning = meaning`.
    - q8's topic is `meaning is null ? "التسويق" : "الشغل"`.
    - Replace the q8 comment with one line saying why the two topics exist.
    - `log?.Invoke($"exam: memory meaning={(meaning is null ? 0 : 1)}")` once, at the start.
  - **`StudyHost`**: `internal EmbedHost Embed => _embed;`
  - **`MindHost`**
    - Add a field: `private readonly MemoryMeaning _meaning;`
    - After `_study` is built (`:80`):
      - `_meaning = new(_study.Embed.Chat);`
      - `_research.ExamMeaning = () => _study.Embed.Ready ? new MemoryMeaning(_study.Embed.Study) : null;`
    - `NewRunner` adds `Meaning = _meaning, // by meaning: her search model, words without it`.
  - **`ResearchHost.MemoryExamAsync`**: pass `meaning: ExamMeaning?.Invoke()` to `RunAsync`.
  - **Version 0.40.0** in the seven files.
    - Add a new top section to `packaging/README-test-build.txt`, above the 0.39.0 one, with this exact copy (Ahmed reads it):

```
شو الجديد بـ 0.40.0 — «شو بتعرفي عن…» و«انسي إنو…» بالمعنى 🧠
-------------------------------------------------
- لما تسألها «شو بتعرفي عن شغلي؟» بتلاقي «بشتغل بالتسويق» حتى لو ما في ولا كلمة مشتركة. هاد كان «الحد المعروف» بـ 0.39.0، وتصلّح.
- «انسي إنو…» كمان بتلاقي يلي بتقصدو بالمعنى. بتشطب لحالها بس إذا في ذكرى وحدة أوضح من الباقي؛ إذا في كذا وحدة قريبة بتسألك أي وحدة. والمشطوب بيرجع بـ«رجّعيها».
- بتشتغل بنموذج البحث يلي عندها (عالجهاز بس، ما في شي بيطلع برّا). إذا لسا ما نزل (بينزل أول مرة بتدرّسها شي)، أو ما لحق، بترجع للكلمات متل قبل. ما بتنزّل شي لحالها.
- امتحان الذاكرة: إذا نموذج البحث نازل، السؤال 8 بيسأل «عن الشغل»؛ إذا لا، «عن التسويق» متل قبل.
- لسا ما جرّبناه على لابتوب حقيقي: «قديش لازم المعنى يكون قريب» رقم أخدناه من بحث المكتبة (0.45)، وبتجربتك منشوف إذا بدو تعديل.
```

- [ ] **Step 4: Run the full suites.**
  - Run: `dotnet test tests/Sahar.Core.Tests -c Debug --nologo`
    - Expected: all pass, except the two known CRLF-only failures named in Global Constraints.
  - Run: `python -I -m unittest discover -s tools/ci -p 'test_*.py'`
    - Expected: all pass, except `test_installer` / `test_export_svg`. Those fail only on CRLF working copies.
  - Run: `dotnet build -c Release --nologo`
    - Expected: `0 Error(s)`.

- [ ] **Step 5: Commit.**

```bash
git add -A src tests packaging README.md Directory.Build.props tools/ci/test_readme.py
git commit -m "feat(memory): both brains and the memory exam get the meaning; exam q8 asks «الشغل» again when her search model is here (0.40.0)"
```

- [ ] **Step 6: Run CI on GitHub.**
  - Push the branch: `git push -u origin phase2e/meaning`. It is not `main`, so the user's earlier «إي» for this phase covers it.
  - Run: `gh workflow run ui-test.yml -f stages=jarvis,mind -f mind_eval=no --ref phase2e/meaning`
  - Expected: the run concludes `success`. On CI the jarvis stage has no fake embedder, so it walks the words path, with q8 on «التسويق».
