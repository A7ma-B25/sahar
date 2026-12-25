namespace Sahar.Core.Mind.Voice;

/// <summary>
/// Something opened on one of Windows' default sound devices. The default one changes while she listens (headphones go in)
/// and a device may stop, so every few seconds, away from the microphone's thread, <paramref name="device"/> says which
/// one it is now, and <paramref name="open"/> opens another when it is not the same, or when the open one gave an error
/// (<see cref="Lost"/>). <see cref="Now"/> never waits. For one thread; the time is handed in. Pure.
/// </summary>
public sealed class OnDefault<T>(Func<string?> device, Func<string?, T?> open) : IDisposable where T : class, IDisposable
{
    /// <summary>In milliseconds.</summary>
    public const int Every = 3000;

    private T? _it;
    private string? _id;
    private volatile bool _gone = true;   // what is open counts no more
    private Task<(T? It, string? Id)>? _look;
    private long _next = long.MinValue;

    /// <summary>What is open on the default device; null while it opens and when there is none.</summary>
    public T? Now(long ms)
    {
        if (_look is { IsCompleted: true } done)
        {
            (_look, _next) = (null, ms + Every);
            if (_gone)
            {
                _it?.Dispose();
                (_it, _id) = done.IsCompletedSuccessfully ? done.Result : default;
                _gone = _it is null;
            }
        }
        if (_look is null && ms >= _next) _look = Task.Run(Look);
        return _gone ? null : _it;
    }

    private (T?, string?) Look()
    {
        var id = device();
        if (!_gone && id == _id) return default;
        _gone = true;   // from here on, not the old one
        return (open(id), id);
    }

    /// <summary>It gave an error: nothing until it is opened again.</summary>
    public void Lost() => _gone = true;

    public void Dispose()
    {
        _look?.ContinueWith(t => t.Result.It?.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
        _look = null;
        _it?.Dispose();
        _it = null;
    }
}
