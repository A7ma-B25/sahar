using System.Text.Json;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Tools;

namespace Sahar.Core.Mind.Turn;

/// <summary>
/// 25/12 «تقوية العقل»: her brain decides what he wants, and a small one cannot count («تلت ساعة» became three hours). When his line surely names
/// one length (<see cref="TimerInput.LengthIn"/>) and the one call that carries a length has another, the number is put right. In doubt
/// her number stays. Pure.
/// </summary>
public static class SpokenLength
{
    /// <summary>Which call of the step to put right and its new args; null when there is nothing to put right. <paramref name="left"/>: the
    /// minutes left on his running timer, for «زيدي المؤقت خمس دقايق» and «نقصيه».</summary>
    public static (int Index, JsonElement Args)? Right(IReadOnlyList<ToolCall> calls, string line, int? left, IToolRegistry registry)
    {
        (int Index, TimeSpan Had)? one = null;
        for (int i = 0; i < calls.Count; i++)
            if (Length(calls[i]) is { } had)
            {
                if (one is not null) return null;   // two lengths to fill and one said: whose it is, is not sure
                one = (i, had);
            }
        if (one is not { } it) return null;
        var call = calls[it.Index];
        bool timer = call.Tool == "timer.start", reminder = call.Tool == "reminder.set";
        if (TimerInput.LengthIn(line, fromNow: reminder) is not { } said || said == it.Had) return null;
        // Added to the running timer, or taken from it: her sum is the right one.
        if (timer && left is { } l && (Math.Abs((it.Had - said).TotalMinutes - l) <= 1 || Math.Abs((it.Had + said).TotalMinutes - l) <= 1)) return null;
        bool whole = said.Seconds == 0;
        if (!timer && !whole) return null;

        string field = reminder ? "inMinutes" : whole ? "minutes" : "seconds";
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            foreach (var p in call.Args.EnumerateObject()) if (p.Name is not ("inMinutes" or "minutes" or "seconds")) p.WriteTo(w);
            w.WriteNumber(field, (int)(whole ? said.TotalMinutes : said.TotalSeconds));
            w.WriteEndObject();
        }
        using var d = JsonDocument.Parse(ms.ToArray());
        var args = d.RootElement.Clone();
        return registry.Validate(call with { Args = args }).Ok ? (it.Index, args) : null;   // «اختفي دقيقتين», five at least: hers stays
    }

    private static TimeSpan? Length(ToolCall call)
    {
        if (call.Args.ValueKind != JsonValueKind.Object) return null;
        if (call.Tool == "timer.start") return ToolRegistry.TimerLength(call.Args);
        if (call.Tool is not ("reminder.set" or "hush.on" or "sleep.hide")) return null;
        return call.Args.TryGetProperty(call.Tool == "reminder.set" ? "inMinutes" : "minutes", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n)
            ? TimeSpan.FromMinutes(n) : null;
    }
}
