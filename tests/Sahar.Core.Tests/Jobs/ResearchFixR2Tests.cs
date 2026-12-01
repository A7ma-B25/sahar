using Sahar.Core.Expressions;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.27 Task 18 fix round 2 (task-18-findings-r2.md): a result is re-sent only while never shown, marked «resend» and
/// shown quietly; the engine's «shown» marks the ledger; a late deeper ack is ignored; research routing only when offered.</summary>
public sealed class ResearchFixR2Tests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-r2-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private static VerifiedReport Report() => new(
        [new(new ReportOption("A", "t", "s", [], [], [new("https://a.example/x", "a quote long enough to count here")]), [SourceCheck.Verified], true)],
        "A", "w", []);

    private static Job J(string id, JobState state, bool shown = false) =>
        new(id, JobRunner.Type, "his question " + id, 10, 1, state, JobBrain.Online, null, null, 0, 3, 2, T0, T0, null, JobProposal.Research, null,
            state is JobState.Ready or JobState.Decided ? Report() : null, null, Shown: shown);

    [Fact]
    public void Resend_OnlyNeverShown_MarkedResend_WithHisQuestion_SkippingLinesInProgress()
    {
        var msgs = JobResults.Resend([J("a", JobState.Ready), J("b", JobState.Ready, shown: true), J("c", JobState.Ready), J("d", JobState.Decided)],
            writing: new HashSet<string> { "c" }).ToList();
        var m = Assert.Single(msgs);
        Assert.Equal(("job-result", "a", "resend"), (m.T, m.Id, m.Op));
        Assert.Equal("his question a", m.Text);   // «احفظ التقرير» from a re-sent card still has «السؤال»
        Assert.NotNull(JobWire.ResultFrom(m.Data));
    }

    [Fact]
    public void Ledger_Shown_IsKept()
    {
        var ledger = new JobLedger(new SecretBox(Path.Combine(_dir, "jobs"), new TestKeyWrap()), () => T0);
        var job = ledger.Add(JobRunner.Type, "q", 10);
        Assert.False(ledger.Get(job.Id)!.Shown);
        Assert.True(ledger.MarkShown(job.Id));
        Assert.True(ledger.Get(job.Id)!.Shown);
        Assert.Equal(JobState.Queued, ledger.Get(job.Id)!.State);   // no state change
        Assert.False(ledger.MarkShown("nope"));
    }

    [Fact]
    public void Watch_ResendIsQuiet()
    {
        var w = new JobWatch();
        var info = new JobInfo("a", "ready", "online", 2, 3, 0, 10, 1, 1, null);
        var quiet = w.Ended(info, report: true, raw: false, resend: true);
        Assert.Equal((true, (string?)null, false, (WorkState?)null), (quiet.Card, quiet.Heart, quiet.Speak, quiet.Face));
        var loud = w.Ended(info, report: true, raw: false);
        Assert.Equal((true, JobWatch.Confirmed, true), (loud.Card, loud.Heart, loud.Speak));
    }

    [Fact]
    public void LateDeeperAck_AfterTheJobEnded_IsIgnored()
    {
        var w = new JobWatch();
        var info = new JobInfo("d1", "queued", null, 0, 0, 0, 10, 0, 0, null);
        w.Ended(info with { State = "ready", Confirmed = 1, Options = 1 }, true, false);
        Assert.Equal(JobReaction.None, w.DeeperAck(info, null, "q"));
        Assert.False(w.Tracks("d1"));
        Assert.Null(w.Question("d1"));
        Assert.False(w.Active);
    }

    [Theory]
    [InlineData(true, "research")]
    [InlineData(false, "chat")]
    public void Router_Research_OnlyWhenOffered(bool offered, string reason)
    {
        var r = BrainRouter.Decide(new RouteInput("chat", true, null, false, true, "ابحثيلي عن أحسن مايك", true) { ResearchOffered = offered });
        Assert.Equal(reason, r.Reason);
    }
}
