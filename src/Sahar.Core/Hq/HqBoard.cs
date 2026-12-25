using System.Text;
using System.Text.Json;
using Sahar.Core.Teams;

namespace Sahar.Core.Hq;

/// <summary>
/// «المقر»: the department as the engine last heard it from her Mind, for the island's page (<see cref="Sahar.Core.Jobs.JobBoard"/>'s way:
/// memory only, her Mind's book is the record; read off the UI thread). Asking it never asks nor wakes her Mind: with her Mind off
/// everybody rests, and «خلص» turns to rest by the clock here.
/// </summary>
public sealed class HqBoard
{
    private readonly object _gate = new();
    private string? _line;   // the last news as it came: her Mind says one when it starts, and reading it costs the engine 0.2 MB, so it waits for somebody to ask
    private HqNews? _news;

    private HqNews? News
    {
        get
        {
            lock (_gate)
            {
                if (_line is { } line) { _line = null; if (HqNews.From(line) is { } n) _news = n; }
                return _news;
            }
        }
    }

    /// <summary>An <c>hq</c> line's data; one that does not read changes nothing.</summary>
    public void Seen(string? line) { lock (_gate) { if (_line is not null) _ = News; _line = line; } }

    /// <summary>A new Mind: what the old one was doing is over. His request stays until the new one speaks.</summary>
    public void MindStarted() { lock (_gate) if (News is { } n) _news = n with { Staff = [] }; }

    /// <summary>«انسي كل شي»: his question goes.</summary>
    public void Clear() { lock (_gate) (_line, _news) = (null, null); }

    /// <summary>The report's file name of the request shown or of one ready for the pad; null for any other id.</summary>
    public string? FileOf(string run) => News is not { } n ? null : n.Run is { File: { } f } r && r.Id == run ? f : n.Ready?.FirstOrDefault(x => x.Id == run)?.File;

    /// <summary>The quick searches that ended well, for the engine to see whose card is in his chat.</summary>
    public IReadOnlyList<string> Cards => News is not { } n ? [] :
        [.. (n.Ready ?? []).Where(x => x.File is null).Select(x => x.Id).Concat(n.Run is { State: "done", File: null } r ? [r.Id] : []).Distinct()];

    /// <summary>The page's answer without its number: <c>{mind, dept, staff:[{id, name, line, leader, state, doing, job}], run:{id, q, state,
    /// report} | null, ready, approvals}</c>; ready is the id of the last report or card that opens, whatever he asked since.
    /// <paramref name="opens"/>: this report's file would open now; <paramref name="cards"/>: the searches of <see cref="Cards"/> whose card would.</summary>
    public string Json(bool mind, int approvals, Func<string, bool> opens, DateTimeOffset now, IReadOnlyCollection<string>? cards = null)
    {
        var news = News;
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            w.WriteBoolean("mind", mind);
            w.WriteString("dept", StaffRegistry.Research);
            w.WriteStartArray("staff");
            foreach (var s in StaffRegistry.Of(StaffRegistry.Research))
            {
                var at = mind ? news?.Staff.FirstOrDefault(x => x.Id == s.Id) : null;
                if (at?.State == "done" && !(now - at.At < HqNews.DoneFor)) at = null;
                w.WriteStartObject();
                w.WriteNumber("id", s.Id);
                w.WriteString("name", s.Name);
                w.WriteString("line", s.Line);
                w.WriteBoolean("leader", s.Leader);
                w.WriteString("state", at?.State ?? "rest");
                w.WriteString("doing", at?.Doing);
                w.WriteString("job", at?.Job);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            if (news?.Run is { } r)
            {
                w.WriteStartObject("run");
                w.WriteString("id", r.Id);
                w.WriteString("q", r.Q);
                w.WriteString("state", r.State);
                w.WriteBoolean("report", r.File is { } f ? opens(f) : r.State == "done" && cards?.Contains(r.Id) == true);
                w.WriteEndObject();
            }
            else w.WriteNull("run");
            w.WriteString("ready", news?.Ready?.FirstOrDefault(x => x.File is { } f ? opens(f) : cards?.Contains(x.Id) == true)?.Id);
            w.WriteNumber("approvals", approvals);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }
}
