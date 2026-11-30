using System.Numerics;
using Sahar.Core.Expressions;
using Sahar.Core.Life;
using Sahar.Core.Motion;

namespace Sahar.Core.Tests.Life;

public class VarietyTests
{
    // 0.25: the sheet's loops (#26 returns along its last segment, #34 runs back, #27 and #33 close; #37 the 0.8 patrol).
    private static readonly FlightPattern[] Loops = [FlightPattern.Zigzag, FlightPattern.FigureEight, FlightPattern.BigCircle, FlightPattern.DashAndStop, FlightPattern.TaskbarPatrol];

    private static LifeContext Ctx(bool video = false, bool music = false, bool resting = false, int hour = 14) =>
        new(false, video, music, false, false, false, hour, true, resting);

    private static Dictionary<LifeAction, int> Draw(LifeContext c, int n)
    {
        var rng = new Random(9);
        var d = Enum.GetValues<LifeAction>().ToDictionary(a => a, _ => 0);
        for (int i = 0; i < n; i++) d[LifeChooser.Choose(c, _ => 1f, rng)]++;
        return d;
    }

    [Fact]
    public void Flight_LoopsReturnHome()
    {
        foreach (var p in Loops) Assert.True(FlightPath.Offset(p, 1f, 80).Length() < 0.5f, $"{p}");
        foreach (var p in Enum.GetValues<FlightPattern>()) Assert.True(FlightPath.Offset(p, 0f, 80).Length() < 0.01f, $"{p} start");
    }

    [Fact]
    public void Flight_StaysWithinBound()   // 0.25: in body widths — the longest (#30, 440 sheet units) is under 16
    {
        foreach (var p in Enum.GetValues<FlightPattern>())
            for (float t = 0; t <= 1.0001f; t += 0.01f)
                Assert.True(FlightPath.Offset(p, t, 80).Length() <= 16 * 80f, $"{p} at {t}: {FlightPath.Offset(p, t, 80)}");
    }

    [Fact]
    public void Flight_IsSmooth()
    {
        foreach (var p in Enum.GetValues<FlightPattern>())
            for (float t = 0; t < 1f; t += 0.005f)
                Assert.True(Vector2.Distance(FlightPath.Offset(p, t, 80), FlightPath.Offset(p, t + 0.005f, 80)) < 20f, $"{p} jumps at {t}");
    }

    [Fact]
    public void Flight_Seconds_InRange()
    {
        foreach (var p in Enum.GetValues<FlightPattern>()) Assert.InRange(FlightPath.Seconds(p), 3.5f, 9f);
    }

    [Fact]
    public void Moments_FaceForEach()
    {
        foreach (var k in Enum.GetValues<MomentKind>())
        {
            var (_, _, s) = Moments.Face(k);
            Assert.InRange(s, 1f, 3f);
        }
        Assert.Equal((Eyes.Wink, Mouth.Smile), (Moments.Face(MomentKind.Wink).Eyes, Moments.Face(MomentKind.Wink).Mouth));
        Assert.Equal(Mouth.Yawn, Moments.Face(MomentKind.Drowsy).Mouth);
    }

    [Fact]
    public void Choose_BrowserInFront_OnlySmallThings()
    {
        var d = Draw(Ctx(video: true, music: true), 2000);
        Assert.Equal(2000, d[LifeAction.Moment] + d[LifeAction.Breathe]);
        Assert.True(d[LifeAction.Moment] > 0 && d[LifeAction.Breathe] > 0);
    }

    [Fact]
    public void Choose_Dance_OnlyWithMusic()
    {
        Assert.Equal(0, Draw(Ctx(), 2000)[LifeAction.Dance]);
        Assert.True(Draw(Ctx(music: true), 2000)[LifeAction.Dance] > 300);
    }

    [Fact]
    public void Choose_Orbit_OnlyWhenCursorRests()
    {
        Assert.Equal(0, Draw(Ctx(), 2000)[LifeAction.OrbitCursor]);
        Assert.True(Draw(Ctx(resting: true), 2000)[LifeAction.OrbitCursor] > 0);
    }

    [Fact]
    public void Choose_Variety() => Assert.True(Draw(Ctx(), 4000).Count(kv => kv.Value > 0) >= 8);
}

public class CursorRestTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 6, 15, 0, 0, TimeSpan.Zero);
    private static readonly System.Numerics.Vector2 Her = new(1000, 500);

    [Fact]
    public void Resting_AfterTwoStillSecondsNearHer()
    {
        var c = new CursorRest();
        Assert.False(c.Update(T0, new(1100, 500), Her, 1f));
        Assert.False(c.Update(T0.AddSeconds(1), new(1100, 500), Her, 1f));
        Assert.True(c.Update(T0.AddSeconds(2), new(1100, 500), Her, 1f));
    }

    [Fact]
    public void NotResting_WhenItMoves()
    {
        var c = new CursorRest();
        c.Update(T0, new(1100, 500), Her, 1f);
        c.Update(T0.AddSeconds(1), new(1100, 500), Her, 1f);
        Assert.False(c.Update(T0.AddSeconds(2), new(1150, 500), Her, 1f));
        Assert.False(c.Update(T0.AddSeconds(3), new(1150, 500), Her, 1f));
        Assert.True(c.Update(T0.AddSeconds(4), new(1150, 500), Her, 1f));
    }

    [Fact]
    public void NotResting_WhenFarFromHer_ScaledByDpi()
    {
        var c = new CursorRest();
        c.Update(T0, new(1400, 500), Her, 1f);
        Assert.False(c.Update(T0.AddSeconds(3), new(1400, 500), Her, 1f));   // 400 px at 100 %: too far
        var d = new CursorRest();
        d.Update(T0, new(1400, 500), Her, 1.5f);
        Assert.True(d.Update(T0.AddSeconds(3), new(1400, 500), Her, 1.5f));  // 400 px at 150 % is 267 DIP
    }

    [Fact]
    public void TinyJitter_StillCountsAsResting()
    {
        var c = new CursorRest();
        c.Update(T0, new(1100, 500), Her, 1f);
        c.Update(T0.AddSeconds(1), new(1102, 501), Her, 1f);
        Assert.True(c.Update(T0.AddSeconds(2), new(1101, 500), Her, 1f));
    }
}

public class FlightPlanTests
{
    private static readonly Sahar.Core.Geometry.RectF Work = new(0, 0, 1920, 1040);
    private static Sahar.Core.Geometry.RectF Body(float x, float y) => new(x, y, 100, 100);

    [Fact]
    public void Plan_WithRoom_KeepsTheBoardsShape_TowardMoreRoom()
    {
        Assert.Equal(new Vector2(1, 1), FlightPath.Plan(FlightPattern.Dive, Body(600, 300), Work, 1f, []));
        Assert.Equal(new Vector2(-1, 1), FlightPath.Plan(FlightPattern.Dive, Body(1500, 300), Work, 1f, []));
    }

    [Theory]
    [InlineData(FlightPattern.Dive)]
    [InlineData(FlightPattern.FallingLeaf)]
    public void Plan_AtTheBottom_FliesUpInstead(FlightPattern p) =>
        Assert.Equal(-1, FlightPath.Plan(p, Body(1500, 900), Work, 1f, [])!.Value.Y);

    [Fact]
    public void Plan_AtTheTop_TheCircleGoesDownward()   // 0.25: the sheet's circle starts at its top
    {
        var dir = FlightPath.Plan(FlightPattern.BigCircle, Body(900, 20), Work, 1f, [])!.Value;
        for (float t = 0; t <= 1; t += 0.05f) Assert.True((FlightPath.Offset(FlightPattern.BigCircle, t, 100) * dir).Y >= -0.5f);
    }

    [Fact]
    public void Plan_NeverEndsUnderThePointer()
    {
        // A dive to the right ends 875 px to the right (x 1775..1875): the pointer is there.
        var plan = FlightPath.Plan(FlightPattern.Dive, Body(900, 300), Work, 1f, [new(1790, 320, 60, 60)]);
        Assert.Equal(-1, plan!.Value.X);
    }

    [Fact]
    public void Plan_FromASeatOnTheTaskbar_StillFlies()
    {
        // Sitting on the taskbar edge (or peeking, or on a window top) her body pokes out of the work area.
        Assert.NotNull(FlightPath.Plan(FlightPattern.TaskbarPatrol, Body(1500, 990), Work, 1f, []));
        Assert.NotNull(FlightPath.Plan(FlightPattern.GlideHigh, Body(1700, 1010), Work, 1f, []));
    }

    [Fact]
    public void Plan_LoopsEndWhereTheyStarted_SoAPointerThereIsFine() =>
        Assert.NotNull(FlightPath.Plan(FlightPattern.FigureEight, Body(900, 400), Work, 1f, [new(920, 420, 40, 40)]));

    [Fact]
    public void Plan_NoRoom_IsNull_InHerOwnBodyWidths()   // 0.25: the sheet's path scales with her size, not the DPI
    {
        Assert.Null(FlightPath.Plan(FlightPattern.BigCircle, Body(100, 100), new(0, 0, 300, 300), 1f, []));
        Assert.NotNull(FlightPath.Plan(FlightPattern.GlideHigh, new(0, 200, 20, 20), new(0, 0, 400, 300), 1f, []));
        Assert.NotNull(FlightPath.Plan(FlightPattern.GlideHigh, new(0, 200, 20, 20), new(0, 0, 400, 300), 1.5f, []));
        Assert.Null(FlightPath.Plan(FlightPattern.GlideHigh, new(0, 200, 30, 30), new(0, 0, 400, 300), 1f, []));
    }
}

public class BrowserProcessTests
{
    [Theory]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe")]
    [InlineData(@"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe")]
    [InlineData(@"C:\Program Files\Mozilla Firefox\firefox.exe")]
    [InlineData(@"C:\Users\a\AppData\Local\BraveSoftware\Brave-Browser\Application\BRAVE.EXE")]
    [InlineData(@"C:\Users\a\AppData\Local\Programs\Opera\opera.exe")]
    [InlineData(@"C:\Users\a\AppData\Local\Vivaldi\Application\vivaldi.exe")]
    public void Browsers_AreBrowsers(string path) => Assert.True(MediaEdges.IsBrowserProcess(path));

    [Theory]
    [InlineData(@"C:\Users\a\AppData\Local\Programs\Microsoft VS Code\Code.exe")]
    [InlineData(@"C:\Users\a\AppData\Local\Discord\app-1.0\Discord.exe")]
    [InlineData(@"C:\Users\a\AppData\Local\AnthropicClaude\claude.exe")]
    [InlineData(@"C:\Program Files\WindowsApps\5319275A.WhatsAppDesktop\WhatsApp.exe")]
    [InlineData("")]
    public void ElectronApps_AreNotBrowsers(string path) => Assert.False(MediaEdges.IsBrowserProcess(path));
}

/// <summary>0.25: the flights are the owner's sheet M2 (#26–31, 33, 34, 36), value for value, and her idle pool by level.</summary>
public class FlightSheetTests
{
    [Fact]
    public void Sheets_AreM2_WithTheirDurationsAndMiniSizes()
    {
        Assert.Equal([26, 27, 28, 29, 31, 30, 33, 34, 36], FlightPath.Sheets.Select(s => s.Sheet));
        Assert.Equal([6f, 6f, 4f, 3.5f, 6f, 9f, 7f, 4f, 5f], FlightPath.Sheets.Select(s => s.Seconds));
        Assert.Equal([56f, 56f, 70f, 60f, 56f, 56f, 54f, 68f, 58f], FlightPath.Sheets.Select(s => s.Mini));
        Assert.Equal("M40 120 L90 60 L140 120 L190 60 L240 120 L290 60 L320 100 L40 120", FlightPath.Of(FlightPattern.Zigzag)!.Path);
        Assert.Equal("M180 30 a80 70 0 1 1 -0.1 0", FlightPath.Of(FlightPattern.BigCircle)!.Path);
        Assert.Equal(160f / 300f * 56, FlightPath.Of(FlightPattern.Wave)!.Body, 3);
    }

    [Fact]
    public void Offsets_AreTheSheetPath_InHerBodyWidths()
    {
        float body = 56 * 160f / 300f;
        // #26 zigzag: by length, its first corner (50, −60 from the start) comes after 78.1 of ~749 units.
        var zig = new SheetPath(FlightPath.Of(FlightPattern.Zigzag)!.Path!);
        Assert.Equal(new Vector2(50, -60), zig.Offset(MathF.Sqrt(50 * 50 + 60 * 60) / zig.Length), new V2(0.05f));
        Assert.Equal(new Vector2(50, -60) / body * 100, FlightPath.Offset(FlightPattern.Zigzag, MathF.Sqrt(50 * 50 + 60 * 60) / zig.Length, 100), new V2(0.1f));
        // #29 dive: Q 180 230 — at half way it is 95 units down (the curve's lowest), and it ends 280 units on.
        var dive = FlightPath.Offset(FlightPattern.Dive, 1, 100);
        Assert.Equal(280f / (60 * 160f / 300f) * 100, dive.X, 1);
        Assert.Equal(0, dive.Y, 1);
        Assert.InRange(Enumerable.Range(0, 101).Max(i => FlightPath.Offset(FlightPattern.Dive, i / 100f, 100).Y), 95f / 32f * 100 - 2, 95f / 32f * 100 + 0.5f);
        // #33 the big circle: 160 × 140 units, from its top, back home.
        var ys = Enumerable.Range(0, 201).Select(i => FlightPath.Offset(FlightPattern.BigCircle, i / 200f, 100)).ToList();
        Assert.Equal(140f / (54 * 160f / 300f) * 100, ys.Max(v => v.Y), 1.5);
        Assert.Equal(160f / (54 * 160f / 300f) * 100, ys.Max(v => v.X) - ys.Min(v => v.X), 1.5);
        // #30 glides 440 units straight; #34 runs 260 units in its first fifth, waits, runs back in the last fifth.
        Assert.Equal(new Vector2(440f / body * 100, 0), FlightPath.Offset(FlightPattern.GlideHigh, 1, 100), new V2(0.01f));
        var dash = 260f / (68 * 160f / 300f) * 100;
        Assert.Equal(dash, FlightPath.Offset(FlightPattern.DashAndStop, 0.2f, 100).X, 2);
        Assert.Equal(dash, FlightPath.Offset(FlightPattern.DashAndStop, 0.8f, 100).X, 2);
        Assert.Equal(dash / 2, FlightPath.Offset(FlightPattern.DashAndStop, 0.1f, 100).X, 2);
        // #36 the leaf falls 150 units; #28 the spiral climbs 130.
        Assert.Equal(150f / (58 * 160f / 300f) * 100, FlightPath.Offset(FlightPattern.FallingLeaf, 1, 100).Y, 1);
        Assert.Equal(-130f / (70 * 160f / 300f) * 100, FlightPath.Offset(FlightPattern.SpiralUp, 1, 100).Y, 1);
    }

    [Fact]
    public void TurnsAndScale_AreTheSheets()
    {
        Assert.Equal(-6f, FlightPath.Turn(FlightPattern.GlideHigh, 0)!.Value, 3);
        Assert.Equal(6f, FlightPath.Turn(FlightPattern.GlideHigh, 1.5f)!.Value, 3);
        Assert.Equal(-20f, FlightPath.Turn(FlightPattern.FallingLeaf, 2.5f)!.Value, 3);
        Assert.Equal(20f, FlightPath.Turn(FlightPattern.FallingLeaf, 1.25f)!.Value, 3);
        Assert.Null(FlightPath.Turn(FlightPattern.Dive, 1));
        Assert.Equal(1f, FlightPath.Scale(FlightPattern.SpiralUp, 0));
        Assert.Equal(0.6f, FlightPath.Scale(FlightPattern.SpiralUp, 1), 4);
        Assert.Equal(1f, FlightPath.Scale(FlightPattern.Zigzag, 0.5f));
        Assert.Equal((Eyes.Look, Mouth.O), (FlightPath.Of(FlightPattern.DashAndStop)!.Eyes, FlightPath.Of(FlightPattern.DashAndStop)!.Mouth));
    }

    [Fact]
    public void Pool_ByActivityLevel()
    {
        var calm = FlightPath.Pool(Sahar.Core.Settings.ActivityLevel.Calm);
        var medium = FlightPath.Pool(Sahar.Core.Settings.ActivityLevel.Medium);
        var lively = FlightPath.Pool(Sahar.Core.Settings.ActivityLevel.Lively);
        Assert.DoesNotContain(FlightPattern.Zigzag, calm);
        Assert.DoesNotContain(FlightPattern.DashAndStop, calm);
        Assert.DoesNotContain(FlightPattern.Dive, calm);
        Assert.Contains(FlightPattern.FallingLeaf, calm);
        Assert.True(calm.All(medium.Contains));
        Assert.Contains(FlightPattern.Zigzag, medium);
        Assert.DoesNotContain(FlightPattern.DashAndStop, medium);
        Assert.Equal(Enum.GetValues<FlightPattern>().Length, lively.Count);
    }

    [Fact]
    public void SheetPath_Arc_IsTheSvgEllipse()
    {
        var p = new SheetPath("M0 0 a50 50 0 0 1 100 0");   // a half circle over the top? sweep 1 from (0,0) to (100,0): through (50,−50)
        Assert.Equal(new Vector2(50, -50), p.At(0.5f), new V2(0.5f));
        Assert.Equal(MathF.PI * 50, p.Length, 0.5);
    }

    private sealed class V2(float eps) : IEqualityComparer<Vector2>
    {
        public bool Equals(Vector2 a, Vector2 b) => Vector2.Distance(a, b) <= eps;
        public int GetHashCode(Vector2 v) => 0;
    }
}

/// <summary>CI 46451730794 (life): a sheet flight starts from rest — her speed ramps up over its first tenth and down
/// over its last (the sheet loops forever, so it never starts; she flies it once), the path itself unchanged.</summary>
public class FlightEaseTests
{
    [Fact]
    public void Ease_StartsAndEndsAtRest_SameWayInBetween()
    {
        Assert.Equal(0f, FlightPath.Ease(0f));
        Assert.Equal(1f, FlightPath.Ease(1f), 5);
        Assert.Equal(0.5f, FlightPath.Ease(0.5f), 5);
        float prev = 0;
        for (int i = 1; i <= 1000; i++) { float e = FlightPath.Ease(i / 1000f); Assert.True(e >= prev - 1e-6f); prev = e; }
        // From rest: the first step is far smaller than a constant speed's; in the middle the speed is constant.
        Assert.True(FlightPath.Ease(0.01f) < 0.01f * 0.2f);
        float mid1 = FlightPath.Ease(0.40f) - FlightPath.Ease(0.39f), mid2 = FlightPath.Ease(0.61f) - FlightPath.Ease(0.60f);
        Assert.Equal(mid1, mid2, 5);
        Assert.Equal(1f - FlightPath.Ease(0.97f), FlightPath.Ease(0.03f), 5);
    }
}

