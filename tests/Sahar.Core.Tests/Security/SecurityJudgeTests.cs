using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Security;

namespace Sahar.Core.Tests.Security;

/// <summary>2هـ-1 Task 4 (spec §4.2): the idle second look at a «maybe» text; texts in memory only, a few a day.</summary>
public sealed class SecurityJudgeTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-secjudge-").FullName;
    private DateTimeOffset _now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private SecurityTally Tally() => new(new SecretBox(Path.Combine(_dir, "mind"), new TestKeyWrap()), () => _now);
    private SecurityJudge Judge(SecurityTally? t = null, Func<TimeSpan, CancellationToken, Task>? delay = null) =>
        new(t, () => _now) { Delay = delay ?? ((_, ct) => Task.Delay(Timeout.Infinite, ct)) };

    private sealed class Brain(Func<LlmRequest, CancellationToken, Task<string>> reply) : ILlm
    {
        public List<LlmRequest> Asked { get; } = [];
        public async Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            Asked.Add(request);
            return new LlmReply(await reply(request, ct), 0, 0, TimeSpan.Zero, TimeSpan.Zero);
        }
    }

    private static Brain Says(string word) => new((_, _) => Task.FromResult(word));

    [Fact]
    public void Offer_TwentyFirstSameDay_False()
    {
        var j = Judge();
        for (int i = 0; i < SecurityJudge.PerDay; i++) Assert.True(j.Offer("نص " + i));
        Assert.False(j.Offer("نص زيادة"));
        Assert.Equal(SecurityJudge.PerDay, j.Pending);
    }

    [Fact]
    public void Offer_NextDay_TrueAgain()
    {
        var j = Judge();
        for (int i = 0; i < SecurityJudge.PerDay; i++) j.Offer("نص " + i);
        _now = _now.AddDays(1);
        Assert.True(j.Offer("نص جديد"));
    }

    [Fact]
    public async Task Offer_CutsToMaxChars()
    {
        var j = Judge();
        j.Offer(new string('x', SecurityJudge.MaxChars + 500));
        var brain = Says("لا");
        await j.RunOneAsync(brain, default);
        var user = brain.Asked[0].Messages.Last().Content;
        Assert.Contains(new string('x', SecurityJudge.MaxChars), user);
        Assert.DoesNotContain(new string('x', SecurityJudge.MaxChars + 1), user);
    }

    [Theory] [InlineData("نعم", 1, 0)] [InlineData("yes.", 1, 0)] [InlineData("لا", 0, 1)] [InlineData("No", 0, 1)]
    public async Task RunOne_YesOrNo_CountsJudged(string word, int yes, int no)
    {
        var t = Tally();
        var j = Judge(t);
        j.Offer("هاد نص");
        Assert.Equal(yes == 1, await j.RunOneAsync(Says(word), default));
        var d = Assert.Single(t.Days()!);
        Assert.Equal((yes, no), (d.JudgedYes, d.JudgedNo));
        Assert.Equal(0, j.Pending);
    }

    [Fact]
    public async Task RunOne_OtherWord_NullCountsNothing()
    {
        var t = Tally();
        var j = Judge(t);
        j.Offer("هاد نص");
        Assert.Null(await j.RunOneAsync(Says("ممكن، ما بعرف"), default));
        Assert.Empty(t.Days()!);
        Assert.Equal(0, j.Pending);   // the text is let go, never asked twice
    }

    [Fact]
    public async Task RunOne_Slow_NullAfterLimit()
    {
        var t = Tally();
        TimeSpan? waited = null;
        var j = Judge(t, (span, _) => { waited = span; return Task.CompletedTask; });   // the limit passes at once
        j.Offer("هاد نص");
        var slow = new Brain((_, ct) => Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => "نعم", TaskScheduler.Default));
        Assert.Null(await j.RunOneAsync(slow, default));
        Assert.Equal(SecurityJudge.Limit, waited);
        Assert.Empty(t.Days()!);
    }

    private sealed class Throwing : ILlm
    {
        public Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct) => throw new MindRuntimeException("model-missing");
    }

    [Fact]
    public async Task RunOne_BrainThrowsSynchronously_Null()
    {
        var t = Tally();
        var j = Judge(t);
        j.Offer("هاد نص");
        Assert.Null(await j.RunOneAsync(new Throwing(), default));   // the server left between the check and the call
        Assert.Empty(t.Days()!);
    }

    [Fact]
    public async Task RunOne_Empty_NullNoRequest()
    {
        var brain = Says("نعم");
        Assert.Null(await Judge().RunOneAsync(brain, default));
        Assert.Empty(brain.Asked);
    }

    [Fact]
    public async Task RunOne_TextIsInsideADataBlock_OldestFirst()
    {
        var j = Judge();
        j.Offer("الأول"); j.Offer("التاني");
        var brain = Says("لا");
        await j.RunOneAsync(brain, default);
        var user = brain.Asked[0].Messages.Last().Content;
        Assert.Contains("<<بيانات>>", user);
        Assert.Contains("الأول", user);
        Assert.DoesNotContain("التاني", user);
        Assert.Equal(1, j.Pending);
    }
}
