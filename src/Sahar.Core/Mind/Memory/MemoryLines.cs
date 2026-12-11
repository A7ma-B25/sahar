using System.Globalization;

namespace Sahar.Core.Mind.Memory;

/// <summary>2هـ-2: her fixed lines about his memory (the plan's table, verbatim; he approved them). Item text quoted in
/// a line is cut to <see cref="Max"/> characters with «…». Western digits. Pure.</summary>
public static class MemoryLines
{
    public const int Max = 60;

    public static string Clip(string text)
    {
        var t = text.Replace('\n', ' ').Trim();
        return t.Length <= Max ? t : t[..(char.IsHighSurrogate(t[Max - 1]) ? Max - 1 : Max)] + "…";
    }

    public static string Dup(string a, string b) => $"هدول نفس الشي؟ «{Clip(a)}» و«{Clip(b)}». بخلّي وحدة بس؟";
    public static string Contra(string a, string b) => $"عندي «{Clip(a)}» و«{Clip(b)}». شو الصح فيهن؟";
    public static string Stale(string a) => $"لسّا «{Clip(a)}» صحيح؟";
    public const string SensitiveDup = "عندي ذكرتين حساسات شكلن متكرّرين، شوفن بصفحة «شو فهمت عنك».";
    public const string SensitiveContra = "عندي ذكرتين حساسات شكلن عكس بعض، شوفن بصفحة «شو فهمت عنك».";
    public const string SensitiveStale = "في ذكرى حساسة صارلها زمان ما تأكّدت، شوفها بصفحة «شو فهمت عنك».";
    public const string Forgot = "تمام، شطبتها وحطيتها بالأرشيف. فيك ترجّعها من صفحة «شو فهمت عنك».";
    public const string ForgetNone = "ما لقيت شي بهالمعنى بذاكرتي.";
    public const string ForgetMany = "لقيت كذا شغلة بهالمعنى، قلّي شو بالزبط بدك انسى.";
    /// <summary>memory.forget on a turn that is not his own clean chat: nothing struck, no log.</summary>
    public const string OutsideText = "هالطلب إجا من نص برّا، إذا بدك انساها هلق قلّي ياها إنت بكلامك.";
    public const string AboutNone = "ما بعرف شي عنك بهالموضوع لسا.";
    public const string AboutTail = "إذا في شي غلط، صلّحو من صفحة «شو فهمت عنك».";
    public const string ExamStarted = "تمام، رح امتحن قسم الذاكرة هلق، بياخد كم دقيقة.";
    public static string ExamDone(int n) => $"خلص امتحان قسم الذاكرة: {n.ToString(CultureInfo.InvariantCulture)} من 10.";
    public const string WeekNone = "هالأسبوع رتّبت الذاكرة وما لقيت شي بدو سؤال.";
    public static string WeekAsked(int n) => $"هالأسبوع رتّبت الذاكرة، وفي {n.ToString(CultureInfo.InvariantCulture)} أسئلة عم تستناك بالصندوق.";
}
