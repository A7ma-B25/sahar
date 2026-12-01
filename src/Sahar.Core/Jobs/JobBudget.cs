using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.27 the daily Hermes request budget (spec §7, §7.1; lesson 15-13 cost governors). A job reserves <see cref="Reserve"/>
/// requests before it starts and settles the actual count when it ends (<c>min(toolCompleted + 1, 12)</c>), giving the
/// rest back. The day is the UTC date: a new UTC day clears the used count, the open reservations and the quota-hit flag.
/// Persisted in the <c>budget</c> box before each call returns, nothing cached. Never logs.
/// </summary>
public sealed class JobBudget(ISecretBox box, Func<DateTimeOffset> now, Func<int> dailyLimit)
{
    public const int Reserve = 12;
    public const string BoxName = "budget";
    private readonly object _gate = new();

    /// <summary>What is still free today (never negative; follows the setting if it changes).</summary>
    public int Left
    {
        get { lock (_gate) return Math.Max(0, dailyLimit() - Today().Used); }
    }

    public bool QuotaHitToday
    {
        get { lock (_gate) return Today().QuotaHit; }
    }

    /// <summary>Reserves <see cref="Reserve"/> for <paramref name="jobId"/>; false (nothing charged) when fewer are left.
    /// Reserving a job that already holds a reservation is true and charges nothing more.</summary>
    public bool TryReserve(string jobId)
    {
        lock (_gate)
        {
            var s = Today();
            if (s.Open.ContainsKey(jobId)) return true;
            if (Math.Max(0, dailyLimit() - s.Used) < Reserve) return false;
            s.Used += Reserve;
            s.Open[jobId] = Reserve;
            Save(s);
            return true;
        }
    }

    /// <summary>Closes the job's reservation: charges <c>min(toolCompleted + 1, 12)</c>, returns the unused difference.
    /// A job with no open reservation (settled already, never reserved, or reserved on an earlier UTC day) charges nothing
    /// and returns 0.</summary>
    public int Settle(string jobId, int toolCompleted)
    {
        lock (_gate)
        {
            var s = Today();
            if (!s.Open.TryGetValue(jobId, out var reserved)) return 0;
            var actual = Math.Clamp(toolCompleted + 1, 1, Reserve);
            var unused = Math.Max(0, reserved - actual);
            s.Used -= unused;
            s.Open.Remove(jobId);
            Save(s);
            return unused;
        }
    }

    /// <summary>A 429 arrived: the online quota is gone for the rest of the UTC day.</summary>
    public void MarkQuotaHit()
    {
        lock (_gate)
        {
            var s = Today();
            s.QuotaHit = true;
            Save(s);
        }
    }

    private BudgetState Today()
    {
        var day = now().UtcDateTime.ToString("yyyy-MM-dd");
        var s = Load();
        return s is not null && s.Day == day ? s : new BudgetState { Day = day };
    }

    private BudgetState? Load()
    {
        try
        {
            return box.Read(BoxName) is { } bytes ? JsonSerializer.Deserialize(bytes, BudgetJson.Default.BudgetState) : null;
        }
        catch (JsonException) { return null; }
    }

    private void Save(BudgetState s) => box.Write(BoxName, JsonSerializer.SerializeToUtf8Bytes(s, BudgetJson.Default.BudgetState));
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
