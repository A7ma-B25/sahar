using System.Text.RegularExpressions;
using Sahar.Core.Heart;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Settings;

namespace Sahar.Core.Mind.Life;

/// <summary>
/// 1ج (owner 24/12): what her diary is told — a sentence in her own voice for every heart event and every tool that acts.
/// The codes reached her brain before, and she wrote riddles around them. Fixed words only: no title, no text of his, no
/// file or app name. <c>{he|she}</c> agrees with him, <c>{N}</c> is his name (or هو / هي). Pure.
/// </summary>
public static partial class LifeWords
{
    private static readonly Dictionary<string, (string Ar, string En)> Events = new(StringComparer.Ordinal)
    {
        ["music"] = ("اشتغلت موسيقى عاللابتوب وسمعتها مع{و|ها}", "music started on the laptop and I listened along"),
        ["music.stop"] = ("وقفت الموسيقى", "the music stopped"),
        ["claude.working"] = ("كلود، مساعد البرمجة تبع{و|ها}، بلّش يشتغل", "Claude, {his|her} coding helper, started working"),
        ["claude.permission"] = ("كلود وقف شغلو وناطر إذن {منو|منها}", "Claude stopped and waited for {his|her} permission"),
        ["claude.done"] = ("كلود خلّص الشغل يلي كان عم يعملو", "Claude finished the work it was doing"),
        ["timer.done"] = ("خلص المؤقت يلي كنت عم عدّ{لو|لها} ياه", "the timer I was counting for {him|her} ended"),
        ["celebrate"] = ("خلص مؤقت طويل واحتفلت", "a long timer ended and I celebrated"),
        ["weather.rain"] = ("عرفت إنو رح تشتي", "I learned that rain is coming"),
        ["battery.low"] = ("البطارية قرّبت تخلص واللابتوب مو عالشاحن", "the battery was almost empty and nothing was charging it"),
        ["battery.charging"] = ("اللابتوب صار عالشاحن", "the laptop was plugged in"),
        ["download.done"] = ("خلص تنزيل عاللابتوب", "a download finished"),
        ["user.away"] = ("{N} {بعد|بعدت} عن اللابتوب وضليت لحالي", "{N} left the laptop and I stayed alone"),
        ["user.back"] = ("{N} {رجع|رجعت} لعندي بعد ما {كان بعيد|كانت بعيدة} عن اللابتوب", "{N} came back to me after being away from the laptop"),
        ["back.long"] = ("{N} {رجع|رجعت} لعندي بعد غيبة طويلة", "{N} came back to me after a long time away"),
        ["notification"] = ("إجا إشعار عالشاشة", "a notification popped up"),
        ["dnd"] = ("{N} {طلب|طلبت} ما حدا {يزعجو|يزعجها}، فسكتت", "{N} asked not to be disturbed, so I went quiet"),
        ["dnd.off"] = ("خلص وقت الهدوء ورجعت احكي", "the quiet time ended and I could talk again"),
        ["net.offline"] = ("انقطع النت", "the internet went down"),
        ["net.online"] = ("رجع النت بعد ما كان مقطوع", "the internet came back"),
        ["screenshot"] = ("{N} {صوّر|صوّرت} الشاشة وأنا واقفة عليها", "{N} took a picture of the screen while I was on it"),
        ["clipboard.copied"] = ("{N} {نسخ|نسخت} شي", "{N} copied something"),
        ["reminder"] = ("إجا وقت تذكير", "a reminder came due"),
        ["error"] = ("صار خطأ بشغلة عاللابتوب", "something went wrong on the laptop"),
        ["cpu.hot"] = ("سخن اللابتوب من كتر الشغل", "the laptop got hot from all the work"),
        ["break"] = ("صار{لو|لها} كتير قدام الشاشة وإجا وقت استراحة", "{he|she} had been at the screen for long and it was time for a break"),
        ["late-night"] = ("تأخر الليل كتير و{N} لسا {سهران|سهرانة}", "it was very late and {N} was still up"),
        ["poked"] = ("{N} {نكشني|نكشتني} بالماوس", "{N} poked me with the mouse"),
        ["dragged"] = ("{N} {مسكني ونقلني|مسكتني ونقلتني} لمكان تاني عالشاشة", "{N} picked me up and moved me somewhere else on the screen"),
        ["thrown"] = ("{N} {مسكني وزتني|مسكتني وزتتني} بعيد عالشاشة", "{N} grabbed me and threw me across the screen"),
        ["shaken"] = ("{N} {مسكني وصار يخضّ|مسكتني وصارت تخضّ} فيني", "{N} grabbed me and kept shaking me"),
        ["dismissed"] = ("حكيت{لو|لها} كلمة وما {ردّ|ردّت} عليي", "I said something to {him|her} and got no answer"),
        ["talked"] = ("{N} {حكى|حكت} معي", "{N} talked with me"),
        ["link.chat"] = ("كلود حكى معي", "Claude talked with me"),
        ["played"] = ("{N} {لعب|لعبت} معي لعبة", "{N} played a game with me"),
        ["task.done"] = ("عملت{لو|لها} شغلة وزبطت معي", "I did something for {him|her} and it worked"),
        ["task.failed"] = ("جرّبت اعمل{لو|لها} شغلة وما زبطت معي", "I tried to do something for {him|her} and it did not work"),
        ["his.distress"] = ("حسّيت من حكي{و|ها} إنو {N} {متضايق|متضايقة}", "I could tell from {his|her} words that {N} was having a hard time"),
        ["other.assistant"] = ("{N} {جاب|جابت} سيرة مساعد تاني غيري", "{N} brought up another assistant"),
        ["saw.new"] = ("شفت{و|ها} عم {يعمل|تعمل} شي عالشاشة لأول مرة اليوم", "I saw {him|her} doing something on the screen {he|she} had not done yet today"),
        ["saw.longwork"] = ("{N} صار{لو|لها} أكتر من ساعتين عم {يشتغل|تشتغل} بلا استراحة", "{N} had been working for more than two hours without a break"),
        ["saw.stuck"] = ("{N} {علق|علقت} بشي عالشاشة وشفت{و|ها}", "I saw that {N} was stuck on something on the screen"),
        ["quran"] = ("اشتغل القرآن وقعدت اسمع بهدوء", "the Quran was playing and I listened quietly"),
        ["adhan"] = ("أذّن وسكتت للأذان", "the call to prayer sounded and I went quiet for it"),
        ["occasion"] = ("اليوم مناسبة حلوة إلنا", "today was a special day for us"),
        ["job-start"] = ("بلّشت بحث {طلبو|طلبتو} {N} مني", "I started some research {N} asked me for"),
        ["job-confirmed"] = ("خلص البحث وتأكدت من مصادرو", "the research was done and I had checked its sources"),
        ["job-failed"] = ("البحث يلي {طلبو|طلبتو} {N} ما زبط معي", "the research {N} asked for did not work out"),
        ["job-decided"] = ("{N} {اختار|اختارت} شي من نتيجة البحث يلي جبت{لو|لها} ياها", "{N} picked something from the research I brought {him|her}"),
        [HeartDay.CalmEvent] = ("{N} {طلب|طلبت} مني روّق، فروّقت", "{N} asked me to calm down, and I did"),
    };

    private static readonly (string Ar, string En) Other = ("صار شي عاللابتوب", "something happened on the laptop"),
        TimeMissing = ("اشتقت{لو|لها}", "I was missing {him|her}"),
        TimeBored = ("مرّ وقت طويل وما صار شي", "a long time passed and nothing happened"),
        TimeSleepy = ("نعست شوي", "I grew a little sleepy"),
        TimePassed = ("مرّ الوقت بهدوء", "time went by quietly"),
        OtherDeed = ("عملت{لو|لها} شغلة صغيرة", "did a small thing for {him|her}");

    /// <summary>What moved her heart, as a sentence. <paramref name="f"/> matters only when time alone did it.</summary>
    public static string Event(string id, Feeling f, MindAddress who, bool english) => Say(
        id == HeartDay.TimeEvent
            ? f switch { Feeling.Missing => TimeMissing, Feeling.Boredom => TimeBored, Feeling.Sleepy => TimeSleepy, _ => TimePassed }
            : Events.GetValueOrDefault(id, Other), who, english);

    private static readonly string[] Hours = ["تنعش", "وحدة", "تنتين", "تلاتة", "أربعة", "خمسة", "ستة", "سبعة", "تمانية", "تسعة", "عشرة", "حدعش"];
    private static readonly string[] Minutes = ["", " وخمسة", " وعشرة", " وربع", " وتلت", " ونص إلا خمسة", " ونص", " ونص وخمسة", " إلا تلت", " إلا ربع", " إلا عشرة", " إلا خمسة"];

    /// <summary>24/12: the hour as people say it, to five minutes («وحدة وخمسة الضهر»): her brain read 13:05 as five past three.</summary>
    public static string At(TimeOnly t, bool english)
    {
        if (english) return t.ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture);
        int five = (t.Hour * 60 + t.Minute + 2) / 5;   // fives since midnight, to the nearest
        int hour = five / 12, m = five % 12;
        return Hours[(m > 7 ? hour + 1 : hour) % 12] + Minutes[m] + (hour % 24) switch { < 4 => " بالليل", < 12 => " الصبح", < 15 => " الضهر", < 17 => " العصر", < 20 => " المسا", _ => " بالليل" };
    }

    /// <summary>What a tool of hers did, as a short sentence (two tools may share one: her page counts them together).</summary>
    public static string Did(string tool, MindAddress who, bool english) => Say(tool switch
    {
        "timer.start" => ("حطيت{لو|لها} مؤقت", "set a timer for {him|her}"),
        "timer.cancel" => ("وقّفت المؤقت", "stopped the timer"),
        "reminder.set" => ("حطيت{لو|لها} تذكير", "set a reminder for {him|her}"),
        "note.save" => ("حفظت{لو|لها} ملاحظة", "saved a note for {him|her}"),
        "note.open" => ("فتحت{لو|لها} ملاحظات{و|ها}", "opened {his|her} notes"),
        "note.file" => ("كتبت{لو|لها} ملف", "wrote a file for {him|her}"),
        "hush.on" => ("سكتت لأنو {طلب|طلبت} مني", "went quiet because {he|she} asked"),
        "hush.off" => ("رجعت احكي", "started talking again"),
        "sleep.hide" => ("تخبّيت شوي", "hid for a while"),
        "game.start" => ("فتحت{لو|لها} لعبة نلعبها سوا", "opened a game for us"),
        "games.open" => ("فتحت{لو|لها} قائمة الألعاب", "opened the games menu for {him|her}"),
        "move.play" => ("عملت{لو|لها} حركة من حركاتي", "did one of my moves for {him|her}"),
        "prayer.open" => ("فتحت{لو|لها} أوقات الصلاة", "opened the prayer times"),
        "music.control" => ("تحكّمت{لو|لها} بالموسيقى", "worked the music for {him|her}"),
        "quran.open" => ("فتحت{لو|لها} القرآن", "opened the Quran for {him|her}"),
        "quran.stop" => ("وقّفت القرآن", "stopped the Quran"),
        "settings.set" => ("غيّرت إعداد من إعداداتي", "changed one of my settings"),
        "memory.remember" => ("اقترحت اتذكّر شي عن{و|ها}", "offered to remember something about {him|her}"),
        "memory.forget" => ("نسيت شغلة عن{و|ها} لأنو {طلب|طلبت} مني", "forgot something about {him|her} because {he|she} asked"),
        "goal.add" => ("اقترحت علي{ه|ها} هدف", "suggested a goal to {him|her}"),
        "watch.add" => ("صرت راقب{لو|لها} صفحة", "started watching a page for {him|her}"),
        "watch.stop" => ("بطّلت راقب صفحة", "stopped watching a page"),
        "shelf.open" => ("فتحت{لو|لها} رفّي", "opened my shelf for {him|her}"),
        "shelf.tidy" => ("رتّبت رفّي", "tidied my shelf"),
        "shelf.clear" => ("فضّيت رفّي", "emptied my shelf"),
        "app.open" => ("فتحت{لو|لها} برنامج", "opened a program for {him|her}"),
        "app.close" => ("سكّرت{لو|لها} برنامج", "closed a program for {him|her}"),
        "web.search" => ("دوّرت{لو|لها} على شي بالنت", "looked something up online for {him|her}"),
        "web.open" => ("فتحت{لو|لها} صفحة", "opened a page for {him|her}"),
        "file.open" => ("فتحت{لو|لها} ملف", "opened a file for {him|her}"),
        "system.volume" => ("غيّرت{لو|لها} الصوت", "changed the volume for {him|her}"),
        "system.brightness" => ("غيّرت{لو|لها} سطوع الشاشة", "changed the screen's brightness for {him|her}"),
        "window.switch" or "window.minimize" or "window.maximize" => ("رتّبت{لو|لها} الشبابيك عالشاشة", "arranged the windows for {him|her}"),
        "clipboard.write" => ("نسخت{لو|لها} نص", "copied a text for {him|her}"),
        "text.type" => ("كتبت{لو|لها} نص ببرنامج تاني", "typed a text for {him|her} in another program"),
        "downloads.tidy" => ("رتّبت{لو|لها} التنزيلات", "tidied {his|her} downloads"),
        "system.lock" => ("قفلت{لو|لها} اللابتوب", "locked the laptop for {him|her}"),
        "system.sleep" => ("نيّمت اللابتوب", "put the laptop to sleep"),
        // her brain's own tools are logged when allowed, before they run: worded so that a failure does not make them a lie
        "image.make" => ("اشتغلت{لو|لها} على صورة", "worked on a picture for {him|her}"),
        "voice.make" => ("اشتغلت{لو|لها} على مقطع بصوتي", "worked on a clip in my voice for {him|her}"),
        "research.start" => ("بعتت{لو|لها} سؤال بحث", "sent off a research question for {him|her}"),
        "dept.ask" => ("طلبت{لو|لها} تقرير من قسم البحث", "asked the research department for a report for {him|her}"),
        "dept.exam" => ("بلّشت امتحن قسم البحث", "started an exam for the research department"),
        "research.decide" => ("حفظت{لو|لها} يلي {اختارو|اختارتو} من البحث", "kept what {he|she} picked from the research"),
        _ => OtherDeed,
    }, who, english);

    private static string Say((string Ar, string En) words, MindAddress who, bool english)
    {
        bool her = who.Gender == Gender.Female;
        var name = new string([.. (who.Name ?? "").Select(c => char.IsControl(c) || c is '{' or '}' ? ' ' : c)]).Trim();
        if (name.Length == 0) name = english ? (her ? "she" : "he") : (her ? "هي" : "هو");
        return Forms().Replace(english ? words.En : words.Ar, m => m.Groups[her ? 2 : 1].Value).Replace("{N}", name, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\{([^{}|]*)\|([^{}|]*)\}")]
    private static partial Regex Forms();
}
