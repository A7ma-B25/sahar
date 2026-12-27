using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Sahar.Core.Mind.Runtime;

/// <summary>
/// 26/12 «السرعة»: what llama-server made of her instructions, kept on disk (its slot save) and given back to the next server, which then
/// does not read them again. The file fits one model, one command line, one engine build and one text; its name says which. It holds
/// her instructions and nothing he said in a conversation: it is saved before his first line is in the slot.
/// </summary>
public static partial class PrimedFile
{
    /// <summary>In <c>%LOCALAPPDATA%\Sahar</c>; «امسح كل شي عني» takes it (his name is in her instructions).</summary>
    public const string Folder = "primed";

    /// <summary>With her eyes open and without, with a page and without, and for a line of her own (28/12): her instructions come in a few kinds.
    /// Each is some 300 MB for the big brain.</summary>
    public const int Keep = 3;

    /// <summary>A save under way: a cut one never looks like a whole one.</summary>
    public const string Half = ".tmp";

    private static readonly string[] EachLaunch = ["--port", "--api-key", "--slot-save-path"];

    [GeneratedRegex(@"^primed-[0-9a-f]{32}\.bin(\.tmp)?$")]
    private static partial Regex Ours();

    public static string Name(IReadOnlyList<string> args, string build, long modelBytes, string system)
    {
        var b = new StringBuilder(build).Append('\n').Append(modelBytes).Append('\n');
        for (int i = 0; i < args.Count; i++)
        {
            if (EachLaunch.Contains(args[i])) i++;   // and its value
            else b.Append(args[i]).Append('\n');
        }
        return $"primed-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(b.Append(system).ToString())))[..32]}.bin";
    }

    /// <summary>Only the newest stay; cut saves go.</summary>
    public static void Tidy(string folder)
    {
        try
        {
            var ours = new DirectoryInfo(folder).GetFiles().Where(f => Ours().IsMatch(f.Name)).ToList();
            foreach (var f in ours.Where(f => f.Name.EndsWith(Half, StringComparison.Ordinal))
                .Concat(ours.Where(f => !f.Name.EndsWith(Half, StringComparison.Ordinal)).OrderByDescending(f => f.LastWriteTimeUtc).Skip(Keep))) f.Delete();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // the next save tidies again
    }
}
