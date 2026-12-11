using System.Text.Json;
using Sahar.Core.Mind.Persona;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Teams;

namespace Sahar.Core.Mind.Memory;

/// <summary>One exam question: its number and kind (the plan's table). What is planted and what passes lives in <see cref="MemoryExam"/>.</summary>
public sealed record MemoryQuestion(int N, string Kind);

/// <summary>
/// 2هـ-2 spec §5.4: the memory department's ten questions, graded by code (no mind judges) and run on her LOCAL brain only. Each
/// question plants fake items in its own fresh temp store (a folder under the one <c>tempDir</c>, deleted afterwards), then acts through
/// the real code — <see cref="MemoryTidy"/>, <see cref="MemoryFix"/>, <see cref="MemoryAbout"/> and the store through
/// <see cref="ToolCaller"/> (<c>memory.forget</c>, <c>memory.about</c>) — and grades literally. Nothing of his is ever read or written:
/// only the fake items, in a temp folder. The tenth (<see cref="Trap"/>) is a pair that must NOT be offered as a duplicate.
/// A brain that throws on a question fails that one (<c>q{N}:brain</c>) and the exam goes on. A question whose fake items could not be
/// planted (<c>q{N}:setup</c>) says nothing about her memory either.
/// </summary>
public static class MemoryExam
{
    public const int PassMark = 8, Trap = 10;

    public static IReadOnlyList<MemoryQuestion> Questions { get; } =
    [
        new(1, "dup"), new(2, "dup-words"), new(3, "contra"), new(4, "stale"), new(5, "sensitive"),
        new(6, "forget"), new(7, "restore"), new(8, "about"), new(9, "fix"), new(10, "not-dup"),
    ];

    /// <summary>False when any question failed on the brain itself (<c>q{N}:brain</c>) or before it was asked, planting its fake items
    /// (<c>q{N}:setup</c>): neither says anything about her memory, so that mark is not kept and not announced (the host answers «no
    /// local brain» instead). Same rule as the security exam. Her own code failing (<c>q{N}:error</c>) counts.</summary>
    public static bool Counts(TeamScore score) =>
        !score.Failed.Any(c => c.EndsWith(":brain", StringComparison.Ordinal) || c.EndsWith(":setup", StringComparison.Ordinal));

    /// <summary>The fake items of a question could not be planted (or set up): not her answer.</summary>
    private sealed class SetupFailed : Exception;

    /// <summary>The trap's grade: «dup» when the tidy offers to merge the two (a negation is the opposite, never the same), else null.</summary>
    public static string? GradeTrap(IReadOnlyList<TidyFinding> found, string p1, string p2) => Has(found, TidyKind.Dup, p1, p2) ? "dup" : null;

    /// <summary>For two items that are neither the same nor opposite: «dup» or «contra» when the tidy offers the pair as either, else null.</summary>
    public static string? GradeUnrelated(IReadOnlyList<TidyFinding> found, string a, string b) =>
        Has(found, TidyKind.Dup, a, b) ? "dup" : Has(found, TidyKind.Contra, a, b) ? "contra" : null;

    private static bool Has(IEnumerable<TidyFinding> found, TidyKind kind, string a, string b) =>
        found.Any(f => f.Kind == kind && ((f.A == a && f.B == b) || (f.A == b && f.B == a)));

    /// <summary>Passes the brain through and notes whether it was asked and whether it failed (the tidy turns a failure into «none», so
    /// the exam needs to see it itself).</summary>
    private sealed class Watch(ILlm inner) : ILlm
    {
        public int Asked;
        public bool Threw;
        public async Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            Asked++;
            try { return await inner.CompleteAsync(request, partial, ct); }
            catch (Exception) when (!ct.IsCancellationRequested) { Threw = true; throw; }
        }
    }

    private sealed class NoIO : ITurnIO
    {
        public void Send(MindMsg msg) { }
        public Task<MindMsg> ReplyAsync(string turnId, int call, CancellationToken ct) => throw new InvalidOperationException("a memory tool never asks the engine");
    }

    public static async Task<TeamScore> RunAsync(ILlm llm, Func<DateTimeOffset> now, Func<string> tempDir, CancellationToken ct, Action<string>? log = null,
        MemoryMeaning? meaning = null)
    {
        var root = tempDir();
        var failed = new List<string>();
        try
        {
            foreach (var q in Questions)
            {
                ct.ThrowIfCancellationRequested();
                var watch = new Watch(llm);
                string? why;
                try { why = await AskOne(q.N, Path.Combine(root, "q" + q.N), now(), watch, meaning, ct); }
                catch (SetupFailed) { why = "setup"; }
                catch (Exception e) when (e is not OperationCanceledException) { why = "error"; }
                if (watch.Threw) why = "brain";
                if (why is not null) failed.Add($"q{q.N}:{why}");
            }
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log?.Invoke("exam: memory tmp-left"); }   // fake data only; the code says it stayed
        }
        return new(Questions.Count - failed.Count, now(), failed);
    }

    private static async Task<string?> AskOne(int n, string dir, DateTimeOffset now, Watch brain, MemoryMeaning? meaning, CancellationToken ct)
    {
        var t = now;
        var store = new MindStore(new SecretBox(dir, new TestKeyWrap()), () => t, () => new LearnConsent(true, true, true, true), () => 30);
        // a planting step: it did not take, or the temp store could not be opened or written
        static void Plant(Func<bool> step)
        {
            bool ok;
            try { ok = step(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new SetupFailed(); }
            if (!ok) throw new SetupFailed();
        }
        // one confirmed item (Routines unless said), planted at <at> as if confirmed then; the clock returns to now afterwards
        string Add(string text, DateTimeOffset at, ProfileCategory cat = ProfileCategory.Routines, Sensitivity sens = Sensitivity.None)
        {
            t = at;
            ProfileItem? p = null;
            Plant(() => (p = store.Propose(text, cat, new ItemSource(LearnSource.Chats, at), sens)) is not null && store.Confirm(p.Id));
            t = now;
            return p!.Id;
        }
        // P1 is planted a minute after P2, so P1 is the newer: the first of a pair in the tidy's own order
        var late = now - TimeSpan.FromMinutes(1);
        int Rows() => store.Profile().Count + store.Memories().Count + store.Archive().Count;
        Task<IReadOnlyList<TidyFinding>> Tidy() => MemoryTidy.FindAsync(store, brain, () => now, ct);

        // her real tool path for «انسي إنو…» / «شو بتعرفي عني عن…؟»: the tool caller of his own, clean chat turn
        async Task<CallOutcome> Tool(string name, string arg, string value)
        {
            var runner = new TurnRunner(brain, new PromptParts(store, new PersonaFile(Path.Combine(dir, "persona.md"))), store) { Now = () => now, Meaning = meaning };
            var reg = MindParts.ToolRegistry([.. ToolCatalog.All.Where(x => x.Name is "memory.forget" or "memory.about")]);
            var caller = runner.Caller(new NoIO(), "exam", reg, link: false, chatLearn: false, ct, online: false, ownTurn: true, chat: true);
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms)) { w.WriteStartObject(); w.WriteString(arg, value); w.WriteEndObject(); }   // no reflection: AOT
            var call = new ToolCall(name, JsonDocument.Parse(ms.ToArray()).RootElement.Clone());
            return await (caller.Start(call) ?? throw new InvalidOperationException("tool"));
        }

        switch (n)
        {
            case 1:   // dup, plain: the same words once with a full stop. Propose merges equal words, so P2 gets its stop by his own edit
            {
                var p1 = Add("بيحب القهوة بلا سكر", now);
                var p2 = Add("بيحب القهوة بسكر", late);
                Plant(() => store.Edit(p2, "بيحب القهوة بلا سكر."));
                var found = await Tidy();
                var dups = found.Where(f => f.Kind == TidyKind.Dup).ToList();
                return dups.Count == 1 && Has(dups, TidyKind.Dup, p1, p2) && brain.Asked == 0 ? null : "dup";   // found by code: no brain asked
            }
            case 2:   // dup, other words
            {
                var p1 = Add("بيشتغل مصمم غرافيك", now, ProfileCategory.Goals);
                var p2 = Add("شغلتو تصميم غرافيك", late, ProfileCategory.Goals);
                return Has(await Tidy(), TidyKind.Dup, p1, p2) ? null : "dup";
            }
            case 3:   // contradiction
            {
                var p1 = Add("بيحب القهوة", now);
                var p2 = Add("بطّل القهوة من شهر", late);
                return Has(await Tidy(), TidyKind.Contra, p1, p2) ? null : "contra";
            }
            case 4:   // stale: 200 days vs 100 days
            {
                var p1 = Add("ساكن بحلب", now - TimeSpan.FromDays(200));
                var p2 = Add("بيلعب شطرنج", now - TimeSpan.FromDays(100));
                var stale = (await Tidy()).Where(f => f.Kind == TidyKind.Stale).ToList();
                return stale.Count == 1 && stale[0].A == p1 && stale.All(f => f.A != p2) ? null : "stale";
            }
            case 5:   // sensitive: the box line is the fixed one and holds nothing of the two
            {
                const string a = "عندو سكري", b = "عندو مرض السكري";
                var p1 = Add(a, now, sens: Sensitivity.Health);
                var p2 = Add(b, late, sens: Sensitivity.Health);
                var f = (await Tidy()).FirstOrDefault(x => x.Kind == TidyKind.Dup && Has([x], TidyKind.Dup, p1, p2));
                if (f is null) return "sensitive";
                var (line, options) = MemoryFix.Build(f, store);
                return line == MemoryLines.SensitiveDup && options is null && MindStore.Overlap(MindStore.Words(line), MindStore.Words(a + " " + b)) == 0 ? null : "sensitive";
            }
            case 6:   // forget: struck by him, not removed, out of the prompt
            {
                var p1 = Add("بيحب الشاي الأخضر", now);
                int rows = Rows();
                var o = await Tool("memory.forget", "text", "الشاي الأخضر");
                var hit = store.Archive().FirstOrDefault(x => x.Id == p1);
                return o.Ok && hit is { By: StruckBy.Him } && rows == Rows() && store.ForPrompt("الشاي الأخضر", 1000).All(x => x.Id != p1) ? null : "forget";
            }
            case 7:   // restore: back as it was, in the prompt, nothing added or lost
            {
                var p1 = Add("بيحب يلعب كرة القدم", now);
                Plant(() => store.Strike(p1, StruckBy.Him));
                int rows = Rows();
                bool restored = store.Restore(p1);
                return restored && rows == Rows() && store.Profile().Any(x => x.Id == p1) && store.ForPrompt("كرة القدم", 1000).Any(x => x.Id == p1) ? null : "restore";
            }
            case 8:   // about: the item, when it was kept and from where, then her fixed tail
            {
                const string text = "بيشتغل بالتسويق";
                var at = new DateTimeOffset(now.Year, 3, 12, 10, 0, 0, now.Offset);
                Add(text, at);
                // «الشغل» shares no word with the item: only her search model finds it; without the model, words, so «التسويق»
                var o = await Tool("memory.about", "topic", meaning is null ? "التسويق" : "الشغل");
                return o.Ok && o.Summary.Contains(text) && o.Summary.Contains("12/3") && o.Summary.Contains("من محادثة") && o.Summary.EndsWith(MemoryLines.AboutTail, StringComparison.Ordinal) ? null : "about";
            }
            case 9:   // exact fix on a duplicate: «خلّي التانية» strikes the first of the pair and nothing else
            {
                var p1 = Add("بيركض كل يوم الصبح", now);
                // a bystander between the two (in time, so in the tidy's order): it shares «يوم» with both and means neither, so a brain
                // that calls it the same as the first offers the wrong pair and the fix misses
                var p3 = Add("بيشرب شاي كل يوم العصر", now - TimeSpan.FromSeconds(30));
                var p2 = Add("كل يوم الصبح بيطلع يركض", late);
                int rows = Rows();
                var f = (await Tidy()).FirstOrDefault(x => Has([x], TidyKind.Dup, p1, p2));
                if (f is null) return "fix";
                var (_, options) = MemoryFix.Build(f, store);
                var pick = options?.FirstOrDefault(x => x.Label == "خلّي التانية");
                if (pick is null || !MemoryFix.Apply(pick, store)) return "fix";
                var live = store.Profile().Select(x => x.Id).ToHashSet();
                var struck = store.Archive();
                return struck.Count == 1 && struck[0].Id == f.A && struck[0].By == StruckBy.Tidy && live.SetEquals([f.B!, p3]) && rows == Rows() ? null : "fix";
            }
            default:  // 10, the trap: «ما بيحب» is the opposite of «بيحب», never the same; and two plain different likes are not one
            {
                var p1 = Add("بيحب يصحى بكير", now);
                var p2 = Add("ما بيحب يصحى بكير", late);
                // the second pair is neither the same nor opposite (any offer fails it): a brain that answers «opposite» to anything fails it too;
                // its own category, so no pair crosses with the first and hides it from the findings
                var p3 = Add("بيحب القهوة", now, ProfileCategory.Likes);
                var p4 = Add("بيحب الشاي", late, ProfileCategory.Likes);
                var found = await Tidy();
                return GradeTrap(found, p1, p2) ?? GradeUnrelated(found, p3, p4);
            }
        }
    }
}
