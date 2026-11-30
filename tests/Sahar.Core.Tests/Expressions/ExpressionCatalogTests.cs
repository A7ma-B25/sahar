using Sahar.Core.Art;
using Sahar.Core.Expressions;

namespace Sahar.Core.Tests.Expressions;

public class ExpressionCatalogTests
{
    [Fact]
    public void Catalog_Has53_UniqueIdsAndKeys()   // 0.22: the 30, 13 heart faces, 10 work states
    {
        Assert.Equal(53, ExpressionCatalog.All.Count);
        Assert.Equal(53, ExpressionCatalog.All.Select(x => x.Id).Distinct().Count());
        Assert.Equal(53, ExpressionCatalog.All.Select(x => x.Key).Distinct().Count());
    }

    [Fact]
    public void Catalog_Ids_Are_0_To_52() =>
        Assert.Equal(Enumerable.Range(0, 53), ExpressionCatalog.All.Select(x => x.Id).Order());

    /// <summary>0.22 H2: the owner's sheets E4 #77–85, 89, 90, 100 and E3 #60, part for part (tools/art/test_export_rig
    /// checks the drawing against the sheets' fragments).</summary>
    [Fact]
    public void HeartFaces_AreTheSheets()
    {
        (string Key, Mood Mood, Eyes Eyes, Mouth Mouth, string Orb, Extras Extras)[] want =
        [
            ("loves-you", Mood.Love, Eyes.Heart, Mouth.Grin, "💗", Extras.Hearts),
            ("sad", Mood.Sleepy, Eyes.Sad, Mouth.Frown, "💧", Extras.None),
            ("bored", Mood.Calm, Eyes.Half, Mouth.Flat, "💤", Extras.None),
            ("surprised", Mood.Alert, Eyes.Wide, Mouth.BigO, "❗", Extras.None),
            ("scared", Mood.Dim, Eyes.Worried, Mouth.Wobble, "😨", Extras.Shiver),
            ("proud", Mood.Excited, Eyes.Sparkle, Mouth.Grin, "🏅", Extras.None),
            ("shy", Mood.Love, Eyes.Closed, Mouth.Smile, "🌸", Extras.None),
            ("laughing", Mood.Happy, Eyes.Happy, Mouth.Tongue, "😂", Extras.Squish),
            ("wink", Mood.Happy, Eyes.Wink, Mouth.Smile, "😉", Extras.None),
            ("thinking", Mood.Calm, Eyes.Up, Mouth.Flat, "🤔", Extras.None),
            ("singing", Mood.Happy, Eyes.Closed, Mouth.Sing, "🎤", Extras.Notes),
            ("missed-you", Mood.Love, Eyes.Heart, Mouth.Grin, "🤗", Extras.Hearts),
            ("worried", Mood.Alert, Eyes.Worried, Mouth.Wobble, "🧘", Extras.Sweat),
        ];
        Assert.Equal(want.Select(w => w.Key), ExpressionCatalog.All.Where(x => x.Id is >= 30 and < 43).OrderBy(x => x.Id).Select(x => x.Key));
        foreach (var w in want)
        {
            var p = ExpressionCatalog.Get(w.Key);
            Assert.Equal((w.Mood, w.Eyes, w.Mouth, w.Orb, w.Extras), (p.Mood, p.Eyes, p.Mouth, p.OrbGlyph, p.Extras));
            Assert.NotNull(p.OrbTop);
            Assert.NotNull(p.OrbBottom);
        }
    }

    [Fact]
    public void Catalog_Idle_IsCalmOpenSmile()
    {
        var p = ExpressionCatalog.Get("idle");
        Assert.Equal((0, Mood.Calm, Eyes.Open, Mouth.Smile, (string?)null), (p.Id, p.Mood, p.Eyes, p.Mouth, p.OrbGlyph));
    }

    [Fact]
    public void Catalog_Keys_MatchSpecOrder() => Assert.Equal(
        new[] { "music", "claude-working", "claude-permission", "claude-done", "timer-done", "celebrate", "rain",
                "battery-low", "charging", "download", "sleep", "back", "notification", "dnd", "offline", "online",
                "screenshot", "copied", "reminder", "error", "hot", "poked", "dragged", "break", "late-night", "quran", "dizzy", "sick", "angry",
                "loves-you", "sad", "bored", "surprised", "scared", "proud", "shy", "laughing", "wink", "thinking", "singing", "missed-you", "worried",
                "work-thinking", "work-wrote", "work-reading", "work-searching", "work-running", "work-long", "work-asking", "work-done", "work-stopped", "work-new" },
        ExpressionCatalog.All.Where(x => x.Id > 0).OrderBy(x => x.Id).Select(x => x.Key));

    [Fact]
    public void Catalog_PermissionPreset()
    {
        var p = ExpressionCatalog.Get("claude-permission");
        Assert.Equal((Mood.Alert, Eyes.Open, Mouth.O, "؟"), (p.Mood, p.Eyes, p.Mouth, p.OrbGlyph));
    }

    [Fact]
    public void Catalog_Quran_CalmClosedEyesHeadphonesBook()
    {
        var p = ExpressionCatalog.Get("quran");
        Assert.Equal((26, Mood.Calm, Eyes.Closed, "📖"), (p.Id, p.Mood, p.Eyes, p.OrbGlyph));
        Assert.True(p.Extras.HasFlag(Extras.Headphones));
        Assert.False(p.Extras.HasFlag(Extras.Notes));
    }

    [Fact]
    public void Catalog_MusicHasHeadphones() =>
        Assert.True(ExpressionCatalog.Get("music").Extras.HasFlag(Extras.Headphones));

    [Fact]
    public void Catalog_UnknownKey_Throws() =>
        Assert.Throws<KeyNotFoundException>(() => ExpressionCatalog.Get("nope"));
}
