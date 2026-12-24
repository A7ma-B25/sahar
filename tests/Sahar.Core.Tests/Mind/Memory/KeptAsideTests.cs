using System.Text;
using Sahar.Core.Chat;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Initiative;
using Sahar.Core.Mind.Log;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Mind.Voice;

namespace Sahar.Core.Tests.Mind.Memory;

/// <summary>1أ (9): a sealed file that does not open is never written over: it is kept aside first, whoever writes next.</summary>
public sealed class KeptAsideTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 10, 0, 0, TimeSpan.FromHours(3));
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sahar-aside-" + Guid.NewGuid().ToString("N"));
    private SecretBox Box() => new(_dir, new TestKeyWrap());
    private string[] Aside(string name) => Directory.GetFiles(_dir, name + "-*.bad");

    public void Dispose() { try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { } }

    /// <summary>One more line for each store that reads its file, changes it and writes it back.</summary>
    private static readonly Dictionary<string, Action<ISecretBox>> Writers = new()
    {
        [ActionLog.FileOf(Now)] = b => new ActionLog(b, _ => null, () => Now).Append("timer.start", "x", ActSource.User, null, ActionOutcome.Done, null),
        [OnlineKeys.File] = b => new OnlineKeys(b).Set("groq", "gsk_test"),
        [WatchBook.File] = b => new WatchBook(b, () => Now).Add("https://a.test/x", "صفحة"),
        [TurnHistory.File] = b => new TurnHistory(b, () => Now, () => 30).Add("سؤال", "جواب", "local"),
        [TrustNo.File] = b => TrustNo.Add(b, TrustKind.Music, Now),
        [VoiceStore.LexiconName] = b => { var v = new VoiceStore((SecretBox)b); var l = v.Lexicon(); l.LearnTranscript("كروم فوتوشوب"); v.SaveLexicon(l); },
        [DrawerHistory.FileName] = b => new DrawerHistory(b, () => Now).Add("شي صار", "bell"),
    };
    public static TheoryData<string> Files() => [.. Writers.Keys];

    [Theory]
    [MemberData(nameof(Files))]
    public void ADamagedFile_IsKeptAside_BeforeTheNextWrite(string name)
    {
        Box().Write(name, "[]"u8);
        var path = Path.Combine(_dir, name + ".enc");
        var bytes = File.ReadAllBytes(path);
        bytes[^1] ^= 0xFF;
        File.WriteAllBytes(path, bytes);
        Writers[name](Box());
        Assert.Equal(bytes, File.ReadAllBytes(Assert.Single(Aside(name))));
        Assert.NotNull(Box().Read(name));   // and she goes on in a fresh file
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void AFileThatOpensButMakesNoSense_IsKeptAsideToo(string name)
    {
        Box().Write(name, "{ half a file"u8);
        Writers[name](Box());
        Assert.Single(Aside(name));
        Assert.DoesNotContain("half a file", Encoding.UTF8.GetString(Box().Read(name)!));
    }

    [Fact]
    public void AGoodFile_IsNeverKeptAside()
    {
        foreach (var (name, write) in Writers) { write(Box()); write(Box()); Assert.Empty(Aside(name)); }
    }

    /// <summary>The box could not be read when she loaded what she learned of his words: this session's few never replace it.</summary>
    [Fact]
    public void Lexicon_UnreadableAtFirst_IsNotWrittenOver()
    {
        Writers[VoiceStore.LexiconName](Box());
        var before = Box().Read(VoiceStore.LexiconName);
        var v = new VoiceStore(new SecretBox(_dir, new TestKeyWrap(), TimeSpan.FromMilliseconds(50)));
        VoiceLexicon lex;
        using (new FileStream(Path.Combine(_dir, VoiceStore.LexiconName + ".enc"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) lex = v.Lexicon();
        lex.LearnTranscript("كلمة جديدة");
        Assert.Throws<MindStoreException>(() => v.SaveLexicon(lex));
        Assert.Equal(before, Box().Read(VoiceStore.LexiconName));
    }

    /// <summary>The box is busy this moment: the drawer's day is not replaced by one line.</summary>
    private sealed class BusyBox(ISecretBox real) : ISecretBox
    {
        public bool Busy = true;
        public byte[]? Read(string name) => Busy ? null : real.Read(name);
        public int Reads;
        public bool TryRead(string name, out byte[]? data) { Reads++; data = Read(name); return !Busy; }
        public void Write(string name, ReadOnlySpan<byte> data) => real.Write(name, data);
        public void Delete(string name) => real.Delete(name);
    }

    [Fact]
    public void Drawer_BusyAtFirst_KeepsWhatWasThere()
    {
        new DrawerHistory(Box(), () => Now).Add("الصبح", "bell");
        var box = new BusyBox(Box());
        var at = Now.AddHours(1);
        var d = new DrawerHistory(box, () => at);
        d.Add("الظهر", "bell");
        Assert.Equal(["الظهر"], d.Items.Select(i => i.Text));
        int reads = box.Reads;
        _ = d.Items;
        Assert.Equal(reads, box.Reads);   // a busy box can hold her for seconds: asked again after a minute, not at every look
        box.Busy = false;
        at = at.AddMinutes(2);
        d.Add("العصر", "bell");
        Assert.Equal(["العصر", "الظهر", "الصبح"], new DrawerHistory(Box(), () => Now.AddHours(1)).Items.Select(i => i.Text));
    }
}
