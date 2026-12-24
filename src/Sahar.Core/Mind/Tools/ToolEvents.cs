namespace Sahar.Core.Mind.Tools;

/// <summary>
/// 0.20: what happened with her tools in this conversation, for the online brain (it has no tools and did not know she
/// had just drawn). Lines are her Core templates only: the tool's and server's names, never its arguments, its
/// output, a prompt or a file. The last <see cref="Keep"/>, newest last; cleared with her session.
/// </summary>
public sealed class ToolEvents
{
    public const int Keep = 5;
    private readonly Lock _gate = new();
    private readonly List<string> _lines = [];

    public void Add(string tool, bool ok, string? error)
    {
        var line = Line(tool, ok, error);
        lock (_gate)
        {
            _lines.Add(line);
            if (_lines.Count > Keep) _lines.RemoveRange(0, _lines.Count - Keep);
        }
    }

    public void Clear() { lock (_gate) _lines.Clear(); }

    /// <summary>"- line" per event, or "" when nothing happened.</summary>
    public string Note()
    {
        lock (_gate) return string.Join("\n", _lines.Select(l => "- " + l));
    }

    private static string Line(string tool, bool ok, string? error)
    {
        if (tool == MediaTools.Image.Name) return ok ? "رسمت صورة قبل شوي" : "حاولت ارسم صورة وما زبطت";
        if (tool == MediaTools.Voice.Name) return ok ? "عملت ملف صوتي قبل شوي" : "حاولت اعمل ملف صوتي وما زبط";
        if (tool == "screen.look") return "طلّعت عالشاشة قبل شوي ووصفتها (بعقلي يلي عالجهاز بس: شو كان فيها ما بيوصلك)";   // 24/12: that she looked, never at what
        var (server, name) = ToolTemplates.McpParts(tool);
        var what = server.Length > 0 ? $"أداة {name} من {server}" : $"أداة {name}";
        return ok ? $"استعملت {what}" : error == "tool-error" ? $"استعملت {what} ورجّعت غلط" : $"حاولت استعمل {what} وما زبطت";
    }
}
