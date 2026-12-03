using System.Buffers;
using System.Text;
using System.Text.Json;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Mind.Reach;

/// <summary>His line from outside (Telegram, through Hermes), and whether Hermes wants the answer streamed. Never logged.</summary>
public sealed record OutsideAsk(string Text, bool Stream);

/// <summary>
/// 0.30 the outside door. Hermes' Telegram profile «sahar» thinks her loopback relay is its model: its request carries his
/// line, and her own turn's answer goes back as the model's. <see cref="Marker"/> is written in that profile's SOUL.md, so
/// Hermes' side requests (a chat title, a summary) are told apart and never become a turn of hers. The answer never has a
/// tool call in it, so Hermes itself never acts.
/// </summary>
public static class OutsideDoor
{
    public const string Marker = "sahar-outside-door-v1";
    public const int MaxText = 4000;
    public const string Model = "sahar";

    public const string Off = "الباب من برا مسكّر. افتحو من إعداداتي عاللابتوب وبرجع بحكي معك من هون.";
    public const string Busy = "مشغولة هلق بشغلة عاللابتوب، جرّب بعد شوي.";
    public const string Late = "تأخّرت عليك وما لحقت جاوب. جرّب مرة تانية.";
    public const string NeedsYou = "هاد بعملو بس وإنت عند اللابتوب.";

    /// <summary>All she may use from outside: nothing that asks him, and no file, screen, clipboard, page, hand or add-on.</summary>
    public static IReadOnlySet<string> Tools { get; } = new HashSet<string>(StringComparer.Ordinal)
        { "timer.start", "timer.cancel", "reminder.set", "note.save", "prayer.next", "weather.now", ResearchTool.Name };

    public static IReadOnlyList<ToolSpec> Only(IReadOnlyList<ToolSpec> tools, bool outside) =>
        outside ? [.. tools.Where(t => Tools.Contains(t.Name))] : tools;

    /// <summary>What the engine does with a call of an outside turn: nothing asks him there, and the rest is for when he is here.</summary>
    public static Verdict Guard(string tool, Verdict v) => v == Verdict.Act && Tools.Contains(tool) ? v : Verdict.Refuse;

    /// <summary>His last line, or null when this is not him talking through that profile.</summary>
    public static OutsideAsk? Parse(ReadOnlySpan<byte> body)
    {
        try
        {
            var reader = new Utf8JsonReader(body);
            using var doc = JsonDocument.ParseValue(ref reader);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("messages", out var list) || list.ValueKind != JsonValueKind.Array) return null;
            bool marked = false;
            string? last = null;
            foreach (var m in list.EnumerateArray())
            {
                if (m.ValueKind != JsonValueKind.Object || !m.TryGetProperty("role", out var r) || r.ValueKind != JsonValueKind.String) continue;
                var text = m.TryGetProperty("content", out var c) ? Words(c) : "";
                if (r.GetString() is "system" or "developer") marked |= text.Contains(Marker, StringComparison.Ordinal);
                else last = r.GetString() == "user" ? His(text) : null;
            }
            if (!marked || string.IsNullOrEmpty(last)) return null;
            return new OutsideAsk(last.Length > MaxText ? last[..MaxText] : last, Streams(root));
        }
        catch (JsonException) { return null; }
    }

    /// <summary>His words without what Hermes writes before them: its restart notes, and the note about an answer it cut off
    /// when he wrote again. Only a note is not him.</summary>
    private static string His(string text)
    {
        text = text.Trim();
        while (text.StartsWith("[System note:", StringComparison.Ordinal))
        {
            int end = text.IndexOf(']');
            if (end < 0) return "";
            text = text[(end + 1)..].TrimStart();
        }
        if (!text.StartsWith("[Context from the interrupted assistant response]", StringComparison.Ordinal)) return text;
        // ponytail: with a half answer quoted in it, his line is its last paragraph (a longer one of his loses the rest).
        int at = text.Contains("Visible response before the interruption:", StringComparison.Ordinal)
            ? text.LastIndexOf("\n\n", StringComparison.Ordinal) : text.IndexOf("\n\n", StringComparison.Ordinal);
        return at < 0 ? "" : text[at..].Trim();
    }

    /// <summary>For a request that is not his line (<see cref="Parse"/> said null): the shape of the empty answer to it.</summary>
    public static bool WantsStream(ReadOnlySpan<byte> body)
    {
        try
        {
            var reader = new Utf8JsonReader(body);
            using var doc = JsonDocument.ParseValue(ref reader);
            return doc.RootElement.ValueKind == JsonValueKind.Object && Streams(doc.RootElement);
        }
        catch (JsonException) { return false; }
    }

    private static bool Streams(JsonElement root) => root.TryGetProperty("stream", out var s) && s.ValueKind == JsonValueKind.True;

    private static string Words(JsonElement content)
    {
        if (content.ValueKind == JsonValueKind.String) return content.GetString()!;
        if (content.ValueKind != JsonValueKind.Array) return "";
        return string.Join('\n', content.EnumerateArray()
            .Where(p => p.ValueKind == JsonValueKind.Object && p.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
            .Select(p => p.GetProperty("text").GetString()));
    }

    /// <summary>Her answer as Hermes expects it from a model.</summary>
    public static (string Type, byte[] Body) Reply(string text, bool stream)
    {
        if (!stream)
            return ("application/json", Json(w =>
            {
                Head(w, "chat.completion");
                w.WriteStartArray("choices");
                w.WriteStartObject();
                w.WriteNumber("index", 0);
                w.WriteStartObject("message");
                w.WriteString("role", "assistant");
                w.WriteString("content", text);
                w.WriteEndObject();
                w.WriteString("finish_reason", "stop");
                w.WriteEndObject();
                w.WriteEndArray();
                w.WriteStartObject("usage");
                w.WriteNumber("prompt_tokens", 0);
                w.WriteNumber("completion_tokens", 0);
                w.WriteNumber("total_tokens", 0);
                w.WriteEndObject();
            }));
        var b = new StringBuilder();
        foreach (var chunk in new[] { Chunk(text), Chunk(null) }) b.Append("data: ").Append(Encoding.UTF8.GetString(chunk)).Append("\n\n");
        return ("text/event-stream", Encoding.UTF8.GetBytes(b.Append("data: [DONE]\n\n").ToString()));
    }

    /// <summary>The one model this door offers.</summary>
    public static byte[] Models() => Encoding.UTF8.GetBytes("{\"object\":\"list\",\"data\":[{\"id\":\"" + Model + "\",\"object\":\"model\",\"owned_by\":\"sahar\"}]}");

    private static byte[] Chunk(string? text) => Json(w =>
    {
        Head(w, "chat.completion.chunk");
        w.WriteStartArray("choices");
        w.WriteStartObject();
        w.WriteNumber("index", 0);
        w.WriteStartObject("delta");
        if (text is not null)
        {
            w.WriteString("role", "assistant");
            w.WriteString("content", text);
        }
        w.WriteEndObject();
        if (text is null) w.WriteString("finish_reason", "stop");
        else w.WriteNull("finish_reason");
        w.WriteEndObject();
        w.WriteEndArray();
    });

    private static void Head(Utf8JsonWriter w, string kind)
    {
        w.WriteString("id", "sahar-" + Guid.NewGuid().ToString("N")[..12]);
        w.WriteString("object", kind);
        w.WriteNumber("created", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        w.WriteString("model", Model);
    }

    private static byte[] Json(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            write(w);
            w.WriteEndObject();
        }
        return buffer.WrittenSpan.ToArray();
    }
}
