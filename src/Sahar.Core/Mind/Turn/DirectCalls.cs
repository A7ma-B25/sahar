using System.Text.Json;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Mind.Turn;

/// <summary>0.27 live bugs 1 and 3: the lines whose tool is certain, so no model chooses it — plain research is
/// research.start with his words verbatim (spec 0.27 §5.1), a time/prayer question is the clock and prayer.next (a read: it
/// opens no page). The engine still decides every call (a link turn still asks him). Pure.</summary>
public static class DirectCalls
{
    private const string PrayerNext = "prayer.next";

    public static bool Is(string? line, IReadOnlyList<ToolSpec> tools)
    {
        if (Research(line, tools, out _)) return true;
        var (time, prayer) = Intents.Clock(line);
        return (time || prayer) && (!prayer || tools.Any(t => t.Name == PrayerNext));
    }

    public static IEnumerable<ToolCall> Calls(string line, IReadOnlyList<ToolSpec> tools)
    {
        if (Research(line, tools, out var minutes))
            yield return Call(ResearchTool.Name, $$"""{"question":"{{JsonEncodedText.Encode(line.Trim())}}"{{(minutes is { } m
                ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $",\"minutes\":{Math.Clamp(m, ResearchTool.MinMinutes, ResearchTool.MaxMinutes)}") : "")}}}""");
        else if (Intents.Clock(line).Prayer) yield return Call(PrayerNext, "{}");
    }

    internal static string Say(string line, string time, IReadOnlyList<TurnRunner.Outcome> ran)
    {
        var clock = Intents.Clock(line).Time ? "الساعة " + time : "";
        if (ran is not [var o, ..]) return clock.Length > 0 ? clock : ToolTemplates.Failed;
        return clock.Length == 0 ? o.Summary : o.Ok ? clock + "، و" + o.Summary : clock + ". " + o.Summary;
    }

    /// <summary>A line past the tool's limit is never cut silently: the model words its question.</summary>
    private static bool Research(string? line, IReadOnlyList<ToolSpec> tools, out int? minutes)
    {
        minutes = null;
        return line is not null && line.Trim().Length <= ResearchTool.QuestionMax && tools.Any(t => t.Name == ResearchTool.Name)
            && Intents.PlainResearch(line, [.. tools.Where(t => t.Source == ToolSource.Mcp).Select(t => ToolTemplates.McpParts(t.Name)).SelectMany(p => new[] { p.Server, p.Tool })], out minutes);
    }

    private static ToolCall Call(string tool, string args)
    {
        using var doc = JsonDocument.Parse(args);
        return new ToolCall(tool, doc.RootElement.Clone());
    }
}
