using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Tests.Mind.Tools;

/// <summary>2ج spec §5.4: a department is a tool, through the same guard.</summary>
public sealed class DeptToolsTests
{
    private static ToolCall Call(string args) => new(DeptTools.Name, JsonDocument.Parse(args).RootElement.Clone());
    private static GuardInput In() => new("chat", ActSource.User, false, false, "اسألي قسم البحث", new AutonomyContext(), false, false, () => null, _ => true);

    [Fact]
    public void Dept_NoneThen_NoTool() => Assert.Null(DeptTools.For([]));

    [Fact]
    public void Dept_FakeOne_CallGoesThroughTheGuard()
    {
        var spec = DeptTools.For(["research"])!;
        Assert.Equal((ActionClass.Read, true, ToolSource.Hermes, ToolGrant.Read), (spec.Class, spec.ReadOnly, spec.Source, spec.Grant));
        var reg = MindParts.ToolRegistry([spec]);
        var ok = Guard.Check(reg, MindParts.Policy(), Call("""{"dept":"research","ask":"لخّصلي آخر تقرير"}"""), In());
        Assert.Null(ok.Error);
        Assert.Equal(DeptTools.Name, ok.Spec!.Name);
        // a department that does not exist, or a long ask, never reaches one
        Assert.NotNull(Guard.Check(reg, MindParts.Policy(), Call("""{"dept":"nope","ask":"x"}"""), In()).Error);
        Assert.NotNull(Guard.Check(reg, MindParts.Policy(), Call("{\"dept\":\"research\",\"ask\":\"" + new string('a', 501) + "\"}"), In()).Error);
    }

    [Fact]
    public void DeptLines_AreSyrian()
    {
        var ask = ToolTemplates.Question(Call("""{"dept":"البحث"}""") with { Tool = DeptTools.ExamName });
        var done = ToolTemplates.Done(Call("""{"dept":"البحث","ask":"x"}"""));
        Assert.Equal("بدك امتحن قسم البحث هلق؟ رح ياخد ساعات وبيصرف من حصة هيرمز.", ask);
        Assert.Equal("بعتت طلب لقسم البحث، رح يوصلك تقرير 📑", done);
        Assert.True(Sahar.Core.Mind.Bench.DialectScore.Pass(ask));
        Assert.True(Sahar.Core.Mind.Bench.DialectScore.Pass(done));
    }
}
