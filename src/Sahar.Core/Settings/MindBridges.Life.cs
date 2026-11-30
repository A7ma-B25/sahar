using System.Globalization;
using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Settings;

// 0.26 «دفتري»: mind-journal-days, mind-journal-day, mind-life — read only.
public static partial class MindBridges
{
    static partial void AddLife(Dictionary<string, Handler> t, MindBridgeContext ctx) => new LifeBridge(MindPaths.Life, ctx).Register(t);
}

/// <summary>
/// «دفتري» (0.26, spec §4.1; owner 30/11 «الدفتر إلها»): the page reads her diary straight from its own box, as «عنك»
/// reads hers — the days, one day (her page, the new-diary line, her notes with their times; never the review's summary),
/// and today's thinking minutes against his limit. There is no request that edits, deletes or writes anything here; the
/// limit itself is the normal settings key <c>mindLifeMinutes</c>. Nothing here logs.
/// </summary>
public sealed class LifeBridge(string life, MindBridgeContext ctx)
{
    public void Register(Dictionary<string, MindBridges.Handler> t)
    {
        t.Add("mind-journal-days", _ => Task.FromResult(Days()));
        t.Add("mind-journal-day", r => Task.FromResult(Day(r)));
        t.Add("mind-life", _ => Task.FromResult(Life()));
    }

    private JournalStore Store() => JournalStore.Open(life, KeyWrap.Default);

    private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private MindBridgeReply Days()
    {
        var store = Store();
        var days = store.Days().Select(d => store.Day(d)).OfType<JournalDay>().ToList();
        return new MindBridgeReply(true, w =>
        {
            w.WriteStartArray("days");
            foreach (var d in days)
            {
                w.WriteStartObject();
                w.WriteString("day", D(d.Day));
                w.WriteBoolean("entry", d.Entry is not null);
                w.WriteNumber("notes", d.Notes.Count);
                w.WriteBoolean("catchUp", d.CatchUp);
                w.WriteBoolean("opening", d.Opening is not null);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        });
    }

    private MindBridgeReply Day(JsonElement r)
    {
        var s = r.ValueKind == JsonValueKind.Object && r.TryGetProperty("day", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        if (!DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return MindBridgeReply.Fail("bad-request");
        if (Store().Day(day) is not { } d) return MindBridgeReply.Fail("not-found");
        return new MindBridgeReply(true, w =>
        {
            w.WriteString("day", D(d.Day));
            if (d.Entry is { } e) w.WriteString("entry", e); else w.WriteNull("entry");
            if (d.WrittenAt is { } at) w.WriteString("writtenAt", at.ToString("O", CultureInfo.InvariantCulture)); else w.WriteNull("writtenAt");
            w.WriteBoolean("catchUp", d.CatchUp);
            if (d.Opening is { } o) w.WriteString("opening", o); else w.WriteNull("opening");
            w.WriteStartArray("notes");
            foreach (var (noteAt, text) in d.Notes)
            {
                w.WriteStartObject();
                w.WriteString("at", noteAt.ToString("O", CultureInfo.InvariantCulture));
                w.WriteString("text", text);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        });
    }

    private MindBridgeReply Life()
    {
        var today = DateOnly.FromDateTime(ctx.Now().DateTime);
        var store = Store();
        int used = store.UsedOn(today);
        int limit = Limit();
        var changes = store.Changes();
        return new MindBridgeReply(true, w =>
        {
            w.WriteNumber("usedSeconds", used);
            w.WriteNumber("limitMinutes", limit);
            w.WriteStartArray("changes");
            foreach (var c in changes)
            {
                w.WriteStartObject();
                w.WriteString("at", c.At.ToString("O", CultureInfo.InvariantCulture));
                w.WriteString("kind", c.Kind);
                w.WriteString("line", c.Line);
                w.WriteBoolean("undo", c.UndoToken is not null);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        });
    }

    private int Limit()
    {
        try { return SettingsStore.Readable(ctx.SettingsPath) ? SettingsStore.Load(ctx.SettingsPath).MindLifeMinutes : new SaharSettings().MindLifeMinutes; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new SaharSettings().MindLifeMinutes; }
    }
}
