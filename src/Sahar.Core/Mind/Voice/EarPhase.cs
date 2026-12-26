namespace Sahar.Core.Mind.Voice;

/// <summary>
/// 0.23 where her ear is (the <c>ear-state</c> line's phase): <c>off</c> (wake word off, no hotkey listening);
/// <c>missing</c> (her ear's files are not downloaded yet); <c>waiting</c> (the mic is open, only for «سحر», locally);
/// <c>listening</c> (after «سحر» or the hotkey: his words — the «عم اسمع» face and ring); <c>understanding</c> (his words
/// go to Groq, or to local whisper offline); <c>mic-error</c> (no microphone). Wire names only; never audio or text.
/// </summary>
public static class EarPhase
{
    public const string Off = "off", Missing = "missing", Waiting = "waiting", Listening = "listening", Understanding = "understanding", MicError = "mic-error";
    /// <summary>26/12: Windows has the microphone muted: a reason (<see cref="MutedNote"/>) and what the settings page shows, never a state of her ear.</summary>
    public const string Muted = "muted";

    /// <summary>Her honest line when she could not understand him (spec §3: never pretends).</summary>
    public const string CouldNot = "ما قدرت افهم، النت مقطوع؟";
    /// <summary>The net answered, with no words in it.</summary>
    public const string NoWords = "ما سمعت كلام واضح، عيدها.";
    public const string Heard = "سمعتك";
}

/// <summary>0.23 the settings page's facts about her ear (numbers and states only).</summary>
public sealed record VoiceStatus(string Phase, bool ModelReady, long ModelBytes, long ModelDone, string? ModelState, int Recordings, long RecordingBytes,
    int LexiconWords, IReadOnlyList<string> Mics, bool GroqKey);

[System.Text.Json.Serialization.JsonSourceGenerationOptions(PropertyNamingPolicy = System.Text.Json.Serialization.JsonKnownNamingPolicy.CamelCase)]
[System.Text.Json.Serialization.JsonSerializable(typeof(VoiceStatus))]
public sealed partial class VoiceJson : System.Text.Json.Serialization.JsonSerializerContext;
