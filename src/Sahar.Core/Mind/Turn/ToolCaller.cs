using System.Text.Json;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Mind.Turn;

/// <summary>What one call came to. <see cref="Output"/>: a Mind-side tool's sanitized text, read once in a tool-less step;
/// <see cref="Stop"/>: a Mind-side run failed — the turn ends here (spec §7).</summary>
public sealed record CallOutcome(string Tool, bool Ok, string Summary, string? Data, bool Read, string? Output = null, bool Stop = false, bool Fixed = false);

/// <summary>
/// 2ج (moved from <see cref="TurnRunner"/>, no behavior change): one turn's calls. Each is re-validated against the announced
/// tools, then memory.remember / goal.add are proposals here; every other one goes to the engine as a <c>call</c>, which
/// decides (the one guard) and runs it, answering with a <c>tool-result</c> or an <c>answer</c>; a Mind-side tool runs here
/// after the engine's yes. The local and the online brain both call through this. Never logs text.
/// </summary>
public sealed class ToolCaller(ITurnIO io, string id, IToolRegistry registry, IMindStore store, IPromptParts prompts, IMindTools? mindTools,
    ToolEvents? events, TimeSpan replyWait, Func<DateTimeOffset> now, Action<string>? dropped, bool link, bool chatLearn, CancellationToken ct,
    bool online, bool ownTurn, bool chat, Action<string>? log = null, MemoryMeaning? meaning = null)
{
    private int _calls, _mindRuns;
    /// <summary>Set once something untrusted was read in this turn (the engine's own list, <see cref="Hands.HandsCatalog.ReadsUntrusted"/>, or
    /// a Mind-side tool's text, as the engine taints on): his memory is then not struck by words that may be someone else's.</summary>
    private volatile bool _tainted;

    public IToolRegistry Registry => registry;

    /// <summary>Null = not a valid call for the announced tools (nothing is sent).</summary>
    public Task<CallOutcome>? Start(ToolCall call)
    {
        if (!registry.Validate(call).Ok) return null;
        var spec = registry.Announced.First(t => t.Name == call.Tool);
        if (call.Tool is "memory.forget" or "memory.about")
            return MemoryAsync(call, call.Args.TryGetProperty(call.Tool == "memory.forget" ? "text" : "topic", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "");
        if (ToolCatalog.MindLocal.Contains(call.Tool)) return Task.FromResult(Local(call));
        int n = ++_calls;
        io.Send(new MindMsg { T = "call", Id = id, Call = n, Tool = call.Tool, Data = call.Args.GetRawText(), Why = call.Why });
        return spec.MindSide ? MindReply(n, call, spec) : Reply(n, call, spec.ReadOnly);
    }

    /// <summary>0.19: a Mind-side call — the engine's yes (answer yes) runs it here; its output goes to him as the tool's
    /// (tool-out); a failed run stops the turn.</summary>
    private async Task<CallOutcome> MindReply(int n, ToolCall call, ToolSpec spec)
    {
        MindMsg r;
        using (var wait = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            wait.CancelAfter(replyWait);
            try { r = await io.ReplyAsync(id, n, wait.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new(call.Tool, false, ToolTemplates.NoAnswer, null, false); }
        }
        if (r.T == "answer" && r.Yes != true) return new(call.Tool, false, ToolTemplates.AskedNo, null, false);
        if (r.T != "answer")
            return new(call.Tool, false, r.Text is { Length: > 0 } t ? t : r.Error == "asked-no" ? ToolTemplates.AskedNo : ToolTemplates.Failed, null, false);
        if (r.Brain == "online") call = call with { OnlineOk = true };   // his yes to «ابعت سؤالك لباحث أونلاين؟»
        if (mindTools is not { } tools || ++_mindRuns > TurnRunner.MaxMindRuns) { dropped?.Invoke("tool-limit"); return new(call.Tool, false, ToolTemplates.Failed, null, false, Stop: true); }
        var res = await tools.RunAsync(call, line => io.Send(new MindMsg { T = "say", Id = id, Text = line, Final = false, Kind = "note", Brain = "local" }), ct);
        if (res.Ok && res.Kind == "text" && res.Text is { Length: > 0 }) _tainted = true;
        io.Send(new MindMsg { T = "tool-out", Id = id, Call = n, Tool = call.Tool, Ok = res.Ok, Kind = res.Kind, Text = res.Text, Data = res.File, Error = res.Ok ? null : res.Error ?? "failed" });
        if (!link) events?.Add(call.Tool, res.Ok, res.Ok ? null : res.Error ?? "failed");   // 0.21 review M2: Claude's are not his events
        bool media = res.Ok && res.Kind is "image" or "voice";
        // 0.27 spec §10: research's line is her fixed words («بعتتها لهيرمز…»), never the model's «تم» before anything was found.
        // 2د: a department request and the exam too (how long it takes, «رح امتحن»): nothing is done yet when the call returns.
        bool research = call.Tool is ResearchTool.Name or DeptTools.Name or DeptTools.ExamName;
        // 0.20: after a picture or a clip her line is the past-tense template, never the model's words from before it ran.
        var summary = media ? ToolTemplates.MindDone(spec) : res.Say.Length > 0 ? res.Say : res.Ok ? ToolTemplates.MindDone(spec) : ToolTemplates.ToolFailed;
        return new(call.Tool, res.Ok, summary, null, false, res.Ok && res.Kind == "text" && res.Text is { Length: > 0 } ? res.Text : null, Stop: !res.Ok, Fixed: media || research);
    }

    private async Task<CallOutcome> Reply(int n, ToolCall call, bool read)
    {
        MindMsg r;
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wait.CancelAfter(replyWait);
        try { r = await io.ReplyAsync(id, n, wait.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new(call.Tool, false, ToolTemplates.NoAnswer, null, read); }
        if (r.T == "answer") return new(call.Tool, false, ToolTemplates.AskedNo, null, read);   // a yes comes as the tool-result of the run
        bool ok = r.Ok == true;
        if (ok && Hands.HandsCatalog.ReadsUntrusted(call.Tool)) _tainted = true;
        var summary = r.Text is { Length: > 0 } t ? t
            : ok ? ToolTemplates.Done(call, r.Data)
            : r.Error switch { "asked-no" => ToolTemplates.AskedNo, "unavailable" => ToolTemplates.Unavailable, _ => ToolTemplates.Failed };
        return new(call.Tool, ok, summary, r.Data, read);
    }

    /// <summary>2هـ-2: «انسي إنو…» strikes the one live item that fits (nothing is removed, he can bring it back); «شو بتعرفي عني عن…؟»
    /// says what, since when and from where. Her lines are fixed; only his own turn (not a Claude link).</summary>
    private async Task<CallOutcome> MemoryAsync(ToolCall call, string text)
    {
        if (link || text.Trim().Length == 0) return new(call.Tool, false, ToolTemplates.Failed, null, false);
        // Spec §2: only his own words in a clean chat turn change his memory (not a page, a file, outside text, reflection, initiative).
        // Every guard runs before anything is embedded.
        if (call.Tool == "memory.forget" && (!ownTurn || _tainted))   // not the learning switch: he forgets exactly when he limited her learning
            return chat ? new(call.Tool, false, MemoryLines.OutsideText, null, false, Fixed: true) : new(call.Tool, false, "", null, false);
        if (call.Tool == "memory.about")
        {
            var (answer, byMeaning, n) = await MemoryAbout.AnswerAsync(store, text, online, meaning, ct);
            log?.Invoke(FormattableString.Invariant($"memory: about meaning={(byMeaning ? 1 : 0)} n={n}"));
            return new(call.Tool, true, answer, null, false, Fixed: true);
        }
        var (pick, id, viaMeaning) = await MemoryAbout.PickAsync(store, text, meaning, ct);
        log?.Invoke($"memory: forget meaning={(viaMeaning ? 1 : 0)}");
        if (pick == MemoryAbout.ForgetPick.None) return new(call.Tool, true, MemoryLines.ForgetNone, null, false, Fixed: true);
        if (pick == MemoryAbout.ForgetPick.Many) return new(call.Tool, true, MemoryLines.ForgetMany, null, false, Fixed: true);
        if (!store.Strike(id!, StruckBy.Him)) return new(call.Tool, false, ToolTemplates.Failed, null, false);
        log?.Invoke("memory: struck by=him");
        return new(call.Tool, true, MemoryLines.Forgot, null, false, Fixed: true);
    }

    /// <summary>memory.remember / goal.add: proposals into the store, for his review on «عنك»; never the engine's.</summary>
    private CallOutcome Local(ToolCall call)
    {
        string S(string k) => call.Args.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        if (!chatLearn || _tainted) return new(call.Tool, false, ToolTemplates.Failed, null, false);   // 1أ: someone else's words are not about him
        var goal = call.Tool == "goal.add";
        var text = S("text");
        var item = store.Propose(text, goal ? ProfileCategory.Goals : TurnRunner.Category(S("kind")), new ItemSource(LearnSource.Chats, now()),
            prompts.Sensitive(text, Sensitivity.None));
        if (item is null) return new(call.Tool, false, ToolTemplates.Failed, null, false);
        io.Send(new MindMsg { T = "propose", Id = id, Kind = goal ? "goal" : "profile", Item = item });
        return new(call.Tool, true, ToolTemplates.Done(call), null, false);
    }
}
