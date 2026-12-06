using System.Text.Json;
using Sahar.Core.Chat;
using Sahar.Core.Heart;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Eyes;
using Sahar.Core.Mind.Persona;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Mind.Eyes;

/// <summary>0.24 Mark I-b «بتحكي عن يلي شافته»: what she saw feeds her heart (curiosity for something new, worry after
/// long work without a break, a stuck screen), her own lines (gated, a few a day), and her local initiative only; «شو
/// عالشاشة؟» is understood; going online asks once a day; «عيوني» settings.</summary>
public sealed class EyeSightTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 9, 0, 0, TimeSpan.FromHours(3));
    private static Glance G(string kind, bool stuck = false) => new(kind, stuck, "a note");

    [Fact]
    public void SomethingNewToday_MakesHerCurious_AFewTimesADay()
    {
        var s = new Sight();
        Assert.Equal(["saw.new"], s.Saw(G("code"), T0));
        Assert.Empty(s.Saw(G("code"), T0.AddMinutes(2)));
        Assert.Equal(["saw.new"], s.Saw(G("design"), T0.AddMinutes(4)));
        Assert.Equal(["saw.new"], s.Saw(G("write"), T0.AddMinutes(6)));
        Assert.Empty(s.Saw(G("study"), T0.AddMinutes(8)));   // three a day at most
        Assert.Empty(s.Saw(G("other"), T0.AddMinutes(9)));
        Assert.Empty(s.Saw(G("idle"), T0.AddMinutes(10)));
        Assert.Equal(["saw.new"], s.Saw(G("study"), T0.AddDays(1)));   // a new day
    }

    [Fact]
    public void TwoHoursOfWorkWithoutABreak_MakesHerWorry_ThenOnceAnHourAtMost()
    {
        var s = new Sight();
        var events = new List<string>();
        for (int m = 0; m <= 180; m += 2) events.AddRange(s.Saw(G(m % 20 == 0 ? "write" : "code"), T0.AddMinutes(m)));
        Assert.Equal(2, events.Count(e => e == "saw.longwork"));   // at 120 and 180 min
        Assert.Equal(180, (int)s.Working(T0.AddMinutes(180)).TotalMinutes);
    }

    [Fact]
    public void ABreak_StartsTheWorkClockAgain()
    {
        var s = new Sight();
        for (int m = 0; m <= 100; m += 2) s.Saw(G("code"), T0.AddMinutes(m));
        s.Break(T0.AddMinutes(101));
        var events = new List<string>();
        for (int m = 110; m <= 200; m += 2) events.AddRange(s.Saw(G("code"), T0.AddMinutes(m)));
        Assert.DoesNotContain("saw.longwork", events);
        // ten minutes of something else is a break too
        var t = new Sight();
        for (int m = 0; m <= 100; m += 2) t.Saw(G("code"), T0.AddMinutes(m));
        for (int m = 102; m <= 114; m += 2) t.Saw(G("video"), T0.AddMinutes(m));
        Assert.Equal(0, (int)t.Working(T0.AddMinutes(114)).TotalMinutes);
        t.Saw(G("code"), T0.AddMinutes(116));
        Assert.Equal(0, (int)t.Working(T0.AddMinutes(116)).TotalMinutes);
    }

    [Fact]
    public void AStuckScreen_TwiceInARow_MakesHerOfferHelp_NotEveryTime()
    {
        var s = new Sight();
        s.Saw(G("code"), T0);
        Assert.DoesNotContain("saw.stuck", s.Saw(G("code", stuck: true), T0.AddMinutes(2)));
        Assert.Contains("saw.stuck", s.Saw(G("code", stuck: true), T0.AddMinutes(4)));
        Assert.DoesNotContain("saw.stuck", s.Saw(G("code", stuck: true), T0.AddMinutes(6)));   // 30 min apart
        Assert.Contains("saw.stuck", s.Saw(G("code", stuck: true), T0.AddMinutes(40)));
    }

    [Fact]
    public void HerHeart_KnowsEverySightEvent()
    {
        foreach (var ev in Sight.Events) Assert.True(Appraisal.Default.Knows(ev), ev);
        Assert.Contains(Appraisal.Default.For("saw.new"), d => d.Feeling == Feeling.Curiosity && d.Value > 0);
        Assert.Contains(Appraisal.Default.For("saw.longwork"), d => d.Feeling == Feeling.Worry && d.Value > 0);
        Assert.Contains(Appraisal.Default.For("saw.stuck"), d => d.Feeling == Feeling.Worry && d.Value > 0);
    }

    [Fact]
    public void HerLines_AboutWhatSheSaw_AreKindAndAgreeWithHim()
    {
        Assert.Contains("ساعتين", SightLines.For("saw.longwork", "code", TimeSpan.FromMinutes(125), her: false));
        Assert.Contains("استراحة", SightLines.For("saw.longwork", "code", TimeSpan.FromMinutes(200), her: false));
        Assert.Contains("شو عالشاشة", SightLines.For("saw.stuck", "code", TimeSpan.Zero, her: false));
        Assert.Contains("اسأليني", SightLines.For("saw.stuck", "code", TimeSpan.Zero, her: true));
        Assert.Contains("تبرمج", SightLines.For("saw.new", "code", TimeSpan.Zero, her: false));
        Assert.Contains("تبرمجي", SightLines.For("saw.new", "code", TimeSpan.Zero, her: true));
        Assert.Null(SightLines.For("saw.new", "video", TimeSpan.Zero, her: false));   // never over a film or a chat
        Assert.Null(SightLines.For("saw.new", "chat", TimeSpan.Zero, her: false));
        Assert.Null(SightLines.For("saw.new", "other", TimeSpan.Zero, her: false));
        foreach (var ev in Sight.Events)
            foreach (var k in EyePrompt.Kinds)
                Assert.DoesNotMatch("تركتني|لحالي|ليش ما", SightLines.For(ev, k, TimeSpan.FromHours(3), false) ?? "");   // heart §7: no guilt
    }

    [Fact]
    public void HerOwnLines_AboutWhatSheSaw_AreFewADay()
    {
        var s = new Sight();
        Assert.True(s.MayTalk(T0));
        s.Talked(T0);
        Assert.False(s.MayTalk(T0.AddMinutes(20)));
        Assert.True(s.MayTalk(T0.AddMinutes(31)));
        for (int i = 1; i < Sight.LinesPerDay; i++) s.Talked(T0.AddHours(i));
        Assert.False(s.MayTalk(T0.AddHours(8)));
        Assert.True(s.MayTalk(T0.AddDays(1)));
    }

    [Fact]
    public void TheSeenWords_AreForHerLocalInitiativeOnly_AndHoldNoNote()
    {
        var s = new Sight();
        Assert.Null(s.Seen(T0, her: false));
        for (int m = 0; m <= 44; m += 2) s.Saw(new Glance("code", false, "SECRET-NOTE"), T0.AddMinutes(m));
        var words = s.Seen(T0.AddMinutes(45), her: false)!;
        Assert.Contains("يبرمج", words);
        Assert.Contains("45", words);
        Assert.DoesNotContain("SECRET", words);
        Assert.Contains("تبرمج", s.Seen(T0.AddMinutes(45), her: true)!);
        // the situation keeps them only with her eyes on, and only when the engine gave them (initiative turns)
        var on = new SaharSettings { EyesOn = true };
        Assert.Equal(words, SituationRules.From(new SituationInputs(T0) { Seen = words }, on).Seen);
        Assert.Null(SituationRules.From(new SituationInputs(T0) { Seen = words }, new SaharSettings()).Seen);
        Assert.Null(SituationRules.From(new SituationInputs(T0), on).Seen);
    }

    [Theory]
    [InlineData("شو عالشاشة؟", false)]
    [InlineData("شو على الشاشة", false)]
    [InlineData("سحر شو عالشاشه", false)]
    [InlineData("شوفي شاشتي", false)]
    [InlineData("شو عالشاشة؟ أونلاين", true)]
    [InlineData("شوفي الشاشة بالنت", true)]
    [InlineData("what's on my screen?", false)]
    [InlineData("What's on my screen online", true)]
    public void ScreenLook_IsUnderstood(string text, bool online)
    {
        var c = ChatCommands.Parse(text);
        Assert.Equal(ChatKind.ScreenLook, c.Kind);
        Assert.Equal(online, c.Online);
    }

    [Theory]
    [InlineData("الشاشة عندي مكسورة وما بعرف شو اعمل فيها لأنو صار فيها خط أسود من مبارح")]
    [InlineData("شو رأيك بالشاشة الجديدة")]
    [InlineData("وقّف المؤقت")]
    public void ScreenLook_OnlyForTheAsk(string text) => Assert.NotEqual(ChatKind.ScreenLook, ChatCommands.Parse(text).Kind);

    [Fact]
    public void GoingOnline_AsksTheFirstTimeEachDay_AndAllDayCoversTheRest()
    {
        var c = new EyesConsent();
        Assert.True(c.Needed(T0));
        c.AllDay(T0);
        Assert.False(c.Needed(T0.AddHours(10)));
        Assert.True(c.Needed(T0.AddDays(1)));
    }

    [Fact]
    public void WhatSheCanDo_SaysHerEyes_WhenSheHasThem()
    {
        ToolSpec[] tools = [new("timer.start", "x", [], ActionClass.A)];
        var none = Abilities.Block(new Abilities(tools, null), her: false);
        Assert.Contains("أشوف الشاشة", none);
        var ready = Abilities.Block(new Abilities(tools, null) { EyesReady = true }, her: false);
        Assert.Contains("شو على الشاشة", ready);
        Assert.DoesNotContain("أشوف الشاشة", ready);
        var on = Abilities.Block(new Abilities(tools, null) { EyesReady = true, EyesOn = true }, her: false);
        Assert.Contains("بعقلي المحلي", on);
        Assert.True(on.Length <= Abilities.MaxChars);
    }

    [Fact]
    public void Settings_Eyes_DefaultOff_AndValidated()
    {
        var s = new SaharSettings();
        Assert.False(s.EyesOn);
        Assert.Equal(2, s.EyesEveryMinutes);
        Assert.Empty(s.EyesBlockedApps);
        Assert.Null(s.EyesOnlineModel);
        string? err;
        static JsonElement J(string json) => JsonDocument.Parse(json).RootElement.Clone();
        Assert.True(SettingsPatch.Apply(s, "eyesOn", J("true"), out err).EyesOn);
        Assert.Equal(1, SettingsPatch.Apply(s, "eyesEveryMinutes", J("1"), out err).EyesEveryMinutes);
        SettingsPatch.Apply(s, "eyesEveryMinutes", J("5"), out err);
        Assert.Equal(SettingsPatch.BadValue, err);
        Assert.Equal(["whatsapp", "telegram"], SettingsPatch.Apply(s, "eyesBlockedApps", J("[\" WhatsApp.exe \",\"telegram\",\"\",\"whatsapp\"]"), out err).EyesBlockedApps);
        SettingsPatch.Apply(s, "eyesBlockedApps", J("[\"a\\\\b\"]"), out err);
        Assert.Equal(SettingsPatch.BadValue, err);
        Assert.Equal("google/gemma-3-27b-it:free", SettingsPatch.Apply(s, "eyesOnlineModel", J("\"google/gemma-3-27b-it:free\""), out err).EyesOnlineModel);
        Assert.Null(SettingsPatch.Apply(s with { EyesOnlineModel = "x" }, "eyesOnlineModel", J("\"\""), out err).EyesOnlineModel);
        Assert.Contains("eyes", SettingsChanges.Between(s, s with { EyesOn = true }));
        Assert.Contains("eyes", SettingsChanges.Between(s, s with { EyesBlockedApps = ["x"] }));
    }
}
