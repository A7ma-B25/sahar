using System.Globalization;
using System.Text.Json;
using Sahar.Core.Heart;
using Sahar.Core.Mind.Log;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;

namespace Sahar.Core.Mind.Life;

/// <summary>What a life job needs from settings and hello: her daily brain minutes, «تعلّمي من حكينا», her language and
/// how she names him (the name reaches her local prompt only, never a log).</summary>
public sealed record LifeContext(int LimitMinutes, bool LearnChats, bool English, MindAddress Who);

/// <summary>
/// 0.26 «دفتري»: the Mind's life job (<c>life</c> → <c>life-done</c>), on her LOCAL brain only — the constructor takes
/// one <see cref="ILlm"/>, the local one; nothing here can reach an online provider. <c>journal</c>: her page, one call
/// per part of the day (bug 8), then the day review (a second call, while the budget allows); <c>note</c>: a short note on a strong moment. The
/// model's wall time is charged to the day the job started, whatever happens (a good page, bad output, a chat that
/// cancels it). Bad output stores nothing and the raw text is never kept. Logs kinds, counts and ms only.
/// </summary>
public sealed class LifeRunner(
    ILlm local, JournalStore journal, Func<DateOnly, IReadOnlyList<ActionEntry>> actions, Func<DateOnly, IReadOnlyList<string>> chatGists,
    Func<LifeContext> context, Func<DateTimeOffset> now, Func<int> slowTurns, Action<string> log)
{
    public const string Budget = "budget", Busy = "busy", BadOutput = "bad-output", Model = "model", Cancelled = "cancelled";

    /// <summary>Loads her local model (the Mind's warm-up), after the cheap refusals and before her clock starts: a
    /// refused job never loads her brain, and the load is not thinking time.</summary>
    public Func<CancellationToken, Task>? Warm { get; init; }

    public async Task<MindMsg> RunAsync(MindMsg req, CancellationToken ct)
    {
        var ctx = context();
        var budget = new LifeBudget(ctx.LimitMinutes);
        var started = now();
        var chargeDay = LifeSchedule.Today(started);
        var data = Data.Parse(req.Data, started);
        string op = req.Op == "note" ? "note" : "journal";
        if (!budget.Allows(journal.UsedOn(chargeDay)))
        {
            log($"life: {op} refused (budget)");
            return Done(req, op, false, Budget, null, chargeDay, budget);
        }
        if (op == "journal" && journal.Day(data.Day)?.Entry is not null)
        {
            log("life: journal already written");
            return Done(req, op, true, null, "[]", chargeDay, budget);
        }
        if (Warm is { } warm) await warm(ct);
        var clock = now();
        int Charge()
        {
            var (_, seconds) = LifeBudget.Charge(clock, now() - clock);
            journal.AddUsed(chargeDay, seconds);
            clock = now();
            return seconds;
        }
        try
        {
            if (op == "note") return await Note(req, data, ctx, chargeDay, budget, Charge, ct);

            // bug 8 (owner 08/12): her page in parts — what she felt and why, through the whole day
            var (digest, did) = Digest(data, ctx);
            var past = Past(data.Day, digest.Last7);
            bool Allows() => budget.Allows(journal.UsedOn(chargeDay));
            var parts = new List<string>();
            bool first = true;
            foreach (var (part, notes) in Parts(digest, did, started.Offset))
            {
                if (!first && !Allows()) { log("life: journal budget, page ends early"); break; }
                first = false;
                if (await Part(notes, part, ctx, past, Allows, Charge, ct) is { } text) parts.Add(text);
            }
            if (parts.Count == 0)
            {
                log(FormattableString.Invariant($"life: journal bad-output used={journal.UsedOn(chargeDay)}s"));
                return Done(req, op, false, BadOutput, null, chargeDay, budget);
            }
            var entry = string.Join("\n\n", parts);
            LifeReview? review = null;
            if (Allows())
            {
                try
                {
                    var rawReview = await Ask(LifePrompt.Review(digest, ctx.Who, ctx.English), LifePrompt.ReviewSchema, LifePrompt.ReviewSampling, ct);
                    review = LifeParse.Review(rawReview, ctx.English);
                    if (review is null) log("life: review bad-output");
                }
                catch (MindRuntimeException e) { log($"life: review {e.Code}"); }
                catch (OperationCanceledException) { log("life: review cancelled"); }   // a chat came: her good page stays
                finally { Charge(); }
            }
            var o = new JournalOut(entry, review?.Summary ?? "", review?.Ideas ?? []);
            bool kept = journal.Write(data.Day, o, now(), data.CatchUp);
            log(FormattableString.Invariant($"life: journal {(kept ? "written" : "not kept")} words={LifeParse.Words(entry)} parts={parts.Count} ideas={o.Ideas.Count} used={journal.UsedOn(chargeDay)}s catchUp={data.CatchUp}"));
            return kept
                ? Done(req, op, true, null, JsonSerializer.Serialize(o.Ideas.ToArray(), LifeWireJson.Default.StringArray), chargeDay, budget)
                : Done(req, op, false, Busy, null, chargeDay, budget);
        }
        catch (OperationCanceledException)
        {
            int s = Charge();
            log(FormattableString.Invariant($"life: {op} cancelled {s}s"));
            return Done(req, op, false, Cancelled, null, chargeDay, budget);
        }
        catch (MindRuntimeException e)
        {
            Charge();
            log($"life: {op} {e.Code}");
            return Done(req, op, false, Model, null, chargeDay, budget);
        }
    }

    private async Task<MindMsg> Note(MindMsg req, Data data, LifeContext ctx, DateOnly chargeDay, LifeBudget budget, Func<int> charge, CancellationToken ct)
    {
        if (data.NoteFeeling is not { } f)
        {
            log("life: note bad-request");
            return Done(req, "note", false, BadOutput, null, chargeDay, budget);
        }
        string raw;
        try { raw = await Ask(LifePrompt.Note(f, data.NoteEvent ?? HeartDay.TimeEvent, ctx.Who, ctx.English), null, LifePrompt.NoteSampling, ct); }
        finally { charge(); }
        if (LifeParse.Note(raw, ctx.English) is not { } text)
        {
            log("life: note bad-output");
            return Done(req, "note", false, BadOutput, null, chargeDay, budget);
        }
        bool kept = journal.AddNote(data.Day, now(), text);
        log($"life: note {(kept ? "written" : "not kept")}");
        return Done(req, "note", kept, kept ? null : Busy, null, chargeDay, budget);
    }

    /// <summary>One part of her page: asked once; a broken answer or one that stops mid-sentence is asked again plainly, a
    /// repeat of her last days with <see cref="LifePrompt.RetryLine"/> — once, while her minutes allow. A retry that fails, or
    /// is worse than a first answer that was only cut, keeps the first; a cut answer keeps its whole sentences; null leaves
    /// this part out. A chat (cancel) ends the whole page.</summary>
    private async Task<string?> Part(LifeDigest notes, DayPart part, LifeContext ctx, IReadOnlyList<string> past, Func<bool> allows, Func<int> charge, CancellationToken ct)
    {
        var raw = await Ask(LifePrompt.Part(notes, part, ctx.Who, ctx.English), LifePrompt.JournalSchema, LifePrompt.JournalSampling, ct);
        charge();
        var text = LifeParse.Journal(raw, ctx.English)?.Entry;
        bool repeats = text is not null && LifeParse.Repeats(text, past);
        bool cut = text is not null && !LifeParse.Finished(text);
        if (text is not null) text = LifeParse.Whole(text);
        if (text is not null && !repeats && !cut || !allows()) return text;
        log(repeats ? "life: part repeats, retry" : cut ? "life: part cut, retry" : "life: part bad-output, retry");
        try
        {
            var again = await Ask(LifePrompt.Part(notes, part, ctx.Who, ctx.English, retry: repeats), LifePrompt.JournalSchema, LifePrompt.JournalSampling, ct);
            if (LifeParse.Journal(again, ctx.English)?.Entry is not { } second) return text;
            var whole = LifeParse.Whole(second);
            bool worse = cut && !repeats && (LifeParse.Repeats(second, past) || !LifeParse.Finished(second) && whole.Length < text!.Length);
            return worse ? text : whole;
        }
        catch (MindRuntimeException e) { log($"life: retry {e.Code}"); return text; }
        finally { charge(); }
    }

    /// <summary>The parts of her page, in order, each with its own notes: a time part only when something happened in it
    /// (a heart mark or something she did) — nothing is invented for an empty afternoon; then the closing, with the whole
    /// day and his chats.</summary>
    private static IEnumerable<(DayPart Part, LifeDigest Notes)> Parts(LifeDigest day, IReadOnlyList<ActionEntry> did, TimeSpan offset)
    {
        foreach (var part in (DayPart[])[DayPart.Morning, DayPart.Afternoon, DayPart.Evening])
        {
            var heart = day.Heart.Where(m => LifePrompt.PartOf(m.At) == part).ToList();
            var acts = did.Where(a => LifePrompt.PartOf(TimeOnly.FromTimeSpan(a.At.ToOffset(offset).TimeOfDay)) == part).ToList();
            if (heart.Count == 0 && acts.Count == 0) continue;
            yield return (part, day with { Heart = heart, ActionKinds = Kinds(acts), ChatGists = [] });
        }
        yield return (DayPart.Closing, day);
    }

    private static Dictionary<string, int> Kinds(IEnumerable<ActionEntry> acts) =>
        acts.GroupBy(a => a.Tool, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

    private async Task<string> Ask(IReadOnlyList<ChatMessage> messages, string? schema, Sampling sampling, CancellationToken ct) =>
        (await local.CompleteAsync(new LlmRequest(messages, schema, sampling), null, ct)).Text;

    private (LifeDigest Day, IReadOnlyList<ActionEntry> Did) Digest(Data d, LifeContext ctx)
    {
        var day = actions(d.Day);
        // her own words and pages (own.*) are not what she did for him; nor is what failed or he refused (Perf counts those)
        var did = day.Where(a => !OwnDecisions.Is(a) && a.Outcome is ActionOutcome.Done or ActionOutcome.AskedYes or ActionOutcome.Undone).ToList();
        // «تعلّمي من حكينا» off: his chats are not even read.
        IReadOnlyList<string> gists = ctx.LearnChats ? LifeDigest.ForPrompt(true, chatGists(d.Day)) : [];
        return (new LifeDigest(d.Day, d.CatchUp, d.Heart, Kinds(did), gists, PerfDigest.From(day, slowTurns()), journal.Summary(d.Day.AddDays(-1)), Last7(d.Day)), did);
    }

    /// <summary>The summaries of the 7 days before <paramref name="day"/>, newest first (those she has). Never logged.</summary>
    private IReadOnlyList<string> Last7(DateOnly day) =>
        [.. Enumerable.Range(1, 7).Select(i => journal.Summary(day.AddDays(-i))).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!)];

    /// <summary>What a new page is checked against: the last 7 days' summaries (read once, for the digest) and full pages. Memory only, never logged.</summary>
    private IReadOnlyList<string> Past(DateOnly day, IReadOnlyList<string>? last7) =>
        [.. last7 ?? [], .. Enumerable.Range(1, 7).Select(i => journal.Day(day.AddDays(-i))?.Entry).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!)];

    private MindMsg Done(MindMsg req, string op, bool ok, string? error, string? ideas, DateOnly chargeDay, LifeBudget budget) => new()
    {
        T = "life-done", Id = req.Id, Op = op, Ok = ok, Error = error, Text = ideas,
        Data = FormattableString.Invariant($"{{\"usedSeconds\":{journal.UsedOn(chargeDay)},\"limit\":{budget.LimitMinutes}}}"),
    };

    /// <summary>The request's data: <c>{day, catchUp, heart:[{at,f,v,ev}], note:{f,ev}}</c>; anything odd is dropped.</summary>
    private sealed record Data(DateOnly Day, bool CatchUp, IReadOnlyList<HeartMark> Heart, Feeling? NoteFeeling, string? NoteEvent)
    {
        public static Data Parse(string? json, DateTimeOffset started)
        {
            var day = LifeSchedule.Today(started);
            bool catchUp = false;
            var heart = new List<HeartMark>();
            Feeling? nf = null;
            string? ne = null;
            try
            {
                using var doc = JsonDocument.Parse(string.IsNullOrEmpty(json) ? "{}" : json);
                var r = doc.RootElement;
                if (r.ValueKind == JsonValueKind.Object)
                {
                    if (r.TryGetProperty("day", out var d) && d.ValueKind == JsonValueKind.String
                        && DateOnly.TryParseExact(d.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dd)) day = dd;
                    catchUp = r.TryGetProperty("catchUp", out var c) && c.ValueKind == JsonValueKind.True;
                    if (r.TryGetProperty("heart", out var h) && h.ValueKind == JsonValueKind.Array)
                        foreach (var m in h.EnumerateArray().Take(HeartDay.Kept))
                            if (Mark(m) is { } mark) heart.Add(mark);
                    if (r.TryGetProperty("note", out var n) && n.ValueKind == JsonValueKind.Object)
                    {
                        nf = Feelings.Parse(Str(n, "f"));
                        ne = Id(Str(n, "ev"));
                    }
                }
            }
            catch (JsonException) { }
            return new Data(day, catchUp, heart, nf, ne);
        }

        private static HeartMark? Mark(JsonElement m)
        {
            if (m.ValueKind != JsonValueKind.Object) return null;
            if (!TimeOnly.TryParseExact(Str(m, "at"), "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)) return null;
            if (Feelings.Parse(Str(m, "f")) is not { } f || Id(Str(m, "ev")) is not { } ev) return null;
            float v = m.TryGetProperty("v", out var vv) && vv.ValueKind == JsonValueKind.Number && vv.TryGetDouble(out var x) && double.IsFinite(x) ? Math.Clamp((float)x, 0f, 1f) : 0f;
            return new HeartMark(at, f, v, ev);
        }

        private static string? Str(JsonElement o, string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        /// <summary>An event id: lower-case letters, digits, '.', '-' or '_', at most 40 (never text).</summary>
        private static string? Id(string? s) =>
            s is { Length: > 0 and <= 40 } && s.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '-' or '_') ? s : null;
    }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(string[]))]
[System.Text.Json.Serialization.JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.General)]
internal sealed partial class LifeWireJson : System.Text.Json.Serialization.JsonSerializerContext;
