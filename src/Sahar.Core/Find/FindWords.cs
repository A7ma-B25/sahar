using System.Globalization;
using Sahar.Core.Settings;

namespace Sahar.Core.Find;

/// <summary>
/// 0.32.1 B5 her lines around «دوّري» (Syrian Arabic, written to him). <see cref="For(string)"/> gives the line for a
/// <see cref="FindCode"/> already turned for whoever she talks to (<see cref="Address"/>): do not pass it through
/// <c>Address.ToYou</c> again: «افتح» in these lines is hers (and the setting's own name), and that table has no «شغّل», so
/// the two lines that speak to him are written out for a woman here. Pure.
/// </summary>
public static class FindWords
{
    public const string Searching = "عم دوّر… 🔎";
    public const string Thinking = "عم رتّب الجواب…";
    public const string None = "دوّرت وما طلعت ولا نتيجة.";
    public const string Nothing = "دوّرت وما لقيت شي متأكّدة منو. أقرب شي لقيتو هون:";
    public const string Blocked = "محرك البحث وقّفني. بدك ابحث بكرومك؟";
    public const string Offline = "ما في نت هلق.";
    public const string LocalOnly = "«محلي فقط» شغّال. إذا بدك دوّر، شغّل «اسمحيلي افتح صفحات الويب» من الإعدادات.";
    public const string Busy = "لحظة، لسا عم خلّص البحث يلي قبلو.";
    public const string LateNothing = "الوقت خلص وما تأكدت من شي. هي أقرب الروابط.";
    public const string TimeUp = "الوقت خلص قبل ما لاقي شي.";
    public const string Stopped = "وقّفت.";
    public const string NoBrain = "عقلي المحلي لسا مو جاهز، فما بقدر اقرا وجاوب.";
    public const string NoWindow = "ما زبط افتح شباك البحث. جرّب مرة تانية.";
    public const string Deeper = "تمام، عم كمّل بالخلفية. بقلّك بس خلّص.";
    public const string FromLink = "البحث بس لصاحبي، ومن عنده.";
    public const string NoChrome = "ما لقيت كروم مفتوح قدّامي.";
    public const string ChromeMissing = "كروم مو منزّل على جهازك.";
    public const string ChromeEmpty = "ما قدرت اقرا هالصفحة.";
    public const string ChromePrivate = "هالصفحة فيها دفع أو كلمة سر، أو الشباك متخفّي، ما بقراها 🙈";
    public const string ChromeBlocked = "هالشباك بلستة المنع تبع «عيوني»، ما بقراه.";
    public const string NoGate = "ما قدرت اتأكّد إنّو شبّاك البحث تبعي آمن، فما دوّرت.";

    /// <summary>The saved line under a Chrome answer (spec §12 #5: the answer is kept in the chat, encrypted, and never learned
    /// from or sent online).</summary>
    public const string ChromeKept = "قريتلك صفحة من كرومك. الجواب محفوظ بالمحادثة بس، وما بتعلّم منو.";

    /// <summary>Kept in the Mind history for an answer from the web.</summary>
    public const string HistoryKept = "دوّرتلك بالنت وعطيتك جواب مع روابط.";

    /// <summary>The fixed line her Mind history keeps for a find: what she said, never the page's words.</summary>
    public static string History(FindAnswer a, bool answered, bool chrome) => answered ? (chrome ? ChromeKept : HistoryKept) : For(a);

    /// <summary>The line for how a find ended: as <see cref="For(string)"/>, but time with no links to show is
    /// <see cref="TimeUp"/> («هي أقرب الروابط» would point at nothing).</summary>
    public static string For(FindAnswer a) => a.Code == FindCode.Time && a.Items.Count == 0 && a.Sources.Count == 0 ? TimeUp : For(a.Code);

    public static string Reading(int n) => $"عم اقرا {n.ToString(CultureInfo.InvariantCulture)} صفحات…";

    public static string Late(int n) => $"الوقت خلص. هاد يلي تأكدت منو لهلق من {n.ToString(CultureInfo.InvariantCulture)} صفحات.";

    /// <summary>The line for a code, for whoever she talks to now. ok: <see cref="HistoryKept"/> (the answer is the items);
    /// time: <see cref="LateNothing"/> (with true items it is <see cref="Late"/>); any other code (a Chrome refusal of lane D):
    /// <see cref="ChromeEmpty"/>.</summary>
    public static string For(string code) => For(code, Address.You);

    public static string For(string code, Gender to) => code switch
    {
        FindCode.Ok => HistoryKept,
        FindCode.None => None,
        FindCode.Nothing => Nothing,
        FindCode.Blocked => Blocked,
        FindCode.Offline => Offline,
        FindCode.Busy => Busy,
        FindCode.LocalOnly => to == Gender.Female ? "«محلي فقط» شغّال. إذا بدك دوّر، شغّلي «اسمحيلي افتح صفحات الويب» من الإعدادات." : LocalOnly,
        FindCode.NoWindow => to == Gender.Female ? "ما زبط افتح شباك البحث. جرّبي مرة تانية." : NoWindow,
        FindCode.NoChrome => NoChrome,
        FindCode.Refused => FromLink,
        FindCode.NoBrain => NoBrain,
        FindCode.Time => LateNothing,
        FindCode.Stopped => Stopped,
        FindCode.NoGate => NoGate,
        FindCode.Private => ChromePrivate,
        FindCode.ChromeBlocked => ChromeBlocked,
        FindCode.ChromeMissing => ChromeMissing,
        _ => ChromeEmpty,
    };}
