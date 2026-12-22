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

    [Fact]
    public void WhatFollowsAReply_RunsWhenTheReplyFailedOrTheWorkWasLate()
    {
        var pipe = Engine("Pipe", "PipeServer.cs");
        Assert.Matches(@"finally \{ if \(after != null\) _ui\.TryEnqueue\(\(\) => after\(\)\); \}", pipe);
        Assert.Matches(@"catch \(TimeoutException\)\s*\{[^}]*ContinueWith\(_ => _ui\.TryEnqueue\(\(\) => after\(\)\)", pipe);
    }
}
