using Sahar.Core.Chat;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Tests.Mind;

/// <summary>1ج: his day with her — reminders, «يا سحر», questions and answers in the right place. The programs that have no unit
/// tests of their own are read from their source.</summary>
public sealed class Daily1cTests
{
    private static string Src(params string[] path) =>
        File.ReadAllText(Path.Combine([Sahar.Core.Tests.Review.AuditFixTests.RootFolder(), "src", .. path])).ReplaceLineEndings("\n");
    private static string Part(string text, string from, string to)
    {
        int a = text.IndexOf(from, StringComparison.Ordinal);
        Assert.True(a >= 0, from);
        int b = text.IndexOf(to, a, StringComparison.Ordinal);
        Assert.True(b > a, to);
        return text[a..b];
    }
    private static string Chat => Src("Sahar.Engine", "Mind", "MindEngine.Chat.cs");
    private static string Hub => Src("Sahar.Engine", "Surfaces", "ChatHub.cs");
    private static string Runtime => Src("Sahar.Engine", "Mind", "MindEngine.Runtime.cs");

    // ---- 28: reminders after sleep ----

    [Fact]
    public void Reminders_AreArmedAgain_AfterSleep_AndUnlock()
    {
        var app = Src("Sahar.Engine", "App.cs");
        Assert.Contains("tray.PowerChanged += () => Safe(() => { timerTool.Check(); dndTool.Check(); prayer.Check(); mind?.CheckReminders(); });", app);
        Assert.Contains("if (!locked) { timerTool.Check(); dndTool.Check(); mind?.CheckReminders(); }", app);
        Assert.Contains("public void CheckReminders() => Safe(_tools.ArmSaved);", Chat);
    }

    // ---- 29: «يا سحر» after her brain fell or quit ----

    [Fact]
    public void AFallenBrain_ComesBack_AFewTimes_NeverInALoop()
    {
        var r = new MindRevive();
        var t = new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);
        Assert.Equal(TimeSpan.FromSeconds(5), r.Next(t));
        Assert.Equal(TimeSpan.FromSeconds(30), r.Next(t.AddSeconds(8)));
        Assert.Equal(TimeSpan.FromMinutes(2), r.Next(t.AddSeconds(50)));
        Assert.Null(r.Next(t.AddMinutes(4)));
        Assert.Equal(TimeSpan.FromSeconds(5), r.Next(t.AddHours(2)));   // a new day of work, not the same fall
    }

    [Fact]
    public void WakeWord_IsOnInEveryNewBrain()
    {
        Assert.Contains("if (Settings().VoiceWake) outbox.Writer.TryWrite(MindWire.Encode(new MindMsg { T = \"ear\", Op = \"on\" }));", Part(Runtime, "private void StartMind()", "_ = Task.Run("));
        Assert.Contains("Safe(TurnsGone); Safe(EarBack);", Runtime);
        var back = Part(Runtime, "private void EarBack()", "\n    }\n");
        Assert.Contains("_quitAsked || !Settings().VoiceWake", back);
        Assert.Contains("_revive.Next(", back);
        // a quit he asked for (a move, a forget) is not a fall: she comes back when it is done
        Assert.Contains("_quitAsked = true;", Part(Runtime, "Pipe.Register(\"mind-quit\"", "});"));
        var memory = Src("Sahar.Engine", "Mind", "MindEngine.Memory.cs");
        Assert.Contains("_quitAsked = true;", Part(memory, "Pipe.Register(\"mind-stop\"", "});"));
        Assert.Contains("ApplyVoice(Settings())", Part(memory, "Pipe.Register(\"mind-forgot\"", "return new PipeReply"));
        Assert.Contains("ApplyVoice(Settings())", Part(Runtime, "Pipe.Register(\"mind-back\"", "});"));
        var move = Part(Src("Sahar.Core", "Settings", "MindBridges.Runtime.cs"), "t[\"mind-big-folder\"]", "};");
        Assert.True(move.IndexOf("BigFolder.Move(", StringComparison.Ordinal) < move.IndexOf("\"mind-back\"", StringComparison.Ordinal));
    }

    // ---- 30, 31: a question where he sees it, and never over another ----

    [Theory]
    [InlineData(ChatAsks.Mind, true, false, true, false, true)]
    [InlineData(ChatAsks.Mind, false, false, true, false, false)]   // closed
    [InlineData(ChatAsks.Mind, true, true, true, false, false)]     // another question waits there: this one goes above her
    [InlineData(ChatAsks.Card, true, false, false, false, false)]   // open behind his other windows
    [InlineData(ChatAsks.Mind, true, false, true, true, false)]     // he moved to another conversation
    [InlineData(ChatAsks.Link, true, false, false, true, true)]     // «تجربة Claude 🔗» keeps its own rule
    [InlineData(ChatAsks.Link, true, true, true, false, false)]
    public void AQuestion_GoesToTheChat_OnlyWhereHeSeesIt(string owner, bool open, bool pending, bool front, bool elsewhere, bool takes) =>
        Assert.Equal(takes, ChatAsks.Takes(owner, open, pending, front, elsewhere));

    [Fact]
    public void TheWindow_AsksThatRule()
    {
        var ask = Part(Hub, "public bool Ask(string question", "private void AnswerAsk");
        Assert.Contains("if (!ChatAsks.Takes(owner, _open, _ask is not null, InFront(), Elsewhere)) return false;", ask);
        // her brain's own ending never closes a card's question or the suggestion
        Assert.Contains("a.Owner is ChatAsks.Card or ChatAsks.Suggest", Part(Hub, "public void AskEnded(string how)", "\n    }\n"));
        var app = Src("Sahar.Engine", "App.cs");
        Assert.Contains("chat.InFront = () => _options.TestMode || Native.WindowProcessId(Native.GetForegroundWindow()) == (uint)Sahar.Engine.Diagnostics.Perf.SurfacesPid;", app);
    }

    // ---- 32: her answer stays in the conversation he asked in ----

    [Fact]
    public void AnAnswer_LandsWhereHeAsked()
    {
        var take = Part(Chat, "public bool TakeWindowChat(", "private bool _fromWindowNext;");
        Assert.Contains("if (_windowTurn is { } w) TurnIn(w);", take);
        Assert.Contains("if (window) TurnIn(id);", Src("Sahar.Engine", "Mind", "MindEngine.Find.cs"));
        var on = Part(Chat, "private void OnMind(MindMsg m)", "private void OnMindNow");
        Assert.Contains("_turnConv.GetValueOrDefault(", on);
        Assert.Contains("hub.In(conv, () => OnMindNow(m));", on);
        Assert.Contains("_turnConv.Remove(id);", Part(Chat, "private void LinkGone(string id)", "\n    }\n"));
        Assert.Contains("_turnConv.Remove(id);", Part(Chat, "private void Forget(string id)", "\n    }\n"));
        Assert.Contains("hub.In(conv, Draw);", Part(Src("Sahar.Engine", "Mind", "MindEngine.Memory.cs"), "private void ShowDraft(", "\n    }\n"));
        // the typing row shows in its own conversation only
        Assert.Contains(".T(\"typing\", Row)", Part(Hub, "JModel.Of(\"chat\")", ";"));
        Assert.Contains("private bool Row => _typing && _busyConv == _conv;", Hub);
        // he looks at another conversation: he is told she answered
        Assert.Contains("if (!_open || Elsewhere && _target != ChatStore.LinkId) AnsweredWhileClosed?.Invoke();", Part(Hub, "private void Landed()", "\n    }\n"));
        Assert.Contains("Landed();", Part(Hub, "public void Said(", "\n    }\n"));
        Assert.Contains("Landed();", Part(Hub, "public void FindCard(", "\n    }\n"));
    }

    // ---- 33: a new line over the «أونلاين أحلى» suggestion ----

    [Fact]
    public void ANewLine_ClosesTheSuggestion()
    {
        var take = Part(Chat, "public bool TakeWindowChat(", "private bool _fromWindowNext;");
        Assert.True(take.IndexOf("if (!_linkNext && _brainOnce is null) Chat?.DropSuggest();", StringComparison.Ordinal) is var at and > 0
            && at < take.IndexOf("SuggestOnce()", StringComparison.Ordinal));
        Assert.Contains("Owner: ChatAsks.Suggest", Part(Hub, "public void DropSuggest()", "\n    }\n"));
    }

    // ---- 37, 38 ----

    [Fact]
    public void ADraft_EndsItsTurn()
    {
        var draft = Part(Chat, "case \"draft\" when", "break;");
        foreach (var must in new[] { "EndWork();", "Forget(m.Id);", "LinkGone(m.Id);" }) Assert.Contains(must, draft);
    }

    [Fact]
    public void ALateYes_TheGuardRefuses_IsToldWhy()
    {
        var late = Part(Src("Sahar.Engine", "Mind", "MindEngine.Approvals.cs"), "private void RunLate(Approval a)", "private int? WatchIndexOf");
        Assert.Contains("SayLate(ToolTemplates.LateRefused);", Part(late, "ApprovalState.Refused", "return;"));
        Assert.DoesNotMatch("[A-Za-z]", ToolTemplates.LateRefused);
    }
}
