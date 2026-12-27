// Her real local brain on this PC, hidden: which tool she picks for his lines, and what the seven make of a job. Prints to its own console only;
// nothing here is his data. run: dotnet run -c Release --project tools/mind/exam -- <model.gguf> <llama-server.exe> pick|core|make (the maker three times) [bare: without team.take] [near: the first 44 lines]
// or: file <cases.json> [times]: the maker alone on kept claims, [{"job","claims":[["title","said"],…]},…]; the planner runs first, as in a real job; cases from a real job stay on the PC they came from.
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Sahar.Core.Jobs;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Models;
using Sahar.Core.Mind.Persona;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Nucleus;
using Sahar.Core.Teams;

Console.OutputEncoding = Encoding.UTF8;
string model = args[0], exe = args[1], mode = args[2];
bool bare = args.Contains("bare"), near = args.Contains("near");   // near: only the big jobs and the lines closest to them (the first 44)
const int port = 48732;
var probe = new HardwareProbe(32_510, [new Gpu(Gpu.Intel, 128, false), new Gpu(Gpu.Nvidia, 6_012, false)], true, 200_000);
var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
foreach (var a in ServerArgs.For(Tiers.ForModel(Tiers.Plan(probe), probe, new FileInfo(model).Length), model, port, "exam", ServerArgs.Threads(Environment.ProcessorCount, 0), "Vulkan1")) psi.ArgumentList.Add(a);
using var server = Process.Start(psi)!;
server.ErrorDataReceived += (_, _) => { };
server.OutputDataReceived += (_, _) => { };
server.BeginErrorReadLine();
server.BeginOutputReadLine();
server.PriorityClass = ProcessPriorityClass.BelowNormal;
var dir = Directory.CreateTempSubdirectory("exam-").FullName;
try
{
    using var llm = new OpenAiClient(new SocketsHttpHandler { UseProxy = false }, port, "exam");
    while (!await llm.HealthyAsync(default))
    {
        if (server.HasExited) { Console.WriteLine("server ended"); return; }
        await Task.Delay(250);
    }
    if (mode == "pick") await Pick(llm); else if (mode == "file") await Files(llm); else await Core(llm);
}
finally
{
    try { server.Kill(); server.WaitForExit(5000); } catch (InvalidOperationException) { }
    try { Directory.Delete(dir, true); } catch (IOException) { }
}

async Task Pick(ILlm llm)
{
    var store = new MindStore(new SecretBox(dir, new Plain()), () => DateTimeOffset.Now, () => new LearnConsent(true, true, true, true), () => 30);
    var runner = new TurnRunner(llm, new PromptParts(store, new PersonaFile(Path.Combine(dir, "persona.md"))), store);
    ToolSpec[] tools = [.. ToolCatalog.All, ResearchTool.Spec, DeptTools.For([StaffRegistry.Research])!, .. bare ? Array.Empty<ToolSpec>() : [CoreTool.Spec]];
    var (prefix, offered) = runner.Exam(new MindMsg { T = "hello", Version = "1", Lang = "ar", Address = new MindAddress(default, ""), Caps = new MindCaps(true, true, default), Tools = tools });
    var registry = new ToolRegistry(offered);
    var schema = registry.DecisionSchema();
    int big = 0, bigN = 0, rest = 0, restN = 0;
    foreach (var row in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "lines.txt")).Where(l => l.Contains('|')).Take(near ? 44 : int.MaxValue))
    {
        int i = row.LastIndexOf('|');
        string line = row[..i], want = row[(i + 1)..];
        if (bare && want.StartsWith(CoreTool.Name)) continue;
        var said = new StringBuilder();
        using var cut = new CancellationTokenSource();
        try { await llm.CompleteAsync(new LlmRequest(PromptBuilder.Build(prefix, [], "", new Situation("09:10", "wed", TimerMinutesLeft: want == "timer.cancel" ? 5 : null), "chat", line), schema, Sampling.Chat), x => { said.Append(x); if (said.ToString().Contains("\"next\"")) cut.Cancel(); }, cut.Token); }
        catch (OperationCanceledException) { }
        catch (MindRuntimeException e) { said.Append("ERR ").Append(e.Code); }
        var acts = Acts(said.ToString());
        bool asked = acts.Count == 0;   // as in a real turn: she did nothing, so the short question about his line alone is asked
        if (asked && await WhichTool.Asked(llm, line, offered, default) is { } w) acts.Add(new ToolCall(w.Name, JsonDocument.Parse("{}").RootElement));
        bool ok = want.Split('/').Any(w => w == "none" ? acts.Count == 0 : w.Split('+') is var parts && parts.Length == acts.Count && parts.All(p => acts.Any(a => One(p, a))));
        if (want.StartsWith(CoreTool.Name)) { bigN++; if (ok) big++; } else { restN++; if (ok) rest++; }
        if (!ok || want.StartsWith(CoreTool.Name)) Console.WriteLine($"{(ok ? "ok  " : "MISS")} {line} | want {want} | got {string.Join(" + ", acts.Select(a => a.Tool))}{(asked ? " (second look)" : "")}");
    }
    Console.WriteLine($"team.take {big}/{bigN}, the rest {rest}/{restN}");
}

// The stream is cut after the actions, so the object is closed here.
static List<ToolCall> Acts(string text)
{
    var acts = new List<ToolCall>();
    int end = text.LastIndexOf("\"next\"", StringComparison.Ordinal);
    if (end < 0) return acts;
    try
    {
        using var d = JsonDocument.Parse(text[..end].TrimEnd().TrimEnd(',') + "}");
        foreach (var a in d.RootElement.GetProperty("actions").EnumerateArray()) acts.Add(new ToolCall(a.GetProperty("tool").GetString()!, a.GetProperty("args").Clone()));
    }
    catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { }
    return acts;
}

static bool One(string p, ToolCall a)
{
    int c = p.IndexOf(':');
    if (a.Tool != (c < 0 ? p : p[..c])) return false;
    if (c < 0) return true;
    foreach (var kv in p[(c + 1)..].Split(','))
    {
        int i = kv.IndexOfAny(['=', '~']);
        string k = kv[..i], v = kv[(i + 1)..];
        if (k == "total") { if (ToolRegistry.TimerLength(a.Args)?.TotalSeconds != double.Parse(v)) return false; continue; }
        if (!a.Args.TryGetProperty(k, out var x)) return false;
        var s = x.ValueKind == JsonValueKind.String ? x.GetString()! : x.GetRawText();
        if (kv[i] == '=' ? s != v : !s.Contains(v)) return false;
    }
    return true;
}

// Claims as a research really brings them (formal words, not the same facts for each thing); the marks beside each file are for the reader, never a pass by themselves.
async Task Files(ILlm llm)
{
    string[] formal = ["هذا", "هذه", "الذي", "التي", "يعمل", "تعمل", "يوجد", "يمكن", "ليس", "لديه", "لديها", "حيث", "توصف", "يوصف", "بواسطة", "جيد", "يتيح", "تتيح", "يدعم", "تدعم"];
    using var doc = JsonDocument.Parse(File.ReadAllText(args[3]));
    int times = args.Length > 4 && int.TryParse(args[4], out var n) ? n : 1, k = 0;
    foreach (var c in doc.RootElement.EnumerateArray())
    {
        k++;
        string job = c.GetProperty("job").GetString()!;
        TeamSectionIn[] parts = [new(1, job, new VerifiedReport([.. c.GetProperty("claims").EnumerateArray().Select((x, i) => new VerifiedOption(
            new ReportOption($"o{i}", x[0].GetString()!, x[1].GetString()!, [], [], [new ReportSource($"https://e{i}.org/p", x[1].GetString()!)]), [SourceCheck.Verified], true))], null, null, []), null)];
        for (int again = 0; again < times; again++)
        {
            var plan = CorePlan.Parse((await llm.CompleteAsync(new LlmRequest(CorePlan.Prompt(job, [], DateOnly.FromDateTime(DateTime.Now)), CorePlan.Schema, CorePlan.Sampling), null, default)).Text, job).Plan;
            Console.WriteLine($"\n-- plan: table={plan.Table} details=[{string.Join(" | ", plan.Details ?? [])}]\n   make: {plan.Make}{string.Concat(plan.Asks.Select(a => "\n   ? " + a))}");
            plan = plan with { Table = true };
            var sw = Stopwatch.StartNew();
            var said = await llm.CompleteAsync(new LlmRequest(CoreMake.Prompt(job, plan, parts, []), CoreMake.Schema(true, plan.Details), CoreMake.Sampling), null, default);
            if (TeamCompose.Parse(said.Text, parts, plan.Details) is not { } made) { Console.WriteLine($"\n== case {k}.{again + 1}: NOT WRITTEN"); continue; }
            var words = string.Join(' ', [.. made.Summary.Select(s => s.Text), made.Conclusion?.Text ?? "", .. made.Table?.Rows.SelectMany(x => x.Cells).Select(x => x?.Text ?? "") ?? []]).Split([' ', '،', '.', ':'], StringSplitOptions.RemoveEmptyEntries);
            int cells = made.Table is { } t ? t.Rows.Count * t.Columns.Count : 0, full = made.Table?.Rows.Sum(x => x.Cells.Count(y => y is not null)) ?? 0;
            Console.WriteLine($"\n== case {k}.{again + 1} in {sw.Elapsed.TotalSeconds:0.0}s: rows={made.Table?.Rows.Count ?? 0} columns=[{string.Join(" | ", made.Table?.Columns ?? [])}] filled={full}/{cells} formal={words.Count(formal.Contains)}/{words.Length}");
            Print(made);
        }
    }
}

async Task Core(ILlm llm)
{
    string[] notes = ["عم يعمل كيان بيعيش على ويندوز: مساعدة شخصية عندها فريق شخصيات جوّا عقلها، بلا دفع وبتشتغل بلا نت", "بيشتغل بالمونتاج"];
    var jobs = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "lines.txt")).Where(l => l.EndsWith("|" + CoreTool.Name)).Select(l => l[..l.LastIndexOf('|')]).ToList();
    if (mode == "make") jobs = jobs[..1];
    var sw = Stopwatch.StartNew();
    int shaped = 0;
    CorePlan? first = null;
    foreach (var job in jobs)
    {
        sw.Restart();
        async Task<LlmReply> Ask(IReadOnlyList<string> known) => await llm.CompleteAsync(new LlmRequest(CorePlan.Prompt(job, known, DateOnly.FromDateTime(DateTime.Now)), CorePlan.Schema, CorePlan.Sampling), null, default);
        var r = await Ask([]);
        var (p, code) = CorePlan.Parse(r.Text, job);
        bool needs = p.Him is not null;   // as CoreRunner: what she knows of him only when his words need it
        if (needs) { var him = p.Him; (p, code) = CorePlan.Parse((await Ask(notes)).Text, job); p = p with { Him = him }; }
        if (code == "ok") shaped++;
        first ??= p;
        Console.WriteLine($"[{sw.Elapsed.TotalSeconds:0.0}s {code}] {job}{(needs ? " (knowing him)" : "")}\n   {p.Title} | table={p.Table} count={p.Count}\n   make: {p.Make}{string.Concat(p.Asks.Select(a => "\n   ? " + a))}");
    }
    Console.WriteLine($"plans {shaped}/{jobs.Count}");

    // the first scene of the spec with claims a real research brought (docs/references/2026-12-26-core-study-assistants.md)
    (string Name, string Said)[] a1 = [("Linger", "Linger فريق وكلاء محلي بالكامل على كمبيوتر واحد، وفي نسخة لويندوز"), ("Linger", "Linger خلّص 20 من 36 شغلة يومية على كرت لابتوب 8 غيغا"), ("Pi Bot", "Pi Bot مجاني ورخصتو Apache-2.0، وبيشتغل على ويندوز وماك ولينكس"), ("Pi Bot", "Pi Bot بيعرض بطاقة وحدة فيها كل شي بدو إذن قبل ما يبلّش")];
    (string Name, string Said)[] a2 = [("OpenClaw", "OpenClaw مفتوح المصدر برخصة MIT"), ("OpenClaw", "OpenClaw شال ترتيب الذاكرة الليلي بـ 17 كانون الأول"), ("nanoMuse", "nanoMuse رخصتو GPL-3.0 وفيه تلات مستويات أمان"), ("dots", "dots من أوبن إيه آي بيشتغل بالسحابة ومع اشتراك Plus")];
    TeamSectionIn Part(string ask, (string Name, string Said)[] c) => new(1, ask, new VerifiedReport([.. c.Select((x, i) => new VerifiedOption(new ReportOption($"o{i}", x.Name, x.Said, [], [], [new ReportSource($"https://e{i}.org/{x.Name}", x.Said)]), [SourceCheck.Verified], true))], null, null, []), null);
    TeamSectionIn[] parts = [Part("local agent teams 2026", a1), Part("personal agents 2026", a2)];
    var plan = (first ?? new CorePlan("مقارنة", ["x"], "x", true)) with { Table = true };
    foreach (var (job, count) in Enumerable.Repeat(new[] { (jobs[0], 0), ("بدي مقارنة بين 5 مساعدات شخصية: السعر والرخصة وإذا بتشتغل على ويندوز ومين أسسها", 5) }, mode == "make" ? 3 : 1).SelectMany(x => x))
    {
        var pl = plan with { Count = count, Make = job };
        sw.Restart();
        var said = await llm.CompleteAsync(new LlmRequest(CoreMake.Prompt(job, pl, parts, []), CoreMake.Schema(true), CoreMake.Sampling), null, default); var reply = said.Text;
        var made = TeamCompose.Parse(reply, parts);
        Console.WriteLine($"\n== made in {sw.Elapsed.TotalSeconds:0.0}s, {said.OutputTokens} of {CoreMake.Sampling.MaxTokens} tokens, {reply.Length} letters: {job}");
        if (made is null) { Console.WriteLine($"NOT WRITTEN: {reply.Length} letters\n{reply[..Math.Min(1500, reply.Length)]}\n…\n{reply[^Math.Min(500, reply.Length)..]}"); continue; }
        Print(made);
        sw.Restart();
        var his = CoreCheck.Parse((await llm.CompleteAsync(new LlmRequest(CoreCheck.Prompt(job, made), CoreCheck.Schema, CoreCheck.Sampling), null, default)).Text, job, made, job == jobs[0] ? first?.Him : null);
        var bad = CoreCheck.ByCode(pl, made);
        Console.WriteLine($"-- challenger {sw.Elapsed.TotalSeconds:0.0}s: by code [{string.Join(" | ", bad)}], his words [{string.Join(" | ", his)}]");
    }
}

static void Print(TeamReport r)
{
    foreach (var s in r.Summary) Console.WriteLine($" * {s.Text} {string.Join(",", s.Cites)}");
    if (r.Table is { } t)
    {
        Console.WriteLine($" | {string.Join(" | ", t.Columns)}");
        foreach (var x in t.Rows) Console.WriteLine($" {x.Name.Text} | {string.Join(" | ", x.Cells.Select(c => c?.Text ?? "—"))}");
    }
    if (r.Conclusion is { } c) Console.WriteLine($" => {c.Text}");
    if (r.Table is { NotFound.Count: > 0 } n) Console.WriteLine($" not found: {string.Join("، ", n.NotFound)}");
    foreach (var m in r.Missing) Console.WriteLine($" ? {m}");
}

internal sealed class Plain : IKeyWrap
{
    public byte[] Wrap(byte[] key) => key;
    public byte[]? Unwrap(byte[] wrapped) => wrapped;
}
