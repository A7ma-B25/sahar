using Sahar.Core.Chat;
using Sahar.Core.Find;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Find;

/// <summary>0.32.1 F3: «انسي كل شي» and «امسح كل شي عني» take her browser folder and his find lines with them.</summary>
public sealed class FindForgetTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-find-forget-").FullName;

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private string Browser()
    {
        var b = Directory.CreateDirectory(Path.Combine(_dir, DataEraser.BrowserFolder)).FullName;
        File.WriteAllText(Path.Combine(b, "Cookies"), "x");
        return b;
    }

    [Fact]
    public void Erase_IncludesTheBrowserFolder()
    {
        Assert.Equal("Browser.WebView2", DataEraser.BrowserFolder);
        Assert.Contains(DataEraser.BrowserFolder, DataEraser.ActivityEntries);
        var b = Browser();
        Assert.Equal(1, DataEraser.Erase(Path.Combine(_dir, "none"), [], localFolder: _dir).Removed);
        Assert.False(Directory.Exists(b));
    }

    [Fact]
    public void Forget_EmptiesTheBrowserFolder()
    {
        var b = Browser();
        var r = DataEraser.ForgetBrowser(_dir);
        Assert.Equal((1, 0), (r.Removed, r.Left.Count));
        Assert.False(Directory.Exists(b));
        Assert.Equal((0, 0), (DataEraser.ForgetBrowser(_dir).Removed, DataEraser.ForgetBrowser(_dir).Left.Count));   // none there: nothing to do
    }

    [Fact]
    public void Erase_HostStillRunning_IsNamedAsLeft()
    {
        var b = Browser();
        var r = DataEraser.ForgetBrowser(_dir, _ => throw new IOException("in use"));
        Assert.Equal(0, r.Removed);
        Assert.Equal([DataEraser.BrowserFolder], r.Left);
        Assert.True(Directory.Exists(b));
    }

    [Fact]
    public void Forget_WipesFindLines()
    {
        // Owner change 5: the card is kept encrypted with the chat; «انسي كل شي» shreds that box, key first.
        var box = new SecretBox(_dir, new TestKeyWrap());
        var now = DateTimeOffset.Now;
        var card = new FindCardData("f1", FindCode.Ok, [new FindItem(1, "SENTINEL quote", "SENTINEL answer")], [new FindSource("https://a.example/", "t", null)]);
        var id = new ChatStore(box, () => now).Append(null, new ChatEntry(now, ChatWho.Her, ChatLine.Find, FindCardView.Head(card)) { Data = FindCardView.Card(card) });
        foreach (var f in Directory.EnumerateFiles(_dir))
            Assert.DoesNotContain("SENTINEL", System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(f)));
        Assert.Single(new ChatStore(new SecretBox(_dir, new TestKeyWrap()), () => now).Load(id));
        box.ForgetAll();
        Assert.Empty(new ChatStore(new SecretBox(_dir, new TestKeyWrap()), () => now).List());
    }
}
