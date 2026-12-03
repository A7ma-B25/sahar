using System.Text.Json;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Safety;
using Sahar.Core.Mind.Turn;

namespace Sahar.Core.Mind.Learn;

/// <summary>What a chat line asks of her learning: teach her a thing (<see cref="Name"/> may be empty: she asks), or study a link.</summary>
public sealed record LearnAsk(string? Name, string? Link);

public static class LearnIntents
{
    private static readonly string[] TeachWords = ["بدي علمك", "رح علمك", "خليني علمك", "تعال علمك", "تعلمي كيف", "تعلمي شلون", "هيك بتعملي", "let me teach you", "learn how to"];
    private static readonly string[] StudyWords = ["تعلمي", "ادرسي", "اتعلمي", "تدرسي", "تتعلمي", "learn", "study"];
    /// <summary>«بدي علمك إنو…» is «let you know», not teaching.</summary>
    private static readonly HashSet<string> NotTeach = new(["اني", "انو", "انه", "ان", "شو"], StringComparer.Ordinal);

    public static LearnAsk? Parse(string? line)
    {
        var f = Phrases.Fold(line);
        if (f.Length == 0) return null;
        if (StudyWords.Any(w => Phrases.Has(f, w)) && Link(line!) is { } link) return new(null, link);
        foreach (var w in TeachWords)
        {
            if (!Phrases.Has(f, w)) continue;
            var rest = f[(f.IndexOf(w, StringComparison.Ordinal) + w.Length)..].Trim(' ', ':', '،', ',', '.', '!', '؟', '?');
            var first = rest.Split(' ', 2)[0];
            if (NotTeach.Contains(first)) return null;
            if (first is "كيف" or "شلون" or "how") rest = rest.Contains(' ') ? rest[(rest.IndexOf(' ') + 1)..] : "";
            if (first == "how" && rest.StartsWith("to ", StringComparison.Ordinal)) rest = rest[3..];
            return new(Teach.Clip(rest, Teach.NameMax), null);
        }
        return null;
    }

    private static string? Link(string line) =>
        line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim('<', '>', '(', ')', '«', '»', '"', '،', ','))
            .FirstOrDefault(w => Readers.SourceKinds.OfLink(w) is not null);
}

/// <summary>What she answers while he teaches her. <see cref="Try"/>: run this skill now, as a turn of his.</summary>
public sealed record TeachReply(string Say, Skill? Try = null);

/// <summary>
/// 0.28 Task 8 (spec §4.3 ب): he teaches her in the chat. «بدي علمك كيف…» → his lines are the steps → «خلصنا» → she writes
/// them as a skill and says them back in her words → his «إي» is «فهمت» → «جرّبيها» runs it (each tool through the normal
/// permissions) → his «زبطت» is «جرّبت ونجحت». One session, forgotten after 30 quiet minutes. Never logs text.
/// </summary>
public sealed class Teach(SkillStore skills, Func<DateTimeOffset> now, Action<string> log)
{
    public const int NameMax = 80, StepMax = 300, StepsMax = 12;
    /// <summary>Kept when he says a try did not work (never his own line).</summary>
    public const string HeSaidNo = "قال ما زبطت";
    public static readonly TimeSpan Quiet = TimeSpan.FromMinutes(30);
    public static readonly Sampling Compose = new(Temperature: 0.3, TopP: 0.9, TopK: 40, MaxTokens: 600);
    public static readonly string Schema =
        "{\"type\":\"object\",\"properties\":{\"steps\":{\"type\":\"array\",\"minItems\":1,\"maxItems\":12,\"items\":{\"type\":\"string\"}}," +
        "\"explain\":{\"type\":\"string\"}},\"required\":[\"steps\",\"explain\"],\"additionalProperties\":false}";

    private enum At { Idle, Name, Steps, Confirm, Forget }
    private At _at;
    private string _name = "";
    private readonly List<string> _steps = [];
    private Skill? _skill;          // written, waiting for his «إي»
    private string? _last;          // the skill he taught or she tried last (a slug)
    private bool _tried;
    private DateTimeOffset _when;

    private static readonly string[] Yes = Phrases.FoldAll(["إي", "ايوه", "ايه", "اي", "صح", "تمام", "مزبوط", "مظبوط", "هيك", "نعم", "yes", "right"]);
    private static readonly string[] No = Phrases.FoldAll(["لا", "لأ", "مو هيك", "غلط", "مو صح", "no", "wrong"]);
    private static readonly string[] Finished = Phrases.FoldAll(["خلصنا", "خلصت", "خلص", "بس هيك", "هي هي", "done", "that's it"]);
    private static readonly string[] Stop = Phrases.FoldAll(["بلا التعليم", "انسي التعليم", "وقفي التعليم", "الغي التعليم", "بطلت", "cancel"]);
    private static readonly string[] TryIt = Phrases.FoldAll(["جربيها", "جربي", "اعمليها هلق", "try it"]);
    private static readonly string[] Worked = Phrases.FoldAll(["زبطت", "ظبطت", "نجحت", "it worked"]);
    private static readonly string[] NotWorked = Phrases.FoldAll(["ما زبطت", "ما ظبطت", "ما نجحت", "مو زابطه", "it didn't work"]);
    private static readonly string[] ForgetSkill = Phrases.FoldAll(["انسي مهاره", "انسي هالمهاره", "انسي المهاره"]);

    internal static string Clip(string? t, int max) => LifeParse.Cut(Skill.Line(t), max);

    /// <summary>Her answer when the line is part of teaching; null: an ordinary line.</summary>
    public async Task<TeachReply?> HandleAsync(string line, ILlm local, bool english, CancellationToken ct)
    {
        if (now() - _when > Quiet) Reset();
        var f = Phrases.Fold(line);
        if (f.Length == 0) return null;
        var r = await Step(line, f, local, english, ct);
        if (r is not null) _when = now();
        return r;
    }

    private async Task<TeachReply?> Step(string line, string f, ILlm local, bool english, CancellationToken ct)
    {
        switch (_at)
        {
            case At.Name or At.Steps or At.Confirm when Phrases.Any(f, Stop):
                Reset();
                return new("تمام، وقّفنا التعليم.");
            case At.Name:
                return Begin(line);
            case At.Steps when Short(f) && Phrases.Any(f, Finished):
                if (_steps.Count == 0) return new("لسا ما قلتلي ولا خطوة 🙈 شو أول شي؟");
                return await Write(local, english, ct);
            case At.Steps:
                if (_steps.Count >= StepsMax) return new("صاروا خطوات كتير علي. قلّي «خلصنا» وبعيدلك شو فهمت.");
                _steps.Add(Clip(line, StepMax));
                return new($"تمام، الخطوة {_steps.Count} ✍️ وبعدين؟ (لما نخلص قلّي «خلصنا»)");
            case At.Confirm when Short(f) && Phrases.Any(f, No):
                _at = At.Steps;
                return new("طيب، شو الغلط؟ صحّحلي، وقلّي «خلصنا» بس نخلص.");
            case At.Confirm when Short(f) && Phrases.Any(f, Yes):
                return Understood();
            case At.Forget:
                bool sure = Short(f) && Phrases.Any(f, Yes);
                _at = At.Idle;
                if (!sure) return Short(f) && Phrases.Any(f, No) ? new("تمام، ما نسيت شي.") : null;
                return _last is { } gone && skills.Forget(gone) ? new("نسيتها.") : new("ما زبطت معي هلق.");
        }
        if (Phrases.Any(f, ForgetSkill) && Named(f) is { } forget)
        {
            (_at, _last) = (At.Forget, forget.Slug);
            return new($"متأكد بدك أنسى «{forget.Name}»؟ ما بترجع.");
        }
        if (_at == At.Idle && _tried && _last is { } slug && Short(f))
        {
            if (Phrases.Any(f, NotWorked))
            {
                _tried = false;
                var o = skills.RecordOutcome(slug, ok: false, HeSaidNo);
                return new(o is { JustNeedsHelp: true } help ? NeedsHelp(help.Skill) : "طيب، سجّلتها عندي. منجرّب مرة تانية لما بدك.");
            }
            if (Phrases.Any(f, Worked))
            {
                _tried = false;
                skills.RecordOutcome(slug, ok: true, "");
                return new(skills.Promote(slug, new SkillEvidence { RealSuccess = true }) ? "حلو! صارت «جرّبت ونجحت» ✨" : "حلو! سجّلتها ✨");
            }
        }
        if (Phrases.Any(f, TryIt) && (Named(f) ?? (Short(f) && _last is { } l ? skills.Find(l) : null)) is { Steps.Count: > 0 } skill)
        {
            (_last, _tried) = (skill.Slug, true);
            return new("", skill);
        }
        if (LearnIntents.Parse(line) is { Link: null, Name: { } name })
        {
            Reset();
            if (name.Length > 0) return Begin(name);
            _at = At.Name;
            return new("يلا، شو بدك تعلّمني؟ قلّي اسمها بكلمتين.");
        }
        return null;
    }

    private TeachReply Begin(string name)
    {
        _name = Clip(name, NameMax);
        _at = At.Steps;
        log("teach: started");
        return new($"يلا 📝 علّمني «{_name}» خطوة خطوة (لتوقّف قلّي «بلا التعليم»). شو أول شي؟");
    }

    private async Task<TeachReply> Write(ILlm local, bool english, CancellationToken ct)
    {
        IReadOnlyList<string> steps = [.. _steps];
        string explain = "";
        try
        {
            var raw = (await local.CompleteAsync(new LlmRequest(Prompt(english), Schema, Compose), null, ct)).Text;
            if (Parse(raw) is { } p) (steps, explain) = p;
        }
        catch (MindRuntimeException) { }   // her brain is not here: his own words are the steps
        _skill = Skill.Start(_name, steps[0], SkillOrigin.Taught, steps, [], his: false) is var s && skills.Find(s.Slug) is { } before
            ? before with { Steps = s.Steps, Stage = SkillStage.Studying, Description = s.Description } : s;
        if (!skills.Save(_skill)) { Reset(); return new("ما قدرت احفظها هلق."); }
        (_last, _at) = (_skill.Slug, At.Confirm);
        log(FormattableString.Invariant($"teach: written steps={steps.Count}"));
        var list = string.Join('\n', steps.Select((x, i) => FormattableString.Invariant($"{i + 1}. {x}")));
        return new((explain.Length > 0 ? explain + "\n" : "") + list + "\nفهمتها صح؟");
    }

    private IReadOnlyList<ChatMessage> Prompt(bool english) =>
    [
        new("system", "You are Sahar. He is teaching you something step by step. Write the steps clearly (one action each, in order, nothing added), and explain in one or two sentences what you understood, in your own words. "
            + (english ? "Write in simple English. " : "Write in simple Syrian Arabic, never in English; speak of yourself in the feminine. ") + "Answer only with JSON: {\"steps\": [\"...\"], \"explain\": \"...\"}."),
        new("user", PromptBuilder.Data("شو عم يعلّمك", _name) + "\n" + PromptBuilder.Data("خطواته", string.Join('\n', _steps))),
    ];

    private static (IReadOnlyList<string>, string)? Parse(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw ?? "");
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("steps", out var a) || a.ValueKind != JsonValueKind.Array) return null;
            List<string> steps = [.. a.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => Clip(x.GetString(), StepMax)).Where(x => x.Length > 0).Take(StepsMax)];
            if (steps.Count == 0) return null;
            return (steps, doc.RootElement.TryGetProperty("explain", out var e) && e.ValueKind == JsonValueKind.String ? Clip(e.GetString(), 400) : "");
        }
        catch (JsonException) { return null; }
    }

    private TeachReply Understood()
    {
        bool up = _skill is { } s && skills.Promote(s.Slug, new SkillEvidence { Explained = true, HeSaidYes = true });
        _at = At.Idle;
        _skill = null;
        _steps.Clear();
        log("teach: understood");
        return new(up ? "فهمتها ✨ إذا بدك قلّي «جرّبيها»." : "تمام ✨");
    }

    /// <summary>A skill the line names: every word of its name is in the line.</summary>
    private Skill? Named(string f) => skills.All().Where(s => s.Origin == SkillOrigin.Taught).FirstOrDefault(s => Names(f, s));

    internal static bool Names(string line, Skill s)
    {
        var words = Phrases.Fold(s.Name).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3).ToList();
        var folded = Phrases.Fold(line);
        return words.Count > 0 && words.All(w => Phrases.Has(folded, w));
    }

    /// <summary>The skill he taught her that a line of his asks her to DO now: «فهمت» or better, and the line names it as a request.</summary>
    public static Skill? For(string line, SkillStore skills) => Known(line, skills) is { } s && Asks(line, s) ? s : null;

    /// <summary>The skill he taught her that a line names, asked for or in passing.</summary>
    public static Skill? Known(string line, SkillStore skills) =>
        skills.All().FirstOrDefault(s => s.Origin == SkillOrigin.Taught && s.Stage != SkillStage.Studying && s.Steps.Count > 0 && Names(line, s));

    private static readonly string[] NotNow = Phrases.FoldAll(["لا", "لأ", "ما", "مو", "بلا", "مبارح", "امبارح", "كان", "كانت", "كنت", "أمس", "ليش", "شو", "كيف", "شلون",
        "قديش", "إيمت", "متى", "وين", "don't", "not", "yesterday", "was", "what", "why", "how", "when"]);
    private static readonly string[] DoIt = Phrases.FoldAll(["بدي", "بدنا", "ممكن", "فيكي", "يلا", "اعملي*", "اعمليلي*", "سوي*", "جهزي*", "حضري*", "بلشي*", "جربي*", "لو سمحتي", "please", "do", "run", "can you"]);

    /// <summary>Review I8: the name in passing («مبارح جو الدراسة كان حلو», «لا تعملي…») runs nothing: a request word, or
    /// hardly more than the name, and no word of «no», the past or a question about it.</summary>
    private static bool Asks(string line, Skill s)
    {
        var name = Phrases.Fold(s.Name).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var rest = Phrases.Fold(line).Split([' ', '؟', '?', '!', '.', '،', ','], StringSplitOptions.RemoveEmptyEntries).Where(w => !name.Contains(w)).ToList();
        var said = string.Join(' ', rest);
        return !Phrases.Any(said, NotNow) && (rest.Count <= 1 || Phrases.Any(said, DoIt));
    }

    public static string NeedsHelp(Skill s) => $"«{s.Name}»: هي بدّي مساعدة فيها 🙈";

    /// <summary>The steps he taught her, for a turn that uses them (his own words: instructions from him, still quoted).</summary>
    public static string Block(Skill s, bool now = true)
    {
        var lines = new List<string>
        {
            now ? $"مهارة هو علّمك ياها: {s.Name}. اعمليها هلق بهالترتيب، بالأدوات يلي عندك بس:"
                : $"مهارة هو علّمك ياها: {s.Name}. عم يحكي عنها بس، ما طلبها: ما تعملي ولا خطوة منها. هي خطواتها إذا سألك عنها:",
        };
        lines.AddRange(s.Steps.Select((x, i) => FormattableString.Invariant($"{i + 1}. {x}")));
        if (s.Fails.Count > 0) lines.Add("المرة الماضية ما زبطت: " + s.Fails[^1]);
        return PromptBuilder.Quote(string.Join('\n', lines));
    }

    private static bool Short(string f) => f.Split(' ').Length <= 6;

    private void Reset()
    {
        _at = At.Idle;
        _steps.Clear();
        _skill = null;
        _name = "";
        if (now() - _when > Quiet) (_last, _tried) = (null, false);
    }
}

/// <summary>0.28 Task 8 (spec §4.3 ج): after a turn with tools, what worked and what did not. The skill he asked for gets it;
/// otherwise a tool that fails starts a «من تجاربي» line of its own, and from then on its tries are kept.</summary>
public static class Tries
{
    // Review I7: a tool's summary may name his file, and a skill outlives every erase: only the tool's fixed word is kept.
    /// <summary>The line to add to her answer when a third failure in a row just happened; null otherwise.</summary>
    public static string? Record(SkillStore skills, Skill? used, IReadOnlyList<(string Tool, string Label, bool Ok, string Summary)> acted)
    {
        if (acted.Count == 0) return null;
        if (used is not null)
        {
            var bad = acted.FirstOrDefault(a => !a.Ok);
            var ok = bad.Tool is null;
            var o = skills.RecordOutcome(used.Slug, ok, ok ? acted[^1].Label : bad.Label + ": ما زبطت");
            return o is { JustNeedsHelp: true } ? Teach.NeedsHelp(o.Skill) : null;
        }
        string? say = null;
        foreach (var a in acted)
        {
            var s = skills.Find(Skill.SlugOf(a.Label));
            if (s is null && a.Ok) continue;                     // nothing to learn from a first success
            if (s is null && !skills.Save(s = Skill.Start(a.Label, "من تجاربي", SkillOrigin.Tried, [], [a.Tool], his: false))) continue;
            if (skills.RecordOutcome(s!.Slug, a.Ok, a.Ok ? a.Label : "ما زبطت") is { JustNeedsHelp: true } o) say ??= Teach.NeedsHelp(o.Skill);
        }
        return say;
    }
}
