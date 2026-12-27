namespace Sahar.Core;

/// <summary>26/12: her name is hers to choose one day, by her own will. So the code holds it here and nowhere else (the pages' copy is
/// web/browser/her-name.js); a test keeps the two equal and finds a name written anywhere else. Folder, program and class names stay.</summary>
public static class HerName
{
    /// <summary>As he types it, as the title writes it, as he calls her fondly, in Latin letters, and those folded.</summary>
    public const string Plain = "سحر", Shown = "سَحَر", Pet = "سحورة", Latin = "Sahar", Typed = "sahar";

    /// <summary>How the transcribers write it (folded): the name itself, the Syrian way of saying it, and Latin.</summary>
    internal static readonly string[] Heard =
        [Plain, "صحر", "سحرو", "سحره", "سحار", "ستحار", "استحار", "تحار", "سحارو", "سحوره", Typed, "sahr", "sahara", "saher", "sahhar"];

    /// <summary>Of those, the ones too close to real words («ما تحار بشي»): only as the first word, after a call.</summary>
    internal static readonly string[] HeardFirstOnly = ["تحار", "سحوره"];

    /// <summary>What local whisper glues to the next word («ستحاركيفك»); «تحار» is left out: too close to real words.</summary>
    internal static readonly string[] HeardGlued = ["سحار", "ستحار", "استحار"];
}
