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
    private const string Line2 = "كاتبة اليوم 2 ملاحظات بدفتري، والدفتر إلو هو بس يفتحه";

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
        var online = OnlinePrompt.Build("P", [], "", sit, "كتبتي بدفترك اليوم؟")[^1].Content;
        foreach (var prompt in new[] { local, online })
        {
            Assert.Contains(Line2, prompt);
            Assert.Contains("2", prompt);
            Assert.Contains("دفتري", prompt);
            Assert.DoesNotContain(Secret1, prompt);
            Assert.DoesNotContain(Secret2, prompt);
            Assert.DoesNotContain("سامر", prompt);
        }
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
