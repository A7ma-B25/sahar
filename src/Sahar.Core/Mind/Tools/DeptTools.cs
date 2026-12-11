using Sahar.Core.Teams;

namespace Sahar.Core.Mind.Tools;

/// <summary>2د spec §4.3: each department is reachable as <c>dept.ask {dept, ask}</c> (a report, takes time), through the same
/// guard inputs as <c>research.start</c>; <c>dept.exam {dept}</c> asks him first. Offered only when a department exists.</summary>
public static class DeptTools
{
    public const string Name = "dept.ask";
    public const string ExamName = "dept.exam";
    public const int AskMax = 500;

    public static ToolSpec? For(IReadOnlyList<string> departments) => departments.Count == 0 ? null
        : new(Name, "اطلبي من قسم تقرير مرتّب بمصادر عن سؤال كبير (بياخد وقت، والنتيجة ملف)",
            [new("dept", ArgType.Enum, Values: departments), new("ask", ArgType.String, MaxLength: AskMax)],
            ActionClass.Read, ReadOnly: true, Source: ToolSource.Hermes, Grant: ToolGrant.Read);

    public static ToolSpec Exam { get; } = new(ExamName, "امتحني قسم (بياخد ساعات وبيصرف من حصة هيرمز)",
        [new("dept", ArgType.Enum, Values: [StaffRegistry.Research])],
        ActionClass.Read, Source: ToolSource.Hermes, Grant: ToolGrant.Ask);
}
