using System.Text.RegularExpressions;

namespace Sahar.Core.Tests.Settings;

/// <summary>1أ (6): «امسح كل شي عني» with a big folder took longer than an answer waits, and she never quit. The engine has no unit
/// tests, so its wiring is read: the work is off the UI thread, and what follows it runs even when the reply was not sent.</summary>
public sealed class EraseWireTests
{
    private static string Engine(params string[] path) =>
        File.ReadAllText(Path.Combine([Sahar.Core.Tests.Review.AuditFixTests.RootFolder(), "src", "Sahar.Engine", .. path])).ReplaceLineEndings("\n");

    [Fact]
    public void EraseAll_WorksOffTheUiThread_ThenQuits()
    {
        var erase = Regex.Match(Engine("App.cs"), "pipe\\.RegisterAsync\\(\"erase-all\".*?\n        \\}, [^\n]*", RegexOptions.Singleline).Value;
        Assert.Matches(@"Task\.Run\(\(\) =>\s*\{\s*var report = DataEraser\.Erase\(", erase);
        Assert.Matches(@"afterReply: \(\) => Native\.PostQuitMessage\(0\)", erase);
    }

    /// <summary>24/12: her answer names only what stayed in her data folder; her second folder (the trials with his voice, screen time) goes
    /// after it, at her exit, and what was open there was never named: «مسحت كل شي». So once she has quit, and before she starts again, the
    /// settings app erases both folders, whatever she answered, and tells what that left.</summary>
    [Fact]
    public void WhatIsLeft_IsReadAfterSheQuit_InBothFolders()
    {
        var link = File.ReadAllText(Path.Combine(Sahar.Core.Tests.Review.AuditFixTests.RootFolder(), "src", "Sahar.Settings", "EngineLink.cs")).ReplaceLineEndings("\n");
        var erase = Regex.Match(link, @"public async Task<EraseOutcome\?> EraseAllAsync\(\).*?\n    \}", RegexOptions.Singleline).Value;
        int still = erase.IndexOf("        if (!gone)\n", StringComparison.Ordinal), wipe = erase.IndexOf("\n        var left = DataEraser.Erase(", StringComparison.Ordinal),
            start = erase.IndexOf("Start();", StringComparison.Ordinal);   // «\n        var»: not inside any «if»
        Assert.True(still > 0 && wipe > still && start > wipe);
        Assert.Contains("localFolder: SettingsLog.Folder).Left", erase);
        Assert.DoesNotContain("left64", erase);
        Assert.Contains("return null;", erase[still..wipe]);   // still there: the bridge erases and names it (SettingsBridgeTests)
    }

    [Fact]
    public void WhatFollowsAReply_RunsWhenTheReplyFailedOrTheWorkWasLate()
    {
        var pipe = Engine("Pipe", "PipeServer.cs");
        Assert.Matches(@"finally \{ if \(after != null\) _ui\.TryEnqueue\(\(\) => after\(\)\); \}", pipe);
        Assert.Matches(@"catch \(TimeoutException\)\s*\{[^}]*ContinueWith\(_ => _ui\.TryEnqueue\(\(\) => after\(\)\)", pipe);
    }
}
