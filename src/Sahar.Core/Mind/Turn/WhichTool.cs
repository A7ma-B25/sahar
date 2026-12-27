using System.Text;
using System.Text.Json;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Mind.Turn;

/// <summary>
/// 25/12 «تقوية العقل»: under her long instructions a small brain answers from its head («النت شغال منيح») where it should look or act. Asked
/// about his line alone, with only the tools in front of it, the same brain sees it: 67 of 78 requests and 24 of 25 plain talk. So when she
/// did nothing, this one question is asked, and a tool it names is put to her (<see cref="SecondTry.Maybe"/>): she still decides. Never
/// logs text.
/// </summary>
public static class WhichTool
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(4);

    /// <summary>It is asked only while this much of the turn's time is left: a second try must fit after it.</summary>
    public static readonly TimeSpan NeedsLeft = TimeSpan.FromSeconds(10);

    private const string Head = """
        He said a line in Syrian Arabic to his assistant, who lives on his computer screen. First k (kind), then t (tool).
        k = order: he tells her to do something now, and a tool below does it.
        k = ask-computer: he asks about his computer, his music, his notes, his time, or about her and what she knows, and a tool below looks it up.
        k = talk: he tells her something, shares a feeling, greets, jokes, or asks what she thinks. Nothing is to be done, even when a word like timer, song, door or note is in it.
        k = ask-general: a question about the world, a word, a recipe, a sum.
        k = cannot: he wants something no tool does: delete files, send a message, buy, install, approve a request.
        t = the one tool for an order or an ask-computer, else none.
        """;

    private static readonly (string Line, string Kind, string Tool)[] Pairs =
    [
        ("كيفك؟", "talk", "none"), ("قديش البطارية؟", "ask-computer", "system.battery"), ("تذكري إني ساكن بالشام", "order", "memory.remember"),
        ("كسرت الكاسة مبارح", "talk", "none"), ("كوني أهدى شوي", "order", "settings.set"), ("ابعتي رسالة لأمي", "cannot", "none"),
        ("شو عاصمة فرنسا؟", "ask-general", "none"), ("افتحي كروم", "order", "app.open"), ("اشتريت سماعات جداد", "talk", "none"),
        ("في شي بالحافظة؟", "ask-computer", "clipboard.read"), ("شو رأيك بالقهوة؟", "talk", "none"), ("امسحي الصور القديمة", "cannot", "none"),
        ("اعمليلي مقارنة بين تلات موبايلات بجدول", "order", CoreTool.Name), ("تلت دقايق عداد", "order", "timer.start"),
    ];

    /// <summary>The same for every line with the same tools, so her server keeps it read.</summary>
    public static IReadOnlyList<ChatMessage> Question(IReadOnlyList<ToolSpec> tools)
    {
        var b = new StringBuilder(Head.ReplaceLineEndings("\n"));
        foreach (var t in tools) b.Append("\n- ").Append(t.Name).Append(": ").Append(t.DescriptionAr);
        List<ChatMessage> q = [new("system", b.ToString())];
        foreach (var (line, kind, tool) in Pairs)
            if (tool == "none" || tools.Any(t => t.Name == tool))
            {
                q.Add(new("user", line));
                q.Add(new("assistant", $$"""{"k":"{{kind}}","t":"{{tool}}"}"""));
            }
        return q;
    }

    /// <summary>CI's scripted brain knows the question by it, and answers <see cref="Talk"/>.</summary>
    public const string SchemaStart = """{"type":"object","properties":{"k":{"enum":["order","ask-computer","talk","ask-general","cannot"]},"t":{"enum":[""", Talk = """{"k":"talk","t":"none"}""";

    private static string Schema(IReadOnlyList<ToolSpec> tools) =>
        SchemaStart +
        string.Join(',', tools.Select(t => "\"" + JsonEncodedText.Encode(t.Name) + "\"").Append("\"none\"")) + """]}},"required":["k","t"],"additionalProperties":false}""";

    /// <summary>The tool his line asks for, or null: none, plain talk, or no answer from her brain (then her own words stand).</summary>
    public static async Task<ToolSpec?> Asked(ILlm llm, string line, IReadOnlyList<ToolSpec> tools, CancellationToken ct)
    {
        if (tools.Count == 0) return null;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Limit);
        try
        {
            var r = await llm.CompleteAsync(new LlmRequest([.. Question(tools), new("user", PromptBuilder.Quote(line))], Schema(tools), new Sampling(0, 1, 1, 40)), null, limit.Token);
            using var d = JsonDocument.Parse(r.Text);
            var o = d.RootElement;
            if (o.ValueKind != JsonValueKind.Object || !o.TryGetProperty("k", out var k) || !o.TryGetProperty("t", out var t) || t.ValueKind != JsonValueKind.String) return null;
            return k.ValueEquals("order") || k.ValueEquals("ask-computer") ? tools.FirstOrDefault(x => x.Name == t.GetString()) : null;
        }
        catch (Exception e) when (e is MindRuntimeException or JsonException or InvalidOperationException) { return null; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
    }
}
