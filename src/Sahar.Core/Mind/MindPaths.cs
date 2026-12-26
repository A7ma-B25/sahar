namespace Sahar.Core.Mind;

/// <summary>SEAM: where the Mind keeps things (spec §7.8). Personal data (encrypted, stream B's box) under
/// %AppData%\Sahar\mind; models and the runtime (not personal) under %LocalAppData%\Sahar\models|runtime.
/// <c>SAHAR_MIND_HOME</c> (tests and CI) puts all three under one folder.</summary>
public static class MindPaths
{
    private static string? Home => Environment.GetEnvironmentVariable("SAHAR_MIND_HOME") is { Length: > 0 } h ? h : null;

    public static string Personal => Home is { } h ? Path.Combine(h, "mind")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sahar", "mind");
    public static string Models => Home is { } h ? Path.Combine(h, "models")
        : BigFrom(Pointer) is { } big ? Path.Combine(big, "models")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sahar", "models");

    /// <summary>0.34.1 (his «إي», 09/12): the note naming the folder he picked for her big files (models and her ear), or
    /// nothing for the default. Not personal.</summary>
    public static string Pointer => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sahar", "big-folder.txt");

    /// <summary>The folder a pointer note names, when it is a full local path that exists; otherwise null.</summary>
    public static string? BigFrom(string pointer)
    {
        try
        {
            if (!File.Exists(pointer)) return null;
            var p = File.ReadAllText(pointer).Trim();
            return Path.IsPathFullyQualified(p) && !p.StartsWith(@"\\", StringComparison.Ordinal) && Directory.Exists(p) ? Path.GetFullPath(p) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
    public static string Runtime => Home is { } h ? Path.Combine(h, "runtime")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sahar", "runtime");
    /// <summary>0.23 his voice (personal, encrypted, never online): the kept recordings and the learning file, in their own
    /// box beside her mind's (%AppData%\Sahar\voice).</summary>
    public static string Voice => Home is { } h ? Path.Combine(h, "voice")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sahar", "voice");
    /// <summary>0.26 her inner life (personal, encrypted, never online): the diary's own box (<c>life\journal</c>) and her
    /// own things beside it (%AppData%\Sahar\life).</summary>
    public static string Life => Home is { } h ? Path.Combine(h, "life")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sahar", "life");
    /// <summary>0.27 the jobs' ledger and the Hermes budget (personal: his questions, encrypted; «امسح كل شي عني» shreds it,
    /// key first): %AppData%\Sahar\jobs.</summary>
    public static string Jobs => Home is { } h ? Path.Combine(h, Settings.DataEraser.JobsFolder)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sahar", Settings.DataEraser.JobsFolder);
    /// <summary>0.28 her skills and library (hers; <c>learn\his</c> holds what comes from his own files): %AppData%\Sahar\learn.</summary>
    public static string Learn => Home is { } h ? Path.Combine(h, Settings.DataEraser.LearnFolder)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sahar", Settings.DataEraser.LearnFolder);
    /// <summary>0.27 the loopback relay's key box (spec §7.1): a machine key, not about him, so no erase flow touches it (the
    /// local Hermes profile holds a copy): %LocalAppData%\Sahar\relay, beside the models.</summary>
    public static string Relay => Home is { } h ? Path.Combine(h, "relay")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sahar", "relay");
    /// <summary>26/12: what her server read of her instructions, kept for its next start (<see cref="Sahar.Core.Mind.Runtime.PrimedFile"/>).</summary>
    public static string Primed => Path.Combine(Home ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sahar"), Sahar.Core.Mind.Runtime.PrimedFile.Folder);
    /// <summary>0.23 her ear's model files (not personal; downloaded on first use): %LocalAppData%\Sahar\ear.</summary>
    public static string Ear => Home is { } h ? Path.Combine(h, "ear")
        : BigFrom(Pointer) is { } big ? Path.Combine(big, "ear")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sahar", "ear");
}
