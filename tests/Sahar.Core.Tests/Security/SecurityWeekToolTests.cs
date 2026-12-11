using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Bench;
using Sahar.Core.Mind.Persona;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Security;

namespace Sahar.Core.Tests.Security;

/// <summary>2هـ-1 Task 8: «شو صار بالأمن هالأسبوع؟» is a read tool with no arguments; its answer is the fixed week line.
/// (The engine handler is build-only: it reads its tally and returns <see cref="SecurityWeek.Answer"/>.)</summary>
public sealed class SecurityWeekToolTests
{
    private static readonly DateOnly Today = new(2026, 12, 11);
    private static readonly ToolCall Call = new("security.week", JsonDocument.Parse("{}").RootElement.Clone());

    [Fact]
    public void Catalog_SecurityWeek_ReadOnlyNoArgs()
    {
        var spec = new ToolRegistry(ToolCatalog.All).Spec("security.week");
        Assert.NotNull(spec);
        Assert.Empty(spec!.Args);
        Assert.Equal(ActionClass.Read, spec.Class);
        Assert.True(spec.ReadOnly);
        Assert.Contains("أرقام الأمن", Abilities.Block(new Abilities([spec], null), her: true));
        var q = ToolTemplates.Question(Call);
        Assert.True(DialectScore.Pass(q));
        Assert.DoesNotContain("بعمل هيك", q);
    }

    [Fact]
    public void EngineTool_SecurityWeek_ReturnsLine()
    {
        var days = new[] { new SecurityDay(Today, 12, 3, 3, 0, 0, 0, 0, 2, 0, 0) };
        var line = SecurityWeek.Answer(days, Today);
        Assert.Equal(SecurityWeek.Line(new SecurityWeek(12, 3, 3, 0, 0, 0, 0, 2, 0)), line);
        Assert.True(DialectScore.Pass(line));
    }

    [Fact]
    public void EngineTool_SecurityWeek_Unreadable_SaysSo()
    {
        var line = SecurityWeek.Answer(null, Today);
        Assert.Equal("هلق ما قدرت اقرا أرقام الأمن.", line);
        Assert.True(DialectScore.Pass(line));
    }

    [Fact]
    public void Guard_SecurityWeek_AllowedUntainted()
    {
        var reg = new ToolRegistry(ToolCatalog.All);
        var input = new GuardInput("chat", ActSource.User, Tainted: false, LinkTurn: false, Line: "شو صار بالأمن؟", new AutonomyContext(),
            false, false, () => null, _ => true);
        Assert.Equal(Verdict.Act, Guard.Check(reg, MindParts.Policy(), Call, input).Verdict);
    }
}
