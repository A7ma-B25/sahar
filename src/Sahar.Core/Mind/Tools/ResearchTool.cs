namespace Sahar.Core.Mind.Tools;

/// <summary>
/// 0.27 Jarvis (spec §5.1): the chat's research action. She hands his question to Hermes (the Mind's job loop) and comes
/// back later with verified options. A read: it changes nothing on his device, so for his own line she starts it without
/// asking («بتعمل وبتخبّر»); her own turns never start one (Mind-side tools are his only). <c>question</c> = his words;
/// <c>minutes</c> optional (default 10, at most 20, spec §7).
/// </summary>
public static class ResearchTool
{
    public const string Name = "research.start";
    public const int QuestionMax = 300, MinMinutes = 5, MaxMinutes = 20;

    public static ToolSpec Spec { get; } = new(Name, "سلّمي سؤال بحث لهيرمز وارجعيلي بخيارات موثّقة",
        [new("question", ArgType.String, true, MaxLength: QuestionMax), new("minutes", ArgType.Int, false, MinMinutes, MaxMinutes)],
        ActionClass.Read, ReadOnly: true, Source: ToolSource.Hermes, Grant: ToolGrant.Read);

    /// <summary>Task 18 ruling 2: offered only when Hermes is set up (a profile key saved) and «هيرمز» is on. Owner 24/12/2026: under
    /// «محلي فقط» too, unless her big brain cannot do it here (<paramref name="noLocalBrain"/>); then «ابحثيلي» is her own quick search.</summary>
    public static bool Offered(bool noLocalBrain, bool switchOn, bool setUp) => !noLocalBrain && switchOn && setUp;
}
