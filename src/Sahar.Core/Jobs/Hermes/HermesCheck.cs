namespace Sahar.Core.Jobs.Hermes;

/// <summary>
/// Final fix wave I2: the fixed check of one profile (spec §6, by code the agent cannot edit) — <c>GET /health</c>, then the
/// profile's capabilities (the documented run features), then its toolsets (⊆ {web_search, web_extract}, non-empty). The job
/// runner runs the same three before a job; this one is for «افحص هلق» and after a key is saved. Returns one code: <c>ok</c>,
/// <c>down</c>, <c>key-bad</c>, <c>missing-profile</c>, <c>no-runs</c>, <c>tools-extra</c>, <c>tools-empty</c>, or another of our own
/// short codes (<c>http-500</c>, <c>quota</c>, <c>bad-output</c>) — never a word Hermes wrote.
/// </summary>
public static class HermesCheck
{
    public static async Task<string> RunAsync(IHermes h, CancellationToken ct)
    {
        try
        {
            if (await h.HealthAsync(ct) is not "ok" and var health) return health;
            if (!await h.RunsSupportedAsync(ct)) return "no-runs";
            return ToolsetInvariant.Problem(await h.ToolsAsync(ct)) is { } problem ? "tools-" + problem : "ok";
        }
        catch (HermesException e) { return e.Code; }
    }
}

/// <summary>Final fix wave I2: the last fixed check's code per profile (spec §11 «حالة آخر فحص»; §18 ج needs ✔ for both) —
/// written by the job runner before a job and by «افحص هلق»; null before that profile was checked. Codes only.</summary>
public sealed class HermesChecks
{
    private readonly string?[] _codes = new string?[2];

    public string? Get(JobBrain brain) => Volatile.Read(ref _codes[(int)brain]);

    public void Set(JobBrain brain, string code) => Volatile.Write(ref _codes[(int)brain], code);
}
