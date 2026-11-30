using Sahar.Core.Mind.Safety;

namespace Sahar.Core.Heart;

/// <summary>
/// Spec §4.1 (jealousy, «مزح بس»): does his line name another assistant? Whole words on folded text; the line itself is
/// never kept or logged — only the event name «other.assistant» reaches her heart. Pure.
/// </summary>
public static class HeartWords
{
    private static readonly string[] Others = Phrases.FoldAll([
        "chatgpt", "chat gpt", "gpt", "openai", "claude", "gemini", "copilot", "siri", "alexa", "grok", "deepseek",
        "شات جي بي تي", "تشات جي بي تي", "جي بي تي", "كلود", "جيميني", "جمناي", "كوبايلوت", "سيري", "اليكسا", "غروك", "ديب سيك",
    ]);

    public static bool OtherAssistant(string? line)
    {
        var f = Phrases.Fold(line);
        return f.Length > 0 && Phrases.Any(f, Others);
    }
}
