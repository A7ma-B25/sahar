using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Sahar.Core.Heart;

/// <summary>
/// Spec §5.6: <c>%AppData%\Sahar\heart.json</c> keeps the mood, the needs, the bond, the sensitivities, the feelings
/// and «ليش؟» (event names only) with the time it was saved; at the next start the short feelings fade by the time she
/// was off. A missing, unreadable or odd file starts her calm. Atomic writes; never throws; never logs.
/// </summary>
public static class HeartStore
{
    public const string FileName = "heart.json";
    public static string DefaultPath => Path.Combine(Path.GetDirectoryName(Settings.SettingsStore.DefaultPath)!, FileName);

    public static HeartEngine Load(string path, DateTimeOffset now, Appraisal? appraisal = null) => Load(path, now, out _, appraisal);

    /// <summary><paramref name="unread"/>: the file is there and could not be read (held by another program): she starts calm, and
    /// what she is now must not be saved over it.</summary>
    public static HeartEngine Load(string path, DateTimeOffset now, out bool unread, Appraisal? appraisal = null)
    {
        var heart = new HeartEngine(appraisal ?? Appraisal.Default, now);
        if (Tools.HeldFile.Read(path, out unread) is not { } text) return heart;
        try
        {
            if (text.Length > 256 * 1024) throw new FormatException("too long");
            using var doc = JsonDocument.Parse(text);
            Restore(heart, doc.RootElement, now);
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException or ArgumentException)
        {
            Tools.HeldFile.KeepBad(path, text);
            return new HeartEngine(appraisal ?? Appraisal.Default, now);
        }
        return heart;
    }

    private static void Restore(HeartEngine h, JsonElement r, DateTimeOffset now)
    {
        if (r.ValueKind != JsonValueKind.Object) return;
        float F(JsonElement o, string k, float min, float max) =>
            o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d)
                ? Math.Clamp((float)d, min, max) : 0f;
        var saved = r.TryGetProperty("savedAt", out var at) && at.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(at.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var t) ? t : now;
        if (saved > now) saved = now;   // a file from the future: no time passed
        var s = h.State;
        if (r.TryGetProperty("feelings", out var fs))
            foreach (var i in Feelings.All) s[i.Feeling] = F(fs, i.Wire, 0, 1);
        if (r.TryGetProperty("needs", out var ns))
            for (int i = 0; i < 4; i++) s.Needs[i] = F(ns, Feelings.NeedWires[i], 0, 1);
        s.Valence = F(r, "valence", -1, 1);
        s.Energy = F(r, "energy", -1, 1);
        s.Bond = r.TryGetProperty("bond", out _) ? F(r, "bond", 0, 1) : s.Bond;
        if (r.TryGetProperty("sensitivity", out var sens) && sens.ValueKind == JsonValueKind.Object)
            for (int i = 0; i < Feelings.FamilyWires.Length; i++)
                if (sens.TryGetProperty(Feelings.FamilyWires[i], out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n))
                    h.SetSensitivity((FeelingFamily)i, n);
        if (r.TryGetProperty("reasons", out var rs) && rs.ValueKind == JsonValueKind.Array)
            h.RestoreReasons(rs.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object)
                .Select(x => (Ev: x.TryGetProperty("event", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null,
                    At: x.TryGetProperty("at", out var a) && a.ValueKind == JsonValueKind.String
                        && DateTimeOffset.TryParse(a.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var w) ? w : saved))
                .Where(x => x.Ev is { Length: > 0 and <= 40 })
                .Select(x => new HeartReason(x.At, x.Ev!)));
        // 0.26: today's marks (event ids the table knows only; a mark from another day is dropped).
        if (r.TryGetProperty("day", out var day) && day.ValueKind == JsonValueKind.Object
            && day.TryGetProperty("date", out var dd) && dd.ValueKind == JsonValueKind.String
            && DateOnly.TryParseExact(dd.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            && day.TryGetProperty("marks", out var ms) && ms.ValueKind == JsonValueKind.Array)
            h.DayBook.Restore(date, ms.EnumerateArray().Select(m => Mark(h, m)).OfType<HeartMark>(), now);
        // The time she was off: the short feelings fade by it (one step, from the saved moment).
        h.Resume(saved, now);
    }

    private static HeartMark? Mark(HeartEngine h, JsonElement m)
    {
        if (m.ValueKind != JsonValueKind.Object) return null;
        string? S(string k) => m.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        if (!TimeOnly.TryParseExact(S("at"), "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)) return null;
        if (Feelings.Parse(S("f")) is not { } f) return null;
        if (S("ev") is not { Length: > 0 and <= 40 } ev || !(h.KnowsEvent(ev) || ev is HeartDay.TimeEvent or HeartDay.CalmEvent)) return null;
        float value = m.TryGetProperty("v", out var vv) && vv.ValueKind == JsonValueKind.Number && vv.TryGetDouble(out var d) && double.IsFinite(d)
            ? Math.Clamp((float)d, 0f, 1f) : 0f;
        return new HeartMark(at, f, value, ev);
    }

    public static bool Save(string path, HeartEngine h, DateTimeOffset now)
    {
        var tmp = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(tmp, Json(h, now), new UTF8Encoding(false));
            File.Move(tmp, path, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { /* harmless */ }
            return false;
        }
    }

    public static string Json(HeartEngine h, DateTimeOffset now)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            var s = h.State;
            w.WriteStartObject();
            w.WriteNumber("version", 1);
            w.WriteString("savedAt", now.ToString("O", CultureInfo.InvariantCulture));
            w.WriteStartObject("feelings");
            foreach (var i in Feelings.All) w.WriteNumber(i.Wire, Math.Round(s[i.Feeling], 4));
            w.WriteEndObject();
            w.WriteNumber("valence", Math.Round(s.Valence, 4));
            w.WriteNumber("energy", Math.Round(s.Energy, 4));
            w.WriteStartObject("needs");
            for (int i = 0; i < 4; i++) w.WriteNumber(Feelings.NeedWires[i], Math.Round(s.Needs[i], 4));
            w.WriteEndObject();
            w.WriteNumber("bond", Math.Round(s.Bond, 4));
            w.WriteStartObject("sensitivity");
            for (int i = 0; i < Feelings.FamilyWires.Length; i++) w.WriteNumber(Feelings.FamilyWires[i], h.Sensitivity((FeelingFamily)i));
            w.WriteEndObject();
            w.WriteStartArray("reasons");
            foreach (var r in h.Reasons)
            {
                w.WriteStartObject();
                w.WriteString("event", r.Event);
                w.WriteString("at", r.At.ToString("O", CultureInfo.InvariantCulture));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            if (h.DayBook.Date is { } date)
            {
                w.WriteStartObject("day");
                w.WriteString("date", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                w.WriteStartArray("marks");
                foreach (var m in h.Day)
                {
                    w.WriteStartObject();
                    w.WriteString("at", m.At.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
                    w.WriteString("f", Feelings.Of(m.Feeling).Wire);
                    w.WriteNumber("v", Math.Round(m.Value, 4));
                    w.WriteString("ev", m.Event);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }
}

/// <summary>The heart as the «قلبها» page and <c>sahar_heart</c> read it: numbers, fixed words and event names only.</summary>
public static class HeartReport
{
    /// <summary>The page's JSON: feelings (by strength), mood, needs, bond, the face it suggests, «ليش؟», sensitivities.</summary>
    public static void Write(Utf8JsonWriter w, HeartEngine h)
    {
        var v = h.View();
        var s = h.State;
        w.WriteStartArray("feelings");
        foreach (var (f, value) in v.Ranked)
        {
            var i = Feelings.Of(f);
            w.WriteStartObject();
            w.WriteString("id", i.Wire);
            w.WriteString("family", Feelings.FamilyWires[(int)i.Family]);
            w.WriteNumber("value", Math.Round(value, 3));
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteNumber("valence", Math.Round(s.Valence, 3));
        w.WriteNumber("energy", Math.Round(s.Energy, 3));
        w.WriteStartArray("needs");
        for (int i = 0; i < 4; i++)
        {
            w.WriteStartObject();
            w.WriteString("id", Feelings.NeedWires[i]);
            w.WriteNumber("value", Math.Round(s.Needs[i], 3));
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteNumber("bond", Math.Round(s.Bond, 3));
        w.WriteString("dominant", Feelings.Of(v.Dominant.Feeling).Wire);
        if (v.Face is { } face) w.WriteString("face", face); else w.WriteNull("face");
        w.WriteStartArray("reasons");
        foreach (var r in h.Reasons.Reverse())
        {
            w.WriteStartObject();
            w.WriteString("event", r.Event);
            w.WriteString("at", r.At.ToString("O", CultureInfo.InvariantCulture));
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartObject("sensitivity");
        for (int i = 0; i < Feelings.FamilyWires.Length; i++) w.WriteNumber(Feelings.FamilyWires[i], h.Sensitivity((FeelingFamily)i));
        w.WriteEndObject();
    }

    public static string Json(HeartEngine h)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            Write(w, h);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary><c>sahar_heart</c>'s text for Claude (English keys, one fact per line).</summary>
    public static string Link(HeartEngine h, DateTimeOffset now)
    {
        var v = h.View();
        var s = h.State;
        var b = new StringBuilder();
        string N(float x) => x.ToString("0.00", CultureInfo.InvariantCulture);
        b.Append("dominant=").Append(Feelings.Of(v.Dominant.Feeling).Wire).Append(' ').Append(N(v.Dominant.Value))
            .Append(" face=").Append(v.Face ?? "-").Append('\n');
        b.Append("mood valence=").Append(N(s.Valence)).Append(" energy=").Append(N(s.Energy)).Append(" bond=").Append(N(s.Bond))
            .Append(" tint=").Append(v.Tint.Mood.ToString().ToLowerInvariant()).Append(':').Append(N(v.Tint.Amount))
            .Append(" tempo=").Append(N(v.Tempo)).Append('\n');
        b.Append("feelings ").Append(string.Join(' ', v.Ranked.Where(x => x.Value >= 0.01f).Select(x => Feelings.Of(x.Feeling).Wire + "=" + N(x.Value)))).Append('\n');
        b.Append("needs ").Append(string.Join(' ', Enumerable.Range(0, 4).Select(i => Feelings.NeedWires[i] + "=" + N(s.Needs[i])))).Append('\n');
        b.Append("topic=").Append(v.Topic ?? "-").Append(" sensitivity ")
            .Append(string.Join(' ', Enumerable.Range(0, 6).Select(i => Feelings.FamilyWires[i] + "=" + h.Sensitivity((FeelingFamily)i)))).Append('\n');
        b.Append("why (newest first) ").Append(string.Join(' ', h.Reasons.Reverse().Select(r =>
            r.Event + "@" + Math.Max(0, (int)(now - r.At).TotalSeconds).ToString(CultureInfo.InvariantCulture) + "s")));
        return b.ToString();
    }
}
