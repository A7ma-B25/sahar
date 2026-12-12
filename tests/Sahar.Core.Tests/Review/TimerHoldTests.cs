using System.Text.RegularExpressions;

namespace Sahar.Core.Tests.Review;

/// <summary>Audit 2026-12-12: a DispatcherQueueTimer nobody holds may be collected and stop ticking (the timer card froze at 4:55;
/// CI 46249924442 never fell back). Every timer the engine makes is held: a field, a property, or <c>Hold(…)</c>.</summary>
public partial class TimerHoldTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Sahar.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("repo root (Sahar.slnx) not found");
    }

    [GeneratedRegex(@"\bvar \w+ = [\w.]*CreateTimer\(\)")]
    private static partial Regex LocalTimer();

    [Fact]
    public void NoTimerIsALocalNobodyHolds()
    {
        var src = Path.Combine(Root(), "src");
        var loose = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) != "HeldTimers.cs")   // the holder itself
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (f, i, line)))
            .Where(x => LocalTimer().IsMatch(x.line))
            .Select(x => $"{Path.GetRelativePath(src, x.f)}:{x.i + 1}")
            .ToList();
        Assert.True(loose.Count == 0, "timers held by nobody:\n" + string.Join("\n", loose));
    }
}
