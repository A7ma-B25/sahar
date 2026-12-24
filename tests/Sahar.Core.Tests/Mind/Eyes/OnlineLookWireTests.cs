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
        int rules = look.IndexOf("EyesVerdict(target)", StringComparison.Ordinal), picture = look.IndexOf("DeepLook(", StringComparison.Ordinal);
        Assert.True(rules >= 0 && picture > rules);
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
        Assert.Contains("case \"cancel\": CancelLook(m.Id); break;", Src("Sahar.Mind", "Eyes", "EyesHost.cs"));
        Assert.Contains("emit('close', 'esc')", Src("Sahar.Settings", "web", "surfaces", "chat.js"));
        Assert.Contains("if (e.Value == \"esc\") Escaped?.Invoke();", Src("Sahar.Engine", "Surfaces", "ChatHub.cs"));
    }
}
