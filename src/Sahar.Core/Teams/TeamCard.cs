using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Surfaces;

namespace Sahar.Core.Teams;

/// <summary>
/// 2د Task 9: the department's report as the chat keeps it (encrypted with the chat, never logged): the run, the summary lines
/// (plain text, cite marks already gone), the report file's name (the engine opens it; the page never sees it) and what he
/// did: «في غلط» (<see cref="Wrong"/>), and his «شو الغلط؟» sent (<see cref="WhySent"/>).
/// </summary>
public sealed record TeamCardData(string RunId, IReadOnlyList<string> Summary, string File, bool Wrong = false, bool WhySent = false,
    bool Core = false);   // 26/12 «القلب»: what the seven made, not the department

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

/// <summary>2د final fix wave F1: an open run as one «شغلي» row, so his «وقّف» reaches it (<c>jobs-op stop</c> with the run's id).
/// The row is the run's id and a fixed label — never his question, a title or a staff name; <c>Team = 1</c> keeps it off her face
/// and lines (the engine's board only). An ended run's message (<paramref name="open"/> false) takes the row off the board.</summary>
public static class TeamRow
{
    public const string Working = "قسم البحث — عم يشتغل", Exam = "امتحان القسم", Core = "الفريق — عم يشتغل";

    public static Sahar.Core.Mind.Protocol.MindMsg Msg(string runId, bool exam, bool open, string? label = null) => new()
    {
        T = "job", Id = runId, Text = open ? label ?? (exam ? Exam : Working) : null,
        JobInfo = new Sahar.Core.Jobs.JobInfo(runId, open ? "running" : "stopped", null, 0, 0, 0, 0, 0, 0, null, Team: 1),
    };
}

/// <summary>The card in the chat window: <c>team: {…}</c> into the message. Summary lines are plain text on the page. Pure.</summary>
public static class TeamCardView
{
    public const string Label = "قسم البحث", CoreLabel = "الفريق", CoreOpen = "افتح الملف", Open = "افتح التقرير", Wrong = "في غلط", Why = "شو الغلط؟", Send = "ابعت", Sent = "انبعتت";
    public const int WhyMax = 300;

    public static JModel Write(JModel j, TeamCardData c, string msgId)
    {
        // final fix wave F5: «nofile» — the report could not be written, so the page has no «افتح التقرير» (the summary stays)
        j.O("team").S("run", c.RunId).S("msg", msgId).T("wrong", c.Wrong).T("whySent", c.WhySent).T("nofile", c.File.Length == 0).T("core", c.Core).N("whyMax", WhyMax);
        j.O("labels").S("label", c.Core ? CoreLabel : Label).S("open", c.Core ? CoreOpen : Open).S("wrong", Wrong).S("why", Why).S("send", Send).S("sent", Sent)
            .S("noted", Sahar.Core.Mind.Tools.ToolTemplates.WrongNoted).End();
        j.A("summary");
        foreach (var s in c.Summary) j.V(s);
        j.End();
        return j.End();
    }
}
