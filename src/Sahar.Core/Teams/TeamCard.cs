using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Surfaces;

namespace Sahar.Core.Teams;

/// <summary>
/// 2د Task 9: the department's report as the chat keeps it (encrypted with the chat, never logged): the run, the summary lines
/// (plain text, cite marks already gone), the report file's name (the engine opens it; the page never sees it) and what he
/// did: «في غلط» (<see cref="Wrong"/>), and his «شو الغلط؟» sent (<see cref="WhySent"/>).
/// </summary>
public sealed record TeamCardData(string RunId, IReadOnlyList<string> Summary, string File, bool Wrong = false, bool WhySent = false);

public static class TeamWire
{
    public static string Card(TeamCardData d) => JsonSerializer.Serialize(d, TeamWireJson.Default.TeamCardData);

    public static TeamCardData? CardFrom(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize(json, TeamWireJson.Default.TeamCardData); }
        catch (JsonException) { return null; }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = false)]
[JsonSerializable(typeof(TeamCardData))]
internal sealed partial class TeamWireJson : JsonSerializerContext;

/// <summary>The card in the chat window: <c>team: {…}</c> into the message. Summary lines are plain text on the page. Pure.</summary>
public static class TeamCardView
{
    public const string Label = "قسم البحث", Open = "افتح التقرير", Wrong = "في غلط", Why = "شو الغلط؟", Send = "ابعت", Sent = "انبعتت";
    public const int WhyMax = 300;

    public static JModel Write(JModel j, TeamCardData c, string msgId)
    {
        j.O("team").S("run", c.RunId).S("msg", msgId).T("wrong", c.Wrong).T("whySent", c.WhySent).N("whyMax", WhyMax);
        j.O("labels").S("label", Label).S("open", Open).S("wrong", Wrong).S("why", Why).S("send", Send).S("sent", Sent)
            .S("noted", Sahar.Core.Mind.Tools.ToolTemplates.WrongNoted).End();
        j.A("summary");
        foreach (var s in c.Summary) j.V(s);
        j.End();
        return j.End();
    }
}
