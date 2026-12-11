# Privacy place (hard delete from the archive) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** «امسح نهائياً» on each archive row and «فضّي الأرشيف» on «الخصوصية» really delete, from the settings app only, with a confirmation that names exactly what goes.

**Architecture:** The stores gain purge operations that remove struck/hidden rows and rewrite the encrypted file (approach 1). The settings app purges memories directly (as «رجّعيها» does today) and conversations through a new engine command, which only her settings app with its window in front may call (the approvals box's gate). After a purge the engine logs kind and count and tells the Mind `store-changed`, which now also clears the meaning cache.

**Tech Stack:** C# .NET 10 (Core, Engine, Settings, Mind), plain JS settings pages, PowerShell UI stages, Python CI checks.

**Spec:** `docs/superpowers/specs/2026-12-12-sahar-privacy-place-design.md`

Branch `phase2e/privacy` (from main 8443332). Version 0.41.0.

## Code facts checked against the spec (observation 0026)

- The archive page is «عنك» (`you.js`, `mind-archive` / `mind-restore` in `MindBridges.Memory.cs`); «الخصوصية» is `privacy.js`. Matches the spec.
- «فضّي الأرشيف» per Ahmed's «ب» covers what the archive shows plus what it counts as hidden. The code also holds **samples and listens struck by the cap** (`StruckBy.Days`, `StrikeOldest`), which the archive never shows. **Ruling R1:** they go too, and are counted in the confirmation with the old ones (same kind: «أمثلة كتابة» / «أغاني»). Cost if wrong: struck-by-cap rows he could never see are deleted; nothing visible changes.
- The engine pipe «is open to every process of his» (`ApprovalGate.cs` summary). **Ruling R2:** the new conversation purge command is gated by `ApprovalGate.Why(clientPath, SettingsLauncher.ExePath, clientPid, frontPid, TestMode, _linkTurns.Count > 0, () => true)` — the approvals answer's caller, front and link clauses, no token. Cost if wrong: none for him; another process is refused.
- The Settings app has no log of the memory bridges; the engine writes the log. **Ruling R3:** the bridge tells the engine `privacy-purged` with kind and count; the engine writes the one log line and sends the Mind `store-changed` if it is running.
- Moving «انسي كل شي» to «الخصوصية» moves its UI ids with it; `tests/ui/mind-memory.ps1` (step «انسي كل شي» leaves nothing) navigates there instead.

## Global Constraints

- Spec security clauses, verbatim, each mapped:
  1. «المسح النهائي من الإعدادات بس» → bridges only (Task 2), engine command gated (R2).
  2. «تقدر سحر، أو رسالة، أو ملف، أو صفحة، تطلق مسح نهائي» is forbidden → no Mind tool, no `MindMsg` type, no chat command purges (Task 2 wiring test).
  3. «ينمسح شي حيّ، أو شي ما انذكر بالتأكيد» is forbidden → purge acts only on struck/hidden rows; the counts shown are computed by the same predicate as the purge (Task 1).
  4. «السجل يحمل نص أو عنوان أو اسم» is forbidden → one line `privacy: purge kind=<memory|chat|archive> n=<count>`.
  5. «انسي كل شي» و«امسح كل شي عني» يتغيّر شغلهن is forbidden → their handlers are untouched; only the forget block's place on the page moves.
- Rejected hashes (`StoreData.Rejected`) stay after a purge (spec: my call, approved).
- A purged conversation does not purge memories learned from it.
- «فضّي الأرشيف» also removes old hidden messages inside a live conversation; its newer messages and the conversation stay.
- Confirmation text never says «ما بيضل أثر أبداً»; it says it goes from Sahar and her files and does not come back.
- Every message to Ahmed in Syrian Arabic; UI strings in Syrian Arabic with English twins.
- CI: `gh workflow run ui-test.yml -f stages=jarvis,mind -f mind_eval=no --ref phase2e/privacy`. Never run UI stages locally.

## Review Focus

1. Engine running vs not: a conversation purge while she runs must go through the engine (its window would write its copy back) → `Bridge_PurgeChat_ThroughEngine_OrOnDisk` (Task 2).
2. A store that cannot be read or is locked at purge time: nothing deleted, the page says it failed, not «done» → `Purge_LockedStore_RemovesNothing`, `Bridge_PurgeAll_Failed_SaysFailed` (Tasks 1, 2).
3. The confirmation's counts equal what goes, struck-by-cap rows included → `PurgeArchive_RemovesExactlyWhatPurgeableCounted` (Task 1).
4. A live item or live conversation id given to the single purge: false, nothing changes → `Purge_LiveItem_Refused`, `PurgeChat_Live_Refused` (Task 1).
5. Entry points (observation 0024): the row button sends `mind-purge`; «فضّي الأرشيف» sends `mind-purge-counts` then `mind-purge-all`; the UI stage clicks both and checks the store's row counts dropped (Task 3).

---

### Task 1: The stores purge

**Files:**
- Modify: `src/Sahar.Core/Mind/Memory/MindStore.cs`, `src/Sahar.Core/Mind/Memory/MemoryContracts.cs` (the store interface, if it lists Archive/Restore), `src/Sahar.Core/Chat/ChatStore.cs`, `src/Sahar.Core/Mind/Memory/MemoryMeaning.cs`
- Test: `tests/Sahar.Core.Tests/Mind/Memory/PurgeTests.cs` (new), `tests/Sahar.Core.Tests/Chat/ChatStoreTests.cs`, `tests/Sahar.Core.Tests/Mind/Memory/MemoryMeaningTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record PurgeCounts(int Items, int Samples, int Listens)` (Core, `Sahar.Core.Mind.Memory`)
  - `MindStore.Purge(string id) : bool` — removes one struck profile row or struck memory; false if live, missing or the store refused.
  - `MindStore.Purgeable() : PurgeCounts` and `MindStore.PurgeArchive() : PurgeCounts?` (null = refused, nothing removed). Same predicate: struck profile rows, struck memories, samples where `!Shown(s, cut)`, listens where `!Shown(l, cut)`. `cut` read once per call.
  - `public sealed record ChatPurge(int Chats, int Messages)` (Core, `Sahar.Core.Chat`)
  - `ChatStore.Purge(string id) : bool` — struck conversation only: removed from the index and its file deleted (`box.Delete(FileName(id))`).
  - `ChatStore.Purgeable() : ChatPurge` and `ChatStore.PurgeArchive() : ChatPurge?` — struck conversations, conversations whose every message is past the days (removed + file deleted), and in a conversation with shown messages the messages past the days (file rewritten with the rest). A conversation that does not `Heal` this moment is skipped and not counted. Null when the index cannot be read.
  - `MemoryMeaning.Clear() : void` — empties the vector cache under the lock.

- [ ] **Step 1: Write the failing tests** (`PurgeTests`, in the style of `MindStoreStrikeTests`)
  - `Purge_StruckMemory_GoneFromArchiveAndDisk`: add memory, strike, `Purge(id)` true; `Archive()` empty; `RowCounts().Memories == 0`.
  - `Purge_LiveItem_Refused`: live confirmed item → false; `RowCounts()` unchanged.
  - `Purge_RejectedItem_KeepsTheBlock`: propose X, reject, purge → `Propose(X)` is still refused (the hash block stays).
  - `PurgeArchive_RemovesExactlyWhatPurgeableCounted`: struck profile row + struck memory + chat sample older than 30 days + a sample struck by the cap + listen older than 30 days + one live of each; `Purgeable()` == `new PurgeCounts(2, 2, 1)`; `PurgeArchive()` returns the same; afterwards every live row is still there (`RowCounts` = live counts) and `Purgeable()` == `(0, 0, 0)`.
  - `Purge_LockedStore_RemovesNothing`: store whose key cannot be opened (the way existing tests make `StoreStatus.Locked`) → `Purge` false, `PurgeArchive` null.
  - ChatStoreTests: `PurgeChat_Struck_GoneWithItsFile` (index has no row; `box` has no `chat-<id>`; `Struck()` empty), `PurgeChat_Live_Refused`, `PurgeArchive_OldMessagesInLiveChat_RestStays` (a chat with one message 40 days old and one today: after purge `Load(id)` has the new one, the conversation is still in `List()`, the old message is not in the file even with days raised to 3650), `PurgeArchive_CountsWhatGoes` (`Purgeable()` == `PurgeArchive()` == `new ChatPurge(2, 1)` for one struck + one whole-old + one old message).
  - MemoryMeaningTests: `Clear_EmbedsAgain` — rank once, `Clear()`, rank again → item texts embedded twice.

- [ ] **Step 2: Run them, watch them fail**
  Run: `dotnet test tests/Sahar.Core.Tests -c Debug --nologo --filter "FullyQualifiedName~PurgeTests|FullyQualifiedName~ChatStoreTests|FullyQualifiedName~MemoryMeaningTests"`
  Expected: build errors naming `Purge`, `Purgeable`, `PurgeArchive`, `Clear`.

- [ ] **Step 3: Implement** the Interfaces above. Memory purges go through `Change(...)` (one lock, one rewrite per file: store, style, music). Chat purges use the store's own `Heal`/`Save`/`WriteIndex`/`Try`. No log here.

- [ ] **Step 4: Run them, watch them pass**; then the whole Core suite.
  Run: `dotnet test tests/Sahar.Core.Tests -c Debug --nologo`
  Expected: all pass except the two known CRLF-only local failures (GoldenFile, MeetingTests.EngineWiring), if they appear.

- [ ] **Step 5: Commit** `feat(privacy): the stores purge struck and hidden rows`

### Task 2: From the settings app to the stores (bridges, engine gate, log, Mind)

**Files:**
- Modify: `src/Sahar.Core/Settings/MindBridges.Memory.cs`, `src/Sahar.Engine/Mind/MindEngine.Memory.cs`, `src/Sahar.Engine/Surfaces/ChatHub.cs`, `src/Sahar.Mind/MindHost.cs`
- Test: `tests/Sahar.Core.Tests/Mind/Memory/BridgeTests.cs`

**Interfaces:**
- Consumes: Task 1.
- Produces (bridge types the page sends):
  - `mind-purge` `{item}` — a memory id → `store.Purge`; `"chat:" + id` → engine `chat-purge {item}` when running, else `Chats().Purge(id)`. Reply: the archive (same as `mind-restore`). Fail `not-found`, or `busy` when the engine says `why=link`.
  - `mind-purge-counts` → `{items, chats, messages, samples, songs}` from `Purgeable()` of both stores (chats from the box, as the archive reads them).
  - `mind-purge-all` → memory `PurgeArchive()` then chats (engine `chat-purge {all:"true"}` when running, else `Chats().PurgeArchive()`); reply the same five numbers as done. Fail `failed` when either returned null/refused; what one store already did stays done and is in the reply.
  - After any purge that removed something: engine `privacy-purged {kind, n}` with kind `memory` | `chat` | `archive`.
- Engine:
  - `chat-purge` `{item}` or `{all:"true"}`: first `ApprovalGate.Why(...)` as in R2; refused → `ok=false why=<reason>`, nothing done. Then `ChatHub.Purge(id)` / `ChatHub.PurgeArchive()` (push the window if open, like `Restore`). Reply `ok=true chats=<n> messages=<m>`.
  - `privacy-purged`: kind must be one of the three and n a non-negative int, else `ok=false` and no log; then `Log.Write($"privacy: purge kind={kind} n={n}")` and `SendIfRunning(new MindMsg { T = "store-changed" })`.
- Mind: `case "store-changed"` also calls `_meaning.Clear()`.

- [ ] **Step 1: Write the failing tests** (BridgeTests, FakeEngine as today)
  - `Bridge_PurgeMemory_GoneAndToldOnce`: strike, `mind-purge` → ok; archive empty; `RowCounts` dropped by one; `_engine.Commands` ends with `privacy-purged` with `kind=memory`, `n=1`.
  - `Bridge_PurgeChat_ThroughEngine_OrOnDisk`: engine up → `chat-purge` sent with the id; engine down → the box has no such conversation; a live chat id → `not-found`.
  - `Bridge_PurgeCounts_MatchPurgeAll`: the five numbers of `mind-purge-counts` equal `mind-purge-all`'s reply (engine down).
  - `Bridge_PurgeAll_Failed_SaysFailed`: locked memory store → fail `failed`, no `privacy-purged` sent.
  - `Bridge_PurgeLive_Refused`: a live memory id → `not-found`, nothing told.
  - `Wiring_PurgeOnlyFromSettings` (source-reading, `.Replace("\r\n", "\n")` as in `MemoryExamTests`): in `MindEngine.Memory.cs` the `chat-purge` handler calls `ApprovalGate.Why(` before `Purge`; the log line is exactly `privacy: purge kind={kind} n={n}`; `MindHost.cs` `store-changed` case contains `_meaning.Clear()`; no file under `src/Sahar.Mind` and no `MindMsg` type list contains `purge` (clause 2).

- [ ] **Step 2: Run, watch fail** — `dotnet test tests/Sahar.Core.Tests -c Debug --nologo --filter "FullyQualifiedName~BridgeTests"` → fails on unknown types `mind-purge*`.
- [ ] **Step 3: Implement** the Interfaces above. Reuse `Item`/`Str`/`Archive` helpers and the `RestoreChat` shape.
- [ ] **Step 4: Run, watch pass**; whole Core suite; `dotnet build -c Release --nologo` → 0 errors.
- [ ] **Step 5: Commit** `feat(privacy): purge from the settings app only, logged as kind and count`

### Task 3: The pages, the trial, the version

**Files:**
- Modify: `src/Sahar.Settings/web/js/pages/you.js`, `src/Sahar.Settings/web/js/pages/privacy.js`, `src/Sahar.Settings/web/js/i18n.js` and/or `strings/mind-memory.js` (both languages), `tests/ui/mind-memory.ps1`, version files (`Directory.Build.props`, `README.md` ×3, `packaging/mcpb/manifest.json`, `src/Sahar.Core/CoreInfo.cs`, `tests/Sahar.Core.Tests/SmokeTests.cs`, `tools/ci/test_readme.py`, `packaging/README-test-build.txt`)

**Interfaces:** Consumes Task 2's bridge types.

- [ ] **Step 1: Write the failing checks**
  - `SmokeTests.CoreInfo_Version_Is_0_41_0`; `test_readme.py`: `test_the_version_is_0_41_0_everywhere`, `test_the_readme_says_what_is_new_in_0_41_0_honestly` (the 0.40 test's needles trimmed to its headers, as last time).
  - `tests/ui/mind-memory.ps1`, new step before «انسي كل شي» leaves nothing: `mind (memory): «امسح نهائياً» and «فضّي الأرشيف» really delete, from the settings page`. Reject one proposal (archive gets a row) → on «عنك» click `#you-purge-<id>` then `#you-purge-yes` → the row is gone and `debug-mind-count` profile dropped by one; then on «الخصوصية» click `#purge-all-ask` → `#purge-all-counts` shows the numbers → `#purge-all-yes` → `#purge-all-status` says done; `Mind-Log`/engine log has `privacy: purge kind=archive`. The existing forget step does `SNav 'privacy'` before `#forget-ask` and `SNav 'you'` before its page checks.
- [ ] **Step 2: Run the Core/Python checks, watch fail** — `dotnet test tests/Sahar.Core.Tests -c Debug --nologo --filter "FullyQualifiedName~SmokeTests"`; `python -I -m unittest discover -s tools/ci -p 'test_readme.py'`.
- [ ] **Step 3: Implement**
  - «عنك»: each archive row gets a danger ghost `امسح نهائياً` (`#you-purge-<id>`) beside «رجّعيها»; it opens «أكيد؟» in place (`#you-purge-yes`, `#you-purge-no`) with the text: «رح امسحها من عندي ومن ملفاتي، وما بترجع.» Then `mind-purge`; `busy` → «مشغولة هلق، جرّب بعد شوي.»
  - «الخصوصية»: section «المسح النهائي» holding, in order: «فضّي الأرشيف» (`#purge-all-ask`; its «أكيد؟» lists only the non-zero kinds from `mind-purge-counts` in `#purge-all-counts`, e.g. «٣ ذكريات ومعلومات، محادثتين، ٥ رسائل قديمة، ٤ أمثلة من كتابتك، أغنيتين», then the same sentence about not coming back; with all zero the button says «الأرشيف فاضي» and is disabled), the forget block moved from «عنك» unchanged (same ids and strings), and «امسح كل شي عني» unchanged. Status in `#purge-all-status`: done with the numbers, or «ما قدرت امسح هلق» on fail.
  - Strings in both languages; numbers through the page's `num()`/`shown()` digits rule.
  - Version 0.41.0 everywhere; «شو الجديد بـ 0.41.0» (Arabic) and «What's new in 0.41.0» (English) above the 0.40 sections, saying honestly: deleted from her and her files, does not come back; nothing live is deleted directly.
- [ ] **Step 4: Run** the Core suite, `python -I -m unittest discover -s tools/ci -p 'test_*.py'` (known local CRLF failure: test_installer), Release build; push and run CI `ui-test.yml -f stages=jarvis,mind -f mind_eval=no --ref phase2e/privacy` → green.
- [ ] **Step 5: Commit** `feat(privacy): «امسح نهائياً» and «فضّي الأرشيف» on the pages; 0.41.0`
