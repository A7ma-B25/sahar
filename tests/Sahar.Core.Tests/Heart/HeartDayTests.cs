using Sahar.Core.Heart;

namespace Sahar.Core.Tests.Heart;

/// <summary>0.26 «دفتري» (spec §4.1): her heart remembers its day — event ids and feelings, never text.</summary>
public sealed class HeartDayTests : IDisposable
{
    private static readonly TimeSpan Off = TimeSpan.FromHours(3);
    private static readonly DateTimeOffset T0 = new(2026, 12, 10, 10, 0, 0, Off);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sahar-heartday-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private static Appraisal Table() => Appraisal.Parse("""
        {"events":{
          "a":{"joy":0.75}, "a2":{"joy":0.1}, "b":{"pride":0.9}, "c":{"curiosity":0.6},
          "j":{"joy":1,"pride":-1}, "p":{"pride":1,"joy":-1},
          "down":{"joy":-0.5}, "up":{"joy":0.5334}, "nudge":{"joy":0.2}
        }}
        """);

    private static HeartEngine New(DateTimeOffset? at = null) => new(Table(), at ?? T0);

    [Fact]
    public void Day_MarksDominantChanges()
    {
        var h = New();
        Assert.Empty(h.Day);
        h.Post("a", T0);
        h.Post("a2", T0);   // joy stays on top: no new mark
        h.Post("b", T0);
        h.Post("c", T0);    // not on top, but crosses 0.5 upward
        Assert.Equal([Feeling.Joy, Feeling.Pride, Feeling.Curiosity], h.Day.Select(m => m.Feeling));
        Assert.Equal(["a", "b", "c"], h.Day.Select(m => m.Event));
        Assert.Equal(new TimeOnly(10, 0), h.Day[0].At);
        Assert.Equal(0.75f, h.Day[0].Value, 3);
    }

    [Fact]
    public void Day_KeepsForty()
    {
        var h = New();
        for (int i = 0; i < 50; i++) h.Post(i % 2 == 0 ? "j" : "p", T0.AddSeconds(i));
        Assert.Equal(HeartDay.Kept, h.Day.Count);
        Assert.Equal(40, HeartDay.Kept);
        Assert.Equal(new TimeOnly(10, 0, 49), h.Day[^1].At);   // the newest are kept
    }

    [Fact]
    public void Day_ResetsAtMidnight()
    {
        var late = new DateTimeOffset(2026, 12, 10, 23, 50, 0, Off);
        var h = New(late);
        h.Post("a", late);
        Assert.Single(h.Day);
        h.Tick(late.AddMinutes(20));
        Assert.All(h.Day, m => Assert.Equal(0, m.At.Hour));
        Assert.DoesNotContain(h.Day, m => m.Event == "a");
    }

    [Fact]
    public void Day_SurvivesSaveLoad()
    {
        var path = Path.Combine(_dir, "heart.json");
        var h = New();
        h.Post("a", T0);
        h.Post("b", T0);
        Assert.True(HeartStore.Save(path, h, T0));
        Assert.Contains("\"day\"", File.ReadAllText(path));
        var back = HeartStore.Load(path, T0, Table());
        Assert.Equal(h.Day, back.Day);
        var nextDay = HeartStore.Load(path, T0.AddDays(1), Table());
        Assert.DoesNotContain(nextDay.Day, m => m.Event is "a" or "b");
    }

    [Fact]
    public void Day_DropsUnknownEventsOnLoad()
    {
        var path = Path.Combine(_dir, "heart.json");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, """{"savedAt":"2026-12-10T10:00:00+03:00","day":{"date":"2026-12-10","marks":[{"at":"09:00:00","f":"joy","v":0.8,"ev":"his secret text"},{"at":"09:30:00","f":"pride","v":0.9,"ev":"b"}]}}""");
        var h = HeartStore.Load(path, T0, Table());
        Assert.Equal(["b"], h.Day.Select(m => m.Event));
    }

    [Fact]
    public void Notable_FiresOncePerRise()
    {
        var h = New();
        var fired = new List<(Feeling F, float V, string Ev)>();
        h.Notable += (f, v, ev) => fired.Add((f, v, ev));
        h.Post("a", T0);        // joy 0.75: fires
        h.Post("nudge", T0);    // 0.8: no
        h.Post("down", T0);     // 0.4: re-armed
        h.Post("up", T0);       // ≈ 0.72: fires again
        Assert.Equal(2, fired.Count(x => x.F == Feeling.Joy));
        Assert.Equal(0.75f, fired[0].V, 3);
        Assert.InRange(fired[^1].V, 0.71f, 0.73f);
        Assert.Equal(["a", "up"], fired.Where(x => x.F == Feeling.Joy).Select(x => x.Ev));   // 24/12: what moved it, never the last thing that happened
    }
}
