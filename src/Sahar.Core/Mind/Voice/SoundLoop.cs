namespace Sahar.Core.Mind.Voice;

/// <summary>
/// The microphone's own thread: <paramref name="work"/> goes on until it is told to stop, and then <paramref name="close"/> puts
/// everything it used away, once and on this same thread, so nothing is taken from under it. <see cref="Stop"/> may come from
/// inside the work itself (the sound she is given sends her to rest) or from someone the work is waiting for. Pure.
/// </summary>
public sealed class SoundLoop
{
    private readonly Thread _thread;
    private volatile bool _on = true;

    public SoundLoop(Action<SoundLoop> work, Action close)
    {
        _thread = new Thread(() => { try { work(this); } finally { close(); } }) { IsBackground = true, Name = "Sahar mic" };
        _thread.Start();
    }

    public bool On => _on;

    /// <summary>The work ends at its next look at <see cref="On"/>; from another thread this waits for it, a second at most.</summary>
    public void Stop()
    {
        _on = false;
        if (Thread.CurrentThread != _thread) _thread.Join(1000);
    }
}
