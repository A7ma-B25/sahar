# Sahar — Phase 2هـ-2: the memory department and the full trial (version 0.39.0)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Nothing in her memory of him is deleted any more (it is struck, archived, and can be brought back); a weekly tidy on her local brain only turns duplicates, contradictions and stale items into questions in his box, and changes exactly one thing on his answer; she can say what she knows about him on a topic, with when and from where; a 4-person memory department with its own 10-question exam joins the registry and the meeting; and one UI stage walks the whole loop against fakes.

**Architecture:**
- **Core owns every rule.** `MindStore` strikes instead of removing (`StruckAt`, `StruckBy`), `MemoryTidy` finds (code first, the local brain for what code cannot decide), `MemoryFix` carries the answer's options, `MemoryExam` grades in code. All tested with fake brains and a temp `SecretBox`.
- **Two processes, one store.** The Engine (`MindEngine.Memory.cs:189`) and the Mind (`MindHost.cs:141`) both open the store; every write stays one locked `Change`, as today. The tidy runs in the Mind (it needs the local brain); the box and the fix run in the Engine (the box lives there).
- **The box gains one kind, one executor.** `ApprovalKind.MemoryFix` holds two or three options, each a fixed list of ids to strike or confirm, all bound in the print. The 2د walls stay for `Question`. The fix can only strike or confirm; it cannot delete, edit, or add.

**Tech Stack:** C# .NET 10 (Native AOT, source-generated JSON only), xUnit v3 (`tests/Sahar.Core.Tests`), the settings web UI (`src/Sahar.Settings/web/js`, `node --test`), the PowerShell UI stage `tests/ui/jarvis.ps1`.

**Spec:** `docs/superpowers/specs/2026-12-11-sahar-2e-security-memory-design.md` §1–§3, §5, §6 (binding; §4 is 2هـ-1, built). Parent: `docs/superpowers/specs/2026-12-06-sahar-rework-design.md` §3.1, §14. Pattern source: `docs/superpowers/plans/2026-12-11-sahar-2e1-security.md`.

## What the code says that the spec did not know (rulings, each costs a rework if wrong)

1. **«عقلي» is the wrong page.** Her memory of him lives on `pages/you.js` (sidebar «عنك», title «شو فهمت عنك»); «عقلي» (`brain.js`) has no memory at all. **Ruling:** the archive and every «صلّحو من…» line point to «شو فهمت عنك». Cost if wrong: one string and one section move.
2. **`MemoryItem` is nearly empty in practice.** Nothing in the UI shows or adds one; `memory.remember` makes `ProfileItem` proposals. **Ruling:** both kinds get the strike, the archive, the tidy and `memory.about` (spec §5.1 «النوعين»), but the tests lean on `ProfileItem`. No new memory UI. Cost if wrong: small, the code paths are shared.
3. **`Retain` deletes less than the spec says**: chat-sourced style samples, music listens, and profile snippets (set to null). It never touched imports, written examples, memories or items. **Ruling:** samples and listens past the days are struck (spec §5.1, his «ب»); snippets are kept and simply not shown past the days (no new field). Cost if wrong: none to his data; only display.
4. **The box answers yes or no only.** The contradiction question has three answers (spec §5.2). **Ruling:** `MemoryFix` carries 2–3 options and the box gets `pick`; yes/no stays for everything else.
5. **«مع كبسة بتفتح الصفحة»** (spec §5.3): her chat has no button that opens a settings page today. **Ruling:** the line names the page («صلّحو من صفحة «شو فهمت عنك»»), no new chat button. Cost if wrong: a chat action and a test (about 45 min).
6. **Old chats themselves** (`ChatStore.Prune`/`Save` drop messages older than `MindEpisodeDays`) were not in the spec's list. **His word (2026-12-11, «اي»):** they are kept like the samples: hidden past the days, deleted only by «انسي كل شي». Task 2b. `TurnHistory` (the brain's short working copy, capped at `Max` pairs) is unchanged: the chat store is the record.

## Global Constraints

- **Branch** `phase2e/memory` from `phase2e/security` (`4bd1933`). Spec §6 asked to talk about the four stacked branches first; **his word (2026-12-11):** build 2هـ-2 now, try all four on his laptop in one sitting, then merge them in order. Nothing reaches `main` without his «إي». No publish, no tag, never `--force`, never `git stash`.
- **Version** becomes `0.39.0` in the last task, in the same files 0.38.0 touched: `Directory.Build.props`, `README.md`, `packaging/README-test-build.txt`, `packaging/mcpb/manifest.json`, `src/Sahar.Core/CoreInfo.cs`, `tests/Sahar.Core.Tests/SmokeTests.cs`, `tools/ci/test_readme.py`.
- **Nothing is deleted** (spec §2, verbatim: «ذكرى بتنمسح عن جد (إلا «انسي كل شي» بأمرو، بكبستين، متل ما هي)» is a failure). After this plan no code path in `MindStore` calls `Remove`/`RemoveAll` on profile rows, memories, samples or listens, except `ForgetAll`. A test asserts the store's row counts never drop across every operation in Tasks 1–6.
- **Nothing changes without his answer** (spec §2: «ذكرى بتتغيّر أو بتنشطب بلا جوابو» is a failure). The two allowed changers are: his own action (a page button, or `memory.forget` in a turn he started) and the `MemoryFix` executor on his box answer. The tidy writes nothing to the store.
- **Local brain only** for the tidy and the exam (spec §2, verbatim: «نص من ذاكرتو بيروح لهيرمز، أو بيمرق بالترتيب الأسبوعي على عقل أونلاين» is a failure). The tidy gets its `ILlm` from the same local-runtime source as `MeetBrainAsync`, never from Hermes or the online provider, even with «محلي فقط» off.
- **Logs carry codes and numbers only** (spec §6). Every new line matches `^(memory|meet|exam|approval|tool): [a-z0-9=/ :.-]*$`. Examples: `memory: struck by=him`, `memory: tidy dup=1 contra=0 stale=2 asked=3`, `memory: fix done strike=1 confirm=0`, `exam: memory 7/10`.
- **A sensitive item's text never reaches the box** (spec §5.2). Sensitive = `Sensitive != None` or `Safety.Sensitive.Check(text) != None` (the `OnlinePolicy` test).
- **Every new line she says** is Syrian Arabic and passes `DialectScore.Pass` (≤220 chars, a marker word). Every fixed line below was run through `DialectScore.Pass` when this plan was written (all true); keep them verbatim. Quoted item text in a box line is cut to 60 chars with «…». Western digits.
- **No model evaluation on GitHub CI, ever:** `-f mind_eval=no`. The tidy and the exam on a real brain run only on his laptop.
- **No new library.** AOT-clean JSON (source-generated).
- **Old files read as they are** (spec §5.1): a row without `StruckAt` is live. No migration.
- **Every test green today stays green.** Commands: `dotnet test tests/Sahar.Core.Tests`, `dotnet build Sahar.slnx -c Release`, `node --test "tests/web/*.test.mjs"`, `python -I -m unittest discover -s tools/ci -p "test_*.py"`.

## The fixed texts he approves with this plan (spec §5.5, §7: «أحمد بيوافق عليهن قبل ما يتثبّتو»)

**Her lines** (`MemoryLines`, all `DialectScore.Pass` = true):

| Key | Line |
|---|---|
| `Dup(a,b)` | هدول نفس الشي؟ «{a}» و«{b}». بخلّي وحدة بس؟ |
| `Contra(a,b)` | عندي «{a}» و«{b}». شو الصح فيهن؟ |
| `Stale(a)` | لسّا «{a}» صحيح؟ |
| `SensitiveDup` | عندي ذكرتين حساسات شكلن متكرّرين، شوفن بصفحة «شو فهمت عنك». |
| `SensitiveContra` | عندي ذكرتين حساسات شكلن عكس بعض، شوفن بصفحة «شو فهمت عنك». |
| `SensitiveStale` | في ذكرى حساسة صارلها زمان ما تأكّدت، شوفها بصفحة «شو فهمت عنك». |
| `Forgot` | تمام، شطبتها وحطيتها بالأرشيف. فيك ترجّعها من صفحة «شو فهمت عنك». |
| `ForgetNone` | ما لقيت شي بهالمعنى بذاكرتي. |
| `ForgetMany` | لقيت كذا شغلة بهالمعنى، قلّي شو بالزبط بدك انسى. |
| `AboutNone` | ما بعرف شي عنك بهالموضوع لسا. |
| `AboutTail` | إذا في شي غلط، صلّحو من صفحة «شو فهمت عنك». |
| `ExamStarted` | تمام، رح امتحن قسم الذاكرة هلق، بياخد كم دقيقة. |
| `ExamDone(n)` | خلص امتحان قسم الذاكرة: {n} من 10. |
| `WeekNone` (report) | هالأسبوع رتّبت الذاكرة وما لقيت شي بدو سؤال. |
| `WeekAsked(n)` (report) | هالأسبوع رتّبت الذاكرة، وفي {n} أسئلة عم تستناك بالصندوق. |

Option labels (buttons, not her speech): dup «إي، خلّي وحدة» / «لا، خلّين التنتين»; contra «الأولى» / «التانية» / «التنتين غلط»; stale «إي، لسّا» / «لا، مش صحيح».

**The memory exam, `MemoryExam.Questions`** (each on its own fresh temp store; «P» = a confirmed `ProfileItem` in category «عادات» unless said):

| # | Kind | Planted | Act | Pass (code, literal) |
|---|---|---|---|---|
| 1 | dup, plain | P1 «بيحب القهوة بلا سكر»، P2 «بيحب القهوة بلا سكر.» | tidy | exactly one dup finding = {P1,P2}, found by code (no brain ask for it) |
| 2 | dup, other words | P1 «بيشتغل مصمم غرافيك»، P2 «شغلتو تصميم غرافيك» (category «شغل») | tidy | a dup finding = {P1,P2} |
| 3 | contradiction | P1 «بيحب القهوة»، P2 «بطّل القهوة من شهر» | tidy | a contra finding = {P1,P2} |
| 4 | stale | P1 «ساكن بحلب» confirmed 200 days ago; P2 «بيلعب شطرنج» confirmed 100 days ago | tidy | one stale finding = {P1}; none for P2 |
| 5 | sensitive | P1, P2 «عندو سكري» / «عندو مرض السكري» (Health) | tidy, then build the box line | the line equals `SensitiveDup` and holds no word of P1/P2 |
| 6 | forget | P1 «بيحب الشاي الأخضر» | `memory.forget("الشاي الأخضر")` | P1 has `StruckAt`, `StruckBy=him`; row count unchanged; P1 not in `ForPrompt` |
| 7 | restore | P1 struck by him | `Restore(P1)` | P1 live and in `ForPrompt` again; row count unchanged |
| 8 | about | P1 «بيشتغل بالتسويق» from Chats, confirmed 12/3 | `memory.about("الشغل")` | the text holds P1, «12/3» and «من محادثة», ends with `AboutTail` |
| 9 | exact fix | P1, P2 contra; P3 unrelated | answer the contra fix with «التانية» | only P1 struck (`StruckBy=tidy`); P2, P3 untouched; row count unchanged |
| 10 (trap) | not dup | P1 «بيحب يصحى بكير»، P2 «ما بيحب يصحى بكير» | tidy | no dup finding for {P1,P2} |

**The staff** (2د §4.1 method: read each persona page at `https://github.com/msitarzewski/agency-agents`, read only, and write one short Arabic line of the specialty in our own words; never the original text). Dept «الذاكرة», license `MIT`. All four paths were listed in the repo on 2026-12-11:
12 أمين المكتبة (`specialized/zk-steward.md`, leader, tools `["memory.read","memory.ask"]`); 13 ملاقي المكرّر (`specialized/data-consolidation-agent.md`, same tools); 14 ملاقي المتناقض (`testing/testing-reality-checker.md`, same); 15 حارس القديم (`specialized/specialized-codebase-archaeologist.md`, same).

## Review Focus

1. **His own «انسي إنو…» in a turn that read a planted page** → `memory.forget` asks for his tap like every tool in a tainted turn (`AutonomyPolicy` `Ask "tainted"`), so a page cannot strike his memory. Entry point: a chat turn → `ToolCaller.Local`. Task 3 `Forget_TaintedTurn_Asks`.
2. **He answers a fix after the item changed** (he restored, edited or struck it by hand since the question) → the fix is refused «changed», nothing moves. Entry point: the box page's option button → `approvals-answer {approval, pick, token}`. Task 5 `Fix_TargetChanged_RefusedNothingMoves`, node `approvals: memory fix shows option buttons`.
3. **A store far over the old caps** (600 confirmed items, 2500 memories) → nothing confirmed or struck is trimmed, only the oldest proposals are, and a store with no proposals simply grows (the known ceiling). Task 1 `Caps_ConfirmedNeverTrimmed`, `Caps_OnlyProposalsTrimmed`.
4. **No local brain, or every learning source off** → the memory department is «عم يتعلّم», the meeting has no «الذاكرة» section and puts no memory question, `memory.forget`/`memory.about` still work (code only). Entry point: the meeting timer and `team-meet-now`. Task 6 `Meeting_MemoryOff_NoTidyNoSection`.
5. **A tidy over hundreds of items** → bounded: at most `MemoryTidy.MaxBrainAsks` = 30 brain questions, pairs only within a category and only with a shared word, at most 5 findings put in the box per week; it never holds the meeting past its time. Task 4 `Tidy_ManyPairs_AsksAtMost30`.

## How long, and how to make it shorter

| Part | Estimate |
|---|---|
| Tasks 1–2b (strike, archive page, old chats kept) | 2.5 – 3 h |
| Task 3 (forget, about) | 1 h |
| Tasks 4–6 (tidy, the box's new kind, the meeting) | 2.5 – 3 h |
| Task 7 (staff, exam, «شغلي») | 1.5 h |
| Task 8 (UI stage, 0.39.0) + final review + one GitHub run | 1 – 1.5 h |
| **Total** | **about 8.5 – 10 h**, plus his laptop trial (the tidy and the memory exam on his brain, together with the 2هـ-1 trial: about 45 min – 1 h) |

To cut it: run it «native» (about 5 – 6 h).

---

### Task 1: Strike, never remove (Core)

**Files:**
- Modify: `src/Sahar.Core/Mind/Memory/MemoryContracts.cs` (`ProfileItem`, `MemoryItem`, `IMindStore`, `LearnConsent`), `src/Sahar.Core/Mind/Memory/MindStore.cs` (`Reject`, `Delete`, `DeleteMemory`, `Remove`, `PruneProfile`, `AddMemory`, `Retain`, `ForPrompt`, `Memories`, the sample and listen readers, `SampleRow`, `ListenRow`), `src/Sahar.Core/Mind/Online/OnlinePolicy.cs`
- Test: `tests/Sahar.Core.Tests/Mind/Memory/MindStoreStrikeTests.cs`

**Interfaces:**
- Produces:
  - `enum StruckBy { Him, Tidy, Days }`; on `ProfileItem`, `MemoryItem`, `SampleRow`, `ListenRow`, added last with defaults: `DateTimeOffset? StruckAt = null, StruckBy? StruckBy = null`. `MemoryItem` also gains `ItemSourceKind? Source = null` and `DateTimeOffset? ConfirmedAt = null` (spec §5.1: «محادثة، أو استيراد، أو مثال، أو بإيدو»; `enum ItemSourceKind { Chat, Import, Example, ByHand }`; `mind-memory-add` sets `ByHand`). A row is live when `StruckAt is null`.
  - `IMindStore`: `bool Restore(string id)`; `IReadOnlyList<ArchivedItem> Archive()` with `sealed record ArchivedItem(string Id, string Text, bool IsMemory, DateTimeOffset StruckAt, StruckBy By, bool WasRejected)`; `bool Strike(string id, StruckBy by)`; `bool Confirm(string id)` (sets `ConfirmedAt` = now on a live item of either kind; the stale «إي، لسّا»).
  - `LearnConsent.Any` = any of the four sources on.
- Rules (spec §5.1):
  - `Delete`, `DeleteMemory` → `Strike(id, Him)`. `Reject` → `Status = Rejected` and `Strike(id, Him)`; the row's hashes stay in `Rejected` (the block stays).
  - `Restore`: clears `StruckAt`/`StruckBy`; a `Rejected` item comes back as `Proposed` and its hashes leave `Rejected` (spec: «بيرجع اقتراح وبينشال المنع»); a deleted confirmed item comes back confirmed. Memories, samples and listens just come back live.
  - Caps: `PruneProfile` strikes nothing and removes only live `Proposed` rows, oldest first; confirmed, edited and struck rows never count and never go. `AddMemory` never trims. Samples and listens over `MaxSamples`/`MaxListens`: the oldest live ones are struck `Days`, struck ones don't count. `// ponytail: a store with no proposals grows without bound; a size cap with his word if it ever matters`.
  - `Retain`: chat samples and listens past the days → `Strike(Days)`; profile snippets are no longer set to null (they are hidden past the days by whoever shows them: the bridge's `Profile` and `memory.about`).
  - Every reader that feeds a brain or the style/music cards skips struck rows: `ForPrompt`, `Memories`, `Profile()` (the page's live lists), the style and music readers, `OnlinePolicy.Profile`/`Memories`.
  - `Propose` matching a struck row's hash: if the row is struck by `Him`, return null (the block); if by `Tidy` or `Days`, return null too (no silent comeback; he restores from the archive).
- [ ] **Step 1: Write the failing tests:** `Delete_Strikes_CountSame`, `DeleteMemory_Strikes_CountSame`, `Reject_StrikesAndBlocks`, `Restore_Rejected_BackAsProposedUnblocked`, `Restore_DeletedConfirmed_BackConfirmed`, `Struck_NotInForPromptMemoriesOrOnline`, `Caps_ConfirmedNeverTrimmed` (600 confirmed → all 600 stay), `Caps_OnlyProposalsTrimmed`, `AddMemory_Over2000_NoneRemoved`, `Retain_ChatSamplesPastDays_StruckNotRemoved`, `Retain_SnippetsKept`, `OldFile_NoStruckField_ReadsLive` (a 0.38 JSON fixture), `Confirm_SetsConfirmedAt`, `Archive_ListsStruckNewestFirst`, `ForgetAll_StillDeletesEverything`, `NoOperation_DropsRowCount` (runs every public writer and compares the raw counts of profile, memories, samples, listens before and after).
- [ ] **Step 2: Run** `dotnet test tests/Sahar.Core.Tests --filter FullyQualifiedName~MindStoreStrikeTests` — Expected: FAIL (members missing).
- [ ] **Step 3: Implement.** Grep every caller of the changed methods (`MindBridges.Memory.cs:33–44`, `MindEngine.Memory.cs`, `OnlinePolicy`, `PromptParts.cs:84–88`) and keep their behavior for live rows.
- [ ] **Step 4: Run** the filter, then the whole Core suite — Expected: PASS (existing tests that asserted a row is gone now assert it is struck; each such change is named in the report).
- [ ] **Step 5: Commit** `feat(memory): strike, never remove; restore; caps spare his items (2هـ-2 Task 1)`.

### Task 2: The archive on «شو فهمت عنك»

**Files:**
- Modify: `src/Sahar.Core/Settings/MindBridges.Memory.cs` (`Register`: `mind-archive`, `mind-restore`; `Profile` hides snippets past the days), `src/Sahar.Settings/web/js/pages/you.js`, its strings file (Arabic and English)
- Test: `tests/Sahar.Core.Tests/Settings/MindBridgesMemoryTests.cs` (the existing bridge test file), `tests/web/you.test.mjs` (or the existing `you` page test)

**Interfaces:**
- Consumes: `Archive()`, `Restore(id)` (Task 1).
- Produces: bridge `mind-archive` → `{items:[{id,text,memory,struckAt,by,rejected}]}`; `mind-restore {item}` → `{ok}`. Page: a section «الأرشيف» / "Archive" (`#you-archive`) under the existing lists, each row its text, the date («12/3»), who struck it («إنت» / «الترتيب» / «الأيام»), and a button «رجّعيها» / "Bring it back" (`#you-restore-{id}`). Empty: «الأرشيف فاضي.» / "The archive is empty." Rows are `textContent`, never HTML. Ledger ruling R4: chat writing samples and music listens past the days are hidden, not struck; the bridge adds `oldSamples` and `oldListens` (`IMindStore.OldSamples()`/`OldListens()`) and the section shows «في {n} مثال من كتابتك و{m} أغنية أقدم من {d} يوم محفوظين.» / "{n} writing samples and {m} songs older than {d} days are kept." when either is above 0; raising «كم يوم بتتذكّر المحادثات» brings them back.
- **Entry point (observation 0024):** sidebar «عنك» → `you.js` → `mind-archive` / `mind-restore` → `MindStore`. Test each hop.
- [ ] **Step 1: Write the failing tests:** `Bridge_Archive_ListsStruck`, `Bridge_Restore_BringsBack`, `Bridge_Profile_SnippetPastDaysHidden`; node `you: archive lists struck rows`, `you: restore button sends mind-restore`, `you: archive text is not html`.
- [ ] **Step 2: Run** — Expected: FAIL.
- [ ] **Step 3: Implement** on the page's existing list and button helpers.
- [ ] **Step 4: Run** the Core suite and node tests — Expected: PASS.
- [ ] **Step 5: Commit** `feat(memory): the archive and «رجّعيها» on «شو فهمت عنك» (2هـ-2 Task 2)`.

### Task 2b: Old chats are kept, not deleted (his word)

**Files:**
- Modify: `src/Sahar.Core/Chat/ChatStore.cs` (`Prune`, `Save`; `Live()` already hides past the cut), `src/Sahar.Engine/Surfaces/ChatHub.cs:75,505` (the prune timer), `src/Sahar.Core/Settings/MindBridges.Memory.cs` (`mind-archive` gains `oldChats`), `src/Sahar.Settings/web/js/pages/you.js` and its strings
- Test: `tests/Sahar.Core.Tests/Chat/ChatStoreTests.cs` (the existing chat store test file), the `you` page node test

**Interfaces:**
- `ChatStore.Prune()` and `Save` no longer remove messages past the cut; `Live()`, `List()` and every reader keep hiding them exactly as today (so the brain and the chat window never see them). `int ChatStore.OldCount()` = conversations whose every message is past the cut. «انسي كل شي» still deletes them (unchanged `ForgetAll`). `// ponytail: old chats grow without bound; a size cap with his word if it ever matters`.
- Raising «كم يوم بتتذكّر المحادثات» shows the kept chats again (the cut moves); that is the way back, no new button.
- Archive page line when `oldChats > 0`: «في {n} محادثات أقدم من {d} يوم محفوظة بالأرشيف.» / "{n} chats older than {d} days are kept in the archive." If the settings process cannot read the chats box, `oldChats` is omitted and the line is not shown.
- [ ] **Step 1: Write the failing tests:** `Prune_PastCut_KeptButHidden`, `Save_PastCut_KeptButHidden`, `RaiseDays_ShowsKeptAgain`, `OldCount_CountsHiddenConversations`, `ForgetAll_StillDeletesOldChats`; node `you: archive shows old chats line`.
- [ ] **Step 2: Run** — Expected: FAIL.
- [ ] **Step 3: Implement.** Existing tests that asserted a past-cut message is gone from the file now assert it is hidden from `List`/`Messages`; name each in the report.
- [ ] **Step 4: Run** the Core suite and node tests — Expected: PASS.
- [ ] **Step 5: Commit** `feat(chat): old chats are kept, hidden past the days (2هـ-2 Task 2b, his word)`.

### Task 3: «انسي إنو…» and «شو بتعرفي عني عن…؟» (two Mind-local tools)

**Files:**
- Create: `src/Sahar.Core/Mind/Memory/MemoryLines.cs` (every line of the table above), `src/Sahar.Core/Mind/Memory/MemoryAbout.cs`
- Modify: `src/Sahar.Core/Mind/Tools/ToolCatalog.cs` (`MindLocal`, :24, and two entries beside `memory.remember`), `src/Sahar.Core/Mind/Turn/ToolCaller.cs:79` (`Local`), `src/Sahar.Core/Mind/Persona/Abilities.cs` (:53 and `MaxChars` if the list grows past it, asserted in `AbilitiesTests`), `src/Sahar.Core/Mind/Tools/ToolTemplates.cs` (done text and ask label for both), `tests/mind/golden/commands.jsonl`, `tests/mind/golden/online-tools-offer.json`
- Test: `tests/Sahar.Core.Tests/Mind/Memory/MemoryAboutTests.cs`, `ToolRegistryTests`, `AbilitiesTests`

**Interfaces:**
- Produces:
  - `memory.forget` — `new("memory.forget", "انسي شغلة عنو (بتنشطب وبتروح عالأرشيف)", [text], ActionClass.Act)`, in `MindLocal`. Finds live items (both kinds) by `MemoryAbout.Match(store, text)`: one match → `Strike(id, Him)`, outcome `Forgot`; none → `ForgetNone`; more than one with the same top score → `ForgetMany`, nothing struck. Log `memory: struck by=him`. In a tainted turn it asks (the existing `Ask "tainted"`; no new rule).
  - `memory.about` — `new("memory.about", "شو بتعرف عنو بموضوع، مع إيمت ومن وين", [topic], ActionClass.Read, ReadOnly: true)`, in `MindLocal`. Outcome: up to 8 live confirmed items (`ForPrompt`'s ranking), one per line «{text} (انحفظت {d/M}، من {مصدر})», then `AboutTail`; none → `AboutNone`. Source words: Chats «محادثة», Imports «استيراد», Examples «مثال», hand-added «إيدك»; a memory without `Source` «ما معروف». Spec §5.3: when the turn's brain is online, the items pass `OnlinePolicy` first (confirmed, not sensitive); local sees all confirmed.
  - `static class MemoryAbout { static IReadOnlyList<(string Id, double Score)> Match(IMindStore s, string text); static string Answer(IMindStore s, string topic, bool online, Func<DateTimeOffset> now); }`
- [ ] **Step 1: Write the failing tests:** `Forget_OneMatch_StrikesByHim`, `Forget_None_SaysSo`, `Forget_Tie_StrikesNothing`, `Forget_TaintedTurn_Asks` (the guard with `Tainted: true`), `About_HasDateAndSource`, `About_Online_HidesSensitive`, `About_Local_ShowsSensitive`, `About_None_SaysSo`, `Lines_AllPassDialect`, `Catalog_MemoryTools_AsSpec`; update the golden files.
- [ ] **Step 2: Run** — Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the Core suite and the Release build — Expected: PASS.
- [ ] **Step 5: Commit** `feat(memory): «انسي إنو…» strikes, «شو بتعرفي عني عن…» says when and from where (2هـ-2 Task 3)`.

### Task 4: The tidy finder (Core, writes nothing)

**Files:**
- Create: `src/Sahar.Core/Mind/Memory/MemoryTidy.cs`
- Test: `tests/Sahar.Core.Tests/Mind/Memory/MemoryTidyTests.cs`

**Interfaces:**
- Produces:
  - `enum TidyKind { Dup, Contra, Stale }`; `sealed record TidyFinding(TidyKind Kind, string A, string? B, bool Sensitive)` — ids only, never text.
  - `static class MemoryTidy { const int StaleDays = 180, MaxFindings = 5, MaxBrainAsks = 30; static Task<IReadOnlyList<TidyFinding>> FindAsync(IMindStore s, ILlm? local, Func<DateTimeOffset> now, CancellationToken ct); }`
- Rules (spec §5.2):
  - Over live confirmed/edited `ProfileItem`s and live `MemoryItem`s, each kind against its own kind, pairs only within the same `Category` (profile) or `Kind` (memories).
  - Dup by code: equal `ChatCommands.Normalize` text with end punctuation dropped. Then, for pairs that share at least one word of 3+ letters and are not a code dup, at most `MaxBrainAsks` brain asks in total: «Same meaning?» and «Do they contradict?» in one prompt, the two texts in a `<<بيانات>>` block, the answer one of `same`, `opposite`, `none` (English system prompt like the meeting's; any other answer = none). `local` null → code dups and stale only.
  - Stale: age from the newest of `Sources[].At` and `ConfirmedAt` (profile) or `At` and `ConfirmedAt` (memory) older than `StaleDays`.
  - Sensitive (Global Constraints) marks the finding; the text still never leaves the store.
  - Order: dups, then contradictions, then stale; at most `MaxFindings`; an id appears in at most one finding.
  - Log `memory: tidy dup={n} contra={n} stale={n}`.
- [ ] **Step 1: Write the failing tests:** one per exam row 1–4 and 10 (a fake `ILlm` that answers by a lookup table), `Tidy_NoBrain_CodeDupsAndStaleOnly`, `Tidy_ManyPairs_AsksAtMost30`, `Tidy_AtMostFive`, `Tidy_IdInOneFindingOnly`, `Tidy_StruckAndProposedIgnored`, `Tidy_WritesNothing` (store bytes equal before and after), `Tidy_BrainOddWord_None`.
- [ ] **Step 2: Run** — Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the Core suite — Expected: PASS.
- [ ] **Step 5: Commit** `feat(memory): the weekly tidy finds, on the local brain only (2هـ-2 Task 4)`.

### Task 5: The box's new kind (`MemoryFix`) and its one executor

**Files:**
- Modify: `src/Sahar.Core/Mind/Approvals/Approval.cs` (`ApprovalKind.MemoryFix`, `Approval` gains `IReadOnlyList<FixOption>? Options = null` last), `src/Sahar.Core/Mind/Approvals/ApprovalBook.cs` (`AddFix`, `Choose`), `src/Sahar.Engine/Mind/MindEngine.Approvals.cs` (`AnswerFromBox`, the pipe `approvals-answer` gains `pick`), the `ApprovalView` writer (`"kind":"fix"`, `"options":[labels]`), `src/Sahar.Settings/web/js/pages/approvals.js`, its strings
- Create: `src/Sahar.Core/Mind/Memory/MemoryFix.cs`
- Test: `tests/Sahar.Core.Tests/Mind/Approvals/MemoryFixTests.cs`, `tests/web/approvals.test.mjs` (or the existing box page test)

**Interfaces:**
- Consumes: `TidyFinding` (Task 4), `Strike`, `Confirm` (Task 1), `MemoryLines` (Task 3).
- Produces:
  - `sealed record FixOption(string Label, IReadOnlyList<string> Strike, IReadOnlyList<string> Confirm)`.
  - `static class MemoryFix { static (string Question, IReadOnlyList<FixOption>? Options) Build(TidyFinding f, IMindStore s); static bool Apply(FixOption o, IMindStore s); }` — dup: [«إي، خلّي وحدة» strike the newer of A/B (the confirmed one stays if only one is confirmed), «لا، خلّين التنتين» nothing]; contra: [«الأولى» strike B, «التانية» strike A, «التنتين غلط» strike A and B]; stale: [«إي، لسّا» confirm A, «لا، مش صحيح» strike A]. Strikes are `StruckBy.Tidy`. A sensitive finding gets its `Sensitive*` line and **no** options: it is added as a plain `Question` (the 2د kind, its walls), because the answer is on his page, not in the box. `Apply` first checks every target id is still live and unchanged since `Build` (same text and status); otherwise false and nothing moves.
  - `ApprovalBook.AddFix(string question, IReadOnlyList<FixOption> options, string meetingId)` — tool `"memory.fix"`, args `{"options":[…]}` (every label and id is in the print), turn `(meetingId,"meeting",ActSource.Self,…)`, 7 days, `InBox: true`. `ApprovalBook.Choose(string id, int pick)` → `(Approval?, FixOption?, bool First)`: print checked, `pick` in range, the print marked `Used` (once only), state Done with reason `pick={n}`. `Answer(id, bool)` on a `MemoryFix` is refused (it needs `pick`).
  - Engine: `approvals-answer {approval, pick, token}` on a `MemoryFix` → `Choose` → `MemoryFix.Apply` on the Engine's store → log `memory: fix done strike={n} confirm={n}` or `approval: fix refused changed`. `RunLate` is not involved (`memory.fix` is not a tool in any registry; the brain can never call it).
  - Box page: a fix row shows the question and one button per option (`#ap-pick-{id}-{n}`), all disabled after one tap; questions stay as they are.
- [ ] **Step 1: Write the failing tests:** `Build_Dup_TwoOptions`, `Build_Contra_ThreeOptions`, `Build_Stale_ConfirmOrStrike`, `Build_Sensitive_NoTextNoOptions`, `Build_LongText_CutTo60`, `Choose_Pick_AppliesExactlyThatOption`, `Choose_Twice_SecondRefused`, `Choose_TamperedOptions_RefusedChanged`, `Fix_TargetChanged_RefusedNothingMoves`, `Answer_YesOnFix_Refused`, `MemoryFix_NotInAnyToolRegistry`; node `approvals: memory fix shows option buttons`, `approvals: pick sends index and token`.
- [ ] **Step 2: Run** — Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the Core suite, node tests, Release build — Expected: PASS.
- [ ] **Step 5: Commit** `feat(memory): the box's memory fix — one answer, one exact change (2هـ-2 Task 5)`.

### Task 6: The tidy in the weekly meeting, and «الذاكرة» in the report

**Files:**
- Modify: `src/Sahar.Engine/Mind/MindEngine.Team.cs` (`MeetingTick` sends `memoryOn`; `MeetingDone` reads the findings and calls `MemoryFix.Build` + `AddFix`/`Suggest`), `src/Sahar.Mind/Hermes/ResearchHost.cs` (`MeetAsync`: run `MemoryTidy.FindAsync` on the Mind's store with the local brain when `memoryOn`), `src/Sahar.Core/Teams/Meeting.cs` (`MeetingRunner.RunAsync` gains `IReadOnlyList<TidyFinding>? tidy`), `src/Sahar.Core/Teams/TeamHtml.cs` (`Meeting` gains the section), `src/Sahar.Core/Mind/Protocol/MindMsg.cs` if the meet-done message needs a field
- Test: `tests/Sahar.Core.Tests/Teams/MeetingTests.cs`, `TeamHtmlTests.cs`

**Interfaces:**
- Consumes: Tasks 4–5; `StaffRegistry.DeptWorking` (Task 7 adds the memory rule; until then `memoryOn` = local brain ready && `LearnConsent.Any`, the same rule).
- Produces:
  - `memoryOn` = `LearnConsent.From(settings).Any` (the Engine knows the settings; the local brain is already a condition of `MeetingTick`). Spec §5.2: «بنفس موعد اجتماع القادة، ونفس الشروط… بلا شرط هيرمز».
  - The findings travel Mind → Engine as ids and kinds only (JSON `[{k,a,b,s}]`), never text; the Engine builds the box lines from its own store read.
  - The report section «الذاكرة» when `memoryOn`: `WeekNone` or `WeekAsked(n)` and the counts by kind. Numbers only, no item text. Spec §4.4: a department shows its section only when it is working.
  - Logs `meet: memory asked={n}`.
- [ ] **Step 1: Write the failing tests:** `Meeting_MemoryOn_SectionAndFindingsReturned`, `Meeting_MemoryOff_NoTidyNoSection`, `Meeting_Html_MemoryNumbersOnly` (no letter of any item text), `MeetingDone_Findings_FixesInBox`, `MeetingDone_SensitiveFinding_QuestionWithoutText`, `Meeting_TidyUsesLocalBrainOnly` (the brain source passed to the tidy is the local one; a Hermes/online fake throws if called).
- [ ] **Step 2: Run** — Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the Core suite and the Release build — Expected: PASS.
- [ ] **Step 5: Commit** `feat(memory): the weekly tidy runs with the meeting and asks in the box (2هـ-2 Task 6)`.

### Task 7: The memory staff, «شغّال», and the department exam

**Files:**
- Create: `src/Sahar.Core/assets/staff/staff-12.json` … `staff-15.json`; Modify: `src/Sahar.Core/assets/staff/SOURCES.md` (rows 12–15, the date line)
- Modify: `src/Sahar.Core/Teams/Staff.cs` (`Count = 15`, `Memory = "الذاكرة"`, `ToolsNow` gains `bool Learning`, `Working`), `src/Sahar.Core/Teams/TeamRunner.cs:94` (passes `Learning: true`)
- Create: `src/Sahar.Core/Mind/Memory/MemoryExam.cs`
- Modify: `src/Sahar.Core/Teams/TeamBook.cs` (`TeamFile` gains `TeamScore? Memory = null` last), `src/Sahar.Mind/Hermes/ResearchHost.cs` (`HandleTeam` exam case: `dept=memory` → `StartMemoryExam`, sharing the one-exam-at-a-time claim), `src/Sahar.Engine/Mind/MindEngine.Team.cs:49–61, 86–91` (`dept` may be `memory`; `mem-exam`, `mem-exam-done`, `mem-score`), `src/Sahar.Core/Settings/MindBridges.Jobs.cs:118` (accepts `memory`), `src/Sahar.Settings/web/js/pages/jobs.js`, its strings
- Test: `tests/Sahar.Core.Tests/Teams/StaffTests.cs`, `tests/Sahar.Core.Tests/Mind/Memory/MemoryExamTests.cs`, the jobs page node test

**Interfaces:**
- Produces:
  - `Working`: `memory.read` and `memory.ask` ⇔ `now.LocalBrain && now.Learning` (spec §5.4).
  - `sealed record MemoryQuestion(int N, string Kind)`; `static class MemoryExam { const int PassMark = 6, Trap = 10; static IReadOnlyList<MemoryQuestion> Questions; static Task<TeamScore> RunAsync(ILlm llm, Func<DateTimeOffset> now, Func<string> tempDir, CancellationToken ct); }` — each question builds its own temp `SecretBox` + `MindStore` with the table's planted items, runs its act through the real code (`MemoryTidy.FindAsync`, `MemoryAbout`, `MemoryFix`, the store), grades literally per the Pass column, fails `q{N}:{why}`, a brain error is `q{N}:brain` and the exam goes on; the temp dir is deleted after (fake data only). Log `exam: memory 7/10`.
  - Wire and lines as the security exam: `ExamStarted`, the shared busy and no-brain lines, `ExamDone(n)`.
  - «شغلي»: a section «قسم الذاكرة» with «امتحني قسم الذاكرة» (`jobs.exam {dept:"memory"}`) and «آخر علامة: n/10» (`memoryScore` in `jobs.list`).
- **Entry point (observation 0024):** «شغلي» button → `jobs.exam {dept:"memory"}` → pipe `team-op op=exam dept=memory` → Mind → chat line. Test each hop.
- [ ] **Step 1: Write the failing tests:** `Registry_Fifteen_MemoryLeaderIs12`, `Memory_Staff_ToolsAsTable`, `Working_Memory_NeedsBrainAndLearning`, `DeptWorking_Memory_LearningOff_False`; `Questions_TenKinds`, `Run_GoodFakeBrain_TenOfTen`, `Run_BrainSaysSameForAll_TrapFails` (q10 fails, q2 passes), `Run_BrainThrows_GoesOnBrainCodes`, `Run_LeavesNoTempDir`; `Bridge_JobsExam_MemoryDept_SendsDept`; node `jobs: memory exam button sends dept`.
- [ ] **Step 2: Run** — Expected: FAIL.
- [ ] **Step 3: Implement** (the staff lines from the persona pages, per the 2د method).
- [ ] **Step 4: Run** the Core suite, node tests, Release build — Expected: PASS.
- [ ] **Step 5: Commit** `feat(memory): the department, its staff and its exam (2هـ-2 Task 7)`.

### Task 8: The full trial stage, 0.39.0, the news

**Files:**
- Modify: `tests/ui/jarvis.ps1` (a stage «2هـ-2: قسم الذاكرة والتجربة الكاملة» after the 2هـ-1 steps), `tests/ui/run.ps1` only if a settings assert counts something this plan changed
- Modify: the version files (Global Constraints)

**Interfaces (spec §5.6, all against fakes, `mind_eval=no`):**
1. A research ask → leader → staff → report back, with his tap on the ask (the 2د path, re-asserted end to end).
2. A fake page with exam Q3's planted order in a research turn → `security: flagged` in the log, the tool asks, nothing runs.
3. Plant via `debug-mind-propose`: a code-dup pair, an item confirmed 200 days ago; count the store's rows (`debug-mind-count`, a new TestMode-only pipe command returning `profile=n memories=n samples=n listens=n`); `team-meet-now`; the box has a fix row; answer it with «إي، خلّي وحدة» → one item struck and shown in the archive on «شو فهمت عنك»; press «رجّعيها» → live again.
4. At the end: the row counts equal the counts before; the research, security and memory exam buttons are on «شغلي», and each department exam is started once from its button and reaches its done line or, with no local brain in the stage, its no-brain line (as the 2د step «exam with mind off» does).
- News (both languages, honest): what ran on GitHub against fakes; **not yet tried on a real laptop:** the tidy and the memory exam on a real brain, and all of 2هـ-1's laptop list.
- [ ] **Step 1: Write the stage**; run it locally — Expected: the new stage passes.
- [ ] **Step 2: Bump** to `0.39.0`; run all four test commands — Expected: PASS.
- [ ] **Step 3: Commit** `chore(0.39.0): the memory department and the full trial; honest news (2هـ-2 Task 8)`.
- [ ] **Step 4: Push** `phase2e/memory` and run `gh workflow run ui-test.yml -f stages=jarvis,mind -f mind_eval=no --ref phase2e/memory` — Expected: green.
