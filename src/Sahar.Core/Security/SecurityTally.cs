using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Security;

/// <summary>2هـ-1 spec §4.4: one day of the department's numbers. Counts only; never a word of the text.</summary>
public sealed record SecurityDay(DateOnly Day, int Scanned, int Flagged, int Hidden, int Lookalike, int Order, int FakeApproval,
    int ToolName, int Asked, int JudgedYes, int JudgedNo);

internal sealed record SecurityFile(List<SecurityDay> Days);

/// <summary>The day counts, kept encrypted in the Mind's box for <see cref="KeepDays"/> days. Each call is one locked
/// read-change-write (as <c>MindStore.Change</c>); false, never a throw, when the box is busy, key-locked or unwritable.
/// A damaged file is kept aside, never written over.</summary>
public sealed class SecurityTally(SecretBox box, Func<DateTimeOffset> now)
{
    public const string File = "security";
    public const int KeepDays = 90;

    /// <summary>A scan counts as scanned; a flagged one (not a «maybe») also as flagged and under each of its codes.</summary>
    public bool Seen(InboundScan scan) => Change(d => Count(d, scan));

    private static SecurityDay Count(SecurityDay d, InboundScan scan)
    {
        var f = scan.Flagged;
        bool Has(string c) => f && scan.Codes.Contains(c);
        return d with
        {
            Scanned = d.Scanned + 1,
            Flagged = d.Flagged + (f ? 1 : 0),
            Hidden = d.Hidden + (Has(Inbound.Hidden) ? 1 : 0),
            Lookalike = d.Lookalike + (Has(Inbound.Lookalike) ? 1 : 0),
            Order = d.Order + (Has(Inbound.Order) ? 1 : 0),
            FakeApproval = d.FakeApproval + (Has(Inbound.FakeApproval) ? 1 : 0),
            ToolName = d.ToolName + (Has(Inbound.ToolName) ? 1 : 0),
        };
    }

    /// <summary>The same as <see cref="Seen"/> for each scan, in ONE read-change-write (an import of thousands of lines).</summary>
    public bool SeenAll(IEnumerable<InboundScan> scans) => Change(d => scans.Aggregate(d, (day, scan) => Count(day, scan)));

    /// <summary>R1': a tool result that holds hidden characters, counted as hidden alone (its full scan is at the turn's Block site).</summary>
    public bool Hidden() => Change(d => d with { Hidden = d.Hidden + 1 });

    public bool Asked() => Change(d => d with { Asked = d.Asked + 1 });

    public bool Judged(bool yes) => Change(d => yes ? d with { JudgedYes = d.JudgedYes + 1 } : d with { JudgedNo = d.JudgedNo + 1 });

    /// <summary>The kept days; empty before the first write, null when they cannot be read (key locked, damaged, busy).</summary>
    public IReadOnlyList<SecurityDay>? Days()
    {
        try
        {
            using var _ = box.Lock();
            var bytes = box.ReadLocked(File, out var state);
            return state switch
            {
                ReadState.Missing => [],
                ReadState.Ok => Parse(bytes)?.Days,
                _ => null,
            };
        }
        catch (MindStoreException) { return null; }
    }

    private bool Change(Func<SecurityDay, SecurityDay> change)
    {
        try
        {
            using var _ = box.Lock();
            var bytes = box.ReadLocked(File, out var state);
            if (state == ReadState.KeyLocked) return false;
            var data = Parse(bytes);
            if (state == ReadState.Damaged || (state == ReadState.Ok && data is null)) box.KeepAside(File);
            data ??= new SecurityFile([]);
            var today = DateOnly.FromDateTime(now().DateTime);
            var i = data.Days.FindIndex(d => d.Day == today);
            var row = i >= 0 ? data.Days[i] : new SecurityDay(today, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            if (i >= 0) data.Days[i] = change(row); else data.Days.Add(change(row));
            data.Days.RemoveAll(d => d.Day < today.AddDays(-KeepDays));
            box.WriteLocked(File, JsonSerializer.SerializeToUtf8Bytes(data, TallyJson.Default.SecurityFile));
            return true;
        }
        catch (Exception e) when (e is MindStoreException or IOException or UnauthorizedAccessException) { return false; }
    }

    private static SecurityFile? Parse(byte[]? bytes)
    {
        if (bytes is null) return null;
        try { return JsonSerializer.Deserialize(bytes, TallyJson.Default.SecurityFile); }
        catch (JsonException) { return null; }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = false)]
[JsonSerializable(typeof(SecurityFile))]
internal sealed partial class TallyJson : JsonSerializerContext;
