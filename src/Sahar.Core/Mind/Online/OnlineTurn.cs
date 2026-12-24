using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Turn;

namespace Sahar.Core.Mind.Online;

/// <summary>How an online turn ended: answered (by whom), or not (then the local brain answers). <see cref="Note"/>: a
/// line she says first (once a day «out for today», or once per rest «no internet»), else null. Timings and tokens are
/// numbers for the log.</summary>
public sealed record OnlineOutcome(bool Answered, string? Provider, string? LastError, string? Note, int FirstMs, int TotalMs, int OutTokens)
{
    /// <summary>2ج: the online brain asked for something of his; her local brain answers from it (it never went online).</summary>
    public HisContent? Local { get; init; }
}

/// <summary>
/// One online turn (spec 0.17 §4, §6, §7): ONE plain-text streamed chat-completions request per usable provider of the
/// chain, in order — no tools, no decision JSON. 429/5xx are tried once more after Retry-After (≤ 3 s) or 800 ms; every
/// attempt counts. Review C1: a 429 after the retry is a cooldown, not the day's end — only the provider's own daily
/// numbers (Groq's headers, OpenRouter's key counter) end its day. Review I5 / 0.17.2: only when EVERY provider that
/// could answer was tried and none could be reached (DNS, connect, TLS, proxy) online rests a minute and she says «ما في
/// نت» once; a provider that timed out or could not be reached alone cools for a minute while the others are tried; no
/// first word within <see cref="FirstWordCap"/> ends the online try (that provider cools; not "offline"). 0.17.2: a 429
/// on an OpenRouter free model takes its one retry on the alternate free model, at once (≤ 2 requests per provider).
/// Review I1: only earlier ONLINE pairs go in the prompt. Review I3: words stream as cumulative <c>partial</c>s through
/// the same SayGuard as her say, and the guarded line is what history keeps. Distress never reaches here (the router
/// sends it to the local runner); the check below is a last net. Never logs text.
/// </summary>
public sealed class OnlineTurn(Func<ProviderProfile, string, ILlm> client, IPromptParts prompts, IMindStore store, OnlineState state, TurnHistory history)
{
    public static readonly TimeSpan MaxRetryWait = TimeSpan.FromSeconds(3), RetryWait = TimeSpan.FromMilliseconds(800);
    public const string ToldLine = "خلّصت طلبات الأونلاين لليوم 🌙 رح كمّل من عقلي المحلي.";
    /// <summary>0.26.1: said once a day when Groq answers 403 (blocked from his network, no VPN).</summary>
    public const string BlockedLine = "Groq محجوب من عندك بلا VPN، عم كمّل بغيره";
    /// <summary>0.26.1: said once a day when a provider's free day is over (429); she goes on locally.</summary>
    public const string QuotaLine = "خلصت حصة اليوم المجانية، عم كمّل من راسي";
    /// <summary>0.26 (spec §4.7): said once when the net drops; her local brain answers meanwhile.</summary>
    public const string OfflineLine = "النت مقطوع، عم اشتغل من راسي، رح كون أبطأ شوي 🌙";
    /// <summary>0.26: said once when a probe reaches a provider again.</summary>
    public const string BackLine = "رجع النت ✨";
    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = Task.Delay;
    public Func<DateTimeOffset> Now { get; init; } = () => DateTimeOffset.Now;
    public Action<string>? Log { get; init; }
    /// <summary>1أ: may this turn still go online? Asked before every request (his «محلي فقط» or his consent may change while
    /// she answers).</summary>
    public Func<bool> Allowed { get; init; } = () => true;
    /// <summary>0.28: what her library gives this turn (public links only: the router keeps his own files local).</summary>
    public Learn.LibraryContext Library { get; init; } = Learn.LibraryContext.None;
    /// <summary>2هـ-1: called once per scanned outside text (a tool's result, the library block) with the scan and the visible
    /// text; the host counts it and may offer it to the judge. A throw in it is ignored.</summary>
    public Action<Security.InboundScan, string>? Seen { get; set; }

    // Final review I2: provider|model pairs that refused a request with tools; asked without them from then on (this run).
    private readonly HashSet<string> _noTools = [];
    /// <summary>0.20: her tool events in this conversation (Core templates), for the online brain.</summary>
    public Tools.ToolEvents? ToolEvents { get; init; }
    /// <summary>0.22: the Mind's MCP and media tools, for «شو بقدر هلق» (online replies never run them: the router sends
    /// a line naming one to the local brain).</summary>
    public IMindTools? MindTools { get; init; }
    /// <summary>0.24: her eyes now, for «شو بقدر هلق».</summary>
    public Func<(bool Ready, bool On)>? Eyes { get; init; }
    /// <summary>Partials at most this often (a 1500-token answer is not 1500 pipe lines); the last words always go in the say.</summary>
    public TimeSpan PartialEvery { get; init; } = TimeSpan.Zero;
    /// <summary>No first word from any provider within this: the online try ends and her local brain answers.</summary>
    public TimeSpan FirstWordCap { get; init; } = TimeSpan.FromSeconds(45);
    /// <summary>2ج spec §5.1.5: at most this many tool rounds per question; the next request offers no tools.</summary>
    public const int MaxRounds = 4;
    /// <summary>2ج: what the model is told (inside the untrusted block) when a call did not run.</summary>
    public const string NoSuchTool = "ما في هيك أداة.", BadArgs = "المعطيات مش مزبوطة، ما صار شي.", NotDone = "ما صار شي:";

    /// <param name="callerFor">2ج: builds the turn's <see cref="ToolCaller"/> for the offered tools (the engine's one guard
    /// sees every call); null = no tools, the 0.27 handoff rules.</param>
    public async Task<OnlineOutcome> RunAsync(MindMsg turn, MindMsg hello, IReadOnlyList<(ProviderProfile P, string Key)> chain, ITurnIO io, CancellationToken ct,
        Func<Tools.IToolRegistry, ToolCaller>? callerFor = null)
    {
        var id = turn.Id ?? "";
        var line = turn.Text ?? "";
        bool english = hello.Lang == "en";
        var sw = Stopwatch.StartNew();
        if (prompts.Distress(line) is { } distress)
        {
            var text = distress.Help.Count > 0 ? distress.Text + "\n" + string.Join("\n", distress.Help) : distress.Text;
            io.Send(new MindMsg { T = "say", Id = id, Text = text, Mood = "distress", Final = true, Brain = "local" });
            return new(true, null, null, null, 0, (int)sw.ElapsedMilliseconds, 0);
        }
        if (chain.Count == 0 || state.Offline) return new(false, null, null, null, 0, 0, 0);
        var usable = chain.Where(c => state.Usable(c.P.Id)).ToList();
        // 0.26.1: a provider whose day is over by its own numbers is told once a day too (never a silent switch).
        string? restReason = chain.Any(c => state.Exhausted(c.P.Id)) ? OnlineErrors.Quota : null;
        if (usable.Count == 0) return new(false, null, OnlineErrors.Quota, FailLine(chain, restReason), 0, 0, 0);
        io.Send(new MindMsg { T = "state", Id = id, Phase = "thinking" });
        var lib = turn.Link == true || Library.His ? Learn.LibraryContext.None : Library;
        bool link = turn.Link == true;   // 0.21: the link conversation: nothing of his in, nothing kept
        // 0.22: her real abilities (the engine's tools and, for his own lines, the Mind's), named per provider below.
        IReadOnlyList<Tools.ToolSpec> engineTools = hello.Tools ?? [];
        IReadOnlyList<Tools.ToolSpec> mine = MindTools?.Announced.Where(t => t.MindSide && engineTools.All(x => x.Name != t.Name)).ToList() ?? [];
        var can = Sahar.Core.Link.LinkTurns.Tools([.. engineTools, .. mine], link);
        string PersonaFor(ProviderProfile p) => prompts.Persona(hello.Caps?.Voice ?? MindVoice.Complementary, Sahar.Core.Link.LinkTurns.Address(hello.Address, link),
            new Persona.Abilities(can, p.Name) { EyesReady = Eyes?.Invoke().Ready ?? false, EyesOn = Eyes?.Invoke().On ?? false });
        // 2ج: the same tools her local brain gets for this line (from outside: only the few that neither ask nor show).
        IReadOnlyList<Tools.ToolSpec> offered = callerFor is null || turn.Source is not ("chat" or "voice") ? []
            : Reach.OutsideDoor.Only([.. can, .. Tools.FindTools.ToolsFor(turn, lib.Any)], turn.Outside == true);
        var caller = offered.Count > 0 ? callerFor!(MindParts.ToolRegistry(offered)) : null;
        var scans = new Security.TurnScan(Seen, io.Send, id, [.. offered.Select(t => t.Name)]);   // 2هـ-1: the tools offered in this turn
        var libScan = lib.Any ? scans.Scan(lib.Body()) : null;
        // Final review C1: a page she studied is in the prompt: the engine asks him before anything she does in this turn
        // (the same signal her local runner sends), so words inside it never run a tool by themselves.
        if (caller is not null && lib.Any) io.Send(new MindMsg { T = "tainted", Id = id });
        var exchange = new List<ChatMessage>();   // the rounds so far: the next provider gets them too (nothing runs twice)
        var outcomes = new List<CallOutcome>();
        var did = new List<(Tools.ToolCall Call, CallOutcome Outcome)>();
        HisContent? his = null;
        int rounds = 0;
        var personal = link ? "" : OnlinePolicy.Personal(store, line, PromptBuilder.PersonalTokens);
        var onlinePairs = link ? [] : history.Recent().Where(t => t.Brain == "online").ToList();
        using var cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cap.CancelAfter(FirstWordCap);
        bool firstWord = false;
        string? last = null;
        bool spoke = false;
        // 0.17.2: "no internet" needs every provider that could answer (not out for today) tried and unreachable.
        bool everyoneTried = chain.Where(c => !state.Exhausted(c.P.Id)).All(c => usable.Any(u => u.P.Id == c.P.Id));
        int tried = 0, unreachable = 0;
        foreach (var (p, key) in usable)
        {
            tried++;
            string? model = null;
            string NoToolsKey() => p.Id + "|" + (model ?? p.Model);
            List<ChatMessage> Basis(bool tools) => OnlinePrompt.Build(PersonaFor(p), onlinePairs, personal, turn.Situation is { } sit ? sit with { Seen = null } : null, line, p.PromptCap, link ? null : ToolEvents?.Note(), lib.Block(libScan),
                tools: tools);
            bool withTools = caller is not null && !_noTools.Contains(NoToolsKey());
            var basis = Basis(withTools);
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                var request = new LlmRequest([.. basis, .. exchange], null, Sampling.Online, model, withTools && rounds < MaxRounds ? offered : null);
                ct.ThrowIfCancellationRequested();
                if (!Allowed())
                {
                    Log?.Invoke($"{p.Id} not sent: online was turned off");
                    last = OnlineErrors.LocalOnly;
                    Wipe();
                    return Ran() ?? new(false, null, last, null, 0, (int)sw.ElapsedMilliseconds, 0);
                }
                state.Count(p.Id);
                var words = new StringBuilder();
                long lastSent = -1;
                int first = -1;
                void Partial(string chunk)
                {
                    words.Append(chunk);
                    if (first < 0) { first = (int)sw.ElapsedMilliseconds; if (!firstWord) { firstWord = true; cap.CancelAfter(Timeout.InfiniteTimeSpan); } }
                    if (MaybeHandoff(words.ToString())) return;   // 0.27: the marker is never shown, not even its start
                    long nowMs = sw.ElapsedMilliseconds;
                    if (lastSent >= 0 && nowMs - lastSent < PartialEvery.TotalMilliseconds) return;
                    lastSent = nowMs;
                    spoke = true;
                    io.Send(new MindMsg { T = "partial", Id = id, Text = Guard(words.ToString(), english).Text, Brain = "online" });
                }
                try
                {
                    var reply = await client(p, key).CompleteAsync(request, Partial, cap.Token);
                    if (p.Quota == QuotaKind.Headers) state.Seen(p.Id, reply.Rate);
                    if (reply.ToolCalls.Count > 0 && caller is not null && rounds < MaxRounds)
                    {
                        rounds++;
                        Wipe();   // words written before the calls are not her answer
                        await CallAsync(reply, caller);
                        if (his is not null)
                        {
                            // 2ج spec §5.2: his page, screen, clipboard, files or day: the online brain never sees it.
                            Log?.Invoke($"{p.Id} his content: local answers");
                            return new(false, p.Id, "his-content", TakeRestLine(restReason), 0, (int)sw.ElapsedMilliseconds, 0) { Local = his };
                        }
                        attempt--;   // a tool round is not a retry
                        continue;
                    }
                    var said = reply.Text.Trim();
                    if (said.Length == 0) { last = OnlineErrors.BadOutput; Log?.Invoke($"{p.Id} {last}"); break; }
                    if (said.Contains(OnlinePrompt.Handoff, StringComparison.OrdinalIgnoreCase))
                    {
                        // 0.27: he asked for something her hands do: her local brain takes his line now (he never repeats it).
                        Wipe();
                        return new(false, p.Id, "handoff", TakeRestLine(restReason), 0, (int)sw.ElapsedMilliseconds, 0);
                    }
                    var guarded = Guard(lib.Finish(said), english);
                    // 0.26.1: the rest's line goes BEFORE the final say (the engine drops a note after its turn ended).
                    if (TakeRestLine(restReason) is { } told) io.Send(new MindMsg { T = "say", Id = id, Text = told, Final = false, Kind = "note", Brain = "local" });
                    io.Send(new MindMsg { T = "say", Id = id, Text = guarded.Text, Mood = guarded.Mood, Final = true, Brain = "online" });
                    if (!link) history.Add(line, lib.Any ? lib.Kept : guarded.Text ?? said, "online", TurnHistory.Did(did, lib.Any));
                    return new(true, p.Id, null, null, first < 0 ? (int)sw.ElapsedMilliseconds : first, (int)sw.ElapsedMilliseconds, reply.OutputTokens);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested && cap.IsCancellationRequested)
                {
                    Log?.Invoke($"{p.Id} no first word in {FirstWordCap.TotalSeconds:0}s");
                    Wipe();
                    state.Cool(p.Id, OnlineState.ProviderCooldown);   // 0.17.2: slow is not offline
                    if (Ran() is { } ran) return ran;
                    return new(false, null, OnlineErrors.Timeout, null, 0, (int)sw.ElapsedMilliseconds, 0);
                }
                catch (Exception x) when (x is HttpRequestException or IOException)
                {
                    // A transport failure the client did not map (the body stream, a reset): offline, next provider.
                    last = OnlineErrors.Offline;
                    Log?.Invoke($"{p.Id} offline {x.GetType().Name} (attempt {attempt})");
                    Wipe();
                    unreachable++;
                    state.Cool(p.Id, OnlineState.ProviderCooldown);
                    break;
                }
                catch (MindRuntimeException e)
                {
                    last = e.Code;
                    var rate = e.Data["rate"] as RateInfo;
                    if (p.Quota == QuotaKind.Headers) state.Seen(p.Id, rate);
                    Log?.Invoke($"{p.Id} {e.Code}{(e.Detail is { } d ? " " + d : "")} (attempt {attempt})");
                    Wipe();
                    if (e.Code is OnlineErrors.ModelBad or OnlineErrors.BadOutput && withTools && rounds == 0)
                    {
                        // Final review I2: this model does not take tools: the same line again without them (her old rules,
                        // the hand-over to her local brain for actions), and the next lines too.
                        _noTools.Add(NoToolsKey());
                        withTools = false;
                        basis = Basis(false);
                        Log?.Invoke($"{p.Id} no tools, again without");
                        attempt--;
                        continue;
                    }
                    if (e.Code is OnlineErrors.Offline or OnlineErrors.Timeout)
                    {
                        // 0.17.2: this provider alone cools a minute; the next is tried. Only "could not reach" counts
                        // toward «ما في نت» (a late first byte is a slow provider, his VPN's cold start).
                        if (e.Code == OnlineErrors.Offline) unreachable++;
                        state.Cool(p.Id, OnlineState.ProviderCooldown);
                        break;
                    }
                    if (e.Code == OnlineErrors.Quota && attempt == 1 && p.Alternate is { } alt && !state.Exhausted(p.Id))
                    {
                        model = alt;   // a busy free model: its sibling at once, as the one retry
                        Log?.Invoke($"{p.Id} alternate {alt}");
                        continue;
                    }
                    if (OnlineErrors.Retryable(e.Code) && attempt == 1 && !state.Exhausted(p.Id))
                    {
                        var wait = rate?.RetryAfterS is { } s && s > 0 ? TimeSpan.FromSeconds(Math.Min(s, MaxRetryWait.TotalSeconds)) : RetryWait;
                        await Delay(wait, ct);
                        continue;
                    }
                    if (!(e.Code == OnlineErrors.Quota && state.Exhausted(p.Id))) state.Rest(p.Id, e.Code, rate?.RetryAfterS);   // exhausted: already out by its own numbers
                    restReason ??= RestReason(p.Id, e.Code, rate?.RetryAfterS, state.Exhausted(p.Id));
                    break;
                }
            }
        }
        bool offline = tried > 0 && unreachable == tried && everyoneTried;
        string? note = offline ? Rest() : FailLine(chain, restReason);
        if (Ran(note) is { } done) return done;
        return new(false, null, last, note, 0, (int)sw.ElapsedMilliseconds, 0);

        // 2ج: the calls one round asked for, each through the turn's caller; each result goes back as untrusted data.
        async Task CallAsync(LlmReply reply, ToolCaller c)
        {
            var callSw = Stopwatch.StartNew();
            exchange.Add(new ChatMessage("assistant", reply.Text) { ToolCalls = reply.ToolCalls });
            cap.CancelAfter(Timeout.InfiniteTimeSpan);   // a card waiting for him is not a slow provider
            foreach (var tc in reply.ToolCalls)
            {
                string content;
                bool real = false;   // 2هـ-1: a tool's own words are scanned; her fixed lines are not
                JsonElement args = default;
                try { using var doc = JsonDocument.Parse(tc.ArgsJson); args = doc.RootElement.Clone(); }
                catch (JsonException) { }
                // the provider sends the wire name (timer__start); her registry knows timer.start
                var spec = c.Registry.Announced.FirstOrDefault(t => t.Name == tc.Name || Tools.ToolSchema.Wire(t.Name) == tc.Name);
                if (spec is null) content = NoSuchTool;
                else if (args.ValueKind != JsonValueKind.Object || c.Start(new Tools.ToolCall(spec.Name, args)) is not { } task) content = BadArgs;
                else
                {
                    var o = await task;
                    outcomes.Add(o);
                    did.Add((new Tools.ToolCall(spec.Name, args), o));
                    // His call (09/12, final review I1): a program tool he added (his files, notes, mail) is his content too.
                    if (o.Ok && (spec.HisContent || spec.Source == Tools.ToolSource.Mcp))
                    {
                        his = new HisContent(spec.Name, o.Output ?? o.Data ?? o.Summary, null) { Did = TurnHistory.Did(did, lib.Any) };   // the screen: the host takes the picture
                        break;   // the rest of this round does not run: the local brain answers his line from this
                    }
                    content = OnlinePolicy.HandLine(did[^1].Call, o.Ok ? o.Output ?? o.Data ?? o.Summary : NotDone + " " + o.Summary);
                    real = o.Ok;
                }
                exchange.Add(new ChatMessage("tool", real ? scans.Block(tc.Name, content) : Tools.ToolOutput.Block(tc.Name, content)) { ToolCallId = tc.Id });
            }
            if (!firstWord) cap.CancelAfter(FirstWordCap);
            Log?.Invoke(FormattableString.Invariant($"tools round {rounds} calls {reply.ToolCalls.Count} {callSw.ElapsedMilliseconds}ms"));
        }

        // 2ج: a tool already reached the engine and no provider could finish: she says what really happened (Core
        // templates), and the local brain never takes the line again (it would run it twice).
        OnlineOutcome? Ran(string? first = null)
        {
            if (outcomes.Count == 0) return null;
            Wipe();
            if (first is not null) io.Send(new MindMsg { T = "say", Id = id, Text = first, Final = false, Kind = "note", Brain = "local" });
            io.Send(new MindMsg { T = "say", Id = id, Text = TurnRunner.Final("", outcomes, false), Final = true, Brain = "local" });
            return new(true, null, last, null, 0, (int)sw.ElapsedMilliseconds, 0);
        }

        void Wipe()
        {
            if (!spoke) return;
            io.Send(new MindMsg { T = "partial", Id = id, Text = "", Brain = "online" });   // a half answer never stays
            spoke = false;
        }
    }

    /// <summary>Do her words so far hold the handoff marker, or end in what may become it?</summary>
    private static bool MaybeHandoff(string words)
    {
        const string m = OnlinePrompt.Handoff;
        if (words.Contains(m, StringComparison.OrdinalIgnoreCase)) return true;
        for (int n = Math.Min(m.Length - 1, words.Length); n > 0; n--)
            if (words.EndsWith(m[..n], StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>Which told-once reason (if any) a failure calls for: 403 names Groq (the only blocked one he has met); a
    /// daily 429 (no Retry-After of its own, or the provider's day is over by its numbers) is the quota line.</summary>
    private static string? RestReason(string provider, string code, double? retryAfter, bool exhausted) => code switch
    {
        OnlineErrors.Blocked when provider == ProviderProfiles.GroqId => OnlineErrors.Blocked,
        OnlineErrors.Quota when exhausted || retryAfter is not > 0 => OnlineErrors.Quota,
        _ => null,
    };

    /// <summary>The line for a turn nobody answered: «all out for today» when every provider is out (it already says what the
    /// quota line says, so that day's quota flag is spent with it), else the rest's own line.</summary>
    private string? FailLine(IReadOnlyList<(ProviderProfile P, string Key)> chain, string? reason)
    {
        if (!AllOut(chain)) return TakeRestLine(reason);
        state.TellOnce(OnlineErrors.Quota);
        return state.TellOnce() ? ToldLine : null;
    }

    /// <summary>The line for a reason, consuming its once-a-day flag only now, when the caller is about to say it.</summary>
    private string? TakeRestLine(string? reason) => reason switch
    {
        OnlineErrors.Blocked when state.TellOnce(reason) => BlockedLine,
        OnlineErrors.Quota when state.TellOnce(reason) => QuotaLine,
        _ => null,
    };

    /// <summary>Every provider of the chain is out for today by its own numbers.</summary>
    private bool AllOut(IReadOnlyList<(ProviderProfile P, string Key)> chain) => chain.All(c => state.Exhausted(c.P.Id));

    /// <summary>No provider could be reached: offline until a probe reaches one; she says it once per outage.</summary>
    private string? Rest()
    {
        bool already = state.Offline;
        state.GoOffline();
        return already ? null : OfflineLine;
    }

    /// <summary>Her words through the same last check as every say (0.17 owner decision: a risk-high tag only; no word filter).</summary>
    private static MindMsg Guard(string text, bool english) =>
        SayGuard.Check(new MindMsg { T = "say", Text = text }, english).Msg;
}
