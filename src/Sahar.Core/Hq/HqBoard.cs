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
    private volatile HqNews? _news;

    /// <summary>An <c>hq</c> line's data; one that does not read changes nothing.</summary>
    public void Seen(string? line) { if (HqNews.From(line) is { } n) _news = n; }

    /// <summary>A new Mind: what the old one was doing is over. His request stays until the new one speaks.</summary>
    public void MindStarted() { if (_news is { } n) _news = n with { Staff = [] }; }

    /// <summary>«انسي كل شي»: his question goes.</summary>
    public void Clear() => _news = null;

    /// <summary>The report's file name of the request shown; null for any other id.</summary>
    public string? FileOf(string run) => _news?.Run is { } r && r.Id == run ? r.File : null;

    /// <summary>The request shown is a quick search that ended well: its id, for the engine to see whether its card is in his chat.</summary>
    public string? Research => _news?.Run is { State: "done", File: null } r ? r.Id : null;

    /// <summary>The page's answer without its number: <c>{mind, dept, staff:[{id, name, line, leader, state, doing, job}], run:{id, q, state,
    /// report} | null, approvals}</c>. <paramref name="opens"/>: this report's file would open now; <paramref name="card"/>: the quick search
    /// whose card would (<see cref="Research"/>).</summary>
    public string Json(bool mind, int approvals, Func<string, bool> opens, DateTimeOffset now, string? card = null)
    {
        var news = _news;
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
                w.WriteBoolean("report", r.File is { } f ? opens(f) : r.State == "done" && r.Id == card);
                w.WriteEndObject();
            }
            else w.WriteNull("run");
            w.WriteNumber("approvals", approvals);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }
}
