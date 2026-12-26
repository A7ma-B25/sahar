using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Voice;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Mind.Voice;

/// <summary>26/12: his microphone was muted in Windows for a day, and she waited for «سحر» without a word about it.</summary>
public sealed class MutedNoteTests
{
    [Fact]
    public void SheTellsHimOnce()
    {
        var note = new MutedNote();
        Assert.False(note.Tell(muted: false, quiet: false));
        Assert.True(note.Tell(muted: true, quiet: false));
        Assert.False(note.Tell(muted: true, quiet: false));
    }

    [Fact]
    public void InACallOrWhenHeIsAway_ItWaits()
    {
        var note = new MutedNote();
        Assert.False(note.Tell(muted: true, quiet: true));
        Assert.True(note.Tell(muted: true, quiet: false));
    }

    [Fact]
    public void OpenedAndMutedAgain_IsTold()
    {
        var note = new MutedNote();
        note.Tell(muted: true, quiet: false);
        note.Tell(muted: false, quiet: true);
        Assert.True(note.Tell(muted: true, quiet: false));
    }

    [Fact]
    public void ToldAtHisKey_IsNotToldAgain()
    {
        var note = new MutedNote();
        note.Told();
        Assert.False(note.Tell(muted: true, quiet: false));
    }

    [Fact]
    public void TheLine_AgreesWithWhoSheTalksTo()
    {
        Assert.Contains("مكتوم من ويندوز", MutedNote.Line);
        Assert.Contains("افتحي", Address.For(Gender.Female, MutedNote.Line));
    }

    /// <summary>A message her engine does not know is refused in silence.</summary>
    [Fact]
    public void TheEngineKnowsTheMessage() => Assert.Contains("ear-mute", MindTypes.ToEngine);
}
