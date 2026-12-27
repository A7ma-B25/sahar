using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Eyes;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Self;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Voice;
using Sahar.Core.Nucleus;
using Sahar.Core.Settings;
using Sahar.Engine.Diagnostics;


namespace Sahar.Engine.Mind;

// 27/12 «افحصي حالك»: the facts of this moment, from her Mind when it answers and from the engine itself when it does not. One path for her own
// tool (self.check) and for her tray menu, which works with her brain gone. Logs: how many of each, and the ids of what is broken.
internal sealed partial class MindEngine
{
    private static readonly TimeSpan SelfWait = TimeSpan.FromSeconds(4);
    private string? _lastTurnError;

    /// <summary>The newer version she was offered, when there is one (the App's update tool knows).</summary>
    public Func<string?>? NewerVersion { get; set; }

    partial void AttachSelf()
    {
        Received += m =>
        {
            if (m.T == "error" && m.Id is not null) _lastTurnError = m.Error;
            else if (m.T == "say" && m.Final == true) _lastTurnError = null;
        };
    }

    /// <summary>From her tray menu: her chat opens and the answer comes there, with her brain or without it.</summary>
    internal async void SelfCheckHere()
    {
        try { Chat?.JobLine(Address.ToYou(SelfCheck.Say(await SelfCheckAsync()))); }
        catch (Exception e) { Log.Write($"self: failed {e.GetType().Name}"); }
    }

    internal async Task<ToolOutcome> SelfToolAsync() => new(true, Address.ToYou(SelfCheck.Say(await SelfCheckAsync())));

    internal async Task<IReadOnlyList<SelfLine>> SelfCheckAsync()
    {
        var s = Settings();
        bool answers = s.MindEnabled && await AskMindAsync();
        var facts = await Task.Run(() => Facts(s, answers));
        var all = SelfCheck.Of(facts);
        var bad = all.Where(l => l.State == SelfState.Bad).Select(l => l.Id).ToList();
        Log.Write(FormattableString.Invariant($"self: good={all.Count(l => l.State == SelfState.Good)} off={all.Count(l => l.State == SelfState.Off)} unknown={all.Count(l => l.State == SelfState.Unknown)} bad={(bad.Count == 0 ? "-" : string.Join(",", bad))}"));
        return all;
    }

    /// <summary>Asks her Mind how its parts are (its process starts for it, never her model); true when it answered, whatever part came late.</summary>
    private async Task<bool> AskMindAsync()
    {
        string[] wanted = ["voice-status", "eyes-status", "online-status", "hermes-status"];
        var came = new ConcurrentDictionary<string, bool>();
        void Seen(MindMsg m) { if (wanted.Contains(m.T)) came[m.T] = true; }
        Received += Seen;
        try
        {
            if (!EnsureAndSend(new MindMsg { T = "ear", Op = "status" })) return false;
            Send(new MindMsg { T = "eyes", Op = "status" });
            Send(new MindMsg { T = "online", Op = "status" });
            Send(new MindMsg { T = "job-op", Op = "status" });
            for (var t = System.Diagnostics.Stopwatch.StartNew(); t.Elapsed < SelfWait && came.Count < wanted.Length;) await Task.Delay(50);
            return !came.IsEmpty;
        }
        finally { Received -= Seen; }
    }

    private SelfFacts Facts(SaharSettings s, bool answers)
    {
        var ear = answers ? Read(_voiceStatus, VoiceJson.Default.VoiceStatus) : null;
        var eyes = answers ? Read(_eyesStatus, EyesJson.Default.EyesStatus) : null;
        var (check, key) = answers ? Research() : (null, null);
        var online = answers ? _online?.Providers : null;
        return new()
        {
            MindOn = s.MindEnabled, MindAnswers = answers, HasModel = Script is not null || ActiveModel() is not null, ChatsOnline = s.MindChatBrain == "online", LocalOnly = s.MindLocalOnly,
            LastError = _lastTurnError, Ear = ear?.Phase, EarReady = ear?.ModelReady == true, GroqKey = ear?.GroqKey,
            OnlineKeys = online?.Count(p => p.Key), OnlineOut = online is not null && online.Any(p => p.Key) && online.Where(p => p.Key).All(p => p.Exhausted), Net = OnTheNet(),
            EyesOn = s.EyesOn, EyesReady = eyes is null ? null : eyes.Ready || eyes.SitsIn, ResearchOn = s.HermesEnabled, ResearchCheck = check, ResearchKey = key,
            MemoryOk = _memory?.Status is not StoreStatus.Locked, Learns = LearnConsent.From(s).Any, FreeGb = FreeGb(),
            Version = Sahar.Core.CoreInfo.Version, Newer = NewerVersion?.Invoke(), PlanWaits = _approvals.Pending().Any(p => p.Tool == CoreWire.Go),
        };
    }

    private static T? Read<T>(string json, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type) where T : class
    {
        try { return JsonSerializer.Deserialize(json, type); } catch (JsonException) { return null; }
    }

    /// <summary>The researcher her PC can use: a profile that is fine wins over one that is not.</summary>
    private (string? Check, bool? Key) Research()
    {
        if (_hermes is null) return (null, null);
        try
        {
            using var d = JsonDocument.Parse(_hermes);
            var checks = new List<string>();
            bool key = false;
            foreach (var who in new[] { "online", "local" })
            {
                if (d.RootElement.GetProperty("checks").TryGetProperty(who, out var c) && c.ValueKind == JsonValueKind.String) checks.Add(c.GetString()!);
                key |= d.RootElement.GetProperty("keys").TryGetProperty(who, out var k) && k.ValueKind == JsonValueKind.True;
            }
            return (checks.Contains("ok") ? "ok" : checks.FirstOrDefault(), key);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return (null, null); }
    }

    private static bool OnTheNet()
    {
        try
        {
            return Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile()?.GetNetworkConnectivityLevel()
                == Windows.Networking.Connectivity.NetworkConnectivityLevel.InternetAccess;
        }
        catch (Exception) { return false; }
    }

    /// <summary>The fuller of the two drives she writes to: his things, and her big files.</summary>
    private static int? FreeGb()
    {
        try
        {
            return new[] { MindPaths.Personal, MindPaths.Ear }.Select(p => Path.GetPathRoot(Path.GetFullPath(p))!).Distinct()
                .Min(root => (int)(new DriveInfo(root).AvailableFreeSpace >> 30));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
}
