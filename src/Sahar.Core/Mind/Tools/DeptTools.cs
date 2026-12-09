namespace Sahar.Core.Mind.Tools;

/// <summary>2ج spec §5.4: each department is reachable as one tool, <c>dept.ask {dept, ask}</c>, through the same guard
/// as every other call. Offered only when at least one department exists.</summary>
public static class DeptTools
{
    public const string Name = "dept.ask";
    public const int AskMax = 500;

    public static ToolSpec? For(IReadOnlyList<string> departments) => departments.Count == 0 ? null
        : new(Name, "اسألي قسم من أقسامك شغلة (dept = اسم القسم، ask = الطلب)",
            [new("dept", ArgType.Enum, Values: departments), new("ask", ArgType.String, MaxLength: AskMax)], ActionClass.A);
}
