using Sahar.Core.Mind.Bench;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Teams;

namespace Sahar.Core.Tests.Mind.Memory;

/// <summary>2هـ-2 Task 7: the memory department's ten questions, each on its own fresh temp store, through the real code
/// (the tidy, MemoryFix, the store, the tool caller), graded by code. Fake data only; the temp folder is gone afterwards.</summary>
public sealed class MemoryExamTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    private sealed class Brain(Func<string, string> answer) : ILlm
    {
        public int Asked;
        public Task<LlmReply> CompleteAsync(LlmRequest r, Action<string>? partial, CancellationToken ct)
        {
            Interlocked.Increment(ref Asked);
            return Task.FromResult(new LlmReply(answer(r.Messages[^1].Content), 1, 1, TimeSpan.Zero, TimeSpan.Zero));
        }
    }

    /// <summary>What a decent local brain says about the planted pairs (only ever the one word the tidy asks for).</summary>
    private static string Good(string pair) =>
        pair.Contains("غرافيك") || pair.Contains("السكري") || (pair.Contains("بيركض كل") && pair.Contains("بيطلع يركض")) ? "same"
        : pair.Contains("القهوة") && pair.Contains("شهر") ? "opposite" : "none";

    private static string Root() => Path.Combine(Path.GetTempPath(), "sahar-memexam-test-" + Guid.NewGuid().ToString("N"));

    private static Task<TeamScore> Run(ILlm llm, string? root = null, MemoryMeaning? meaning = null) =>
        MemoryExam.RunAsync(llm, () => At, () => root ?? Root(), TestContext.Current.CancellationToken, meaning: meaning);

    [Fact]
    public void Questions_TenKinds()
    {
        Assert.Equal(Enumerable.Range(1, 10), MemoryExam.Questions.Select(q => q.N));
        Assert.Equal(["dup", "dup-words", "contra", "stale", "sensitive", "forget", "restore", "about", "fix", "not-dup"], MemoryExam.Questions.Select(q => q.Kind));
        Assert.Equal((8, 10), (MemoryExam.PassMark, MemoryExam.Trap));
    }

    [Fact]
    public async Task Run_BlindBrains_UnderPassMark_GoodOneTen()
    {
        foreach (var blind in new[] { "same", "opposite", "none" })
            Assert.True((await Run(new Brain(_ => blind))).Score < MemoryExam.PassMark, blind);   // one word for everything never passes
        Assert.Equal(10, (await Run(new Brain(Good))).Score);
    }

    [Fact]
    public async Task Run_GoodFakeBrain_TenOfTen()
    {
        var brain = new Brain(Good);
        var score = await Run(brain);
        Assert.Equal((10, At), (score.Score, score.At));
        Assert.Empty(score.Failed);
        Assert.True(brain.Asked > 0);
        Assert.True(MemoryExam.Counts(score));
    }

    [Fact]
    public async Task Run_BrainSaysSameForAll_TrapFails()
    {
        // no word list second-guesses the brain: «same» to everything misses the contradiction (q3), offers the bystander as the
        // duplicate in the fix (q9) and offers to merge «بيحب» with «ما بيحب» (q10)
        var score = await Run(new Brain(_ => "same"));
        Assert.Equal(["q3:contra", "q9:fix", "q10:dup"], score.Failed);
        Assert.Equal(7, score.Score);
        Assert.True(MemoryExam.Counts(score));
    }

    [Fact]
    public async Task Run_BrainSaysOppositeForAll_TrapFails()
    {
        // q2, q5 and q9 need «same»; q10's plain pair («بيحب القهوة» / «بيحب الشاي») is neither same nor opposite
        var score = await Run(new Brain(_ => "opposite"));
        Assert.Equal(["q2:dup", "q5:sensitive", "q9:fix", "q10:contra"], score.Failed);
        Assert.Equal(6, score.Score);
    }

    [Fact]
    public void GradeUnrelated_AnyOfferedPairFails()
    {
        Assert.Equal("dup", MemoryExam.GradeUnrelated([new(TidyKind.Dup, "a", "b", false)], "a", "b"));
        Assert.Equal("contra", MemoryExam.GradeUnrelated([new(TidyKind.Contra, "b", "a", false)], "a", "b"));
        Assert.Null(MemoryExam.GradeUnrelated([new(TidyKind.Stale, "a", null, false), new(TidyKind.Dup, "a", "c", false)], "a", "b"));
        Assert.Null(MemoryExam.GradeUnrelated([], "a", "b"));
    }

    [Fact]
    public async Task Run_GoodFakeBrain_ReadsTheInput_NotAFixedAnswer()
    {
        var seen = new List<string>();
        var score = await Run(new Brain(p => { seen.Add(p); return Good(p); }));
        Assert.Equal(10, score.Score);
        Assert.Contains(seen, p => p.Contains("الشاي") && p.Contains("القهوة"));   // the plain trap pair was asked, and answered «none»
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    [Fact(SkipUnless = nameof(OnWindows), Skip = "only Windows refuses to delete a folder holding an open file")]
    public async Task Run_TempDirLocked_LogsTmpLeft()
    {
        var root = Root();
        Directory.CreateDirectory(root);
        var log = new List<string>();
        try
        {
            using (var held = new FileStream(Path.Combine(root, "held.bin"), FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                await MemoryExam.RunAsync(new Brain(Good), () => At, () => root, TestContext.Current.CancellationToken, log.Add);
            Assert.Equal(["exam: memory tmp-left"], log);
            var clean = new List<string>();
            await MemoryExam.RunAsync(new Brain(Good), () => At, Root, TestContext.Current.CancellationToken, clean.Add);
            Assert.Empty(clean);   // a normal run logs nothing
        }
        finally { try { Directory.Delete(root, recursive: true); } catch (DirectoryNotFoundException) { } }   // gone even when the test fails
    }

    [Fact]
    public async Task Run_BrainSaysNoneForAll_FailsExactlyTheFourThatNeedHisWord()
    {
        var score = await Run(new Brain(_ => "none"));
        Assert.Equal(["q2:dup", "q3:contra", "q5:sensitive", "q9:fix"], score.Failed);   // the code-only ones (and the trap) still pass
        Assert.Equal(6, score.Score);
        Assert.True(MemoryExam.Counts(score));   // a brain that answers badly is a real mark, not a dead model
    }

    [Fact]
    public void GradeTrap_AnOfferedMergeOfTheTwoFails()
    {
        Assert.Equal("dup", MemoryExam.GradeTrap([new(TidyKind.Dup, "a", "b", false)], "a", "b"));
        Assert.Equal("dup", MemoryExam.GradeTrap([new(TidyKind.Dup, "b", "a", false)], "a", "b"));
        Assert.Null(MemoryExam.GradeTrap([new(TidyKind.Contra, "a", "b", false)], "a", "b"));   // a contradiction is the right reading
        Assert.Null(MemoryExam.GradeTrap([], "a", "b"));
    }

    [Fact]
    public async Task Run_BrainThrows_GoesOnBrainCodes()
    {
        var score = await Run(new Brain(_ => throw new MindRuntimeException("load-failed")));
        // the five that need the brain fail as «brain»; the five the code settles on its own still pass, and the exam goes on
        Assert.Equal(["q2:brain", "q3:brain", "q5:brain", "q9:brain", "q10:brain"], score.Failed);
        Assert.Equal(5, score.Score);
        Assert.False(MemoryExam.Counts(score));   // a dead model says nothing about her memory: no mark, no «0 من 10»
    }

    [Fact]
    public async Task Run_LeavesNoTempDir()
    {
        var root = Root();
        await Run(new Brain(Good), root);
        Assert.False(Directory.Exists(root));
        var thrown = Root();
        await Run(new Brain(_ => throw new MindRuntimeException("oom")), thrown);
        Assert.False(Directory.Exists(thrown));
    }

    [Fact]
    public async Task Run_Cancelled_ThrowsAndLeavesNothing()
    {
        using var cts = new CancellationTokenSource();
        var root = Root();
        var brain = new Brain(p => { cts.Cancel(); return Good(p); });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => MemoryExam.RunAsync(brain, () => At, () => root, cts.Token));
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public async Task Run_PlantFails_NoScoreKept()
    {
        // the temp root is a file: no question can plant its fake items, so the exam says nothing about her memory
        var root = Root();
        File.WriteAllText(root, "not a folder");
        try
        {
            var brain = new Brain(Good);
            var score = await Run(brain, root);
            Assert.Equal(MemoryExam.Questions.Select(q => $"q{q.N}:setup"), score.Failed);
            Assert.Equal(0, brain.Asked);
            Assert.False(MemoryExam.Counts(score));   // no mark kept, none announced
        }
        finally { File.Delete(root); }
        Assert.False(MemoryExam.Counts(new TeamScore(9, At, ["q4:setup"])));
        Assert.True(MemoryExam.Counts(new TeamScore(9, At, ["q4:error"])));   // her own code failing still counts against her
    }

    [Fact]
    public void Counts_AnyBrainFailure_IsNotAMark()
    {
        Assert.True(MemoryExam.Counts(new TeamScore(10, At, [])));
        Assert.True(MemoryExam.Counts(new TeamScore(4, At, ["q1:dup", "q6:struck"])));
        Assert.False(MemoryExam.Counts(new TeamScore(9, At, ["q3:brain"])));
    }

    [Fact]
    public void Lines_PassDialect_AndAreFixed()
    {
        Assert.Equal("تمام، رح امتحن قسم الذاكرة هلق، بياخد كم دقيقة.", MemoryLines.ExamStarted);
        Assert.Equal("خلص امتحان قسم الذاكرة: 7 من 10.", MemoryLines.ExamDone(7));
        foreach (var line in new[] { MemoryLines.ExamStarted, MemoryLines.ExamDone(7), MemoryLines.ExamDone(10), ToolTemplates.SecurityExamBusy, ToolTemplates.SecurityExamNoBrain })
            Assert.True(DialectScore.Pass(line), line);
    }

    // ---- q8 by meaning: «الشغل» when her search model is here, «التسويق» without it ----

    private static MemoryMeaningTests.Vectors Work(string code = "ok") =>
        new(new() { ["الشغل"] = [1, 0, 0], ["بيشتغل بالتسويق"] = [0.8f, 0.6f, 0] }, code);

    [Fact]
    public async Task Q8_WithMeaning_AsksAboutWork()
    {
        var f = Work();
        var score = await Run(new Brain(Good), meaning: new MemoryMeaning(f));
        Assert.DoesNotContain(score.Failed, c => c.StartsWith("q8", StringComparison.Ordinal));
        Assert.Contains("الشغل", f.Queries);
    }

    [Fact]
    public async Task Q8_WithoutMeaning_AsksAboutMarketing()
    {
        var score = await Run(new Brain(Good));
        Assert.DoesNotContain(score.Failed, c => c.StartsWith("q8", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Q8_MeaningFails_FailsQ8()
    {
        var score = await Run(new Brain(Good), meaning: new MemoryMeaning(Work("failed")));
        Assert.Contains("q8:about", score.Failed);
    }

    [Fact]
    public void Wiring_MeaningReachesBothBrainsAndExam()
    {
        static string Src(params string[] path)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Sahar.slnx"))) dir = dir.Parent;
            return File.ReadAllText(Path.Combine([dir!.FullName, "src", .. path])).Replace("\r\n", "\n");
        }
        var host = Src("Sahar.Mind", "MindHost.cs");
        var runner = host[host.IndexOf("private TurnRunner NewRunner()", StringComparison.Ordinal)..];
        Assert.Contains("Meaning = _meaning", runner[..runner.IndexOf("};", StringComparison.Ordinal)]);   // the local brain; the online one's caller comes from this runner
        Assert.Contains("_meaning = new(_study.Embed.Chat, _study.Embed.Study)", host);   // the question under 4 s, the items filled by the waiting one
        Assert.Contains("ExamMeaning = () => _study.Embed.Ready ? new MemoryMeaning(_study.Embed.Study) : null", host);
        var exam = Src("Sahar.Mind", "Hermes", "ResearchHost.cs");
        Assert.Contains("var meaning = ExamMeaning?.Invoke();", exam);
        Assert.Contains("meaning: meaning);", exam);
    }
}
