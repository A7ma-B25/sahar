using Sahar.Core.Chat;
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
internal static partial class HisTimer
{
    public const string Tool = "timer.cancel";

    /// <summary>In place of a stop he did not ask for: nothing ran. Its line shows only when she has none of her own.</summary>
    public static readonly CallOutcome NotAsked = new(Tool, false, ToolTemplates.TimerRuns, null, false);

    /// <summary>0.42.1: told to her before she answers from what she read in the same turn.</summary>
    public const string Told = ToolTemplates.TimerRuns + " هو ما طلب منك توقفيه، فما وقف: ما تقولي إنو وقف.";

    /// <summary>0.42.1: do these words of hers speak of his timer, of a stop, or of something done?</summary>
    public static bool Speaks(string words) => Stopped().IsMatch(ChatCommands.Normalize(words)) || TurnRunner.Claims(words);

    /// <summary>0.42.1: her line was written before the stop was turned down («تم إيقاف المؤقت، بالعافية»): the parts that speak of it go, a
    /// question to him stays. "" when no word is left; the very same line when nothing goes.</summary>
    public static string Without(string say)
    {
        var parts = Parts().Matches(say).Select(m => m.Value).ToList();
        var kept = parts.Where(p => !Speaks(p) || p.TrimEnd().EndsWith('؟') && !TurnRunner.Claims(p)).ToList();
        return kept.Count == parts.Count ? say : string.Concat(kept) is var left && left.Any(char.IsLetter) ? left.Trim().TrimEnd('،', ',', '؛') : "";
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"[^.!?؟…،,؛\n]*[.!?؟…،,؛\n]+|[^.!?؟…،,؛\n]+")]
    private static partial System.Text.RegularExpressions.Regex Parts();

    /// <summary>Her own words only (his are read by her brain), after <see cref="ChatCommands.Normalize"/>.</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"م[ؤو]قت|تايمر|timer|عداد|\bالعد\b|(?<!م)وقف|واقف|[يا]قاف|لغ[يى]|لغاء|تغى|stop|cancel")]
    private static partial System.Text.RegularExpressions.Regex Stopped();

    /// <summary>0.42.1: his line is the plain command and nothing else («وقفي المؤقت»): it needs no question. The reader of commands
    /// looks at the first words only, and «وقف المؤقت لحالو» or «وقف المؤقت؟» asks for nothing: the timer's name must be the last word.</summary>
    public static bool Plain(string line) => ChatCommands.Parse(line).Kind == ChatKind.TimerStop && !line.Contains('؟') && !line.Contains('?')
        && ChatCommands.Parse(ChatCommands.Normalize(line).Split(' ')[^1]).Kind == ChatKind.Timer;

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

    private const string BesideSchema = """{"type":"object","properties":{"she":{"enum":["timer","other"]},"asks":{"enum":["stop","other"]}},"required":["she","asks"],"additionalProperties":false}""";

    /// <summary>0.42.1: «إي» says nothing alone: asked only when his line by itself is no request, with what she had just said beside it.
    /// (Her line inside the first question took from his plain requests: 85 of 91 right instead of 89.) First what she asked him, then what he
    /// wants: with the second alone «وقفي الموسيقى» after a word of hers stopped his timer.</summary>
    private static readonly IReadOnlyList<ChatMessage> Beside =
    [
        new("system", "في مؤقت ماشي. المساعدة (هي) قالت جملة، والمستخدم (هو) جاوبها. " +
            "she = timer بس إذا هي سألتو توقف المؤقت أو تخليه ماشي؛ she = other إذا سألتو عن أي شي تاني (موسيقى، تذكير، مؤقت جديد)، أو ما سألتو شي. " +
            "asks = stop بس إذا هي سألتو عن المؤقت نفسو، وجوابو معناه إنو بدو ياه يوقف. " +
            "asks = other لأي شي تاني: قال لأ أو خليه ماشي، أو هي سألتو عن شي غير المؤقت، أو ما سألتو شي، أو هو حكى بموضوع تاني."),
        .. Pair("بدك وقفلك المؤقت؟", "إي", "timer", "stop"), .. Pair("بدك احكيلك قصة؟", "إي", "other", "other"),
        .. Pair("المؤقت لسا ماشي، بكمّلو؟", "لا", "timer", "stop"), .. Pair("بدك وقفلك المؤقت؟", "لا، خليه", "timer", "other"),
        .. Pair("تكرم، بلّش المؤقت", "تسلمي", "other", "other"),
    ];

    private static ChatMessage[] Pair(string line, string asks) => [new("user", line), new("assistant", Answer(asks))];

    private static ChatMessage[] Pair(string her, string his, string she, string asks) =>
        [new("user", Both(her, his)), new("assistant", "{\"she\":\"" + she + "\",\"asks\":\"" + asks + "\"}")];

    private static string Both(string her, string his) => $"هي: {her}\nهو: {his}";

    private static string Answer(string asks) => "{\"asks\":\"" + asks + "\"}";

    /// <summary>Of a long answer only the end is read: her question is there.</summary>
    private const int HerMax = 220;

    /// <summary>Is stopping his timer one of the steps he taught her? Each step is asked about alone: read together, a stop among other
    /// steps was missed (17 of 20 skills right, one by one 20 of 20).</summary>
    public static async Task<bool> InSteps(ILlm llm, IReadOnlyList<string> steps, CancellationToken ct)
    {
        foreach (var step in steps)
            if (Plain(step) || await Asked(llm, step, null, ct)) return true;
        return false;
    }

    /// <summary>Did he ask for his timer to stop: in this line, or by agreeing to what she said right before it (<paramref name="her"/>)?
    /// When her brain cannot say at all, he is obeyed: a stop is nearly always his own request.</summary>
    public static async Task<bool> Asked(ILlm llm, string line, string? her, CancellationToken ct)
    {
        async Task<bool> Stop(IReadOnlyList<ChatMessage> question, string schema, string text)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);   // each question its own
            limit.CancelAfter(Limit);
            var r = await llm.CompleteAsync(new LlmRequest([.. question, new("user", PromptBuilder.Quote(text))], schema, new Sampling(0, 1, 1, 24)), null, limit.Token);
            return !r.Text.Contains("\"other\"", StringComparison.Ordinal);
        }
        bool unsaid = true;   // his line alone is not read yet
        try
        {
            if (await Stop(Question, Schema, line)) return true;
            unsaid = false;
            return her is not null && await Stop(Beside, BesideSchema, Both(her.Length <= HerMax ? her : her[^(char.IsLowSurrogate(her[^HerMax]) ? HerMax - 1 : HerMax)..], line));
        }
        catch (MindRuntimeException) { return unsaid; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return unsaid; }
    }
}
