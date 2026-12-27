using Sahar.Core.Mind.Self;
using Sahar.Core.Mind.Voice;

namespace Sahar.Core.Tests.Mind.Self;

/// <summary>«افحصي حالك»: what works, what is broken and what he does about it. 27/12: his microphone was muted for two days and nobody knew.</summary>
public sealed class SelfCheckTests
{
    private static readonly SelfFacts Sound = new()
    {
        MindOn = true, MindAnswers = true, HasModel = true, Ear = EarPhase.Waiting, EarReady = true, GroqKey = true, OnlineKeys = 2, Net = true,
        EyesOn = true, EyesReady = true, ResearchOn = true, ResearchKey = true, ResearchCheck = "ok", MemoryOk = true, Learns = true, FreeGb = 120, Version = "0.45.0",
    };

    private static SelfLine Line(SelfFacts f, string id) => SelfCheck.Of(f).Single(l => l.Id == id);

    [Fact]
    public void WhenAllIsWell_SheSaysSo_InOneLine()
    {
        var all = SelfCheck.Of(Sound);
        Assert.All(all, l => Assert.Equal(SelfState.Good, l.State));
        Assert.Equal(["ear", "voice", "brain", "online", "net", "eyes", "research", "memory", "disk", "version"], all.Select(l => l.Id));
        Assert.Equal("كلو تمام، فحصت 10 شغلات.", SelfCheck.Say(all));
    }

    [Fact]
    public void AMutedMicrophone_IsBroken_WithWhatToDo_AndComesFirst()
    {
        var all = SelfCheck.Of(Sound with { Ear = EarPhase.Muted });
        var ear = all.Single(l => l.State == SelfState.Bad);
        Assert.Equal("ear", ear.Id);
        Assert.Contains("مكتوم من ويندوز", ear.Text);
        Assert.NotNull(ear.Fix);
        var said = SelfCheck.Say(all).Split('\n');
        Assert.Equal("في شغلة وحدة بدها تصليح:", said[0]);
        Assert.Equal($"• {ear.Text}. {ear.Fix}", said[1]);
        Assert.StartsWith("التمام: ", said[^1]);
    }

    public static TheoryData<string, SelfFacts, SelfState> Cases => new()
    {
        { "ear", Sound with { Ear = EarPhase.MicError }, SelfState.Bad },
        { "ear", Sound with { EarReady = false }, SelfState.Bad },
        { "ear", Sound with { Ear = EarPhase.Off }, SelfState.Off },
        { "ear", Sound with { Ear = null }, SelfState.Unknown },
        { "voice", Sound with { GroqKey = false }, SelfState.Bad },
        { "voice", Sound with { LocalOnly = true }, SelfState.Off },
        { "brain", Sound with { MindOn = false }, SelfState.Off },
        { "brain", Sound with { MindAnswers = false }, SelfState.Bad },
        { "brain", Sound with { HasModel = false }, SelfState.Bad },
        { "brain", Sound with { HasModel = false, ChatsOnline = true }, SelfState.Off },
        { "brain", Sound with { LastError = "timeout" }, SelfState.Bad },
        { "online", Sound with { LocalOnly = true }, SelfState.Off },
        { "online", Sound with { OnlineKeys = 0 }, SelfState.Off },
        { "online", Sound with { OnlineKeys = 0, ChatsOnline = true }, SelfState.Bad },
        { "online", Sound with { OnlineOut = true }, SelfState.Bad },
        { "net", Sound with { Net = false }, SelfState.Bad },
        { "eyes", Sound with { EyesOn = false }, SelfState.Off },
        { "eyes", Sound with { EyesReady = false }, SelfState.Bad },
        { "research", Sound with { ResearchOn = false }, SelfState.Off },
        { "research", Sound with { ResearchKey = false }, SelfState.Bad },
        { "research", Sound with { ResearchCheck = "key-bad" }, SelfState.Bad },
        { "research", Sound with { ResearchCheck = "down" }, SelfState.Bad },
        { "research", Sound with { ResearchCheck = null }, SelfState.Unknown },
        { "memory", Sound with { MemoryOk = false }, SelfState.Bad },
        { "memory", Sound with { Learns = false }, SelfState.Off },
        { "disk", Sound with { FreeGb = 1 }, SelfState.Bad },
        { "disk", Sound with { FreeGb = null }, SelfState.Unknown },
        { "version", Sound with { Newer = "0.46.0" }, SelfState.Off },
    };

    [Theory, MemberData(nameof(Cases))]
    public void EachPart_SaysWhatItIs(string id, SelfFacts f, SelfState state)
    {
        var line = Line(f, id);
        Assert.Equal(state, line.State);
        if (state == SelfState.Bad) Assert.NotNull(line.Fix);   // never «broken» without what he can do
    }

    /// <summary>With her Mind silent nobody can say how her ear, eyes or research are: that is said, not guessed as broken or fine.</summary>
    [Fact]
    public void ASilentMind_IsOneFault_NotFive()
    {
        var all = SelfCheck.Of(Sound with { MindAnswers = false, Ear = null, EyesReady = null, ResearchCheck = null, OnlineKeys = null });
        Assert.Equal(["brain"], all.Where(l => l.State == SelfState.Bad).Select(l => l.Id));
        Assert.All(all.Where(l => l.Id is "ear" or "eyes" or "research" or "online" or "voice"), l => Assert.Equal(SelfState.Unknown, l.State));
        Assert.Contains("ما قدرت اعرف: ", SelfCheck.Say(all));
    }

    /// <summary>What he switched off himself is no fault: it is said apart, and the whole is still fine.</summary>
    [Fact]
    public void WhatHeSwitchedOff_IsNoFault()
    {
        var said = SelfCheck.Say(SelfCheck.Of(Sound with { EyesOn = false, ResearchOn = false }));
        Assert.StartsWith("كلو تمام", said);
        Assert.Contains("مطفي: ", said);
    }

    [Fact]
    public void APlanThatWaitsForHim_IsRemembered() =>
        Assert.Contains("الصندوق", SelfCheck.Say(SelfCheck.Of(Sound with { PlanWaits = true })));

    [Fact]
    public void HowMany_IsSaidLikePeopleSayIt()
    {
        Assert.StartsWith("في شغلتين بدهن تصليح:", SelfCheck.Say(SelfCheck.Of(Sound with { Net = false, FreeGb = 1 })));
        Assert.StartsWith("في 3 شغلات بدهن تصليح:", SelfCheck.Say(SelfCheck.Of(Sound with { Net = false, FreeGb = 1, MemoryOk = false })));
    }
}
