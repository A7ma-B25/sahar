namespace Sahar.Core.Expressions;

/// <summary>
/// Her own work states (0.22, for Mark I's agent work): the owner's sheet E2 #26–35, designed for Claude Code's states
/// and built as hers. Nothing drives them yet (Mark I will); the test pipe's <c>work-state</c> and the link's
/// <c>sahar_expression</c> can show them. Claude Code's own activity faces (<c>claude-*</c>) are separate and unchanged.
/// </summary>
public enum WorkState
{
    /// <summary>#26 she is thinking.</summary>
    Thinking,
    /// <summary>#27 she wrote code or a file.</summary>
    Wrote,
    /// <summary>#28 she opened or is reading a file.</summary>
    Reading,
    /// <summary>#29 she is searching the web.</summary>
    Searching,
    /// <summary>#30 she is running a tool or a command.</summary>
    Running,
    /// <summary>#31 a long task: she gets sleepy while she waits.</summary>
    Long,
    /// <summary>#32 she has a question for him / needs his approval.</summary>
    Asking,
    /// <summary>#33 a big task done: proud.</summary>
    Done,
    /// <summary>#34 stopped midway: a little worried.</summary>
    Stopped,
    /// <summary>#35 a new task starts.</summary>
    New,
}

public static class WorkFaces
{
    private static readonly (WorkState State, int Sheet, string Key, string Name)[] Table =
    [
        (WorkState.Thinking, 26, "work-thinking", "بتفكّر"),
        (WorkState.Wrote, 27, "work-wrote", "كتبت كود"),
        (WorkState.Reading, 28, "work-reading", "فتحت ملف"),
        (WorkState.Searching, 29, "work-searching", "عم تبحث بالويب"),
        (WorkState.Running, 30, "work-running", "عم تشغّل أداة"),
        (WorkState.Long, 31, "work-long", "طوّلت كتير"),
        (WorkState.Asking, 32, "work-asking", "عندها سؤال إلك"),
        (WorkState.Done, 33, "work-done", "خلّصت مهمة كبيرة"),
        (WorkState.Stopped, 34, "work-stopped", "وقفت بنص الشغل"),
        (WorkState.New, 35, "work-new", "شغلة جديدة"),
    ];

    /// <summary>The expression key for a work state.</summary>
    public static string For(WorkState s) => Table[(int)s].Key;

    /// <summary>The sheet item (E2 #26–35) a state was drawn from.</summary>
    public static int Sheet(WorkState s) => Table[(int)s].Sheet;

    /// <summary>Her name for the state (Arabic).</summary>
    public static string Name(WorkState s) => Table[(int)s].Name;

    /// <summary>A state by its wire name (thinking, wrote, reading, searching, running, long, asking, done, stopped, new); null otherwise.</summary>
    public static WorkState? Parse(string? wire) =>
        Enum.TryParse<WorkState>(wire, ignoreCase: true, out var s) && Enum.IsDefined(s) && !int.TryParse(wire, out _) ? s : null;

    public static string Wire(WorkState s) => s.ToString().ToLowerInvariant();
}
