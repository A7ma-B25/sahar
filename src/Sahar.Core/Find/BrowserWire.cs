using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sahar.Core.Find;

/// <summary>
/// 0.32.1 one line on her browser window's pipe (<c>Sahar.Settings.exe --browser</c>). Engine → host: <c>search{id,q}</c>,
/// <c>open{id,url}</c> (a link of this run's own hits), <c>stop{id}</c>, <c>theme{dark,lang}</c>, <c>quit</c>. Host → engine:
/// <c>ready</c>, <c>result{id,code,hits|text}</c>, <c>stopped{id}</c> (he pressed «وقّفي»). X, Y: her body's top left (px), so the
/// window opens beside her. Never logged as is: it carries his question and pages.
/// </summary>
public sealed class BrowserMsg
{
    public string T { get; set; } = "";
    public int Id { get; set; }
    public string? Q { get; set; }
    public string? Url { get; set; }
    public string? Code { get; set; }
    public string? Text { get; set; }
    public List<SearchHit>? Hits { get; set; }
    public bool Dark { get; set; }
    public string? Lang { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault)]
[JsonSerializable(typeof(BrowserMsg))]
internal sealed partial class BrowserContext : JsonSerializerContext;

public static class BrowserWire
{
    /// <summary>A page's text is cut at 200 KB; escaped, a line stays well under this.</summary>
    public const int MaxLine = 2 * 1024 * 1024;
    private static readonly HashSet<string> Known = ["search", "open", "stop", "theme", "quit", "ready", "result", "stopped"];

    public static string Write(BrowserMsg m) => JsonSerializer.Serialize(m, BrowserContext.Default.BrowserMsg);

    /// <summary>Null for anything that is not one of the known messages.</summary>
    public static BrowserMsg? Read(string line)
    {
        try { return JsonSerializer.Deserialize(line, BrowserContext.Default.BrowserMsg) is { } m && Known.Contains(m.T) ? m : null; }
        catch (JsonException) { return null; }
    }
}

/// <summary>Lines of at most <paramref name="max"/> characters: a longer one throws, and the pipe is closed.</summary>
public sealed class BrowserLines(TextReader reader, int max = BrowserWire.MaxLine)
{
    private readonly char[] _buf = new char[8192];
    private readonly StringBuilder _line = new();
    private int _at, _len;

    /// <summary>The next line; null at the end (a half line there is dropped).</summary>
    public async Task<string?> NextAsync(CancellationToken ct)
    {
        _line.Clear();
        while (true)
        {
            if (_at == _len)
            {
                (_at, _len) = (0, await reader.ReadAsync(_buf, ct).ConfigureAwait(false));
                if (_len == 0) return null;
            }
            int nl = Array.IndexOf(_buf, '\n', _at, _len - _at);
            int end = nl < 0 ? _len : nl;
            _line.Append(_buf, _at, end - _at);
            _at = nl < 0 ? _len : nl + 1;
            if (_line.Length > max) throw new InvalidDataException("line too long");
            if (nl >= 0) return _line.ToString();
        }
    }
}

/// <summary>The links this run's searches gave: <c>open</c> takes only one of them, exactly as it came.</summary>
public sealed class BrowserHits
{
    private readonly HashSet<string> _urls = new(StringComparer.Ordinal);

    public void Keep(IEnumerable<SearchHit> hits)
    {
        foreach (var h in hits) _urls.Add(h.Url);
    }

    public bool Has(string url) => _urls.Contains(url);
}
