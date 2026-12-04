using Sahar.Core.Open;

namespace Sahar.Core.Tests.Open;

/// <summary>0.32.1 A3: link → exact app → site table → whole-word app → unknown. A prefix never opens another app.</summary>
public class OpenPickTests
{
    private static OpenPick Pick(string name, params string[]? apps) => OpenPick.Choose(new OpenTarget(OpenWhat.AppOrSite, name), apps);

    [Theory]
    [InlineData("واتساب", "WhatsApp")]
    [InlineData("whatsapp", "WhatsApp")]
    [InlineData("كلود", "Claude")]
    [InlineData("تلغرام", "Telegram Desktop")]
    public void ExactApp_BeatsSite(string said, string app) =>
        Assert.Equal(new OpenPick.App(app), Pick(said, "Notepad", app, "YouTube Music"));

    [Fact]
    public void Site_BeatsLooseApp()
    {
        Assert.Equal(new OpenPick.Url("https://youtube.com", "يوتيوب"), Pick("يوتيوب", "YouTube Music", "Notepad"));
        Assert.Equal(new OpenPick.Url("https://amazon.com", "amazon"), Pick("amazon", "Amazon Music"));
    }

    [Fact]
    public void SiteWord_SkipsApps() =>
        Assert.Equal(new OpenPick.Url("https://web.whatsapp.com", "واتساب"), OpenPick.Choose(new OpenTarget(OpenWhat.Site, "واتساب"), ["WhatsApp"]));

    [Fact]
    public void SiteWord_UnknownSite_IsUnknown() =>
        Assert.Equal(new OpenPick.Unknown("فوتوشوب"), OpenPick.Choose(new OpenTarget(OpenWhat.Site, "فوتوشوب"), ["Adobe Photoshop 2025"]));

    [Fact]
    public void ListNotReady_KnownSite_Opens()
    {
        Assert.Equal(new OpenPick.Url("https://youtube.com", "يوتيوب"), Pick("يوتيوب", null));
        Assert.Equal(new OpenPick.Unknown("فوتوشوب"), Pick("فوتوشوب", null));
    }

    [Theory]
    [InlineData("فوتوشوب", "Adobe Photoshop 2025")]
    [InlineData("الفوتوشوب", "Adobe Photoshop 2025")]
    [InlineData("photoshop", "Adobe Photoshop 2025")]
    [InlineData("وورد", "Microsoft Word 2016")]
    [InlineData("المفكرة", "Notepad")]
    [InlineData("زوم", "Zoom Workplace")]
    public void WholeWord_LooseApp(string said, string app) =>
        Assert.Equal(new OpenPick.App(app), Pick(said, "WordPad", "Notepad++", app));

    /// <summary>The wrong-app case: a name that only starts like his word never opens.</summary>
    [Theory]
    [InlineData("وورد", "WordPad")]
    [InlineData("word", "WordPad")]
    [InlineData("زوم", "ZoomIt")]
    [InlineData("obs", "Obsidian")]
    [InlineData("spot", "Spotify")]
    [InlineData("note", "Notepad")]
    [InlineData("cal", "Calculator")]
    public void PrefixOfAnotherApp_IsUnknown(string said, string app) => Assert.Equal(new OpenPick.Unknown(said), Pick(said, app));

    [Fact]
    public void TwoEquallyGood_IsUnknown() => Assert.Equal(new OpenPick.Unknown("zoom"), Pick("zoom", "Zoom Workplace", "Zoom Outlook Plugin"));

    [Fact]
    public void Link_OpensItself()
    {
        Assert.Equal(new OpenPick.Url("https://a.com/x", "a.com"), OpenPick.Choose(new OpenTarget(OpenWhat.Link, "https://a.com/x"), ["a.com"]));
        Assert.Equal(new OpenPick.Unknown("http://192.168.1.1/"), OpenPick.Choose(new OpenTarget(OpenWhat.Link, "http://192.168.1.1/"), null));
        Assert.Equal(new OpenPick.Unknown("https://10.0.0.1/"), OpenPick.Choose(new OpenTarget(OpenWhat.Link, "https://10.0.0.1/"), null));
    }

    [Fact]
    public void Nothing_IsUnknown()
    {
        Assert.Equal(new OpenPick.Unknown("الأكاديمية"), Pick("الأكاديمية", "Notepad"));
        Assert.Equal(new OpenPick.Unknown("x y"), Pick("x y"));
    }
}
