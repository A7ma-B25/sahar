using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sahar.Core.Mind.Voice;

public sealed record WhisperAsset(string Variant, string Name, long Bytes, string Sha256, string Source);
public sealed record WhisperRuntimePin(string Version, string Base, string License, WhisperAsset Asset, IReadOnlyList<string> Keep);
public sealed record WhisperModelPin(string Id, string Repo, string Commit, string File, long Bytes, string Sha256);

/// <summary>
/// 0.23 her ear's pins (tools/mind/pins.json, embedded like the llama.cpp ones): the official whisper.cpp release she
/// ships (whisper-server.exe and its DLLs under <c>runtime\whisper</c>) and the two files it needs, downloaded on first use
/// at a pinned Hugging Face commit and checked against their SHA-256 (never anything unpinned).
/// </summary>
public sealed record WhisperPins(WhisperRuntimePin WhisperCpp, IReadOnlyList<WhisperModelPin> WhisperModels)
{
    public const string ModelId = "whisper-small-q5_1", VadId = "whisper-vad";
    /// <summary>0.34.1 (his «إي»): the larger ear he downloads himself; used instead of the small one once found and checked.</summary>
    public const string LargeId = "whisper-large-v3-turbo-q5_0";

    public WhisperModelPin Model => WhisperModels.First(m => m.Id == ModelId);
    public WhisperModelPin Vad => WhisperModels.First(m => m.Id == VadId);
    public WhisperModelPin? Large => WhisperModels.FirstOrDefault(m => m.Id == LargeId);

    public static Uri Url(WhisperModelPin m) => new($"https://huggingface.co/{m.Repo}/resolve/{m.Commit}/{Uri.EscapeDataString(m.File)}");

    /// <summary>Whether a file name from the release zip is kept beside her (the server, its DLLs; never the other tools).</summary>
    public bool Keeps(string fileName) => WhisperCpp.Keep.Any(k => k.IndexOf('*') is var star and >= 0
        ? fileName.Length > k.Length - 1 && fileName.StartsWith(k[..star], StringComparison.OrdinalIgnoreCase) && fileName.EndsWith(k[(star + 1)..], StringComparison.OrdinalIgnoreCase)
        : string.Equals(k, fileName, StringComparison.OrdinalIgnoreCase));

    private static WhisperPins? _loaded;

    public static WhisperPins Load()
    {
        if (_loaded is { } l) return l;
        using var s = typeof(WhisperPins).Assembly.GetManifestResourceStream("Sahar.mind-pins.json")
            ?? throw new InvalidOperationException("mind-pins.json is not embedded");
        return _loaded = JsonSerializer.Deserialize(s, WhisperPinsJson.Default.WhisperPins)!;
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WhisperPins))]
internal sealed partial class WhisperPinsJson : JsonSerializerContext;
