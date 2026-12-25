using System.Text.RegularExpressions;
using Sahar.Core.Mind.Eyes;

namespace Sahar.Core.Tests.Mind.Eyes;

/// <summary>24/12: three ways led to a picture of his window, each with its own checks, and the page's address was asked for in one of them.
/// There is one question now (<c>EyeFacts.Look</c>) and every way goes through it. The lists here are closed: a new way to a picture fails
/// one of these tests until it asks too. The engine and the Mind have no unit tests, so their sources are read.</summary>
public sealed class EyeDoorTests
{
    private static readonly string Root = Path.Combine(Sahar.Core.Tests.Review.AuditFixTests.RootFolder(), "src");

    /// <summary>Every source under src (cs and js), its line comments left out.</summary>
    private static readonly Dictionary<string, string> Sources = new[] { "*.cs", "*.js" }
        .SelectMany(kind => Directory.EnumerateFiles(Root, kind, SearchOption.AllDirectories))
        .Select(file => (File: file, Name: Path.GetRelativePath(Root, file).Replace('\\', '/')))
        .Where(f => !Regex.IsMatch(f.Name, "/(bin|obj|node_modules)/"))
        .ToDictionary(f => f.Name, f => Regex.Replace(File.ReadAllText(f.File).ReplaceLineEndings("\n"), "//.*", ""));

    /// <summary>The file of every match, one entry each, in order.</summary>
    private static string[] Where(string pattern, string under = "") =>
        [.. Sources.Where(s => s.Key.StartsWith(under, StringComparison.Ordinal)).SelectMany(s => Regex.Matches(s.Value, pattern).Select(_ => s.Key)).Order(StringComparer.Ordinal)];

    private static string Body(string file, string start) => Regex.Match(Sources[file], Regex.Escape(start) + @".*?\n    \}", RegexOptions.Singleline).Value;

    private const string Eyes = "Sahar.Engine/Mind/MindEngine.Eyes.cs", Facts = "Sahar.Engine/Glances/EyeFacts.cs";

    [Fact]
    public void OnlyThreeFilesCanTakeAPicture()
    {
        const string ways = @"\b(PrintWindow|BitBlt|StretchBlt|PlgBlt|MaskBlt|I?GraphicsCapture\w*|Direct3D11CaptureFramePool|DuplicateOutput\w*|IDXGIOutputDuplication|CopyFromScreen"
            + @"|MagSetWindowSource|DwmRegisterThumbnail|DwmGetDxSharedSurface|CapturePreview\w*|captureScreenshot|getDisplayMedia)\b";
        string[] files = [.. Where(ways).Distinct()];   // her own windows for «باب Claude», a window of his for her eyes, her own settings page in CI
        Assert.Equal(["Sahar.Engine/Link/LinkShots.cs", "Sahar.Mind/Eyes/WindowShot.cs", "Sahar.Settings/TestPipe.cs"], files);
    }

    /// <summary>A picture of a window of his: two callers, and both take only the window the engine named: a look's message, or the tool's answer.</summary>
    [Fact]
    public void APictureOfHisWindow_IsOfTheWindowTheEngineNamed()
    {
        Assert.Equal(["Sahar.Mind/Eyes/EyesHost.cs", "Sahar.Mind/MindHost.cs"], Where(@"\bWindowShot\s*\.\s*Take\b"));
        Assert.Contains("WindowShot.Take((nint)(m.Hwnd ?? 0)", Sources["Sahar.Mind/Eyes/EyesHost.cs"]);
        Assert.Matches(@"ScreenFacts\.Parse\(data\) is \{ \} f && [\w.]*WindowShot\.Take\(\(nint\)f\.Hwnd", Sources["Sahar.Mind/MindHost.cs"]);
        // «باب Claude»: her own windows only, by her own program's path
        Assert.Equal(["Sahar.Engine/Link/LinkHandlers.cs"], Where(@"\bLinkShots\s*\.\s*Capture\b"));
        Assert.DoesNotMatch("GetForegroundWindow|LookTarget", Body("Sahar.Engine/Link/LinkHandlers.cs", "Task<LinkReply> Screenshot("));
    }

    /// <summary>The engine names a window in two messages and in the tool's answer, each after a yes; and a yes comes from one place.</summary>
    [Fact]
    public void TheEngineNamesAWindow_OnlyAfterTheOneQuestion()
    {
        Assert.Equal([Eyes, Eyes], Where(@"new MindMsg\s*\{[^}]*\bHwnd\s*="));
        Assert.Empty(Where(@"\bwith\s*\{[^}]*\bHwnd\s*="));
        Assert.Equal([Eyes, Eyes], Where(@"Op\s*=\s*""look"""));
        Assert.Matches(@"if \(!v\.Look\)\s*\{.*?return .*?\}.*Hwnd = fg", Flat(Body(Eyes, "private string Glance(")));
        Assert.Contains("Hwnd = target", Body(Eyes, "private void DeepLook("));   // only from Allowed (OnlineLookWireTests), and that only after «v.Look»
        Assert.All(Where(@"\bScreenFacts\s*\.\s*Json\b"), f => Assert.Equal(Facts, f));

        // the yes itself: nobody else asks the window's rules, or makes one up
        Assert.All(Where(@"\bEyeRules\s*\.\s*Check\b", "Sahar.Engine/").Concat(Where(@"\bEyeRules\s*\.\s*Check\b", "Sahar.Mind/")), f => Assert.Equal(Facts, f));
        Assert.Empty(Where(@"new\s*(EyeVerdict)?\s*\(\s*true\s*,\s*(EyeRules\.Ok|""ok"")", "Sahar.Engine/"));
        Assert.Equal(["Sahar.Engine/Glances/UiaPage.cs"], Where(@"\bEyeFacts\s*\.\s*Read\b"));   // page.read: the page's words, never a picture, under its own rules

        // who asks, and as what: her own glance (and its test pipe), «شو عالشاشة؟», the screen.look tool
        Assert.Equal(4, Where(@"\bEyeFacts\s*\.\s*Look\b").Length);
        Assert.Contains("EyeFacts.Look(fg, locked, blocked, EyeLook.Glance).Verdict", Body(Eyes, "private string EyesTick("));
        Assert.Contains("EyeFacts.Look(hwnd, SessionLocked(), Blocked(Settings()), EyeLook.Glance).Verdict", Sources[Eyes]);
        Assert.Contains("EyeFacts.Look(target, locked, blocked, online ? EyeLook.Online : EyeLook.Asked)", Body(Eyes, "private void LookAt("));
        Assert.Contains("EyeFacts.Look(target, locked, blocked, EyeLook.Asked)", Body(Eyes, "ScreenToolAsync()"));
        Assert.Matches(@"if \(!v\.Look\)\s*\{.*?return .*?\}.*return new\(true, ", Flat(Body(Eyes, "ScreenToolAsync()")));
    }

    private static string Flat(string code) => code.Replace('\n', ' ');

    // ---- what a page told, kept for her own glances ----

    private static readonly DateTimeOffset Now = new(2026, 12, 24, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ARefusedPage_IsNotAskedAgain_UntilItsTitleOrItsWindowChanges()
    {
        var last = new LastPage();
        Assert.Null(last.Same(7, "حسابي", Now));
        last.Saw(7, "حسابي", "bank", Now);
        Assert.Equal("bank", last.Same(7, "حسابي", Now.AddMinutes(2)));
        Assert.Null(last.Same(7, "مقالة", Now.AddMinutes(2)));   // another tab or page
        Assert.Null(last.Same(8, "حسابي", Now.AddMinutes(2)));
        Assert.Null(last.Same(7, "حسابي", Now + LastPage.Keep));
        Assert.Null(last.Same(7, "حسابي", Now.AddMinutes(-1)));   // the clock went back
    }

    /// <summary>25/12: a shop with one title for all its pages went on to its payment page within the five minutes, and was glanced at on the
    /// yes of the page before. A yes is of that moment only.</summary>
    [Fact]
    public void AYes_IsNeverKept()
    {
        var last = new LastPage();
        last.Saw(7, "المتجر", "ok", Now);
        Assert.Null(last.Same(7, "المتجر", Now));
    }

    [Fact]
    public void ADoubt_IsNotKept_ThePageIsAskedAgain()
    {
        var last = new LastPage();
        last.Saw(7, "مقالة", "unsure", Now);
        Assert.Null(last.Same(7, "مقالة", Now));
    }
}
