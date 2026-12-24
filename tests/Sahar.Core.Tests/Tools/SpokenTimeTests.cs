using Sahar.Core.Chat;
using Sahar.Core.Tools;

namespace Sahar.Core.Tests.Tools;

/// <summary>1ج #35: a length as he says it («خمس دقايق», «ساعة ونص»), for the timer and for «اسكتي».</summary>
public sealed class SpokenTimeTests
{
    [Theory]
    [InlineData("خمس دقايق", 300)]
    [InlineData("خمسة دقايق", 300)]
    [InlineData("عشر دقايق", 600)]
    [InlineData("تلت دقايق", 180)]          // three, not a third
    [InlineData("تلت ساعة", 1200)]
    [InlineData("ساعة ونص", 5400)]
    [InlineData("ساعة و نص", 5400)]
    [InlineData("ساعتين وربع", 8100)]
    [InlineData("ساعة إلا ربع", 2700)]
    [InlineData("دقيقة ونص", 90)]
    [InlineData("خمسة وعشرين دقيقة", 1500)]
    [InlineData("خمس وعشرين", 1500)]
    [InlineData("ساعة و 20 دقيقة", 4800)]
    [InlineData("ساعة وعشر دقايق", 4200)]
    [InlineData("ساعة وعشرة", 4200)]
    [InlineData("3 ساعات ونص", 12600)]
    [InlineData("وحدة", 60)]
    [InlineData("ساعة وحدة", 3600)]         // one hour, not an hour and a minute
    [InlineData("ساعة واحدة", 3600)]
    [InlineData("دقيقة وحدة", 60)]
    [InlineData("ساعة وحدة ونص", 5400)]
    [InlineData("1h 30m", 5400)]
    [InlineData("ربع ساعة", 900)]
    [InlineData("25", 1500)]
    [InlineData("5د", 300)]
    public void ALengthInWords(string said, int seconds) => Assert.Equal(TimeSpan.FromSeconds(seconds), TimerInput.ParseDuration(said));

    [Theory]
    [InlineData("")]
    [InlineData("شوي")]
    [InlineData("نص")]
    [InlineData("خمس ست دقايق")]
    [InlineData("20 ساعة")]                 // over 600 minutes
    [InlineData("ساعة إلا ساعتين")]
    [InlineData("5 10")]
    [InlineData("للساعة 5")]
    public void NotALength(string said) => Assert.Null(TimerInput.ParseDuration(said));

    [Theory]
    [InlineData("مؤقت خمس دقايق", 300)]
    [InlineData("مؤقت ساعة ونص", 5400)]
    public void Timer(string line, int seconds)
    {
        var c = ChatCommands.Parse(line);
        Assert.False(c.OutOfRange);
        Assert.Equal(TimeSpan.FromSeconds(seconds), ChatReply.TimerLength(c));
    }

    [Theory]
    [InlineData("اسكتي ربع ساعة", 15)]
    [InlineData("اسكتي ساعة ونص", 90)]
    [InlineData("اسكتي عشر دقايق", 10)]
    public void Hush_ForThatLong(string line, int minutes) =>
        Assert.Equal(new ChatCommand(ChatKind.Hush, HushFor: TimeSpan.FromMinutes(minutes)), ChatCommands.Parse(line));

    /// <summary>A time she could not read never becomes silence without an end: her brain (or «ما فهمت») takes the line.</summary>
    [Theory]
    [InlineData("اسكتي للساعة 5")]
    [InlineData("اسكتي للساعة خمسة")]
    [InlineData("اسكتي 20 ساعة")]
    public void Hush_TimeNotUnderstood_IsNotForEver(string line) => Assert.Equal(ChatKind.Unknown, ChatCommands.Parse(line).Kind);

    [Theory]
    [InlineData("اسكتي")]
    [InlineData("اسكتي شوي")]
    [InlineData("اسكتي لو سمحتي")]
    [InlineData("اسكتي يا ست الكل")]         // a lady, not six
    public void Hush_NoTimeSaid_StaysAsBefore(string line) => Assert.Equal(new ChatCommand(ChatKind.Hush), ChatCommands.Parse(line));
}
