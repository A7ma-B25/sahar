using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sahar.Core.Jobs.Hermes;

/// <summary>A run's pending approval: <c>prompt_id</c> + <c>execution_generation</c> (spec §3).</summary>
public sealed record HermesControl(string PromptId, int Generation);

/// <summary>A run's status object (<c>GET /v1/runs/{id}</c>). <see cref="Error"/> is Hermes' own text: never log it.</summary>
public sealed record HermesRun(string Status, string? Output, string? SessionId, IReadOnlyList<HermesControl> Pending, string? Error)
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

    public async Task<IReadOnlyList<string>> ToolsAsync(CancellationToken ct)
    {
        using var doc = await GetJsonAsync("toolsets", ct, "missing-profile");
        var tools = new List<string>();
        var sets = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement
            : doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("toolsets", out var t) ? t : default;
        if (sets.ValueKind != JsonValueKind.Array) return tools;
        foreach (var set in sets.EnumerateArray())
            if (set.ValueKind == JsonValueKind.Object && set.TryGetProperty("tools", out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var tool in arr.EnumerateArray())
                {
                    var name = tool.ValueKind == JsonValueKind.String ? tool.GetString()
                        : tool.ValueKind == JsonValueKind.Object && tool.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
                    if (!string.IsNullOrEmpty(name) && !tools.Contains(name)) tools.Add(name);
                }
        return tools;
    }

    public async Task<bool> RunsSupportedAsync(CancellationToken ct)
    {
        JsonDocument doc;
        try { doc = await GetJsonAsync("capabilities", ct); }
        catch (HermesException e) when (e.Code == "not-found") { doc = await GetJsonAsync("v1/capabilities", ct, gateway: true); }   // older gateways: root capabilities
        using (doc) return HasRuns(doc.RootElement, 0);
    }

    // «runs» as a property (true / object) or a string in an array, anywhere in the first few levels.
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
        if (o.TryGetProperty("pending_controls", out var pc) && pc.ValueKind == JsonValueKind.Array)
            foreach (var c in pc.EnumerateArray())
                if (c.ValueKind == JsonValueKind.Object && Str(c, "prompt_id") is { } pid
                    && c.TryGetProperty("execution_generation", out var g) && g.TryGetInt32(out var gi))   // no generation = cannot be denied exactly: skipped
                    pending.Add(new HermesControl(pid, gi));
        string? error = null;
        if (o.TryGetProperty("error", out var er))
            error = er.ValueKind == JsonValueKind.String ? er.GetString()
                : er.ValueKind == JsonValueKind.Object ? Str(er, "message") ?? er.GetRawText() : null;
        if (error is not null && QuotaText().IsMatch(error))
            throw new HermesQuota();
        return new HermesRun(status, Str(o, "output"), Str(o, "session_id"), pending, error);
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
}
