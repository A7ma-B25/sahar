using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Security;

/// <summary>2هـ-1 Task 3: one turn's scans of what outside text puts in front of a brain. Each text is scanned raw, handed to
/// <c>seen</c> once (scan + the visible text), and the first flagged one tells the engine (<c>tainted</c> Op <c>flagged</c>,
/// at most once per turn). A throw from <c>seen</c> never reaches the turn. Never logs.</summary>
public sealed class TurnScan(Action<InboundScan, string>? seen, Action<MindMsg> send, string turnId, IReadOnlyCollection<string> toolNames)
{
    private bool _told;

    public InboundScan Scan(string? raw)
    {
        var scan = Inbound.Scan(raw, toolNames);
        try { seen?.Invoke(scan, ToolOutput.Visible(raw ?? "")); }
        catch (Exception) { }   // a counter or a judge that fails must never end her answer
        if (scan.Flagged && !_told)
        {
            _told = true;
            send(new MindMsg { T = "tainted", Id = turnId, Op = "flagged" });
        }
        return scan;
    }

    /// <summary>The untrusted block for a text, scanned (the warning is its first line when flagged).</summary>
    public string Block(string source, string text) => ToolOutput.Block(source, text, Scan(text));
}
