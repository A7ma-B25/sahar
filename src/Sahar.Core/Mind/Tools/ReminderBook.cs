using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Mind.Tools;

/// <summary>One reminder: his words (encrypted at rest), when, and whether she set it on her own.</summary>
public sealed record Reminder(string Id, string Text, DateTimeOffset Due, bool Self);

/// <summary>0.32: what to do with a reminder that is due: say it, wait for a calm moment, wait until he is back, or wait until
/// the full screen she is hidden behind ends.</summary>
public enum ReminderStep { Speak, WaitGate, WaitHim, WaitScreen }

/// <summary>
/// Her reminders (reminder.set), kept in the encrypted box so they survive a restart. One she set on her own speaks
/// only when the initiative gate is open (it waits otherwise); one he asked for speaks on time, like his timer. 0.32: both
/// stay until he is back.
/// Never throws. 0.32: a box that is busy is «not loaded» (nothing is written over what it holds, and it is asked again at
/// most every 30 s); one that does not open is kept aside and the book starts empty; a reminder that was not saved is
/// not kept, and <see cref="Add"/> says so.
/// </summary>
public sealed class ReminderBook(ISecretBox box, Func<DateTimeOffset> now)
{
    public const string File = "reminders";
    private static readonly TimeSpan AskAgain = TimeSpan.FromSeconds(30);   // a busy box can block 15 s
    private ISecretBox _box = box;
    private List<Reminder>? _list;   // null: not loaded
    private bool _unsaved;           // a removal the box did not take yet
    private bool _damaged;
    private readonly HashSet<string> _reached = [];   // told outside already, this run
    private DateTimeOffset? _asked;

    /// <summary>False while the box could not be read: what it holds is not known.</summary>
    public bool Loaded => _list is not null;

    /// <summary>True once after a damaged box was put aside.</summary>
    public bool TakeDamaged()
    {
        bool was = _damaged;
        _damaged = false;
        return was;
    }

    public IReadOnlyList<Reminder> Pending() => List().OrderBy(r => r.Due).ToList();

    public IReadOnlyList<Reminder> Due() => List().Where(r => r.Due <= now()).OrderBy(r => r.Due).ToList();

    /// <summary>Null = not saved (and not kept).</summary>
    public Reminder? Add(string text, DateTimeOffset due, bool self)
    {
        if (Load() is not { } list) return null;
        var r = new Reminder(Guid.NewGuid().ToString("n"), text, due, self);
        list.Add(r);
        if (Save(list)) return r;
        list.Remove(r);
        return null;
    }

    /// <summary>True when it was there. A write that fails is tried again at the next call.</summary>
    public bool Remove(string id)
    {
        if (Load() is not { } list || list.RemoveAll(r => r.Id == id) == 0) return false;
        _unsaved = !Save(list);
        return true;
    }

    /// <summary>0.32 «انسي كل شي»: the list and any unsaved write are dropped, and from now on it uses <paramref name="fresh"/>
    /// (the box it had saw the old key). A file the shred could not take is written over, never read.</summary>
    public void Reset(ISecretBox fresh)
    {
        _box = fresh;
        _list = [];
        _damaged = false;
        _reached.Clear();
        _unsaved = fresh.Names().Contains(File);
    }

    public bool Has(string id) => List().Any(r => r.Id == id);

    /// <summary>His own reminder told outside, once a run: one that was not sent (quiet hours, the day's cap, no Mind) may be
    /// tried again. True when it went now.</summary>
    public bool Reach(Reminder r, Func<string, bool> send) => !r.Self && !_reached.Contains(r.Id) && send(r.Text) && _reached.Add(r.Id);

    /// <summary>Not here, for a reminder (review I3): a locked session; or nothing touched for 5 minutes, unless a video plays
    /// or something is full screen (a film, a game with a controller): then he is here.</summary>
    public static bool Away(bool idle, bool locked, bool video, bool fullscreen) => locked || (idle && !video && !fullscreen);

    /// <param name="covered">She is hidden behind a full screen on her own monitor: a bubble now would not be seen.</param>
    public static ReminderStep Step(Reminder r, bool gateOpen, bool away, bool covered = false) =>
        away ? ReminderStep.WaitHim : r.Self && !gateOpen ? ReminderStep.WaitGate : covered ? ReminderStep.WaitScreen : ReminderStep.Speak;

    private List<Reminder> List()
    {
        if (Load() is not { } list) return [];
        if (_unsaved) Save(list);
        return list;
    }

    private List<Reminder>? Load()
    {
        if (_list is not null) return _list;
        if (_asked is { } at && now() >= at && now() - at < AskAgain) return null;
        _asked = now();
        try
        {
            if (!_box.TryRead(File, out var bytes)) return null;
            if (bytes is null && !_box.Names().Contains(File)) return _list = [];
            if (Parse(bytes) is { } good) return _list = good;
            if (!_box.KeepAside(File)) return null;
            _damaged = true;
            return _list = [];
        }
        catch (Exception) { return null; }
    }

    private static List<Reminder>? Parse(byte[]? bytes)
    {
        try { return bytes is null ? null : JsonSerializer.Deserialize(bytes, ReminderJson.Default.ListReminder); }
        catch (JsonException) { return null; }
    }

    private bool Save(List<Reminder> list)
    {
        try { _box.Write(File, JsonSerializer.SerializeToUtf8Bytes(list, ReminderJson.Default.ListReminder)); }
        catch (Exception) { return false; }
        _unsaved = false;
        return true;
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(List<Reminder>))]
public sealed partial class ReminderJson : JsonSerializerContext;
