using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Mind.Turn;

/// <summary>
/// 25/12 «تقوية العقل»: her first decision did nothing though it meant to: every call in it is wrong, or her words say something was
/// done and no call stands behind them. She is told what was wrong and decides once more; he sees only what comes of it. Pure.
/// </summary>
public static class SecondTry
{
    /// <summary>What to tell her, or null when her decision stands (a right call beside a wrong one stands too: nothing runs twice).
    /// <paramref name="reading"/>: a page or a file is in front of her, and «فتحت» is most likely its word: she is never sent to a tool then.</summary>
    public static string? Reason(IReadOnlyList<ToolCall> calls, string say, IToolRegistry registry, bool reading)
    {
        if (calls.Count == 0) return !TurnRunner.Claims(say) ? null : reading ? NoClaim : NoCall;
        ToolCheck? wrong = null;
        ToolCall? first = null;
        foreach (var c in calls)
        {
            var check = registry.Validate(c);
            if (check.Ok) return null;
            if (wrong is null) (wrong, first) = (check, c);
        }
        // The name is echoed only when it is one of her own tools: anything else in the call is the model's text.
        if (registry.Announced.FirstOrDefault(t => t.Name == first!.Tool) is not { } spec) return NoSuchTool;
        var arg = spec.Args.FirstOrDefault(a => a.Name == wrong!.Field);
        return $"طلب الأداة {spec.Name} غلط وما صار شي. " + (arg is null ? "" : $"الغلط بخانة {PromptBuilder.Arg(arg)}{Hint(spec.Name, arg.Name)}. ") +
            (spec.Args.Count == 0 ? "هالأداة بلا خانات. " : $"خاناتها: {string.Join("، ", spec.Args.Select(PromptBuilder.Arg))}. الخانة يلي عليها ؟ وما حكى عنها، شيليها. ") + Again;
    }

    private const string Again = "عيدي جوابك كامل بالشكل الصح.";

    public const string NoSuchTool = "هالأداة مو عندك وما صار شي. استعملي أداة من القائمة إذا في وحدة بتعمل يلي طلبو، وإذا ما في، قولي إنك ما بتقدري. " + Again;

    public const string NoCall = "كلامك بيقول إنك عملتي شي، بس ما استعملتي ولا أداة، فما صار شي. إذا طلب شي إلو أداة، استعمليها هلق. " +
        "وإذا ما طلب شي ينعمل، جاوبيه بلا ما تقولي إنك عملتي شي. " + Again;

    public const string NoClaim = "كلامك بيبين كأنك إنتِ عملتي شي، وإنتِ ما عملتي شي. جاوبيه من يلي قريتيه، بلا ما تقولي إنك عملتي شي وبلا أي أداة. " + Again;

    /// <summary>She used no tool, and <see cref="WhichTool"/> reads his line as a request for this one: put to her, not decided for her.</summary>
    public static string Maybe(ToolSpec tool) =>
        $"ما استعملتي ولا أداة، فما صار شي ولا شفتي شي. إذا يلي طلبو بدو {tool.Name}({string.Join(", ", tool.Args.Select(PromptBuilder.Arg))})، استعمليها هلق. " +
        "وإذا كان عم يحكي بس، جاوبيه متل ما جاوبتي. " + Again;

    /// <summary>What the list of fields does not say by itself.</summary>
    private static string Hint(string tool, string field) => (tool, field) switch
    {
        ("reminder.set", _) => " (يا inMinutes يا at، وحدة بس)",
        ("timer.start", _) => " (من ثانية لـ 600 دقيقة)",
        ("goal.add", "until") => " (تاريخ متل 2026-12-31)",
        ("system.volume" or "system.brightness", "level") => " (بس مع op=set)",
        (_, "url") => " (رابط https كامل)",
        _ => "",
    };
}
