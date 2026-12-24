using System.Text.RegularExpressions;

namespace Sahar.Core.Tests.Mind.Eyes;

/// <summary>1أ (1): «شو عالشاشة؟ أونلاين» waits for his «إي»; the window may show something else by then. The engine has no
/// unit tests, so its wiring is read: the yes goes back through every rule, never straight to the picture.</summary>
public sealed class OnlineLookWireTests
{
    [Fact]
    public void HisYes_GoesThroughTheRulesAgain()
    {
        var src = File.ReadAllText(Path.Combine(Sahar.Core.Tests.Review.AuditFixTests.RootFolder(), "src", "Sahar.Engine", "Mind", "MindEngine.Eyes.cs"));
        var yes = Regex.Match(src, @"_consent\.AllDay\(DateTimeOffset\.Now\);\s*(\w+)\(target, true, reply\);");
        Assert.True(yes.Success);
        Assert.Equal("LookAt", yes.Groups[1].Value);
        var look = Regex.Match(src, @"private void LookAt\(.*?\n    \}", RegexOptions.Singleline).Value;
        int rules = look.IndexOf("EyeFacts.Look(target", StringComparison.Ordinal), picture = look.IndexOf("if (v.Look) { Allowed(target", StringComparison.Ordinal);   // 24/12: the same rules, off her UI thread
        Assert.True(rules >= 0 && picture > rules);
        Assert.Equal(2, Regex.Matches(Body(src.Replace("\r\n", "\n"), "private void Allowed("), @"DeepLook\(").Count);
        Assert.Equal(3, Regex.Matches(src, @"\bDeepLook\(").Count);   // the two there and its own line: no other way to a picture
    }

    private static string Src(params string[] parts) =>
        File.ReadAllText(Path.Combine([Sahar.Core.Tests.Review.AuditFixTests.RootFolder(), "src", .. parts])).Replace("\r\n", "\n");

    private static string Body(string src, string start) => Regex.Match(src, Regex.Escape(start) + @".*?\n    \}", RegexOptions.Singleline).Value;

    /// <summary>24/12, his rule: a program's name and the window's words never leave the laptop; an online look gets the picture only —
    /// not read by the engine, not sent to the Mind, and not put in the question if they ever came.</summary>
    [Fact]
    public void AnOnlineLook_CarriesNoNameAndNoWords()
    {
        var eyes = Src("Sahar.Engine", "Mind", "MindEngine.Eyes.cs");
        Assert.Contains("words: !online", Body(eyes, "private void LookAt("));
        Assert.Contains("Data = online ? null : data", Body(eyes, "private void DeepLook("));
        Assert.Contains("wantOnline ? null : ScreenFacts.Parse(m.Data)", Src("Sahar.Mind", "Eyes", "EyesHost.cs"));
    }

    /// <summary>24/12: a click on the taskbar or the desktop made it «his window», so the next «شو عالشاشة؟» saw nothing.</summary>
    [Fact]
    public void TheDesktopAndTheTaskbar_AreNeverRememberedAsHisWindow()
    {
        var eyes = Src("Sahar.Engine", "Mind", "MindEngine.Eyes.cs");
        Assert.Contains("NotHis(fg", Body(eyes, "private void FrontChanged("));
        Assert.Contains("NotHis(fg", Body(eyes, "private nint LookTarget("));
        Assert.Contains("EyeRules.IsDesktop(", eyes);
    }

    /// <summary>24/12: one «no-eyes» left her glances off until his page asked: while she thinks she is blind she asks again.</summary>
    [Fact]
    public void WhileSheThinksSheIsBlind_SheAsksAgain() =>
        Assert.Matches(@"if \(!_eyesReady\) SendIfRunning\(new MindMsg \{ T = ""eyes"", Op = ""status"" \}\);", Body(Src("Sahar.Engine", "Mind", "MindEngine.Eyes.cs"), "private string EyesTick("));

    /// <summary>24/12: a picture sent to a server loaded without the vision file failed one time and not the other.</summary>
    [Fact]
    public void ThePicture_GoesOnlyToABrainThatWasLoadedWithEyes()
    {
        var host = Src("Sahar.Mind", "Eyes", "EyesHost.cs");
        var look = Body(host, "private async Task LookAsync(");
        Assert.True(look.IndexOf("SeesAsync(", StringComparison.Ordinal) is > 0 and var sees && sees < look.IndexOf("runtime.Llm.CompleteAsync", StringComparison.Ordinal));
        Assert.Contains("OpenEyes = _eyes.OpenAsync", Src("Sahar.Mind", "MindHost.cs"));
    }
}
