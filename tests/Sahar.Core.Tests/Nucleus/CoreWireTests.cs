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
        var polite = new PoliteLlm(slow, () => talking, () => rested++, TimeSpan.FromMilliseconds(5));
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
        var work = new PoliteLlm(slow, () => talking, () => { }, TimeSpan.FromMilliseconds(5)).CompleteAsync(Request, null, TestContext.Current.CancellationToken);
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
        var work = new PoliteLlm(slow, () => false, () => { }, TimeSpan.FromMilliseconds(5)).CompleteAsync(Request, null, stop.Token);
        await Until(() => slow.Calls == 1);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work);
        var broken = new Slow();
        broken.Answer.SetException(new MindRuntimeException("load-failed"));
        await Assert.ThrowsAsync<MindRuntimeException>(() => new PoliteLlm(broken, () => false, () => { }, TimeSpan.FromMilliseconds(5)).CompleteAsync(Request, null, default));
    }

    private static async Task Until(Func<bool> done)
    {
        for (int i = 0; i < 400 && !done(); i++) await Task.Delay(5);
        Assert.True(done());
    }
}
