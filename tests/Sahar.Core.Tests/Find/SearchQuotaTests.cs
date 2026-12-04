using Sahar.Core.Find;

namespace Sahar.Core.Tests.Find;

/// <summary>0.32.1 (spec §12): no daily count, only two seconds between searches.</summary>
public class SearchQuotaTests
{
    private DateTimeOffset _now = new(2026, 12, 4, 10, 0, 0, TimeSpan.FromHours(3));
    private readonly SearchQuota _q;
    public SearchQuotaTests() => _q = new(() => _now);

    [Fact]
    public void ManySearches_NoDailyEnd()
    {
        for (int i = 0; i < 500; i++)
        {
            Assert.Equal("ok", _q.Take());
            _now = _now.AddSeconds(2);
        }
    }

    [Fact]
    public void Take_TwoWithin2Seconds_IsBusy()
    {
        Assert.Equal("ok", _q.Take());
        _now = _now.AddSeconds(1.5);
        Assert.Equal("busy", _q.Take());
        _now = _now.AddSeconds(0.45);   // a timer of 2 s may fire a moment early
        Assert.Equal("ok", _q.Take());
    }

    [Fact]
    public void ClockBack_IsNotBusyForever()
    {
        Assert.Equal("ok", _q.Take());
        _now = _now.AddHours(-1);
        Assert.Equal("ok", _q.Take());
    }

    [Fact]
    public async Task ManyAtOnce_OneGoes()
    {
        var got = await Task.WhenAll(Enumerable.Range(0, 60).Select(_ => Task.Run(_q.Take)));
        Assert.Equal(1, got.Count(x => x == "ok"));
    }
}
