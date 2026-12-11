using Sahar.Core.Mind.Learn;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Tests.Mind.Memory;

/// <summary>«شو بتعرفي عن…» / «انسي إنو…» by meaning: her search model ranks his items; vectors cached by text, in memory only.</summary>
public sealed class MemoryMeaningTests
{
    /// <summary>Unit vectors by text (unknown → [0,0,1]); counts what was embedded as items and as queries.</summary>
    internal sealed class Vectors(Dictionary<string, float[]> map, string code = "ok", int short_ = 0) : IEmbedder
    {
        public readonly List<string> Items = [], Queries = [];
        public int ItemCalls;
        public int Total => Items.Count + Queries.Count;
        public string Code { get; set; } = code;

        public Task<EmbedResult> EmbedAsync(IReadOnlyList<string> texts, bool query, CancellationToken ct)
        {
            (query ? Queries : Items).AddRange(texts);
            if (!query) ItemCalls++;
            if (Code != "ok") return Task.FromResult(new EmbedResult(Code, []));
            var v = texts.Select(t => map.TryGetValue(t, out var x) ? x : new float[] { 0, 0, 1 }).ToList();
            return Task.FromResult(new EmbedResult("ok", [.. v.Take(Math.Max(0, v.Count - short_))]));
        }
    }

    internal static float[] V(double x, double y) => [(float)x, (float)y, (float)Math.Sqrt(Math.Max(0, 1 - x * x - y * y))];

    private static readonly CancellationToken Ct = CancellationToken.None;

    [Fact]
    public async Task Rank_FindsByMeaning_NoSharedWord()
    {
        var m = new MemoryMeaning(new Vectors(new() { ["الشغل"] = [1, 0, 0], ["بيشتغل بالتسويق"] = [0.8f, 0.6f, 0], ["بيحب القهوة"] = [0, 1, 0] }));
        var r = await m.RankAsync("الشغل", [("work", "بيشتغل بالتسويق"), ("coffee", "بيحب القهوة")], Ct);
        Assert.NotNull(r);
        Assert.Equal(["work", "coffee"], r.Select(x => x.Id));
        Assert.Equal(0.8, r[0].Score, 1e-6);
        Assert.True(r[1].Score < MemoryMeaning.Min);
    }

    [Fact]
    public async Task Rank_BestFirst()
    {
        var m = new MemoryMeaning(new Vectors(new() { ["س"] = [1, 0, 0], ["أ"] = V(0.6, 0.8), ["ب"] = V(0.9, 0.43) }));
        var r = await m.RankAsync("س", [("a", "أ"), ("b", "ب")], Ct);
        Assert.Equal(["b", "a"], r!.Select(x => x.Id));
    }

    [Fact]
    public async Task Rank_BelowMin_StillScored_CallersCut()   // final review I1: «انسي» compares the top with every other item, not only those over Min
    {
        var m = new MemoryMeaning(new Vectors(new() { ["س"] = [1, 0, 0], ["أ"] = V(0.4, 0.9) }));
        var one = Assert.Single((await m.RankAsync("س", [("a", "أ")], Ct))!);
        Assert.Equal(0.4, one.Score, 1e-6);
        Assert.False(one.Score >= MemoryMeaning.Min);
    }

    [Fact]
    public async Task Rank_WordBonus_Breaks_EqualMeaning()
    {
        var m = new MemoryMeaning(new Vectors(new() { ["القهوة الصبح"] = [1, 0, 0], ["بيحب الشاي"] = V(0.6, 0.8), ["بيشرب القهوة"] = V(0.6, -0.8) }));
        var r = await m.RankAsync("القهوة الصبح", [("tea", "بيحب الشاي"), ("coffee", "بيشرب القهوة")], Ct);
        Assert.Equal("coffee", r![0].Id);
        Assert.Equal(0.6 + LibrarySearch.WordBoost, r[0].Score, 1e-6);
        Assert.Equal(0.6, r[1].Score, 1e-6);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("failed")]
    public async Task Rank_NoVectors_ReturnsNull(string code)
    {
        var m = new MemoryMeaning(new Vectors([], code));
        Assert.Null(await m.RankAsync("س", [("a", "أ")], Ct));
    }

    [Fact]
    public async Task Rank_WrongCount_ReturnsNull()
    {
        var m = new MemoryMeaning(new Vectors([], short_: 1));
        Assert.Null(await m.RankAsync("س", [("a", "أ"), ("b", "ب")], Ct));
    }

    [Fact]
    public async Task Rank_NoItems_EmbedsNothing()
    {
        var f = new Vectors([]);
        Assert.Empty((await new MemoryMeaning(f).RankAsync("س", [], Ct))!);
        Assert.Equal(0, f.Total);
    }

    [Fact]
    public async Task Rank_ItemVectorsCached()
    {
        var f = new Vectors([]);
        var m = new MemoryMeaning(f);
        await m.RankAsync("س", [("a", "أ"), ("b", "ب")], Ct);
        await m.RankAsync("ص", [("a", "أ"), ("b", "ب")], Ct);
        Assert.Equal(2, f.Items.Count);
        Assert.Equal(2, f.Queries.Count);
    }

    [Fact]
    public async Task Rank_EditedText_EmbeddedAgain()
    {
        var f = new Vectors(new() { ["س"] = [1, 0, 0], ["قديم"] = [0, 1, 0], ["جديد"] = [1, 0, 0] });
        var m = new MemoryMeaning(f);
        Assert.Equal(0.0, Assert.Single((await m.RankAsync("س", [("a", "قديم")], Ct))!).Score, 1e-6);
        var r = await m.RankAsync("س", [("a", "جديد")], Ct);
        Assert.Equal(1.0, Assert.Single(r!).Score, 1e-6);
        Assert.Equal(["قديم", "جديد"], f.Items);
    }

    /// <summary>Item texts answer only when <see cref="Release"/> is called (a slow CPU on a big memory); counts the item calls.</summary>
    private sealed class SlowItems(Dictionary<string, float[]> map) : IEmbedder
    {
        private readonly TaskCompletionSource _go = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Calls, Texts;
        public void Release() => _go.TrySetResult();
        public async Task<EmbedResult> EmbedAsync(IReadOnlyList<string> texts, bool query, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            Interlocked.Add(ref Texts, texts.Count);
            await _go.Task;
            return new("ok", [.. texts.Select(t => map.TryGetValue(t, out var x) ? x : new float[] { 0, 0, 1 })]);
        }
    }

    [Fact]
    public async Task Rank_SlowItems_WordsNow_MeaningNext_EmbeddedOnce()   // final review C1: the item batch is not under the chat's 4 s
    {
        var map = new Dictionary<string, float[]> { ["الشغل"] = [1, 0, 0], ["بيشتغل بالتسويق"] = [0.8f, 0.6f, 0] };
        var items = new SlowItems(map);
        var m = new MemoryMeaning(new Vectors(map), items) { ItemWait = TimeSpan.FromMilliseconds(50) };
        (string, string)[] list = [("work", "بيشتغل بالتسويق")];
        Assert.Null(await m.RankAsync("الشغل", list, Ct));   // still filling: words this time
        Assert.Null(await m.RankAsync("الشغل", list, Ct));   // one fill at a time, not a second batch
        Assert.Equal(1, items.Calls);
        items.Release();
        await m.Filling!;
        var r = await m.RankAsync("الشغل", list, Ct);
        Assert.Equal(0.8, Assert.Single(r!).Score, 1e-6);
        Assert.Equal((1, 1), (items.Calls, items.Texts));
    }

    [Fact]
    public async Task Rank_ManyItems_FilledInChunks()   // a library question can slip in between two chunks
    {
        var f = new Vectors([]);
        var m = new MemoryMeaning(f);
        var list = Enumerable.Range(0, MemoryMeaning.Chunk * 2 + 1).Select(i => ("i" + i, "نص " + i)).ToList();
        Assert.Equal(list.Count, (await m.RankAsync("س", list, Ct))!.Count);
        Assert.Equal(list.Count, f.Items.Count);
        Assert.Equal(3, f.ItemCalls);
    }

    [Fact]
    public async Task Clear_EmbedsAgain()   // 0.41: after a purge she forgets the vectors she had worked out
    {
        var f = new Vectors(new() { ["س"] = [1, 0, 0], ["أ"] = V(0.8, 0.6) });
        var m = new MemoryMeaning(f);
        await m.RankAsync("س", [("a", "أ")], Ct);
        m.Clear();
        await m.RankAsync("س", [("a", "أ")], Ct);
        Assert.Equal(["أ", "أ"], f.Items);
    }
}
