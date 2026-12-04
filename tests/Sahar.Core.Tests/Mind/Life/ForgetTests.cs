using System.Text;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Mind.Life;

/// <summary>0.26 «انسي كل شي» (owner 30/11): it erases only what is about him — her memory of him and the diary she wrote
/// from his days — and never what she acquired herself (the life box: «شو تغيّر فيني», later her skills, library and
/// looks). The diary then starts a new first page with one fixed line, written by code.</summary>
public sealed class ForgetTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-forget-").FullName;
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 11, 0, 0, TimeSpan.FromHours(3));
    private static readonly DateOnly Today = new(2026, 12, 10);
    private string Mind => Path.Combine(_dir, "mind");
    private string Life => Path.Combine(_dir, "life");
    private string Jobs => Path.Combine(_dir, "jobs");

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private JournalStore Journal() => new(new SecretBox(JournalStore.DiaryFolder(Life), new TestKeyWrap()), new SecretBox(Life, new TestKeyWrap()));

    private void Fill()
    {
        new SecretBox(Mind, new TestKeyWrap()).Write("store", "his things"u8);
        var j = Journal();
        Assert.True(j.Write(Today.AddDays(-1), new JournalOut("صفحة امبارح عنو", "ملخّص", []), Now.AddDays(-1), false));
        Assert.True(j.AddNote(Today, Now, "ملاحظة الصبح"));
        Assert.True(j.AddUsed(Today, 120));
        new SecretBox(Life, new TestKeyWrap()).Write(JournalStore.ChangesName, "[]"u8);
    }

    [Fact]
    public void Forget_ErasesDiary_KeepsHers()
    {
        Fill();
        DataEraser.ForgetAll(Mind, Life, Now, english: false, new TestKeyWrap());
        Assert.False(Directory.Exists(Mind));
        var j = Journal();
        Assert.Null(j.Day(Today.AddDays(-1)));
        Assert.Equal([Today], j.Days());
        Assert.Empty(j.Day(Today)!.Notes);
        Assert.Equal(120, j.UsedOn(Today));                 // her own budget counter stays
    }

    [Fact]
    public void Forget_TouchesOnlyHisData()
    {
        Fill();
        var lifeBox = new SecretBox(Life, new TestKeyWrap());
        var before = lifeBox.Names().Order().ToList();
        Assert.Contains(JournalStore.ChangesName, before);
        DataEraser.ForgetAll(Mind, Life, Now, english: false, new TestKeyWrap());
        Assert.Equal(before, new SecretBox(Life, new TestKeyWrap()).Names().Order().ToList());
        Assert.Equal("[]", Encoding.UTF8.GetString(new SecretBox(Life, new TestKeyWrap()).Read(JournalStore.ChangesName)!));
        Assert.True(File.Exists(Path.Combine(Life, SecretBox.KeyFile)));   // her key was never touched
    }

    [Theory]
    [InlineData(false, "بلّشت دفتر جديد اليوم.")]
    [InlineData(true, "I started a new diary today.")]
    public void Forget_NewFirstPage_FixedLineOnly(bool english, string line)
    {
        Fill();
        DataEraser.ForgetAll(Mind, Life, Now, english, new TestKeyWrap());
        var page = Journal().Day(Today)!;
        Assert.Equal(line, page.Opening);
        Assert.Null(page.Entry);
        Assert.Null(page.WrittenAt);
        Assert.Empty(page.Notes);
        Assert.Null(Journal().Summary(Today));
        // Tonight's page can still be written under it.
        Assert.True(Journal().Write(Today, new JournalOut("صفحة الليلة", "", []), Now.AddHours(10), false));
        Assert.Equal(line, Journal().Day(Today)!.Opening);
    }

    [Fact]
    public void Forget_ShredsTheDiaryKeyFirst()
    {
        Fill();
        var order = new List<string>();
        DataEraser.ForgetAll(Mind, Life, Now, false, new TestKeyWrap(), order.Add);
        Assert.Equal(SecretBox.KeyFile, order[0]);
        int diaryKey = order.IndexOf(SecretBox.KeyFile, 1);
        Assert.True(diaryKey > 0);
        Assert.StartsWith(JournalStore.DayPrefix, order[diaryKey + 1]);
    }

    private void FillJobs()
    {
        var job = new JobLedger(new SecretBox(Jobs, new TestKeyWrap()), () => Now).Add("research", "سؤاله", 10);
        new JobsPending(Jobs).Seen(job.Id, JobState.Queued);
        Assert.True(JobsPending.WakeAtBoot(new SaharSettings { MindEnabled = true }, Jobs));
    }

    [Fact]
    public void Forget_ErasesResearch()
    {
        Fill();
        FillJobs();
        DataEraser.ForgetAll(Mind, Life, Now, false, new TestKeyWrap(), jobsFolder: Jobs);
        Assert.Empty(new JobLedger(new SecretBox(Jobs, new TestKeyWrap()), () => Now).All());
        Assert.False(JobsPending.WakeAtBoot(new SaharSettings { MindEnabled = true }, Jobs));
        Assert.False(Directory.Exists(Jobs));
        Assert.Equal([Today], Journal().Days());   // the new first page is still made
    }

    [Fact]
    public void Forget_ShredsTheJobsKeyFirst()
    {
        Fill();
        FillJobs();
        var order = new List<string>();
        DataEraser.ForgetAll(Mind, Life, Now, false, new TestKeyWrap(), order.Add, jobsFolder: Jobs);
        int job = order.FindIndex(n => n.StartsWith(JobLedger.Prefix, StringComparison.Ordinal));
        Assert.True(job > 0);
        Assert.Equal(3, order.Count(n => n == SecretBox.KeyFile));   // hers of him, the diary's, the jobs'
        Assert.True(order.LastIndexOf(SecretBox.KeyFile) < job);
    }

    [Fact]
    public void Forget_Research_TouchesNothingElse()
    {
        Fill();
        FillJobs();
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "{}");
        foreach (var other in new[] { "jobs2", "learn", "voice", "relay" })
        {
            Directory.CreateDirectory(Path.Combine(_dir, other));
            File.WriteAllText(Path.Combine(_dir, other, "mine.txt"), "x");
        }
        DataEraser.ForgetAll(Mind, Life, Now, false, new TestKeyWrap(), learnFolder: Path.Combine(_dir, "learn"), jobsFolder: Jobs);
        Assert.False(Directory.Exists(Jobs));
        Assert.True(File.Exists(Path.Combine(_dir, "settings.json")));
        foreach (var other in new[] { "jobs2", "learn", "voice", "relay" })
            Assert.True(File.Exists(Path.Combine(_dir, other, "mine.txt")), other);
    }

    [Fact]
    public void Forget_WithoutAJobsFolder_LeavesTheResearch()
    {
        Fill();
        FillJobs();
        DataEraser.ForgetAll(Mind, Life, Now, false, new TestKeyWrap());
        Assert.Single(new JobLedger(new SecretBox(Jobs, new TestKeyWrap()), () => Now).All());
    }
}
