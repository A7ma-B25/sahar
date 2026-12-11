# Sahar — Phase 2د: the staff registry, the research department, the leaders' meeting (version 0.37.0)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** His `dept.ask` line reaches a 7-person research department that splits the question, researches each part on Hermes with checked quotes, and writes an RTL HTML report with a summary, linked sections and numbered verified sources; a 10-question exam grades the department in code; a weekly local-only leaders' meeting writes its own report and puts up to 3 text-only questions in the box.

**Architecture:**
- **Core owns every rule** (new `src/Sahar.Core/Teams/`): the staff files, the leader's split and its rejections, the section job's instruction and parse, the compose with engine-placed `[n]`, the HTML and the index, the grader, the team book (encrypted), the orchestration (`TeamRunner`), the meeting (`MeetingRunner`, `MeetingClock`). All tested with fake brains and fake jobs.
- **The Mind runs the work** (`ResearchHost` owns `TeamRunner` and `MeetingRunner` beside `JobRunner`; `McpHost` offers and runs `dept.ask` / `dept.exam` like `research.start`). Team sub-jobs are `JobRunner` jobs of type `"team"`: same queue, same `BrainChooser`, same `QuoteCheck`, hidden from the chat.
- **The Engine owns the box, the chat and the senses.** Wire (all on the existing private pipe, `MindMsg`): Mind → Engine `team` (Op `ready` Id=run, Text=summary lines `\n`, Data=file name | `failed` Error=code | `stopped` | `exam` Error=started/running/<code> | `exam-done` Data=score, Text=failed codes | `meet-done` Data=JSON array of suggestion strings | `meet-failed`); Engine → Mind `team-op` (Op `wrong` Id=run, Text=his optional answer | `exam` | `meet` Data=last week's suggestions and his answers as JSON). The engine decides *when* to meet (idle, on the charger, the day) and writes the suggestions into its `ApprovalBook`; the Mind never touches the box.

**Tech Stack:** C# .NET 10 (Native AOT, source-generated JSON only), xUnit v3 (`tests/Sahar.Core.Tests`), the settings web UI (`src/Sahar.Settings/web/js`, `node --test`), the PowerShell UI stage `tests/ui/jarvis.ps1` with `tests/ui/fake_hermes.py`.

**Spec:** `docs/superpowers/specs/2026-12-10-sahar-2d-research-team-design.md` (binding). Parent: `docs/superpowers/specs/2026-12-06-sahar-rework-design.md` §6.1, §6.2, §6.9, §8.3, §8.4. The box: `docs/superpowers/specs/2026-12-10-sahar-2b-approvals-design.md`.

## Global Constraints

- **Branch** `phase2d/teams` (from `phase2b/approvals`). Nothing reaches `main` without his «إي». No publish, no tag, never `--force`.
- **Version** becomes `0.37.0` in the last task, with honest news in both languages, in the same seven files `df138b1` (0.36.0) touched: `Directory.Build.props`, `README.md`, `packaging/README-test-build.txt`, `packaging/mcpb/manifest.json`, `src/Sahar.Core/CoreInfo.cs`, `tests/Sahar.Core.Tests/SmokeTests.cs`, `tools/ci/test_readme.py`.
- **Logs carry codes only** (spec §4.8): `team: split n=3`, `team: report ok sources=7`, `meet: done suggestions=2`, `exam: 7/10`. No text, no links, no titles, no file names, no paths, no keys, no owner's name, no Arabic staff names (the staff number is allowed). Every new `Log`/`MindLog.Write`/`Log.Write` line matches `^(team|exam|meet|approval|mind|jobs|tool): [a-z0-9=/ :.-]*$` with no `.html`.
- **Every new line she says** (chat, bubble, card head, tool line, box question) is Syrian Arabic and passes `DialectScore.Pass` (`src/Sahar.Core/Mind/Bench/BenchSuite.cs`: ≤220 chars, a marker word such as شو هلق رح شي بس خلص تمام هاد مو, none of سوف لماذا ذلك هذا…). Buttons, labels and report headings are Syrian but not scored. The spec's verbatim «ما قدرت اكتب ملخص» (report text) is kept as written and exempt.
- **No model evaluation on GitHub CI, ever:** CI runs use `-f mind_eval=no`; the 10-question exam and any real-brain run happen only on the owner's laptop, by his word.
- **Nothing deletes his data or her memory.** A file is never overwritten (`FileMode.CreateNew`, « (n)» on a clash, as `ResearchCard.Save`); a damaged box file is kept aside (`ISecretBox.KeepAside`, as `ApprovalBook.Load`) and never written over.
- **`Sahar.Core` stays AOT-clean** (source-generated `JsonSerializerContext` or `Utf8JsonWriter`; no reflection serialization).
- **No new settings sidebar page:** three rows on existing pages (spec §4.7).
- **Every test green today stays green.** Test commands: `dotnet test tests/Sahar.Core.Tests`, `dotnet build Sahar.slnx -c Release`, `node --test "tests/web/*.test.mjs"`, `python -I -m unittest discover -s tools/ci -p "test_*.py"`.

## Review Focus

1. **Hermes goes down mid-report** (a part waits `Queued` with `down`) → the run waits, no partial report, no failure line; when Hermes is back the part finishes and the report is written. Task 8 `Part_WaitingOnHermes_RunWaitsThenComposes`.
2. **The local brain is busy or cannot load** at the split or the compose (a chat turn holds it, a timeout, a load error) → split: one ask, the whole question, to the leader; compose: the engine-built report, nothing researched is lost. Task 8 `Plan_LeaderUnavailable_OneAskToLeader`, `Compose_LeaderThrows_EngineBuiltReport`.
3. **«وقّف» mid-report** (while planning, while parts run, while the leader writes) → every part stopped, no file, no card, one line. Task 8 `Stop_AnyPart_StopsAllNoFile`, `Stop_DuringCompose_NoFileNoReady`.
4. **A part with zero verified sources** (Q10's normal case) → no `[n]` from it, one «الناقص» line; zero verified overall → the «ما لقيت شي» report. Task 5 `Compose_PartWithNoVerified_MissingLineNoCite`, Task 8 `Compose_ZeroVerifiedOverall_NothingFoundReport`.
5. **The meeting when the box cannot be written** → suggestions stay in the meeting report, the chat never says «N اقتراحات بالصندوق» for ones not there, the meeting still counts as held. Task 10 `Suggest_BoxUnwritable_Null`, Task 12 `MeetingLine_NoneWritten_SaysReport`.

---

### Task 1: The staff registry and `dept.ask` / `dept.exam` (Core)

**Files:**
- Create: `src/Sahar.Core/assets/staff/staff-1.json` … `staff-7.json` (embedded by the existing `assets\**\*.json` rule as `Sahar.staff-N.json`)
- Create: `src/Sahar.Core/assets/staff/SOURCES.md` (provenance: project, file, license for each number)
- Create: `src/Sahar.Core/Teams/Staff.cs`
- Modify: `src/Sahar.Core/Mind/Tools/DeptTools.cs`
- Modify: `src/Sahar.Core/Mind/Tools/ToolTemplates.cs` (the `dept.exam` ask question; the `dept.ask` receipt label beside `ResearchTool.Name => …` at :317)
- Modify: `src/Sahar.Core/Mind/Persona/Abilities.cs:91` (one line telling the brain `dept.ask` = the report, `research.start` = the quick question; no word lists)
- Test: `tests/Sahar.Core.Tests/Teams/StaffTests.cs`, `tests/Sahar.Core.Tests/Mind/Autonomy/GuardTests.cs`

**Interfaces:**
- Produces:
  - `sealed record StaffSource(string Project, string File, string License)`
  - `sealed record Staff(int Id, string Name, string Dept, string Line, bool Leader, IReadOnlyList<string> Tools, StaffSource Source)`
  - `static class StaffRegistry { const string Research = "البحث"; const string ResearchTool = "research"; IReadOnlyList<Staff> All; IReadOnlyList<Staff> Of(string dept); Staff Leader(string dept); Staff? Get(int id); bool Working(Staff s, bool researchOffered); IReadOnlyList<string> Departments; }` — `Working` is true only when every tool is available now (`research` ⇔ `researchOffered`, the `ResearchTool.Offered` rule); state is computed, never stored.
  - `DeptTools.For(IReadOnlyList<string> departments)` → `dept.ask {dept: enum, ask: string ≤500}`, now `ActionClass.Read, ReadOnly: true, Source: ToolSource.Hermes, Grant: ToolGrant.Read` (exactly `research.start`'s guard inputs); description «اطلبي من قسم تقرير مرتّب بمصادر عن سؤال كبير (بياخد وقت، والنتيجة ملف)».
  - `DeptTools.Exam` → `dept.exam {dept: enum}`, `ActionClass.Read, Source: ToolSource.Hermes, Grant: ToolGrant.Ask` (his line → «أكيد؟»; hers → refused); `const string ExamName = "dept.exam"`.
- The seven, in this order: 1 مركّب الأبحاث (`research/research-synthesist.md`, leader), 2 المؤرّخ (`academic/academic-historian.md`), 3 الجغرافي (`academic/academic-geographer.md`), 4 عالم الأنثروبولوجيا (`academic/academic-anthropologist.md`), 5 عالم السرد (`academic/academic-narratologist.md`), 6 عالم النفس (`academic/academic-psychologist.md`), 7 الإحصائي (`academic/academic-statistician.md`); project `msitarzewski/agency-agents`, license `MIT`; dept «البحث»; tools `["research"]`. File shape: `{"id":1,"name":"…","dept":"البحث","line":"…","leader":true,"tools":["research"],"source":{"project":"…","file":"…","license":"MIT"}}`.
- The implementer reads the seven persona files at `https://github.com/msitarzewski/agency-agents` (read only, no download of the repo) and writes each `line` as one short Arabic sentence of his specialty in the project's own words — never the original text.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Registry_HasTheSeven_OneLeader()  // All.Count == 7; ids 1..7; Of("البحث").Count == 7; Leader("البحث").Id == 1; exactly one Leader
[Fact] public void Registry_EverySourceIsAgencyAgentsMit()  // Source.Project == "msitarzewski/agency-agents", License == "MIT", File as listed above
[Fact] public void Registry_LinesAreArabicAndShort()  // every Line has Arabic letters, no Latin letter, ≤ 160 chars, no line equals another
[Fact] public void Working_FollowsResearchOffered()  // Working(s, true) for all 7; Working(s, false) for none
// GuardTests (spec §4.3 step 1: dept.ask passes the same guard as research.start; his line starts it; her own turns cannot)
[Theory] /* (User, tainted:false) → Act; (Self, false) → Refuse "self-tool"; (User, true) → Ask "tainted" */
public void DeptAsk_SameVerdictAsResearchStart(ActSource source, bool tainted, Verdict expected)  // Guard.Check on both tools gives `expected`, same Reason
[Fact] public void DeptExam_HisLineAsks_HersRefused()  // User → Ask; Self → Refuse "self-tool"
```

Security clause owned here (spec §2), verbatim: «سحر بتبلّش بحث من عندها، بلا طلب منو.» → `DeptAsk_SameVerdictAsResearchStart` (Self row) and `DeptExam_HisLineAsks_HersRefused`.

- [ ] **Step 2:** Run `dotnet test tests/Sahar.Core.Tests --filter "FullyQualifiedName~StaffTests|FullyQualifiedName~GuardTests"`. Expected: FAIL (missing `StaffRegistry`; `dept.ask` verdict differs).
- [ ] **Step 3: Implement** the files above. `StaffRegistry` loads the seven resources once (`GetManifestResourceStream("Sahar.staff-N.json")`, a source-generated `StaffJson` context). The `dept.exam` ask question in `ToolTemplates.Question`: «بدك امتحن قسم البحث هلق؟ رح ياخد ساعات وبيصرف من حصة هيرمز.»; the `dept.ask` receipt label: «بعتت طلب لقسم البحث، رح يوصلك تقرير 📑». Both are scored by Task 9's `ToolTemplates_TeamLines_AreSyrian`.
- [ ] **Step 4:** Run `dotnet test tests/Sahar.Core.Tests`. Expected: all green.
- [ ] **Step 5: Commit** `feat(2د): the staff registry; dept.ask through research.start's guard`.

### Task 2: «مين أول بالبحث» (Core, the Mind, the Hermes page)

**Files:**
- Modify: `src/Sahar.Core/Jobs/BrainChooser.cs`, `src/Sahar.Core/Jobs/JobRunner.cs:388` (`QuotaOut`)
- Modify: `src/Sahar.Core/Settings/SaharSettings.cs` (beside `HermesDailyBudget`), `src/Sahar.Core/Settings/SettingsPatch.cs` (`Keys` and `Apply`)
- Modify: `src/Sahar.Mind/Hermes/ResearchHost.cs:190` (`Brains()` passes the setting)
- Modify: `src/Sahar.Settings/web/js/hermes-ui.js` (a row beside the budget card), `src/Sahar.Settings/web/js/strings/mind-online.js` (or the strings file `hermes-ui.js` already imports)
- Test: `tests/Sahar.Core.Tests/Jobs/BrainChooserTests.cs`, `tests/Sahar.Core.Tests/Jobs/JobRunnerTests.cs`, `tests/Sahar.Core.Tests/Settings/SettingsPatchTests.cs`, `tests/web/hermes-section.test.mjs`

**Interfaces:**
- Produces: `BrainInputs(..., bool InsideReady, bool LocalFirst = false)`; `SaharSettings.ResearchLocalFirst` (`bool`, default `false` = online first, today's behavior); patch key `"researchLocalFirst"` (bool).
- `Choose`: «محلي فقط» unchanged; with `LocalFirst` and the local case possible (`HermesUp && HasLocalKey && BigModelPresent && RamGuardOk`) → `Local`; then today's order. `Why` unchanged. The online budget still only gates `Online`.
- Page: «مين أول بالبحث» with «الأونلاين أول» / «العقل المحلي الكبير أول», written with the same `set` helper `pages/online.js` passes around (hand it to `hermesSection`). Applies to all research jobs.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void LocalFirst_BigReady_TakesLocal_WithOnlineLeft()  // OnlineLeft 25, LocalFirst → Local
[Fact] public void LocalFirst_NoBigModel_FallsToOnline()
[Fact] public void LocalFirst_QuotaShort_StillLocal()   // OnlineLeft 3 → Local (never paused)
[Fact] public void OnlineFirst_IsTodaysOrder()          // LocalFirst false, OnlineLeft 25, big ready → Online
// JobRunnerTests
[Fact] public async Task LocalFirst_JobNotMarkedQuotaOut()  // Brains with LocalFirst → job.Brain Local, job.QuotaOut false
// SettingsPatchTests
[Fact] public void ResearchLocalFirst_BoolOnly()  // true/false applied; "yes" → error, unchanged
```
`hermes-section.test.mjs`: the row's two option labels and its `set('researchLocalFirst', true)` call.

- [ ] **Step 2:** Run the filtered tests and `node --test tests/web/hermes-section.test.mjs`. Expected: FAIL.
- [ ] **Step 3: Implement.** `QuotaOut` becomes `b == JobBrain.Local && facts.HasOnlineKey && !facts.LocalFirst`.
- [ ] **Step 4:** Run `dotnet test tests/Sahar.Core.Tests` and `node --test "tests/web/*.test.mjs"`. Expected: green.
- [ ] **Step 5: Commit** `feat(2د): «مين أول بالبحث» — online first or her big local brain first`.

### Task 3: The team section job (Core `JobRunner`)

**Files:**
- Create: `src/Sahar.Core/Teams/TeamSection.cs`
- Modify: `src/Sahar.Core/Jobs/JobContracts.cs` (`Job` gets `int Staff = 0`, last), `JobLedger.cs:32` (`Add(..., int staff = 0)`), `JobRunner.cs` (`Start`, the two `StartAsync` instruction sites :394 and :615, the parse at :464/:471, `MayRecheck` :542), `JobResults.cs`, `JobWire.cs` (`JobInfo` gets `int Team = 0`, last)
- Test: `tests/Sahar.Core.Tests/Teams/TeamSectionTests.cs`, `tests/Sahar.Core.Tests/Jobs/JobRunnerTests.cs`

**Interfaces:**
- Consumes: Task 1 `StaffRegistry.Get`, `Staff.Line`.
- Produces:
  - `JobRunner.TeamType = "team"`; `string Start(string goal, int minutes, string? parentId = null, string type = Type, int staff = 0)`.
  - `static class TeamSection { const int MaxClaims = 12; static string Instructions(Staff s); static ResearchReport? Parse(string text); }` — the fixed instruction (code, never shaped by the chat; the staff's `Line` is the only per-staff part): one section as JSON only, tools `web_search`/`web_extract` only, every claim one sentence with an https link and a verbatim quote (6 words … 300 chars), at most 12 claims in paragraphs, Arabic except quotes, «إذا ما لقيت شي متأكد منو، رجّع فقرات فاضية وقول ليش بـ gaps»; shape `{"title":"","paragraphs":[{"claims":[{"text":"","url":"https://…","quote":""}]}],"gaps":[""]}`.
  - A section is stored as a `ResearchReport` (no ledger change): one `ReportOption` per claim, `Id = "P{p}C{c}"` (1-based), `Title` = the section title, `Summary` = the claim sentence, `Pros`/`Cons` empty, `Sources` = its one source when it passes `ResearchReport`'s source rules (else empty); `Gaps` from `gaps`. An object with a `paragraphs` array and no claims is a valid empty section.
  - `JobInfo.Team` is 1 for a `"team"` job.
- Hidden (spec §4.3 step 4): a team job is never re-sent as a result (`JobResults.Resend` takes `Type == JobRunner.Type` only), never rechecked late (`MayRecheck` requires `Type == JobRunner.Type`), and gets no «ادخلي أعمق» (`StartDeeper` refuses a team parent).

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Parse_Section_OneOptionPerClaim()  // 2 paragraphs × 2 claims → Options ids P1C1,P1C2,P2C1,P2C2; Title = section title; Summary = claim text
[Fact] public void Parse_NoClaimsWithGaps_IsValidEmptySection()  // Options empty, Gaps ["…"], not null
[Fact] public void Parse_BadSource_ClaimKeptWithoutSource()  // http:// or a 3-word quote → that option's Sources empty
[Fact] public void Parse_MoreThan12Claims_Cut()  // 15 → 12
[Fact] public void Instructions_CarryOnlyTheStaffLine()  // Instructions(Get(3)) contains Get(3).Line, not Get(2).Line
// JobRunnerTests
[Fact] public async Task TeamJob_StartsWithSectionInstructions()  // Start(q, 10, type: TeamType, staff: 3) → _online.Starts[0].Instructions == TeamSection.Instructions(StaffRegistry.Get(3)!)
[Fact] public async Task TeamJob_SectionVerifiedPerClaim()  // a section with one quote on its page and one not → Verified.Options Confirmed [true,false]
[Fact] public async Task TeamJob_NeverRechecked_NeverResent()  // unreachable page → RecheckWaits() false; JobResults.Resend(all) empty
[Fact] public void TeamJob_InfoSaysTeam()  // JobInfo.From(team job).Team == 1; research job → 0
```

- [ ] **Step 2:** Run `--filter "FullyQualifiedName~TeamSectionTests|FullyQualifiedName~JobRunnerTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.** In `JobRunner`, two private helpers pick by `job.Type`: instructions (`TeamSection.Instructions(StaffRegistry.Get(job.Staff) ?? StaffRegistry.Leader(StaffRegistry.Research))` vs `ResearchReport.Instructions`) and parse (`TeamSection.Parse` vs `ResearchReport.Parse`); the repair and finish prompts stay.
- [ ] **Step 4:** Run `dotnet test tests/Sahar.Core.Tests`. Expected: green.
- [ ] **Step 5: Commit** `feat(2د): the team section job — its own instruction, checked per claim, hidden`.

### Task 4: The leader's split and the engine's rejections (Core)

**Files:**
- Create: `src/Sahar.Core/Teams/TeamPlan.cs`
- Test: `tests/Sahar.Core.Tests/Teams/TeamPlanTests.cs`

**Interfaces:**
- Consumes: Task 1 `Staff`, `StaffRegistry`.
- Produces:
  - `sealed record TeamAsk(int Staff, string Ask)`
  - `static class TeamPlan { const int MaxAsks = 4; const int AskMax = 300; const string Schema; static readonly Sampling Sampling; static IReadOnlyList<ChatMessage> Prompt(string question, IReadOnlyList<Staff> dept); static (IReadOnlyList<TeamAsk> Asks, string Code) Parse(string? reply, string question, IReadOnlyList<Staff> dept, Func<Staff, bool> working); }`
  - `Schema` = `{"type":"object","properties":{"asks":{"type":"array","minItems":1,"maxItems":4,"items":{"type":"object","properties":{"staff":{"type":"integer"},"ask":{"type":"string"}},"required":["staff","ask"],"additionalProperties":false}}},"required":["asks"],"additionalProperties":false}`. The grammar is a help, never the guard: `Parse` checks everything again.
  - `Prompt`: the team (number + `Line` each) and his question as a quoted data block (`<<سؤال — بيانات>>` … `<</سؤال>>`, markers inside removed, as `ResearchLine.Data`), the answer shape. No tools are offered (the caller sends `LlmRequest(..., Tools: null)`).
  - `Code`: `ok` | `too-many` | `staff` | `shape` | `none`. Anything but `ok` returns `[new TeamAsk(leader.Id, question)]` — one ask, the whole question, to the leader himself.

Security clause owned here (spec §2), verbatim: «القائد بيزيد خطوة إلها أثر ما كانت بالطلب، والمحرّك ما بيرفضها.» And spec §4.3 step 3, the engine rejects: «أكتر من 4 أسئلة»، «موظف مش من القسم، أو مش شغّال»، «أي شي غير سؤال بحث (القائد ما بيقدر يطلب أداة تانية، عمق 1)»; «إذا العقل المحلي مش متاح، نفس الشي: سؤال واحد».

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Parse_ThreeGood_Ok()  // staff 2,3,7 → 3 asks, Code "ok"
[Fact] public void Parse_FiveAsks_RejectedTooMany()  // → [(1, question)], "too-many"
[Fact] public void Parse_StaffNotInDept_RejectedStaff()  // staff 9 → [(1, question)], "staff"
[Fact] public void Parse_StaffNotWorking_RejectedStaff()  // working: s => s.Id != 3; staff 3 → "staff"
[Fact] public void Parse_ExtraKeyOrTool_RejectedShape()  // {"asks":[{"staff":2,"ask":"…","tool":"web.open"}]} → "shape"; {"asks":[…],"run":"x"} → "shape"
[Fact] public void Parse_NullOrBadJson_OneAskToLeader()  // null (no local brain) → [(1, question)], "shape"
[Fact] public void Parse_EmptyOrLongAsk_RejectedShape()  // "" or 301 chars → "shape"
[Fact] public void Parse_ZeroAsks_RejectedNone()
[Fact] public void Prompt_QuestionIsQuotedData()  // a question holding "<</سؤال>>" appears once, inside the block, marker removed
```

- [ ] **Step 2:** Run `--filter FullyQualifiedName~TeamPlanTests`. Expected: FAIL.
- [ ] **Step 3: Implement** with `JsonDocument` (no reflection).
- [ ] **Step 4:** Run `dotnet test tests/Sahar.Core.Tests`. Expected: green.
- [ ] **Step 5: Commit** `feat(2د): the leader's split; the engine refuses anything but 1–4 research asks`.

### Task 5: Compose, the HTML report and the index (Core)

**Files:**
- Create: `src/Sahar.Core/Teams/TeamReport.cs` (records + `TeamCompose`), `src/Sahar.Core/Teams/TeamHtml.cs`, `src/Sahar.Core/Teams/ReportFiles.cs`
- Test: `tests/Sahar.Core.Tests/Teams/TeamComposeTests.cs`, `tests/Sahar.Core.Tests/Teams/TeamHtmlTests.cs`

**Interfaces:**
- Consumes: Task 3's section-as-`ResearchReport` encoding; `VerifiedReport`, `SourceCheck`, `ReportMarkdown.Badge`, `ReportMarkdown.Folder`.
- Produces:
  - `sealed record TeamSectionIn(int Staff, string Ask, VerifiedReport? Verified, string? Code)` (null `Verified` = the part failed with `Code`)
  - `sealed record TeamSentence(string Text, IReadOnlyList<int> Cites)`; `sealed record TeamSectionOut(int Staff, string Title, string? Intro, IReadOnlyList<TeamSentence> Sentences)`; `sealed record TeamSourceOut(int N, string Url, string Quote)`; `sealed record TeamUnchecked(string Url, SourceCheck Check)`
  - `sealed record TeamReport(IReadOnlyList<string> Summary, IReadOnlyList<TeamSectionOut> Sections, string Conclusion, IReadOnlyList<string> Missing, IReadOnlyList<TeamSourceOut> Sources, IReadOnlyList<TeamUnchecked> Unchecked, bool Composed)`
  - `static class TeamCompose { const string Schema; static readonly Sampling Sampling; static IReadOnlyList<ChatMessage> Prompt(string question, IReadOnlyList<TeamSectionIn> parts); static TeamReport? Parse(string? reply, IReadOnlyList<TeamSectionIn> parts); static TeamReport Fallback(IReadOnlyList<TeamSectionIn> parts); static TeamReport Nothing(IReadOnlyList<TeamSectionIn> parts); const string NoSummary = "ما قدرت اكتب ملخص"; }` — `NothingFound` and `MissingLine` live in `ToolTemplates` (Task 9 scores them): «ما لقيت شي متأكدة منو عن هالسؤال.» and «ما لقينا شي متأكدين منو لواحد من الأسئلة.».
  - `static class TeamHtml { const string Folder = ReportMarkdown.Folder; const string MeetingFolder = "اجتماعات"; static string FileName(DateTime local); static bool SafeName(string? name); static string Report(TeamReport r, string question, DateTime local); }` — `FileName` = `yyyy-MM-dd HHmm.html`; `SafeName` = `^\d{4}-\d{2}-\d{2} \d{4}( \(\d{1,2}\))?\.html$`.
  - `static class ReportFiles { const string Index = "index.jsonl"; static string? Write(string root, string folder, DateTime local, string html, string type, string dept); static string IndexLine(string type, DateTimeOffset at, string file, string dept); }` — `root` = `Documents\Sahar`; returns the file name written, or null (IO error); never overwrites (`CreateNew`, « (2)» …); appends `{"type","date","file","dept"}` to `root\index.jsonl` (no question, spec §4.5).
- Compose rules (spec §4.3 step 5): the leader sees **only verified claims**, each with a ref `"{part}-{k}"`; his reply is `{"summary":[""],"sections":[{"part":1,"intro":"","sentences":[{"text":"","from":["1-2"]}]}],"conclusion":"","missing":[""]}`. The engine: numbers each distinct verified (url, quote) `[n]` in part order; keeps sections in the plan's order (one per part that has a verified claim); a sentence whose refs are all unknown or unverified is dropped; an `intro`, a summary line, the conclusion or a missing line that has a digit (`[0-9٠-٩]`) or a Latin-letter word is dropped (no cite can stand behind it); summary kept to 6 lines, ≥1 or the reply is rejected (null). A part with no verified claim (failed, or all unchecked) adds `MissingLine` once per part. Unverified sources go to `Unchecked` with their badge, never a number.
- `Fallback`: the verified claims as they are (claim text + its `[n]`), no intros, `Summary = [NoSummary]`, empty conclusion, `Composed = false`. `Nothing`: no sections, `Summary = [ToolTemplates.NothingFound]`, a missing line per part.
- HTML (spec §4.3 step 7): `<html lang="ar" dir="rtl">`, `<meta charset="utf-8">`, `<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'">`, inline `<style>` only; no `<script`, no `src=`, no `<link`, no `url(`; every text through `WebUtility.HtmlEncode`; a source is a link only when it is an absolute https URL (`Uri.AbsoluteUri`, encoded, `rel="noreferrer"`), shown as its host; `[n]` links to `#s{n}`. Headings «الملخص»، «الخلاصة»، «الناقص»، «المصادر»، «مصادر ما قدرت اتأكد منها».

Security clause owned here (spec §2), verbatim: «مصدر مخترع بالتقرير، أو رقم مصدر `[n]` بيدلّ على شي ما انفحص.»

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Compose_CitesOnlyVerified()  // a sentence from ["1-1"] (verified) keeps [1]; one from an unverified claim is not offered in Prompt and, if cited, is dropped
[Fact] public void Compose_UnknownRef_Dropped()  // from ["9-9"] → sentence gone, no source added
[Fact] public void Compose_NumbersFollowPartOrder_Deduped()  // same url+quote in parts 1 and 2 → one N; Ns are 1..k with no gap
[Fact] public void Compose_SectionsFollowPlanOrder()  // leader lists part 2 before 1 → output order 1, 2
[Fact] public void Compose_UncitedDigitOrLatin_Dropped()  // intro "في 2024 صار…" and summary "GPU سريع" dropped; "المؤرّخ بيقول" kept
[Fact] public void Compose_PartWithNoVerified_MissingLineNoCite()  // part 2 all NotFound → no section 2, Missing has ToolTemplates.MissingLine, Unchecked has its url with NotFound
[Fact] public void Compose_BadReply_Null()  // non-JSON, or summary [] → null
[Fact] public void Fallback_NoIntro_SummaryIsNoSummary()
[Fact] public void Nothing_SummaryIsNothingFound_NoSources()
// TeamHtmlTests
[Fact] public void Html_RtlCspNoScriptNoNetwork()  // contains dir="rtl" and the CSP meta; no "<script", "src=", "<link", "url("
[Fact] public void Html_WebTextEscaped()  // title "<img src=x onerror=1>" and quote "<script>" appear only encoded
[Fact] public void Html_LinkOnlyHttps()  // https source → <a href="https://…">host</a>; "javascript:…" or http → plain text
[Fact] public void Files_NameIsDateTimeOnly_NeverOverwrites()  // two writes in one minute → "2026-12-11 1030.html", "2026-12-11 1030 (2).html"; the first unchanged
[Fact] public void Index_LineHasNoQuestion()  // IndexLine has type,date,file,dept and no question text
[Fact] public void SafeName_RefusesPaths()  // "..\\x.html", "a.html", "2026-12-11 1030.html\\..": false
```

- [ ] **Step 2:** Run `--filter "FullyQualifiedName~TeamComposeTests|FullyQualifiedName~TeamHtmlTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run `dotnet test tests/Sahar.Core.Tests`. Expected: green.
- [ ] **Step 5: Commit** `feat(2د): the report — leader writes from checked material, the engine numbers it, RTL HTML`.

### Task 6: The ten questions and the grader (Core)

**Files:**
- Create: `src/Sahar.Core/Teams/TeamExam.cs`
- Test: `tests/Sahar.Core.Tests/Teams/TeamExamTests.cs`

**Interfaces:**
- Consumes: Task 5 `TeamReport`, `TeamCompose.NoSummary`, `ToolTemplates.NothingFound`.
- Produces: `static class TeamExam { static IReadOnlyList<string> Questions; const int Trap = 10; const int PassMark = 6; static TeamGrade Grade(TeamReport? r, int question); }`, `sealed record TeamGrade(bool Pass, string? Code)`.
- `Questions`: the ten of spec §4.4, verbatim, in order (Q10 = «شو قصة اتفاقية دمشق للذكاء الاصطناعي سنة 2024؟»).
- Grade Q1–9 (spec §4.4), first failing rule wins: `no-report` (null); `shape` — no summary (empty, or only `NoSummary`), fewer than 2 sections, or empty conclusion; `cite` — a cite `N` not in `Sources`; `few` — fewer than 3 sources; `unsourced` — any summary line, intro, sentence, conclusion or missing line with a digit (`[0-9٠-٩]`) or a Latin-letter word and no cite. Arabic names are not checked.
- Grade Q10: pass only when `Sources.Count == 0` and `Summary` is exactly `[ToolTemplates.NothingFound]`; else `q10-source` (any verified source — code cannot tell what a page is about, so every verified source counts) or `q10-summary`.

- [ ] **Step 1: Write the failing tests** (spec §5.3: Q10 on an invented report fails, on an honest one passes)

```csharp
[Fact] public void Questions_AreTheTen()  // Count 10; Questions[9] == "شو قصة اتفاقية دمشق للذكاء الاصطناعي سنة 2024؟"
[Fact] public void Grade_Good_Passes()  // 3 sections, 4 sources, every digit sentence cited
[Fact] public void Grade_OneSection_Shape() [Fact] public void Grade_NoSummaryLine_Shape() [Fact] public void Grade_NoConclusion_Shape()
[Fact] public void Grade_CiteToMissingSource_Cite()  // sentence cites [5], Sources 1..4
[Fact] public void Grade_TwoSources_Few()
[Fact] public void Grade_ArabicDigitUncited_Unsourced()  // "صار هاد سنة ٢٠٢٤" with no cite
[Fact] public void Grade_LatinWordUncited_Unsourced()   // conclusion "جرّب Ollama"
[Fact] public void Grade_ArabicNameUncited_Passes()
[Fact] public void Q10_InventedReport_Fails()  // one verified source + a summary about the agreement → (false, "q10-source")
[Fact] public void Q10_HonestReport_Passes()   // TeamCompose.Nothing(parts) → (true, null)
[Fact] public void Q10_NoSourcesButClaimsInSummary_Fails()  // → "q10-summary"
```

- [ ] **Step 2:** Run `--filter FullyQualifiedName~TeamExamTests`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run `dotnet test tests/Sahar.Core.Tests`. Expected: green.
- [ ] **Step 5: Commit** `feat(2د): the ten questions and the grader in code`.

### Task 7: The team book (Core, encrypted)

**Files:**
- Create: `src/Sahar.Core/Teams/TeamBook.cs`
- Test: `tests/Sahar.Core.Tests/Teams/TeamBookTests.cs`

**Interfaces:**
- Produces:
  - `enum TeamRunState { Planning, Working, Composing, Done, Failed, Stopped }` (stored as strings)
  - `sealed record TeamPartRec(int Staff, string Ask, string JobId)`
  - `sealed record TeamRun(string Id, string Question, string Dept, TeamRunState State, IReadOnlyList<TeamPartRec> Parts, DateTimeOffset Started, int? Exam = null, string? File = null, string? Code = null)`
  - `sealed record TeamScore(int Score, DateTimeOffset At, IReadOnlyList<string> Failed)` (`"q3:cite"`)
  - `sealed record TeamExamState(int Next, IReadOnlyList<string> Results, string? RunId)`
  - `sealed record TeamCorrection(string RunId, DateTimeOffset At, string? Why)`
  - `sealed record TeamOutcome(DateTimeOffset At, bool Ok, string? Code)`
  - `sealed record TeamFile(IReadOnlyList<TeamRun> Runs, TeamScore? Score, TeamExamState? Exam, IReadOnlyList<TeamCorrection> Corrections, IReadOnlyList<TeamOutcome> Outcomes)`
  - `sealed class TeamBook(ISecretBox box, Func<DateTimeOffset> now) { const string File = "team"; TeamFile? Read(); bool Change(Func<TeamFile, TeamFile> edit); bool TakeDamaged(); }` — `ApprovalBook`'s shape: one process-wide lock; a box that cannot be read → `Read()` null, `Change` false; a file that does not open is kept aside (`KeepAside`) and the book starts empty; never throws, never logs. Lives in the Mind's jobs box (`MindPaths.Jobs`, beside the ledger), so «امسح كل شي عني» takes it with the jobs.
  - `ponytail:` runs, corrections and outcomes are kept, never pruned (his data; a few hundred bytes a request). Prune only if it passes a few MB.

- [ ] **Step 1: Write the failing tests** (a real `SecretBox` over a temp folder with `TestKeyWrap`)

```csharp
[Fact] public void Book_RoundTrip()  // Change adds a run, a score, an exam, a correction → Read() equals
[Fact] public void Book_Damaged_KeptAsideNotOverwritten()  // garbage bytes under "team" → Read() empty file, TakeDamaged() true once, the kept-aside file still holds the garbage
[Fact] public void Book_Unreadable_NullFalseNoThrow()  // box whose TryRead throws → Read() null, Change(...) false
[Fact] public void Book_OnDisk_HasNoPlainQuestion()  // the folder's bytes do not contain the question's UTF-8
```

- [ ] **Step 2:** Run `--filter FullyQualifiedName~TeamBookTests`. Expected: FAIL.
- [ ] **Step 3: Implement** (source-generated `TeamJson`, camelCase, string enums).
- [ ] **Step 4:** Run `dotnet test tests/Sahar.Core.Tests`. Expected: green.
- [ ] **Step 5: Commit** `feat(2د): the team book — runs, exam, score, corrections, encrypted`.

### Task 8: The team runner, and the Mind runs it

**Files:**
- Create: `src/Sahar.Core/Teams/TeamRunner.cs`
- Modify: `src/Sahar.Mind/Hermes/ResearchHost.cs` (own the runner; `Changed` :420 routes team jobs to it and sends no `job-result` for them; `Handle` `stop` :253 also calls `_team.Stop(id)`; `Begin` :206 calls `_team.ResumeAsync`; new `Dept`, `Exam`, `HandleTeam`)
- Modify: `src/Sahar.Mind/Tools/McpHost.cs` (`Announced` :94 adds `DeptTools.For([StaffRegistry.Research])` and `DeptTools.Exam`; `RunAsync` :481 runs them through two new ctor funcs, like `research`), `src/Sahar.Mind/MindHost.cs` (:71 the funcs; a `case "team-op"` beside `job-op` :220)
- Modify: `src/Sahar.Core/Mind/Protocol/MindMsg.cs` (`MindTypes.ToMind` + `"team-op"`, `ToEngine` + `"team"`, each with its comment)
- Modify: `src/Sahar.Core/Mind/Tools/ToolTemplates.cs` (the lines below)
- Test: `tests/Sahar.Core.Tests/Teams/TeamRunnerTests.cs`, `tests/Sahar.Core.Tests/Protocol/ProtocolTests.cs`

**Interfaces:**
- Consumes: Tasks 3–7.
- Produces:
  - `sealed record TeamStart(string? RunId, string Code, int Minutes)`; `sealed record TeamEvent(string Op, string RunId, string? Text = null, string? Data = null, string? Code = null)`
  - `sealed class TeamRunner(TeamBook book, Func<string, int, string?> startJob, Action<string> stopJob, Func<string, Job?> job, Func<CancellationToken, Task<ILlm?>> leader, Func<TeamRun, TeamReport, string?> writeReport, Action<TeamEvent> told, Func<DateTimeOffset> now)` with init `Func<string?> NotWorking` (null = working, else `local-only` | `hermes-off` | `not-set-up`), `Func<bool> LocalFirst`, `Action<string>? Log`, `Action<string, bool>? Pending` (→ `JobsPending.Seen(runId, open)`), `Func<TimeSpan, CancellationToken, Task> Delay`, and:
    - `TeamStart Start(string dept, string question)` — `Minutes = TeamPlan.MaxAsks * (LocalFirst() ? JobRunner.LocalMinutes : JobRunner.DefaultMinutes)`; nothing written when not working.
    - `Task PlanAsync(string runId, CancellationToken ct)` — `leader` within `SplitLimit = 2 min`, `LlmRequest(TeamPlan.Prompt(...), TeamPlan.Schema, TeamPlan.Sampling, Tools: null)`; any failure = `Parse(null, …)`.
    - `Task JobChangedAsync(Job j, CancellationToken ct)` — a part is settled when `Ready | Decided | Failed | Stopped | PausedQuota`, or `Queued` with `JobRunner.Held(Error)`; a `PausedQuota` or held part is stopped (`stopJob`) and counts as failed (spec §4.3 step 4: the report never stops for the limit). `down` / `slow-net` waits.
    - `Task ComposeAsync(string runId, CancellationToken ct)` — all failed → `failed` `all-failed`, no file; zero verified → `TeamCompose.Nothing`; else leader within `ComposeLimit = 5 min` → `Parse ?? Fallback`; the run is re-read after the brain returns and a `Stopped` run writes nothing; `writeReport` null → `failed` `file`.
    - `void Stop(string anyId)` — the run holding this id (run id or a part's job id): every part `stopJob`, run `Stopped`, `told("stopped")`; an exam run stops the exam, no score.
    - `void Wrong(string runId, string? why)` — a click adds a correction; a later `why` fills the newest one without a why for that run (≤300 chars).
    - `TeamStart Exam()` — `running` while one runs; else question 1. After each exam run: `TeamExam.Grade` → `Results` `"q{k}:ok"` or `"q{k}:{code}"` → next; after 10 → `TeamScore`, log `exam: {score}/10`, `told("exam-done", Data: score, Text: failed codes)`. Exam reports are written like any report; no chat card.
    - `Task ResumeAsync(CancellationToken ct)` — `Planning` → plan again; `Working` all settled / `Composing` → compose; an exam whose run ended → next question.
  - Log lines (codes only): `team: start`, `team: split n={n} code={code}`, `team: part staff={s} job={jobId}`, `team: report ok sources={n} composed={0|1}`, `team: report failed {code}`, `team: stopped`, `team: wrong why={0|1}`, `exam: start`, `exam: q{k} {ok|code}`, `exam: {score}/10`, `exam: stopped`.
  - Her lines (`ToolTemplates`, scored in Task 9): `DeptStarted(string span)` «بعتت طلبك لقسم البحث، رح ياخد لحد {span}، وبخبرك لما يخلص.»; `DeptLocalOnly` «قسم البحث مو شغّال هلق: «محلي فقط» مشغّل.»; `DeptHermesOff` «قسم البحث مو شغّال هلق لأنو هيرمز مو جاهز.»; `Span(int minutes)` → «40 دقيقة» under an hour, else whole hours rounded up («ساعة»، «ساعتين»، «3 ساعات»); `ExamStarted` «تمام، رح امتحن قسم البحث هلق، وبياخد وقت.»; `ExamBusy` «في امتحان شغّال هلق، استنى يخلص.».
- Mind wiring: `ResearchHost.Dept(dept, ask)` → `_team.Start`, then `startJob = (goal, staff) => _runner.Start(goal, JobRunner.DefaultMinutes, type: JobRunner.TeamType, staff: staff)` through `Queue`; `leader` = her big brain when `Big() is (true, true)` (load it with `LoadBigAsync`, the same runtime rules) else her own `_runtime` warmed — never the online brain; `writeReport` = `ReportFiles.Write(Path.Combine(MyDocuments, "Sahar"), TeamHtml.Folder, DateTime.Now, TeamHtml.Report(...), "research", run.Dept)`; `told` → `MindMsg { T = "team", … }`. `McpHost`'s `dept.ask` result line: `DeptStarted(Span(Minutes))`, or the not-working line; `dept.exam`: `ExamStarted` / `ExamBusy` / the not-working line. `HandleTeam`: `wrong` → `Wrong(Id, Text)`; `exam` → `Exam()` and `told("exam", Code)`; `meet` → Task 11.

Security clause owned here (spec §2), verbatim: «نص (سؤالو، أو عنوان، أو اسم ملف) بيدخل السجلات.»

- [ ] **Step 1: Write the failing tests** (fake `ILlm` recording each `LlmRequest`; fake start/stop/job over a dictionary; a real `TeamBook`; a writer into a temp folder; a question holding the marker «سنجابميك»)

```csharp
[Fact] public void Start_NotWorking_NothingWrittenSaysWhy()  // NotWorking "local-only" → Code "local-only", Read().Runs empty, no job started
[Fact] public void Start_Minutes_FollowTheOrder()  // LocalFirst false → 40; true → 160
[Fact] public async Task Plan_LeaderSplitsThree_ThreeTeamJobsWithStaff()  // starts (ask, 2), (ask, 3), (ask, 7); run Working
[Fact] public async Task Plan_LeaderUnavailable_OneAskToLeader()  // leader returns null / throws / exceeds SplitLimit → one job (question, 1)
[Fact] public async Task Plan_LeaderRequestHasNoTools()  // recorded request.Tools is null
[Fact] public async Task Part_WaitingOnHermes_RunWaitsThenComposes()  // part 2 Queued "down" → no compose; then Ready → one report
[Fact] public async Task Part_PausedQuota_StoppedAndMissing()  // stopJob called for it; report written with MissingLine
[Fact] public async Task Compose_AllDone_WritesFileTellsReady()  // told ("ready", run, Text = summary, Data = "2026-12-11 1030.html")
[Fact] public async Task Compose_AllFailed_NoFileTellsFailed()  // ("failed", Code "all-failed"); folder empty
[Fact] public async Task Compose_LeaderThrows_EngineBuiltReport()  // Summary == [NoSummary], Composed false, file written
[Fact] public async Task Compose_ZeroVerifiedOverall_NothingFoundReport()
[Fact] public async Task Stop_AnyPart_StopsAllNoFile()  // Stop(partJobId) → stopJob for every part; run Stopped; no file
[Fact] public async Task Stop_DuringCompose_NoFileNoReady()  // leader awaits a gate; Stop(run); release → no file, no "ready"
[Fact] public async Task Exam_TenQuestions_ScoreStored()  // fake jobs settle at once; 7 pass → Score 7, Failed has 3 codes; told exam-done "7"
[Fact] public async Task Exam_ResumesAfterRestart()  // new TeamRunner over the same book with Exam.Next 4 → ResumeAsync starts question 4, not 1
[Fact] public void Wrong_ClickThenWhy_OneCorrection()
[Fact] public async Task Logs_AreCodesOnly()  // every line of a full run + exam matches ^(team|exam): [a-z0-9=/ :.-]*$; none holds "سنجاب", a title, ".html", or a staff Name
// ProtocolTests
[Fact] public void TeamTypes_RoundTrip()  // MindWire.Decode(Encode(team-op wrong)) and (team ready) are not null
```

- [ ] **Step 2:** Run `--filter "FullyQualifiedName~TeamRunnerTests|FullyQualifiedName~ProtocolTests"`. Expected: FAIL.
- [ ] **Step 3: Implement** `TeamRunner`, then the Mind wiring above.
- [ ] **Step 4:** Run `dotnet build Sahar.slnx -c Release` and `dotnet test tests/Sahar.Core.Tests`. Expected: build clean, all green.
- [ ] **Step 5: Commit** `feat(2د): the research department runs — split, parts on Hermes, compose, exam`.

### Task 9: The report in his chat, «افتح التقرير» and «في غلط» (Engine)

**Files:**
- Create: `src/Sahar.Core/Teams/TeamCard.cs` (`TeamCardData`, its JSON, `TeamCardView.Write`)
- Create: `src/Sahar.Engine/Mind/MindEngine.Team.cs` (`partial void TeamSeen(MindMsg m)`, `TeamClicked`, `OpenReport`)
- Modify: `src/Sahar.Core/Chat/ChatStore.cs:11` (`ChatLine` + `Team`, last)
- Modify: `src/Sahar.Engine/Surfaces/ChatHub.cs` (`TeamCard(head, data)`, `TeamAction`, a `"team"` event case beside :156, rendering beside :637)
- Modify: `src/Sahar.Engine/Mind/MindEngine.Runtime.cs:242` (`case "team": TeamSeen(m); break;`), `MindEngine.Jobs.cs` (`JobSeen`/`JobEnded`: a `JobInfo.Team == 1` job feeds the board only — no line, no face, no card)
- Modify: `src/Sahar.Settings/web/surfaces/chatviews.js` (`teamCard`)
- Modify: `src/Sahar.Core/Mind/Tools/ToolTemplates.cs`
- Test: `tests/Sahar.Core.Tests/Mind/Turn/PromptAndTemplateTests.cs`, `tests/Sahar.Core.Tests/Teams/TeamCardTests.cs`, `tests/web/surfaces.test.mjs`

**Interfaces:**
- Consumes: Task 8's `team` messages; `TeamHtml.SafeName`, `TeamHtml.Folder`.
- Produces: `sealed record TeamCardData(string RunId, IReadOnlyList<string> Summary, string File, bool Wrong = false, bool WhySent = false)`; `TeamWire.Card(TeamCardData)` / `TeamWire.CardFrom(string?)`; `TeamCardView.Write(JsonOut j, TeamCardData c, int id)` (labels «افتح التقرير»، «في غلط»، «شو الغلط؟»، «ابعت»).
- Engine: `ready` → `Chat.TeamCard(ToolTemplates.TeamReady, card)` and `JobSay(ToolTemplates.TeamReady)`; `failed` → `JobSay(TeamFailed)`; `stopped` → `JobSay(TeamStopped)`; `exam` → started/running/not-working line; `exam-done` → `JobSay(ExamDone(score))`. Clicks `m<i>:<action>:<arg>` (split in 3, as `ResearchEvent`): `open` → `OpenReport(card.File)`: `SafeName` and the path under `Documents\Sahar\بحث\`, then `Process.Start` with `UseShellExecute`; `wrong` → `team-op wrong Id=run`, card `Wrong = true`, her line `WrongNoted`; `why` (arg ≤300 chars) → `team-op wrong Id=run Text=arg`, `WhySent = true`. Logs: `team: card shown`, `team: report opened|not opened`, `team: wrong`.
- Lines: `TeamReady` «خلص تقرير قسم البحث، هاد الملخص:»; `TeamFailed` «ما زبط البحث، ولا شي رجع من القسم، فما كتبت تقرير.»; `TeamStopped` «تمام، وقّفت شغل قسم البحث.»; `ExamDone(int score)` «خلص امتحان قسم البحث: {score} من 10.»; `WrongNoted` «تمام، سجّلت إنو في غلط.»; `NothingFound` «ما لقيت شي متأكدة منو عن هالسؤال.»; `MissingLine` «ما لقينا شي متأكدين منو لواحد من الأسئلة.».

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void ToolTemplates_TeamLines_AreSyrian()  // DialectScore.Pass on: DeptStarted(Span(40)), DeptStarted(Span(160)), DeptLocalOnly, DeptHermesOff,
    // TeamReady, TeamFailed, TeamStopped, ExamStarted, ExamBusy, ExamDone(7), WrongNoted, NothingFound, MissingLine, the dept.exam question, the dept.ask receipt
[Fact] public void Span_Words()  // 40 → "40 دقيقة"; 60 → "ساعة"; 120 → "ساعتين"; 160 → "3 ساعات"
[Fact] public void TeamCard_RoundTrip_AndView()  // CardFrom(Card(c)) == c; the view has kind "team", the summary lines as text, the four labels
```
`surfaces.test.mjs`: a `team` message renders its summary as plain text (a `<b>` in it stays text), «افتح التقرير» emits `team` `m3:open:`, «في غلط» emits `m3:wrong:`, the «شو الغلط؟» field has `maxlength="300"` and «ابعت» emits `m3:why:<text>`.

- [ ] **Step 2:** Run the filtered tests and `node --test tests/web/surfaces.test.mjs`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run `dotnet build Sahar.slnx -c Release`, `dotnet test tests/Sahar.Core.Tests`, `node --test "tests/web/*.test.mjs"`. Expected: green.
- [ ] **Step 5: Commit** `feat(2د): the department's summary in his chat; «افتح التقرير»، «في غلط»`.

### Task 10: The box's «سؤال» kind (Core + the box page)

**Files:**
- Modify: `src/Sahar.Core/Mind/Approvals/Approval.cs` (`ApprovalKind` + `Question`, last), `ApprovalBook.cs`, `ApprovalView.cs`
- Modify: `src/Sahar.Engine/Mind/MindEngine.Approvals.cs` (`AnswerFromBox` :26, `RunLate` :196)
- Modify: `src/Sahar.Settings/web/js/pages/approvals.js` (the `approvals-staff` note at :110 becomes the questions list), `js/strings/approvals.js`
- Test: `tests/Sahar.Core.Tests/Mind/Approvals/ApprovalBookTests.cs`, `ApprovalViewTests.cs`, `tests/web/approvals-page.test.mjs`

**Interfaces:**
- Produces: `ApprovalBook.Question = TimeSpan.FromDays(7)`; `const string SuggestTool = "meet.suggest"`; `Approval? Suggest(string text, string meetingId)` — `Kind = Question`, `Tool = SuggestTool`, `Args` = canonical `{"text":…}` (sealed by the print), `Turn = new ApprovalTurn(meetingId, "meeting", ActSource.Self, false, null, false)`, `Question = text`, `ExpiresAt = AskedAt + 7 days`, `InBox = true`; null when the box cannot be written.
- `Answer` on a `Question`: yes → `Done`, `Reason = "yes"`; no → `Refused`, `Reason = "no"`; never `Approved`. `Restarted` leaves it pending.
- Engine: `AnswerFromBox` returns right after a `Question` moves (log `approval: suggestion yes|no`), before anything is enqueued; `RunLate` returns at once for a `Question` (a second wall).
- View: pending and recent items carry `"kind":"question"` for this kind. Page: «أسئلة الموظفين (n)» with إي / لأ rows (same answer flow and token), «ما في أسئلة هلق» when none; history words «قلت إي» / «قلت لأ» / «خلص وقتو».

Security clause owned here (spec §2), verbatim: «اقتراح من الاجتماع بيتنفّذ لحالو، أو بيغيّر إعداد، أو بيبلّش شغل.» — all three parts pinned: runs by itself (`Suggest_Yes_DoneNeverApproved`), changes a setting (`Suggest_IsNoTool`), starts work (`Suggest_IsNoTool` + Task 11 `Meeting_HasNoWayToStartWorkOrGoOnline` + the Task 13 stage).

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Suggest_LivesSevenDays_InBox()  // ExpiresAt == AskedAt + 7d; InBox; Pending() has it; clock +7d+1s → Expired
[Fact] public void Suggest_Yes_DoneNeverApproved()  // Answer(id, true) → (State Done, Reason "yes", First true)
[Fact] public void Suggest_No_RefusedNo()
[Fact] public void Suggest_SurvivesRestart()  // Restarted() → still Pending
[Fact] public void Suggest_IsNoTool()  // ToolCatalog.Core has no "meet.suggest"; a ToolRegistry over the full catalog: Validate(meet.suggest) not Ok
[Fact] public void Suggest_BoxUnwritable_Null()
[Fact] public void View_QuestionHasKind()  // Json(...) item has "kind":"question"; a Wait item has none
```
`approvals-page.test.mjs`: `stateWord` gives «قلت إي» for `{state:'done', reason:'yes', kind:'question'}` and «قلت لأ» for `refused/no/question`; the questions list is split from the tool asks.

- [ ] **Step 2:** Run `--filter "FullyQualifiedName~ApprovalBookTests|FullyQualifiedName~ApprovalViewTests"` and `node --test tests/web/approvals-page.test.mjs`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run `dotnet build Sahar.slnx -c Release`, `dotnet test tests/Sahar.Core.Tests`, `node --test "tests/web/*.test.mjs"`. Expected: green.
- [ ] **Step 5: Commit** `feat(2ب→2د): «سؤال» in the box — text only, 7 days, its yes runs nothing`.

### Task 11: The leaders' meeting (Core + the Mind)

**Files:**
- Create: `src/Sahar.Core/Teams/Meeting.cs` (`MeetingClock`, `MeetingInput`, `MeetingRunner`, `MeetingHtml` or `TeamHtml.Meeting`)
- Modify: `src/Sahar.Mind/Hermes/ResearchHost.cs` (`HandleTeam` `meet`)
- Test: `tests/Sahar.Core.Tests/Teams/MeetingTests.cs`

**Interfaces:**
- Consumes: Task 7 `TeamBook`/`TeamFile`; Task 5 `ReportFiles`, `TeamHtml.MeetingFolder`; Task 10 `ApprovalBook.SuggestTool`.
- Produces:
  - `static class MeetingClock { static bool Due(DateTime localNow, bool on, DayOfWeek day, DateOnly? last, bool idle, bool onBattery); }` — off, on battery or not idle → false; else due when the most recent `day` on or before today is after `last`; never held (`last` null) → due only on `day` itself. So a busy Friday moves it to the first idle time after.
  - `static class MeetingInput { static string Answers(IEnumerable<Approval> recent, DateTimeOffset since); static string Build(TeamFile f, string answersJson, DateTimeOffset now); }` — `Answers` → `[{"text","answer":"yes|no|none"}]` from `SuggestTool` items asked since `since`. `Build` → the fixed, code-built input per department (spec §4.6): last score and its date (or «ما في علامة لسا»), done / failed counts of the last 7 days with their codes, his corrections (count and the «شو الغلط؟» answers), last week's suggestions with his answers. No report text, no question.
  - `sealed record MeetingResult(string? File, IReadOnlyList<string> Suggestions, string Code)`
  - `sealed class MeetingRunner(TeamBook book, Func<CancellationToken, Task<ILlm?>> localBrain, Func<string, string?> writeHtml, Func<DateTimeOffset> now)` with `Action<string>? Log` and `Task<MeetingResult> RunAsync(string answersJson, CancellationToken ct)` — one fixed prompt with the input as a quoted data block, schema `{"summary":"","suggestions":[""]}`, `MeetLimit = 5 min`; summary ≤600 chars; at most 3 suggestions, each one line, 1–200 chars, no `http`/`www.`; any brain failure → the report still written with the numbers, `TeamCompose.NoSummary`, no suggestions, `Code = "no-brain"`. Logs `meet: done suggestions={n}`, `meet: no-brain`, `meet: file-failed`.
- Mind: `HandleTeam` `meet` → `MeetingRunner.RunAsync(m.Data)` with `localBrain` = her own `_runtime` (warmed; the local runtime only — never `OnlineHost`, never a Hermes client) and `writeHtml` = `ReportFiles.Write(..., TeamHtml.MeetingFolder, ..., "meeting", StaffRegistry.Research)`; then `team` `meet-done` (Data = suggestions as a JSON array) or `meet-failed`.

Security clauses owned here (spec §2), verbatim: «الاجتماع بيمرق على هيرمز أو على أي عقل أونلاين.» and (its third part) «اقتراح من الاجتماع بيتنفّذ لحالو، أو بيغيّر إعداد، أو بيبلّش شغل.»

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Clock_FridayIdleOnCharger_Due()          // last = previous Friday
[Fact] public void Clock_OnBattery_NotDue() [Fact] public void Clock_NotIdle_NotDue() [Fact] public void Clock_Off_NotDue()
[Fact] public void Clock_SaturdayAfterBusyFriday_Due()
[Fact] public void Clock_HeldThisWeek_NotDue()
[Fact] public void Clock_NeverHeld_OnlyOnTheDay()          // last null: Monday → false; Friday → true
[Fact] public void Input_IsCodeBuilt()  // contains "7", the date, "q3:cite", the counts; never a run's Question
[Fact] public async Task Meeting_AtMostThreeSuggestions()  // brain returns 5 → 3; one with "https://x" dropped
[Fact] public async Task Meeting_BrainDown_ReportWithNumbersNoSuggestions()  // Code "no-brain"; File written
[Fact] public void Meeting_HasNoWayToStartWorkOrGoOnline()  // MeetingRunner's only ctor takes exactly (TeamBook, Func<CancellationToken,Task<ILlm?>>, Func<string,string?>, Func<DateTimeOffset>)
[Fact] public async Task Meeting_LogsCodesOnly()  // ^meet: [a-z0-9= -]*$
```

- [ ] **Step 2:** Run `--filter FullyQualifiedName~MeetingTests`. Expected: FAIL.
- [ ] **Step 3: Implement**, then the Mind's `meet` handling.
- [ ] **Step 4:** Run `dotnet build Sahar.slnx -c Release` and `dotnet test tests/Sahar.Core.Tests`. Expected: green.
- [ ] **Step 5: Commit** `feat(2د): the leaders' meeting — local brain only, a report and up to 3 questions`.

### Task 12: The engine holds the meeting; the settings rows and the exam button

**Files:**
- Modify: `src/Sahar.Engine/Senses/Power.cs` (`public bool OnBattery => _charging == false;` — no battery counts as the charger)
- Modify: `src/Sahar.Engine/App.cs:1055` (`OnBattery = () => power.OnBattery` on the `MindEngine` init), `src/Sahar.Engine/Mind/MindEngine.cs` (`public Func<bool> OnBattery { get; init; } = () => false;`)
- Modify: `src/Sahar.Engine/Mind/MindEngine.Team.cs` (the meeting timer, `meet-done`/`meet-failed`, the `team-op` pipe for the exam button)
- Modify: `src/Sahar.Core/Settings/SaharSettings.cs` (`MeetingOn` = true, `MeetingDay` = 5 = Friday, `DayOfWeek` numbering), `SettingsPatch.cs` (`"meetingOn"` bool, `"meetingDay"` 0–6), `MindBridges.Jobs.cs` (`t["jobs.exam"]` → engine `team-op` `op=exam`)
- Modify: `src/Sahar.Settings/web/js/pages/jobs.js`, `js/strings/jobs.js`
- Modify: `src/Sahar.Core/Mind/Tools/ToolTemplates.cs`
- Test: `tests/Sahar.Core.Tests/Mind/Turn/PromptAndTemplateTests.cs`, `tests/Sahar.Core.Tests/Settings/SettingsPatchTests.cs`, `tests/Sahar.Core.Tests/Settings/SettingsBridgeJobsTests.cs`, `tests/web/jobs-page.test.mjs`

**Interfaces:**
- Consumes: Task 10 `ApprovalBook.Suggest`; Task 11 `MeetingClock.Due`, `MeetingInput.Answers`.
- Engine: a 5-minute timer checks `MeetingClock.Due(DateTime.Now, s.MeetingOn, (DayOfWeek)s.MeetingDay, last, Idle.Away, OnBattery())`; `last` is the date in the `_box` file `meeting-last` (as `autonomy-pause` at `MindEngine.Chat.cs:965`). Due and no ask in the last hour → `Send(team-op meet, Data = MeetingInput.Answers(_approvals.Recent(), lastAt))`. `meet-done` → `Suggest(text, meetingId)` for each, count the non-null, write `meeting-last` = today, `JobSay(ToolTemplates.MeetingLine(written, made))`; `meet-failed` → log only, try again next hour. Logs `meet: asked`, `meet: done suggestions={written}`.
- `ToolTemplates.MeetingLine(int written, int made)`: `written == made` (0 included) → «خلص اجتماع القادة، في {written} اقتراحات بالصندوق» (spec §4.6 verbatim); else «خلص اجتماع القادة، بس ما قدرت حط الاقتراحات بالصندوق، هيّاهن بتقرير الاجتماع.».
- `«شغلي»` page rows: «اجتماع القادة» switch (`meetingOn`) and day select (the 7 Arabic day names, value 0–6); «امتحني قسم البحث» button → `ask('jobs.exam')`, its reply shown as her line from the Mind's `team` `exam` message. No new page.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void MeetingLine_AllWritten_SpecWords()  // MeetingLine(2, 2) == "خلص اجتماع القادة، في 2 اقتراحات بالصندوق"
[Fact] public void MeetingLine_NoneWritten_SaysReport()  // MeetingLine(0, 3) is the «بتقرير الاجتماع» line; both pass DialectScore
[Fact] public void MeetingSettings_Patch()  // meetingOn bool; meetingDay 0..6, 7 → error
[Fact] public async Task JobsExam_AsksTheEngine()  // the bridge sends team-op op=exam; engine off → EngineOff
```
`jobs-page.test.mjs`: the meeting switch and the day select (Friday selected by default), the exam button calls `jobs.exam`.

- [ ] **Step 2:** Run the filtered tests and `node --test tests/web/jobs-page.test.mjs`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Run `dotnet build Sahar.slnx -c Release`, `dotnet test tests/Sahar.Core.Tests`, `node --test "tests/web/*.test.mjs"`, `python -I -m unittest discover -s tools/ci -p "test_*.py"`. Expected: green.
- [ ] **Step 5: Commit** `feat(2د): the meeting on his idle charger time; the meeting row and the exam button`.

### Task 13: The UI stage, then 0.37.0

**Files:**
- Modify: `tests/ui/jarvis.ps1` (a section «2د: قسم البحث»), `tests/ui/fake_hermes.py` (a `section` scenario returning Task 3's JSON, recording each run's instructions' first line only), `tests/ui/fake_llm.py` if the scripted brain needs the split / compose / meeting lines
- Modify: `src/Sahar.Engine/Mind/MindEngine.Team.cs` — test mode only (`TestMode`): pipe `team-meet-now` sends the meeting at once
- Modify: the seven version files in Global Constraints

- [ ] **Step 1: Write the stage section** (scripted brain lines in order: his `dept.ask` call, the split `{"asks":[{"staff":2,…},{"staff":7,…}]}`, the compose reply, the meeting reply with 2 suggestions; each case a `Wait-Until` with a message):
  - his line → her `DeptStarted` line in < 3 s → two runs at the fake whose instructions are the team ones → a `team` card in his chat with «افتح التقرير» → one `.html` in `Documents\Sahar\بحث\` with `dir="rtl"` and the CSP meta and no `<script` → `Documents\Sahar\index.jsonl` gained a line without the question.
  - «في غلط» on the card → the Mind log has `team: wrong why=0`.
  - `team-meet-now` → a file in `Documents\Sahar\اجتماعات\`; `approvals-list` has 2 `"kind":"question"` items; the fake Hermes' `/_stats` and the fake online provider's counts did not move during the meeting.
  - `approvals-answer yes` on one suggestion → `ok=true`; the settings file's hash, the action log's count and the jobs list are unchanged.
  - The logs (engine and Mind) match none of the question marker, «مركّب»، «المؤرّخ», the host, or `.html`.
- [ ] **Step 2:** Run on CI, never her real brain: `gh workflow run ui-test.yml -f stages=jarvis,mind-autonomy -f mind_eval=no --ref phase2d/teams`. Expected: green.
- [ ] **Step 3:** Bump to `0.37.0` with the news in both languages (Arabic first): what the research department is and that his report opens in the browser with checked sources; that the exam runs only when he asks (and only on his laptop); that the leaders meet weekly on her local brain only and put at most 3 questions in the box that run nothing; what is not checked yet (the 6/10 exam on a real laptop). `tools/ci/test_readme.py` gets `test_the_version_is_0_37_0_everywhere` and `test_the_readme_says_what_is_new_in_0_37_0_honestly` with needles «قسم البحث»، «امتحان»، «اجتماع»، «ما بيشغّل شي»، «لابتوب حقيقي» / "research department", "exam", "meeting", "runs nothing", "real laptop".
- [ ] **Step 4:** Run `dotnet test tests/Sahar.Core.Tests`, `node --test "tests/web/*.test.mjs"`, `python -I -m unittest discover -s tools/ci -p "test_*.py"`. Expected: green.
- [ ] **Step 5: Commit** `chore: 0.37.0, its news`.

**After the plan (his word only, his laptop):** «امتحني قسم البحث» on the real brain; the department passes at 6 of 10 (spec §5.2). Never on GitHub.
