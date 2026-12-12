using System.Security.Cryptography;
using System.Text.Json;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Mind.Approvals;

/// <summary>
/// The book of asks, in the encrypted box (never a plain file). Same shape as the action log: one lock, each operation
/// reads the box, changes it, writes it back. A box that cannot be read means nothing is pending and nothing runs;
/// a box that cannot be written means <see cref="Open"/> gives null. Never throws, never logs.
/// </summary>
public sealed class ApprovalBook(ISecretBox box, Func<DateTimeOffset> now)
{
    /// <summary>The box name (lower-case letters, digits, - and _ only).</summary>
    public const string File = "approvals";
    public static readonly TimeSpan Moment = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan Wait = TimeSpan.FromHours(24);
    public static readonly TimeSpan Question = TimeSpan.FromDays(7);
    /// <summary>The name a «سؤال» carries. It is no tool: not in the catalog, never announced, never run.</summary>
    public const string SuggestTool = "meet.suggest";
    /// <summary>2هـ-2: the name a memory fix carries. Like <see cref="SuggestTool"/> it is no tool: the brain can never call it.</summary>
    public const string FixTool = "memory.fix";
    public static readonly TimeSpan Keep = TimeSpan.FromDays(30);
    // Process-wide: the engine rebuilds its stores, so several books can share one box, and the box locks each read and write apart.
    private static readonly object _gate = new();

    private bool _damaged;

    /// <summary>True once after a box file that did not open was kept aside (the book then started empty).</summary>
    public bool TakeDamaged()
    {
        lock (_gate)
        {
            bool was = _damaged;
            _damaged = false;
            return was;
        }
    }

    public Approval? Open(ToolCall call, ApprovalKind kind, ApprovalTurn turn, string question, DateTimeOffset? notAfter = null, string? target = null)
    {
        lock (_gate)
        {
            if (Load() is not { } f) return null;
            var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
            var at = now();
            var r = new Approval(id, ApprovalPrint.Of(call.Tool, call.Args, turn.Source, turn.TurnId, id), kind, ApprovalState.Pending,
                call.Tool, ApprovalPrint.Canonical(call.Args), turn, question, at, at + Wait,   // a moment's two minutes start at Shown
                NotAfter: notAfter, Target: target);
            f.Items.Add(r);
            return Save(f) ? r : null;
        }
    }

    /// <summary>2د: a meeting's suggestion, as text only, in the box for seven days. Null when the box cannot be written.</summary>
    public Approval? Suggest(string text, string meetingId, string? target = null)
    {
        lock (_gate)
        {
            if (Load() is not { } f) return null;
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms)) { w.WriteStartObject(); w.WriteString("text", text); w.WriteEndObject(); }
            using var doc = JsonDocument.Parse(ms.ToArray());
            var args = doc.RootElement;
            var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
            var at = now();
            var turn = new ApprovalTurn(meetingId, "meeting", ActSource.Self, false, null, false);
            var r = new Approval(id, ApprovalPrint.Of(SuggestTool, args, turn.Source, turn.TurnId, id), ApprovalKind.Question, ApprovalState.Pending,
                SuggestTool, ApprovalPrint.Canonical(args), turn, text, at, at + Question, InBox: true, Target: target);
            f.Items.Add(r);
            return Save(f) ? r : null;
        }
    }

    /// <summary>2هـ-2: a memory fix, in the box for seven days. Every label and id (and what each item looked like) is in the
    /// sealed args. Null when the box cannot be written.</summary>
    public Approval? AddFix(string question, IReadOnlyList<FixOption> options, string meetingId, string? target = null)
    {
        lock (_gate)
        {
            if (Load() is not { } f) return null;
            var args = MemoryFix.ArgsOf(options);
            var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
            var at = now();
            var turn = new ApprovalTurn(meetingId, "meeting", ActSource.Self, false, null, false);
            var r = new Approval(id, ApprovalPrint.Of(FixTool, args, turn.Source, turn.TurnId, id), ApprovalKind.MemoryFix, ApprovalState.Pending,
                FixTool, ApprovalPrint.Canonical(args), turn, question, at, at + Question, InBox: true, Target: target, Options: options);
            f.Items.Add(r);
            return Save(f) ? r : null;
        }
    }

    /// <summary>His pick on a memory fix, under one lock: the print and the options must still be what was asked (else
    /// Refused "changed"), <paramref name="pick"/> in range, and only the one call that moves it from Pending gets First and the
    /// option. The change itself is <see cref="MemoryFix.Apply"/>, done by the caller.</summary>
    public (Approval? Request, FixOption? Option, bool First) Choose(string id, int pick)
    {
        lock (_gate)
        {
            if (Load() is not { } f) return (null, null, false);
            int i = f.Items.FindIndex(r => r.Id == id);
            if (i < 0) return (null, null, false);
            var r = f.Items[i];
            if (r.State != ApprovalState.Pending || r.Kind != ApprovalKind.MemoryFix) return (r, null, false);
            var opts = Matches(r) ? MemoryFix.Parse(r.Args) : null;
            if (opts is null || !MemoryFix.Same(opts, r.Options))
            {
                f.Items[i] = r = r with { State = ApprovalState.Refused, Reason = "changed", AnsweredAt = now() };
                return (Save(f) ? r : null, null, false);
            }
            if (pick < 0 || pick >= opts.Count) return (r, null, false);
            f.Items[i] = r = r with { State = ApprovalState.Done, Reason = "pick=" + pick.ToString(System.Globalization.CultureInfo.InvariantCulture), AnsweredAt = now() };
            return Save(f) ? (r, opts[pick], true) : (null, null, false);
        }
    }

    /// <summary>Under one lock. Only a still-Pending request whose print still matches its stored fields moves on;
    /// First is true for exactly the one call that made the move.</summary>
    public (Approval? Request, bool First) Answer(string id, bool yes)
    {
        lock (_gate)
        {
            if (Load() is not { } f) return (null, false);
            int i = f.Items.FindIndex(r => r.Id == id);
            if (i < 0) return (null, false);
            var r = f.Items[i];
            if (r.State != ApprovalState.Pending || r.Kind == ApprovalKind.MemoryFix) return (r, false);   // a fix is answered by a pick, never yes/no
            ApprovalState state; string? reason = null;
            if (!Matches(r)) { state = ApprovalState.Refused; reason = "changed"; }
            else if (r.Kind == ApprovalKind.Question)   // his answer is only recorded: never Approved, so nothing can run on it
            {
                state = yes ? ApprovalState.Done : ApprovalState.Refused;
                reason = yes ? "yes" : "no";
            }
            else if (yes) state = ApprovalState.Approved;
            else { state = ApprovalState.Refused; reason = "no"; }
            r = r with { State = state, Reason = reason, AnsweredAt = now() };
            f.Items[i] = r;
            // Could not save: nothing was recorded, so nothing may run on this answer.
            if (!Save(f)) return (null, false);
            return (r, reason != "changed");
        }
    }

    public void Settle(string id, ApprovalState state, string? reason = null, string? said = null) =>
        Change(id, r => r with { State = state, Reason = reason, Said = said, AnsweredAt = r.AnsweredAt ?? now() });

    /// <summary>A moment's card is up now: its two minutes start here, not when it was queued behind another card (a yes
    /// inside them is never «لا»). Until shown it is bounded by the day, and its turn ending or her restart drops it.
    /// A wait keeps its day from the ask.</summary>
    public void Shown(string id) => Change(id, r => r is { State: ApprovalState.Pending, Kind: ApprovalKind.Moment } ? r with { ExpiresAt = now() + Moment } : r);

    public void ToBox(string id) => Change(id, r => r with { InBox = true });

    public IReadOnlyList<Approval> Pending()
    {
        lock (_gate) return Load()?.Items.Where(r => r.State == ApprovalState.Pending).OrderByDescending(r => r.AskedAt).ToList() ?? [];
    }

    public IReadOnlyList<Approval> Recent()
    {
        lock (_gate) return Load()?.Items.OrderByDescending(r => r.AskedAt).ToList() ?? [];
    }

    /// <summary>A new run of the program: no moment can still be answered; waits stay.</summary>
    public void Restarted()
    {
        lock (_gate)
        {
            if (Load() is not { } f) return;
            bool changed = false;
            for (int i = 0; i < f.Items.Count; i++)
                if (f.Items[i] is { State: ApprovalState.Pending, Kind: ApprovalKind.Moment } r)
                {
                    f.Items[i] = r with { State = ApprovalState.Dropped, AnsweredAt = now() };
                    changed = true;
                }
            // An empty or unchanged book writes nothing: her mind folder stays empty when she keeps nothing.
            if (changed) Save(f);
        }
    }

    /// <summary>True when this print already belongs to an answered, expired or dropped request (even a pruned one).</summary>
    public bool Used(string print)
    {
        lock (_gate) return Load() is { } f && (f.Used.Contains(print) || f.Items.Any(r => r.Print == print && r.State != ApprovalState.Pending));
    }

    private void Change(string id, Func<Approval, Approval> edit)
    {
        lock (_gate)
        {
            if (Load() is not { } f) return;
            int i = f.Items.FindIndex(r => r.Id == id);
            if (i < 0) return;
            f.Items[i] = edit(f.Items[i]);
            Save(f);
        }
    }

    private static bool Matches(Approval r)
    {
        try
        {
            using var doc = JsonDocument.Parse(r.Args);
            return ApprovalPrint.Of(r.Tool, doc.RootElement, r.Turn.Source, r.Turn.TurnId, r.Id) == r.Print;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>The file with expiry applied and bodies older than <see cref="Keep"/> folded into the used list; null
    /// when the box cannot be read this moment (busy, locked, forgotten key). A file that does not open is kept aside (never
    /// written over, as the reminders) and the book starts empty; one that cannot be moved is not written either (null).</summary>
    private ApprovalFile? Load()
    {
        byte[]? bytes;
        try { if (!box.TryRead(File, out bytes)) return null; }
        catch (Exception) { return null; }
        ApprovalFile? f = null;
        if (bytes is not null)
        {
            try { f = JsonSerializer.Deserialize(bytes, ApprovalJson.Default.ApprovalFile); }
            catch (JsonException) { }
        }
        if (f is null && (bytes is not null || box.Names().Contains(File)))
        {
            if (!box.KeepAside(File)) return null;
            _damaged = true;
        }
        f = new ApprovalFile(f?.Items?.Where(r => r is not null).ToList() ?? [], f?.Used ?? []);
        var t = now();
        var cut = t - Keep;
        for (int i = f.Items.Count - 1; i >= 0; i--)
        {
            var r = f.Items[i];
            if (r.State == ApprovalState.Pending && t > r.ExpiresAt) f.Items[i] = r = r with { State = ApprovalState.Expired, AnsweredAt = r.ExpiresAt };
            if ((r.AnsweredAt ?? r.AskedAt) < cut)
            {
                // ponytail: one 64-char print per answered request, forever; move to its own file if it ever passes a few MB.
                if (!f.Used.Contains(r.Print)) f.Used.Add(r.Print);
                f.Items.RemoveAt(i);
            }
        }
        return f;
    }

    private bool Save(ApprovalFile f)
    {
        try { box.Write(File, JsonSerializer.SerializeToUtf8Bytes(f, ApprovalJson.Default.ApprovalFile)); return true; }
        catch (Exception) { return false; }
    }
}
