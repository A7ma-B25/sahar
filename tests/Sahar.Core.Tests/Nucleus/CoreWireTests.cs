using Sahar.Core.Mind.Approvals;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Nucleus;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Nucleus;

/// <summary>The one card he answers, the words of the seven, and his words before all of their work.</summary>
public sealed class CoreWireTests
{
    private static readonly CorePlan Plan = new("مقارنة مشاريع", ["مشاريع بتشبه فكرتك 2026", "local companions"], "مقارنة مع السعر", true, 3);

    [Fact]
    public void ThePlan_CrossesToTheEngine_WholeAndSealed()
    {
        var m = CoreWire.Msg(new CoreEvent("ask", "r1", Plan, "p1"));
        Assert.Equal(("core", "ask", "r1"), (m.T, m.Op, m.Id));
        var back = CoreWire.Ask(m)!.Value;
        Assert.Equal("p1", back.Print);
        Assert.Equal(Plan.Asks, back.Plan.Asks);
        Assert.Equal((Plan.Title, Plan.Make, Plan.Table, Plan.Count), (back.Plan.Title, back.Plan.Make, back.Plan.Table, back.Plan.Count));
        Assert.Contains("core", MindTypes.ToEngine);
        Assert.Contains("core-op", MindTypes.ToMind);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    [InlineData("nonsense")]
    public void ABrokenPlan_IsNoCard(string? data) => Assert.Null(CoreWire.Ask(new MindMsg { T = "core", Op = "ask", Id = "r1", Data = data }));

    /// <summary>He says yes to what he reads: every question that leaves his PC, word for word, and what will be written.</summary>
    [Fact]
    public void TheCard_ShowsEveryQuestionThatGoesOnline()
    {
        var card = CoreWords.Card(Plan);
        Assert.All(Plan.Asks, a => Assert.Contains(a, card));
        Assert.Contains(Plan.Title, card);
        Assert.Contains("أونلاين", card);
        Assert.Contains("المستندات", card);
    }

    /// <summary>The being chooses its own name when it is done (Ahmed, 26/12): no text of the seven may hold one.</summary>
    [Fact]
    public void NoTextNamesHer()
    {
        var all = CoreWords.Every(Plan).Concat(CorePlan.Prompt("طلب", [], new(2026, 12, 26)).Select(m => m.Content)).Append(CoreMake.Prompt("طلب", Plan, [], [])[0].Content);
        Assert.All(all, s => Assert.DoesNotContain("سحر", s));
        Assert.All(all, s => Assert.DoesNotContain("Sahar", s));
    }

    [Theory]
    [InlineData("recall")]
    [InlineData("plan")]
    [InlineData("search")]
    [InlineData("make")]
    [InlineData("check")]
    [InlineData("mend")]
    public void EachOneAtWork_HasALine(string doing) => Assert.False(string.IsNullOrWhiteSpace(CoreWords.Now(doing)));

    [Fact]
    public void HerLineAtTheEnd_SaysWhatTheChallengerDid_OnlyWhenHeDid()
    {
        Assert.DoesNotContain("المعارض", CoreWords.Ready(0, 0));
        Assert.Contains("المعارض", CoreWords.Ready(2, 0));
        Assert.Contains("ناقص", CoreWords.Ready(2, 1));
    }

    // ---- his words come before all of their work ----

    private sealed class Slow : ILlm
    {
        public int Calls, Cut;
        public TaskCompletionSource Answer = new();
        public async Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            Calls++;
            try { await Answer.Task.WaitAsync(ct); }
            catch (OperationCanceledException) { Cut++; throw; }
            return new LlmReply("جواب", 0, 0, default, default);
        }
    }

    private static readonly LlmRequest Request = new([new ChatMessage("user", "x")], null, new Sampling(0, 1, 1, 10));

    [Fact]
    public async Task HeSpeaks_TheirCallIsCut_AndAskedAgainAfterHim()
    {
        bool talking = false;
        var slow = new Slow();
        int rested = 0;
        var polite = Polite(slow, () => talking, () => rested++);
        var work = polite.CompleteAsync(Request, null, TestContext.Current.CancellationToken);
        await Until(() => slow.Calls == 1);
        talking = true;
        await Until(() => slow.Cut == 1);
        await Task.Delay(40, TestContext.Current.CancellationToken);
        Assert.Equal(1, slow.Calls);   // not while he talks
        slow.Answer.SetResult();
        talking = false;
        Assert.Equal("جواب", (await work).Text);
        Assert.Equal(2, slow.Calls);
        Assert.True(rested >= 1);   // her own instructions are to be made ready again for him
    }

    [Fact]
    public async Task HeAlreadySpeaks_TheyWait()
    {
        bool talking = true;
        var slow = new Slow();
        slow.Answer.SetResult();
        var work = Polite(slow, () => talking).CompleteAsync(Request, null, TestContext.Current.CancellationToken);
        await Task.Delay(40, TestContext.Current.CancellationToken);
        Assert.Equal(0, slow.Calls);
        talking = false;
        await work;
    }

    [Fact]
    public async Task AStop_EndsIt_AndAFailureIsAFailure()
    {
        using var stop = new CancellationTokenSource();
        var slow = new Slow();
        var work = Polite(slow, () => false).CompleteAsync(Request, null, stop.Token);
        await Until(() => slow.Calls == 1);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work);
        var broken = new Slow();
        broken.Answer.SetException(new MindRuntimeException("load-failed"));
        await Assert.ThrowsAsync<MindRuntimeException>(() => Polite(broken, () => false).CompleteAsync(Request, null, default));
    }

    private static PoliteLlm Polite(ILlm? llm, Func<bool> waits, Action? used = null, TimeSpan? limit = null, Func<ILlm?>? again = null)
    {
        int n = 0;
        return new(_ => Task.FromResult(n++ == 0 || again is null ? llm : again()), waits, used ?? (() => { }), TimeSpan.FromMilliseconds(5), limit ?? TimeSpan.FromMinutes(1));
    }

    /// <summary>Review 27/12: after his turn the brain is asked for again (a research brain is let go after each call, cut ones too).</summary>
    [Fact]
    public async Task AfterHim_TheyGetTheBrainAnew()
    {
        bool talking = false;
        var first = new Slow();
        var second = new Slow();
        second.Answer.SetResult();
        var work = Polite(first, () => talking, again: () => second).CompleteAsync(Request, null, TestContext.Current.CancellationToken);
        await Until(() => first.Calls == 1);
        talking = true;
        await Until(() => first.Cut == 1);
        talking = false;
        Assert.Equal("جواب", (await work).Text);
        Assert.Equal((1, 1), (first.Calls, second.Calls));
    }

    /// <summary>Her server went from under one call: once more. The limit is the call's own, not the time they wait for him.</summary>
    [Fact]
    public async Task AServerThatWent_IsAskedOnceMore_AndHisLongTalkCostsThemNothing()
    {
        var gone = new Slow();
        gone.Answer.SetException(new MindRuntimeException("server-exited"));
        var up = new Slow();
        up.Answer.SetResult();
        Assert.Equal("جواب", (await Polite(gone, () => false, again: () => up).CompleteAsync(Request, null, TestContext.Current.CancellationToken)).Text);
        bool talking = true;
        var work = Polite(up, () => talking, limit: TimeSpan.FromMilliseconds(50)).CompleteAsync(Request, null, TestContext.Current.CancellationToken);
        await Task.Delay(150, TestContext.Current.CancellationToken);
        talking = false;
        Assert.Equal("جواب", (await work).Text);
        await Assert.ThrowsAsync<TimeoutException>(() => Polite(new Slow(), () => false, limit: TimeSpan.FromMilliseconds(30)).CompleteAsync(Request, null, TestContext.Current.CancellationToken));
    }

    /// <summary>His turn may begin the moment theirs does: her instructions count as gone before their call goes out, not only after it.</summary>
    [Fact]
    public async Task HerInstructionsCountAsGone_BeforeTheirCall()
    {
        var slow = new Slow();
        int before = -1, used = 0;
        slow.Answer.SetResult();
        var llm = new Seen(slow, () => before = used);
        await Polite(llm, () => false, () => used++).CompleteAsync(Request, null, TestContext.Current.CancellationToken);
        Assert.Equal(1, before);
    }

    private sealed class Seen(ILlm inner, Action at) : ILlm
    {
        public Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct) { at(); return inner.CompleteAsync(request, partial, ct); }
    }

    // ---- the plan that comes again after her Mind slept (review 27/12) ----

    [Fact]
    public void ThePlanAgain_FollowsWhatHeAnswered_AndNeverAsksTwice()
    {
        var root = Directory.CreateTempSubdirectory("sahar-corecard-").FullName;
        try
        {
            var at = new DateTimeOffset(2026, 12, 27, 9, 0, 0, TimeSpan.Zero);
            var book = new ApprovalBook(new Sahar.Core.Mind.Memory.SecretBox(root, new Sahar.Core.Mind.Memory.TestKeyWrap()), () => at);
            var args = CoreWire.Args("run1", "p1");
            CardStep Step() => CoreWire.Before(book.Recent(), args);
            Assert.Equal(CardStep.Ask, Step());
            Approval Card() => book.Open(new Sahar.Core.Mind.Tools.ToolCall(CoreWire.Go, args), ApprovalKind.Wait, new ApprovalTurn("run1", "core", Sahar.Core.Mind.Autonomy.ActSource.User, false, null, false), "خطة")!;
            var a = Card();
            Assert.Equal(CardStep.Shown, Step());
            Assert.Equal(CardStep.Ask, CoreWire.Before(book.Recent(), CoreWire.Args("run1", "p2")));   // another plan is another card
            book.Answer(a.Id, true);
            Assert.Equal(CardStep.Yes, Step());
            book.Settle(a.Id, ApprovalState.Done);
            Assert.Equal(CardStep.Yes, Step());
            book.Settle(a.Id, ApprovalState.Failed, "failed");   // his yes could not be sent, and he was told so
            Assert.Equal(CardStep.Ask, Step());
            at += TimeSpan.FromMinutes(1);
            a = Card();
            book.Answer(a.Id, false);
            Assert.Equal(CardStep.No, Step());
            at += TimeSpan.FromMinutes(1);
            Card();
            at += ApprovalBook.Wait + TimeSpan.FromMinutes(1);
            Assert.Equal(CardStep.No, Step());   // he left it a day
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void NoFile_IsSaid_AndTheAnswerIsNotCalledAFile() => Assert.Contains("ما قدرت", CoreWords.Ready(0, 0, file: false));

    private static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 400 && !done(); i++) await Task.Delay(5);
        Assert.True(done());
    }
}
