# Sahar code review before phase three — plan

**Goal:** Review all of Sahar's code before phase three.
- Delete what is dead.
- Clean what needs cleaning.
- Turn what needs fixing into a list for Ahmed to choose from. Nothing on that list is fixed without his «صلّح».

**Why:** Ahmed's words (12/12): «إذا في كود ميت مسحو، إذا في شي بدو تنضيف نضفو، وإذا في شي بدو تصليح جهزلي القائمة».

**Scope:** `src/` (about 87,000 lines: Core 40k, Engine 30k, Settings 11k, Mind 6k, Link 0.2k), its tests, and `tools/`.

## The rules for this work

- **Deletion and cleanup only, on its own branch.** No behaviour change, no refactor in the same step («clean first, refactor later»).
- **A fix that changes behaviour does not go in.** It goes on the list, with its cause, its place in the code and a proposed fix.
- **Nothing is deleted without proof:**
  - a search for references across src, tests, tools and the web files;
  - a check for indirect calls by name (the pipe, `Register("…")`, the JSON names, the JS and HTML, the UI test scripts);
  - a full local test run after each batch.
- **Code that only its own test uses counts as dead.** A test of code that no user path reaches proves nothing.
  - Observation 24: trace from the button or phrase inward, not from the handler outward.
- **Nothing outside the repo:** no models and no logs. Ahmed's files in `D:\Sahar` are never opened.
- **Merging into main** waits for Ahmed's word after GitHub passes.

## The stages

1. **The build's own checks.** Turn on the unused-code checks for one temporary build (a `.editorconfig` that is not saved):
   - IDE0051 / IDE0052: private members never used or never read;
   - IDE0060: unused parameters;
   - IDE0005: unused usings;
   - CS0169 / CS0414: unused fields.
2. **Unused names across projects.** A script counts every type and method name in `src`. Each name that has no reference outside its declaration lands in one of three piles:
   - unused anywhere;
   - used only by its own test;
   - called indirectly by name (keep).
3. **The web files** (`src/Sahar.Settings/web`): JS functions that nothing calls, and files that no page loads.
4. **Bug and over-complication review.** Parallel reviewers, one per area:
   - Core/Mind;
   - Core everything else;
   - Engine;
   - Mind with Link;
   - Settings with its web files.

   Each reviewer brings its findings with the place in the code and the evidence.
   - Bug type to hunt for: things nothing holds, like the 9 timers.
   - Every user action is traced from its button inward (observation 24).
5. **Deletion**, batch by batch, with a test run after each. Then GitHub (`-f mind_eval=no`).
6. **The list:** in Arabic, ranked by severity.
   - Each item: what is wrong, where, what it does to Ahmed, the proposed fix.
   - The 9 timers are at the top.

## What counts as dead (deleted)

- A type, method, field or file with zero references (by text or by name) in src, tests, tools and the web files.
- Code that only its own test references, and that no button, phrase, pipe or JSON reaches. It goes, together with its test.

## What is not deleted (kept even though it looks unused)

- Anything called by name: pipe commands, JSON keys, WinRT/COM callbacks, `[JsonSerializable]`, P/Invoke.
- Anything a UI test script calls.
- Anything Ahmed asked to keep for later.
