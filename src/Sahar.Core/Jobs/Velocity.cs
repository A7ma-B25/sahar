namespace Sahar.Core.Jobs;

/// <summary>0.27 velocity limit (lesson 15-13): more than 8 <c>tool.started</c> in the last 60 s means stop the job. Single owner (Mind), not thread safe.</summary>
public sealed class Velocity
{
    public const int Max = 8;
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(60);
    private readonly Queue<DateTimeOffset> _at = new();

    /// <summary>Records one start; true when this makes more than <see cref="Max"/> inside the last 60 s.</summary>
    public bool Add(DateTimeOffset at)
    {
        _at.Enqueue(at);
        while (_at.Count > 0 && at - _at.Peek() >= Window) _at.Dequeue();
        return _at.Count > Max;
    }
}
