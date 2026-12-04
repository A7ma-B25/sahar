using System.Text;
using System.Text.Json;
using Sahar.Core.Mind.Protocol;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.27 the jobs as the engine last heard them from the Mind, for the «شغلي» page (spec §11): each job's numbers, state and error
/// code (<see cref="JobInfo"/>) with his question. Memory only — the Mind's ledger is the record; a «list» op refills this after
/// a restart. His question is kept for his own page and never logged. Newest first, at most <see cref="Max"/>.
/// </summary>
public sealed class JobBoard
{
    public const int Max = 50;

    private readonly object _gate = new();
    private readonly List<string> _order = [];   // oldest first
    private readonly Dictionary<string, (JobInfo Info, string? Question)> _jobs = new(StringComparer.Ordinal);

    private volatile bool _listed;

    /// <summary>The Mind's answer to the last «list» arrived whole (its end marker came): an empty board is then «no jobs»;
    /// before that it is «not told yet».</summary>
    public bool Listed => _listed;

    /// <summary>A «list» was asked: the answer is awaited. What the board knows stays.</summary>
    public void ListRequested() => _listed = false;

    /// <summary>A <c>job</c> or <c>job-result</c> message. The question rides on a job's first message, on a «list», on the
    /// deeper ack and on a resent result; a plain result's text is her line above the card, never the question.</summary>
    public void Seen(MindMsg m)
    {
        if (m is { T: "job", Op: "list", JobInfo: null }) { _listed = true; return; }   // the end marker of a list answer
        if (m.JobInfo is not { } info) return;
        bool carriesQuestion = m.T == "job" || m.Op == "resend";
        lock (_gate)
        {
            bool known = _jobs.TryGetValue(info.Id, out var old);
            string? question = known ? old.Question : null;
            if (carriesQuestion && m.Text is { Length: > 0 } q) question = q;
            if (!known) _order.Add(info.Id);
            _jobs[info.Id] = (info, question);
            while (_order.Count > Max) { _jobs.Remove(_order[0]); _order.RemoveAt(0); }
        }
    }

    /// <summary>0.32 «انسي كل شي»: his questions go; nothing is listed until the Mind says so again.</summary>
    public void Clear()
    {
        lock (_gate) { _jobs.Clear(); _order.Clear(); }
        _listed = false;
    }

    /// <summary>0.27 Task 20 (the door's <c>sahar_jobs</c>): the jobs' numbers and codes alone, newest first — no question.</summary>
    public IReadOnlyList<JobInfo> Infos()
    {
        lock (_gate) return [.. Enumerable.Range(0, _order.Count).Select(i => _jobs[_order[_order.Count - 1 - i]].Info)];
    }

    /// <summary>[{id, state, brain, steps, used, reserved, minutes, confirmed, options, error, question}], newest first.</summary>
    public string Json()
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartArray();
            lock (_gate)
                for (int i = _order.Count - 1; i >= 0; i--)
                {
                    var (j, q) = _jobs[_order[i]];
                    w.WriteStartObject();
                    w.WriteString("id", j.Id);
                    w.WriteString("state", j.State);
                    w.WriteString("brain", j.Brain);
                    w.WriteNumber("steps", j.Steps);
                    w.WriteNumber("used", j.Used);
                    w.WriteNumber("reserved", j.Reserved);
                    w.WriteNumber("minutes", j.Minutes);
                    w.WriteNumber("confirmed", j.Confirmed);
                    w.WriteNumber("options", j.Options);
                    w.WriteString("error", j.Error);
                    w.WriteString("question", q);
                    w.WriteEndObject();
                }
            w.WriteEndArray();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }
}
