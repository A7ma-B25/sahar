using Sahar.Core.Art;
using Sahar.Core.Expressions;
using Sahar.Core.Heart;
using Sahar.Core.Life;
using Sahar.Core.Link;

namespace Sahar.Core.Tests.Expressions;

/// <summary>0.22: her own work states for Mark I (sheet E2 #26–35), as faces she can show now; nothing drives them yet.</summary>
public sealed class WorkFacesTests
{
    [Fact]
    public void TenStates_EachItsSheetFace()
    {
        (WorkState S, int Sheet, Mood Mood, Eyes Eyes, Mouth Mouth, string Orb, Extras Extras)[] want =
        [
            (WorkState.Thinking, 26, Mood.Focus, Eyes.Up, Mouth.Flat, "💭", Extras.None),
            (WorkState.Wrote, 27, Mood.Focus, Eyes.Open, Mouth.Smile, "💻", Extras.None),
            (WorkState.Reading, 28, Mood.Calm, Eyes.Look, Mouth.Smile, "📄", Extras.None),
            (WorkState.Searching, 29, Mood.Focus, Eyes.Look, Mouth.Flat, "🔎", Extras.None),
            (WorkState.Running, 30, Mood.Focus, Eyes.Focus, Mouth.Flat, "⌨️", Extras.None),
            (WorkState.Long, 31, Mood.Sleepy, Eyes.Half, Mouth.Flat, "⏳", Extras.None),
            (WorkState.Asking, 32, Mood.Alert, Eyes.Wide, Mouth.O, "💬", Extras.None),
            (WorkState.Done, 33, Mood.Excited, Eyes.Sparkle, Mouth.Grin, "🏆", Extras.Confetti),
            (WorkState.Stopped, 34, Mood.Alert, Eyes.Worried, Mouth.Wobble, "⏸️", Extras.None),
            (WorkState.New, 35, Mood.Happy, Eyes.Happy, Mouth.Grin, "✨", Extras.None),
        ];
        Assert.Equal(want.Select(w => w.S), Enum.GetValues<WorkState>());
        foreach (var w in want)
        {
            var p = ExpressionCatalog.Get(WorkFaces.For(w.S));
            Assert.Equal(w.Sheet, WorkFaces.Sheet(w.S));
            Assert.Equal((w.Mood, w.Eyes, w.Mouth, w.Orb, w.Extras), (p.Mood, p.Eyes, p.Mouth, p.OrbGlyph, p.Extras));
            Assert.StartsWith("work-", p.Key);
            Assert.InRange(p.Id, 43, 52);
        }
    }

    [Fact]
    public void Wire_RoundTrips_AndRefusesAnythingElse()
    {
        foreach (var s in Enum.GetValues<WorkState>()) Assert.Equal(s, WorkFaces.Parse(WorkFaces.Wire(s)));
        Assert.Null(WorkFaces.Parse("3"));
        Assert.Null(WorkFaces.Parse("sleeping"));
        Assert.Null(WorkFaces.Parse(null));
    }

    [Fact]
    public void NotTheHeartsFaces_NorANeedsYouFace_AndClaudeCodesFacesUnchanged()
    {
        foreach (var s in Enum.GetValues<WorkState>())
        {
            var key = WorkFaces.For(s);
            Assert.False(AttentionPacer.NeedsYou(key), key);
            Assert.DoesNotContain(key, Appraisal.Default.Faces.Values);   // only Mark I will show them
            Assert.Contains(key, LinkNames.Expressions);                    // sahar_expression can show them
        }
        var working = ExpressionCatalog.Get("claude-working");
        Assert.Equal((2, Mood.Focus, Eyes.Focus, Mouth.Flat, "•••"), (working.Id, working.Mood, working.Eyes, working.Mouth, working.OrbGlyph));
        Assert.Equal("claude-working", Sahar.Core.Brain.Brain.ExpressionKeyFor(Sahar.Core.Brain.EventKind.ClaudeWorking));
    }
}
