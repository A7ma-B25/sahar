using System.Runtime.CompilerServices;
using Sahar.Core.Find;
using Sahar.Core.Mind.Runtime;

namespace Sahar.Core.Tests.Find;

/// <summary>0.32.1 B6: the loop, with a fake window, fetch, model and clock.</summary>
public class FindTurnTests
{
    private const string Text = "سعر كيلو البن المحمص اليوم 25000 ليرة سورية بمحلات الشام القديمة، والتوصيل مجاني لكل الأحياء.";
    private const string Good = """{"a":[{"p":1,"q":"سعر كيلو البن المحمص اليوم 25000 ليرة","t":"الكيلو بـ 25000 ليرة"}]}""";
    private const string Invented = """{"a":[{"p":1,"q":"سعر كيلو البن المحمص اليوم 25000 ليرة","t":"الكيلو بـ 31000 ليرة"}]}""";

    private static readonly FindRequest Ask = new(FindKind.Hers, "قديش سعر كيلو البن المحمص؟");

    private static SearchHit Hit(int i, string host = "") => new($"https://{(host.Length > 0 ? host : $"s{i}.example")}/p{i}", $"صفحة {i}", "");

    private sealed class Clock : TimeProvider
    {
        private readonly object _gate = new();
        private readonly List<Timer> _timers = [];
        public DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
        public readonly DateTimeOffset Start = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
        public double Seconds { get { lock (_gate) return (Now - Start).TotalSeconds; } }
        public override DateTimeOffset GetUtcNow() { lock (_gate) return Now; }
        public override ITimer CreateTimer(TimerCallback cb, object? state, TimeSpan due, TimeSpan period) { var t = new Timer(this, cb, state); t.Change(due, period); return t; }

        public void Advance(TimeSpan by)
        {
            List<Timer> due;
            lock (_gate) { Now += by; due = _timers.Where(t => t.At <= Now).ToList(); _timers.RemoveAll(due.Contains); }
            foreach (var t in due) t.Fire();
        }

        private sealed class Timer(Clock c, TimerCallback cb, object? s) : ITimer
        {
            public DateTimeOffset At;
            public bool Change(TimeSpan due, TimeSpan period)
            {
                lock (c._gate) { c._timers.Remove(this); if (due != Timeout.InfiniteTimeSpan) { At = c.Now + due; c._timers.Add(this); } }
                return true;
            }
            public void Fire() => cb(s);
            public void Dispose() { lock (c._gate) c._timers.Remove(this); }
            public ValueTask DisposeAsync() { Dispose(); return default; }
        }
    }

    private sealed class Window : IFindWindow
    {
        public Func<string, CancellationToken, Task<SearchReply>> Search = (q, ct) => Task.FromResult(new SearchReply(FindCode.Ok, [.. Enumerable.Range(1, 6).Select(i => Hit(i))]));
        public Func<string?, CancellationToken, Task<ChromePage>> Read = (url, ct) => Task.FromResult(new ChromePage(FindCode.Ok, "كروم", url ?? "https://front.example/", Text));
        public readonly List<string> Searches = [], ChromeSearches = [];
        public readonly List<string?> Reads = [];
        public int Renders, Stops;

        public Task<SearchReply> SearchAsync(string query, CancellationToken ct) { lock (Searches) Searches.Add(query); return Search(query, ct); }
        public Task<string?> RenderAsync(string url, CancellationToken ct) { Interlocked.Increment(ref Renders); return Task.FromResult<string?>(Text + " " + Text + " " + Text + " " + Text + " " + Text); }
        public Func<string, CancellationToken, Task<SearchReply>> ChromeSearch = (q, ct) => Task.FromResult(new SearchReply(FindCode.Ok, [Hit(1), Hit(2), Hit(3), Hit(4), Hit(5)]));
        public Task<SearchReply> ChromeSearchAsync(string query, CancellationToken ct) { ChromeSearches.Add(query); return ChromeSearch(query, ct); }
        public Task<ChromePage> ChromeReadAsync(string? url, CancellationToken ct) { Reads.Add(url); return Read(url, ct); }
        public Task StopAsync() { Stops++; return Task.CompletedTask; }
    }

    /// <summary>A model that answers with <see cref="Answer"/> (or hangs on null) and writes no queries unless told.</summary>
    private sealed class Model
    {
        public string? Answer = Good, Queries = """{"q":["سعر البن المحمص"]}""";
        public bool Throws, HangAfter;
        public readonly List<LlmRequest> Calls = [];
        public double AnswerAt = -1;
        public Func<double>? Now;

        public int AnswerCalls => Calls.Count(c => !IsQuery(c));
        public static bool IsQuery(LlmRequest r) => r.Messages[0].Content.StartsWith("اكتبي كلمات بحث", StringComparison.Ordinal);

        public async IAsyncEnumerable<string> Run(LlmRequest r, [EnumeratorCancellation] CancellationToken ct)
        {
            lock (Calls) Calls.Add(r);
            if (Throws) throw new HttpRequestException("down");
            if (IsQuery(r)) { yield return Queries!; yield break; }
            AnswerAt = Now?.Invoke() ?? -1;
            if (Answer is null) { await Task.Delay(Timeout.Infinite, ct); yield break; }
            foreach (var part in Answer.Chunk(20)) { await Task.Yield(); yield return new string(part); }
            if (HangAfter) await Task.Delay(Timeout.Infinite, ct);
        }
    }

    private sealed class Rig
    {
        public readonly Clock Clock = new();
        public readonly Window Window = new();
        public readonly Model Local = new(), Online = new();
        public Func<string, CancellationToken, Task<FindPage?>> Fetch;
        public bool Warm, WebOk = true, WithOnline;
        public Queue<string> Takes = new();
        public Func<CancellationToken, Task>? Idle;
        public readonly List<string> Phases = [], Partials = [];
        public readonly List<string> Fetched = [];

        public Rig()
        {
            Fetch = (url, ct) => { lock (Fetched) Fetched.Add(url); return Task.FromResult<FindPage?>(new FindPage(0, url, "بن", Text)); };
            Local.Now = Online.Now = () => Clock.Seconds;
        }

        public FindTurn Turn() => new(new FindDeps(Window, Fetch, Local.Run, WithOnline ? Online.Run : null, () => Warm,
            () => Takes.Count > 0 ? Takes.Dequeue() : FindCode.Ok, () => WebOk, 8192, Clock, Idle));

        public async Task<FindAnswer> Run(FindRequest? r = null, CancellationToken ct = default)
        {
            var run = Turn().RunAsync(r ?? Ask, Phases.Add, Partials.Add, ct);
            for (int i = 0; i < 800 && !run.IsCompleted; i++)
            {
                await Task.Delay(1);
                Clock.Advance(TimeSpan.FromMilliseconds(250));
            }
            return await run.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    [Fact]
    public async Task Happy_OneModelCallForTheAnswer()
    {
        var rig = new Rig();
        var a = await rig.Run();
        Assert.Equal(FindCode.Ok, a.Code);
        Assert.Equal("الكيلو بـ 25000 ليرة", Assert.Single(a.Items).Text);
        Assert.Equal("https://s1.example/p1", Assert.Single(a.Sources).Url);
        Assert.Equal(1, rig.Local.AnswerCalls);
        Assert.Single(rig.Local.Calls);   // cold brain: no query call
        Assert.Equal([FindWords.Searching, FindWords.Reading(6), FindWords.Thinking], rig.Phases);
        Assert.Equal("الكيلو بـ 25000 ليرة. ", Assert.Single(rig.Partials));
        Assert.Equal(6, rig.Fetched.Count);
    }

    [Fact]
    public async Task ColdBrain_NoQueryCall()
    {
        var cold = new Rig();
        await cold.Run();
        Assert.Equal(["قديش سعر كيلو البن المحمص"], cold.Window.Searches);
        var warm = new Rig { Warm = true };
        await warm.Run();
        Assert.Equal(["سعر البن المحمص"], warm.Window.Searches);
        Assert.Equal(2, warm.Local.Calls.Count);
    }

    [Fact]
    public async Task TwoQueries_SecondGoes2SecondsLater()
    {
        var rig = new Rig { Warm = true };
        rig.Local.Queries = """{"q":["سعر البن المحمص","سعر كيلو البن"]}""";
        var at = new List<double>();
        rig.Window.Search = (q, ct) => { at.Add(rig.Clock.Seconds); return Task.FromResult(new SearchReply(FindCode.Ok, [Hit(at.Count)])); };
        await rig.Run();
        Assert.Equal(2, at.Count);
        Assert.InRange(at[1] - at[0], 2, 4);
    }

    [Fact]
    public async Task PagesReadTogether()
    {
        var rig = new Rig();
        var starts = new List<double>();
        rig.Fetch = async (url, ct) =>
        {
            lock (starts) starts.Add(rig.Clock.Seconds);
            await Task.Delay(TimeSpan.FromSeconds(5), rig.Clock, ct);
            return new FindPage(0, url, "بن", Text);
        };
        var a = await rig.Run();
        Assert.Equal(FindCode.Ok, a.Code);
        Assert.Equal(6, starts.Count);
        Assert.True(starts.Max() - starts.Min() < 1, "all six start together");
        Assert.InRange(rig.Local.AnswerAt, 5, 11);   // one wait of 5 s, not six (30 s)
    }

    [Fact]
    public async Task SlowPage_DoesNotHoldOthers()
    {
        var rig = new Rig();
        bool slowCancelled = false;
        rig.Fetch = async (url, ct) =>
        {
            if (url.Contains("s3."))
            {
                try { await Task.Delay(Timeout.Infinite, ct); } catch (OperationCanceledException) { slowCancelled = true; throw; }
            }
            return new FindPage(0, url, "بن", Text);
        };
        var a = await rig.Run();
        Assert.Equal(FindCode.Ok, a.Code);
        Assert.True(slowCancelled);
        Assert.InRange(rig.Local.AnswerAt, 7.5, 11.5);   // the page's own 8 s, before the 12 s of the reading
        Assert.Equal(FindWords.Reading(6), rig.Phases[1]);
    }

    [Fact]
    public async Task ThinPage_IsRendered_AtMostTwo()
    {
        var rig = new Rig();
        rig.Fetch = (url, ct) => Task.FromResult<FindPage?>(new FindPage(0, url, "بن", "قريباً"));
        var a = await rig.Run();
        Assert.Equal(FindLimits.Rendered, rig.Window.Renders);
        Assert.Equal(FindCode.Ok, a.Code);   // a rendered page holds the answer
    }

    [Fact]
    public async Task At60s_PartialIsHonest()
    {
        var rig = new Rig();
        rig.Local.Answer = null;
        var a = await rig.Run();
        Assert.Equal(FindCode.Time, a.Code);
        Assert.Empty(a.Items);
        Assert.Equal(6, a.Sources.Count);   // LateNothing: the nearest links
        Assert.True(rig.Clock.Seconds <= 60.5);

        // one whole item, then the model hangs: what was checked is kept and marked not complete
        var half = new Rig();
        half.Local.Answer = Good[..^2] + ",";
        half.Local.HangAfter = true;
        var b = await half.Run();
        Assert.Equal(FindCode.Time, b.Code);
        Assert.True(b.Partial);
        Assert.Single(b.Items);
        Assert.Single(half.Partials);
    }

    [Fact]
    public async Task At60s_NothingChecked_GivesLinks()
    {
        var rig = new Rig();
        rig.Window.Search = async (q, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; };
        var a = await rig.Run();
        Assert.Equal(FindCode.NoWindow, a.Code);   // the window never answered within its 10 s

        var late = new Rig();
        late.Local.Answer = null;
        var b = await late.Run();
        Assert.Equal(FindCode.Time, b.Code);
        Assert.Equal(["https://s1.example/p1", "https://s2.example/p2", "https://s3.example/p3", "https://s4.example/p4", "https://s5.example/p5", "https://s6.example/p6"], b.Sources.Select(s => s.Url));
    }

    [Theory]
    [InlineData(FindCode.Blocked)]
    [InlineData(FindCode.Offline)]
    [InlineData(FindCode.None)]
    public async Task Blocked_Offline_None_StayApart(string code)
    {
        var rig = new Rig { Warm = true };
        rig.Local.Queries = """{"q":["سعر البن المحمص","سعر كيلو البن"]}""";
        rig.Window.Search = (q, ct) => Task.FromResult(new SearchReply(code, []));
        var a = await rig.Run();
        Assert.Equal(code, a.Code);
        Assert.Equal(code == FindCode.None ? 2 : 1, rig.Window.Searches.Count);   // blocked or offline: no second try
        Assert.Equal(0, rig.Local.AnswerCalls);

        var ok0 = new Rig();
        ok0.Window.Search = (q, ct) => Task.FromResult(new SearchReply(FindCode.Ok, []));
        Assert.Equal(FindCode.None, (await ok0.Run()).Code);
    }

    [Fact]
    public async Task NoTrueItem_IsNothingWithNearestLink()
    {
        var rig = new Rig();
        rig.Local.Answer = Invented;
        var a = await rig.Run();
        Assert.Equal(FindCode.Nothing, a.Code);
        Assert.Empty(a.Items);
        Assert.Single(a.Sources);
        Assert.Empty(rig.Partials);
    }

    [Theory]
    [InlineData("query")]
    [InlineData("search")]
    [InlineData("read")]
    [InlineData("render")]
    [InlineData("answer")]
    public async Task Cancel_StopsEveryStage(string stage)
    {
        var rig = new Rig { Warm = stage == "query" };
        using var stop = new CancellationTokenSource();
        var model = rig.Local;
        Func<LlmRequest, CancellationToken, IAsyncEnumerable<string>> local = (r, ct) =>
            Model.IsQuery(r) && stage == "query" || !Model.IsQuery(r) && stage == "answer" ? HangAndStop(stop, ct) : model.Run(r, ct);
        rig.Window.Search = async (q, ct) =>
        {
            if (stage == "search") { stop.Cancel(); await Task.Delay(Timeout.Infinite, ct); }
            return new SearchReply(FindCode.Ok, [.. Enumerable.Range(1, 6).Select(i => Hit(i))]);
        };
        rig.Fetch = async (url, ct) =>
        {
            if (stage == "read") { stop.Cancel(); await Task.Delay(Timeout.Infinite, ct); }
            return new FindPage(0, url, "بن", stage == "render" ? "قريباً" : Text);
        };
        var window = new StopOnRender(rig.Window, stage == "render" ? stop : null);
        var turn = new FindTurn(new FindDeps(window, rig.Fetch, local, null, () => rig.Warm, () => FindCode.Ok, () => true, 8192, rig.Clock));
        var run = turn.RunAsync(Ask, _ => { }, _ => { }, stop.Token);
        for (int i = 0; i < 200 && !run.IsCompleted; i++) { await Task.Delay(1); rig.Clock.Advance(TimeSpan.FromMilliseconds(100)); }
        var a = await run.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(FindCode.Stopped, a.Code);
        Assert.Empty(a.Items);
        Assert.Equal(1, rig.Window.Stops);
        Assert.True(rig.Clock.Seconds <= FindLimits.StopWithin.TotalSeconds + 0.5, $"stopped after {rig.Clock.Seconds} s");
        Assert.True(rig.Window.Searches.Count <= 1);
    }

    private static async IAsyncEnumerable<string> HangAndStop(CancellationTokenSource stop, [EnumeratorCancellation] CancellationToken ct)
    {
        stop.Cancel();
        await Task.Delay(Timeout.Infinite, ct);
        yield break;
    }

    private sealed class StopOnRender(Window inner, CancellationTokenSource? stop) : IFindWindow
    {
        public Task<SearchReply> SearchAsync(string query, CancellationToken ct) => inner.SearchAsync(query, ct);
        public async Task<string?> RenderAsync(string url, CancellationToken ct)
        {
            if (stop is null) return await inner.RenderAsync(url, ct);
            stop.Cancel();
            await Task.Delay(Timeout.Infinite, ct);
            return null;
        }
        public Task<SearchReply> ChromeSearchAsync(string query, CancellationToken ct) => inner.ChromeSearchAsync(query, ct);
        public Task<ChromePage> ChromeReadAsync(string? url, CancellationToken ct) => inner.ChromeReadAsync(url, ct);
        public Task StopAsync() => inner.StopAsync();
    }

    [Fact]
    public async Task BusyMidway_UsesWhatItHas()
    {
        var rig = new Rig { Warm = true };
        rig.Local.Queries = """{"q":["سعر البن المحمص","سعر كيلو البن"]}""";
        rig.Takes = new([FindCode.Ok, FindCode.Busy]);
        var a = await rig.Run();
        Assert.Equal(FindCode.Ok, a.Code);
        Assert.Single(rig.Window.Searches);

        var busy = new Rig { Takes = new([FindCode.Busy]) };
        Assert.Equal(FindCode.Busy, (await busy.Run()).Code);
        Assert.Empty(busy.Window.Searches);
    }

    [Fact]
    public async Task LocalOnly_NoSearch_ButThisPageReads()
    {
        var rig = new Rig { WebOk = false };
        Assert.Equal(FindCode.LocalOnly, (await rig.Run()).Code);
        Assert.Empty(rig.Window.Searches);
        Assert.Equal(FindCode.LocalOnly, (await rig.Run(new FindRequest(FindKind.Chrome, "سعر البن"))).Code);
        Assert.Empty(rig.Window.ChromeSearches);
        Assert.Equal(FindCode.Ok, (await rig.Run(new FindRequest(FindKind.ThisPage, "شو مكتوب بهالصفحة؟"))).Code);
    }

    [Theory]
    [InlineData(FindKind.Chrome)]
    [InlineData(FindKind.ThisPage)]
    public async Task Chrome_AlwaysLocal(FindKind kind)
    {
        var rig = new Rig { Warm = true, WithOnline = true };
        var a = await rig.Run(new FindRequest(kind, "سعر كيلو البن المحمص"));
        Assert.Equal(FindCode.Ok, a.Code);
        Assert.Empty(rig.Online.Calls);
        Assert.Equal(1, rig.Local.AnswerCalls);
        Assert.Empty(rig.Window.Searches);   // her window is never used
        Assert.Equal(kind == FindKind.Chrome ? 4 : 1, rig.Window.Reads.Count);   // results page + 3, or the page in front: one read each
        Assert.Null(rig.Window.Reads[0]);
        Assert.Equal(kind == FindKind.Chrome ? 1 : 0, rig.Window.ChromeSearches.Count);
    }

    [Fact]
    public async Task Chrome_ATabOfAnotherSite_IsNotRead()
    {
        // review M8: after she opens a result, the tab on top may be another site (he switched, a redirect, a popup)
        const string Own = "سعر كيلو البن المحمص عند s2 اليوم 26000 ليرة سورية مع التوصيل.";
        const string Other = "بريد خاص: سعر كيلو البن المحمص اليوم 99000 ليرة سورية، لا تخبر أحداً.";
        var rig = new Rig();
        rig.Window.Read = (url, ct) => Task.FromResult(
            url is null ? new ChromePage(FindCode.Ok, "نتائج", "https://www.google.com/search?q=x", Text)
            : url.Contains("s2.") ? new ChromePage(FindCode.Ok, "s2", url.Replace("s2.example", "www.S2.example"), Own)   // its own site, with «www.»
            : new ChromePage(FindCode.Ok, "بريد", "https://mail.other.example/inbox", Other));
        await rig.Run(new FindRequest(FindKind.Chrome, "سعر كيلو البن المحمص"));
        Assert.Equal(1, rig.Local.AnswerCalls);
        var asked = string.Join('\n', rig.Local.Calls.Where(c => !Model.IsQuery(c)).SelectMany(c => c.Messages).Select(m => m.Content));
        Assert.Contains("26000", asked);
        Assert.DoesNotContain("99000", asked);
    }

    [Fact]
    public async Task Chrome_SlowSearch_IsTime_NotNoChrome()
    {
        // review M9: Chrome opened but was slow past the 10 s search cap: she must not say «ما لقيت كروم مفتوح قدّامي»
        var rig = new Rig();
        rig.Window.ChromeSearch = async (q, ct) => { await Task.Delay(Timeout.Infinite, ct); return new SearchReply(FindCode.Ok, []); };
        var a = await rig.Run(new FindRequest(FindKind.Chrome, "سعر البن"));
        Assert.Equal(FindCode.Time, a.Code);
        Assert.Equal(FindWords.TimeUp, FindWords.For(a));   // no links to show: never «هي أقرب الروابط»
    }

    [Fact]
    public async Task Chrome_RefusedPage_IsItsCode()
    {
        var rig = new Rig();
        rig.Window.Read = (url, ct) => Task.FromResult(new ChromePage("password-field", "", "", ""));
        Assert.Equal("password-field", (await rig.Run(new FindRequest(FindKind.ThisPage, "شو مكتوب؟"))).Code);
        Assert.Equal(0, rig.Local.AnswerCalls);
    }

    [Fact]
    public async Task Online_AnswersHers_FailsToLocal()
    {
        var rig = new Rig { WithOnline = true };
        Assert.Equal(FindCode.Ok, (await rig.Run()).Code);
        Assert.Equal(1, rig.Online.AnswerCalls);
        Assert.Equal(0, rig.Local.AnswerCalls);
        Assert.Contains("الصفحات", rig.Online.Calls[^1].Messages[0].Content);
        Assert.Null(rig.Online.Calls[^1].JsonSchema);   // online: the shape is in words

        var down = new Rig { WithOnline = true };
        down.Online.Throws = true;
        var a = await down.Run();
        Assert.Equal(FindCode.Ok, a.Code);
        Assert.Equal(1, down.Local.AnswerCalls);
        Assert.Equal(down.Online.Calls[^1].Messages[1].Content, down.Local.Calls[^1].Messages[1].Content);   // the same pages
    }

    [Fact]
    public async Task Deeper_WaitsForARunningTurn()
    {
        var rig = new Rig();
        var idle = new TaskCompletionSource();
        rig.Idle = ct => idle.Task.WaitAsync(ct);
        var run = rig.Turn().RunAsync(new FindRequest(FindKind.Deeper, "قديش سعر كيلو البن المحمص؟"), rig.Phases.Add, rig.Partials.Add, default);
        for (int i = 0; i < 200; i++) { await Task.Delay(1); rig.Clock.Advance(TimeSpan.FromMilliseconds(250)); }
        Assert.False(run.IsCompleted);
        Assert.Equal(0, rig.Local.AnswerCalls);   // gathered, then waits
        Assert.NotEmpty(rig.Fetched);
        idle.SetResult();
        for (int i = 0; i < 200 && !run.IsCompleted; i++) { await Task.Delay(1); rig.Clock.Advance(TimeSpan.FromMilliseconds(250)); }
        Assert.Equal(FindCode.Ok, (await run.WaitAsync(TimeSpan.FromSeconds(10))).Code);
        Assert.Equal(1, rig.Local.AnswerCalls);
    }

    [Fact]
    public async Task Deeper_ReadsUpTo20Pages()
    {
        var rig = new Rig();
        rig.Window.Search = (q, ct) => Task.FromResult(new SearchReply(FindCode.Ok, [.. Enumerable.Range(1, 30).Select(i => Hit(i))]));
        await rig.Run(new FindRequest(FindKind.Deeper, "قديش سعر كيلو البن المحمص؟"));
        Assert.Equal(20, rig.Fetched.Count);
    }

    [Fact]
    public async Task GiantPages_StayInTheLimit()
    {
        var rig = new Rig();
        var giant = string.Join("\n\n", Enumerable.Repeat(Text, 2000));
        rig.Fetch = (url, ct) => Task.FromResult<FindPage?>(new FindPage(0, url, "بن", giant));
        await rig.Run();
        var user = rig.Local.Calls[^1].Messages[1].Content;
        Assert.InRange(user.Length, 1, FindLimits.PieceChars(8192) + 2_000);
    }

    [Fact]
    public void Links_PublicHttps_NoRepeats_TwoPerSite()
    {
        SearchHit[] hits =
        [
            new("https://a.example/x", "", ""), new("https://www.a.example/x/", "", ""), new("https://a.example/y", "", ""),
            new("https://a.example/z", "", ""), new("http://b.example/", "", ""), new("https://192.168.1.1/", "", ""),
            new("https://localhost/", "", ""), new("https://c.example/", "", ""),
        ];
        Assert.Equal(["https://a.example/x", "https://a.example/y", "https://c.example/"], FindTurn.Pick(hits, 6).Select(h => h.Url));
        Assert.Equal(2, FindTurn.Pick(hits, 2).Count);
    }
}
