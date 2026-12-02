using Sahar.Core.Mind;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Online;

/// <summary>0.27: the online brain has no hands. When he asks for something done it writes only the marker, and the same line
/// goes to her local brain at once: he is never told to write it again another way.</summary>
public sealed class HandoffTests
{
    private readonly MemBox _box = new();
    private readonly Dictionary<string, Queue<string[]>> _script = [];
    private readonly List<string> _asked = [];

    private sealed class Scripted(HandoffTests t, string id) : ILlm
    {
        public Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            t._asked.Add(id);
            var words = t._script[id].Dequeue();
            foreach (var w in words) partial?.Invoke(w);
            return Task.FromResult(new LlmReply(string.Concat(words), 10, words.Length, TimeSpan.Zero, TimeSpan.Zero));
        }
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 2, 20, 0, 0, TimeSpan.FromHours(3));

    private async Task<(OnlineOutcome O, FakeIO Io, TurnHistory History)> Run(params string[] words)
    {
        _script["groq"] = new([words]);
        var history = new TurnHistory(_box, () => Now, () => 30);
        var io = new FakeIO();
        var turn = new OnlineTurn((p, _) => new Scripted(this, p.Id), new FakePrompts(), new FakeStore(), new OnlineState(_box, () => Now), history);
        var o = await turn.RunAsync(new MindMsg { T = "turn", Id = "c1", Source = "chat", Window = true, Text = "ممكن كروم؟" },
            new MindMsg { T = "hello", Address = new MindAddress(Gender.Male, null) },
            [(ProviderProfiles.Groq(), "k"), (ProviderProfiles.OpenRouter(), "k2")], io, default);
        return (o, io, history);
    }

    [Theory]
    [InlineData("[[do]]")]
    [InlineData("[", "[do", "]]")]
    [InlineData("[[DO]]\n")]
    [InlineData("`[[do]]`")]
    [InlineData("[[", "do]] رح افتحو")]
    public async Task Marker_GoesToHerHands_NothingShownOrKept(params string[] words)
    {
        var (o, io, history) = await Run(words);
        Assert.False(o.Answered);
        Assert.Equal(("handoff", (string?)null, "groq"), (o.LastError, o.Note, o.Provider));
        Assert.Empty(io.Of("say"));
        Assert.All(io.Of("partial"), m => Assert.DoesNotContain("[", m.Text!));
        Assert.Empty(history.Recent());
        Assert.Equal(["groq"], _asked);   // no second provider, no retry
    }

    [Fact]
    public async Task WordsBeforeTheMarker_AreWiped()
    {
        var (o, io, _) = await Run("لحظة ", "[[do]]");
        Assert.Equal("handoff", o.LastError);
        Assert.Equal("", io.Of("partial").Last().Text);
        Assert.Empty(io.Of("say"));
    }

    [Theory]
    [InlineData("القائمة [1] والتانية ", "[[2]] خلصت")]
    [InlineData("```bash\nwhile [[ -f x ]]; ", "do echo; done\n```")]
    [InlineData("شو بدك تعمل؟ [", "]")]
    public async Task OtherBrackets_StillAnswer(params string[] words)
    {
        var (o, io, _) = await Run(words);
        Assert.True(o.Answered);
        Assert.Equal(string.Concat(words).Trim(), io.Final.Text);
    }

    [Fact]
    public void Rules_HandOver_NeverTellHimHowToWriteIt()
    {
        Assert.Contains("[[do]]", OnlinePrompt.Rules);
        Assert.DoesNotContain("قوليلو يطلبها", OnlinePrompt.Rules);
        Assert.DoesNotContain("قوليلو يكتبها", OnlinePrompt.Rules);
    }
}

/// <summary>0.27: he asks in many forms («ممكن تفتحيلي…», «فيكي تشغلي…», «بدي ياكي تسكري…»): all reach her hands. Talk, stories
/// and writing that use the same roots stay a conversation.</summary>
public sealed class ConjugatedAskTests
{
    [Theory]
    [InlineData("ممكن تفتحيلي كروم")]
    [InlineData("فيكي تشغليلي سبوتيفاي؟")]
    [InlineData("بدي ياكي تسكري الوورد")]
    [InlineData("بدي تحطيلي مؤقت")]
    [InlineData("بتقدري تذكريني بكرا الصبح بالدوا")]
    [InlineData("ممكن تنبهيني بعد ساعة")]
    [InlineData("فيكي توطي الصوت شوي")]
    [InlineData("ممكن تعلي السطوع")]
    [InlineData("بدي تقفلي الجهاز")]
    [InlineData("دوريلي على ملف الفاتورة")]
    [InlineData("لاقيلي ملف العقد")]
    [InlineData("فوتي على يوتيوب")]
    [InlineData("صغريلي هالشباك")]
    [InlineData("can you open chrome")]
    [InlineData("please close word")]
    [InlineData("فتحيلي كروم")]
    public void Asks_AreActions(string line) => Assert.True(Intents.Action(line), line);

    [Theory]
    [InlineData("مبارح فتحت كروم وعلّق")]           // a story, not a request
    [InlineData("كيف بفتح حساب بنكي؟")]
    [InlineData("اشرحيلي شو يعني مصدر مفتوح")]
    [InlineData("رفيقي سكّر محلو")]
    [InlineData("شو رأيك بالشغل عن بعد؟")]
    [InlineData("الشغل كتير اليوم")]
    [InlineData("حاسس حالي تعبان ومسكّرة بوجهي")]
    [InlineData("اكتبيلي رسالة لمديري عن التسكير")]
    [InlineData("صغري عمري شوي 😅")]
    [InlineData("علي رفيقي مسافر")]
    [InlineData("the store will close soon")]
    [InlineData("I have an open question about life")]
    [InlineData("هالأغنية بتذكرني بأيام الطفولة")]    // review: talk that used to look like a request
    [InlineData("عم تسمعيني؟")]
    [InlineData("ليش ما عم تسمعيني لما احكي")]
    [InlineData("help me write an email to close the deal")]
    [InlineData("how do I close my eyes and relax")]
    [InlineData("can you play devil's advocate and critique my plan")]
    public void Talk_IsNotAnAction(string line) => Assert.False(Intents.Action(line), line);
}
