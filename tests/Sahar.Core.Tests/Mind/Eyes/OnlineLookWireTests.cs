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
}
