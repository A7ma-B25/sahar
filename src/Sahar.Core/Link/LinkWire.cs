using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sahar.Core.Link;

/// <summary>One link request line (Sahar.Link.exe → the engine): a catalog tool and its arguments.</summary>
public sealed record LinkRequest(int Id, string Tool, JsonElement? Args = null);

/// <summary>One reply line: her text, a PNG (base64) for a screenshot, or a code (closed | refused | unknown | bad-args |
/// error) with her words in <see cref="Text"/>.</summary>
public sealed record LinkReply(int Id, bool Ok, string? Text = null, string? Png = null, string? Code = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(LinkRequest))]
[JsonSerializable(typeof(LinkReply))]
public sealed partial class LinkJson : JsonSerializerContext;

public static class LinkWire
{
    private static readonly JsonSerializerOptions Relaxed = new(LinkJson.Default.Options) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly LinkJson Context = new(Relaxed);

    public static string Encode(LinkRequest r) => JsonSerializer.Serialize(r, Context.LinkRequest);
    public static string Encode(LinkReply r) => JsonSerializer.Serialize(r, Context.LinkReply);

    /// <summary>Null for anything that is not one well-formed request within <see cref="LinkPipe.RequestMax"/>.</summary>
    public static LinkRequest? DecodeRequest(string? line)
    {
        if (line is null || line.Length == 0 || line.Length > LinkPipe.RequestMax) return null;
        try { return JsonSerializer.Deserialize(line, LinkJson.Default.LinkRequest) is { Tool: { Length: > 0 } } r ? r : null; }
        catch (JsonException) { return null; }
    }

    public static LinkReply? DecodeReply(string? line)
    {
        if (line is null || line.Length == 0 || line.Length > LinkPipe.ReplyMax) return null;
        try { return JsonSerializer.Deserialize(line, LinkJson.Default.LinkReply); }
        catch (JsonException) { return null; }
    }

    /// <summary>Review I10: the reply to request <paramref name="id"/>; a stale line (an earlier call's late answer) is
    /// skipped, never taken for this one. Null at the end of the stream or after a junk line.</summary>
    public static async Task<LinkReply?> ReadReplyAsync(TextReader reader, int id, CancellationToken ct)
    {
        for (int skipped = 0; skipped < 64; skipped++)
        {
            var line = await reader.ReadLineAsync(ct);
            if (line is null) return null;
            if (DecodeReply(line) is not { } r) return null;
            if (r.Id == id) return r;
        }
        return null;
    }
}
