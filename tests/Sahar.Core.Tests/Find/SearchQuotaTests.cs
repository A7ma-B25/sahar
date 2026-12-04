using System.Text;
using Sahar.Core.Find;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Tests.Find;

/// <summary>0.32.1: at most 60 searches a day, two seconds apart, written down before each one is sent.</summary>
public class SearchQuotaTests
{
    private sealed class MemBox : ISecretBox
    {
        private readonly Dictionary<string, byte[]> _d = [];
        public bool Locked, WriteFails, Damaged;
        public int Writes;
        public byte[]? Read(string name) => Damaged ? null : _d.GetValueOrDefault(name);
        public void Write(string name, ReadOnlySpan<byte> data)
        {
            if (WriteFails) throw new MindStoreException("write");
            Writes++;
            Damaged = false;
            _d[name] = data.ToArray();
        }
        public void Delete(string name) => _d.Remove(name);
        public IReadOnlyList<string> Names() => [.. _d.Keys];
        public bool TryRead(string name, out byte[]? data)
        {
            data = Locked ? null : Read(name);
            return !Locked;
        }
    }

    private readonly MemBox _box = new();
    private DateTimeOffset _now = new(2026, 12, 4, 10, 0, 0, TimeSpan.FromHours(3));
    private readonly SearchQuota _q;
    public SearchQuotaTests() => _q = new(_box, () => _now);

    private void Spend(int n)
    {
        for (int i = 0; i < n; i++)
        {
            Assert.Equal("ok", _q.Take());
            _now = _now.AddSeconds(2);
        }
    }

    [Fact]
    public void Search61_IsRefused_NothingSent()
    {
        Spend(60);
        Assert.Equal("limit", _q.Take());
        Assert.Equal(60, _box.Writes);
    }

    [Fact]
    public void NextLocalDay_Again()
    {
        Spend(60);
        _now = _now.AddDays(1);
        Assert.Equal("ok", _q.Take());
    }

    /// <summary>His day, not UTC's: 23:00Z on the 4th is already the 5th for him; 22:00Z is not a new day in itself.</summary>
    [Fact]
    public void TheDay_IsHis()
    {
        _now = new(2026, 12, 4, 23, 50, 0, TimeSpan.FromHours(3));
        Spend(60);
        _now = new(2026, 12, 5, 0, 1, 0, TimeSpan.FromHours(3));   // 21:01Z, still the 4th in UTC
        Assert.Equal("ok", _q.Take());
        _now = new(2026, 12, 5, 4, 0, 0, TimeSpan.FromHours(3));   // the UTC day changed, his did not
        Spend(59);
        Assert.Equal("limit", _q.Take());
    }

    [Fact]
    public void ClockBack_IsNotANewDay()
    {
        Spend(60);
        _now = _now.AddDays(-1);
        Assert.Equal("limit", _q.Take());
    }

    [Fact]
    public void LockedBox_Busy()
    {
        _box.Locked = true;
        Assert.Equal("busy", _q.Take());
        Assert.Equal(0, _box.Writes);
    }

    [Fact]
    public void UnwritableBox_Busy()
    {
        _box.WriteFails = true;
        Assert.Equal("busy", _q.Take());
        _box.WriteFails = false;
        Spend(60);
        Assert.Equal("limit", _q.Take());
    }

    [Theory]
    [InlineData("{")] [InlineData("null")] [InlineData("[]")] [InlineData("""{"day":"soon","used":0}""")] [InlineData("""{"used":0}""")]
    [InlineData("""{"day":"2026-12-04","used":-5}""")] [InlineData("""{"day":null,"used":0}""")]
    public void Corrupt_IsSpent(string stored)
    {
        _box.Write(SearchQuota.BoxName, Encoding.UTF8.GetBytes(stored));
        Assert.Equal("limit", _q.Take());
    }

    /// <summary>Spent for that day only, even when she restarts every day.</summary>
    [Fact]
    public void Corrupt_TheNextDayIsFresh_AfterARestart()
    {
        _box.Write(SearchQuota.BoxName, "{"u8.ToArray());
        Assert.Equal("limit", _q.Take());
        _now = _now.AddDays(1);
        Assert.Equal("ok", new SearchQuota(_box, () => _now).Take());
    }

    /// <summary>A file that does not decrypt reads as «nothing there» while its name is: not a fresh 60.</summary>
    [Fact]
    public void DamagedFile_IsSpent()
    {
        Spend(1);
        _box.Damaged = true;
        Assert.Equal("limit", _q.Take());
    }

    [Fact]
    public void Restart_Remembers()
    {
        Spend(60);
        Assert.Equal("limit", new SearchQuota(_box, () => _now).Take());
    }

    [Fact]
    public async Task ManyAtOnce_OneGoes()
    {
        var got = await Task.WhenAll(Enumerable.Range(0, 60).Select(_ => Task.Run(_q.Take)));
        Assert.Equal(1, got.Count(x => x == "ok"));
        Assert.Equal(59, got.Count(x => x == "busy"));
    }

    [Fact]
    public void Take_TwoWithin2Seconds_IsBusy()
    {
        Spend(1);
        _now = _now.AddSeconds(-0.5);   // 1.5 s after it
        Assert.Equal("busy", _q.Take());
        Assert.Equal(1, _box.Writes);
        _now = _now.AddSeconds(0.45);   // a timer of 2 s may fire a moment early
        Assert.Equal("ok", _q.Take());
    }

    [Fact]
    public void Forget_EmptiesTheBox()
    {
        Spend(60);
        _q.Forget();
        Assert.Empty(_box.Names());
        Spend(60);
        Assert.Equal("limit", _q.Take());
    }

    [Fact]
    public void NextDay_IsHisNextMidnight() => Assert.Equal(new DateTimeOffset(2026, 12, 5, 0, 0, 0, TimeSpan.FromHours(3)), _q.NextDay());

    [Fact]
    public void TheRealBox_KeepsIt()
    {
        var dir = Directory.CreateTempSubdirectory("sahar-searches-").FullName;
        try
        {
            SecretBox Box() => new(Path.Combine(dir, "jobs"), new TestKeyWrap());
            for (int i = 0; i < 60; i++) Assert.Equal("ok", new SearchQuota(Box(), () => _now).Take());
            Assert.Equal("limit", new SearchQuota(Box(), () => _now).Take());
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
