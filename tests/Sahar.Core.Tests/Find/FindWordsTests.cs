using System.Reflection;
using Sahar.Core.Find;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Find;

/// <summary>0.32.1 B5: what she says for each way a find ends.</summary>
public class FindWordsTests
{
    private static IEnumerable<string> Codes() =>
        typeof(FindCode).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (string)f.GetValue(null)!);

    private static IEnumerable<string> All() =>
        typeof(FindWords).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.FieldType == typeof(string)).Select(f => (string)f.GetValue(null)!)
            .Concat([FindWords.Reading(6), FindWords.Late(12345)]).Concat(Codes().Select(c => FindWords.For(c, Gender.Female)));

    [Fact]
    public void EveryCode_HasWords()
    {
        foreach (var code in Codes())
        {
            Assert.False(string.IsNullOrWhiteSpace(FindWords.For(code, Gender.Male)), code);
            Assert.Equal(FindWords.For(code, Gender.Male), FindWords.For(code, Gender.Unknown));
        }
        Assert.Equal(FindWords.Blocked, FindWords.For(FindCode.Blocked, Gender.Male));
        Assert.Equal(FindWords.FromLink, FindWords.For(FindCode.Refused, Gender.Male));
        Assert.Equal(FindWords.LateNothing, FindWords.For(FindCode.Time, Gender.Male));
    }

    [Fact]
    public void EnglishDigitsOnly()
    {
        Assert.Equal("عم اقرا 6 صفحات…", FindWords.Reading(6));
        Assert.Equal("الوقت خلص. هاد يلي تأكدت منو لهلق من 12345 صفحات.", FindWords.Late(12345));
        Assert.All(All(), s => Assert.DoesNotContain(s, c => c is >= '٠' and <= '٩' or >= '۰' and <= '۹'));
    }

    [Fact]
    public void NoneNothingBlockedOffline_AreDifferent()
    {
        string[] four = [FindCode.None, FindCode.Nothing, FindCode.Blocked, FindCode.Offline];
        Assert.Equal(4, four.Select(c => FindWords.For(c, Gender.Male)).Distinct().Count());
        Assert.Equal(Codes().Count(), Codes().Select(c => FindWords.For(c, Gender.Male)).Distinct().Count());
    }

    [Fact]
    public void ChromeKept_IsTrue_SavedButNotLearned()
    {
        // spec §12 #5: a Chrome answer is saved in the chat (encrypted), never learned from
        Assert.DoesNotContain("ما حفظت", FindWords.ChromeKept);
        Assert.Contains("محفوظ", FindWords.ChromeKept);
        Assert.Contains("ما بتعلّم", FindWords.ChromeKept);
    }

    [Fact]
    public void History_KeepsWhatSheSaid()
    {
        // review I4b: a block, no results, no net or the cap is never saved as «دوّرتلك… وعطيتك جواب مع روابط»
        foreach (var code in new[] { FindCode.Blocked, FindCode.None, FindCode.Offline, FindCode.Time, FindCode.NoGate })
            Assert.Equal(FindWords.For(new FindAnswer(code, [], [])), FindWords.History(new FindAnswer(code, [], []), answered: false, chrome: false));
        var ok = new FindAnswer(FindCode.Ok, [new FindItem(1, "q", "t")], []);
        Assert.Equal(FindWords.HistoryKept, FindWords.History(ok, answered: true, chrome: false));
        Assert.Equal(FindWords.ChromeKept, FindWords.History(ok, answered: true, chrome: true));
    }

    [Theory]
    [InlineData("password-field", FindWords.ChromePrivate)]
    [InlineData("password-manager", FindWords.ChromePrivate)]
    [InlineData("bank", FindWords.ChromePrivate)]
    [InlineData("login", FindWords.ChromePrivate)]
    [InlineData("private", FindWords.ChromePrivate)]
    [InlineData("blocked", FindWords.ChromeBlocked)]
    [InlineData("not-web", FindWords.ChromeEmpty)]
    [InlineData("changed", FindWords.ChromeEmpty)]
    [InlineData("unsure", FindWords.ChromeEmpty)]
    public void ChromeRefusal_SaysWhy(string rule, string line)
    {
        // review I3: a Chrome rule's refusal was «refused», said as «البحث بس لصاحبي، ومن عنده»
        Assert.Equal(line, FindWords.For(ChromeRules.Code(rule), Gender.Male));
        Assert.Contains("متخفّي", FindWords.ChromePrivate);   // an Incognito window has no payment or password in it
    }

    [Fact]
    public void ChromeMissing_AndTimeWithNoLinks_AreTrue()
    {
        // review M9: Chrome not installed has its own line; time with nothing to show never points at links
        Assert.Equal(FindWords.ChromeMissing, FindWords.For(FindCode.ChromeMissing, Gender.Male));
        Assert.Equal(FindWords.TimeUp, FindWords.For(new FindAnswer(FindCode.Time, [], [])));
        Assert.Equal(FindWords.LateNothing, FindWords.For(new FindAnswer(FindCode.Time, [], [new FindSource("https://a.example/", "a", null)])));
        Assert.Equal(FindWords.TimeUp, FindWords.History(new FindAnswer(FindCode.Time, [], []), answered: false, chrome: true));
    }

    [Fact]
    public void NoGate_HasItsOwnTrueLine()
    {
        // review I4b: her safe window could not be checked, so she did not search: the search engine did nothing
        var line = FindWords.For(FindCode.NoGate, Gender.Male);
        Assert.NotEqual(FindWords.ChromeEmpty, line);
        Assert.DoesNotContain("محرك", line);
        Assert.Contains("ما دوّرت", line);
    }

    [Fact]
    public void ToAWoman_OnlyTheWordsToHerChange()
    {
        // «افتح» in these lines is hers («ما زبط افتح…», the setting's own name): it never turns into «افتحي»
        Assert.Equal("ما زبط افتح شباك البحث. جرّبي مرة تانية.", FindWords.For(FindCode.NoWindow, Gender.Female));
        Assert.Equal("«محلي فقط» شغّال. إذا بدك دوّر، شغّلي «اسمحيلي افتح صفحات الويب» من الإعدادات.", FindWords.For(FindCode.LocalOnly, Gender.Female));
        Assert.Equal(FindWords.NoWindow, FindWords.For(FindCode.NoWindow, Gender.Male));
    }
}
