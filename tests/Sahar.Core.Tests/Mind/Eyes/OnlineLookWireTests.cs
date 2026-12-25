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

    /// <summary>His rule again: her voice is made online, so what she saw and the names of his programs are written, never said.</summary>
    [Fact]
    public void WhatSheSaw_IsWritten_NeverSaidAloud()
    {
        Assert.True(Sahar.Core.Mind.Eyes.EyesWords.StaysWritten("screen.look") && Sahar.Core.Mind.Eyes.EyesWords.StaysWritten("app.list"));
        Assert.False(Sahar.Core.Mind.Eyes.EyesWords.StaysWritten("weather.now"));
        var voice = Src("Sahar.Engine", "Mind", "MindEngine.Voice.cs");
        Assert.Contains("m.Id != _written && _feed is { } f && m.Text is { } partial", voice);
        Assert.Contains("m.Id == _written ? [EyesWords.Written] : f.Final(final)", voice);
        var chat = Src("Sahar.Engine", "Mind", "MindEngine.Chat.cs");
        Assert.Contains("if (o.Ok && id == _voiceTurn && EyesWords.StaysWritten(call.Tool)) _written = id;", chat);
        Assert.Contains("(_deepSeen ?? reply)?.Invoke(words)", Src("Sahar.Engine", "Mind", "MindEngine.Eyes.cs"));
        Assert.Contains("if (_deepId is null) _deepSeen = seen;", Src("Sahar.Engine", "Mind", "MindEngine.Eyes.cs"));   // an earlier look keeps its own place
        var app = Src("Sahar.Engine", "App.cs");
        var spoken = app[app.IndexOf("!voice ? null : words =>", StringComparison.Ordinal)..];
        Assert.Contains("mind.SpeakLine(Sahar.Core.Mind.Eyes.EyesWords.Written)", spoken[..400]);
    }

    /// <summary>24/12, his rule: a program's name and the window's words never leave the laptop; an online look gets the picture only —
    /// not read by the engine, not sent to the Mind, and not put in the question if they ever came.</summary>
    [Fact]
    public void AnOnlineLook_CarriesNoNameAndNoWords()
    {
        var eyes = Src("Sahar.Engine", "Mind", "MindEngine.Eyes.cs");
        Assert.Contains("online ? EyeLook.Online : EyeLook.Asked", Body(eyes, "private void LookAt("));
        Assert.Contains("Data = online ? null : data", Body(eyes, "private void DeepLook("));
        Assert.Contains("wantOnline ? null : ScreenFacts.Parse(m.Data)", Src("Sahar.Mind", "Eyes", "EyesHost.cs"));
    }

    /// <summary>24/12: an online look, and a glance of her own, stopped before the page's address was asked for: a bank or sign-in page with a
    /// plain title was looked at. In a browser every look asks (<c>ChromeRules.Picture</c> says what it means), and only a look he asked of
    /// her local brain reads words or gives a name.</summary>
    [Fact]
    public void EveryLook_AsksForThePagesAddress()
    {
        var look = Body(Src("Sahar.Engine", "Glances", "EyeFacts.cs"), "Look(nint hwnd");
        int page = look.IndexOf("UiaPage.Words(", StringComparison.Ordinal), rule = look.IndexOf("ChromeRules.Picture(why, look) is { } refused ? new(false, refused)", StringComparison.Ordinal);
        Assert.True(page > 0 && rule > page);
        // 25/12: online any program is asked for a password box, not only a browser; a glance outside a browser stops at the window's rules
        Assert.Contains("if (!v.Look || look == EyeLook.Glance && !EyeRules.IsBrowser(PrivacyLists.ExeName(f.Exe))) return", look[..page]);
        Assert.Equal(1, Regex.Count(look[..rule], @"\breturn\b"));   // the only way out before the page's rules
        Assert.Contains("look == EyeLook.Glance ? Page.Same(", look[..page]);   // what was told before counts for a glance alone
        Assert.Contains("after.Title == f.Title) Page.Saw(", look);   // and is kept only for the title it was read under
        Assert.Contains("if (look != EyeLook.Asked) return (v, ScreenFacts.Json(hwnd, \"\", \"\"));", look[rule..]);
        var words = Src("Sahar.Engine", "Glances", "UiaPage.cs");
        Assert.Contains("bool words = look == EyeLook.Asked;", Body(words, "Words(nint hwnd"));
        var once = Body(words, "WordsOnce(nint hwnd");
        Assert.Contains("if (!words) return (ChromeRules.Box(HasPassword(root)), \"\");", once);
        int rules = once.IndexOf("Rules(HasPassword(!words && ChromeRules.Split(pages) ? root : doc))", StringComparison.Ordinal), noWords = once.IndexOf("|| !words) return (why, \"\")", StringComparison.Ordinal);
        Assert.True(rules > 0 && noWords > rules && once.LastIndexOf("Walk(doc", StringComparison.Ordinal) > noWords);
        int split = once.IndexOf("ChromeRules.Shown(facts, pages, blocked)", StringComparison.Ordinal);   // 25/12: both halves of a split window are in the picture
        Assert.True(split > 0 && split < once.IndexOf("Rules(false)", StringComparison.Ordinal));
        Assert.Contains("if (off == 0 && web) pages?.Add((address!, area));", Body(words, "PickDocument(void* root"));
        int address = once.IndexOf("why = Rules(false);", StringComparison.Ordinal);   // before the search of the whole page: on a heavy one the time may end in it
        Assert.True(address > 0 && address < once.IndexOf("HasPassword(!words && ChromeRules.Split(pages) ? root : doc)", StringComparison.Ordinal));
        Assert.DoesNotContain("(null, \"\")", once);   // what was not read is told as «unsure», never as nothing to say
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
        const string ask = "runtime.Llm.CompleteAsync";
        // two ways to her local brain (another model sits in for his, or his own), and each makes sure it sees first
        var asked = look.Split(ask);
        Assert.Equal(3, asked.Length);
        Assert.Contains("OpenAsync(Asker", asked[0]);
        Assert.Contains("SeesAsync(", asked[1]);
        Assert.Contains("OpenEyes = OpenEyesAsync", Src("Sahar.Mind", "MindHost.cs"));
    }

    /// <summary>Esc in the first seconds, while the rules are still read: every check has its own id, and what comes back for one that was
    /// stopped (or for one before this) does nothing: no picture, no words, and the look he asked for since keeps its place.</summary>
    [Fact]
    public void Esc_WhileTheRulesAreRead_StopsThatLook()
    {
        var look = Body(Src("Sahar.Engine", "Mind", "MindEngine.Eyes.cs"), "private void LookAt(");
        Assert.Matches(@"var id = _deepId = ""\w+"" \+ \(\+\+_turnSeq\)", look);
        Assert.Matches(@"ContinueWith\(t => Ui\.TryEnqueue\(\(\) => Safe\(\(\) =>\s*\{\s*if \(_deepId != id\) return;[^\n]*\n\s*_deepId = null;", look);
    }

    /// <summary>Esc while she looks: the Mind is told (his brain comes back), not only the screen. Closing the chat by its button, or a
    /// click away from her card, is no «stop».</summary>
    [Fact]
    public void Esc_StopsTheLook_InTheMindToo()
    {
        string Src(params string[] path) => File.ReadAllText(Path.Combine([Sahar.Core.Tests.Review.AuditFixTests.RootFolder(), "src", .. path]));
        var eyes = Src("Sahar.Engine", "Mind", "MindEngine.Eyes.cs");
        Assert.Contains("Menu.Escaped += () => Safe(CancelLook);", eyes);
        Assert.Contains("hub.Escaped = () => Safe(CancelLook);", eyes);
        Assert.Contains("SendIfRunning(new MindMsg { T = \"eyes\", Op = \"cancel\", Id = _deepId });", eyes);
        Assert.Contains("case \"cancel\": _open.Cancel(m.Id); break;", Src("Sahar.Mind", "Eyes", "EyesHost.cs"));
        Assert.Contains("emit('close', 'esc')", Src("Sahar.Settings", "web", "surfaces", "chat.js"));
        Assert.Contains("if (e.Value == \"esc\") Escaped?.Invoke();", Src("Sahar.Engine", "Surfaces", "ChatHub.cs"));
    }
}
