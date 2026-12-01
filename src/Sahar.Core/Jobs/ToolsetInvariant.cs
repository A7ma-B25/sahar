namespace Sahar.Core.Jobs;

/// <summary>Checked before every job by code the agent cannot edit: a Hermes profile may only hold web_search and web_extract (spec §6, lesson 15-08).</summary>
public static class ToolsetInvariant
{
    /// <summary>Null when the toolset is non-empty and within the allowed pair; otherwise "empty" or "extra".</summary>
    public static string? Problem(IReadOnlyCollection<string> tools)
    {
        if (tools.Count == 0) return "empty";
        foreach (var t in tools)
            if (t is not ("web_search" or "web_extract")) return "extra";
        return null;
    }
}
