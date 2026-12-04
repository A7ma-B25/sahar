using System.Text;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.27 Task 10 (spec §5.2, §8; lessons 14-45, 15-15, 15-12, 15-16): the job contract and its encrypted ledger.</summary>
public sealed class JobLedgerTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-jobs-").FullName;
    private DateTimeOffset _now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private SecretBox Box() => new(Path.Combine(_dir, DataEraser.JobsFolder), new TestKeyWrap());
    private JobLedger Ledger() => new(Box(), () => _now);

    [Fact]
    public void Add_PersistsBeforeReturn()
    {
        var job = Ledger().Add("research", "ايش أحسن لابتوب؟", 10);
        Assert.Equal(JobState.Queued, job.State);
        Assert.Equal(1, job.Attempt);
        Assert.Equal(_now, job.Created);
        Assert.Equal("research", job.Type);
        // a brand-new ledger over the same box (nothing cached) already sees it
        Assert.Equal(job, Ledger().Get(job.Id));
    }

    [Fact]
    public void Move_Illegal_Throws()
    {
        var l = Ledger();
        var job = l.Add("research", "goal", 10);
        Assert.Throws<InvalidOperationException>(() => l.Move(job.Id, JobState.Ready));
        Assert.Throws<InvalidOperationException>(() => l.Move(job.Id, JobState.Queued));
        Assert.Throws<InvalidOperationException>(() => l.Move("nope", JobState.Running));
        Assert.Equal(JobState.Queued, l.Get(job.Id)!.State);   // the refused move changed nothing
        l.Move(job.Id, JobState.Stopped);
        Assert.Throws<InvalidOperationException>(() => l.Move(job.Id, JobState.Running));   // Stopped is final
    }

    [Fact]
    public void WaitsFor_OnlyAQueuedJob_OnlyItsCode()
    {
        var l = Ledger();
        var job = l.Add("research", "goal", 10);
        Assert.Equal(job with { Error = "local-only" }, l.WaitsFor(job.Id, "local-only"));
        Assert.Equal("local-only", Ledger().Get(job.Id)!.Error);
        l.Move(job.Id, JobState.Running, j => j with { Error = null });
        Assert.Null(l.WaitsFor(job.Id, "local-only"));
        Assert.Null(l.Get(job.Id)!.Error);
        Assert.Null(l.WaitsFor("nope", "local-only"));
    }

    [Fact]
    public void Move_LegalPath_AppliesChangeAndPersists()
    {
        var l = Ledger();
        var job = l.Add("research", "goal", 10);
        l.Move(job.Id, JobState.Running, j => j with { RunId = "run_1", Brain = JobBrain.Online, Reserved = 2 });
        var v = l.Move(job.Id, JobState.Verifying, j => j with { Used = 1, Steps = 4 });
        Assert.Equal(JobState.Verifying, v.State);
        Assert.Equal("run_1", Ledger().Get(job.Id)!.RunId);
        l.Move(job.Id, JobState.Ready);
        l.Move(job.Id, JobState.Decided, j => j with { Choice = "A" });
        Assert.Equal("A", Ledger().Get(job.Id)!.Choice);
        Assert.Equal(JobState.Decided, Ledger().Get(job.Id)!.State);
    }

    [Fact]
    public void Move_ChangeCannotSkipTheStateOrId()
    {
        var l = Ledger();
        var job = l.Add("research", "goal", 10);
        var moved = l.Move(job.Id, JobState.Running, j => j with { State = JobState.Decided, Id = "other" });
        Assert.Equal(JobState.Running, moved.State);
        Assert.Equal(job.Id, moved.Id);
    }

    [Theory]
    [InlineData(JobState.Queued, JobState.Running, true)]
    [InlineData(JobState.Queued, JobState.Stopped, true)]
    [InlineData(JobState.Queued, JobState.Failed, false)]
    [InlineData(JobState.Running, JobState.Queued, true)]
    [InlineData(JobState.Running, JobState.PausedQuota, true)]
    [InlineData(JobState.Running, JobState.Ready, false)]
    [InlineData(JobState.Verifying, JobState.Ready, true)]
    [InlineData(JobState.Verifying, JobState.Stopped, true)]
    [InlineData(JobState.Ready, JobState.Decided, true)]
    [InlineData(JobState.Ready, JobState.Failed, false)]
    [InlineData(JobState.PausedQuota, JobState.Queued, true)]
    [InlineData(JobState.PausedQuota, JobState.Running, false)]
    [InlineData(JobState.Failed, JobState.Queued, false)]
    [InlineData(JobState.Decided, JobState.Queued, false)]
    public void Legal_Table(JobState from, JobState to, bool legal) => Assert.Equal(legal, JobLedger.IsLegal(from, to));

    [Fact]
    public void Reopen_ReadsSameState()
    {
        var a = Ledger();
        var job = a.Add("research", "goal", 20);
        a.Move(job.Id, JobState.Running, j => j with { Brain = JobBrain.Local, SessionId = "s1", Started = _now });
        _now = _now.AddMinutes(1);
        var other = a.Add("research", "second", 10);
        var b = Ledger();
        Assert.Equal(a.Get(job.Id), b.Get(job.Id));
        Assert.Equal(JobBrain.Local, b.Get(job.Id)!.Brain);
        Assert.Equal(2, b.All().Count);
        Assert.Equal(other.Id, b.All()[1].Id);   // oldest first
        Assert.Null(b.Get("missing"));
    }

    [Fact]
    public void Report_RoundTripsThroughTheBox()
    {
        var l = Ledger();
        var job = l.Add("research", "goal", 10);
        var opt = new ReportOption("A", "t", "s", ["p"], ["c"], [new ReportSource("https://x.example/a", "one two three four five six")]);
        var report = new ResearchReport([opt], "A", "why", ["gap"]);
        l.Move(job.Id, JobState.Running);
        l.Move(job.Id, JobState.Verifying, j => j with { Report = report });
        l.Move(job.Id, JobState.Ready, j => j with { Verified = new VerifiedReport([new VerifiedOption(opt, [SourceCheck.Verified], true)], "A", "why", ["gap"]) });
        var back = Ledger().Get(job.Id)!;
        Assert.Equal("A", back.Report!.Options[0].Id);
        Assert.Equal(SourceCheck.Verified, back.Verified!.Options[0].Checks[0]);
        Assert.True(back.Verified.Options[0].Confirmed);
    }

    [Fact]
    public void EraseAll_Empties()
    {
        var l = Ledger();
        l.Add("research", "a", 10);
        l.Add("research", "b", 10);
        l.EraseAll();
        Assert.Empty(l.All());
        Assert.Empty(Ledger().All());
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_dir, DataEraser.JobsFolder), "*.enc"));   // only the key is left
        Assert.NotNull(l.Add("research", "after", 10));   // usable again with a fresh key
        Assert.Single(l.All());
    }

    /// <summary>«امسح كل شي عني» also erases <c>jobs\</c>: key first, so nothing left can open.</summary>
    [Fact]
    public void ForgetAll_ErasesJobs()
    {
        var folder = Path.Combine(_dir, DataEraser.JobsFolder);
        Ledger().Add("research", "سؤال", 10);
        Assert.True(Directory.Exists(folder));
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "{}");
        var order = new List<string>();
        DataEraser.EraseAll(_dir, order.Add);
        Assert.False(Directory.Exists(folder));
        Assert.Contains(SecretBox.KeyFile, order);
        Assert.Empty(Ledger().All());
    }

    [Fact]
    public void IdempotencyKey_ChangesWithAttempt()
    {
        var l = Ledger();
        var job = l.Add("research", "goal", 10);
        Assert.Equal($"sahar-{job.Id}-1", job.IdempotencyKey);
        var again = job with { Attempt = 2 };
        Assert.Equal($"sahar-{job.Id}-2", again.IdempotencyKey);
        Assert.NotEqual(job.IdempotencyKey, again.IdempotencyKey);
    }

    [Fact]
    public void Proposal_IsTheResearchContract()
    {
        var p = Ledger().Add("research", "goal", 10).Proposal;
        Assert.Equal(new JobProposal("قراية من الويب", "سؤاله", "ولا شي على جهازه", "تقرير غلط", "ما في"), p);
    }

    /// <summary>0.32: a job written before <c>NotBefore</c> reads back with none; the brain is stored as a number, so the new one is last.</summary>
    [Fact]
    public void OldJob_HasNoNotBefore_AndInsideIsLast()
    {
        var box = Box();
        var job = Ledger().Add("research", "goal", 10);
        var json = Encoding.UTF8.GetString(box.Read(JobLedger.Prefix + job.Id)!);
        Assert.Contains(",\"notBefore\":null", json);
        box.Write(JobLedger.Prefix + job.Id, Encoding.UTF8.GetBytes(json.Replace(",\"notBefore\":null", "")));
        Assert.Equal(job, Ledger().Get(job.Id));
        Assert.Null(Ledger().Get(job.Id)!.NotBefore);
        Ledger().Move(job.Id, JobState.Running, j => j with { Brain = JobBrain.Inside, NotBefore = _now });
        Assert.Equal((JobBrain.Inside, _now), (Ledger().Get(job.Id)!.Brain!.Value, Ledger().Get(job.Id)!.NotBefore!.Value));
        Assert.Equal(2, (int)JobBrain.Inside);
        Assert.Equal(["online", "local", "inside"], Enum.GetValues<JobBrain>().Select(JobInfo.BrainName));
    }

    private sealed class LockableBox(ISecretBox inner) : ISecretBox
    {
        public bool Locked { get; set; }
        public byte[]? Read(string name) => Locked ? null : inner.Read(name);   // like SecretBox: busy reads as "nothing"
        public bool TryRead(string name, out byte[]? data)
        {
            data = null;
            if (Locked) return false;
            return inner.TryRead(name, out data);
        }
        public void Write(string name, ReadOnlySpan<byte> data) => inner.Write(name, data);
        public void Delete(string name) => inner.Delete(name);
        public IReadOnlyList<string> Names() => inner.Names();
    }

    [Fact]
    public void LockedBox_IsTransient_NotUnknownNorEmpty()
    {
        var box = new LockableBox(Box());
        var l = new JobLedger(box, () => _now);
        var job = l.Add("research", "goal", 10);
        box.Locked = true;
        Assert.Throws<MindStoreException>(() => l.Move(job.Id, JobState.Running));
        Assert.Throws<MindStoreException>(() => l.Get(job.Id));
        Assert.Throws<MindStoreException>(() => l.All());
        box.Locked = false;
        Assert.Equal(JobState.Queued, l.Get(job.Id)!.State);
        Assert.Equal(JobState.Running, l.Move(job.Id, JobState.Running).State);
        Assert.Throws<InvalidOperationException>(() => l.Move("nope", JobState.Running));   // genuinely unknown stays unknown
    }
}
