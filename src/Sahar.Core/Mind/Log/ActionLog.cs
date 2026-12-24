using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Mind.Log;

/// <summary>
/// «شو عملت اليوم» (spec §3.7): every action she ran, asked or refused, through the encrypted box (never a plain
/// file). Owner 24/12/2026: nothing is dropped; the lists show the last 30 days. One file a month, so a line costs a month's
/// reading and writing however old the log is. Each operation reads the box, changes it and writes it back, so the engine and
/// a fallback reader in the settings app see the same lines. Undo runs the tool's inverse while it still means something; then
/// the line says «رجّعتها» and has no undo any more. Never logs.
/// </summary>
public sealed class ActionLog(ISecretBox box, Func<string, ITool?> tool, Func<DateTimeOffset> now) : IActionLog
{
    /// <summary>The one file of before 24/12/2026: read with the others, never added to (a line in it can still be undone or
    /// rated). A box name takes lower-case letters, digits, - and _ only.</summary>
    public const string File = "actions";
    public static readonly TimeSpan Shown = TimeSpan.FromDays(30);
    private readonly object _gate = new();

    /// <summary>A line's month, in UTC: his clock's zone may change, its file never does.</summary>
    public static string FileOf(DateTimeOffset at) => File + "-" + at.UtcDateTime.ToString("yyyyMM", CultureInfo.InvariantCulture);

    public ActionEntry Append(string tool, string summary, ActSource source, string? why, ActionOutcome outcome, string? undoToken)
    {
        lock (_gate)
        {
            var at = now();
            var list = Load(FileOf(at), out bool busy);
            var e = new ActionEntry(Guid.NewGuid().ToString("n"), at, tool, summary, source, Clip(why, 80), outcome,
                outcome == ActionOutcome.Done || outcome == ActionOutcome.AskedYes ? undoToken : null);
            list.Add(e);
            if (!busy) Save(FileOf(at), list);   // busy: this line is lost, never the month before it
            return e;
        }
    }

    public IReadOnlyList<ActionEntry> Day(DateOnly day)
    {
        var noon = new DateTimeOffset(day.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);   // ± a day: his midnight is not the file's
        lock (_gate) return Between(noon.AddDays(-1), noon.AddDays(1)).Where(e => DateOnly.FromDateTime(e.At.ToLocalTime().DateTime) == day).OrderByDescending(e => e.At).ToList();
    }

    public IReadOnlyList<ActionEntry> All()
    {
        var at = now();
        lock (_gate) return Between(at - Shown, at).Where(e => e.At >= at - Shown).OrderByDescending(e => e.At).ToList();
    }

    public bool Undo(string id) => Change(id, e =>
        e.UndoToken is { } token && e.Outcome is ActionOutcome.Done or ActionOutcome.AskedYes && tool(e.Tool) is { } t && t.Undo(token)
            ? e with { Outcome = ActionOutcome.Undone, UndoToken = null } : null);

    public void Feedback(string id, int value) => Change(id, e => e with { Feedback = Math.Sign(value) });

    /// <summary>One of the lines the lists show, changed in its own file; null from <paramref name="change"/> = left as it is.</summary>
    private bool Change(string id, Func<ActionEntry, ActionEntry?> change)
    {
        var at = now();
        lock (_gate)
            foreach (var file in Files(at - Shown, at))
            {
                var list = Load(file, out _);
                int i = list.FindIndex(e => e.Id == id);
                if (i < 0) continue;
                if (change(list[i]) is not { } changed) return false;
                list[i] = changed;
                Save(file, list);
                return true;
            }
        return false;
    }

    private static string? Clip(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];

    /// <summary>The files that can hold a line of that time: its months, and the one of before.</summary>
    private static IEnumerable<string> Files(DateTimeOffset from, DateTimeOffset to)
    {
        yield return File;
        for (var m = new DateTimeOffset(from.UtcDateTime.Year, from.UtcDateTime.Month, 1, 0, 0, 0, TimeSpan.Zero); m <= to; m = m.AddMonths(1)) yield return FileOf(m);
    }

    private IEnumerable<ActionEntry> Between(DateTimeOffset from, DateTimeOffset to) => Files(from, to).SelectMany(f => Load(f, out _));

    private List<ActionEntry> Load(string file, out bool busy)
    {
        byte[]? bytes;
        busy = false;
        try
        {
            busy = !box.TryRead(file, out bytes);
            if (busy) return [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { busy = true; return []; }   // held: nothing is written over it
        catch (Exception) { return []; }   // unreadable (a forgotten key): start empty; never throws
        if (bytes is null || bytes.Length == 0) return [];
        List<ActionEntry>? list;
        try { list = JsonSerializer.Deserialize(bytes, ActionLogJson.Default.ListActionEntry); }
        catch (JsonException) { busy = !box.KeepAside(file); return []; }   // 1أ: makes no sense: kept aside, never written over
        return list?.Where(e => e is not null).ToList() ?? [];
    }

    /// <summary>Never throws: a box that cannot be written (locked, forgotten) loses this line, never the turn.</summary>
    private void Save(string file, List<ActionEntry> list)
    {
        try { box.Write(file, JsonSerializer.SerializeToUtf8Bytes(list, ActionLogJson.Default.ListActionEntry)); }
        catch (Exception) { /* kinds only reach the engine's log; the line is lost */ }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(List<ActionEntry>))]
public sealed partial class ActionLogJson : JsonSerializerContext;
