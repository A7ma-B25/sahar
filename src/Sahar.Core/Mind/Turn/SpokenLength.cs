using System.Text.Json;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Tools;

namespace Sahar.Core.Mind.Turn;

/// <summary>
/// 25/12 «تقوية العقل»: her brain decides what he wants, and a small one cannot count («تلت ساعة» became three hours). When his line names one
/// length (<see cref="TimerInput.LengthIn"/>) and her call carries another, the number in the call is put right. Pure.
/// </summary>
public static class SpokenLength
{
    /// <summary>The very same call when there is nothing to put right. <paramref name="left"/>: the minutes left on his timer, for «زيدي المؤقت خمس دقايق».</summary>
    public static ToolCall Right(ToolCall call, string line, int? left)
    {
        var a = call.Args;
        if (a.ValueKind != JsonValueKind.Object) return call;
        TimeSpan had;
        if (call.Tool == "timer.start") { if (ToolRegistry.TimerLength(a) is not { } t) return call; had = t; }
        else if (call.Tool is "reminder.set" or "hush.on" or "sleep.hide")
        {
            if (!a.TryGetProperty(call.Tool == "reminder.set" ? "inMinutes" : "minutes", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out int n)) return call;
            had = TimeSpan.FromMinutes(n);
        }
        else return call;
        if (TimerInput.LengthIn(line) is not { } said || said == had) return call;
        bool whole = said.Seconds == 0;
        if (call.Tool == "timer.start" ? left is { } l && Math.Abs((had - said).TotalMinutes - l) <= 1 : !whole) return call;

        string field = call.Tool == "reminder.set" ? "inMinutes" : whole ? "minutes" : "seconds";
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            foreach (var p in a.EnumerateObject()) if (p.Name is not ("inMinutes" or "minutes" or "seconds")) p.WriteTo(w);
            w.WriteNumber(field, (int)(whole ? said.TotalMinutes : said.TotalSeconds));
            w.WriteEndObject();
        }
        using var d = JsonDocument.Parse(ms.ToArray());
        return call with { Args = d.RootElement.Clone() };
    }
}
