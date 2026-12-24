using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Mind.Turn;

/// <summary>
/// Owner 24/12 («شو دخل هاد بالمؤقت»): his running timer stops only when he asks for it. A small model decides for him now and
/// then («رايح اعمل قهوة» → it stops the timer), and no wording of her instructions brought that to zero. So before she stops
/// it, her brain answers one question about his line alone, with none of her long instructions around it (inside them it
/// was right 21 to 35 times in 40, alone 40 in 40). He is never asked anything. The pairs teach the shape; it is her
/// brain that reads him, not a list of words.
/// </summary>
internal static class HisTimer
{
    public const string Tool = "timer.cancel";

    /// <summary>In place of a stop he did not ask for: nothing ran. Its line shows only when she has none of her own.</summary>
    public static readonly CallOutcome NotAsked = new(Tool, false, ToolTemplates.BadOutput, null, false);

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private const string Schema = """{"type":"object","properties":{"asks":{"enum":["stop","other"]}},"required":["asks"],"additionalProperties":false}""";

    private static readonly IReadOnlyList<ChatMessage> Question =
    [
        new("system", "في مؤقت ماشي. المستخدم قال جملة لمساعدتو. asks = stop إذا طلب منها توقف المؤقت أو تلغيه أو ما عاد بدو ياه. " +
            "asks = other لأي شي تاني: سلام، شكر، رايح يعمل شي، تعبان، سؤال، أو طلب توقف شي غير المؤقت."),
        .. Pair("وقفيه لو سمحتي", "stop"), .. Pair("رايح اشرب شاي", "other"), .. Pair("خلص بلاه للمؤقت", "stop"), .. Pair("مسا النور", "other"),
        .. Pair("وقفي الغنية", "other"), .. Pair("ما بقى بدي عد", "stop"), .. Pair("برجعلك بعدين", "other"),
        .. Pair("احذفي تذكير الموعد", "other"), .. Pair("خلص طفيه", "stop"),
    ];

    private static ChatMessage[] Pair(string line, string asks) => [new("user", line), new("assistant", Answer(asks))];

    private static string Answer(string asks) => "{\"asks\":\"" + asks + "\"}";

    /// <summary>Did he ask, in this line, for his timer to stop? When her brain cannot say, he is obeyed: a stop is nearly always
    /// his own request.</summary>
    public static async Task<bool> Asked(ILlm llm, string line, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Limit);
        try
        {
            var r = await llm.CompleteAsync(new LlmRequest([.. Question, new("user", PromptBuilder.Quote(line))], Schema, new Sampling(0, 1, 1, 16)), null, limit.Token);
            return !r.Text.Contains("\"other\"", StringComparison.Ordinal);
        }
        catch (MindRuntimeException) { return true; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return true; }
    }
}
