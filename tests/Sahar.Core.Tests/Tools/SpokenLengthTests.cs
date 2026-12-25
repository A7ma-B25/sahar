using System.Text.Json;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Tools;

namespace Sahar.Core.Tests.Tools;

/// <summary>25/12 «تقوية العقل»: her local brain knows he wants a reminder and gets the number wrong («تلت ساعة» 180 minutes, «ساعة إلا ربع»
/// 525, «خمسة وتلاتين دقيقة» 55; 14 of 32 right). The length in his line is worked out exactly, and only the number is put right.</summary>
public sealed class SpokenLengthTests
{
    [Theory]
    [InlineData("ذكريني بعد تلت ساعة اطفي الفرن", 1200)]
    [InlineData("ذكريني بعد ساعة إلا ربع بالغسيل", 2700)]
    [InlineData("مؤقت خمسة وتلاتين دقيقة", 2100)]
    [InlineData("مؤقت خمسة وتلاتين دقيقة، وبسرعة", 2100)]
    [InlineData("ذكريني بعد ساعتين", 7200)]
    [InlineData("روحي اختفي ساعة وتلت", 4800)]
    [InlineData("عديلي دقيقة ونص!", 90)]
    [InlineData("timer for 10 minutes please", 600)]
    [InlineData("ذكريني بعد تلت ساعة اتصل عالرقم 304", 1200)]
    // none named, or not surely the one she needs: her number stays
    [InlineData("كيفك اليوم", 0)]
    [InlineData("ذكريني بعد ساعة", 0)]                              // she knows this one; «ساعة» is a watch too
    [InlineData("ذكريني اشتري ساعة بعد عشرين دقيقة", 0)]
    [InlineData("ذكريني بعد نص ساعة مؤقت ربع ساعة", 0)]             // two
    [InlineData("ذكريني الساعة 5 لمدة تلت ساعة", 0)]                // a clock time beside it
    [InlineData("ذكريني قبل المغرب تلت ساعة", 0)]                   // not from now
    [InlineData("ذكريني بربع ساعة", 0)]
    [InlineData("ذكريني بخمسة وعشرين دقيقة", 0)]                    // «عشرين دقيقة» is only its tail
    [InlineData("ذكريني بعد ساعة خمس مرات", 0)]                     // five times, not an hour and five
    [InlineData("تلات مرات", 0)]
    public void TheOneLengthHeNamed(string line, int seconds) =>
        Assert.Equal(seconds == 0 ? null : TimeSpan.FromSeconds(seconds), TimerInput.LengthIn(line));

    private static string Right(string tool, string args, string line, int? left = null)
    {
        var call = new ToolCall(tool, JsonDocument.Parse(args).RootElement, "x");
        var right = SpokenLength.Right(call, line, left);
        Assert.Equal((call.Tool, call.Why), (right.Tool, right.Why));
        if (right.Args.GetRawText() == args) Assert.Same(call, right);   // untouched: the very same call
        return right.Args.GetRawText();
    }

    [Theory]
    [InlineData("reminder.set", """{"text":"الفرن","inMinutes":180}""", "ذكريني بعد تلت ساعة اطفي الفرن", """{"text":"الفرن","inMinutes":20}""")]
    [InlineData("timer.start", """{"minutes":55,"label":"شغل"}""", "مؤقت خمسة وتلاتين دقيقة", """{"label":"شغل","minutes":35}""")]
    [InlineData("timer.start", """{"minutes":15}""", "عديلي دقيقة ونص", """{"seconds":90}""")]
    [InlineData("hush.on", """{"minutes":180}""", "اسكتي تلت ساعة", """{"minutes":20}""")]
    [InlineData("sleep.hide", """{"minutes":93}""", "روحي اختفي ساعة وتلت", """{"minutes":80}""")]
    // right already, or nothing to put right
    [InlineData("timer.start", """{"seconds":90}""", "عديلي دقيقة ونص", """{"seconds":90}""")]
    [InlineData("timer.start", """{"minutes":1,"seconds":30}""", "عديلي دقيقة ونص", """{"minutes":1,"seconds":30}""")]
    [InlineData("hush.on", "{}", "حطي مؤقت تلت ساعة واسكتي", "{}")]
    [InlineData("reminder.set", """{"text":"x","at":"21:30"}""", "ذكريني بعد تلت ساعة", """{"text":"x","at":"21:30"}""")]
    [InlineData("reminder.set", """{"text":"x","inMinutes":2}""", "ذكريني بعد دقيقة ونص", """{"text":"x","inMinutes":2}""")]   // whole minutes only
    [InlineData("note.save", """{"text":"نمت تلت ساعة"}""", "سجلي نمت تلت ساعة", """{"text":"نمت تلت ساعة"}""")]
    [InlineData("timer.start", """{"minutes":9}""", "كيفك", """{"minutes":9}""")]
    [InlineData("timer.start", """{"minutes":"x"}""", "مؤقت تلت ساعة", """{"minutes":"x"}""")]
    public void OnlyTheNumberIsPutRight(string tool, string args, string line, string want) => Assert.Equal(want, Right(tool, args, line));

    /// <summary>«زيدي المؤقت خمس دقايق» with twelve left: seventeen is what he meant.</summary>
    [Fact]
    public void AddedToTheRunningTimer_Stays()
    {
        Assert.Equal("""{"minutes":17}""", Right("timer.start", """{"minutes":17}""", "زيدي المؤقت خمس دقايق", 12));
        Assert.Equal("""{"minutes":5}""", Right("timer.start", """{"minutes":50}""", "مؤقت خمس دقايق", 12));
    }
}
