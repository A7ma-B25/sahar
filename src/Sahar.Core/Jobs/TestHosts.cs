namespace Sahar.Core.Jobs;

/// <summary>
/// 0.27 Task 20, CI only: the jarvis UI stage's fake Hermes serves the page it cites itself, at a public-looking name on
/// loopback. <c>SAHAR_TEST_RESOLVE</c> = <c>name[,name…]</c> lists those names; it is read only in test mode
/// (<c>Sahar.Mind --test-mode</c>, <see cref="FromEnvironment"/>) — production never builds one, so the shipped wiring
/// (<c>PageFetcher.CreateHandler(PageFetcher.SystemResolve)</c>) is unchanged. A listed name dials 127.0.0.1 and passes the
/// address guard; nothing else does: every other name, every address literal and every redirect hop is vetted as in
/// production (https only, loopback / private / link-local refused). Only DNS names with a dot are kept (never an address,
/// <c>localhost</c> or <c>*.localhost</c>). The names are never logged.
/// </summary>
public sealed class TestHosts
{
    public const string Variable = "SAHAR_TEST_RESOLVE";

    private readonly HashSet<string> _names;

    private TestHosts(HashSet<string> names) => _names = names;

    /// <summary>How many names are mapped (a count is all a log may say).</summary>
    public int Count => _names.Count;

    /// <summary>The listed names; null when none is usable.</summary>
    public static TestHosts? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var n = Norm(part);
            if (n.Contains('.') && Uri.CheckHostName(n) == UriHostNameType.Dns && n != "localhost" && !n.EndsWith(".localhost", StringComparison.Ordinal))
                names.Add(n);
        }
        return names.Count > 0 ? new TestHosts(names) : null;
    }

    /// <summary>The variable, in test mode only; null in production whatever the environment holds.</summary>
    public static TestHosts? FromEnvironment(bool testMode) => testMode ? Parse(Environment.GetEnvironmentVariable(Variable)) : null;

    /// <summary>This request host is one of the listed names (case and a trailing dot ignored).</summary>
    public bool Maps(string host) => _names.Contains(Norm(host));

    private static string Norm(string host) => host.Trim().TrimEnd('.').ToLowerInvariant();
}
