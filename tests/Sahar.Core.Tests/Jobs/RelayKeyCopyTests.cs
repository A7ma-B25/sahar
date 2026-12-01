using Sahar.Core.Jobs;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.27 Task 21 (ruling 1): «انسخ مفتاح الوصلة المحلية» — the relay key goes to the clipboard from the process that owns
/// the box, is cleared after 60 s only if the clipboard still holds it, and its reply is a code (never the key).</summary>
public sealed class RelayKeyCopyTests
{
    private sealed class Box : ISecretBox
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public bool Locked;
        public byte[]? Read(string name) => Files.GetValueOrDefault(name);
        public void Write(string name, ReadOnlySpan<byte> data) => Files[name] = data.ToArray();
        public void Delete(string name) => Files.Remove(name);
        public bool TryRead(string name, out byte[]? data) { data = Locked ? null : Read(name); return !Locked; }
    }

    private sealed class Clip : IClipboardText
    {
        public string? Text;
        public bool Fails;
        public int Clears;
        public bool Unreadable;
        public string? Get() => Unreadable ? null : Text;
        public bool Set(string text) { if (Fails) return false; Text = text; return true; }
        public bool Clear() { Clears++; Text = null; return true; }
    }

    private sealed class Timers
    {
        public readonly List<(TimeSpan After, Action Run, bool Disposed)> Made = [];
        public IDisposable After(TimeSpan d, Action a) { Made.Add((d, a, false)); return new Cancel(this, Made.Count - 1); }
        private sealed class Cancel(Timers t, int i) : IDisposable { public void Dispose() => t.Made[i] = t.Made[i] with { Disposed = true }; }
    }

    private static (RelayKeyCopy Copy, Box Box, Clip Clip, Timers Timers) Make()
    {
        var (box, clip, timers) = (new Box(), new Clip(), new Timers());
        return (new RelayKeyCopy(box, clip, timers.After), box, clip, timers);
    }

    [Fact]
    public void Copy_PutsTheKeyOnTheClipboard_AndSchedulesTheClearIn60Seconds()
    {
        var (copy, box, clip, timers) = Make();
        box.Write(LocalRelay.BoxName, "THE-RELAY-KEY"u8);
        Assert.Equal("ok", copy.Copy());
        Assert.Equal("THE-RELAY-KEY", clip.Text);
        Assert.Equal(TimeSpan.FromSeconds(60), timers.Made.Single().After);
    }

    [Fact]
    public void Copy_NoKeyYet_MakesOneLikeTheRelayDoes()
    {
        var (copy, box, clip, _) = Make();
        Assert.Equal("ok", copy.Copy());
        Assert.False(string.IsNullOrEmpty(clip.Text));
        Assert.Equal(clip.Text, System.Text.Encoding.UTF8.GetString(box.Files[LocalRelay.BoxName]));
    }

    [Fact]
    public void Copy_LockedBox_SaysLocked_AndTouchesNothing()
    {
        var (copy, box, clip, timers) = Make();
        box.Locked = true;
        Assert.Equal("locked", copy.Copy());
        Assert.Null(clip.Text);
        Assert.Empty(timers.Made);
    }

    [Fact]
    public void Copy_ClipboardRefuses_SaysNoClipboard_NoTimer()
    {
        var (copy, box, clip, timers) = Make();
        box.Write(LocalRelay.BoxName, "K"u8);
        clip.Fails = true;
        Assert.Equal("no-clipboard", copy.Copy());
        Assert.Empty(timers.Made);
    }

    [Fact]
    public void Expiry_ClearsWhenTheClipboardStillHoldsTheKey()
    {
        var (copy, box, clip, timers) = Make();
        box.Write(LocalRelay.BoxName, "K1"u8);
        copy.Copy();
        timers.Made[0].Run();
        Assert.Null(clip.Text);
        Assert.Equal(1, clip.Clears);
    }

    [Fact]
    public void Expiry_LeavesSomethingElseHeCopied()
    {
        var (copy, box, clip, timers) = Make();
        box.Write(LocalRelay.BoxName, "K1"u8);
        copy.Copy();
        clip.Text = "his own text";
        timers.Made[0].Run();
        Assert.Equal("his own text", clip.Text);
        Assert.Equal(0, clip.Clears);
    }

    [Fact]
    public void CopyingAgain_RestartsTheMinute_AndTheOldTimerDoesNothing()
    {
        var (copy, box, clip, timers) = Make();
        box.Write(LocalRelay.BoxName, "K1"u8);
        copy.Copy();
        copy.Copy();
        Assert.True(timers.Made[0].Disposed);
        Assert.Equal(2, timers.Made.Count);
        timers.Made[0].Run();   // the old callback fires anyway (a timer already queued): it must not clear the new minute early
        Assert.Equal("K1", clip.Text);
        Assert.Equal(0, clip.Clears);
        timers.Made[1].Run();
        Assert.Null(clip.Text);
    }

    [Fact]
    public void Expiry_ClipboardBusyAtTheMark_RetriesOnce()
    {
        var (copy, box, clip, timers) = Make();
        box.Write(LocalRelay.BoxName, "K1"u8);
        copy.Copy();
        clip.Unreadable = true;
        timers.Made[0].Run();
        Assert.Equal(2, timers.Made.Count);
        Assert.Equal(TimeSpan.FromSeconds(2), timers.Made[1].After);
        clip.Unreadable = false;
        timers.Made[1].Run();
        Assert.Null(clip.Text);
        timers.Made[1].Run();   // and only once
        Assert.Equal(2, timers.Made.Count);
    }

    [Fact]
    public void Shutdown_ClearsAtOnce_IfStillHeld()
    {
        var (copy, box, clip, _) = Make();
        box.Write(LocalRelay.BoxName, "K1"u8);
        copy.Copy();
        copy.Expire();
        Assert.Null(clip.Text);
    }

    [Fact]
    public void Expiry_ForgetsTheKeyInMemory()
    {
        var (copy, box, clip, timers) = Make();
        box.Write(LocalRelay.BoxName, "K1"u8);
        copy.Copy();
        timers.Made[0].Run();
        clip.Text = "K1";   // pasted back by hand later: it is no longer ours to clear
        timers.Made[0].Run();
        Assert.Equal("K1", clip.Text);
    }
}
