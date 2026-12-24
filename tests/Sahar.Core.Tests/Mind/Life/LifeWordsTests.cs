using Sahar.Core.Heart;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Mind.Life;

/// <summary>1ج (owner 24/12, «مذكرات ناشفة… ألغاز»): her diary is written from sentences about what happened, never from
/// an event's code or a tool's name (she took «user.back» for a perfume and «thrown» for something of hers).</summary>
public class LifeWordsTests
{
    private static readonly MindAddress Him = new(Gender.Male, "سامي"), Her = new(Gender.Female, "ليلى"), NoName = new(Gender.Unknown, null);

    private static bool Latin(string s) => s.Any(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z');

    /// <summary>Every event her heart knows (and the two its day adds): a new row in heart.json without words fails here.</summary>
    [Fact]
    public void EveryHeartEvent_HasItsOwnSentence()
    {
        string[] all = [.. Appraisal.Default.Events, HeartDay.TimeEvent, HeartDay.CalmEvent];
        foreach (var who in new[] { Him, Her, NoName })
        {
            var arabic = all.Select(ev => LifeWords.Event(ev, Feeling.Calm, who, english: false)).ToList();
            var english = all.Select(ev => LifeWords.Event(ev, Feeling.Calm, who, english: true)).ToList();
            Assert.All(arabic, s => Assert.False(Latin(s), s));
            Assert.All([.. arabic, .. english], s => { Assert.True(s.Length > 5, s); Assert.Equal(-1, s.IndexOfAny(['{', '}', '|'])); });
            Assert.Equal(all.Length, arabic.Distinct().Count());
            Assert.Equal(all.Length, english.Distinct().Count());
            Assert.DoesNotContain(LifeWords.Event("no.such", Feeling.Calm, who, false), arabic);
        }
    }

    [Fact]
    public void Event_NamesHim_AndAgreesWithHim()
    {
        Assert.StartsWith("سامي رجع ", LifeWords.Event("user.back", Feeling.Joy, Him, false));
        Assert.StartsWith("ليلى رجعت ", LifeWords.Event("user.back", Feeling.Joy, Her, false));
        Assert.StartsWith("هو رجع ", LifeWords.Event("user.back", Feeling.Joy, NoName, false));
        Assert.StartsWith("she ", LifeWords.Event("user.back", Feeling.Joy, new(Gender.Female, " "), true));
        // a name is only a name: it never becomes a form or a second line
        Assert.DoesNotContain('\n', LifeWords.Event("user.back", Feeling.Joy, new(Gender.Male, "سا\nمي"), false));
    }

    /// <summary>24/12: she read 13:05 as «تلاتة وخمس دقايق» on her page: the hour comes the way people say it, to five minutes.</summary>
    [Theory]
    [InlineData("13:05", "وحدة وخمسة الضهر", "1:05 PM")]
    [InlineData("08:40", "تسعة إلا تلت الصبح", "8:40 AM")]
    [InlineData("10:15", "عشرة وربع الصبح", "10:15 AM")]
    [InlineData("16:20", "أربعة وتلت العصر", "4:20 PM")]
    [InlineData("21:10", "تسعة وعشرة بالليل", "9:10 PM")]
    [InlineData("18:30", "ستة ونص المسا", "6:30 PM")]
    [InlineData("12:00", "تنعش الضهر", "12:00 PM")]
    [InlineData("23:58", "تنعش بالليل", "11:58 PM")]
    [InlineData("00:36", "تنعش ونص وخمسة بالليل", "12:36 AM")]
    [InlineData("11:46", "تنعش إلا ربع الصبح", "11:46 AM")]
    [InlineData("11:58", "تنعش الضهر", "11:58 AM")]   // 0.42.1: the part of the day is that of the hour she says
    [InlineData("11:59", "تنعش الضهر", "11:59 AM")]
    [InlineData("03:59", "أربعة الصبح", "3:59 AM")]
    [InlineData("14:58", "تلاتة العصر", "2:58 PM")]
    [InlineData("23:59", "تنعش بالليل", "11:59 PM")]
    public void At_AsPeopleSayTheHour(string time, string arabic, string english)
    {
        var t = TimeOnly.Parse(time, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(arabic, LifeWords.At(t, english: false));
        Assert.Equal(english, LifeWords.At(t, english: true));
    }

    /// <summary>Time alone moved her: what time does depends on the feeling it left.</summary>
    [Fact]
    public void Time_SaysWhatPassed()
    {
        string T(Feeling f) => LifeWords.Event(HeartDay.TimeEvent, f, Him, false);
        Assert.Equal(4, new[] { T(Feeling.Missing), T(Feeling.Boredom), T(Feeling.Sleepy), T(Feeling.Calm) }.Distinct().Count());
        Assert.Equal("اشتقتلو", T(Feeling.Missing));   // it comes back by itself while he sits at the laptop: never «غايب»
    }

    /// <summary>Without a name the sentence still reads right (it came out «من حكي هو»), and none says more than happened.</summary>
    [Theory]
    [InlineData("his.distress", "حسّيت من حكيو إنو هو متضايق", "I could tell from his words that he was having a hard time")]
    [InlineData("saw.stuck", "هو علق بشي عالشاشة وشفتو", "I saw that he was stuck on something on the screen")]
    [InlineData("saw.new", "شفتو عم يعمل شي عالشاشة لأول مرة اليوم", "I saw him doing something on the screen he had not done yet today")]
    [InlineData("celebrate", "خلص مؤقت طويل واحتفلت", "a long timer ended and I celebrated")]
    [InlineData("reminder", "إجا وقت تذكير", "a reminder came due")]
    public void Event_WithNoName_AndNoMoreThanHappened(string id, string arabic, string english)
    {
        Assert.Equal(arabic, LifeWords.Event(id, Feeling.Calm, NoName, false));
        Assert.Equal(english, LifeWords.Event(id, Feeling.Calm, NoName, true));
    }

    /// <summary>Her brain's own tools are logged when they are allowed, before they run: the words fit either end.</summary>
    [Fact]
    public void Did_SaysNoMoreThanTheLogKnows()
    {
        Assert.Equal("اشتغلتلو على صورة", LifeWords.Did("image.make", Him, false));
        Assert.Equal("اشتغلتلو على مقطع بصوتي", LifeWords.Did("voice.make", Him, false));
        Assert.Equal("فضّيت رفّي", LifeWords.Did("shelf.clear", Him, false));
        Assert.Equal("فتحتلو قائمة الألعاب", LifeWords.Did("games.open", Him, false));
    }

    /// <summary>Every tool of hers that is logged (her catalog's reads are not; her brain's own tools all are): a new tool
    /// without words fails here.</summary>
    [Fact]
    public void EveryToolThatActs_HasWords()
    {
        var other = LifeWords.Did("no.such", Him, false);
        foreach (var t in ToolCatalog.All.Where(t => !t.ReadOnly).Select(t => t.Name).Concat([MediaTools.Image.Name, MediaTools.Voice.Name, "research.decide", ResearchTool.Name, DeptTools.Name, DeptTools.ExamName]))
            foreach (var who in new[] { Him, Her })
            {
                var s = LifeWords.Did(t, who, false);
                Assert.False(Latin(s), s);
                Assert.Equal(-1, s.IndexOfAny(['{', '}', '|']));
                Assert.True(s != other, t);
                Assert.True(LifeWords.Did(t, who, true) != LifeWords.Did("no.such", who, true), t);
            }
        Assert.False(Latin(LifeWords.Did("mcp.notes.search", Him, false)));
        Assert.False(Latin(other));
    }
}
