using System.Globalization;
using System.Text.Json;

namespace Sahar.Core.Mind.Approvals;

/// <summary>2ب (spec §8.5): the «الصندوق» page's list. Written field by field: a request's args and seal never leave
/// the engine, only its tool, question and times.</summary>
public static class ApprovalView
{
    /// <summary>What the page may answer: pending and in the box (one still on its card is the card's), oldest first.</summary>
    public static IReadOnlyList<Approval> Box(IEnumerable<Approval> pending) =>
        pending.Where(a => a is { State: ApprovalState.Pending, InBox: true }).OrderBy(a => a.AskedAt).ToList();

    /// <summary><c>{pending:[{id, tool, kind?, options? (a fix's labels), question, askedAt, expiresAt, token}], recent:[{tool, kind?, question, state, reason?, at}], count}</c>;
    /// recent holds settled requests only, newest first.</summary>
    public static string Json(IReadOnlyList<Approval> pending, IReadOnlyList<Approval> recent, IReadOnlyDictionary<string, string> tokens)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            w.WriteStartArray("pending");
            foreach (var a in pending)
            {
                w.WriteStartObject();
                w.WriteString("id", a.Id);
                w.WriteString("tool", a.Tool);
                Kind(w, a);
                if (a is { Kind: ApprovalKind.MemoryFix, Options: { } opts })   // only the labels: the ids and what he saw stay in the engine
                {
                    w.WriteStartArray("options");
                    foreach (var o in opts) w.WriteStringValue(o.Label);
                    w.WriteEndArray();
                }
                w.WriteString("question", a.Question);
                w.WriteString("askedAt", Iso(a.AskedAt));
                w.WriteString("expiresAt", Iso(a.ExpiresAt));
                w.WriteString("token", tokens.GetValueOrDefault(a.Id) ?? "");
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("recent");
            foreach (var a in recent.Where(a => a.State != ApprovalState.Pending).OrderByDescending(At))
            {
                w.WriteStartObject();
                w.WriteString("tool", a.Tool);
                Kind(w, a);
                w.WriteString("question", a.Question);
                w.WriteString("state", a.State.ToString().ToLowerInvariant());
                if (a.Reason is { Length: > 0 } reason) w.WriteString("reason", reason);
                w.WriteString("at", Iso(At(a)));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteNumber("count", pending.Count);
            w.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }

    private static void Kind(Utf8JsonWriter w, Approval a)
    {
        if (a.Kind == ApprovalKind.Question) w.WriteString("kind", "question");
        else if (a.Kind == ApprovalKind.MemoryFix) w.WriteString("kind", "fix");
    }

    private static DateTimeOffset At(Approval a) => a.AnsweredAt ?? a.AskedAt;

    private static string Iso(DateTimeOffset t) => t.ToString("o", CultureInfo.InvariantCulture);
}
