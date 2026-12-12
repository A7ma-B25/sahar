using System.Text.RegularExpressions;
using Sahar.Core.Mind.Approvals;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Security;
using Sahar.Core.Teams;

namespace Sahar.Core.Tests.Teams;

/// <summary>2د spec §4.6 (Task 11): the meeting's clock, its code-built input, and the runner over a fake local brain.</summary>
public sealed class MeetingTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 8, 30, 0, TimeSpan.Zero);   // a Friday
    private const string Secret = "سنجابميك";

    private readonly string _root = Directory.CreateTempSubdirectory("sahar-meet-").FullName;
    private readonly List<string> _logs = [];
    private readonly List<string> _html = [];
    private LlmRequest? _request;

    public void Dispose() { try { Directory.Delete(_root, recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    private TeamBook Book(TeamFile? f = null)
    {
        var b = new TeamBook(new SecretBox(Path.Combine(_root, "jobs"), new TestKeyWrap()), () => Now);
        if (f is not null) b.Change(_ => f);
        return b;
    }

    private static TeamFile Filled() => new(
        [new TeamRun("r1", "شو " + Secret + "؟", StaffRegistry.Research, TeamRunState.Done, [], Now)],
        new TeamScore(7, new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero), ["q3:cite", "q5:few"]), null,
        [new TeamCorrection("r1", Now.AddDays(-1), "الرقم غلط"), new TeamCorrection("r1", Now.AddDays(-2), null)],
        [new TeamOutcome(Now.AddDays(-1), true, null), new TeamOutcome(Now.AddDays(-2), true, null), new TeamOutcome(Now.AddDays(-3), false, "no-parts"),
         new TeamOutcome(Now.AddDays(-20), false, "old-code")]);

    private MeetingRunner Runner(Func<CancellationToken, Task<ILlm?>> brain, TeamBook? book = null, Func<string, string?>? write = null) =>
        new(book ?? Book(Filled()), brain, write ?? (h => { _html.Add(h); return "2026-12-11 1030.html"; }), () => Now) { Log = _logs.Add };

    private sealed class Says(MeetingTests t, string text) : ILlm
    {
        public Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            t._request = request;
            return Task.FromResult(new LlmReply(text, 0, 0, TimeSpan.Zero, TimeSpan.Zero));
        }
    }

    private Func<CancellationToken, Task<ILlm?>> Brain(string text) => _ => Task.FromResult<ILlm?>(new Says(this, text));

    // ---- the clock ----

    private static readonly DateTime Fri = new(2026, 12, 11, 10, 0, 0), Sat = new(2026, 12, 12, 10, 0, 0), Mon = new(2026, 12, 14, 10, 0, 0);
    private static readonly DateOnly PrevFri = new(2026, 12, 4);

    [Fact] public void Clock_FridayIdleOnCharger_Due() => Assert.True(MeetingClock.Due(Fri, true, DayOfWeek.Friday, PrevFri, true, false));
    [Fact] public void Clock_OnBattery_NotDue() => Assert.False(MeetingClock.Due(Fri, true, DayOfWeek.Friday, PrevFri, true, true));
    [Fact] public void Clock_NotIdle_NotDue() => Assert.False(MeetingClock.Due(Fri, true, DayOfWeek.Friday, PrevFri, false, false));
    [Fact] public void Clock_Off_NotDue() => Assert.False(MeetingClock.Due(Fri, false, DayOfWeek.Friday, PrevFri, true, false));
    [Fact] public void Clock_SaturdayAfterBusyFriday_Due() => Assert.True(MeetingClock.Due(Sat, true, DayOfWeek.Friday, PrevFri, true, false));
    [Fact] public void Clock_HeldThisWeek_NotDue() => Assert.False(MeetingClock.Due(Sat, true, DayOfWeek.Friday, new DateOnly(2026, 12, 11), true, false));

    [Fact]
    public void Clock_NeverHeld_OnlyOnTheDay()
    {
        Assert.False(MeetingClock.Due(Mon, true, DayOfWeek.Friday, null, true, false));
        Assert.True(MeetingClock.Due(Fri, true, DayOfWeek.Friday, null, true, false));
    }

    // ---- the input ----

    [Fact]
    public void Input_IsCodeBuilt()
    {
        var s = MeetingInput.Build(Filled(), "[]", Now);
        Assert.Contains("7/10", s);
        Assert.Contains("2026-12-05", s);
        Assert.Contains("q3:cite", s);
        Assert.Contains("خلص 2، فشل 1 (no-parts)", s);   // the week only: the old failure is out
        Assert.DoesNotContain("old-code", s);
        Assert.Contains("تصحيحاته: 2", s);
        Assert.Contains("الرقم غلط", s);
        Assert.DoesNotContain(Secret, s);   // never a run's question
        Assert.Contains("ما في علامة لسا", MeetingInput.Build(new TeamFile([], null, null, [], []), "[]", Now));
    }

    [Fact]
    public void Answers_FromSuggestItemsSinceThen_AndTheInputShowsThem()
    {
        var turn = new ApprovalTurn("m1", "meeting", ActSource.Self, false, null, false);
        Approval A(string text, ApprovalState st, ApprovalKind k, DateTimeOffset at) =>
            new("id", "p", k, st, ApprovalBook.SuggestTool, "{}", turn, text, at, at.AddDays(7), Reason: st == ApprovalState.Done ? "yes" : st == ApprovalState.Refused ? "no" : null);
        var json = MeetingInput.Answers(
        [
            A("سؤال إي", ApprovalState.Done, ApprovalKind.Question, Now.AddDays(-6)),
            A("سؤال لا", ApprovalState.Refused, ApprovalKind.Question, Now.AddDays(-5)),
            A("سؤال لسا", ApprovalState.Pending, ApprovalKind.Question, Now.AddDays(-4)),
            A("قديم", ApprovalState.Done, ApprovalKind.Question, Now.AddDays(-20)),
            A("مو سؤال", ApprovalState.Done, ApprovalKind.Moment, Now.AddDays(-3)),
            A("تغيّر", ApprovalState.Refused, ApprovalKind.Question, Now.AddDays(-2)) with { Reason = "changed" },
        ], Now.AddDays(-7));
        using (var doc = System.Text.Json.JsonDocument.Parse(json))
            Assert.Equal(["yes", "no", "none", "none"], doc.RootElement.EnumerateArray().Select(e => e.GetProperty("answer").GetString()));
        var input = MeetingInput.Build(Filled(), json, Now);
        Assert.Contains("سؤال إي = yes", input);
        Assert.Contains("سؤال لا = no", input);
        Assert.Contains("سؤال لسا = none", input);
    }

    // ---- the runner ----

    [Fact]
    public async Task Meeting_AtMostThreeSuggestions()
    {
        var r = await Runner(Brain("{\"summary\":\"كل شي تمام\",\"suggestions\":[\"سؤال واحد\",\"شوفي https://x\",\"سؤال تاني\",\"سؤال تالت\",\"سؤال رابع\"]}"))
            .RunAsync("[]", true, [], CancellationToken.None);
        Assert.Equal(["سؤال واحد", "سؤال تاني", "سؤال تالت"], r.Suggestions);
        Assert.Equal("done", r.Code);
        Assert.Equal("2026-12-11 1030.html", r.File);
        Assert.Contains("كل شي تمام", Assert.Single(_html));
        Assert.Null(_request!.Tools);   // she can call nothing
        Assert.Equal(MeetingRunner.Schema, _request.JsonSchema);
    }

    [Fact]
    public async Task Meeting_CapsAndStripsTheLeadersText()
    {
        var long600 = new string('ا', 900);
        var r = await Runner(Brain("{\"summary\":\"" + long600 + "\",\"suggestions\":[\"سطر\\nتاني [1]\",\"" + new string('ب', 201) + "\",\"\"]}"))
            .RunAsync("[]", true, [], CancellationToken.None);
        Assert.Equal(["سطر تاني"], r.Suggestions);
        Assert.Contains(new string('ا', 600), _html[0]);
        Assert.DoesNotContain(new string('ا', 601), _html[0]);
    }

    [Fact]
    public async Task Meeting_HtmlEncodesTheLeadersText()
    {
        await Runner(Brain("{\"summary\":\"<script>x</script>\",\"suggestions\":[\"<b>سؤال</b>\"]}")).RunAsync("[]", true, [], CancellationToken.None);
        Assert.DoesNotContain("<script>", _html[0]);
        Assert.DoesNotContain("<b>", _html[0]);
        Assert.Contains("&lt;script&gt;", _html[0]);
    }

    [Theory]
    [InlineData("nope")]
    [InlineData("{\"x\":1}")]
    public async Task Meeting_BrainDown_ReportWithNumbersNoSuggestions(string reply)
    {
        foreach (var brain in new Func<CancellationToken, Task<ILlm?>>[] { Brain(reply), _ => Task.FromResult<ILlm?>(null), _ => throw new MindRuntimeException("load-failed") })
        {
            _html.Clear();
            var r = await Runner(brain).RunAsync("[]", true, [], CancellationToken.None);
            Assert.Equal("no-brain", r.Code);
            Assert.NotNull(r.File);
            Assert.Empty(r.Suggestions);
            Assert.Contains(TeamCompose.NoSummary, _html[0]);
            Assert.Contains("7/10", _html[0]);   // the numbers are there
        }
    }

    [Fact]
    public async Task Meeting_Late_IsNoBrain_AndHerStopStillThrows()
    {
        var quick = new MeetingRunner(Book(Filled()), _ => Task.Delay(Timeout.Infinite).ContinueWith(_ => (ILlm?)null, TaskScheduler.Default),
            h => "f.html", () => Now) { Delay = (_, _) => Task.CompletedTask, Log = _logs.Add };
        Assert.Equal("no-brain", (await quick.RunAsync("[]", true, [], CancellationToken.None)).Code);

        using var cts = new CancellationTokenSource();
        var stopped = new MeetingRunner(Book(Filled()), ct => Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => (ILlm?)null, TaskScheduler.Default),
            h => "f.html", () => Now);
        var run = stopped.RunAsync("[]", true, [], cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }

    [Fact]
    public async Task Meeting_FileFailed_NoSuggestions()
    {
        var r = await Runner(Brain("{\"summary\":\"تمام\",\"suggestions\":[\"سؤال\"]}"), write: _ => null).RunAsync("[]", true, [], CancellationToken.None);
        Assert.Equal(("file-failed", null), (r.Code, r.File));
        Assert.Empty(r.Suggestions);
        Assert.Contains("meet: file-failed", _logs);
    }

    [Fact]
    public void Meeting_HasNoWayToStartWorkOrGoOnline()
    {
        var ctor = Assert.Single(typeof(MeetingRunner).GetConstructors());
        Assert.Equal([typeof(TeamBook), typeof(Func<CancellationToken, Task<ILlm?>>), typeof(Func<string, string?>), typeof(Func<DateTimeOffset>)],
            ctor.GetParameters().Select(p => p.ParameterType));
    }

    [Fact]
    public async Task Meeting_LogsCodesOnly()
    {
        await Runner(Brain("{\"summary\":\"تمام\",\"suggestions\":[\"سؤال\"]}")).RunAsync("[]", true, [], CancellationToken.None);
        await Runner(Brain("bad")).RunAsync("[]", true, [], CancellationToken.None);
        await Runner(Brain("bad"), write: _ => null).RunAsync("[]", true, [], CancellationToken.None);
        Assert.Equal(["meet: done suggestions=1", "meet: no-brain", "meet: file-failed"], _logs);
        Assert.All(_logs, l => Assert.Matches(new Regex("^meet: [a-z0-9= -]*$"), l));
    }

    // ---- 2هـ-1 Task 7: the meeting without Hermes, the «الأمن» section, the spike question ----

    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.LocalDateTime);
    private const string Reply = "{\"summary\":\"كل شي تمام\",\"suggestions\":[\"سؤال واحد\",\"سؤال تاني\"]}";

    private static SecurityDay Day(int back, int scanned, int flagged, int asked = 0, int yes = 0, int order = 0) =>
        new(Today.AddDays(-back), scanned, flagged, 0, 0, order, 0, 0, asked, yes, 0);

    private static string SecuritySection(string html)
    {
        var from = html.IndexOf("<h2>الأمن</h2>", StringComparison.Ordinal);
        Assert.True(from >= 0, "the «الأمن» section is there");
        var to = html.IndexOf("<h2>", from + 5, StringComparison.Ordinal);
        return html[from..(to < 0 ? html.Length : to)];
    }

    [Fact]
    public async Task MeetingRunner_ResearchOff_SecurityOnlyNoBrainAsk()
    {
        var asked = false;
        var r = await Runner(_ => { asked = true; return Task.FromResult<ILlm?>(new Says(this, Reply)); }, new TeamBook(new DeadBox(), () => Now))   // the book is not even read
            .RunAsync("[]", false, [Day(1, 20, 3, asked: 2, yes: 1)], CancellationToken.None);
        Assert.False(asked);
        Assert.Null(_request);
        Assert.Equal(("done", "2026-12-11 1030.html"), (r.Code, r.File));
        Assert.Empty(r.Suggestions);
        var html = Assert.Single(_html);
        Assert.Contains("<h2>الأمن</h2>", html);
        Assert.Contains("نصوص انفحصت: 20 (الأسبوع الماضي: 0)", html);
        Assert.DoesNotContain("<h2>الأرقام</h2>", html);
        Assert.DoesNotContain("<h2>الملخص</h2>", html);   // the research part is absent, not «no summary»
        Assert.DoesNotContain(TeamCompose.NoSummary, html);
        Assert.Equal(["meet: done suggestions=0"], _logs);
    }

    [Fact]
    public async Task MeetingRunner_Both_TwoSections()
    {
        var r = await Runner(Brain(Reply)).RunAsync("[]", true, [Day(1, 20, 4, asked: 2, yes: 1, order: 3), Day(9, 8, 1)], CancellationToken.None);
        Assert.Equal("done", r.Code);
        var html = Assert.Single(_html);
        Assert.Contains("<h2>الأرقام</h2>", html);
        Assert.Contains("7/10", html);
        Assert.Contains("كل شي تمام", html);
        var sec = SecuritySection(html);
        Assert.Contains("نصوص انفحصت: 20 (الأسبوع الماضي: 8)", sec);
        Assert.Contains("منها فيها شي مدسوس: 4 (الأسبوع الماضي: 1)", sec);
        Assert.Contains("أوامر: 3 (الأسبوع الماضي: 0)", sec);
        Assert.Contains("المرات اللي الحارس سألك فيها: 2", sec);
        Assert.Contains("حكم الفحص التاني بإي: 1", sec);
        Assert.Equal(["سؤال واحد", "سؤال تاني"], r.Suggestions);   // no spike: only the leader's
    }

    [Fact]
    public async Task MeetingRunner_Spike_QuestionAppended()
    {
        var spike = new[] { Day(1, 30, 6) };   // 6 flagged, nothing before: a spike
        var r = await Runner(Brain("{\"summary\":\"تمام\",\"suggestions\":[\"أ\",\"ب\",\"ج\",\"د\"]}")).RunAsync("[]", true, spike, CancellationToken.None);
        Assert.Equal(["أ", "ب", "ج", SecurityWeek.SpikeQuestion], r.Suggestions);   // after the leader's three
        Assert.Contains("meet: done suggestions=4", _logs);
        Assert.Contains(SecurityWeek.SpikeQuestion, Assert.Single(_html));

        var off = await Runner(Brain(Reply)).RunAsync("[]", false, spike, CancellationToken.None);   // also without research
        Assert.Equal([SecurityWeek.SpikeQuestion], off.Suggestions);

        var calm = await Runner(Brain(Reply)).RunAsync("[]", false, [Day(1, 30, 4)], CancellationToken.None);
        Assert.Empty(calm.Suggestions);
    }

    [Fact]
    public async Task MeetingRunner_TallyUnreadable_ReportSaysSo()
    {
        var r = await Runner(Brain(Reply)).RunAsync("[]", false, null, CancellationToken.None);
        Assert.Equal(("done", "2026-12-11 1030.html"), (r.Code, r.File));   // it counts as held
        Assert.Empty(r.Suggestions);
        var sec = SecuritySection(Assert.Single(_html));
        Assert.Contains("ما قدرت اقرا أرقام الأمن", sec);
        Assert.DoesNotContain("<li>", sec);
    }

    [Fact]
    public void Meeting_Html_SecurityNumbersOnly()
    {
        // the section is the same fixed words whatever the numbers are: only digits move (no letter of any scanned text can get in)
        string Sec(SecurityWeek w, SecurityWeek p) => SecuritySection(TeamHtml.Meeting(null, w, p, null, [], Now.LocalDateTime));
        var a = Sec(new(11, 7, 1, 2, 3, 4, 5, 6, 7), new(21, 17, 11, 12, 13, 14, 15, 16, 17));
        var b = Sec(new(90, 80, 70, 60, 50, 40, 30, 20, 10), new(1, 2, 3, 4, 5, 6, 7, 8, 9));
        Assert.Equal(Regex.Replace(a, "[0-9]+", "#"), Regex.Replace(b, "[0-9]+", "#"));
        Assert.Equal(9, Regex.Matches(a, "الأسبوع الماضي: ").Count);
        Assert.DoesNotMatch("[A-Za-z]", Regex.Replace(a, "<[^>]*>", ""));   // no Latin letter outside the tags
        Assert.Matches(new Regex("^[0-9]+$"), Regex.Match(a, @"أوامر: ([0-9]+)").Groups[1].Value);
    }

    [Fact]
    public async Task Meeting_StopAfterTheBrainAnswersNull_StillThrows()
    {
        using var cts = new CancellationTokenSource();
        var runner = Runner(_ => { cts.Cancel(); return Task.FromResult<ILlm?>(null); });   // the brain ends normally (null) AFTER his stop
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAsync("[]", true, [], cts.Token));
        Assert.Empty(_html);
    }

    [Fact]
    public async Task Meeting_ResearchOff_StopAlreadyAsked_ThrowsAndWritesNothing()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Runner(Brain(Reply)).RunAsync("[]", false, [], cts.Token));
        Assert.Empty(_html);
    }

    private sealed class DeadBox : ISecretBox
    {
        public byte[]? Read(string name) => null;
        public void Write(string name, ReadOnlySpan<byte> data) => throw new IOException();
        public void Delete(string name) { }
        public bool TryRead(string name, out byte[]? data) { data = null; return false; }
    }

    [Fact]
    public async Task Meeting_BookUnreadable_NoBrainNoFileNoNumbersInvented()
    {
        var asked = false;
        var r = await Runner(_ => { asked = true; return Task.FromResult<ILlm?>(new Says(this, "{}")); }, new TeamBook(new DeadBox(), () => Now))
            .RunAsync("[]", true, [], CancellationToken.None);
        Assert.Equal(("book", null), (r.Code, r.File));
        Assert.Empty(r.Suggestions);
        Assert.False(asked);
        Assert.Empty(_html);
        Assert.Equal(["meet: book"], _logs);
    }

    [Fact]
    public void MindWiring_BusyWhileAMeetingRuns_SoTheIdleUnloaderLeavesHerBrain()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Sahar.slnx"))) dir = dir.Parent;
        var host = File.ReadAllText(Path.Combine(dir!.FullName, "src", "Sahar.Mind", "Hermes", "ResearchHost.cs"));
        var busy = host[host.IndexOf("public bool Busy", StringComparison.Ordinal)..];
        Assert.Contains("Volatile.Read(ref _meeting)", busy[..busy.IndexOf('}')]);
    }

    // ---- 2هـ-2 Task 6: the weekly memory tidy inside the meeting ----

    private MindStore MemStore() => new(new SecretBox(Path.Combine(_root, "mind"), new TestKeyWrap()), () => Now, () => new LearnConsent(true, true, true, true), () => 30);
    private ApprovalBook MemBook() => new(new SecretBox(Path.Combine(_root, "box"), new TestKeyWrap()), () => Now);
    private static TidyFinding DupOf(MemoryItem a, MemoryItem b, bool sens = false) => new(TidyKind.Dup, a.Id, b.Id, sens);

    private static string MemorySection(string html)
    {
        var from = html.IndexOf("<h2>الذاكرة</h2>", StringComparison.Ordinal);
        Assert.True(from >= 0, "the «الذاكرة» section is there");
        var to = html.IndexOf("<h2>", from + 5, StringComparison.Ordinal);
        return html[from..(to < 0 ? html.Length : to)];
    }

    [Fact]
    public async Task Meeting_MemoryOn_SectionAndFindingsReturned()
    {
        TidyFinding[] found = [new(TidyKind.Dup, "a1", "b1", false), new(TidyKind.Stale, "c1", null, false)];
        var r = await Runner(Brain(Reply)).RunAsync("[]", false, [], CancellationToken.None, found);
        Assert.Equal(found, r.Tidy);
        var sec = MemorySection(Assert.Single(_html));
        Assert.Contains(MemoryLines.WeekAsked(2), sec);

        _html.Clear();
        var none = await Runner(Brain(Reply)).RunAsync("[]", false, [], CancellationToken.None, []);
        Assert.Empty(none.Tidy!);
        Assert.Contains(MemoryLines.WeekNone, MemorySection(Assert.Single(_html)));
    }

    [Fact]
    public async Task Meeting_MemoryOff_NoTidyNoSection()
    {
        var r = await Runner(Brain(Reply)).RunAsync("[]", false, [], CancellationToken.None);
        Assert.Null(r.Tidy);
        Assert.DoesNotContain("الذاكرة", Assert.Single(_html));
    }

    [Fact]
    public void Meeting_Html_MemoryNumbersOnly()
    {
        string Sec(params TidyFinding[] f) => MemorySection(TeamHtml.Meeting(null, null, null, null, [], Now.LocalDateTime, f));
        var a = Sec(new(TidyKind.Dup, "SECRETAAA", "SECRETBBB", false), new(TidyKind.Stale, "SECRETCCC", null, true));
        var b = Sec(new(TidyKind.Dup, "x", "y", false), new(TidyKind.Dup, "z", "w", false), new(TidyKind.Contra, "u", "v", false));
        Assert.DoesNotContain("SECRET", a);
        Assert.Equal(Regex.Replace(a, "[0-9]+", "#"), Regex.Replace(b, "[0-9]+", "#"));
        Assert.DoesNotMatch("[A-Za-z]", Regex.Replace(a, "<[^>]*>", ""));
    }

    [Fact]
    public void MeetingDone_Findings_FixesInBox()
    {
        var s = MemStore(); var book = MemBook();
        var a = s.AddMemory("بحب القهوة", MemoryKind.Fact, Sensitivity.None); var b = s.AddMemory("بحب القهوة كتير", MemoryKind.Fact, Sensitivity.None);
        Assert.Equal(1, MemoryTidyBox.Ask([DupOf(a, b)], s, book, "m1"));
        var p = Assert.Single(book.Pending());
        Assert.Equal(ApprovalKind.MemoryFix, p.Kind);
        Assert.Equal(MemoryLines.Dup("بحب القهوة", "بحب القهوة كتير"), p.Question);
        Assert.Equal(["خلّي الأولى", "خلّي التانية", "خلّين التنتين"], p.Options!.Select(o => o.Label));
    }

    [Fact]
    public void MeetingDone_SensitiveFinding_QuestionWithoutText()
    {
        var s = MemStore(); var book = MemBook();
        var a = s.AddMemory("عندي مرض سرّي", MemoryKind.Fact, Sensitivity.Health); var b = s.AddMemory("عندي مرض سرّي كتير", MemoryKind.Fact, Sensitivity.Health);
        Assert.Equal(1, MemoryTidyBox.Ask([DupOf(a, b, sens: true)], s, book, "m1"));
        var p = Assert.Single(book.Pending());
        Assert.Equal(ApprovalKind.Question, p.Kind);
        Assert.Equal(MemoryLines.SensitiveDup, p.Question);
        Assert.DoesNotContain("سرّي", p.Question + p.Args);
        Assert.Null(p.Options);
    }

    [Fact]
    public void MeetingDone_SameFindingTwice_OneQuestionOnly()
    {
        var s = MemStore(); var book = MemBook();
        var a = s.AddMemory("بحب القهوة", MemoryKind.Fact, Sensitivity.None); var b = s.AddMemory("بحب القهوة كتير", MemoryKind.Fact, Sensitivity.None);
        var c = s.AddMemory("ساكن بحلب", MemoryKind.Fact, Sensitivity.None);
        Assert.Equal(1, MemoryTidyBox.Ask([DupOf(a, b)], s, book, "m1"));
        Assert.Equal(0, MemoryTidyBox.Ask([DupOf(a, b)], s, book, "m2"));                          // the same pair a week later: still unanswered
        Assert.Equal(0, MemoryTidyBox.Ask([new(TidyKind.Stale, b.Id, null, false)], s, book, "m3"));   // one of its ids has an open question
        Assert.Equal(1, MemoryTidyBox.Ask([new(TidyKind.Stale, c.Id, null, false)], s, book, "m4"));
        Assert.Equal(2, book.Pending().Count);
        // sensitive ones too: no text, but the ids are known
        var x = s.AddMemory("سرّ", MemoryKind.Fact, Sensitivity.Health);
        Assert.Equal(1, MemoryTidyBox.Ask([new(TidyKind.Stale, x.Id, null, true)], s, book, "m5"));
        Assert.Equal(0, MemoryTidyBox.Ask([new(TidyKind.Stale, x.Id, null, true)], s, book, "m6"));
    }

    [Fact]
    public void Ask_AnsweredKeepBoth_NotAskedAgain()
    {
        var s = MemStore(); var book = MemBook();
        var a = s.AddMemory("بحب القهوة", MemoryKind.Fact, Sensitivity.None); var b = s.AddMemory("بحب القهوة كتير", MemoryKind.Fact, Sensitivity.None);
        Assert.Equal(1, MemoryTidyBox.Ask([DupOf(a, b)], s, book, "m1"));
        var (_, opt, first) = book.Choose(Assert.Single(book.Pending()).Id, 2);   // «خلّين التنتين»: nothing changes
        Assert.True(first);
        Assert.Empty(opt!.Strike);
        Assert.Equal(0, MemoryTidyBox.Ask([DupOf(a, b)], s, book, "m2"));   // a week later: he already said
        Assert.Empty(book.Pending());
    }

    [Fact]
    public void Ask_FixFailed_AskedAgain()
    {
        // her memory could not be written on his pick: nothing changed, so the question is not answered and comes back next week
        var s = MemStore(); var book = MemBook();
        var a = s.AddMemory("بحب القهوة", MemoryKind.Fact, Sensitivity.None); var b = s.AddMemory("بحب القهوة كتير", MemoryKind.Fact, Sensitivity.None);
        Assert.Equal(1, MemoryTidyBox.Ask([DupOf(a, b)], s, book, "m1"));
        var id = Assert.Single(book.Pending()).Id;
        Assert.True(book.Choose(id, 0).First);
        book.Settle(id, ApprovalState.Failed, "failed");   // what the engine does when the write throws
        Assert.Equal(1, MemoryTidyBox.Ask([DupOf(a, b)], s, book, "m2"));
    }

    [Fact]
    public void Ask_TargetStoredSorted()
    {
        var s = MemStore(); var book = MemBook();
        var a = s.AddMemory("بحب القهوة", MemoryKind.Fact, Sensitivity.None); var b = s.AddMemory("بحب القهوة كتير", MemoryKind.Fact, Sensitivity.None);
        var (lo, hi) = string.CompareOrdinal(a.Id, b.Id) < 0 ? (a, b) : (b, a);
        Assert.Equal(1, MemoryTidyBox.Ask([DupOf(hi, lo)], s, book, "m1"));   // the tidy's order is not the stored one
        Assert.Equal(lo.Id + "|" + hi.Id, Assert.Single(book.Pending()).Target);
    }

    [Fact]
    public void Ask_AnsweredReversedPair_NotAskedAgain()
    {
        var s = MemStore(); var book = MemBook();
        var a = s.AddMemory("بحب القهوة", MemoryKind.Fact, Sensitivity.None); var b = s.AddMemory("بحب القهوة كتير", MemoryKind.Fact, Sensitivity.None);
        var (lo, hi) = string.CompareOrdinal(a.Id, b.Id) < 0 ? (a, b) : (b, a);
        Assert.Equal(1, MemoryTidyBox.Ask([DupOf(lo, hi)], s, book, "m1"));
        Assert.True(book.Choose(Assert.Single(book.Pending()).Id, 2).First);   // «خلّين التنتين»
        Assert.Equal(0, MemoryTidyBox.Ask([DupOf(hi, lo)], s, book, "m2"));   // the same two, the other way round: he already said
        // an answer kept before the order was fixed: compared sorted too
        var c = s.AddMemory("ساكن بحلب", MemoryKind.Fact, Sensitivity.None); var d = s.AddMemory("ساكن بحلب من زمان", MemoryKind.Fact, Sensitivity.None);
        var (clo, chi) = string.CompareOrdinal(c.Id, d.Id) < 0 ? (c, d) : (d, c);
        var (q, opts) = MemoryFix.Build(DupOf(clo, chi), s);
        var old = book.AddFix(q, opts!, "m0", chi.Id + "|" + clo.Id)!;
        Assert.True(book.Choose(old.Id, 2).First);
        Assert.Equal(0, MemoryTidyBox.Ask([DupOf(clo, chi)], s, book, "m3"));
    }

    [Fact]
    public void Ask_ExpiredUnanswered_AskedAgain()
    {
        var t = Now;
        var s = MemStore();
        var book = new ApprovalBook(new SecretBox(Path.Combine(_root, "box"), new TestKeyWrap()), () => t);
        var a = s.AddMemory("بحب القهوة", MemoryKind.Fact, Sensitivity.None); var b = s.AddMemory("بحب القهوة كتير", MemoryKind.Fact, Sensitivity.None);
        Assert.Equal(1, MemoryTidyBox.Ask([DupOf(a, b)], s, book, "m1"));
        t += ApprovalBook.Question + TimeSpan.FromMinutes(1);   // a week passed with no answer
        Assert.Equal(ApprovalState.Expired, Assert.Single(book.Recent()).State);
        Assert.Equal(1, MemoryTidyBox.Ask([DupOf(b, a)], s, book, "m2"));   // not his answer: asked again, whatever the order
    }

    [Fact]
    public void EngineWiring_FixWriteFails_SettledFailedNotRefused()
    {
        var body = Between(Src("Sahar.Engine", "Mind", "MindEngine.Approvals.cs"), "public string? AnswerFixFromBox", "\n    }\n");
        Assert.Contains("_approvals.Settle(id, ApprovalState.Failed, \"failed\");", body);
        Assert.DoesNotContain("ApprovalState.Refused, \"failed\"", body);
    }

    [Fact]
    public void Ask_SensitiveAnswered_NotAskedAgain()
    {
        var s = MemStore(); var book = MemBook();
        var a = s.AddMemory("عندي مرض سرّي", MemoryKind.Fact, Sensitivity.Health); var b = s.AddMemory("عندي مرض سرّي كتير", MemoryKind.Fact, Sensitivity.Health);
        Assert.Equal(1, MemoryTidyBox.Ask([DupOf(a, b, sens: true)], s, book, "m1"));
        Assert.True(book.Answer(Assert.Single(book.Pending()).Id, false).First);
        Assert.Equal(0, MemoryTidyBox.Ask([DupOf(a, b, sens: true)], s, book, "m2"));
        Assert.Empty(book.Pending());
    }

    [Fact]
    public void Tidy_TakesHalfTheMeetLimit() => Assert.Equal(MeetingRunner.MeetLimit / 2, MeetingTidy.Limit);   // tidy then meeting: never past the one limit

    [Fact]
    public void MindWiring_TidyBrainMarkedUsed()
    {
        var brain = Between(Src("Sahar.Mind", "Hermes", "ResearchHost.cs"), "private async Task<ILlm?> MeetBrainAsync", "\n    }");
        Assert.Contains("new UsedLlm(new HerLlm(_runtime), _used)", brain);   // the idle unload cannot fire mid-tidy, as in the exam
    }

    [Fact]
    public void MeetingDone_VanishedTarget_NothingAsked()
    {
        var s = MemStore(); var book = MemBook();
        Assert.Equal(0, MemoryTidyBox.Ask([new(TidyKind.Stale, "gone", null, false)], s, book, "m1"));
        Assert.Empty(book.Pending());
    }

    [Fact]
    public void Wire_FindingsTravelAsIdsAndKindsOnly()
    {
        TidyFinding[] f = [new(TidyKind.Dup, "a1", "b1", false), new(TidyKind.Contra, "a2", "b2", true), new(TidyKind.Stale, "a3", null, false)];
        var json = TidyWire.Json(f);
        Assert.Equal(f, TidyWire.Parse(json));
        Assert.Equal("[{\"k\":\"dup\",\"a\":\"a1\",\"b\":\"b1\",\"s\":false},{\"k\":\"contra\",\"a\":\"a2\",\"b\":\"b2\",\"s\":true},{\"k\":\"stale\",\"a\":\"a3\",\"s\":false}]", json);
        Assert.Empty(TidyWire.Parse("not json"));
        Assert.Empty(TidyWire.Parse("[{\"k\":\"zap\",\"a\":\"a\"}]"));
        Assert.Empty(TidyWire.Parse(null));
    }

    private sealed class Counts(string answer) : ILlm
    {
        public int Calls;
        public Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new LlmReply(answer, 0, 0, TimeSpan.Zero, TimeSpan.Zero));
        }
    }

    [Fact]
    public async Task Meeting_TidyAsksTheBrainItIsGiven()
    {
        var s = MemStore();
        s.AddMemory("بحب القهوة", MemoryKind.Fact, Sensitivity.None); s.AddMemory("بحب القهوة كتير", MemoryKind.Fact, Sensitivity.None);
        var local = new Counts("same");
        var logs = new List<string>();
        var found = await MeetingTidy.FindAsync(s, _ => Task.FromResult<ILlm?>(local), () => Now, CancellationToken.None, logs.Add);
        Assert.Equal(1, local.Calls);
        Assert.Equal(TidyKind.Dup, Assert.Single(found!).Kind);
        Assert.Equal(["memory: tidy dup=1 contra=0 stale=0"], logs);
    }

    // ---- Task 6 review round 1 ----

    private static string Between(string text, string from, string to)
    {
        var a = text.IndexOf(from, StringComparison.Ordinal);
        Assert.True(a >= 0, from);
        return text[a..text.IndexOf(to, a, StringComparison.Ordinal)];
    }

    private static string Src(params string[] path)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Sahar.slnx"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine([dir!.FullName, "src", .. path])).Replace("\r\n", "\n");   // a Windows checkout has CRLF
    }

    [Fact]
    public void Meeting_TidySignature_OneLocalBrainSourceOnly()
    {
        var ps = typeof(MeetingTidy).GetMethod(nameof(MeetingTidy.FindAsync))!.GetParameters();
        // the one brain parameter is the Mind's local source; no other parameter can carry a brain or a brain maker
        static bool Brainy(Type t) => t == typeof(ILlm) || t.GetGenericArguments().Any(Brainy) || typeof(ILlm).IsAssignableFrom(t);
        var brainy = ps.Where(p => Brainy(p.ParameterType)).ToList();
        Assert.Equal(typeof(Func<CancellationToken, Task<ILlm?>>), Assert.Single(brainy).ParameterType);
        Assert.Equal("localBrain", brainy[0].Name);
        Assert.Equal([typeof(IMindStore), typeof(Func<CancellationToken, Task<ILlm?>>), typeof(Func<DateTimeOffset>), typeof(CancellationToken), typeof(Action<string>), typeof(TimeSpan?)],
            ps.Select(p => p.ParameterType));
    }

    [Fact]
    public void MindWiring_TidyTakesTheMeetingsLocalBrainOnly()
    {
        var host = Src("Sahar.Mind", "Hermes", "ResearchHost.cs");
        // the one place the Mind runs the tidy, with exactly this brain source and nothing before it, around it or beside it
        Assert.Equal(1, Regex.Matches(host, @"MeetingTidy\.FindAsync\(").Count);
        var call = Between(host, "MeetingTidy.FindAsync(", ";");
        Assert.Equal("MeetingTidy.FindAsync(store(), MeetBrainAsync, () => DateTimeOffset.Now, ct, MindLog.Write)", Regex.Replace(call, @"\s+", " ").Trim());
        // the brain: her own runtime, warmed; never an online, Hermes or big research one (any letter case)
        var brain = Between(host, "private async Task<ILlm?> MeetBrainAsync", "\n    }");
        Assert.Contains("new HerLlm(_runtime)", brain);
        Assert.DoesNotContain("online", brain, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("hermes", brain, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("big", brain, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("leader", brain, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Parse_LongList_CutToMax()
    {
        var f = Enumerable.Range(0, 40).Select(i => new TidyFinding(TidyKind.Stale, "id" + i, null, false)).ToList();
        var back = TidyWire.Parse(TidyWire.Json(f));
        Assert.Equal(MemoryTidy.MaxFindings, back.Count);
        Assert.Equal(f.Take(MemoryTidy.MaxFindings), back);
    }

    [Fact]
    public void Parse_SameIdTwice_Rejected()
    {
        var back = TidyWire.Parse("[{\"k\":\"dup\",\"a\":\"x\",\"b\":\"x\",\"s\":false},{\"k\":\"contra\",\"a\":\"p\",\"b\":\"q\",\"s\":false}]");
        Assert.Equal(new TidyFinding(TidyKind.Contra, "p", "q", false), Assert.Single(back));
    }

    [Fact]
    public async Task Tidy_SlowBrain_TimesOut_MeetingFinishes()
    {
        var s = MemStore();
        s.AddMemory("بحب القهوة", MemoryKind.Fact, Sensitivity.None); s.AddMemory("بحب القهوة كتير", MemoryKind.Fact, Sensitivity.None);
        var logs = new List<string>();
        var hang = new Hangs();
        var work = MeetingTidy.FindAsync(s, _ => Task.FromResult<ILlm?>(hang), () => Now, CancellationToken.None, logs.Add, TimeSpan.FromMilliseconds(200));
        Assert.Null(await work.WaitAsync(TimeSpan.FromSeconds(10)));   // null = the tidy failed; the meeting goes on without the section
        Assert.Contains("meet: memory failed", logs);
        // and the meeting itself still writes its report, with no memory section
        var r = await Runner(Brain(Reply)).RunAsync("[]", false, [], CancellationToken.None, null);
        Assert.Equal("done", r.Code);
        Assert.DoesNotContain("الذاكرة", Assert.Single(_html));
    }

    private sealed class IgnoresToken : ILlm
    {
        public async Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            await Task.Delay(Timeout.Infinite);   // never looks at the token
            return new LlmReply("none", 0, 0, TimeSpan.Zero, TimeSpan.Zero);
        }
    }

    [Fact]
    public async Task Tidy_BrainIgnoresToken_MeetingStillFinishes()
    {
        var s = MemStore();
        s.AddMemory("بحب القهوة", MemoryKind.Fact, Sensitivity.None); s.AddMemory("بحب القهوة كتير", MemoryKind.Fact, Sensitivity.None);
        var logs = new List<string>();
        var work = MeetingTidy.FindAsync(s, _ => Task.FromResult<ILlm?>(new IgnoresToken()), () => Now, CancellationToken.None, logs.Add, TimeSpan.FromMilliseconds(200));
        Assert.Null(await work.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(["meet: memory failed"], logs);
        var r = await Runner(Brain(Reply)).RunAsync("[]", false, [], CancellationToken.None, null);
        Assert.Equal("done", r.Code);
        // and her own stop still wins over a brain that ignores it
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            MeetingTidy.FindAsync(s, _ => Task.FromResult<ILlm?>(new IgnoresToken()), () => Now, stop.Token, null, TimeSpan.FromSeconds(30)).WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task Tidy_HerOwnStop_StillThrows()
    {
        var s = MemStore();
        s.AddMemory("بحب القهوة", MemoryKind.Fact, Sensitivity.None); s.AddMemory("بحب القهوة كتير", MemoryKind.Fact, Sensitivity.None);
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            MeetingTidy.FindAsync(s, _ => Task.FromResult<ILlm?>(new Hangs()), () => Now, stop.Token, null, TimeSpan.FromSeconds(30)).WaitAsync(TimeSpan.FromSeconds(10)));
    }

    private sealed class Hangs : ILlm
    {
        public async Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new LlmReply("none", 0, 0, TimeSpan.Zero, TimeSpan.Zero);
        }
    }

    [Fact]
    public async Task Tidy_NoBrainPairs_BrainNeverLoaded()
    {
        var s = MemStore();
        s.AddMemory("بحب القهوة", MemoryKind.Fact, Sensitivity.None);
        s.AddMemory("ساكن بحلب", MemoryKind.Fact, Sensitivity.None);   // no shared word: no pair needs a brain
        var loads = 0;
        var found = await MeetingTidy.FindAsync(s, _ => { loads++; return Task.FromResult<ILlm?>(new Counts("none")); }, () => Now, CancellationToken.None);
        Assert.Equal(0, loads);
        Assert.NotNull(found);
        // a pair that does need it loads it once
        s.AddMemory("بحب القهوة كتير", MemoryKind.Fact, Sensitivity.None);
        await MeetingTidy.FindAsync(s, _ => { loads++; return Task.FromResult<ILlm?>(new Counts("none")); }, () => Now, CancellationToken.None);
        Assert.Equal(1, loads);
    }

    [Fact]
    public async Task Tidy_BrainFailsToLoad_CodeOnlyFindsStand()
    {
        var s = MemStore();
        s.AddMemory("بحب القهوة", MemoryKind.Fact, Sensitivity.None); s.AddMemory("بحب القهوة", MemoryKind.Fact, Sensitivity.None);   // exact dup, by code
        s.AddMemory("بحب الشاي", MemoryKind.Fact, Sensitivity.None); s.AddMemory("بحب الشاي كتير", MemoryKind.Fact, Sensitivity.None);   // needs a brain
        var found = await MeetingTidy.FindAsync(s, _ => throw new IOException("no model"), () => Now, CancellationToken.None);
        Assert.NotNull(found);
        Assert.Equal(TidyKind.Dup, Assert.Single(found!).Kind);
    }
}
