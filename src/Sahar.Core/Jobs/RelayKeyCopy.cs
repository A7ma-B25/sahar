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
/// the clipboard, from the process that holds the <c>relay</c> box, and clears it 60 s later — only if the clipboard still holds
/// that key (compare, then clear; something else he copied meanwhile is left alone). The answer is a code, never the key.
/// The key lives in this object only until the minute ends.</summary>
public sealed class RelayKeyCopy(ISecretBox box, IClipboardText clipboard, Func<TimeSpan, Action, IDisposable> after)
{
    public static readonly TimeSpan Keep = TimeSpan.FromSeconds(60);

    private readonly object _gate = new();
    private string? _held;
    private IDisposable? _timer;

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
            _held = key;
            _timer = after(Keep, Expire);
        }
        return "ok";
    }

    /// <summary>The minute ended (or she is closing): clear the clipboard if it still holds our key, then forget the key.</summary>
    public void Expire()
    {
        lock (_gate)
        {
            var held = _held;
            _held = null;
            _timer?.Dispose();
            _timer = null;
            if (held is not null && clipboard.Get() == held) clipboard.Clear();
        }
    }
}
