using System.Text.Json;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Tools;

namespace Sahar.Core.Tests.Tools;

/// <summary>25/12 «تقوية العقل»: her local brain knows he wants a reminder and gets the number wrong («تلت ساعة» 180 minutes, «ساعة إلا ربع»
/// 525, «خمسة وتلاتين دقيقة» 55; 14 of 32 right). The length in his line is worked out exactly, and only the number is put right.</summary>
public sealed class SpokenLengthTests
{
    private static TimeSpan? Seconds(int s) => s == 0 ? null : TimeSpan.FromSeconds(s);

    [Theory]
    [InlineData("مؤقت تلت ساعة", 1200)]
    [InlineData("حطيلي ساعة إلا ربع", 2700)]
    [InlineData("مؤقت خمسة وتلاتين دقيقة، وبسرعة", 2100)]
    [InlineData("روحي اختفي ساعة وتلت", 4800)]
    [InlineData("اسكتي ساعتين", 7200)]
    [InlineData("عديلي دقيقة ونص!", 90)]
    [InlineData("timer for 10 minutes please", 600)]
    [InlineData("بدي ركز ساعتين ونص", 9000)]
    [InlineData("حطيلي مؤقت للأكل تلت ساعة", 1200)]
    [InlineData("تلت ساعة", 1200)]                                 // his whole answer to «قديش؟»
    [InlineData("خمس دقايق مؤقت", 300)]
    // one he only speaks of
    [InlineData("خلصت ساعتين دراسة، حطيلي مؤقت استراحة", 0)]
    [InlineData("صرلي شي ساعتين عم ادرس، حطي مؤقت للراحة", 0)]
    [InlineData("نمت بس ساعتين، اسكتي", 0)]
    [InlineData("حطي مؤقت صرلي قاعد تلت ساعة", 0)]
    [InlineData("دقيقتين وبرجعلك، شغلي مؤقت", 0)]
    [InlineData("حطي مؤقت، درست ساعتين", 0)]
    // in doubt her number stays
    [InlineData("كيفك اليوم", 0)]
    [InlineData("مؤقت ساعة", 0)]                                   // she knows this one; «ساعة» is a watch too
    [InlineData("مؤقت نص ساعة وبعدين مؤقت ربع ساعة", 0)]           // two
    [InlineData("مؤقت تلت ساعة، الساعة 5 لازم خلص", 0)]            // a clock time beside it
    [InlineData("مؤقت قبل المغرب تلت ساعة", 0)]
    [InlineData("مؤقت بخمسة وعشرين دقيقة", 0)]                     // «عشرين دقيقة» is only its tail
    [InlineData("مؤقت ساعة خمس مرات", 0)]                          // five times, not an hour and five
    [InlineData("تلات مرات", 0)]
    [InlineData("حطي مؤقت 1.5 ساعة", 0)]
    [InlineData("حطي مؤقت ١٫٥ ساعة", 0)]
    [InlineData("مؤقت 4-5 دقايق", 0)]
    [InlineData("مؤقت 1/2 ساعة", 0)]
    [InlineData("دقيقتين وبرجعلك، شغلي مؤقت عشرين", 0)]
    [InlineData("مؤقت خمسة عشر دقيقة", 0)]
    [InlineData("صرلي تلت ساعة ناطر، شغلي مؤقت", 0)]
    [InlineData("من ساعتين حطيت الأكل، شغلي مؤقت", 0)]
    public void TheLengthHeNamed(string line, int seconds) => Assert.Equal(Seconds(seconds), TimerInput.LengthIn(line, fromNow: false));

    [Theory]
    [InlineData("ذكريني بعد تلت ساعة اطفي الفرن", 1200)]
    [InlineData("ذكريني بعد ساعة إلا ربع بالغسيل", 2700)]
    [InlineData("كمان ساعتين ذكريني", 7200)]
    [InlineData("ذكريني بعد تلت ساعة اتصل عالرقم 304", 1200)]
    [InlineData("remind me in 25 minutes", 1500)]
    [InlineData("ذكريني بعد ساعة", 0)]
    [InlineData("ذكريني اشتري ساعة بعد عشرين دقيقة", 0)]
    [InlineData("ذكريني بعد شوي اعمل رياضة نص ساعة", 0)]            // how long it takes, not when
    [InlineData("من ساعتين حطيت الأكل ذكريني شيله بعد شوي", 0)]
    [InlineData("صرلي تلت ساعة ناطر ذكريني اتصل فيه بعد شوي", 0)]
    [InlineData("ذكريني بعد خمسة عشر دقيقة", 0)]
    [InlineData("ذكريني بعد 4-5 دقايق", 0)]
    [InlineData("ذكريني قبل المغرب بربع ساعة", 0)]
    [InlineData("ذكريني الساعة 5 بعد تلت ساعة", 0)]
    public void TheLengthCountedFromNow(string line, int seconds) => Assert.Equal(Seconds(seconds), TimerInput.LengthIn(line, fromNow: true));

    private static readonly IToolRegistry Registry = Sahar.Core.Mind.MindParts.ToolRegistry(ToolCatalog.All);

    private static string? Right(string line, int? left, params (string Tool, string Args)[] calls) =>
        SpokenLength.Right([.. calls.Select(c => new ToolCall(c.Tool, JsonDocument.Parse(c.Args).RootElement, "x"))], line, left, Registry) is { } r ? r.Index + r.Args.GetRawText() : null;

    [Theory]
    [InlineData("reminder.set", """{"text":"الفرن","inMinutes":180}""", "ذكريني بعد تلت ساعة اطفي الفرن", """{"text":"الفرن","inMinutes":20}""")]
    [InlineData("timer.start", """{"minutes":55,"label":"شغل"}""", "مؤقت خمسة وتلاتين دقيقة", """{"label":"شغل","minutes":35}""")]
    [InlineData("timer.start", """{"minutes":15}""", "عديلي دقيقة ونص", """{"seconds":90}""")]
    [InlineData("hush.on", """{"minutes":180}""", "اسكتي تلت ساعة", """{"minutes":20}""")]
    [InlineData("sleep.hide", """{"minutes":93}""", "روحي اختفي ساعة وتلت", """{"minutes":80}""")]
    [InlineData("timer.start", """{"minutes":9000}""", "مؤقت تلت ساعة", """{"minutes":20}""")]
    // right already, or nothing to put right
    [InlineData("timer.start", """{"seconds":90}""", "عديلي دقيقة ونص", null)]
    [InlineData("timer.start", """{"minutes":1,"seconds":30}""", "عديلي دقيقة ونص", null)]
    [InlineData("hush.on", "{}", "اسكتي تلت ساعة", null)]
    [InlineData("reminder.set", """{"text":"x","at":"21:30"}""", "ذكريني بعد تلت ساعة", null)]
    [InlineData("reminder.set", """{"text":"x","inMinutes":2}""", "ذكريني بعد دقيقة ونص", null)]   // whole minutes only
    [InlineData("reminder.set", """{"text":"رياضة","inMinutes":5}""", "ذكريني بعد شوي اعمل رياضة نص ساعة", null)]
    [InlineData("note.save", """{"text":"نمت تلت ساعة"}""", "سجلي نمت تلت ساعة", null)]
    [InlineData("timer.start", """{"minutes":9}""", "كيفك", null)]
    [InlineData("timer.start", """{"minutes":"x"}""", "مؤقت تلت ساعة", null)]
    [InlineData("sleep.hide", """{"minutes":5}""", "روحي اختفي دقيقتين", null)]                     // two is not allowed there: her five stays
    public void OnlyTheNumberIsPutRight(string tool, string args, string line, string? want) => Assert.Equal(want is null ? null : "0" + want, Right(line, null, (tool, args)));

    /// <summary>With twelve left: «زيدي المؤقت خمس دقايق» is seventeen, «نقصيه» seven.</summary>
    [Theory]
    [InlineData("زيدي المؤقت خمس دقايق", 17, null)]
    [InlineData("نقصي المؤقت خمس دقايق", 7, null)]
    [InlineData("مؤقت خمس دقايق", 50, """0{"minutes":5}""")]
    public void HerSumOnTheRunningTimer_Stays(string line, int hers, string? want) => Assert.Equal(want, Right(line, 12, ("timer.start", $$"""{"minutes":{{hers}}}""")));

    /// <summary>One length said and two calls that carry one: whose it is, is not sure. A call without one is no rival.</summary>
    [Fact]
    public void TwoLengthsToFill_AreLeftAlone()
    {
        const string timer = """{"minutes":55}""";
        Assert.Null(Right("مؤقت خمس وعشرين دقيقة واسكتي", null, ("timer.start", timer), ("hush.on", """{"minutes":55}""")));
        Assert.Equal("""1{"minutes":25}""", Right("اسكتي وحطي مؤقت خمس وعشرين دقيقة", null, ("hush.on", "{}"), ("timer.start", timer)));
    }
}
