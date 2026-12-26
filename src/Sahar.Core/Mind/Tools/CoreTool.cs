namespace Sahar.Core.Mind.Tools;

/// <summary>«القلب»: how a big request reaches the seven. She chooses it like any tool, in the decision she makes anyway; there is no word he has
/// to say. It starts nothing outside: the plan comes to him on one card first (<see cref="Nucleus.CoreRunner"/>).</summary>
public static class CoreTool
{
    public const string Name = "team.take";
    public const int JobMax = 500;

    public static ToolSpec Spec { get; } = new(Name,
        "شي جاهز بدو ياه من النت، مو جواب ولا رأي: مقارنة، جدول، ملف، صفحة مرتبة، قايمة، كل شي عن موضوع، خطة، دراسة. الفريق بيبحث وبيكتبو كلو بعد ما يوافق (job = طلبو كامل بكلماتو)",
        [new("job", ArgType.String, MaxLength: JobMax)], ActionClass.Read, ReadOnly: true, Source: ToolSource.Hermes, Grant: ToolGrant.Read);
}
