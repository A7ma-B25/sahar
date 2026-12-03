using System.Text.Json;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Settings;

namespace Sahar.Core.Mind.Autonomy;

/// <summary>0.31 «استقلاليتي»: by herself | asks him | not at all.</summary>
public enum TrustLevel { Alone, Ask, No }

/// <summary>The kinds of her own reversible world: timers and reminders, music, moves and games, notes and shelf.</summary>
public enum TrustKind { Time, Music, Play, Notes }

/// <summary>His «لا» to an ask of hers, kind by kind (in memory): she does not ask again for an hour.</summary>
public sealed class TrustAsked
{
    private readonly Dictionary<TrustKind, DateTimeOffset> _no = [];
    public void No(TrustKind kind, DateTimeOffset now) => _no[kind] = now;
    public bool SaidNo(TrustKind kind, DateTimeOffset now) => _no.TryGetValue(kind, out var at) && now - at < TimeSpan.FromHours(1);
}

/// <summary>What he lets her do by herself, kind by kind. It only narrows <see cref="AutonomyPolicy"/>: nothing new becomes hers.</summary>
public static class Trust
{
    /// <summary>The settings keys, in <see cref="TrustKind"/>'s order.</summary>
    public static IReadOnlyList<string> Keys { get; } = ["mindTrustTime", "mindTrustMusic", "mindTrustPlay", "mindTrustNotes"];

    public static TrustKind? KindOf(ToolCall call) => call.Tool switch
    {
        "settings.set" => call.Args.ValueKind == JsonValueKind.Object && call.Args.TryGetProperty("key", out var k)
            && k.ValueKind == JsonValueKind.String && ToolCatalog.SettingsA.Contains(k.GetString()!) ? TrustKind.Play : null,
        // what she only offers (it asks even on «لحالي»): a «لا» to its kind is a «لا» to it too
        "games.open" => TrustKind.Play,
        "note.open" or "shelf.open" => TrustKind.Notes,
        var tool => KindOf(tool),
    };

    public static TrustKind? KindOf(string tool) => tool switch
    {
        "timer.start" or "timer.cancel" or "reminder.set" => TrustKind.Time,
        "music.control" => TrustKind.Music,
        "move.play" or "game.start" => TrustKind.Play,
        "note.save" or "shelf.tidy" => TrustKind.Notes,
        _ => null,
    };

    public static TrustLevel Of(SaharSettings s, TrustKind kind) => kind switch
    {
        TrustKind.Time => s.MindTrustTime,
        TrustKind.Music => s.MindTrustMusic,
        TrustKind.Play => s.MindTrustPlay,
        _ => s.MindTrustNotes,
    };
}
