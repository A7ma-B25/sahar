using System.Text;
using System.Text.Json;
using Sahar.Core.Find;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Senses;

namespace Sahar.Core.Mind.Eyes;

/// <summary>
/// 24/12: what the engine knows of the window he asked about, beside its picture: which window, the program's name (Telegram was
/// called WhatsApp from its colours) and the words Windows read off it. For her LOCAL brain only: his rule is that not even a
/// program's name leaves the laptop, so an online look has none. Never the window's title; never logged or kept. Pure.
/// </summary>
public sealed record ScreenFacts(long Hwnd, string App, string Text)
{
    public const int AppMax = 60, TextMax = 1200;

    public static string Json(long hwnd, string app, string text)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            w.WriteNumber("hwnd", hwnd);
            if (Cut(app, AppMax) is { Length: > 0 } a) w.WriteString("app", a);
            if (Cut(ChromeText.Clean(text), TextMax) is { Length: > 0 } t) w.WriteString("text", t);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public static ScreenFacts? Parse(string? json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json ?? "");
            var r = doc.RootElement;
            string S(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            return r.ValueKind == JsonValueKind.Object && r.TryGetProperty("hwnd", out var h) && h.ValueKind == JsonValueKind.Number && h.TryGetInt64(out var hwnd)
                ? new(hwnd, S("app"), S("text")) : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>What goes inside her untrusted block; null when nothing is known.</summary>
    public string? Words => (App.Length, Text.Length) switch
    {
        (0, 0) => null,
        (_, 0) => $"اسم البرنامج: {App}",
        (0, _) => $"مكتوب عالشباك:\n{Text}",
        _ => $"اسم البرنامج: {App}\nمكتوب عالشباك:\n{Text}",
    };

    /// <summary>The program's own name: its file's description, else the file's name ("" when only the frame around a store app
    /// is known: no name beats a wrong one). Never a title.</summary>
    public static string AppName(string exe, string description)
    {
        var file = PrivacyLists.ExeName(exe);
        if (file is "" or "applicationframehost") return "";
        var d = description.Split(',')[0].Trim();
        foreach (var end in new[] { ".exe", ".dll", ".Root" })
            if (d.EndsWith(end, StringComparison.OrdinalIgnoreCase)) d = d[..^end.Length];
        return d.Length > 0 && !d.Equals(file, StringComparison.OrdinalIgnoreCase) ? d : Activities.ScreenTime.AppName(exe);
    }

    private static string Cut(string s, int max)
    {
        s = ToolOutput.Visible(s).Trim();
        return s.Length <= max ? s : s[..(char.IsHighSurrogate(s[max - 1]) ? max - 1 : max)].TrimEnd();
    }
}

/// <summary>
/// 24/12: her own glances come every minute or two: the same window under the same title is not asked for its page again within
/// <see cref="Keep"/>. A title is never kept: only its hash. A doubt is not kept either: that page is asked again. Memory only.
/// </summary>
// ponytail: a site with one title for all its pages is asked again only after Keep; follow the page's address if that ever matters.
public sealed class LastPage
{
    public static readonly TimeSpan Keep = TimeSpan.FromMinutes(5);

    private sealed record Told(long Hwnd, int Title, DateTimeOffset At, string Why);
    private volatile Told? _last;

    /// <summary>What its page's rules said (<see cref="ChromeRules.Check"/>), or null: ask.</summary>
    public string? Same(long hwnd, string? title, DateTimeOffset now) =>
        _last is { } l && l.Hwnd == hwnd && l.Title == Key(title) && now >= l.At && now - l.At < Keep ? l.Why : null;

    public void Saw(long hwnd, string? title, string why, DateTimeOffset now)
    {
        if (why != "unsure") _last = new(hwnd, Key(title), now, why);
    }

    private static int Key(string? title) => (title ?? "").GetHashCode(StringComparison.Ordinal);
}

/// <summary>
/// The last glance that came back, with the picture and the window it was about: the same picture of the same window is not
/// asked twice. All three are set together, once the answer is here — a failed look leaves nothing to match (24/12: its
/// picture stayed beside the glance before it, and the next look got another window's answer). Memory only.
/// </summary>
public sealed class LastGlance
{
    private (ulong Hash, long Hwnd, Glance Saw)? _last;

    public Glance? Same(ulong hash, long hwnd) => _last is { } l && l.Hash == hash && l.Hwnd == hwnd ? l.Saw : null;
    public void Saw(ulong hash, long hwnd, Glance g) => _last = (hash, hwnd, g);
    public string? Kind => _last?.Saw.Kind;
}
