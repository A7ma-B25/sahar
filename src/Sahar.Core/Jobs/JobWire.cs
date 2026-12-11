using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.27 a job as the pipe, the page's list and the door see it (spec §10, §11): numbers, states and codes only — never the
/// question, a title, a URL, a quote or Hermes' text, so it may be logged and shown anywhere. <see cref="Confirmed"/> counts the
/// options with at least one verified source; <see cref="Options"/> all of them. <see cref="QuotaOut"/> (0.32; 1 = yes): her big brain took it
/// because the online quota is out, not because it is the only one with a key. <see cref="Team"/> (2د; 1 = yes): a hidden team section job.
/// </summary>
public sealed record JobInfo(string Id, string State, string? Brain, int Steps, int Used, int Reserved, int Minutes, int Confirmed, int Options, string? Error,
    int QuotaOut = 0, int Team = 0)
{
    public static JobInfo From(Job j) => new(j.Id, StateName(j.State), j.Brain is { } b ? BrainName(b) : null, j.Steps, j.Used, j.Reserved,
        j.Minutes, j.Verified?.Options.Count(o => o.Confirmed) ?? 0, j.Verified?.Options.Count ?? j.Report?.Options.Count ?? 0, j.Error, j.QuotaOut ? 1 : 0,
        j.Type == JobRunner.TeamType ? 1 : 0);

    /// <summary>queued | running | verifying | ready | decided | failed | stopped | paused-quota (spec §5.4).</summary>
    public static string StateName(JobState s) => s == JobState.PausedQuota ? "paused-quota" : s.ToString().ToLowerInvariant();

    public static string BrainName(JobBrain b) => b switch { JobBrain.Local => "local", JobBrain.Inside => "inside", _ => "online" };
}

/// <summary>The verified report on the private pipe (<c>job-result</c>, for the card). It holds his and the web's text:
/// the pipe and the card only, never a log.</summary>
public static class JobWire
{
    public static string Result(VerifiedReport r) => JsonSerializer.Serialize(r, JobWireJson.Default.VerifiedReport);

    public static VerifiedReport? ResultFrom(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize(json, JobWireJson.Default.VerifiedReport); }
        catch (JsonException) { return null; }
    }

    /// <summary>0.27 the result card as the chat keeps it (<see cref="ResearchCardData"/>; encrypted with the chat, never logged).</summary>
    public static string Card(ResearchCardData d) => JsonSerializer.Serialize(d, JobWireJson.Default.ResearchCardData);

    public static ResearchCardData? CardFrom(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize(json, JobWireJson.Default.ResearchCardData); }
        catch (JsonException) { return null; }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true, WriteIndented = false)]
[JsonSerializable(typeof(VerifiedReport))]
[JsonSerializable(typeof(ResearchCardData))]
internal sealed partial class JobWireJson : JsonSerializerContext;
