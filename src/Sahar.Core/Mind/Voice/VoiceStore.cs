using System.Globalization;
using System.Text;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Mind.Voice;

/// <summary>
/// 0.23 «التسجيلات بتنحفظ» (spec §10.4): his words after «سحر», kept on this PC only, encrypted (the box's AES key is
/// wrapped by DPAPI for his Windows account), with no expiry and never sent online; and the learning file beside them.
/// «امسح التسجيلات» removes the recordings only — the learning stays. The page shows how much they take. Never logs.
/// </summary>
public sealed class VoiceStore(SecretBox box)
{
    public const string Prefix = "rec-", LexiconName = "voice-lexicon";

    public string Save(byte[] wav, DateTimeOffset at)
    {
        var name = Prefix + at.ToUniversalTime().ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        for (int i = 2; box.Names().Contains(name, StringComparer.Ordinal) && i < 100; i++) name = name.Split('_')[0] + "_" + i.ToString(CultureInfo.InvariantCulture);
        box.Write(name, wav);
        return name;
    }

    public IReadOnlyList<string> Recordings() => box.Names().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();

    /// <summary>The recordings' size on disk (the encrypted files).</summary>
    public long Bytes()
    {
        long sum = 0;
        foreach (var n in Recordings())
            try { sum += new FileInfo(Path.Combine(box.Folder, n + ".enc")).Length; } catch (IOException) { }
        return sum;
    }

    /// <summary>«امسح التسجيلات»: every recording goes; the learning file stays. Returns how many went.</summary>
    public int ClearRecordings()
    {
        int n = 0;
        foreach (var name in Recordings()) { box.Delete(name); n++; }
        return n;
    }

    public VoiceLexicon Lexicon() => box.TryRead(LexiconName, out var b) && b is { Length: > 0 } ? VoiceLexicon.Parse(Encoding.UTF8.GetString(b)) : new VoiceLexicon();

    public void SaveLexicon(VoiceLexicon lexicon) => box.Write(LexiconName, Encoding.UTF8.GetBytes(lexicon.Serialize()));
}
