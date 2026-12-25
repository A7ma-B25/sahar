namespace Sahar.Core.Mind.Eyes;

/// <summary>
/// His brain has no eyes (Qwen): the one that sees sits in for a look he asked for, then his brain comes back by itself. Never two
/// loaded, never under other work; a line he writes meanwhile waits only while they change places and is answered by the one who sits.
/// Pure: the host gives the acts.
/// </summary>
/// <param name="busy">Why nobody may be moved now (a code for <see cref="EyesWords.Failed"/>), or null. Its argument is who asks: his
/// own work does not count.</param>
/// <param name="sit">Ends what runs or loads now and names who loads next: a model's id, or null for his choice.</param>
/// <param name="back">His choice sits again (in the background: nobody waits for it); true = and loads now, false = <see cref="Asleep"/>.</param>
public sealed class EyeSwap(Func<string?, string?> busy, Func<string?, Task> sit, Func<bool, Task> back, CancellationToken quit)
{
    private readonly SemaphoreSlim _door = new(1, 1);
    private volatile string? _sits;
    private volatile bool _asleep;

    // ponytail: it looks every half second whether everybody is done; an event per kind of work if that ever costs something.
    public TimeSpan Every { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>From the moment his brain leaves until it may load again.</summary>
    public bool Active => _sits is not null;

    /// <summary>He hid her (the engine's «unload»), during this look or before it: his brain takes its place back, but his first line loads
    /// it. Only a «warm» takes it back: a look is no word that he wants her brain in memory.</summary>
    public bool Asleep { get => _asleep; set => _asleep = value; }

    /// <summary>His line, before it looks for a brain: waits while they change places. It must already count as busy: then either the
    /// look sees it and gives up, or it waits here.</summary>
    public async Task PassAsync(CancellationToken ct)
    {
        await _door.WaitAsync(ct);
        _door.Release();
    }

    /// <summary>Null: <paramref name="model"/> loads next, and stays until <paramref name="asker"/> and everybody else is done.
    /// Otherwise why not, and nothing was touched.</summary>
    public async Task<string?> OpenAsync(string model, string asker, CancellationToken ct)
    {
        await _door.WaitAsync(ct);
        try
        {
            if (_sits == model) return null;
            if (busy(asker) is { } why) return why;
            _sits = model;
            _ = Task.Run(ReturnAsync, CancellationToken.None);   // first: however the look ends, his brain comes back
            await sit(model);
            return null;
        }
        finally { _door.Release(); }
    }

    private async Task ReturnAsync()
    {
        try
        {
            while (Active)
            {
                await Task.Delay(Every, quit);
                await _door.WaitAsync(quit);
                try
                {
                    if (busy(null) is not null) continue;
                    try { await sit(null); }
                    finally { _sits = null; }   // whatever happens, his next line loads his choice
                }
                finally { _door.Release(); }
            }
            await back(!_asleep);
        }
        catch (OperationCanceledException) { }   // her brain's process is closing
    }
}
