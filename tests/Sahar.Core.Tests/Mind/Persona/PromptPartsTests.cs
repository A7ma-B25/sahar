using Sahar.Core.Mind;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Mind.Persona;

/// <summary>0.26.1 (#3): she knows she wrote in her diary today — the COUNT reaches both brains, never a word of it.</summary>
public sealed class PromptPartsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-diaryline-").FullName;
    private static readonly DateOnly Today = new(2026, 12, 10);
    private const string Secret1 = "زعلان من أخوه سامر", Secret2 = "نهار طويل بالمستشفى";
    private const string Line2 = "دفترك إنتِ: كتبتي فيه اليوم ملاحظتين، وهو بس بيفتحه.";

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private JournalStore Journal() => new(
        new SecretBox(Path.Combine(_dir, "life", "journal"), new TestKeyWrap()), new SecretBox(Path.Combine(_dir, "life"), new TestKeyWrap()));

    private JournalStore TwoNotes()
    {
        var j = Journal();
        var at = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.FromHours(3));
        Assert.True(j.AddNote(Today, at, Secret1));
        Assert.True(j.AddNote(Today, at.AddHours(1), Secret2));
        return j;
    }

    private static Situation Sit(int notes) => SituationRules.From(
        new SituationInputs(new DateTimeOffset(2026, 12, 10, 14, 0, 0, TimeSpan.FromHours(3))) { DiaryNotesToday = notes }, new SaharSettings());

    [Fact]
    public void DiaryCount_AppearsAsCountOnly()
    {
        var j = TwoNotes();
        var sit = Sit(j.NoteCount(Today));
        Assert.Equal(2, sit.DiaryNotesToday);

        var local = PromptBuilder.Build("P", [], "", sit, "chat", "كتبتي بدفترك اليوم؟")[^1].Content;
        var messages = OnlinePrompt.Build("P", [], "", sit, "كتبتي بدفترك اليوم؟");
        var online = messages[0].Content;
        Assert.DoesNotContain("ملاحظتين", messages[^1].Content);   // beside his words it read as his own diary
        Assert.Contains("\"diaryNotesToday\":2", local);   // 0.27: the number alone; the sentence made plain talk open his notes
        Assert.DoesNotContain(Line2, local);
        Assert.Contains(Line2, online);
        foreach (var prompt in new[] { local, online })
        {
            Assert.DoesNotContain(Secret1, prompt);
            Assert.DoesNotContain(Secret2, prompt);
            Assert.DoesNotContain("سامر", prompt);
        }
    }

    [Theory]
    [InlineData(1, "دفترك إنتِ: كتبتي فيه اليوم ملاحظة وحدة، وهو بس بيفتحه.")]
    [InlineData(2, "دفترك إنتِ: كتبتي فيه اليوم ملاحظتين، وهو بس بيفتحه.")]
    [InlineData(3, "دفترك إنتِ: كتبتي فيه اليوم 3 ملاحظات، وهو بس بيفتحه.")]
    [InlineData(10, "دفترك إنتِ: كتبتي فيه اليوم 10 ملاحظات، وهو بس بيفتحه.")]
    [InlineData(11, "دفترك إنتِ: كتبتي فيه اليوم 11 ملاحظة، وهو بس بيفتحه.")]
    public void DiaryCount_WordedForOpenN(int n, string line) => Assert.Equal(line, PromptBuilder.DiaryLine(Sit(n)));

    /// <summary>0.27 (owner: «كنت عم اسالها شو عم تعملي تفتح الملاحظات»): «أنا كتبت… ملاحظات» beside his words read as his own,
    /// so plain talk opened his notes: the real model, 22 of 22. It stays out unless he asks about her diary (online), and is
    /// never in the local prompt.</summary>
    [Theory]
    [InlineData("شو عم تعملي", false)]
    [InlineData("شو عم تعملي؟", false)]
    [InlineData("كيف كان يومك", false)]
    [InlineData("شو الأخبار", false)]
    [InlineData("what are you doing", false)]
    [InlineData("كتبتي بدفترك اليوم؟", true)]
    [InlineData("مين بيفتح دفترك", true)]
    [InlineData("شو كتبتي اليوم؟", true)]
    [InlineData("did you write in your diary?", true)]
    public void DiaryLine_OnlyWhenHeAsksAboutIt(string line, bool online)
    {
        var sit = Sit(7);
        var local = PromptBuilder.Build("P", [], "", sit, "chat", line)[^1].Content;
        Assert.DoesNotContain("بدفتري", local);
        Assert.DoesNotContain("ملاحظات", local);
        Assert.Equal(online, OnlinePrompt.Build("P", [], "", sit, line)[0].Content.Contains("دفترك إنتِ", StringComparison.Ordinal));
        Assert.DoesNotContain("كتبتي فيه", OnlinePrompt.Build("P", [], "", sit, line)[^1].Content);
    }

    /// <summary>Live, 2026-12-03: «مين بيفتح دفترك؟» got «دفترَك» back. Her rules show both answers in her own voice, and a day
    /// with nothing written says so.</summary>
    [Fact]
    public void OnlineDiary_ShowsHerOwnVoice()
    {
        var system = OnlinePrompt.Build("P", [], "", Sit(2), "مين بيفتح دفترك؟")[0].Content;
        Assert.Contains("«مين بيفتح دفترك؟» → «إنت بس بتفتح دفتري»", system);
        Assert.Contains("«كتبتي بدفترك اليوم؟» → «إي، كتبت بدفتري»", system);
        Assert.Contains("ما كتبتي فيه شي اليوم", OnlinePrompt.Build("P", [], "", Sit(0), "كتبتي بدفترك اليوم؟")[0].Content);
    }

    /// <summary>0.27: that the diary is hers is said in the system part (her own rules), where it cannot read as his words.</summary>
    [Fact]
    public void Prefix_SaysTheDiaryIsHers_AndWhatSheIsDoingIsTalk()
    {
        var p = PromptBuilder.Prefix("P", Sahar.Core.Mind.Tools.ToolCatalog.All);
        Assert.Contains("diaryNotesToday", p);
        Assert.Contains("دفترك مو ملاحظاته", p);
        Assert.Contains("«شو عم تعملي؟» → {\"actions\":[]", p);
    }

    [Fact]
    public void DiaryCount_NoNotes_NoLine()
    {
        Assert.Equal(0, Journal().NoteCount(Today));
        var sit = Sit(0);
        Assert.DoesNotContain("دفتري", PromptBuilder.Build("P", [], "", sit, "chat", "هاي")[^1].Content);
        Assert.DoesNotContain("دفتري", OnlinePrompt.Build("P", [], "", sit, "هاي")[^1].Content);
    }

    [Fact]
    public void NoteCount_IsPerDay() => Assert.Equal(0, TwoNotes().NoteCount(Today.AddDays(1)));
}
