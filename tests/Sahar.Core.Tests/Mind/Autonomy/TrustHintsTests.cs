using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Log;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Tests.Mind.Autonomy;

/// <summary>0.31: she suggests a change of level only when his own answers earned it.</summary>
public sealed class TrustHintsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.FromHours(3));
    private static readonly Dictionary<TrustKind, DateTimeOffset> None = [];
    private static Func<TrustKind, TrustLevel> All(TrustLevel l) => _ => l;

    /// <summary>Oldest first; a day apart, the last one yesterday.</summary>
    private static List<ActionEntry> Rows(string tool, params ActionOutcome[] o) =>
        [.. o.Select((x, i) => new ActionEntry("e" + i, Now.AddDays(i - o.Length), tool, "s", ActSource.Self, null, x))];

    private const ActionOutcome Y = ActionOutcome.AskedYes, N = ActionOutcome.AskedNo, D = ActionOutcome.Done, U = ActionOutcome.Undone;

    [Fact]
    public void FiveYesInARow_SheSuggestsAlone()
    {
        var h = Assert.Single(TrustHints.For(Rows("timer.start", N, Y, Y, Y, Y, Y), All(TrustLevel.Ask), None, Now));
        Assert.Equal(new TrustHint(TrustKind.Time, TrustLevel.Alone, 5), h);
        Assert.Empty(TrustHints.For(Rows("timer.start", Y, Y, Y, Y), All(TrustLevel.Ask), None, Now));
        Assert.Empty(TrustHints.For(Rows("timer.start", Y, N, Y, Y, Y, Y), All(TrustLevel.Ask), None, Now));
    }

    [Fact]
    public void ThreeOfHerLastFiveTakenBack_SheSuggestsAsking()
    {
        var h = Assert.Single(TrustHints.For(Rows("music.control", D, U, D, U, U), All(TrustLevel.Alone), None, Now));
        Assert.Equal(new TrustHint(TrustKind.Music, TrustLevel.Ask, 3), h);
        Assert.Empty(TrustHints.For(Rows("music.control", U, U, U, D, D, D, D), All(TrustLevel.Alone), None, Now));   // only the last five count
        var bad = Rows("music.control", D, D, D).Select(e => e with { Feedback = -1 }).ToList();   // «مش منيح» counts like taking it back
        Assert.Single(TrustHints.For(bad, All(TrustLevel.Alone), None, Now));
        Assert.Empty(TrustHints.For(bad.Take(2).ToList(), All(TrustLevel.Alone), None, Now));
    }

    [Fact]
    public void NeverFromNo_NeverFromHisOwnLines_NeverFromOldOnes()
    {
        Assert.Empty(TrustHints.For(Rows("timer.start", Y, Y, Y, Y, Y), All(TrustLevel.No), None, Now));
        Assert.Empty(TrustHints.For(Rows("timer.start", U, U, U, U, U), All(TrustLevel.No), None, Now));
        Assert.Empty(TrustHints.For([.. Rows("timer.start", Y, Y, Y, Y, Y).Select(e => e with { Source = ActSource.User })], All(TrustLevel.Ask), None, Now));
        Assert.Empty(TrustHints.For([.. Rows("timer.start", Y, Y, Y, Y, Y).Select(e => e with { At = e.At.AddDays(-30) })], All(TrustLevel.Ask), None, Now));
        Assert.Empty(TrustHints.For(Rows("own.line", D, D, U, U, U), All(TrustLevel.Alone), None, Now));
    }

    [Fact]
    public void ANoIsKept_ForTwoWeeks()
    {
        var rows = Rows("note.save", Y, Y, Y, Y, Y);
        Assert.Empty(TrustHints.For(rows, All(TrustLevel.Ask), new Dictionary<TrustKind, DateTimeOffset> { [TrustKind.Notes] = Now.AddDays(-13) }, Now));
        Assert.Single(TrustHints.For(rows, All(TrustLevel.Ask), new Dictionary<TrustKind, DateTimeOffset> { [TrustKind.Notes] = Now.AddDays(-14) }, Now));
        Assert.Single(TrustHints.For(rows, All(TrustLevel.Ask), new Dictionary<TrustKind, DateTimeOffset> { [TrustKind.Music] = Now }, Now));
    }

    [Fact]
    public void AfterHeChangedTheLevel_OldAnswersDoNotSuggestTheWayBack()
    {
        // five yes, he said «إي» (Alone), then nothing new: no hint; three taken back later: she suggests asking
        Assert.Empty(TrustHints.For(Rows("timer.start", Y, Y, Y, Y, Y), All(TrustLevel.Alone), None, Now));
        Assert.Single(TrustHints.For(Rows("timer.start", Y, Y, Y, Y, Y, U, U, U), All(TrustLevel.Alone), None, Now));
    }

    [Fact]
    public void HisNo_IsKeptInTheBox_AndABrokenOneIsEmpty()
    {
        var dir = Directory.CreateTempSubdirectory("sahar-trust-").FullName;
        try
        {
            var box = new SecretBox(dir, new TestKeyWrap());
            Assert.Empty(TrustNo.Load(box));
            Assert.True(TrustNo.Add(box, TrustKind.Play, Now));
            Assert.Equal(Now, TrustNo.Load(box)[TrustKind.Play]);
            Assert.True(TrustNo.Add(box, TrustKind.Time, Now.AddDays(1)));
            Assert.Equal(2, TrustNo.Load(box).Count);
            box.Write(TrustNo.File, [1, 2, 3]);
            Assert.Empty(TrustNo.Load(box));
        }
        finally { Directory.Delete(dir, true); }
    }
}
