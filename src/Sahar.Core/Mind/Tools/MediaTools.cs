using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Safety;

namespace Sahar.Core.Mind.Tools;

/// <summary>0.19 spec §5: a grant as it applies — a sensitive tool always asks (D4), whatever he picked.</summary>
public static class ToolGrants
{
    public static ToolGrant Effective(ToolGrant grant, bool sensitive) => sensitive ? ToolGrant.Ask : grant;

    /// <summary>0.27: his yes to a picture or a clip is kept («دايماً») — only on his own line, never Claude's, never after untrusted output.</summary>
    public static bool Remember(ToolSpec spec, bool link, bool tainted) => spec.Source == ToolSource.Media && !link && !tainted;

    /// <summary>25/12: what the engine's answer says of the brain: «online» only when he was asked for it (<see cref="ToolSpec.AsksOnline"/>)
    /// and said yes; null: nothing was given.</summary>
    public static string? Leave(ToolSpec spec, Log.ActionOutcome how) => spec.AsksOnline && how == Log.ActionOutcome.AskedYes ? "online" : null;
}

/// <summary>
/// 0.19 spec §8: the two built-in media tools. <c>image.make</c> sends a short English prompt (the decision's
/// <c>prompt_en</c>, ≤ 300) to Pollinations; <c>voice.make</c> sends his words (≤ 200 characters; the grammar allows a
/// little more so she can say it is too long) to Groq's Saudi Orpheus voice. Files go to <c>Pictures\Sahar</c> (a picture as .jpg: Pollinations answers JPEG). CI's
/// loopback <see cref="ProviderProfiles.TestBase"/> stands in for both hosts.
/// </summary>
public static partial class MediaTools
{
    public const int PromptMax = 300, VoiceMax = 200, VoiceArgMax = 400;
    public const string VoiceModel = "canopylabs/orpheus-arabic-saudi";

    public static ToolSpec Image { get; } = new("image.make",
        "ارسميله صورة لما يطلب: prompt_en = وصف قصير للصورة بالإنكليزي. الوصف بيروح لخدمة برّا: أبداً لا تحطي فيه أسماء ولا أماكن ولا أي شي شخصي عنه",
        [new("prompt_en", ArgType.String, true, MaxLength: PromptMax)], ActionClass.B, Source: ToolSource.Media);

    public static ToolSpec Voice { get; } = new("voice.make",
        "اعمليله ملف صوتي بيقول كلام هو بيطلبه: text = الكلام نفسه (قصير)",
        [new("text", ArgType.String, true, MaxLength: VoiceArgMax)], ActionClass.B, Source: ToolSource.Media);

    /// <summary>A fresh <paramref name="seed"/> each time: the same words give a new picture (Pollinations' default seed is fixed).</summary>
    public static Uri ImageUri(string prompt, int seed) =>
        new((ProviderProfiles.TestBase is { } t ? t + "pollinations/" : "https://image.pollinations.ai/") + "prompt/" + Uri.EscapeDataString(prompt.Trim())
            + "?seed=" + seed.ToString(CultureInfo.InvariantCulture));

    public static Uri VoiceUri() => new(ProviderProfiles.Groq().BaseUrl, "audio/speech");

    /// <summary>0.20: the quiet checks — a list, never a picture or a prompt (Pollinations' model list; Groq's).</summary>
    public static Uri ImageCheckUri() => new((ProviderProfiles.TestBase is { } t ? t + "pollinations/" : "https://image.pollinations.ai/") + "models");
    public static Uri VoiceCheckUri() => new(ProviderProfiles.Groq().BaseUrl, "models");

    public static string FileName(string kind, DateTimeOffset at) =>
        $"sahar-{kind}-{at.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.{(kind == "image" ? "jpg" : "wav")}";

    [GeneratedRegex(@"^sahar-(image-\d{8}-\d{6}(-\d{1,2})?\.(png|jpg)|voice-\d{8}-\d{6}(-\d{1,2})?\.wav)$")] private static partial Regex MediaName();

    /// <summary>Only her own picture and voice files (a bare name, never a path): what the chat window may show.</summary>
    public static bool IsMediaFile(string name) => MediaName().IsMatch(name);

    // ---- 0.20 ----

    /// <summary>Her real look, for «ارسميلي شكلك» (his first test drew a girl hugging a creature). English, for the
    /// picture service; ≤ <see cref="PromptMax"/>.</summary>
    public const string SaharLook = "a small soft ghost-like floating creature, white/lavender glowing body with a tiny night sky and stars inside, "
        + "a little green sprout leaf with a glowing bud on its head, big gentle dark eyes and rosy cheeks, a small pet moon orbiting her, "
        + "stars around her, cute and soft, no human";

    private static readonly string[] SelfWords = Phrases.FoldAll([
        "شكلك", "حالك", "نفسك", "صورتك", "انتي نفسك", "yourself", "of you", "draw you", "paint you",
    ]);

    /// <summary>Does he ask her to draw herself (a picture request about «شكلك / حالك / yourself / you»)?</summary>
    public static bool IsSelfPortrait(string? line) => Intents.MediaKind(line) == "image" && Phrases.Any(Phrases.Fold(line), SelfWords);

    /// <summary>The same call with <c>prompt_en</c> = <see cref="SaharLook"/> (never the model's own guess at her).</summary>
    public static ToolCall WithHerLook(ToolCall call)
    {
        var buf = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buf)) { w.WriteStartObject(); w.WriteString("prompt_en", SaharLook); w.WriteEndObject(); }
        using var doc = JsonDocument.Parse(buf.WrittenMemory);
        return call with { Args = doc.RootElement.Clone() };
    }

    /// <summary>Where he accepts the voice model's terms once (Groq answers 400 until he does).</summary>
    public const string VoiceTermsUrl = "https://console.groq.com/playground?model=" + VoiceModel;

    /// <summary>A failed Groq speech answer as a code (the body is read only for this and never logged or kept):
    /// terms | key-bad | quota | http-NNN.</summary>
    public static string VoiceCode(int status, string? body) => status switch
    {
        401 or 403 => "key-bad",
        429 => "quota",
        400 when Terms(body) => "terms",
        _ => HttpCode(status),
    };

    /// <summary>Review M9: Groq's docs name no code for «accept the model's terms» (checked 2026-11-29), so: an error whose
    /// code says terms, or an invalid_request_error whose message speaks of the model and its terms.</summary>
    public static bool Terms(string? body)
    {
        if (body is null) return false;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("error", out var e) || e.ValueKind != System.Text.Json.JsonValueKind.Object) return false;
            string? S(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
            if (S("code") is { } code && code.Contains("terms", StringComparison.OrdinalIgnoreCase)) return true;
            return S("type") == "invalid_request_error" && S("message") is { } m
                && m.Contains("terms", StringComparison.OrdinalIgnoreCase) && m.Contains("model", StringComparison.OrdinalIgnoreCase);
        }
        catch (System.Text.Json.JsonException) { return false; }
    }

    public static string HttpCode(int status) => "http-" + status.ToString(CultureInfo.InvariantCulture);

    /// <summary>0.25 bug 24: Pollinations is busy (500, 502, 503, 504: its queue or its servers) — she tries once more
    /// after <see cref="ImageRetryAfter"/>, then says so plainly (<see cref="ToolTemplates.ImageBusy"/>).</summary>
    public static bool ImageBusy(int status) => status is 500 or 502 or 503 or 504;
    public static readonly TimeSpan ImageRetryAfter = TimeSpan.FromSeconds(4);

    /// <summary>When to check a media tool again after <paramref name="failures"/> failed checks in a row; null = not by
    /// itself (it works, or only he can change it: «محلي فقط», no key, a bad key — a change there checks again).</summary>
    public static TimeSpan? NextCheck(string? code, int failures) => code switch
    {
        "ok" or "local-only" or "no-key" or "key-bad" or "terms" or "quota" => null,   // review I9: only «جرّب» or a real request re-learns these
        _ => TimeSpan.FromSeconds(Math.Min(15 * 60, 30 * Math.Pow(2, Math.Clamp(failures, 0, 10)))),
    };

    /// <summary>Review I9: an automatic check (a list, never speech) may run unless the voice's last answer was terms or
    /// quota, or a bad key that did not change since.</summary>
    public static bool AutoCheckAllowed(string kind, string? last, bool envChanged) =>
        kind != "voice" || last switch { "terms" or "quota" => false, "key-bad" => envChanged, _ => true };

    /// <summary>Review I9: a network change checks again at most once every 10 minutes.</summary>
    public static readonly TimeSpan NetRecheckEvery = TimeSpan.FromMinutes(10);
    public static bool NetRecheckDue(DateTimeOffset? last, DateTimeOffset now) => last is not { } l || now - l >= NetRecheckEvery;

    /// <summary>Her plain line when he asks for a picture or a voice clip she cannot offer now (never pretending).</summary>
    public static string Unavailable(string kind, MediaReadiness r)
    {
        bool image = kind == "image";
        string what = image ? "الرسم" : "الصوت";
        if (r.LocalOnly) return $"{what} بيحتاج النت، وأنا هلق على «محلي فقط».";
        if (!image && !r.GroqKey) return "الملف الصوتي بدو مفتاح Groq، حطّه بصفحة «أونلاين».";
        if (!image && r.VoiceOut) return ToolTemplates.VoiceOut;
        return r.Test switch
        {
            "terms" when !image => ToolTemplates.VoiceTerms,
            "key-bad" when !image => "مفتاح Groq ما زبط مع الصوت، شوفه بصفحة «أونلاين».",
            "network" or "offline" or "timeout" => $"{what} مو جاهز هلق، النت مقطوع؟",
            null or "checking" or "ok" => $"{what} مو جاهز هلق، عم جرّبه… اطلبه كمان شوي.",
            _ => $"{what} مو جاهز هلق، {(image ? "Pollinations" : "Groq")} ما عم تردّ منيح.",
        };
    }
}

/// <summary>0.20: what decides whether a media tool is offered now (the last check's code, «محلي فقط», his Groq key,
/// Groq's daily limit).</summary>
public sealed record MediaReadiness(string? Test, bool LocalOnly, bool GroqKey, bool VoiceOut);
