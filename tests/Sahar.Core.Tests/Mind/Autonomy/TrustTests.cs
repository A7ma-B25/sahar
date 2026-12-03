using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Mind.Autonomy;

/// <summary>0.31 «استقلاليتي»: kind by kind, what she may do by herself. A level only narrows what the policy allows.</summary>
public sealed class TrustTests
{
    private static readonly IToolRegistry Reg = MindParts.ToolRegistry(ToolCatalog.All);

    private static ToolCall Call(string tool, string args = "{}") => new(tool, JsonDocument.Parse(args).RootElement.Clone());

    private static AutonomyDecision Decide(ToolCall call, TrustKind kind, TrustLevel level, ActSource source = ActSource.Self, AutonomyContext? ctx = null) =>
        MindParts.Policy().Decide(ToolCatalog.Get(call.Tool)!, call, Reg.ClassOf(call), source, (ctx ?? new()) with { Trust = k => k == kind ? level : TrustLevel.Alone });

    public static TheoryData<string, string, TrustKind> Hers => new()
    {
        { "timer.start", """{"minutes":5}""", TrustKind.Time },
        { "timer.cancel", "{}", TrustKind.Time },
        { "reminder.set", """{"text":"x","inMinutes":5}""", TrustKind.Time },
        { "music.control", """{"op":"pause"}""", TrustKind.Music },
        { "move.play", """{"move":"dance"}""", TrustKind.Play },
        { "game.start", """{"game":"ball"}""", TrustKind.Play },
        { "settings.set", """{"key":"activity","value":"calm"}""", TrustKind.Play },
        { "note.save", """{"text":"x"}""", TrustKind.Notes },
        { "shelf.tidy", "{}", TrustKind.Notes },
    };

    /// <summary>Review I3: in its kind too, but never done without asking even on «لحالي».</summary>
    [Theory]
    [InlineData("games.open", "{}", TrustKind.Play)]
    [InlineData("settings.set", """{"key":"appearance","value":"dark"}""", TrustKind.Play)]
    [InlineData("settings.set", """{"key":"size","value":"large"}""", TrustKind.Play)]
    [InlineData("note.open", "{}", TrustKind.Notes)]
    [InlineData("shelf.open", "{}", TrustKind.Notes)]
    public void What_she_only_offers_follows_its_kind(string tool, string args, TrustKind kind)
    {
        var call = Call(tool, args);
        Assert.Equal(kind, Trust.KindOf(call));
        Assert.Equal(Verdict.Ask, Decide(call, kind, TrustLevel.Alone).Verdict);
        Assert.Equal("trust-no", Decide(call, kind, TrustLevel.No).Reason);
        Assert.Equal(Verdict.Act, Decide(call, kind, TrustLevel.No, ActSource.User).Verdict);
    }

    /// <summary>Review I1: his «لا» (or no answer) holds for the hour, for that kind alone; his own line is never held.</summary>
    [Fact]
    public void After_his_no_the_same_kind_is_not_asked_about_for_an_hour()
    {
        var note = Call("note.save", """{"text":"x"}""");
        var no = new AutonomyContext(SaidNo: k => k == TrustKind.Notes);
        Assert.Equal(new AutonomyDecision(Verdict.Refuse, "trust-asked"), Decide(note, TrustKind.Notes, TrustLevel.Ask, ctx: no));
        Assert.Equal(Verdict.Ask, Decide(Call("timer.start", """{"minutes":5}"""), TrustKind.Time, TrustLevel.Ask, ctx: no).Verdict);
        Assert.Equal(Verdict.Act, Decide(note, TrustKind.Notes, TrustLevel.Ask, ActSource.User, no).Verdict);
        Assert.Equal(Verdict.Act, Decide(note, TrustKind.Notes, TrustLevel.Alone, ctx: no).Verdict);

        var asked = new TrustAsked();
        var now = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
        asked.No(TrustKind.Notes, now);
        Assert.True(asked.SaidNo(TrustKind.Notes, now.AddMinutes(59)));
        Assert.False(asked.SaidNo(TrustKind.Notes, now.AddMinutes(60)));
        Assert.False(asked.SaidNo(TrustKind.Music, now));
    }

    [Theory, MemberData(nameof(Hers))]
    public void Each_of_her_own_acts_follows_its_kind(string tool, string args, TrustKind kind)
    {
        var call = Call(tool, args);
        Assert.Equal(kind, Trust.KindOf(call));
        Assert.Equal(new AutonomyDecision(Verdict.Act), Decide(call, kind, TrustLevel.Alone));
        Assert.Equal(new AutonomyDecision(Verdict.Ask, "trust-ask"), Decide(call, kind, TrustLevel.Ask));
        Assert.Equal(new AutonomyDecision(Verdict.Refuse, "trust-no"), Decide(call, kind, TrustLevel.No));
        foreach (var other in Enum.GetValues<TrustKind>().Where(k => k != kind)) Assert.Equal(Verdict.Act, Decide(call, other, TrustLevel.No).Verdict);
        foreach (var l in Enum.GetValues<TrustLevel>()) Assert.Equal(Verdict.Act, Decide(call, kind, l, ActSource.User).Verdict);   // his own line is never hers to weigh
    }

    [Fact]
    public void His_switch_wins_and_the_hourly_limit_stays()
    {
        var timer = Call("timer.start", """{"minutes":5}""");
        Assert.Equal("self-off", Decide(timer, TrustKind.Time, TrustLevel.Alone, ctx: new(SelfActionsOn: false)).Reason);
        Assert.Equal(new AutonomyDecision(Verdict.Refuse, "rate"), Decide(timer, TrustKind.Time, TrustLevel.Ask, ctx: new(SelfAsksThisHour: 3)));
        Assert.Equal("away", Decide(timer, TrustKind.Time, TrustLevel.Alone, ctx: new(Away: true)).Reason);
    }

    [Fact]
    public void A_routine_he_confirmed_is_not_asked_again_and_no_stops_it()
    {
        var note = Call("note.save", """{"text":"x"}""");
        Assert.Equal(Verdict.Act, Decide(note, TrustKind.Notes, TrustLevel.Ask, ctx: new(ForConfirmedGoalOrRoutine: true)).Verdict);
        Assert.Equal(Verdict.Refuse, Decide(note, TrustKind.Notes, TrustLevel.No, ctx: new(ForConfirmedGoalOrRoutine: true)).Verdict);
    }

    [Fact]
    public void The_pause_at_a_calls_start_is_only_hers_when_music_is_hers()
    {
        var pause = Call("music.control", """{"op":"pause"}""");
        var call = new AutonomyContext(CameraMic: true, CallStarting: true);
        Assert.Equal(Verdict.Act, Decide(pause, TrustKind.Music, TrustLevel.Alone, ctx: call).Verdict);
        Assert.Equal("trust-no", Decide(pause, TrustKind.Music, TrustLevel.No, ctx: call).Reason);
        Assert.Equal("camera", Decide(pause, TrustKind.Music, TrustLevel.Ask, ctx: call).Reason);   // nobody is asked in a call
    }

    [Theory]
    [InlineData("settings.set", """{"key":"language","value":"english"}""")]
    [InlineData("hush.on", "{}")]
    [InlineData("watch.add", """{"url":"https://example.com/a","label":"x"}""")]
    public void The_rest_has_no_kind_and_stays_as_it_was(string tool, string args) => Assert.Null(Trust.KindOf(Call(tool, args)));

    [Fact]
    public void She_cannot_raise_her_own_trust()
    {
        foreach (var key in Trust.Keys)
            foreach (var source in Enum.GetValues<ActSource>())
                Assert.Equal(Verdict.Refuse, Decide(Call("settings.set", $$"""{"key":"{{key}}","value":"alone"}"""), TrustKind.Time, TrustLevel.Ask, source).Verdict);
    }

    [Fact]
    public void Settings_start_alone_take_only_the_three_levels_and_tell_the_engine()
    {
        var s = new SaharSettings();
        foreach (var k in Enum.GetValues<TrustKind>()) Assert.Equal(TrustLevel.Alone, Trust.Of(s, k));
        foreach (var (key, kind) in Trust.Keys.Zip(Enum.GetValues<TrustKind>()))
        {
            var next = SettingsPatch.Apply(s, key, JsonDocument.Parse("\"no\"").RootElement, out var error);
            Assert.Null(error);
            Assert.Equal(TrustLevel.No, Trust.Of(next, kind));
            Assert.Contains("mind", SettingsChanges.Between(s, next));
            SettingsPatch.Apply(s, key, JsonDocument.Parse("\"everything\"").RootElement, out error);
            Assert.NotNull(error);
        }
    }
}
