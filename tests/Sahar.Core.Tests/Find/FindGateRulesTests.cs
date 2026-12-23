using Sahar.Core.Chat;
using Sahar.Core.Find;
using Sahar.Core.Open;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Find;

/// <summary>0.32.1 E1, E2: where his line goes, who may start a search, and what the Mind may ask the window for.</summary>
public class FindGateRulesTests
{
    /// <summary>Review I4a: after «محرك البحث وقّفني. بدك ابحث بكرومك؟» his «إي» within 2 minutes searches his Chrome
    /// with the same question; anything else, or later, does not.</summary>
    [Theory]
    [InlineData("إي", 1, true)]
    [InlineData("إي، ماشي", 1, true)]
    [InlineData("ايوه", 1, true)]
    [InlineData("yes", 1, true)]
    [InlineData("إي", 3, false)]           // too late
    [InlineData("لا", 1, false)]
    [InlineData("اي ساعة صار؟", 1, false)]  // «اي» as «which»: a new question
    [InlineData("إي بس مو هلق", 1, false)]
    public void Blocked_HisYes_SearchesChrome(string line, int minutes, bool chrome)
    {
        var at = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
        var ask = FindGateRules.ChromeYes(line, ("سعر الدهب", at), at.AddMinutes(minutes));
        Assert.Equal(chrome ? new FindRequest(FindKind.Chrome, "سعر الدهب") : null, ask);
        Assert.Null(FindGateRules.ChromeYes(line, null, at));   // no question was asked
    }

    /// <summary>Review I6: «ادخلي أعمق» digs beside his chat: his next line neither ends it nor waits for it.</summary>
    [Theory]
    [InlineData(FindKind.Deeper, true)]
    [InlineData(FindKind.Hers, false)]
    [InlineData(FindKind.Chrome, false)]
    [InlineData(FindKind.ThisPage, false)]
    public void Deeper_RunsBesideHisChat(FindKind kind, bool beside) => Assert.Equal(beside, FindGateRules.Beside(kind));

    /// <summary>Review I6: a find stopped after 3 minutes is «cancelled» (so the engine ends it), never a «timeout» that
    /// waits for a line that will not come.</summary>
    [Theory]
    [InlineData(true, false, 4, "cancelled")]    // a dig he stopped at minute 4
    [InlineData(true, false, 1, "cancelled")]
    [InlineData(false, false, 4, "timeout")]     // a plain turn past its 3 min net: its line follows
    [InlineData(false, false, 1, "cancelled")]
    [InlineData(false, true, 4, "cancelled")]    // she is quitting
    public void StoppedFind_IsCancelled_NotTimeout(bool find, bool quitting, int minutes, string code) =>
        Assert.Equal(code, FindGateRules.CancelCode(find, quitting, TimeSpan.FromMinutes(minutes)));

    // 1ب: the net grows with the model's load: a stop of his before it is his stop, however long the turn took.
    [Theory]
    [InlineData(4, "cancelled")]
    [InlineData(7, "timeout")]
    public void CancelCode_FollowsTheTurnsOwnNet(int minutes, string code) =>
        Assert.Equal(code, FindGateRules.CancelCode(false, false, TimeSpan.FromMinutes(minutes), TimeSpan.FromMinutes(7)));

    private static string Start(SaharSettings? s = null, FindKind kind = FindKind.Hers, bool link = false, bool mind = true, bool window = true, string take = FindCode.Ok)
    {
        int took = 0;
        var code = FindGateRules.Start(s ?? new(), kind, link, mind, window, () => { took++; return take; });
        Assert.True(took <= 1);
        return code;
    }

    [Fact]
    public void LocalOnly_RefusesBeforeSearch()
    {
        int took = 0;
        Assert.Equal(FindCode.LocalOnly, FindGateRules.Start(new() { MindLocalOnly = true }, FindKind.Hers, false, true, true, () => { took++; return FindCode.Ok; }));
        Assert.Equal(FindCode.LocalOnly, Start(new() { MindLocalOnly = true }, FindKind.Chrome));
        Assert.Equal(0, took);   // a refused start never uses the gap
        Assert.Equal(FindCode.Ok, Start(new() { MindLocalOnly = true, MindWebUnderLocalOnly = true }));
    }

    [Fact]
    public void ThisPage_WorksUnderLocalOnly() => Assert.Equal(FindCode.Ok, Start(new() { MindLocalOnly = true }, FindKind.ThisPage));

    [Theory]
    [InlineData(FindKind.Hers)]
    [InlineData(FindKind.Chrome)]
    [InlineData(FindKind.ThisPage)]
    [InlineData(FindKind.Deeper)]
    public void Link_Refused(FindKind kind) => Assert.Equal(FindCode.Refused, Start(kind: kind, link: true));

    [Fact]
    public void NoBrain_Refused() => Assert.Equal(FindCode.NoBrain, Start(mind: false));

    [Fact]
    public void NoWindow_Refused() => Assert.Equal(FindCode.NoWindow, Start(window: false));

    /// <summary>Spec §12.1: no daily count, so the old «Limit» is the 2-second gap.</summary>
    [Fact]
    public void Busy_Refused() => Assert.Equal(FindCode.Busy, Start(take: FindCode.Busy));

    [Theory]
    [InlineData(FindKind.Hers, "search", 2)]
    [InlineData(FindKind.Hers, "render", 2)]
    [InlineData(FindKind.Hers, "chrome-read", 0)]
    [InlineData(FindKind.Hers, "chrome-search", 0)]
    [InlineData(FindKind.Deeper, "search", 4)]
    [InlineData(FindKind.Deeper, "render", 4)]
    [InlineData(FindKind.Chrome, "chrome-search", 1)]
    [InlineData(FindKind.Chrome, "chrome-read", 4)]   // the results page, then 3 pages (FindTurn.Chrome)
    [InlineData(FindKind.Chrome, "search", 0)]
    [InlineData(FindKind.ThisPage, "chrome-read", 1)]
    [InlineData(FindKind.ThisPage, "chrome-search", 0)]
    [InlineData(FindKind.Hers, "open", 0)]
    public void Serve_KeepsTheCaps(FindKind kind, string op, int cap)
    {
        var use = new FindUse(new FindRequest(kind, "س"));
        int served = 0;
        for (int i = 0; i < 10 && FindGateRules.Serve(use, op) is { } next; i++) { use = next; served++; }
        Assert.Equal(cap, served);
    }

    [Fact]
    public void Hits_RoundTrip()
    {
        var r = new SearchReply(FindCode.Ok, [new("https://a.com/x?q=\"1\"", "عنوان «1»", "مقطع\nسطر"), new("https://b.org/", "", "")]);
        var back = FindGateRules.ReadHits(FindGateRules.HitsJson(r));
        Assert.Equal(r.Code, back.Code);
        Assert.Equal(r.Hits, back.Hits);
        Assert.Equal(FindCode.None, FindGateRules.ReadHits("not json").Code);
    }

    [Fact]
    public void Stop_IsAlwaysServed() => Assert.NotNull(FindGateRules.Serve(new FindUse(new FindRequest(FindKind.Chrome, "س")), "stop"));

    private static ChatKind Kind(string line, FindRequest? find = null, bool stop = false) =>
        FindGateRules.Route(ChatCommands.Parse(line), line, find, stop).Kind;

    public static TheoryData<string, ChatKind> OldLines => new()
    {
        { "مؤقت 5 دقائق", ChatKind.Timer },
        { "وقفي المؤقت", ChatKind.TimerStop },
        { "ملاحظة: اشتري خبز", ChatKind.Note },
        { "ملاحظة", ChatKind.Note },
        { "hush 2 hours", ChatKind.Hush },
        { "نامي", ChatKind.Sleep },
        { "مرحبا", ChatKind.Greeting },
        { "شو عالشاشة؟", ChatKind.ScreenLook },
        { "ارقصي", ChatKind.Move },
        { "ابحثيلي عن أفضل كاميرا", ChatKind.Unknown },      // Hermes, when FindAsk leaves it
        { "افتحي ملف الميزانية", ChatKind.Unknown },          // a file: today's road
        { "لا تفتحي يوتيوب", ChatKind.Unknown },
        { "ليش افتحي يوتيوب؟", ChatKind.Unknown },
        { "افتحي يوتيوب واكتبي رسالة", ChatKind.Unknown },
        { "افتحي الإعدادات", ChatKind.Unknown },
        { "شو رأيك بالطقس اليوم", ChatKind.Unknown },
        { "شغلي موسيقى", ChatKind.Unknown },
        { "وقفي", ChatKind.Unknown },                          // «وقّفي» with no find running
    };

    [Theory]
    [MemberData(nameof(OldLines))]
    public void Lines_GoWhereTheyShould_OldOnesKeepTheirKind(string line, ChatKind kind)
    {
        Assert.Equal(ChatCommands.Parse(line).Kind, kind);
        Assert.Equal(kind, Kind(line));
    }

    [Theory]
    [InlineData("افتحي يوتيوب", OpenWhat.AppOrSite)]
    [InlineData("افتحيلي فوتوشوب", OpenWhat.AppOrSite)]
    [InlineData("ممكن تفتحيلي يوتيوب لو سمحتي", OpenWhat.AppOrSite)]
    [InlineData("يا سحر افتحي يوتيوب", OpenWhat.AppOrSite)]
    [InlineData("افتحي موقع الأكاديمية", OpenWhat.Site)]
    [InlineData("افتحي github.com", OpenWhat.Link)]
    [InlineData("open https://a.com/x", OpenWhat.Link)]
    public void Lines_GoWhereTheyShould_Open(string line, OpenWhat what)
    {
        var c = FindGateRules.Route(ChatCommands.Parse(line), line, null, false);
        Assert.Equal(ChatKind.Open, c.Kind);
        Assert.Equal(what, c.Open!.What);
    }

    [Fact]
    public void Lines_GoWhereTheyShould_Find()
    {
        var ask = new FindRequest(FindKind.Hers, "سعر الذهب");
        var c = FindGateRules.Route(ChatCommands.Parse("دوريلي على سعر الذهب"), "دوريلي على سعر الذهب", ask, false);
        Assert.Equal((ChatKind.Find, ask), (c.Kind, c.Find));
        Assert.Equal(ChatKind.FindStop, Kind("وقفي", stop: true));
        Assert.Equal(ChatKind.Timer, Kind("مؤقت 5 دقائق", ask));   // an old command never becomes a search
    }

    /// <summary>The UI test waits for a find's end line («find: &lt;code&gt; kind=»). A refused start is also its end; an ok
    /// start is not (it was logged as «find: ok kind=hers» at once, so every wait ended before the find did).</summary>
    [Fact]
    public void LogLines_OnlyTheEndReadsAsAnEnd()
    {
        var end = new System.Text.RegularExpressions.Regex(@"find: ([\w-]+) kind=");
        Assert.False(end.IsMatch(FindGateRules.StartLine(FindCode.Ok, "hers")));
        Assert.Equal("local-only", end.Match(FindGateRules.StartLine(FindCode.LocalOnly, "hers")).Groups[1].Value);
        var u = new FindUse(new FindRequest(FindKind.Hers, "q"), Searches: 2, Renders: 1);
        Assert.Equal("find: blocked kind=hers q=2 read=1 total=900", FindGateRules.EndLine(FindCode.Blocked, "hers", u, 900));
        Assert.Equal("stopped", end.Match(FindGateRules.EndLine("cancelled", "hers", u, 1)).Groups[1].Value);   // the Mind's cancel
    }

    [Fact]
    public void Wire_CarriesTheFindLines()
    {
        // The pipe drops a type it does not know: her window's steps and the answer card must get through.
        foreach (var t in new[] { "browse", "find-card" })
            Assert.NotNull(Sahar.Core.Mind.Protocol.MindWire.Decode(Sahar.Core.Mind.Protocol.MindWire.Encode(new() { T = t, Id = "f1" })));
    }
}
