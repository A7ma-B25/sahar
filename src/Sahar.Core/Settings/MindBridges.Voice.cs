using System.Text;
using System.Text.Json;

namespace Sahar.Core.Settings;

// 0.23 «صوتها» (Mark I-a): mind-voice (her ear's facts: phase, model, recordings' size, mics), mind-voice-clear
// («امسح التسجيلات»: the audio only; the learning stays).
public static partial class MindBridges
{
    static partial void AddVoice(Dictionary<string, Handler> t, MindBridgeContext ctx)
    {
        // {} → {engine, ear, voice:{phase, modelReady, modelBytes, modelDone, modelState, recordings, recordingBytes, lexiconWords, mics[], groqKey} | null}
        t["mind-voice"] = async _ =>
        {
            var kv = await ctx.Engine.CommandAsync("voice-status", null);
            string json = "null";
            if (kv is not null && kv.TryGetValue("json64", out var b64))
            {
                try { json = Encoding.UTF8.GetString(Convert.FromBase64String(b64)); JsonDocument.Parse(json).Dispose(); }
                catch (Exception e) when (e is FormatException or JsonException) { json = "null"; }
            }
            var ear = kv?.GetValueOrDefault("ear") ?? "off";
            return new MindBridgeReply(true, w =>
            {
                w.WriteBoolean("engine", kv is not null);
                w.WriteString("ear", ear);
                w.WritePropertyName("voice");
                w.WriteRawValue(json);
            });
        };
        t["mind-voice-clear"] = async _ =>
        {
            var kv = await ctx.Engine.CommandAsync("voice-clear", null);
            return kv is null ? MindBridgeReply.Fail("engine") : new MindBridgeReply(true, _ => { });
        };
    }
}
