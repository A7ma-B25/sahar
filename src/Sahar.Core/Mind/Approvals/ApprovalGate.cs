namespace Sahar.Core.Mind.Approvals;

/// <summary>2ب (spec §8.4): who may answer from «الصندوق». The pipe is open to every process of his; an answer is taken only
/// from her own settings app (its exe, by the pipe client's process), with that very process's window in front, no
/// Claude-door turn running, and the one-time token its last list got. The UI stage (test mode) drives the pipe from its own
/// process with no settings window in front: there the caller and front checks are skipped; the link and token checks stay.</summary>
public static class ApprovalGate
{
    /// <summary>Null when the answer is taken; else front | caller | link | token. The token is asked last, so a refused call
    /// never uses it up.</summary>
    public static string? Why(string? clientPath, string settingsPath, uint clientPid, uint frontPid, bool test, bool linkRunning, Func<bool> tokenOk) =>
        !test && (clientPid == 0 || !Same(clientPath, settingsPath)) ? "caller"
        : !test && frontPid != clientPid ? "front"
        : linkRunning ? "link"
        : !tokenOk() ? "token"
        : null;

    /// <summary>The list carries answer tokens only for her settings app (anyone else sees the list with none).</summary>
    public static bool GetsTokens(string? clientPath, string settingsPath, bool test) => test || Same(clientPath, settingsPath);

    private static bool Same(string? clientPath, string settingsPath) =>
        clientPath is { Length: > 0 } && string.Equals(clientPath, settingsPath, StringComparison.OrdinalIgnoreCase);
}
