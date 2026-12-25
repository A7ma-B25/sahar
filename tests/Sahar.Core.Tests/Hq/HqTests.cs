using System.Text.Json;
using Sahar.Core.Hq;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Teams;

namespace Sahar.Core.Tests.Hq;

/// <summary>«المقر», the live island (spec 2026-12-24 «الأخبار»): from the team book, the jobs and what really runs this moment to what the
/// page reads, through the pipe's own JSON.</summary>
public sealed class HqTests : IDisposable
{
    private const string Marker = "سنجابميك";
    private const string Question = "شو أحسن مايك للبودكاست " + Marker + "؟";
    private const string Report = "2026-12-24 1400.html";
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

    private readonly string _root = Directory.CreateTempSubdirectory("sahar-hq-").FullName;
    private DateTimeOffset _now = Start;
    private readonly Dictionary<string, Job> _jobs = [];
    private readonly List<string> _looked = [];   // the jobs the news read
    private (string Job, string Doing)? _doing;   // what the runner is really on
    private readonly Dictionary<string, string> _leads = [];

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static TeamRun Run(string id, TeamRunState state, params (int Staff, string Job)[] parts) =>
        new(id, Question, StaffRegistry.Research, state, [.. parts.Select(p => new TeamPartRec(p.Staff, "سؤال صغير", p.Job))], Start.AddHours(-2));

    private void Put(string id, JobState state, DateTimeOffset? checkedAt = null) =>
        _jobs[id] = new Job(id, JobRunner.TeamType, "سؤال صغير", 10, 1, state, null, null, null, 0, 0, 0, Start.AddHours(-2), null, null,
            JobProposal.Research, null, null, null, CheckedAt: checkedAt);

    private readonly List<Job> _quick = [];       // his quick searches

    private void Quick(string id, JobState state, int askedMinutesAgo = 5, DateTimeOffset? checkedAt = null, int rechecks = 0) =>
        _quick.Add(new Job(id, JobRunner.Type, "سؤال سريع " + id, 10, 1, state, null, null, null, 0, 0, 0, Start.AddMinutes(-askedMinutesAgo), null, null,
            JobProposal.Research, null, null, null, Rechecks: rechecks, CheckedAt: checkedAt));

    private HqNews News(params TeamRun[] runs) =>
        HqNews.Of(runs, _quick, id => { _looked.Add(id); return _jobs.GetValueOrDefault(id); }, _doing is { } d ? new Dictionary<string, string> { [d.Job] = d.Doing } : [], id => _leads.GetValueOrDefault(id), _now);

    private static HqBoard Board(HqNews n)
    {
        var b = new HqBoard();
        b.Seen(n.Json());
        return b;
    }

    private JsonElement Page(HqBoard b, bool mind = true, int approvals = 0, Func<string, bool>? opens = null, DateTimeOffset? at = null) =>
        JsonDocument.Parse(b.Json(mind, approvals, opens ?? (_ => false), at ?? _now)).RootElement;

    private JsonElement Page(HqNews n, bool mind = true, int approvals = 0, Func<string, bool>? opens = null) => Page(Board(n), mind, approvals, opens);

    /// <summary>One of the seven as the page sees him.</summary>
    private static (string? State, string? Doing, string? Job) Who(JsonElement page, int id)
    {
        var s = page.GetProperty("staff").EnumerateArray().Single(x => x.GetProperty("id").GetInt32() == id);
        return (s.GetProperty("state").GetString(), s.GetProperty("doing").GetString(), s.GetProperty("job").GetString());
    }

    private static (string? Id, string? Q, string? State, bool Report) Asked(JsonElement page)
    {
        var r = page.GetProperty("run");
        return (r.GetProperty("id").GetString(), r.GetProperty("q").GetString(), r.GetProperty("state").GetString(), r.GetProperty("report").GetBoolean());
    }

    private static readonly (string?, string?, string?) Rest = ("rest", null, null);

    // ---- the shape both sides build on ----

    [Fact]
    public void TheAnswer_HasTheAgreedFields()
    {
        Put("j2", JobState.Running);
        _doing = ("j2", "read");
        var page = Page(News(Run("r1", TeamRunState.Working, (2, "j2"))), approvals: 3);
        static string[] Keys(JsonElement e) => [.. e.EnumerateObject().Select(p => p.Name)];
        Assert.Equal(["mind", "dept", "staff", "run", "ready", "approvals"], Keys(page));
        Assert.True(page.GetProperty("mind").GetBoolean());
        Assert.Equal("البحث", page.GetProperty("dept").GetString());
        Assert.Equal(3, page.GetProperty("approvals").GetInt32());
        var staff = page.GetProperty("staff").EnumerateArray().ToList();
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], staff.Select(s => s.GetProperty("id").GetInt32()));
        Assert.All(staff, s => Assert.Equal(["id", "name", "line", "leader", "state", "doing", "job"], Keys(s)));
        Assert.Equal([1], staff.Where(s => s.GetProperty("leader").GetBoolean()).Select(s => s.GetProperty("id").GetInt32()));
        Assert.Equal("المؤرّخ", staff[1].GetProperty("name").GetString());
        Assert.StartsWith("بيحلّل الأحداث بسياقها وعصرها", staff[1].GetProperty("line").GetString());
        Assert.Equal(("work", "read", "j2"), Who(page, 2));
        Assert.Equal(["id", "q", "state", "report"], Keys(page.GetProperty("run")));
        Assert.Equal(("r1", Question, "working", false), Asked(page));
    }

    [Fact]
    public void NothingAsked_AllSevenRest_AndThereIsNoRun()
    {
        var page = Page(News());
        Assert.All(Enumerable.Range(1, 7), id => Assert.Equal(Rest, Who(page, id)));
        Assert.Equal(JsonValueKind.Null, page.GetProperty("run").ValueKind);
    }

    // ---- honest first: «work» only for a job that really runs ----

    [Theory]
    [InlineData(JobState.Queued, null, "wait", null)]
    [InlineData(JobState.Queued, "read", "wait", null)]        // a new try: the word is the last one's
    [InlineData(JobState.Running, null, "wait", null)]         // the ledger says running, but Hermes is away or has not begun
    [InlineData(JobState.Running, "search", "work", "search")]
    [InlineData(JobState.Running, "read", "work", "read")]
    [InlineData(JobState.Running, "write", "work", "write")]
    [InlineData(JobState.Verifying, null, "wait", null)]
    [InlineData(JobState.Verifying, "write", "work", "check")]
    [InlineData(JobState.Verifying, "check", "work", "check")]
    [InlineData(JobState.PausedQuota, null, "wait", null)]
    [InlineData(JobState.Ready, "check", "done", null)]
    [InlineData(JobState.Decided, null, "done", null)]
    [InlineData(JobState.Failed, "read", "rest", null)]
    [InlineData(JobState.Stopped, null, "rest", null)]
    public void AMember_WorksOnlyWhileHisJobReallyRuns(JobState state, string? doing, string shown, string? word)
    {
        Put("j2", state, state is JobState.Ready or JobState.Decided ? _now : null);
        if (doing is not null) _doing = ("j2", doing);
        Assert.Equal((shown, word, shown == "rest" ? null : "j2"), Who(Page(News(Run("r1", TeamRunState.Working, (2, "j2")))), 2));
    }

    [Fact]
    public void OneWorks_TheNextWaits_TheOthersRest()
    {
        Put("j2", JobState.Running);
        Put("j3", JobState.Running);   // left running by another life of hers: the runner is on j2
        _doing = ("j2", "search");
        var page = Page(News(Run("r1", TeamRunState.Working, (2, "j2"), (3, "j3"), (4, "gone"))));
        Assert.Equal(("work", "search", "j2"), Who(page, 2));
        Assert.Equal(("wait", null, "j3"), Who(page, 3));
        Assert.Equal(Rest, Who(page, 4));   // a job the ledger does not have
        Assert.Equal(Rest, Who(page, 5));
    }

    [Theory]
    [InlineData(TeamRunState.Planning, "plan", "work", "plan")]
    [InlineData(TeamRunState.Planning, null, "wait", null)]      // her Mind fell in the middle of it: nobody plans now
    [InlineData(TeamRunState.Working, null, "wait", null)]       // his turn comes after theirs
    [InlineData(TeamRunState.Composing, "write", "work", "write")]
    [InlineData(TeamRunState.Composing, null, "wait", null)]
    [InlineData(TeamRunState.Done, null, "done", null)]
    [InlineData(TeamRunState.Failed, null, "rest", null)]
    [InlineData(TeamRunState.Stopped, "write", "rest", null)]    // stopped while he wrote
    public void TheLeader_PlansAndWrites_OnlyWhenHeReallyDoes(TeamRunState state, string? leads, string shown, string? word)
    {
        if (leads is not null) _leads["r1"] = leads;
        var page = Page(News(Run("r1", state) with { Ended = state is TeamRunState.Done or TeamRunState.Failed or TeamRunState.Stopped ? _now : null }));
        Assert.Equal((shown, word, null), Who(page, 1));
        Assert.Equal(state.ToString().ToLowerInvariant(), Asked(page).State);
    }

    [Fact]
    public void TheLeadersOwnPart_ShowsWhileHeSearches_AndHisWritingAfterIt()
    {
        Put("j1", JobState.Running);
        _doing = ("j1", "read");
        Assert.Equal(("work", "read", "j1"), Who(Page(News(Run("r1", TeamRunState.Working, (1, "j1")))), 1));
        Put("j1", JobState.Ready, _now.AddMinutes(-8));
        _doing = null;
        _leads["r1"] = "write";
        Assert.Equal(("work", "write", null), Who(Page(News(Run("r1", TeamRunState.Composing, (1, "j1")))), 1));
        var b = Board(News(Run("r1", TeamRunState.Done, (1, "j1")) with { Ended = _now }));
        Assert.Equal("done", Who(Page(b, at: _now.AddMinutes(9)), 1).State);   // ten minutes from the report, not from his own part
    }

    [Fact]
    public void ManyRequests_WhatHeDoesNowWins()
    {
        Put("a2", JobState.Ready, _now); Put("a3", JobState.Ready, _now); Put("b2", JobState.Running); Put("b3", JobState.Queued); Put("c2", JobState.Queued);
        _doing = ("b2", "read");
        var page = Page(News(Run("r1", TeamRunState.Done, (2, "a2"), (3, "a3")) with { Ended = _now }, Run("r2", TeamRunState.Working, (2, "b2"), (3, "b3")),
            Run("r3", TeamRunState.Working, (2, "c2"))));
        Assert.Equal(("work", "read", "b2"), Who(page, 2));
        Assert.Equal(("wait", null, "b3"), Who(page, 3));
        Assert.Equal(("wait", null, null), Who(page, 1));
        Assert.Equal("r2", Asked(page).Id);   // the open one that came first
    }

    // ---- his quick search: no department, so the leader does it himself ----

    [Theory]
    [InlineData(JobState.Queued, null, "wait", null, "working")]
    [InlineData(JobState.Running, null, "wait", null, "working")]      // Hermes away, or not begun
    [InlineData(JobState.Running, "search", "work", "search", "working")]
    [InlineData(JobState.Running, "read", "work", "read", "working")]
    [InlineData(JobState.Verifying, "check", "work", "check", "working")]
    [InlineData(JobState.PausedQuota, null, "wait", null, "working")]
    [InlineData(JobState.Ready, null, "done", null, "done")]
    [InlineData(JobState.Decided, null, "done", null, "done")]
    [InlineData(JobState.Failed, null, "rest", null, "failed")]
    [InlineData(JobState.Stopped, null, "rest", null, "stopped")]
    public void AQuickSearch_IsTheLeaders_ByTheSameRules(JobState state, string? doing, string shown, string? word, string run)
    {
        Quick("q1", state, checkedAt: state is JobState.Ready or JobState.Decided ? _now : null);
        if (doing is not null) _doing = ("q1", doing);
        var page = Page(News());
        Assert.Equal((shown, word, shown == "rest" ? null : "q1"), Who(page, 1));
        Assert.All(Enumerable.Range(2, 6), id => Assert.Equal(Rest, Who(page, id)));
        Assert.Equal(("q1", "سؤال سريع q1", run, false), Asked(page));
    }

    [Fact]
    public void ADepartmentRequestOpenToo_TheLeaderIsTheDepartments()
    {
        Quick("q1", JobState.Running);
        _doing = ("q1", "read");
        Assert.Equal(("wait", null, null), Who(Page(News(Run("r1", TeamRunState.Working))), 1));
        Assert.Equal(("work", "read", "q1"), Who(Page(News(Run("r1", TeamRunState.Done) with { Ended = _now })), 1));   // it ended: his search is what he does
    }

    /// <summary>An open request before an ended one, and of two alike the newer (Run(…) was asked two hours before).</summary>
    [Fact]
    public void TheRequestShown_IsTheOpenOne_ThenTheNewer()
    {
        string Shown(JobState quick, int minutesAgo, TeamRun run)
        {
            _quick.Clear();
            Quick("q1", quick, minutesAgo);
            return Asked(Page(News(run))).Id!;
        }
        var open = Run("r1", TeamRunState.Working);
        var ended = Run("r1", TeamRunState.Done) with { Ended = _now };
        Assert.Equal("q1", Shown(JobState.Queued, 5, open));
        Assert.Equal("r1", Shown(JobState.Queued, 180, open));
        Assert.Equal("q1", Shown(JobState.Ready, 5, ended));
        Assert.Equal("r1", Shown(JobState.Ready, 180, ended));
        Assert.Equal("r1", Shown(JobState.Stopped, 5, open));      // the seven are at it: never «وقّفت»
        Assert.Equal("q1", Shown(JobState.Queued, 180, ended));
    }

    [Fact]
    public void SeveralQuickSearches_TheOneBeingDone_ThenTheFirstInLine_ThenTheNewest()
    {
        Quick("q3", JobState.Queued, 1); Quick("q1", JobState.Queued, 9); Quick("q2", JobState.Running, 5); Quick("q0", JobState.Ready, 30, _now);
        _doing = ("q2", "search");
        var page = Page(News());
        Assert.Equal((("work", "search", "q2"), "q2"), (Who(page, 1), Asked(page).Id));
        _doing = null;
        page = Page(News());
        Assert.Equal((("wait", null, "q1"), "q1"), (Who(page, 1), Asked(page).Id));
        _quick.RemoveAll(j => j.State != JobState.Ready);
        Quick("q9", JobState.Failed, 3); Quick("q8", JobState.Stopped, 4);
        Assert.Equal(("q9", "failed"), (Asked(Page(News())).Id, Asked(Page(News())).State));
        Assert.Equal(("done", null, "q0"), Who(Page(News()), 1));   // he did end one a moment ago
    }

    [Fact]
    public void AQuickSearch_DoneForTenMinutes_AndALateLookAtItsPagesDoesNotBringItBack()
    {
        Quick("q1", JobState.Ready, checkedAt: _now);
        var b = Board(News(Run("r1", TeamRunState.Done) with { Ended = _now.AddMinutes(-8) }));
        Assert.Equal(("done", null, "q1"), Who(Page(b, at: _now.AddMinutes(9)), 1));
        Assert.Equal(Rest, Who(Page(b, at: _now.AddMinutes(10)), 1));
        _quick.Clear();
        Quick("q1", JobState.Ready, 40, _now, rechecks: 1);   // asked again a quarter of an hour later: it ended long before
        Assert.Equal(Rest, Who(Page(News()), 1));
    }

    [Fact]
    public void AQuickSearch_HasAReport_OnlyWhileItsCardOpens()
    {
        Quick("q1", JobState.Ready, checkedAt: _now);
        var b = Board(News());
        bool Report(params string[] cards) => JsonDocument.Parse(b.Json(true, 0, _ => true, _now, cards)).RootElement.GetProperty("run").GetProperty("report").GetBoolean();
        Assert.Equal(["q1"], b.Cards);   // whose card the engine looks for
        Assert.True(Report("q1"));
        Assert.False(Report());          // not in his chat yet, or he deleted the conversation
        Assert.False(Report("q2"));
        _quick.Clear();
        Quick("q1", JobState.Failed);    // its raw text has a card too, and that is no report
        Assert.Empty(Board(News()).Cards);
        Assert.False(JsonDocument.Parse(Board(News()).Json(true, 0, _ => true, _now, ["q1"])).RootElement.GetProperty("run").GetProperty("report").GetBoolean());
        Assert.Empty(Board(News(Run("r1", TeamRunState.Done) with { Ended = _now, Started = _now, File = HqTests.Report })).Cards);
    }

    // ---- the pad: the last report that opens, whatever he asked since ----

    private string? Ready(HqBoard b, Func<string, bool>? opens = null, bool mind = true, params string[] cards) =>
        JsonDocument.Parse(b.Json(mind, 0, opens ?? (_ => true), _now, cards)).RootElement.GetProperty("ready").GetString();

    [Fact]
    public void Ready_StaysOnThePad_WhateverHeAskedAfterIt()
    {
        var report = Run("r1", TeamRunState.Done) with { Ended = _now, File = Report };
        var next = Run("r2", TeamRunState.Planning) with { Started = _now };
        var b = Board(News(report, next));
        Assert.Equal(("r2", false), (Asked(Page(b, opens: _ => true)).Id, Asked(Page(b, opens: _ => true)).Report));
        Assert.Equal("r1", Ready(b));
        Assert.Equal(Report, b.FileOf("r1"));                         // and a click on it opens it
        Assert.Equal("r1", Ready(b, mind: false));                    // with her Mind asleep too
        Assert.Equal("r1", Ready(Board(News(report, next with { State = TeamRunState.Stopped, Ended = _now.AddMinutes(1) }))));
        Quick("q1", JobState.Running, 0);
        Assert.Equal("r1", Ready(Board(News(report))));
        Assert.Null(Ready(Board(News(next))));
        b.Clear();
        Assert.Null(Ready(b));
    }

    [Fact]
    public void Ready_IsTheLastThatEnded_AndOnlyOneThatOpens()
    {
        const string older = "2026-12-24 1300.html";
        Quick("q1", JobState.Ready, 30, _now.AddMinutes(-2)); Quick("q2", JobState.Decided, 20, _now.AddMinutes(-20)); Quick("q3", JobState.Failed, 1);
        var b = Board(News(Run("r1", TeamRunState.Done) with { Ended = _now.AddMinutes(-9), File = older }, Run("r2", TeamRunState.Done) with { Ended = _now.AddMinutes(-5), File = Report },
            Run("e1", TeamRunState.Done) with { Ended = _now, File = "2026-12-24 1430.html", Exam = 10 }));
        Assert.Equal(["q1", "q2"], b.Cards.Order());
        Assert.Equal("q1", Ready(b, cards: ["q1", "q2"]));
        Assert.Equal("r2", Ready(b, cards: ["q2"]));                      // q1's card is not in his chat yet
        Assert.Equal("r1", Ready(b, f => f == older, cards: ["q2"]));     // he deleted the newer file
        Assert.Equal("q2", Ready(b, _ => false, cards: ["q2"]));
        Assert.Null(Ready(b, _ => false));
        Assert.Equal((older, Report), (b.FileOf("r1"), b.FileOf("r2")));
        Assert.Null(b.FileOf("e1"));                                      // an exam ends silently
        Assert.DoesNotContain(".html", b.Json(true, 0, _ => true, _now));
    }

    /// <summary>The ledger is the record: whatever order the moves are heard in, an open search is read again.</summary>
    [Fact]
    public void TheTeller_FollowsAQuickSearch_FromTheAskToTheEnd()
    {
        List<string> said = [];
        var hq = new HqTeller(Book(), id => _jobs.GetValueOrDefault(id), _ => null, said.Add, () => _now);
        (string?, string?, string?) Leader() => Who(Page(Board(HqNewsOf(said[^1]))), 1);
        Job Now(JobState state) => _jobs["q1"] = new Job("q1", JobRunner.Type, "سؤال سريع", 10, 1, state, null, null, null, 0, 0, 0, _now, null, null,
            JobProposal.Research, null, null, null, CheckedAt: state == JobState.Ready ? _now : null);
        var queued = Now(JobState.Queued);
        hq.Asked("q1");
        Assert.Equal(("wait", null, "q1"), Leader());
        hq.Seen(Now(JobState.Running));
        hq.Does("q1", "read");
        Assert.Equal(("work", "read", "q1"), Leader());
        Now(JobState.Ready);
        hq.Seen(queued);                  // heard late
        hq.Does("q1", null);
        Assert.Equal(("done", null, "q1"), Leader());
        var lines = said.Count;
        hq.Seen(queued with { Id = "t1", Type = JobRunner.TeamType });   // a section is its member's, never the leader's search
        hq.Asked("nosuchjob");
        Assert.Equal(lines, said.Count);
    }

    // ---- time ----

    [Fact]
    public void Done_LastsTenMinutes_EachFromHisOwnEnd_WithNoWordFromHerMind()
    {
        Put("j2", JobState.Ready, _now.AddMinutes(-4));
        var b = Board(News(Run("r1", TeamRunState.Done, (2, "j2")) with { Ended = _now }));
        (string?, string?) At(TimeSpan later) => (Who(Page(b, at: _now + later), 2).State, Who(Page(b, at: _now + later), 1).State);
        Assert.Equal(("done", "done"), At(TimeSpan.Zero));
        Assert.Equal(("done", "done"), At(new TimeSpan(0, 5, 59)));
        Assert.Equal(("rest", "done"), At(new TimeSpan(0, 6, 0)));
        Assert.Equal(("rest", "done"), At(new TimeSpan(0, 9, 59)));
        Assert.Equal(("rest", "rest"), At(new TimeSpan(0, 10, 0)));
        Assert.Equal(Rest, Who(Page(b, at: _now.AddMinutes(10)), 2));   // the job's id goes with it
    }

    [Fact]
    public void AnOldRequest_IsStillTheLastOne_AndItsJobsAreNotReadAgain()
    {
        Put("j2", JobState.Ready, _now.AddMinutes(-20));
        var page = Page(News(Run("r1", TeamRunState.Done, (2, "j2")) with { Ended = _now.AddMinutes(-10) }));
        Assert.Empty(_looked);
        Assert.Equal(Rest, Who(page, 2));
        Assert.Equal(Rest, Who(page, 1));
        Assert.Equal(("r1", "done"), (Asked(page).Id, Asked(page).State));
        // the last one that ended, whichever was asked first
        page = Page(News(Run("r1", TeamRunState.Done) with { Ended = _now.AddMinutes(-20) }, Run("r2", TeamRunState.Stopped) with { Started = Start.AddHours(-1), Ended = _now.AddMinutes(-30) }));
        Assert.Equal(("r1", "done"), (Asked(page).Id, Asked(page).State));
        // a book from before this version has no end times: the last one asked
        page = Page(News(Run("r1", TeamRunState.Done) with { Started = Start.AddDays(-2) }, Run("r2", TeamRunState.Failed) with { Started = Start.AddDays(-1) }));
        Assert.Equal(("r2", "failed"), (Asked(page).Id, Asked(page).State));
    }

    // ---- her Mind off ----

    [Fact]
    public void HerMindOff_EverybodyRests_HisRequestStays()
    {
        Put("j2", JobState.Running);
        _doing = ("j2", "read");
        var b = Board(News(Run("r1", TeamRunState.Working, (2, "j2"))));
        Assert.Equal("work", Who(Page(b), 2).State);
        var page = Page(b, mind: false);
        Assert.False(page.GetProperty("mind").GetBoolean());
        Assert.All(Enumerable.Range(1, 7), id => Assert.Equal(Rest, Who(page, id)));
        Assert.Equal("r1", Asked(page).Id);
    }

    [Fact]
    public void HerMindStartsAgain_NobodyWorksUntilItSaysSo()
    {
        Put("j2", JobState.Running);
        _doing = ("j2", "read");
        var b = Board(News(Run("r1", TeamRunState.Working, (2, "j2"))));
        b.MindStarted();
        Assert.Equal(Rest, Who(Page(b), 2));
        Assert.Equal(Rest, Who(Page(b), 1));
        Assert.Equal("r1", Asked(Page(b)).Id);
    }

    [Fact]
    public void ForgetEverything_HisQuestionGoes()
    {
        var b = Board(News(Run("r1", TeamRunState.Done) with { Ended = _now, File = Report }));
        Assert.Contains(Marker, b.Json(true, 0, _ => true, _now));
        b.Clear();
        Assert.DoesNotContain(Marker, b.Json(true, 0, _ => true, _now));
        Assert.Equal(JsonValueKind.Null, Page(b).GetProperty("run").ValueKind);
        Assert.Null(b.FileOf("r1"));
    }

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("{not json")] [InlineData("[]")] [InlineData("{}")] [InlineData("null")]
    public void ALineThatDoesNotRead_ChangesNothing(string? line)
    {
        _leads["r1"] = "plan";
        var b = Board(News(Run("r1", TeamRunState.Planning)));
        b.Seen(line);
        Assert.Equal(("work", "plan", null), Who(Page(b), 1));
    }

    // ---- the report ----

    [Fact]
    public void Report_OnlyWhenItsFileOpens_AndItsNameStaysHere()
    {
        var b = Board(News(Run("r1", TeamRunState.Done) with { Ended = _now, File = Report }));
        Assert.True(Asked(Page(b, opens: f => f == Report)).Report);
        Assert.False(Asked(Page(b, opens: _ => false)).Report);                         // he moved it or deleted it
        Assert.True(Asked(Page(b, mind: false, opens: f => f == Report)).Report);       // it opens with her Mind asleep too
        Assert.Equal(Report, b.FileOf("r1"));
        Assert.Null(b.FileOf("r2"));
        Assert.DoesNotContain(".html", b.Json(true, 0, _ => true, _now));
        Assert.False(Asked(Page(News(Run("r1", TeamRunState.Failed) with { Ended = _now, Code = "file" }), opens: _ => true)).Report);
    }

    [Fact]
    public void AnExam_IsItsLabel_BringsNoReport_AndHisOwnRequestComesFirst()
    {
        Put("j2", JobState.Queued);
        var his = Run("r1", TeamRunState.Done) with { Ended = _now.AddHours(-1), File = Report };
        var exam = Run("e1", TeamRunState.Working, (2, "j2")) with { Exam = 3 };
        var page = Page(News(his, exam), opens: _ => true);
        Assert.Equal(("e1", "امتحان القسم", "working", false), Asked(page));
        Assert.Equal("wait", Who(page, 2).State);   // the work itself is real
        Assert.Equal("r2", Asked(Page(News(his, exam, Run("r2", TeamRunState.Planning)))).Id);
        page = Page(News(his, exam with { State = TeamRunState.Done, Ended = _now, File = "2026-12-24 1430.html" }), opens: _ => true);
        Assert.Equal(("r1", Question, "done", true), Asked(page));   // it ended: silent, as its card is
    }

    // ---- her Mind's side: said when it changed, and only then ----

    private TeamBook Book(ISecretBox? box = null) => new(box ?? new SecretBox(Path.Combine(_root, "jobs"), new TestKeyWrap()), () => _now);

    [Fact]
    public async Task ARequest_FromHisQuestionToHisReport()
    {
        var b = new HqBoard();
        List<string> said = [], logs = [];
        List<(string?, string?, string?)> asked = [];   // the leader as the page sees him each time his brain is asked
        var book = Book();
        TeamRunner team = null!;
        var hq = new HqTeller(book, id => _jobs.GetValueOrDefault(id), id => team.Leading(id), l => { said.Add(l); b.Seen(l); }, () => _now) { Log = logs.Add };
        var n = 0;
        team = new TeamRunner(book, (_, staff, _) => { var id = "j" + staff; Put(id, JobState.Queued); return id; }, _ => { }, id => _jobs.GetValueOrDefault(id),
            _ => Task.FromResult<ILlm?>(new Leader(() => { asked.Add(Who(Page(b), 1)); return n++ == 0 ? "{\"asks\":[{\"staff\":2,\"ask\":\"أ\"},{\"staff\":7,\"ask\":\"ب\"}]}" : ""; })),
            (_, _) => Report, _ => { }, () => _now)
        {
            Log = logs.Add, Pending = (_, _) => hq.Tell(), Moved = hq.Tell,
        };
        void Step(string id, JobState state, string? doing = null)
        {
            Put(id, state, state == JobState.Ready ? _now : null);
            if (state == JobState.Ready) _jobs[id] = _jobs[id] with { Verified = Checked };
            hq.Tell();
            if (doing is not null) hq.Does(id, doing);
        }

        var run = team.Start(StaffRegistry.Research, Question).RunId!;
        Assert.Equal((run, Question, "planning", false), Asked(Page(b)));
        Assert.Equal(("wait", null, null), Who(Page(b), 1));
        await team.PlanAsync(run, CancellationToken.None);
        Assert.Equal("working", Asked(Page(b)).State);
        Assert.Equal(("wait", null, null), Who(Page(b), 1));
        Assert.Equal((("wait", null, "j2"), ("wait", null, "j7")), (Who(Page(b), 2), Who(Page(b), 7)));

        Step("j2", JobState.Running);
        Assert.Equal("wait", Who(Page(b), 2).State);   // moved, but Hermes has not begun
        foreach (var word in new[] { "search", "read", "write" })
        {
            hq.Does("j2", word);
            Assert.Equal(("work", word, "j2"), Who(Page(b), 2));
        }
        Step("j2", JobState.Verifying, "check");
        Assert.Equal(("work", "check", "j2"), Who(Page(b), 2));
        Step("j2", JobState.Ready);
        hq.Does("j2", null);
        await team.JobChangedAsync(_jobs["j2"], CancellationToken.None);
        Assert.Equal(("done", null, "j2"), Who(Page(b), 2));
        Assert.Equal(("wait", null, "j7"), Who(Page(b), 7));

        Step("j7", JobState.Failed);
        await team.JobChangedAsync(_jobs["j7"], CancellationToken.None);
        Assert.Equal(Rest, Who(Page(b), 7));
        Assert.Equal((run, Question, "done", true), Asked(Page(b, opens: f => f == Report)));
        Assert.Equal(("done", null, null), Who(Page(b), 1));
        Assert.Equal([("work", "plan", null), ("work", "write", null)], asked);
        Assert.Equal(Rest, Who(Page(b, at: _now.AddMinutes(10)), 1));

        Assert.DoesNotContain(said.Zip(said.Skip(1)), x => x.First == x.Second);   // never the same line twice in a row
        Assert.NotEmpty(logs);
        foreach (var line in logs)
        {
            Assert.DoesNotContain(Marker, line);
            Assert.DoesNotContain(".html", line);
            foreach (var s in StaffRegistry.All) Assert.DoesNotContain(s.Name, line);
        }
    }

    private static readonly VerifiedReport Checked = new([new VerifiedOption(new ReportOption("P1C1", "عنوان", "ادعاء مفحوص", [], [],
        [new ReportSource("https://a.example/x", "هاد اقتباس حرفي طويل من الصفحة كمان مرة")]), [SourceCheck.Verified], true)], null, null, []);

    private sealed class Leader(Func<string> says) : ILlm
    {
        public Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct) =>
            Task.FromResult(new LlmReply(says(), 0, 0, TimeSpan.Zero, TimeSpan.Zero));
    }

    /// <summary>Counts the reads of the box, and can be busy.</summary>
    private sealed class Box(ISecretBox inner) : ISecretBox
    {
        public int Reads;
        public bool Busy;
        public byte[]? Read(string name) => inner.Read(name);
        public bool TryRead(string name, out byte[]? data)
        {
            Reads++;
            data = null;
            return !Busy && inner.TryRead(name, out data);
        }
        public void Write(string name, ReadOnlySpan<byte> data) => inner.Write(name, data);
        public void Delete(string name) => inner.Delete(name);
        public IReadOnlyList<string> Names() => inner.Names();
        public bool KeepAside(string name) => inner.KeepAside(name);
    }

    [Fact]
    public void TheTeller_SaysOnlyWhatChanged_AndAStreamOfWordsCostsNothing()
    {
        var box = new Box(new SecretBox(Path.Combine(_root, "jobs"), new TestKeyWrap()));
        var book = Book(box);
        Put("j2", JobState.Running);
        Assert.True(book.Change(f => f with { Runs = [Run("r1", TeamRunState.Working, (2, "j2"))] }));
        List<string> said = [];
        var hq = new HqTeller(book, id => _jobs.GetValueOrDefault(id), _ => null, said.Add, () => _now);
        hq.Tell();
        hq.Tell();
        Assert.Single(said);
        hq.Does("j2", "write");
        Assert.Equal(2, said.Count);
        var reads = box.Reads;
        for (var i = 0; i < 500; i++) hq.Does("j2", "write");
        Assert.Equal(reads, box.Reads);
        box.Busy = true;   // the box is held by another program for a moment: what she last said stays
        hq.Does("j2", "read");
        Assert.Equal(2, said.Count);
        box.Busy = false;
        hq.Tell();
        Assert.Equal(("work", "read", "j2"), Who(Page(Board(HqNewsOf(said[^1]))), 2));
    }

    /// <summary>25/12: the department works side by side: each member shows his own work, one who ends leaves the others at theirs, and two
    /// streams of words cost no more than one.</summary>
    [Fact]
    public void TheTeller_SeveralAtWork_EachHisOwn()
    {
        var box = new Box(new SecretBox(Path.Combine(_root, "jobs"), new TestKeyWrap()));
        var book = Book(box);
        Put("j2", JobState.Running);
        Put("j7", JobState.Running);
        Assert.True(book.Change(f => f with { Runs = [Run("r1", TeamRunState.Working, (2, "j2"), (7, "j7"))] }));
        List<string> said = [];
        var hq = new HqTeller(book, id => _jobs.GetValueOrDefault(id), _ => null, said.Add, () => _now);
        hq.Does("j2", "read");
        hq.Does("j7", "write");
        Assert.Equal(("work", "read", "j2"), Who(Page(Board(HqNewsOf(said[^1]))), 2));
        Assert.Equal(("work", "write", "j7"), Who(Page(Board(HqNewsOf(said[^1]))), 7));
        var (lines, reads) = (said.Count, box.Reads);
        for (var i = 0; i < 200; i++) { hq.Does("j2", "read"); hq.Does("j7", "write"); }
        Assert.Equal((lines, reads), (said.Count, box.Reads));
        hq.Does("j2", null);
        hq.Does("j2", null);
        Assert.Equal(("work", "write", "j7"), Who(Page(Board(HqNewsOf(said[^1]))), 7));
        Assert.Equal("wait", Who(Page(Board(HqNewsOf(said[^1]))), 2).Item1);
        Assert.Equal(lines + 1, said.Count);
    }

    private static HqNews HqNewsOf(string line) => HqNews.From(line)!;

    // ---- the wiring (her Mind and her engine do not run in these tests) ----

    private static string Src(params string[] path)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Sahar.slnx"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine([dir!.FullName, "src", .. path])).ReplaceLineEndings("\n");
    }

    private static string Between(string text, string from, string to)
    {
        var rest = text[text.IndexOf(from, StringComparison.Ordinal)..];
        return rest[..rest.IndexOf(to, StringComparison.Ordinal)];
    }

    /// <summary>«لا توقّظ عقلها»: the page's request reads her engine's memory; nothing in it reaches for her Mind or writes a log line.
    /// «انسي كل شي» and a new Mind reach that memory too.</summary>
    [Fact]
    public void EngineWiring_AskingNeverReachesHerMind_AndForgettingReachesTheIsland()
    {
        var jobs = Src("Sahar.Engine", "Mind", "MindEngine.Jobs.cs");
        var asked = Between(jobs, "Pipe.RegisterAsync(\"hq\"", "Pipe.Register(\"hermes-status\"");
        Assert.Contains("_hq.Json(", asked);
        Assert.DoesNotContain("Send", asked);
        Assert.DoesNotContain("Log.", asked);
        Assert.Contains("_hq.Clear()", Between(jobs, "private void ForgetJobs()", "\n    }"));
        Assert.Contains("_hq.MindStarted()", Between(jobs, "internal void MindStarted()", "\n"));
        Assert.Contains("case \"hq\": _hq.Seen(m.Data);", Src("Sahar.Engine", "Mind", "MindEngine.Runtime.cs"));
    }

    [Fact]
    public void MindWiring_EveryMoveIsTold()
    {
        var host = Src("Sahar.Mind", "Hermes", "ResearchHost.cs");
        Assert.Contains("_hq!.Does(id, what)", Between(host, "_runner = new JobRunner(", "};"));
        var team = Between(host, "_team = new TeamRunner(", "};\n        _hq");
        Assert.Contains("_hq!.Tell()", Between(team, "Pending = ", "\n"));
        Assert.Contains("_hq!.Tell()", Between(team, "Moved = ", "\n"));
        Assert.Contains("_hq.Tell()", Between(host, "public void Begin()", "ResendReady();"));
        var changed = Between(host, "private void Changed(Job j)", "_send(");
        Assert.Contains("_hq.Tell()", Between(changed, "JobRunner.TeamType", "return;"));
        Assert.Contains("_hq.Seen(j)", changed[changed.IndexOf("return;", StringComparison.Ordinal)..]);   // his quick search
        Assert.Contains("_hq.Asked(id)", Between(host, "private string? Queue(", "return id;"));
        Assert.Contains("_hq.Asked(id)", Between(host, "private void DeeperAck(", "\n    }"));
        Assert.Contains("_hq.Seen(", Between(host, "public void Begin()", "_hq.Tell()"));
        Assert.Contains("hq", Sahar.Core.Mind.Protocol.MindTypes.ToEngine);
    }

    [Fact]
    public void TheTeller_NeverStopsHerWork_AndLogsTheKindOnly()
    {
        Assert.True(Book().Change(f => f with { Runs = [Run("r1", TeamRunState.Planning)] }));
        List<string> logs = [];
        var hq = new HqTeller(Book(), _ => null, _ => null, _ => throw new InvalidOperationException(Question), () => _now) { Log = logs.Add };
        hq.Tell();
        hq.Does("j2", "read");
        Assert.All(logs, l => Assert.Equal("hq: not said (InvalidOperationException)", l));
        Assert.NotEmpty(logs);
    }
}
