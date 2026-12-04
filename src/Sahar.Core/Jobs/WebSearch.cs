using System.Diagnostics;
using System.Net;
using System.Text.Json;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.32 her own search (spec §8.2): Wikipedia, Arabic or English by the letters of the query, under her honest name. One search at a
/// time, 2 seconds between two requests; <paramref name="take"/> (<c>ok | limit | busy</c>, the day's count) is asked once per search,
/// just before it is sent. Pass <see cref="PageFetcher.CreateHandler"/>'s handler: no redirect, no cookies, no proxy, public addresses
/// only. The codes are never mixed: none (an answer without results), blocked (the site did not answer as it should), offline (no
/// answer came), limit / busy (not sent). Logs a code, a count and ms; never the query, a link or a title. No second source.
/// </summary>
public sealed class WebSearch(HttpMessageHandler handler, Func<string> take, Func<TimeSpan, CancellationToken, Task> delay, Action<string> log)
{
    public const string UserAgent = "Sahar/0.32 (personal desktop assistant)";
    public const int Limit = 8, MaxBytes = 1024 * 1024;
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(25), Gap = TimeSpan.FromSeconds(2);
    private readonly SemaphoreSlim _one = new(1, 1);
    private bool _sentBefore;

    public async Task<SearchReply> WikipediaAsync(string query, CancellationToken ct)
    {
        await _one.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_sentBefore) await delay(Gap, ct).ConfigureAwait(false);
            if (take() is var t && t != "ok") return Reply(t, [], 0);
            var clock = Stopwatch.StartNew();
            var address = Address(query);
            var (code, hits) = await GetAsync(address, ct).ConfigureAwait(false);
            if (code is null)   // a connection fault is tried once more; an answer or a timeout is final
            {
                await delay(Gap, ct).ConfigureAwait(false);
                (code, hits) = await GetAsync(address, ct).ConfigureAwait(false);
            }
            return Reply(code ?? "offline", hits, clock.ElapsedMilliseconds);
        }
        finally { _one.Release(); }
    }

    /// <summary>Arabic Wikipedia when the query has an Arabic letter, else the English one.</summary>
    public static Uri Address(string query) =>
        new($"https://{Lang(query)}.wikipedia.org/w/rest.php/v1/search/page?q={Uri.EscapeDataString(query)}&limit={Limit}");

    /// <summary>The results, with links made here from the page's key; null = not the shape we know.</summary>
    public static IReadOnlyList<SearchHit>? Parse(string json, string lang)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("pages", out var pages)
                || pages.ValueKind != JsonValueKind.Array) return null;
            var hits = new List<SearchHit>();
            foreach (var p in pages.EnumerateArray())
            {
                if (hits.Count == Limit) break;
                if (Text(p, "key") is not { } key || Text(p, "title") is not { } title) continue;
                hits.Add(new($"https://{lang}.wikipedia.org/wiki/{Uri.EscapeDataString(key)}", title, HtmlText.From(Text(p, "excerpt") ?? "")));
            }
            return hits.Count == 0 && pages.GetArrayLength() > 0 ? null : hits;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }   // InvalidOperation: a broken \u escape
    }

    private static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
        && v.GetString() is { } s && !string.IsNullOrWhiteSpace(s) ? s : null;

    private static string Lang(string query) =>
        query.Any(c => char.IsLetter(c) && c is (>= '\u0600' and <= '\u06FF') or (>= '\u0750' and <= '\u077F') or (>= '\uFB50' and <= '\uFEFC')) ? "ar" : "en";

    /// <summary>One request; a null code = a connection fault (nothing, or only a part, came back).</summary>
    private async Task<(string? Code, IReadOnlyList<SearchHit> Hits)> GetAsync(Uri address, CancellationToken ct)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(Timeout);
        try
        {
            using var http = new HttpClient(handler, disposeHandler: false) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
            using var req = new HttpRequestMessage(HttpMethod.Get, address);
            req.Headers.UserAgent.ParseAdd(UserAgent);
            req.Headers.Accept.ParseAdd("application/json");
            _sentBefore = true;
            using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, budget.Token).ConfigureAwait(false);
            if (res.StatusCode != HttpStatusCode.OK || res.Content.Headers.ContentLength > MaxBytes) return ("blocked", []);
            if (await PageFetcher.ReadCappedAsync(res.Content, MaxBytes, budget.Token).ConfigureAwait(false) is not { } body) return ("blocked", []);
            return Parse(System.Text.Encoding.UTF8.GetString(body), address.Host[..2]) switch
            {
                null => ("blocked", []),
                { Count: 0 } => ("none", []),
                var hits => ("ok", hits),
            };
        }
        catch (Exception) when (!ct.IsCancellationRequested && budget.IsCancellationRequested) { return ("offline", []); }
        catch (Exception e) when (!ct.IsCancellationRequested && e is (HttpRequestException or IOException)) { return (null, []); }
        catch (Exception) when (!ct.IsCancellationRequested) { return ("blocked", []); }   // a body that cannot be unpacked
    }

    private SearchReply Reply(string code, IReadOnlyList<SearchHit> hits, long ms)
    {
        log($"search: {code} hits={hits.Count} ms={ms}");
        return new(code, hits);
    }
}
