namespace Sahar.Core.Mind.Runtime;

/// <summary>1ج: her brain stays off while the settings app moves her big files or erases everything: until it says it is done,
/// its process is gone, or the time is up.</summary>
public sealed class MindHold
{
    private int _pid;
    private DateTimeOffset _until = DateTimeOffset.MinValue;

    public void Take(DateTimeOffset now, int pid, TimeSpan limit) => (_pid, _until) = (pid, now + limit);
    public void Release() => _until = DateTimeOffset.MinValue;

    /// <param name="alive">Is the process that asked still there?</param>
    public bool On(DateTimeOffset now, Func<int, bool> alive) => now < _until && alive(_pid);
}
