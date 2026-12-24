using System.Text.Json.Serialization;

namespace Sahar.Core.Mind.Eyes;

/// <summary>
/// 0.24 «عيوني»'s facts for the settings page and the tests (the Mind's <c>eyes-status</c>; the engine adds its own
/// counters): numbers and codes only — never a picture, a note, a title or a description.
/// <see cref="Fits"/>: her active brain has eyes (Gemma 4 E4B); <see cref="Ready"/>: the projector is here in full and fits;
/// <see cref="State"/>: the projector's download (downloading | paused | failed | mismatch | done | null).
/// </summary>
public sealed record EyesStatus(bool On, bool Ready, bool Fits, long Bytes, long Done, string? State, int Glances, int Same,
    int Deep, int Online, int LastMs, string? LastKind, bool OnlineReady)
{
    /// <summary>His brain has no eyes: no glances, but another model he has sits in when he asks «شو عالشاشة؟».</summary>
    public bool SitsIn { get; init; }
    /// <summary>Test mode only: what the fake brain received (pictures, the last one's size in pixels and bytes).</summary>
    public EyesTest? Test { get; init; }
}

public sealed record EyesTest(int Pictures, int Width, int Height, int Bytes);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(EyesStatus))]
public sealed partial class EyesJson : JsonSerializerContext;
