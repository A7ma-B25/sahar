namespace Sahar.Core.Expressions;

/// <summary>
/// 0.23 «عقلها الظاهر» (spec §7): which of her work faces a turn shows. A turn starts thinking; each call shows what it
/// does (searching the web, reading his files, writing, running a tool); a question for him shows asking; a long turn
/// (over <see cref="LongAfter"/>) gets sleepy; the end shows done when a real action of his request worked, stopped when
/// one failed or he said no, and nothing (her own face) for words only. Pure: the engine shows the key it returns.
/// </summary>
public sealed class WorkFlow
{
    public static readonly TimeSpan LongAfter = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan EndShown = TimeSpan.FromSeconds(2.5);

    private DateTimeOffset _started;
    private bool _acted, _failed, _active;

    public WorkState? Now { get; private set; }

    public WorkState Start(DateTimeOffset at)
    {
        _started = at;
        _acted = _failed = false;
        _active = true;
        return (Now = WorkState.Thinking).Value;
    }

    /// <summary>A call starts (the hand's own face, or running for any other tool).</summary>
    public WorkState Call(string tool) => (Now = Sahar.Core.Mind.Hands.HandsCatalog.IsHand(tool) ? Sahar.Core.Mind.Hands.HandsCatalog.Face(tool) : WorkState.Running).Value;

    public WorkState Ask() => (Now = WorkState.Asking).Value;

    /// <summary>A call ended: back to thinking while the turn goes on.</summary>
    public WorkState? Ran(bool ok, bool readOnly, bool declined)
    {
        if (!readOnly && ok) _acted = true;
        if (!ok) _failed = true;
        return _active ? Now = WorkState.Thinking : null;
    }

    /// <summary>Every second while the turn runs: thinking turns into the long face after a while.</summary>
    public WorkState? Tick(DateTimeOffset at) => _active && Now == WorkState.Thinking && at - _started > LongAfter ? Now = WorkState.Long : null;

    /// <summary>The turn ended (said, error, cancelled): done, stopped, or null (her own face back).</summary>
    public WorkState? End(bool cancelled = false)
    {
        _active = false;
        Now = cancelled || _failed ? WorkState.Stopped : _acted ? WorkState.Done : null;
        return Now;
    }
}
