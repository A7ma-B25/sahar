using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Jobs;

/// <summary>The clipboard as the copy helper needs it (a seam: the engine's Win32 one, a fake in tests).</summary>
public interface IClipboardText
{
    /// <summary>The text on the clipboard now; null when it holds none or cannot be read.</summary>
    string? Get();
    bool Set(string text);
    bool Clear();
}

/// <summary>0.27 Task 21 (ruling 1): the «انسخ مفتاح الوصلة المحلية» button. He pastes the local relay's key into the local Hermes
/// profile himself, so it must reach him without ever passing the page, a pipe reply, the chat or a log: this puts it straight on
/// the clipboard, from the process that holds the <c>relay</c> box, and clears it 60 s later (once more 2 s on if the clipboard was busy at the mark, and at once when she closes) — only if
/// the clipboard still holds that key (compare, then clear; something else he copied meanwhile is left alone). The answer is a code, never the key.
/// The key lives in this object only until the minute ends.</summary>
public sealed class RelayKeyCopy(ISecretBox box, IClipboardText clipboard, Func<TimeSpan, Action, IDisposable> after)
{
    public static readonly TimeSpan Keep = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(2);

    private readonly object _gate = new();
    private string? _held;
    private IDisposable? _timer;
    private int _generation;   // a timer already queued when he copies again must not end the new minute

    /// <returns><c>ok</c>, <c>locked</c> (the box cannot be read this moment), <c>no-key</c> or <c>no-clipboard</c>.</returns>
    public string Copy()
    {
        string? key;
        try { key = LocalRelay.KeyFrom(box); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or MindStoreException) { return "locked"; }
        if (key is null) return "locked";
        if (key.Length == 0) return "no-key";
        lock (_gate)
        {
            if (!clipboard.Set(key)) return "no-clipboard";
            _timer?.Dispose();
            var generation = ++_generation;
            _held = key;
            _timer = after(Keep, () => Fire(generation, retry: true));
        }
        return "ok";
    }

    private void Fire(int generation, bool retry)
    {
        lock (_gate)
        {
            if (generation != _generation || _held is not { } held) return;
            var now = clipboard.Get();
            if (now is null && retry)
            {
                _timer?.Dispose();
                _timer = after(Retry, () => Fire(generation, retry: false));   // the clipboard was busy at the mark: once more
                return;
            }
            Forget(clear: now == held);
        }
    }

    /// <summary>She is closing: compare, clear if the clipboard still holds our key, and forget it now.</summary>
    public void Expire()
    {
        lock (_gate)
        {
            if (_held is not { } held) return;
            Forget(clear: clipboard.Get() == held);
        }
    }

    private void Forget(bool clear)
    {
        _held = null;
        _generation++;
        _timer?.Dispose();
        _timer = null;
        if (clear) clipboard.Clear();
    }
}
