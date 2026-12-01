namespace Sahar.Core.Jobs;

/// <summary>Stops a job whose agent repeats the same tool call: 5 identical consecutive calls trip it (spec §10, lesson 15-14).</summary>
public sealed class LoopBreaker
{
    public const int Limit = 5;
    private string? _last;
    private int _count;

    /// <summary>Records one tool start; true when this is the 5th (or later) identical consecutive call.</summary>
    public bool Add(string tool, string argsDigest)
    {
        var key = tool + "\n" + argsDigest;
        _count = key == _last ? _count + 1 : 1;
        _last = key;
        return _count >= Limit;
    }
}
