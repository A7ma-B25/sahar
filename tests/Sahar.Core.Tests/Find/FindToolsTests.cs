using Sahar.Core.Chat;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Open;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Find;

/// <summary>0.32.1 E4 (spec §12.2): his natural lines reach «افتحي» and «دوّري» through the brain, only in his own turn.</summary>
public class FindToolsTests
{
    private static MindMsg Turn(string source = "chat", bool? link = null, bool? outside = null, string? op = null, string text = "شو صار بالأخبار اليوم") =>
        new() { T = "turn", Id = "c1", Source = source, Link = link, Outside = outside, Op = op, Text = text };

    public static TheoryData<string, MindMsg, bool, bool> Turns => new()
    {
        { "his typed line", Turn(), false, true },
        { "his spoken line", Turn("voice"), false, true },
        { "Claude's door", Turn(link: true), false, false },
        { "Telegram", Turn(outside: true), false, false },
        { "a routine", Turn("reflect"), false, false },
        { "an initiative", Turn("initiative"), false, false },
        { "a draft", Turn("draft"), false, false },
        { "a find turn", Turn(op: "find"), false, false },
        { "a turn holding page text", Turn(), true, false },
    };

    [Theory]
    [MemberData(nameof(Turns))]
    public void Tools_OnlyInHisTurn(string who, MindMsg turn, bool pageText, bool offered)
    {
        var tools = FindTools.ToolsFor(turn, pageText).Select(t => t.Name).ToList();
        Assert.True(offered ? tools.SequenceEqual([FindTools.Find, FindTools.Open]) : tools.Count == 0, who);
    }

    [Theory]
    [InlineData("chat", false, false, true)]
    [InlineData("voice", false, false, true)]
    [InlineData("chat", false, true, false)]    // the turn already read a page, a file name or his clipboard
    [InlineData("chat", true, false, false)]    // Claude's door
    [InlineData("outside", false, false, false)]
    [InlineData("initiative", false, false, false)]
    [InlineData("draft", false, false, false)]
    public void ToolCall_FromAPageTurn_IsRefused(string kind, bool link, bool tainted, bool allowed) =>
        Assert.Equal(allowed, FindTools.Allowed(kind, link, tainted));

    [Fact]
    public async Task ThePrompt_HasThemOnlyForHisLine()
    {
        foreach (var (turn, has) in new[] { (Turn(), true), (Turn(outside: true), false), (Turn("initiative"), false) })
        {
            var llm = new FakeLlm();
            llm.Reply(Decision(say: "أهلين"));
            await new TurnRunner(llm, new FakePrompts(), new FakeStore()).RunAsync(turn, Hello, new FakeIO(), default);
            Assert.Equal(has, llm.Requests[0].Messages[0].Content.Contains(FindTools.Find));
        }
    }

    /// <summary>20 lines with none of the fixed words: none takes the fast path, and the brain's call reaches the engine.</summary>
    public static TheoryData<string, string> Natural => new()
    {
        { "شو صار بالأخبار اليوم بسوريا؟", "find" },
        { "قديش سعر الدولار بدمشق هلق؟", "find" },
        { "بدي اعرف مين ربح مباراة امبارح", "find" },
        { "شو أحسن لابتوب للرسم تحت الألف دولار؟", "find" },
        { "كيف بعمل كيكة شوكولا بلا بيض؟", "find" },
        { "إيمت بيفتح معرض الكتاب السنة؟", "find" },
        { "في عروض على الموبايلات هالأسبوع؟", "find" },
        { "شو الطقس بحلب بكرا؟", "find" },
        { "what is the latest version of blender", "find" },
        { "how much does a used ps5 cost now", "find" },
        { "شوفيلي بكرومي شو آخر سعر للذهب", "find" },
        { "طلعيلي شو قالو عن التحديث الجديد", "find" },
        { "بدي شوف قناة الطبخ تبعي عاليوتيوب", "open" },
        { "شغليلي فوتوشوب", "open" },
        { "جيبيلي الآلة الحاسبة", "open" },
        { "خليني شوف الإيميل", "open" },
        { "بدي احكي مع رفقاتي عالواتساب", "open" },
        { "حطيلي سبوتيفاي", "open" },
        { "take me to my github", "open" },
        { "bring up figma please", "open" },
    };

    [Theory]
    [MemberData(nameof(Natural))]
    public async Task NaturalLines_GoToTheTools(string line, string kind)
    {
        Assert.Null(OpenAsk.Parse(line));
        Assert.Equal(ChatKind.Unknown, ChatCommands.Parse(line).Kind);
        var llm = new FakeLlm();
        var call = kind == "find"
            ? $$"""[{"tool":"web.find","args":{"question":{{System.Text.Json.JsonSerializer.Serialize(line)}},"chrome":false},"why":"x"}]"""
            : """[{"tool":"app.find.open","args":{"name":"x"},"why":"x"}]""";
        llm.Reply(Decision(call, say: "تمام"));
        llm.Reply(Decision(say: "تمام"));
        var io = new FakeIO();
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()).RunAsync(Turn(text: line), Hello, io, default);
        Assert.Equal(kind == "find" ? FindTools.Find : FindTools.Open, Assert.Single(io.Of("call")).Tool);
    }

    /// <summary>Review I1: the brain's «افتحي» opens a link only when he typed that link in this turn (0.23 FromHim).</summary>
    [Theory]
    [InlineData("https://example.com/x", false, false)]   // the model's own link: refused
    [InlineData("https://example.com/x", true, true)]     // the link he typed
    [InlineData("يوتيوب", false, true)]                   // a name, not a link: as before
    public void BrainOpen_ALinkNotFromHim_IsRefused(string name, bool hisLink, bool opens)
    {
        IReadOnlyList<string> links = hisLink ? ["https://example.com/x"] : [];
        Assert.Equal(opens, FindTools.OpenFor(name, links, tainted: false) is not null);
        Assert.Null(FindTools.OpenFor("https://example.com/x", ["https://example.com/x"], tainted: true));
    }

    private static MindMsg Hello =>new() { T = "hello", Lang = "ar", Tools = ToolCatalog.Core };
}
