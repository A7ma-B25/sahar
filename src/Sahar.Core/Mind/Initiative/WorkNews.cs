using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Mind.Initiative;

/// <summary>What she already knows of his work this morning: numbers only.</summary>
public sealed record WorkFacts(int Reminders, TimeOnly? First, int Decisions, int Running, int Pages);

/// <summary>0.30 the morning summary: a fixed line from numbers (no model), once a day, only with something in it.</summary>
public static class WorkNews
{
    public static bool MorningDue(DateTimeOffset now, DateOnly? last) =>
        now.Hour is >= 5 and < 12 && last != DateOnly.FromDateTime(now.DateTime);

    public static string? Morning(WorkFacts f)
    {
        var first = f.First?.ToString("HH:mm", CultureInfo.InvariantCulture);
        List<string> parts = [];
        if (f.Reminders > 0)
            parts.Add(f.Reminders == 1 ? "تذكير" + (first is null ? "" : " " + first) : Count(f.Reminders, "تذكير", "تذكيرين", "تذكيرات") + (first is null ? "" : $" (أولهن {first})"));
        if (f.Decisions > 0)
            parts.Add(f.Decisions == 1 ? "قرار ناطرك من بحث" : Count(f.Decisions, "قرار", "قرارين", "قرارات") + " ناطرينك من البحث");
        if (f.Running > 0)
            parts.Add(f.Running == 1 ? "بحث لسا شغّال" : Count(f.Running, "بحث", "بحثين", "أبحاث") + " لسا شغّالين");
        if (f.Pages > 0)
            parts.Add(f.Pages == 1 ? "صفحة تغيّرت من يلي عم راقبهن" : Count(f.Pages, "صفحة", "صفحتين", "صفحات") + " تغيّروا من يلي عم راقبهن");
        return parts.Count == 0 ? null : "صباح الخير 🌙 اليوم عندك " + string.Join("، و", parts) + ".";
    }

    private static string Count(int n, string one, string two, string few) =>
        n == 2 ? two : FormattableString.Invariant($"{n} {(n is >= 3 and <= 10 ? few : one)}");
}

/// <summary>0.30 a decision he left open: a research result he has seen and did not choose from. After a day, at most twice, a day
/// apart, one at a time; after two weeks it is his to leave.</summary>
public static class DecisionNudge
{
    public const int Most = 2;
    public static readonly TimeSpan Until = TimeSpan.FromDays(14);
    private static readonly TimeSpan After = TimeSpan.FromHours(20), Apart = TimeSpan.FromHours(24);

    /// <summary>Out there: never his question.</summary>
    public const string OutsideLine = "لسا ناطرك قرار من بحث عاللابتوب. لما تفضى منشوفو سوا.";

    /// <summary>The oldest open one, the never-reminded first.</summary>
    public static Job? Next(IEnumerable<Job> jobs, WorkMemo s, DateTimeOffset now)
    {
        if (s.Nudges.Values.Any(n => now - n.At < Apart)) return null;
        return jobs.Where(j => j is { State: JobState.Ready, Shown: true, Choice: null } && now - j.Created >= After && now - j.Created <= Until && Of(s, j) < Most)
            .OrderBy(j => Of(s, j)).ThenBy(j => j.Created).FirstOrDefault();
    }

    private static int Of(WorkMemo s, Job j) => s.Nudges.TryGetValue(j.Id, out var n) ? n.Count : 0;

    public static string Line(Job j)
    {
        var q = j.Goal.ReplaceLineEndings(" ").Trim();
        return $"لسا ناطرك قرار من بحث «{(q.Length > 60 ? q[..59].TrimEnd() + "…" : q)}». بدك نشوفو سوا؟";
    }
}

public sealed record Nudge(int Count, DateTimeOffset At);

/// <summary>What she already said of his work (dates and job ids, no words), in her personal box: «امسح كل شي عني» takes it.</summary>
public sealed record WorkMemo
{
    public const string File = "work";

    public DateOnly? Morning { get; init; }
    public IReadOnlyDictionary<string, Nudge> Nudges { get; init; } = new Dictionary<string, Nudge>();

    public WorkMemo Nudged(string id, DateTimeOffset now)
    {
        var next = new Dictionary<string, Nudge>(Nudges.Where(n => now - n.Value.At < TimeSpan.FromDays(30)), StringComparer.Ordinal);
        next[id] = new Nudge((Nudges.TryGetValue(id, out var old) ? old.Count : 0) + 1, now);
        return this with { Nudges = next };
    }

    /// <summary>Null: the box is busy now (ask again later).</summary>
    public static WorkMemo? Load(ISecretBox box)
    {
        try
        {
            if (!box.TryRead(File, out var b)) return null;
            return b is { Length: > 0 } && JsonSerializer.Deserialize(b, WorkJson.Default.WorkMemo) is { } s ? s : new WorkMemo();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException) { return new WorkMemo(); }
    }

    /// <summary>False when it could not be kept: then nothing is said (it would be said again and again).</summary>
    public bool Save(ISecretBox box)
    {
        try { box.Write(File, JsonSerializer.SerializeToUtf8Bytes(this, WorkJson.Default.WorkMemo)); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException) { return false; }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WorkMemo))]
internal sealed partial class WorkJson : JsonSerializerContext;
