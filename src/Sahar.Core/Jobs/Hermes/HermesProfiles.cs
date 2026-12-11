namespace Sahar.Core.Jobs.Hermes;

/// <summary>0.27 where her researcher lives (spec §3, §6, §7.1): Hermes' gateway on loopback and the two isolated profiles.
/// Each profile's key is sealed in her mind's box under <see cref="KeyName"/> (written only by the «هيرمز» page; never in chat,
/// logs or the door).</summary>
public static class HermesProfiles
{
    public static readonly Uri Gateway = new("http://127.0.0.1:8642");
    public const string Online = "sahar-research";
    public const string Local = "sahar-research-local";

    public static string Of(JobBrain brain) => brain == JobBrain.Local ? Local : Online;

    public static string KeyName(JobBrain brain) => brain == JobBrain.Local ? "hermes-key-local" : "hermes-key-online";

    /// <summary>Task 18 ruling 2: Hermes is set up once a profile key was saved (either box name is in her mind's box).
    /// A box that cannot list its names says no.</summary>
    public static bool SetUp(Sahar.Core.Mind.Memory.ISecretBox box)
    {
        var names = box.Names();
        return names.Contains(KeyName(JobBrain.Online)) || names.Contains(KeyName(JobBrain.Local));
    }

    /// <summary>Final fix wave S1: Hermes is set up — a profile key in her mind's box, read from its file names alone. The one rule
    /// that shows «شغلي»'s research parts (<c>caps.hermes</c>) and puts the research section in the leaders' weekly meeting
    /// (2هـ-1 Task 7: the meeting itself no longer needs it). Unreadable = no.</summary>
    public static bool SetUpOnDisk() => KeyPresence(Sahar.Core.Mind.MindPaths.Personal) is { } k && (k.Online || k.Local);

    /// <summary>Task 19 (fix round 2): which profiles have a key, read from the box folder's file names alone (no decryption, no
    /// Mind). Unlike <c>ISecretBox.Names()</c> it tells «read fine, none saved» (a folder that does not exist yet is that) from
    /// «could not read» (null): the page shows the second as unknown, never as «no key».</summary>
    public static (bool Online, bool Local)? KeyPresence(string folder)
    {
        try
        {
            if (!Directory.Exists(folder))
            {
                for (var up = Path.GetDirectoryName(folder); up is not null; up = Path.GetDirectoryName(up))
                    if (File.Exists(up)) return null;
                return File.Exists(folder) ? null : (false, false);
            }
            var names = Directory.EnumerateFiles(folder, "*.enc").Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.Ordinal);
            return (names.Contains(KeyName(JobBrain.Online)), names.Contains(KeyName(JobBrain.Local)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
