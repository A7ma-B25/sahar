namespace Sahar.Core.Open;

/// <summary>0.32.1 «افتحي»: what his line names.</summary>
public enum OpenWhat { Link, Site, AppOrSite }

/// <summary>0.32.1 Link: a checked https address; else the name he said.</summary>
public sealed record OpenTarget(OpenWhat What, string Text);
