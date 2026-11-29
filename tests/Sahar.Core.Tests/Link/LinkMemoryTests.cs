using Sahar.Core.Chat;
using Sahar.Core.Link;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;
using Sahar.Core.Tests.Mind.Online;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Link;

/// <summary>0.21 spec §5: the «تجربة Claude 🔗» conversation is never learned from — no proposals, no history in or
/// out, no personal block, no quiet day — on her local brain and online.</summary>
public sealed class LinkMemoryTests
{
    private readonly DateTimeOffset _now = new(2026, 11, 29, 12, 0, 0, TimeSpan.FromHours(3));
    private readonly MemBox _box = new();
    private TurnHistory History() => new(_box, () => _now, () => 30);

    private static readonly MindMsg Hello = new()
    {
        T = "hello", Version = "1", Lang = "ar", Address = new MindAddress(Gender.Male, null), Tools = Sahar.Core.Mind.Tools.ToolCatalog.All,
        Caps = new MindCaps(true, true, MindVoice.Complementary),
    };

    private static MindMsg Line(string text, bool link) =>
        new() { T = "turn", Id = "t1", Source = "chat", Window = true, Link = link, Text = text, Situation = new Situation("10:12", "fri") };

    [Fact]
    public async Task LocalTurn_Link_NoProposalsNoHistoryNoProfile()
    {
        var h = History();
        h.Add("اسمي أحمد", "أهلين أحمد", "local");
        var llm = new FakeLlm();
        llm.Reply(Decision("""[{"tool":"goal.add","args":{"text":"خلّص المشروع"},"why":"x"},{"tool":"memory.remember","args":{"text":"بيحب القهوة","kind":"preference"},"why":"x"}]""",
            say: "تمام", remember: """[{"text":"بيحب الشاي","kind":"preference","sensitive":"none"}]"""));
        var store = new FakeStore();
        var io = new FakeIO();
        await new TurnRunner(llm, new FakePrompts(), store) { History = h }.RunAsync(Line("أنا بحب الشاي", link: true), Hello, io, default);
        Assert.Empty(store.Proposed);
        Assert.Empty(io.Of("propose"));
        var req = llm.Requests.Single();
        Assert.DoesNotContain("PROFILE", req.Messages[^1].Content);
        Assert.DoesNotContain(req.Messages, m => m.Content.Contains("اسمي أحمد"));   // his history is not Claude's context
        Assert.Single(h.Recent());   // and nothing of Claude's is kept
    }

    [Fact]
    public async Task LocalTurn_NotLink_StillLearns()
    {
        var llm = new FakeLlm();
        llm.Reply(Decision(say: "تمام", remember: """[{"text":"بيحب الشاي","kind":"preference","sensitive":"none"}]"""));
        var store = new FakeStore();
        var h = History();
        await new TurnRunner(llm, new FakePrompts(), store) { History = h }.RunAsync(Line("أنا بحب الشاي", link: false), Hello, new FakeIO(), default);
        Assert.Single(store.Proposed);
        Assert.Single(h.Recent());
    }

    [Fact]
    public async Task OnlineTurn_Link_NoPersonalNoHistory()
    {
        var h = History();
        h.Add("اسمي أحمد", "أهلين أحمد", "online");
        var asked = new List<LlmRequest>();
        var store = new FakeStore();
        store.Known.Add(new ProfileItem("c1", "اسمه أحمد وبيحب القهوة", ProfileCategory.Likes, [new ItemSource(LearnSource.Chats, _now)], Confidence.High, ItemStatus.Confirmed, Sensitivity.None, _now));
        var turn = new OnlineTurn((_, _) => new OneReply(asked, "أهلين"), new FakePrompts(), store, new OnlineState(_box, () => _now), h);
        var r = await turn.RunAsync(Line("مين أنا؟", link: true), Hello, [(ProviderProfiles.Groq(), "k")], new FakeIO(), default);
        Assert.True(r.Answered);
        var msgs = asked.Single().Messages;
        Assert.DoesNotContain(msgs, m => m.Content.Contains("اسمي أحمد"));
        Assert.DoesNotContain(msgs, m => m.Content.Contains("شو بعرف عنه"));
        Assert.DoesNotContain(msgs, m => m.Content.Contains("بيحب القهوة"));
        Assert.Single(h.Recent());
        // the same line not from the link: his profile goes in (the test's control)
        asked.Clear();
        await turn.RunAsync(Line("مين أنا؟", link: false), Hello, [(ProviderProfiles.Groq(), "k")], new FakeIO(), default);
        Assert.Contains(asked.Single().Messages, m => m.Content.Contains("بيحب القهوة"));
    }

    [Fact]
    public void ChatStore_LinkConversation_KeepsItsNameAndId()
    {
        var store = new ChatStore(new MemBox(), () => _now);
        var id = store.Append(ChatStore.LinkId, new ChatEntry(_now, ChatWho.Me, ChatLine.Text, "أهلين من Claude"));
        Assert.Equal(ChatStore.LinkId, id);
        Assert.Equal(LinkWords.ConversationTitle, store.List().Single().Title);
        store.Append(ChatStore.LinkId, new ChatEntry(_now, ChatWho.Her, ChatLine.Text, "أهلين"));
        Assert.Single(store.List());
        Assert.Equal(2, store.Load(ChatStore.LinkId).Count);
    }

    private sealed class OneReply(List<LlmRequest> asked, string text) : ILlm
    {
        public Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            asked.Add(request);
            partial?.Invoke(text);
            return Task.FromResult(new LlmReply(text, 5, 1, TimeSpan.Zero, TimeSpan.Zero));
        }
    }
}
