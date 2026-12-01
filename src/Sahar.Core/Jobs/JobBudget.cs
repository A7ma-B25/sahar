using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.27 the daily Hermes request budget (spec §7, §7.1; lesson 15-13 cost governors). A job reserves <see cref="Reserve"/>
/// requests before it starts and settles the actual count when it ends (<c>min(toolCompleted + 1, 12)</c>), giving the
/// rest back. The day is the UTC date: a new UTC day clears the used count, the open reservations and the quota-hit flag.
/// Persisted in the <c>budget</c> box; a locked or unwritable box fails closed, a corrupt record counts as the day spent and keeps intents pending (see <see cref="Settle"/>).
/// Single owner (Mind): not safe across threads of different instances or across processes. Never logs.
/// </summary>
public sealed class JobBudget(ISecretBox box, Func<DateTimeOffset> now, Func<int> dailyLimit)
{
    public const int Reserve = 12;
    public const string BoxName = "budget";
    private readonly object _gate = new();

    // Intents that could not be written (box locked or unwritable) wait here and are applied on the next good read.
    private readonly Dictionary<string, int> _pendingSettles = [];
    private string? _pendingHitDay;
    private readonly HashSet<string> _applied = [];   // the pending settles folded into the state Sync last returned
    private string? _corruptDay;   // the UTC day a corrupt record was first found (spent until the next day)
    private Dictionary<string, int> _lastOpen = [];   // the open reservations as last read or written (to answer Settle during a lock)

    /// <summary>What is still free today (never negative; follows the setting if it changes). 0 while the box cannot be
    /// read: the budget fails closed, never open.</summary>
    public int Left
    {
        get
        {
            lock (_gate)
            {
                if (!Sync(out var s)) return 0;
                return Math.Max(0, dailyLimit() - s.Used);
            }
        }
    }

    /// <summary>What today's requests used so far (reservations count until settled); null while the box cannot be read, so the page
    /// says nothing rather than a wrong number. A corrupt record counts as the day spent, never more than the limit.</summary>
    public int? UsedToday
    {
        get
        {
            lock (_gate) return Sync(out var s) ? Math.Min(s.Used, Math.Max(0, dailyLimit())) : null;
        }
    }

    /// <summary>True after a 429 today. Also true while the box cannot be read (fail closed) or while a 429 is waiting to be written.</summary>
    public bool QuotaHitToday
    {
        get
        {
            lock (_gate) return !Sync(out var s) || s.QuotaHit;
        }
    }

    /// <summary>Reserves <see cref="Reserve"/> for <paramref name="jobId"/>; false (nothing charged) when fewer are left, when the
    /// box cannot be read, or when the reservation could not be written. Reserving a job that already holds a reservation is true
    /// and charges nothing more.</summary>
    public bool TryReserve(string jobId)
    {
        lock (_gate)
        {
            if (!Sync(out var s)) return false;
            if (s.Open.ContainsKey(jobId)) return true;
            if (Math.Max(0, dailyLimit() - s.Used) < Reserve) return false;
            s.Used += Reserve;
            s.Open[jobId] = Reserve;
            return TrySave(s);
        }
    }

    /// <summary>Closes the job's reservation: charges <c>min(toolCompleted + 1, 12)</c>, returns the unused difference.
    /// A job with no open reservation (settled already, never reserved, or reserved on an earlier UTC day) charges nothing
    /// and returns 0. While the box is locked or unwritable the settle waits in memory and is applied on the next good read;
    /// the return value is then computed from the reservation last seen in memory, or 0 if this instance never saw one.</summary>
    public int Settle(string jobId, int toolCompleted)
    {
        lock (_gate)
        {
            var open = Sync(out var s) ? s.Open : _lastOpen;
            if (!open.TryGetValue(jobId, out var reserved)) return 0;
            var unused = Math.Max(0, reserved - Math.Clamp(toolCompleted + 1, 1, Reserve));
            _pendingSettles[jobId] = toolCompleted;
            Sync(out _);
            return unused;
        }
    }

    /// <summary>A 429 arrived: the online quota is gone for the rest of the UTC day (held in memory until it is written).</summary>
    public void MarkQuotaHit()
    {
        lock (_gate)
        {
            _pendingHitDay = DayNow();
            Sync(out _);
        }
    }

    private string DayNow() => now().UtcDateTime.ToString("yyyy-MM-dd");

    /// <summary>Reads today's state (an empty box or an earlier stored day is an empty day; a stored day later than today, the clock
    /// having moved back, stays current), applies the waiting intents and tries to write the result. False when the state is
    /// unknown (box locked, unreadable or corrupt): then nothing is written.</summary>
    private bool Sync(out BudgetState s)
    {
        var day = DayNow();
        s = new BudgetState { Day = day };
        byte[]? bytes;
        try
        {
            if (!box.TryRead(BoxName, out bytes)) return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }

        if (bytes is not null)
        {
            BudgetState? stored = null;
            try { stored = JsonSerializer.Deserialize(bytes, BudgetJson.Default.BudgetState); }
            catch (JsonException) { }
            if (stored?.Open is null)
            {
                // A corrupt record is not a lock: it counts as "today fully used" (no online request), and the first
                // UTC day after the one it was found on overwrites it with a fresh state. Nothing is written before that.
                _corruptDay ??= day;
                if (_corruptDay == day) { s = new BudgetState { Day = day, Used = int.MaxValue / 2 }; return true; }
                if (!TrySave(s)) return false;
                _corruptDay = null;
            }
            else
            {
                _corruptDay = null;
                if (string.CompareOrdinal(stored.Day, day) >= 0) s = stored;
            }
        }

        var changed = false;
        _applied.Clear();
        foreach (var (id, done) in _pendingSettles)
        {
            if (!s.Open.TryGetValue(id, out var reserved)) continue;
            s.Used -= Math.Max(0, reserved - Math.Clamp(done + 1, 1, Reserve));
            s.Open.Remove(id);
            _applied.Add(id);
            changed = true;
        }
        // a 429 noted before the clock moved back lands on the stored (later) day too, not dropped
        if ((_pendingHitDay == s.Day || (_pendingHitDay == day && string.CompareOrdinal(s.Day, day) > 0)) && !s.QuotaHit) { s.QuotaHit = true; changed = true; }

        _lastOpen = new Dictionary<string, int>(s.Open);
        if (changed && !TrySave(s)) return true;   // still pending (applying again later is harmless); today's view already has them
        _pendingSettles.Clear();
        _pendingHitDay = null;
        return true;
    }

    private bool TrySave(BudgetState s)
    {
        try
        {
            box.Write(BoxName, JsonSerializer.SerializeToUtf8Bytes(s, BudgetJson.Default.BudgetState));
            _lastOpen = new Dictionary<string, int>(s.Open);
            foreach (var id in _applied) _pendingSettles.Remove(id);   // saved with its settle: a reused job id is not settled twice
            _applied.Clear();
            if (s.QuotaHit) _pendingHitDay = null;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}

internal sealed class BudgetState
{
    public string Day { get; set; } = "";
    public int Used { get; set; }
    public bool QuotaHit { get; set; }
    public Dictionary<string, int> Open { get; set; } = [];
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = false)]
[JsonSerializable(typeof(BudgetState))]
internal sealed partial class BudgetJson : JsonSerializerContext;
