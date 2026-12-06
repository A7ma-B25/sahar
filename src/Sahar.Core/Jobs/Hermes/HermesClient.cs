using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sahar.Core.Jobs.Hermes;

/// <summary>A run's pending approval: <c>prompt_id</c> + <c>execution_generation</c> (spec §3).</summary>
public sealed record HermesControl(string PromptId, int Generation);

/// <summary>A run's status object (<c>GET /v1/runs/{id}</c>). <see cref="Error"/> is Hermes' own text: never log it.
/// <see cref="AdmissionId"/> / <see cref="Generation"/> (final fix wave I5): an <c>unknown</c> run's identity, echoed exactly to
/// <c>POST /v1/runs/{id}/resolve-unknown</c>; null when absent or not of the documented kind.</summary>
public sealed record HermesRun(string Status, string? Output, string? SessionId, IReadOnlyList<HermesControl> Pending, string? Error,
    string? AdmissionId = null, int? Generation = null, int Unreadable = 0)
{
    /// <summary>Status only: Hermes' text (output, error) must never reach a log through the generated ToString.</summary>
    public override string ToString() => $"HermesRun {{ Status = {Status} }}";
}

/// <summary>Any Hermes failure; <see cref="Code"/> is our own short code, never a body.</summary>
public class HermesException(string code) : Exception(code) { public string Code { get; } = code; }
/// <summary>409 <c>idempotency_key_conflict</c>: the same key with a different payload.</summary>
public sealed class HermesConflict() : HermesException("idempotency-conflict");
/// <summary>429 / a «rate» error: the free quota is spent (spec §7).</summary>
public sealed class HermesQuota() : HermesException("quota");

/// <summary>The Runs API surface the job runner depends on (Task 17).</summary>
public interface IHermes
{
    /// <summary><c>ok | down | key-bad | missing-profile</c>.</summary>
    Task<string> HealthAsync(CancellationToken ct);
    Task<IReadOnlyList<string>> ToolsAsync(CancellationToken ct);
    Task<bool> RunsSupportedAsync(CancellationToken ct);
    /// <summary>Final fix wave I5: the profile advertises <c>run_unknown_resolution</c>.</summary>
    Task<bool> ResolvesUnknownAsync(CancellationToken ct);
    /// <summary>Final fix wave I5: acknowledges an <c>unknown</c> run (its session's later turns stop waiting on it).</summary>
    Task ResolveUnknownAsync(string runId, string admissionId, int generation, CancellationToken ct);
    Task<string> StartAsync(string input, string instructions, string? sessionId, string idempotencyKey, CancellationToken ct);
    Task<HermesRun> StatusAsync(string runId, CancellationToken ct);
    IAsyncEnumerable<HermesEvent> EventsAsync(string runId, CancellationToken ct);
    Task StopAsync(string runId, CancellationToken ct);
    Task DenyAsync(string runId, HermesControl control, CancellationToken ct);
}

/// <summary>
/// Hermes Agent's Runs API over HTTP (spec §3): every request is <c>Bearer key</c> against <c>{base}/p/{profile}/v1/…</c>.
/// Pure System.Text.Json (Utf8JsonWriter / JsonDocument), AOT-safe. The key and response bodies are never logged or put in an exception.
/// </summary>
public sealed partial class HermesClient(HttpClient http, Uri baseUri, string profile, string key) : IHermes
{
    private readonly string _root = baseUri.ToString().TrimEnd('/') + "/p/" + Uri.EscapeDataString(profile) + "/v1/";

    private readonly string _gateway = baseUri.ToString().TrimEnd('/') + "/";

    private HttpRequestMessage Req(HttpMethod m, string path, byte[]? json = null, bool gateway = false)
    {
        var r = new HttpRequestMessage(m, (gateway ? _gateway : _root) + path);
        r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (json is not null) { r.Content = new ByteArrayContent(json); r.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json"); }
        return r;
    }

    /// <summary><c>GET {base}/health</c> at the gateway root (2xx = ok); a transport error or timeout = down. The key / profile
    /// problems show on the profile-scoped probe (<see cref="ToolsAsync"/>: key-bad, missing-profile).</summary>
    public async Task<string> HealthAsync(CancellationToken ct)
    {
        try
        {
            using var r = await http.SendAsync(Req(HttpMethod.Get, "health", gateway: true), ct);
            return r.IsSuccessStatusCode ? "ok" : "down";
        }
        catch (HttpRequestException) { return "down"; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return "down"; }
    }

    /// <summary><c>GET /v1/toolsets</c>: sets of <c>{name, label, description, enabled, configured, tools}</c>. Real Hermes v0.23.5 wraps
    /// them OpenAI-style, <c>{"object":"list","platform":"api_server","data":[...]}</c>; the docs' top-level array and the older
    /// <c>{"toolsets": [...]}</c> wrapper are still read. A set with <c>"enabled": false</c> is not the profile's and is
    /// skipped before the invariant (final fix wave I1); a set without the flag counts (fails closed).</summary>
    public async Task<IReadOnlyList<string>> ToolsAsync(CancellationToken ct)
    {
        using var doc = await GetJsonAsync("toolsets", ct, "missing-profile");
        var tools = new List<string>();
        var root = doc.RootElement;
        var sets = root.ValueKind == JsonValueKind.Array ? root
            : root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Array ? d
            : root.ValueKind == JsonValueKind.Object && root.TryGetProperty("toolsets", out var t) ? t : default;
        if (sets.ValueKind != JsonValueKind.Array) return tools;
        foreach (var set in sets.EnumerateArray())
        {
            if (set.ValueKind != JsonValueKind.Object) continue;
            if (set.TryGetProperty("enabled", out var on) && on.ValueKind == JsonValueKind.False) continue;
            if (!set.TryGetProperty("tools", out var arr) || arr.ValueKind != JsonValueKind.Array) continue;
            foreach (var tool in arr.EnumerateArray())
            {
                var name = tool.ValueKind == JsonValueKind.String ? tool.GetString()
                    : tool.ValueKind == JsonValueKind.Object && tool.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
                if (!string.IsNullOrEmpty(name) && !tools.Contains(name)) tools.Add(name);
            }
        }
        return tools;
    }

    /// <summary>The four documented run features (final fix wave C1): <c>features.run_submission</c>, <c>run_status</c>,
    /// <c>run_events_sse</c> and <c>run_stop</c> all true. A <c>runs</c> key (true / an object, or «runs» in a list) is kept only as a
    /// legacy alias. A 404 is the profile missing (a named profile's key is refused on the gateway's own routes: no root fallback).</summary>
    public async Task<bool> RunsSupportedAsync(CancellationToken ct)
    {
        using var doc = await GetJsonAsync("capabilities", ct, "missing-profile");
        var root = doc.RootElement;
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("features", out var f) && f.ValueKind == JsonValueKind.Object
            && RunFeatures.All(n => f.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True))
            return true;
        return HasRuns(root, 0);
    }

    private static readonly string[] RunFeatures = ["run_submission", "run_status", "run_events_sse", "run_stop"];

    // Legacy: «runs» as a property (true / object) or a string in an array, anywhere in the first few levels.
    private static bool HasRuns(JsonElement e, int depth)
    {
        if (depth > 4) return false;
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var p in e.EnumerateObject())
                {
                    if (p.NameEquals("runs") && p.Value.ValueKind is not (JsonValueKind.False or JsonValueKind.Null)) return true;
                    if (HasRuns(p.Value, depth + 1)) return true;
                }
                return false;
            case JsonValueKind.Array:
                foreach (var i in e.EnumerateArray())
                    if (i.ValueKind == JsonValueKind.String ? i.ValueEquals("runs") : HasRuns(i, depth + 1)) return true;
                return false;
            default: return false;
        }
    }

    /// <summary>Final fix wave I5: <c>features.run_unknown_resolution</c> (or the same name among <c>endpoints</c>) — the docs
    /// advertise it only while the canonical session authority is active.</summary>
    public async Task<bool> ResolvesUnknownAsync(CancellationToken ct)
    {
        using var doc = await GetJsonAsync("capabilities", ct, "missing-profile");
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return false;
        if (root.TryGetProperty("features", out var f) && f.ValueKind == JsonValueKind.Object
            && f.TryGetProperty("run_unknown_resolution", out var v) && v.ValueKind == JsonValueKind.True) return true;
        return root.TryGetProperty("endpoints", out var e) && e.ValueKind == JsonValueKind.Object
            && e.TryGetProperty("run_unknown_resolution", out var x) && x.ValueKind is not (JsonValueKind.False or JsonValueKind.Null);
    }

    /// <summary><c>POST /v1/runs/{id}/resolve-unknown</c> with exactly <c>admission_id</c> and <c>execution_generation</c> (any other
    /// shape is a 400). A 409 (stale generation, not unknown any more, a foreign admission) is a code like any other error.</summary>
    public async Task ResolveUnknownAsync(string runId, string admissionId, int generation, CancellationToken ct)
    {
        var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("admission_id", admissionId);
            w.WriteNumber("execution_generation", generation);
            w.WriteEndObject();
        }
        using var req = Req(HttpMethod.Post, "runs/" + Uri.EscapeDataString(runId) + "/resolve-unknown", ms.ToArray());
        using var r = await SendAsync(req, ct);
        Check(r);
    }

    public async Task<string> StartAsync(string input, string instructions, string? sessionId, string idempotencyKey, CancellationToken ct)
    {
        var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("input", input);
            w.WriteString("instructions", instructions);
            if (sessionId is not null) w.WriteString("session_id", sessionId);
            w.WriteEndObject();
        }
        using var req = Req(HttpMethod.Post, "runs", ms.ToArray());
        req.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        using var r = await SendAsync(req, ct);
        if (r.StatusCode == HttpStatusCode.Conflict) throw new HermesConflict();
        Check(r);
        JsonDocument doc;
        try { doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct)); }
        catch (JsonException) { throw new HermesException("bad-output"); }
        using var _ = doc;
        if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("run_id", out var id) && id.ValueKind == JsonValueKind.String && id.GetString() is { Length: > 0 } s)
            return s;
        throw new HermesException("bad-output");
    }

    public async Task<HermesRun> StatusAsync(string runId, CancellationToken ct)
    {
        using var doc = await GetJsonAsync("runs/" + Uri.EscapeDataString(runId), ct);
        var o = doc.RootElement;
        if (o.ValueKind == JsonValueKind.Object && o.TryGetProperty("run", out var inner) && inner.ValueKind == JsonValueKind.Object) o = inner;
        if (o.ValueKind != JsonValueKind.Object) throw new HermesException("bad-output");
        var status = Str(o, "status") ?? "unknown";
        var pending = new List<HermesControl>();
        var unreadable = 0;
        if (o.TryGetProperty("pending_controls", out var pc) && pc.ValueKind == JsonValueKind.Array)
            foreach (var c in pc.EnumerateArray())
                if (c.ValueKind == JsonValueKind.Object && Str(c, "prompt_id") is { } pid
                    && Int(c, "execution_generation") is { } gi)   // no (integer) generation = cannot be denied exactly: skipped
                    pending.Add(new HermesControl(pid, gi));
                else
                {
                    unreadable++;
                }
        string? error = null;
        if (o.TryGetProperty("error", out var er))
            error = er.ValueKind == JsonValueKind.String ? er.GetString()
                : er.ValueKind == JsonValueKind.Object ? Str(er, "message") ?? er.GetRawText() : null;
        if (error is not null && QuotaText().IsMatch(error))
            throw new HermesQuota();
        return new HermesRun(status, Str(o, "output"), Str(o, "session_id"), pending, error, Str(o, "admission_id"), Int(o, "execution_generation"), unreadable);
    }

    public async IAsyncEnumerable<HermesEvent> EventsAsync(string runId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        using var req = Req(HttpMethod.Get, "runs/" + Uri.EscapeDataString(runId) + "/events");
        req.Headers.Accept.ParseAdd("text/event-stream");
        using var r = await SendAsync(req, ct, HttpCompletionOption.ResponseHeadersRead);
        Check(r);
        using var reader = new StreamReader(await r.Content.ReadAsStreamAsync(ct), Encoding.UTF8);
        await foreach (var ev in HermesEvents.ReadAsync(reader, ct))
        {
            yield return ev;
            if (ev.Type is "run.completed" or "run.interrupted") yield break;
        }
    }

    public async Task StopAsync(string runId, CancellationToken ct)
    {
        using var req = Req(HttpMethod.Post, "runs/" + Uri.EscapeDataString(runId) + "/stop", []);
        using var r = await SendAsync(req, ct);
        Check(r);
    }

    public async Task DenyAsync(string runId, HermesControl c, CancellationToken ct)
    {
        var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("request_id", c.PromptId);
            w.WriteNumber("execution_generation", c.Generation);
            w.WriteString("choice", "deny");
            w.WriteEndObject();
        }
        using var req = Req(HttpMethod.Post, "runs/" + Uri.EscapeDataString(runId) + "/approval", ms.ToArray());
        using var r = await SendAsync(req, ct);
        Check(r);
    }

    [GeneratedRegex(@"\b429\b|rate[ _-]?limit|too many requests|\bquota\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuotaText();

    private async Task<JsonDocument> GetJsonAsync(string path, CancellationToken ct, string? notFound = null, bool gateway = false)
    {
        using var req = Req(HttpMethod.Get, path, gateway: gateway);
        using var r = await SendAsync(req, ct);
        Check(r, notFound);
        try { return JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct)); }
        catch (JsonException) { throw new HermesException("bad-output"); }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct, HttpCompletionOption o = HttpCompletionOption.ResponseContentRead)
    {
        try { return await http.SendAsync(req, o, ct); }
        catch (HttpRequestException) { throw new HermesException("down"); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new HermesException("down"); }
    }

    // The body is never read for an error: our own code only.
    private static void Check(HttpResponseMessage r, string? notFound = null)
    {
        if (r.IsSuccessStatusCode) return;
        throw (int)r.StatusCode switch
        {
            429 => new HermesQuota(),
            401 or 403 => new HermesException("key-bad"),
            404 => new HermesException(notFound ?? "not-found"),
            _ => new HermesException("http-" + (int)r.StatusCode),
        };
    }

    private static string? Str(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>M2: an integer field, or null for anything else (a string, null, a fraction): the kind is checked first, so
    /// <see cref="JsonElement.TryGetInt32"/> can never throw <see cref="InvalidOperationException"/> past the runner's catches.</summary>
    private static int? Int(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;
}
