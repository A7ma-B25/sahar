using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Sahar.Core.Mind.Learn;

/// <summary>Code: ok | missing (the model is not downloaded yet) | failed. <see cref="Vectors"/> are normalized, in the order asked.</summary>
public sealed record EmbedResult(string Code, IReadOnlyList<float[]> Vectors);

public interface IEmbedder
{
    Task<EmbedResult> EmbedAsync(IReadOnlyList<string> texts, bool query, CancellationToken ct);
}

/// <summary>The embedding llama-server's command line: on the CPU only (the main model's GPU memory is never touched), one
/// text at a time, pooled on the last token as Qwen3-Embedding wants.</summary>
public static class EmbedArgs
{
    public const int Context = 4096;

    public static IReadOnlyList<string> For(string modelPath, int port, string apiKey, int threads)
    {
        string N(int n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return ["-m", modelPath, "--host", "127.0.0.1", "--port", N(port), "--api-key", apiKey, "--no-webui", "--embedding", "--pooling", "last",
            "--device", "none", "-ngl", "0", "-c", N(Context), "-b", N(Context), "-ub", N(Context), "-t", N(threads), "-tb", N(threads),
            "--parallel", "1", "--poll", "0", "--prio", "-1"];
    }
}

/// <summary>One embedding server (loopback). Null for any answer that is not one good vector per text.</summary>
public sealed class EmbedClient(HttpMessageHandler handler, int port, string key)
{
    private readonly HttpClient _http = new(handler, disposeHandler: false) { BaseAddress = new Uri($"http://127.0.0.1:{port}/"), Timeout = TimeSpan.FromMinutes(2) };

    public async Task<bool> HealthyAsync(CancellationToken ct)
    {
        try { using var r = await _http.GetAsync("health", ct); return r.IsSuccessStatusCode; }
        catch (HttpRequestException) { return false; }
    }

    public async Task<IReadOnlyList<float[]>?> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteStartArray("input");
            foreach (var t in texts) w.WriteStringValue(t);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        using var req = new HttpRequestMessage(HttpMethod.Post, "v1/embeddings") { Content = new ByteArrayContent(ms.ToArray()) };
        req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = Encoding.UTF8.WebName };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        try
        {
            using var res = await _http.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(ct));
            var rows = new float[texts.Count][];
            foreach (var row in doc.RootElement.GetProperty("data").EnumerateArray())
            {
                int i = row.GetProperty("index").GetInt32();
                if (i < 0 || i >= rows.Length || VectorIndex.Normalize([.. row.GetProperty("embedding").EnumerateArray().Select(x => x.GetSingle())]) is not { } v) return null;
                rows[i] = v;
            }
            return rows.Any(r => r is null) ? null : rows;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
    }
}

/// <summary>0.28 Task 3: text to vectors. A question carries the instruction (Qwen's model card: dropping it costs 1–5 %), a
/// piece carries none. The model not here yet → "missing", and nothing is started.</summary>
public sealed class Embedder(Func<bool> modelReady, Func<CancellationToken, Task<EmbedClient?>> server) : IEmbedder
{
    public const string Instruction = "Instruct: ابحثي عن المقاطع يلي بتجاوب على السؤال\nQuery: ";

    public async Task<EmbedResult> EmbedAsync(IReadOnlyList<string> texts, bool query, CancellationToken ct)
    {
        if (texts.Count == 0) return new("ok", []);
        if (!modelReady()) return new("missing", []);
        if (await server(ct) is not { } c) return new("failed", []);
        var v = await c.EmbedAsync(query ? [.. texts.Select(t => Instruction + t)] : texts, ct);
        return v is null ? new("failed", []) : new("ok", v);
    }
}
