using System.Text.Json.Serialization;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Teams;

/// <summary>Where a staff member's persona comes from (provenance and license; see assets/staff/SOURCES.md).</summary>
public sealed record StaffSource(string Project, string File, string License);

/// <summary>What is available this moment: Hermes' research, her own local brain (the penetration tester's bench), and whether any learning
/// source is on (the memory staff read and ask about what she learned; spec 2هـ-2 §5.4). <see cref="Learning"/> is false unless said.</summary>
public sealed record ToolsNow(bool Research, bool LocalBrain, bool Learning = false);

/// <summary>2د spec §4.1: one member of a department. <see cref="Line"/> is her own short sentence about the specialty.</summary>
public sealed record Staff(int Id, string Name, string Dept, string Line, bool Leader, IReadOnlyList<string> Tools, StaffSource Source);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Staff))]
internal sealed partial class StaffJson : JsonSerializerContext;

/// <summary>The fifteen (seven of research, four of security, four of memory), loaded once from the embedded <c>Sahar.staff-N.json</c>. Whether one is working is computed, never stored.</summary>
public static class StaffRegistry
{
    public const string Research = "البحث";
    public const string Security = "الأمن";
    public const string Memory = "الذاكرة";
    public const string ResearchTool = "research";
    private const int Count = 15;

    public static IReadOnlyList<Staff> All { get; } = Load();

    public static IReadOnlyList<string> Departments { get; } = [.. All.Select(s => s.Dept).Distinct()];

    public static IReadOnlyList<Staff> Of(string dept) => [.. All.Where(s => s.Dept == dept)];

    public static Staff Leader(string dept) => All.First(s => s.Dept == dept && s.Leader);

    public static Staff? Get(int id) => All.FirstOrDefault(s => s.Id == id);

    /// <summary>True only when every tool of this member is available now: <c>research</c> ⇔ <see cref="ToolsNow.Research"/>,
    /// <c>bench</c> ⇔ <see cref="ToolsNow.LocalBrain"/>, <c>memory.read</c> and <c>memory.ask</c> ⇔ her local brain AND a learning source on
    /// (the tidy asks her brain; with nothing learned there is nothing to tidy), <c>scan</c> and <c>report</c> always (code, no brain, no Hermes).</summary>
    public static bool Working(Staff s, ToolsNow now) => s.Tools.All(t => t switch
    {
        ResearchTool => now.Research,
        "bench" => now.LocalBrain,
        "memory.read" or "memory.ask" => now.LocalBrain && now.Learning,
        "scan" or "report" => true,
        _ => false,
    });

    /// <summary>A department works when its leader does.</summary>
    public static bool DeptWorking(string dept, ToolsNow now) => Working(Leader(dept), now);

    private static Staff[] Load()
    {
        var all = new Staff[Count];
        for (int i = 0; i < Count; i++)
        {
            using var s = typeof(StaffRegistry).Assembly.GetManifestResourceStream($"Sahar.staff-{i + 1}.json")
                ?? throw new InvalidOperationException($"missing embedded staff {i + 1}");
            all[i] = System.Text.Json.JsonSerializer.Deserialize(s, StaffJson.Default.Staff)
                ?? throw new InvalidOperationException($"empty staff {i + 1}");
        }
        return all;
    }
}
