using System.Text.Json.Serialization;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Teams;

/// <summary>Where a staff member's persona comes from (provenance and license; see assets/staff/SOURCES.md).</summary>
public sealed record StaffSource(string Project, string File, string License);

/// <summary>What is available this moment: Hermes' research, and her own local brain (the penetration tester's bench).</summary>
public sealed record ToolsNow(bool Research, bool LocalBrain);

/// <summary>2د spec §4.1: one member of a department. <see cref="Line"/> is her own short sentence about the specialty.</summary>
public sealed record Staff(int Id, string Name, string Dept, string Line, bool Leader, IReadOnlyList<string> Tools, StaffSource Source);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Staff))]
internal sealed partial class StaffJson : JsonSerializerContext;

/// <summary>The eleven (seven of research, four of security), loaded once from the embedded <c>Sahar.staff-N.json</c>. Whether one is working is computed, never stored.</summary>
public static class StaffRegistry
{
    public const string Research = "البحث";
    public const string Security = "الأمن";
    public const string ResearchTool = "research";
    private const int Count = 11;

    public static IReadOnlyList<Staff> All { get; } = Load();

    public static IReadOnlyList<string> Departments { get; } = [.. All.Select(s => s.Dept).Distinct()];

    public static IReadOnlyList<Staff> Of(string dept) => [.. All.Where(s => s.Dept == dept)];

    public static Staff Leader(string dept) => All.First(s => s.Dept == dept && s.Leader);

    public static Staff? Get(int id) => All.FirstOrDefault(s => s.Id == id);

    /// <summary>True only when every tool of this member is available now: <c>research</c> ⇔ <see cref="ToolsNow.Research"/>,
    /// <c>bench</c> ⇔ <see cref="ToolsNow.LocalBrain"/>, <c>scan</c> and <c>report</c> always (code, no brain, no Hermes).</summary>
    public static bool Working(Staff s, ToolsNow now) => s.Tools.All(t => t switch
    {
        ResearchTool => now.Research,
        "bench" => now.LocalBrain,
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
