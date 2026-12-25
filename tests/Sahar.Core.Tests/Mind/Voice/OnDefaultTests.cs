using Sahar.Core.Mind.Voice;

namespace Sahar.Core.Tests.Mind.Voice;

/// <summary>Review of 0.42.0: headphones went in while she listened. Windows moves the filtered sound to their microphone by itself;
/// the untouched one stayed on the laptop's, so she decided by one microphone and understood the other.</summary>
public sealed class OnDefaultTests
{
    private sealed class Device(string id) : IDisposable
    {
        public string Id => id;
        public volatile bool Closed;
        public void Dispose() => Closed = true;
    }

    private volatile string? _default = "laptop";
    private int _looks, _opened;

    private OnDefault<Device> Follow() => new(() => { Interlocked.Increment(ref _looks); return _default; },
        id => { Interlocked.Increment(ref _opened); return id is null ? null : new Device(id); });

    private static void Until(Func<bool> so) => Assert.True(SpinWait.SpinUntil(so, 5000));

    [Fact]
    public void AnotherDeviceIsTheDefault_ItIsOpened_AndTheOldOneClosed()
    {
        using var on = Follow();
        Until(() => on.Now(0)?.Id == "laptop");
        var old = on.Now(0)!;
        _default = "headphones";
        Assert.Same(old, on.Now(OnDefault<Device>.Every - 1));          // looked at every few seconds only
        Until(() => on.Now(OnDefault<Device>.Every)?.Id == "headphones");
        Assert.True(old.Closed);
    }

    [Fact]
    public void ItGaveAnError_NothingUntilItIsOpenedAgain()
    {
        using var on = Follow();
        Until(() => on.Now(0) is not null);
        var old = on.Now(0)!;
        on.Lost();
        Assert.Null(on.Now(1));
        Until(() => on.Now(OnDefault<Device>.Every) is { } now && now != old);
        Assert.True(old.Closed);
    }

    [Fact]
    public void TheSameDevice_StaysOpen()
    {
        using var on = Follow();
        long ms = 0;
        Until(() => { on.Now(ms += 1000); return Volatile.Read(ref _looks) >= 5; });
        Assert.Equal(1, _opened);
    }

    [Fact]
    public void NoDevice_ThenOne()
    {
        _default = null;
        using var on = Follow();
        Until(() => { on.Now(0); return Volatile.Read(ref _opened) == 1; });
        Assert.Null(on.Now(0));
        _default = "laptop";
        long ms = 0;
        Until(() => on.Now(ms += 1000)?.Id == "laptop");
    }

    [Fact]
    public void ClosedWhileItOpens_WhatOpensIsClosedToo()
    {
        Device? late = null;
        using var go = new ManualResetEventSlim();
        var on = new OnDefault<Device>(() => "laptop", id => { go.Wait(); return late = new Device(id!); });
        on.Now(0);
        on.Dispose();
        go.Set();
        Until(() => late is { Closed: true });
    }
}
