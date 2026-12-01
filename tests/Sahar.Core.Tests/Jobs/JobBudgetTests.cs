using Sahar.Core.Jobs;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.27 Task 11 (spec §7, §7.1; lesson 15-13): daily budget, velocity limit, brain chooser.</summary>
public sealed class JobBudgetTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-budget-").FullName;
    private DateTimeOffset _now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
    private int _limit = 25;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private SecretBox Box() => new(Path.Combine(_dir, DataEraser.JobsFolder), new TestKeyWrap());
    private JobBudget Budget() => new(Box(), () => _now, () => _limit);

    [Fact]
    public void UsedToday_FollowsTheReservations_AndSettles()
    {
        var b = Budget();
        Assert.Equal(0, b.UsedToday);
        Assert.True(b.TryReserve("a"));
        Assert.Equal(12, b.UsedToday);
        b.Settle("a", 2);
        Assert.Equal(3, b.UsedToday);
        _now = _now.AddDays(1);
        Assert.Equal(0, b.UsedToday);
    }

    [Fact]
    public void Reserve_Refused_WhenLeftBelow12()
    {
        _limit = 25;
        var b = Budget();
        Assert.True(b.TryReserve("a"));
        Assert.True(b.TryReserve("b"));
        Assert.Equal(1, b.Left);
        Assert.False(b.TryReserve("c"));
        Assert.Equal(1, b.Left);
    }

    [Fact]
    public void Reserve_SameJobTwice_ChargesOnce()
    {
        var b = Budget();
        Assert.True(b.TryReserve("a"));
        Assert.True(b.TryReserve("a"));
        Assert.Equal(13, b.Left);
    }

    [Fact]
    public void Settle_ReturnsUnused()
    {
        var b = Budget();
        b.TryReserve("a");
        Assert.Equal(12 - 4, b.Settle("a", 3));   // actual = 3 + 1
        Assert.Equal(25 - 4, b.Left);
        b.TryReserve("b");
        Assert.Equal(0, b.Settle("b", 40));        // capped at 12
    }

    [Fact]
    public void Settle_Twice_ChargesOnce()
    {
        var b = Budget();
        b.TryReserve("a");
        Assert.Equal(8, b.Settle("a", 3));
        Assert.Equal(0, b.Settle("a", 3));
        Assert.Equal(0, b.Settle("a", 0));
        Assert.Equal(21, b.Left);
        Assert.Equal(0, b.Settle("never-reserved", 2));
        Assert.Equal(21, b.Left);
    }

    [Fact]
    public void NewUtcDay_Resets()
    {
        _now = new(2026, 12, 2, 23, 59, 0, TimeSpan.Zero);
        var b = Budget();
        b.TryReserve("a");
        b.MarkQuotaHit();
        Assert.True(b.QuotaHitToday);
        Assert.Equal(13, b.Left);

        _now = new(2026, 12, 3, 0, 1, 0, TimeSpan.Zero);
        Assert.False(b.QuotaHitToday);
        Assert.Equal(25, b.Left);
        Assert.Equal(0, b.Settle("a", 0));          // yesterday's reservation never refunds into today
        Assert.Equal(25, b.Left);
    }

    [Fact]
    public void Day_IsUtc_NotLocalOffset()
    {
        _now = new(2026, 12, 3, 0, 30, 0, TimeSpan.FromHours(3));     // 21:30Z on the 2nd (local date: the 3rd)
        var b = Budget();
        b.TryReserve("a");
        _now = new(2026, 12, 2, 23, 30, 0, TimeSpan.FromHours(-5));   // 04:30Z on the 3rd (local date: the 2nd): a new UTC day
        Assert.Equal(25, b.Left);
    }

    [Fact]
    public void State_SurvivesRestart()
    {
        Budget().TryReserve("a");
        Budget().MarkQuotaHit();
        var again = Budget();
        Assert.Equal(13, again.Left);
        Assert.True(again.QuotaHitToday);
        Assert.Equal(8, again.Settle("a", 3));
    }

    [Fact]
    public void Left_FollowsTheSetting_AndNeverNegative()
    {
        var b = Budget();
        b.TryReserve("a");
        _limit = 5;
        Assert.Equal(0, b.Left);
    }

    [Fact]
    public void Velocity_NinthInMinute_Trips()
    {
        var v = new Velocity();
        var t = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < 8; i++) Assert.False(v.Add(t.AddSeconds(i * 5)));
        Assert.True(v.Add(t.AddSeconds(45)));
    }

    [Fact]
    public void Velocity_SpreadOut_NeverTrips()
    {
        var v = new Velocity();
        var t = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < 40; i++) Assert.False(v.Add(t.AddSeconds(i * 10)));
    }
}

/// <summary>Review round 1: a locked or unwritable box fails closed and loses nothing.</summary>
public sealed class JobBudgetLockTests
{
    private sealed class FlakyBox : ISecretBox
    {
        private readonly Dictionary<string, byte[]> _d = [];
        public bool Locked, WriteFails, PlainIo;
        public byte[]? Read(string name) => _d.GetValueOrDefault(name);
        public void Write(string name, ReadOnlySpan<byte> data)
        {
            if (PlainIo) throw new IOException("disk full");
            if (WriteFails) throw new MindStoreException("write");
            _d[name] = data.ToArray();
        }
        public void Delete(string name) => _d.Remove(name);
        public IReadOnlyList<string> Names() => [.. _d.Keys];
        public bool TryRead(string name, out byte[]? data)
        {
            if (PlainIo) throw new UnauthorizedAccessException();
            data = Locked ? null : Read(name);
            return !Locked;
        }
        public void Set(string name, byte[] b) => _d[name] = b;
    }

    private readonly FlakyBox _box = new();
    private DateTimeOffset _now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
    private JobBudget Budget() => new(_box, () => _now, () => 25);

    [Fact]
    public void Locked_FailsClosed_AndNothingIsLost()
    {
        var b = Budget();
        Assert.True(b.TryReserve("a"));
        b.MarkQuotaHit();
        _box.Locked = true;
        Assert.Equal(0, b.Left);
        Assert.False(b.TryReserve("b"));
        Assert.True(b.QuotaHitToday);
        _box.Locked = false;
        Assert.Equal(13, b.Left);
        Assert.True(b.QuotaHitToday);
        Assert.Equal(8, b.Settle("a", 3));
        Assert.Equal(21, Budget().Left);
    }

    [Fact]
    public void QuotaHit_DuringLock_IsAppliedAfter()
    {
        var b = Budget();
        _box.Locked = true;
        b.MarkQuotaHit();
        _box.Locked = false;
        Assert.True(b.QuotaHitToday);
        Assert.True(Budget().QuotaHitToday);   // and it was written, so a fresh instance sees it too
        Assert.Equal(25, Budget().Left);
    }

    [Fact]
    public void Settle_DuringLock_ReturnsKnownDifference_AndAppliesLater()
    {
        var b = Budget();
        b.TryReserve("a");
        _box.Locked = true;
        Assert.Equal(8, b.Settle("a", 3));
        Assert.Equal(0, Budget().Settle("a", 3));   // a fresh instance never saw it: 0
        _box.Locked = false;
        Assert.Equal(21, b.Left);
        Assert.Equal(0, b.Settle("a", 3));
    }

    [Fact]
    public void WriteFailure_Reserve_IsRefused_Settle_StaysPending()
    {
        var b = Budget();
        Assert.True(b.TryReserve("a"));
        _box.WriteFails = true;
        Assert.False(b.TryReserve("b"));
        Assert.Equal(8, b.Settle("a", 3));
        b.MarkQuotaHit();
        _box.WriteFails = false;
        Assert.Equal(21, b.Left);
        Assert.True(b.QuotaHitToday);
        Assert.Equal(21, Budget().Left);
    }

    [Fact]
    public void CorruptRecord_SpentToday_FreshTomorrow()
    {
        _box.Set(JobBudget.BoxName, "{ nope"u8.ToArray());
        var b = Budget();
        Assert.Equal(0, b.Left);
        Assert.False(b.TryReserve("a"));
        _box.Set(JobBudget.BoxName, "null"u8.ToArray());   // still corrupt, still the same day: nothing is written, still spent
        Assert.Equal(0, b.Left);
        Assert.False(b.TryReserve("a"));
        Assert.Equal("null", System.Text.Encoding.UTF8.GetString(_box.Read(JobBudget.BoxName)!));

        _now = _now.AddDays(1);
        Assert.Equal(25, b.Left);
        Assert.True(b.TryReserve("a"));
        Assert.Equal(13, Budget().Left);   // the corrupt record was overwritten and a fresh instance reads it
    }

    [Fact]
    public void StoredDayLaterThanToday_StaysCurrent()
    {
        var b = Budget();
        b.TryReserve("a");
        _now = _now.AddHours(-30);   // the clock moved back a day
        Assert.Equal(13, b.Left);
    }

    [Fact]
    public void PlainIoErrors_AreContained()
    {
        var b = Budget();
        Assert.True(b.TryReserve("a"));
        _box.PlainIo = true;
        Assert.False(b.TryReserve("b"));
        Assert.Equal(0, b.Left);
        Assert.True(b.QuotaHitToday);
        Assert.Equal(8, b.Settle("a", 3));
        b.MarkQuotaHit();
        _box.PlainIo = false;
        Assert.Equal(21, b.Left);
        Assert.True(b.QuotaHitToday);
    }

    [Fact]
    public void ReusedJobId_IsNotSettledTwice()
    {
        var b = Budget();
        b.TryReserve("a");
        _box.WriteFails = true;
        Assert.Equal(8, b.Settle("a", 3));      // pending, not written
        _box.WriteFails = false;
        Assert.True(b.TryReserve("a"));          // the pending settle is folded in and saved with the new reservation
        Assert.Equal(9, b.Left);                 // 4 + 12 used, not settled again
    }

    [Fact]
    public void ClockBack_PendingQuotaHit_LandsOnStoredDay()
    {
        var b = Budget();
        b.TryReserve("a");
        _now = _now.AddHours(-30);               // stored day is now later than today
        _box.WriteFails = true;
        b.MarkQuotaHit();
        _box.WriteFails = false;
        Assert.True(b.QuotaHitToday);
        Assert.True(Budget().QuotaHitToday);
    }
}
