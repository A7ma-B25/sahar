using Sahar.Core.Mind.Approvals;

namespace Sahar.Core.Tests.Mind.Approvals;

/// <summary>2ب (spec §8.4): a «الصندوق» answer is taken only from her settings app, with its own window in front, no
/// Claude-door turn running, and the one-time token of the last list.</summary>
public sealed class ApprovalGateTests
{
    private const string Settings = @"C:\Apps\Sahar\Sahar.Settings\Sahar.Settings.exe";
    private const uint Client = 4242;

    private static string? Why(string? clientPath = Settings, uint clientPid = Client, uint frontPid = Client, bool test = false,
        bool link = false, bool token = true) =>
        ApprovalGate.Why(clientPath, Settings, clientPid, frontPid, test, link, () => token);

    [Fact]
    public void Gate_HisSettingsInFront_Accepted() => Assert.Null(Why());

    [Fact]
    public void Gate_PathCaseDiffers_StillHisApp() => Assert.Null(Why(clientPath: Settings.ToUpperInvariant()));

    [Theory]
    [InlineData(@"C:\Users\x\Downloads\Sahar.Settings.exe")]   // the same name from another folder is not her app
    [InlineData(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe")]
    [InlineData("")]
    [InlineData(null)]
    public void Gate_OtherCaller_Refused(string? path) => Assert.Equal("caller", Why(clientPath: path));

    [Fact]
    public void Gate_UnknownClientPid_Refused() => Assert.Equal("caller", Why(clientPid: 0, frontPid: 0));

    [Fact]
    public void Gate_AnotherWindowInFront_Refused()
    {
        Assert.Equal("front", Why(frontPid: 777));   // e.g. a second settings process, or any other program, in front
        Assert.Equal("front", Why(frontPid: 0));
    }

    [Fact]
    public void Gate_ClaudeTurnRunning_Refused() => Assert.Equal("link", Why(link: true));

    [Fact]
    public void Gate_WrongToken_Refused() => Assert.Equal("token", Why(token: false));

    [Fact]
    public void Gate_TokenAskedOnlyAfterTheOtherChecks()
    {
        int asked = 0;
        Assert.Equal("caller", ApprovalGate.Why("x.exe", Settings, Client, Client, false, false, () => { asked++; return true; }));
        Assert.Equal("front", ApprovalGate.Why(Settings, Settings, Client, 1, false, false, () => { asked++; return true; }));
        Assert.Equal("link", ApprovalGate.Why(Settings, Settings, Client, Client, false, true, () => { asked++; return true; }));
        Assert.Equal(0, asked);   // a refused call never uses up his token
    }

    [Fact]
    public void Gate_TestMode_SkipsOnlyCallerAndFront()
    {
        Assert.Null(Why(clientPath: "stage.exe", clientPid: 1, frontPid: 2, test: true));
        Assert.Equal("link", Why(clientPath: "stage.exe", test: true, link: true));
        Assert.Equal("token", Why(clientPath: "stage.exe", test: true, token: false));
    }

    [Fact]
    public void Tokens_OnlyForHisSettingsApp()
    {
        Assert.True(ApprovalGate.GetsTokens(Settings, Settings, test: false));
        Assert.False(ApprovalGate.GetsTokens(@"C:\Users\x\Downloads\Sahar.Settings.exe", Settings, test: false));
        Assert.False(ApprovalGate.GetsTokens(null, Settings, test: false));
        Assert.True(ApprovalGate.GetsTokens("stage.exe", Settings, test: true));
    }
}

/// <summary>The caller is read from the pipe, never from the line: a client cannot write itself in as her settings app.</summary>
public sealed class PipeRequestCallerTests
{
    [Fact]
    public void Request_CannotClaimItsCaller()
    {
        var r = Sahar.Core.Protocol.ProtocolJson.ParseRequest(
            """{"type":"cmd","name":"approvals-answer","clientPid":4242,"clientPath":"C:/Apps/Sahar/Sahar.Settings/Sahar.Settings.exe"}""");
        Assert.Equal(0u, r.ClientPid);
        Assert.Null(r.ClientPath);
        var w = Sahar.Core.Protocol.ProtocolJson.Write(new Sahar.Core.Protocol.PipeRequest("cmd", "x") { ClientPid = 7, ClientPath = "a.exe" });
        Assert.DoesNotContain("client", w, StringComparison.OrdinalIgnoreCase);
    }
}
