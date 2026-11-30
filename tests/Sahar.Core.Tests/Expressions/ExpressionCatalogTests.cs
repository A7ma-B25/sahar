using Sahar.Core.Art;
using Sahar.Core.Expressions;

namespace Sahar.Core.Tests.Expressions;

public class ExpressionCatalogTests
{
    [Fact]
    public void Catalog_Has86_UniqueIdsAndKeys()   // 0.22: the 30, 13 heart faces, 10 work states; 0.25: 33 life faces
    {
        Assert.Equal(86, ExpressionCatalog.All.Count);
        Assert.Equal(86, ExpressionCatalog.All.Select(x => x.Id).Distinct().Count());
        Assert.Equal(86, ExpressionCatalog.All.Select(x => x.Key).Distinct().Count());
    }

    [Fact]
    public void Catalog_Ids_Are_0_To_85() =>
        Assert.Equal(Enumerable.Range(0, 86), ExpressionCatalog.All.Select(x => x.Id).Order());

    /// <summary>0.25 «حياتها»: the owner's sheets E3 #51–59, 61–75 and E4 #91–99, part for part (tools/art/test_export_rig
    /// checks each drawing against its sheet fragment, body colours, moon and particles).</summary>
    [Fact]
    public void LifeFaces_AreTheSheets()
    {
        (string Key, Mood Mood, Eyes Eyes, Mouth Mouth, string Orb, string Top, string Bottom, Extras Extras)[] want =
        [
            ("morning", Mood.Happy, Eyes.Open, Mouth.Grin, "🌅", "#FFF4D2", "#D9A23A", Extras.None),
            ("noon", Mood.Happy, Eyes.Open, Mouth.Smile, "☀️", "#FFF4D2", "#D9A23A", Extras.None),
            ("asr", Mood.Calm, Eyes.Open, Mouth.Smile, "🌤️", "#FFF4D2", "#D9A23A", Extras.None),
            ("maghrib", Mood.Night, Eyes.Open, Mouth.Smile, "🌇", "#E6E0FF", "#2A1C66", Extras.None),
            ("midnight", Mood.Night, Eyes.Half, Mouth.Smile, "🕛", "#E6E0FF", "#2A1C66", Extras.Stars),
            ("week-start", Mood.Focus, Eyes.Focus, Mouth.Smile, "📆", "#E3EEFB", "#3E5A86", Extras.None),
            ("friday", Mood.Calm, Eyes.Happy, Mouth.Smile, "🕌", "#E0F5E4", "#2F8A4C", Extras.None),
            ("weekend", Mood.Excited, Eyes.Happy, Mouth.Grin, "🎉", "#FFF4D2", "#D9A23A", Extras.Confetti),
            ("work-hour", Mood.Happy, Eyes.Open, Mouth.Smile, "⏱️", "#D6F5F1", "#3E9C94", Extras.None),
            ("sunny", Mood.Happy, Eyes.Happy, Mouth.Smile, "☀️", "#FFF4D2", "#D9A23A", Extras.None),
            ("cloudy", Mood.Calm, Eyes.Half, Mouth.Smile, "☁️", "#EEEFF4", "#5A5D78", Extras.None),
            ("snow", Mood.Cold, Eyes.Sparkle, Mouth.Grin, "❄️", "#E3EEFB", "#3E5A86", Extras.Snow),
            ("windy", Mood.Cold, Eyes.Wide, Mouth.BigO, "🌬️", "#E3EEFB", "#3E5A86", Extras.Wind),
            ("storm", Mood.Dim, Eyes.Worried, Mouth.Wobble, "⛈️", "#8C92D8", "#232860", Extras.Rain),
            ("heat", Mood.Hot, Eyes.Half, Mouth.Tongue, "🌡️", "#FFE9DD", "#E07A52", Extras.Sweat),
            ("freezing", Mood.Cold, Eyes.Closed, Mouth.Wobble, "🥶", "#E3EEFB", "#3E5A86", Extras.Shiver),
            ("rainbow", Mood.Happy, Eyes.Sparkle, Mouth.Grin, "🌈", "#E6E0FF", "#2A1C66", Extras.None),
            ("watching", Mood.Calm, Eyes.Open, Mouth.Smile, "🎬", "#8C92D8", "#232860", Extras.None),
            ("gaming", Mood.Excited, Eyes.Focus, Mouth.Grin, "🎮", "#F2E4F7", "#5A2468", Extras.None),
            ("podcast", Mood.Focus, Eyes.Open, Mouth.Smile, "🎙️", "#F2E4F7", "#5A2468", Extras.Headphones),
            ("sad-song", Mood.Sleepy, Eyes.Sad, Mouth.Frown, "🎻", "#E3EEFB", "#3E5A86", Extras.Headphones),
            ("upbeat-song", Mood.Excited, Eyes.Happy, Mouth.Grin, "🎸", "#F2E4F7", "#5A2468", Extras.Headphones | Extras.Notes),
            ("song-ended", Mood.Calm, Eyes.Open, Mouth.Smile, "⏹️", "#EEEFF4", "#5A5D78", Extras.None),
            ("reading", Mood.Focus, Eyes.Open, Mouth.Flat, "📖", "#F6E8DA", "#7A4E2E", Extras.None),
            ("birthday", Mood.Excited, Eyes.Sparkle, Mouth.Grin, "🎂", "#FFEAF0", "#D25A7A", Extras.Confetti),
            ("ramadan", Mood.Night, Eyes.Happy, Mouth.Smile, "🏮", "#FFF4D2", "#D9A23A", Extras.Stars),
            ("iftar", Mood.Happy, Eyes.Happy, Mouth.Grin, "🌙", "#FFF4D2", "#D9A23A", Extras.None),
            ("suhoor", Mood.Night, Eyes.Half, Mouth.Smile, "🌟", "#E6E0FF", "#2A1C66", Extras.None),
            ("eid", Mood.Excited, Eyes.Happy, Mouth.Grin, "🎁", "#E0F5E4", "#2F8A4C", Extras.Confetti),
            ("new-year", Mood.Excited, Eyes.Sparkle, Mouth.Grin, "🎆", "#E6E0FF", "#2A1C66", Extras.Fireworks),
            ("big-day", Mood.Alert, Eyes.Open, Mouth.O, "⭐", "#FFF4D2", "#D9A23A", Extras.None),
            ("one-year", Mood.Love, Eyes.Sparkle, Mouth.Grin, "🥇", "#FFF4D2", "#D9A23A", Extras.Confetti),
            ("first-hello", Mood.Happy, Eyes.Wide, Mouth.Grin, "👋", "#FFE9DD", "#E07A52", Extras.None),
        ];
        Assert.Equal(want.Select(w => w.Key), ExpressionCatalog.All.Where(x => x.Id >= 53).OrderBy(x => x.Id).Select(x => x.Key));
        foreach (var w in want)
        {
            var p = ExpressionCatalog.Get(w.Key);
            Assert.Equal((w.Mood, w.Eyes, w.Mouth, w.Orb, w.Extras), (p.Mood, p.Eyes, p.Mouth, p.OrbGlyph, p.Extras));
            Assert.Equal((Rgba.Parse(w.Top), Rgba.Parse(w.Bottom)), (p.OrbTop!.Value, p.OrbBottom!.Value));
        }
    }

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
        ExpressionCatalog.All.Where(x => x.Id is > 0 and < 53).OrderBy(x => x.Id).Select(x => x.Key));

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
