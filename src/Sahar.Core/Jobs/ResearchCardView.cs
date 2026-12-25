using Sahar.Core.Mind.Tools;
using Sahar.Core.Surfaces;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.27 the research result card as the chat keeps it (encrypted with the rest of the chat): the job id, the verified report
/// (or Hermes' raw text when the report was unreadable, spec §5.3), his decision and whether it was saved. <see cref="Goal"/>
/// is his question when the engine still has it (for the saved file only). <see cref="Ask"/> (spec §7): a paused job's code
/// (quota-short | quota | local-failed) — the card is then the «بكرا؟» question with «إي بكرا» / «لأ»; <see cref="Answer"/>:
/// tomorrow | no once he tapped.
/// </summary>
public sealed record ResearchCardData(string JobId, VerifiedReport? Report, string? Raw, string? Choice, bool Saved, string? Goal = null,
    string? Ask = null, string? Answer = null)
{
    /// <summary>The link behind a card's «افتح المصدر» (<c>option:source</c> indices): the page never hands a URL back.</summary>
    public string? SourceUrl(string? reference)
    {
        if (Report is null || reference?.Split(':') is not [var o, var s]
            || !int.TryParse(o, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var oi)
            || !int.TryParse(s, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var si)) return null;
        if (oi >= Report.Options.Count || si >= Report.Options[oi].Option.Sources.Count) return null;
        return Report.Options[oi].Option.Sources[si].Url;
    }

    /// <summary>The option exists in this report (a decision or «أعمق» names one it really has).</summary>
    public bool Has(string? option) => option is not null && Report?.Options.Any(o => o.Option.Id == option) == true;

    /// <summary>Fix round 1 (minor 6): a card button names its option by index; the id comes from the stored report.</summary>
    public string? OptionAt(string? index) =>
        Report is { } r && int.TryParse(index, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var i) && i < r.Options.Count
            ? r.Options[i].Option.Id : null;

    /// <summary>Ruling 3: the result card of this job is already in his chat (a re-sent result is then ignored). A «بكرا؟» card
    /// is not the result.</summary>
    public static bool InChat(Sahar.Core.Chat.ChatStore store, string jobId) => ConversationOf(store, jobId) is not null;

    /// <summary>Task 19 («افتح النتيجة»): the conversation holding this job's result card, or null.</summary>
    public static string? ConversationOf(Sahar.Core.Chat.ChatStore store, string jobId) =>
        store.Find(m => m.Kind == Sahar.Core.Chat.ChatLine.Research && m.Data?.Contains(jobId, StringComparison.Ordinal) == true   // only this one's card is read
            && JobWire.CardFrom(m.Data) is { Ask: null } d && d.JobId == jobId && (d.Report is not null || d.Raw is not null));
}

/// <summary>
/// 0.27 the result card in the chat window (spec §1.4, §5.5, §11): up to 3 options, each with its summary, pros, cons and
/// sources; every source with its badge (✔ verified / ⚠ could not check / ✖ the quote is not on the page) and its host, never
/// its URL (the engine opens it by <c>ref</c> with the web.open rule); her recommendation and why; the buttons «اختار هاد»,
/// «ابحثي أعمق بهاد», «احفظ التقرير», «افتح المصدر». The head is the fixed word for the state (spec §10). Web text is plain text
/// on the page (never markdown), one line per field, Western digits; quotes word for word. Pure.
/// </summary>
public static class ResearchCardView
{
    public const string Pick = "اختار هاد", Deeper = "ابحثي أعمق بهاد", Save = "احفظ التقرير", Open = "افتح المصدر";
    public const string Saved = "حفظته", Chosen = "اخترته", Why = "نصيحتي", Pros = "مزايا", Cons = "عيوب", Sources = "المصادر", Gaps = "شو ناقص",
        Label = "بحث هيرمز";

    /// <summary>0.28: options confirmed now that were not on the card he has (the pages were asked again).</summary>
    public static int NewlyConfirmed(VerifiedReport before, VerifiedReport now) =>
        now.Options.Where((o, i) => o.Confirmed && (i >= before.Options.Count || !before.Options[i].Confirmed)).Count();

    /// <summary>Every fixed word the card shows.</summary>
    public static IEnumerable<string> Labels => [Pick, Deeper, Save, Open, Saved, Chosen, Why, Pros, Cons, Sources, Gaps, Label,
        ToolTemplates.ResearchConfirmed, ToolTemplates.ResearchUnverified, ToolTemplates.ResearchQuotaShort, ToolTemplates.ResearchTomorrow,
        ToolTemplates.ResearchNotTomorrow, ToolTemplates.ResearchTomorrowOk, .. Enum.GetValues<SourceCheck>().Select(ReportMarkdown.Badge)];

    public static string Head(ResearchCardData d) =>
        ToolTemplates.ResearchQuotaAsk(d.Ask) is { } ask ? ask
        : d.Report is { } r && r.Options.Any(o => o.Confirmed) ? ToolTemplates.ResearchConfirmed : ToolTemplates.ResearchUnverified;

    /// <summary>Writes <c>research: {…}</c> into the message <paramref name="j"/> (<paramref name="msgId"/> names its buttons).</summary>
    public static JModel Write(JModel j, ResearchCardData d, string msgId)
    {
        j.O("research").S("job", d.JobId).S("msg", msgId).S("head", Head(d)).T("saved", d.Saved).S("choice", d.Choice);
        j.O("labels").S("label", Label).S("pick", Pick).S("deeper", Deeper).S("save", Save).S("saved", Saved).S("open", Open)
            .S("chosen", Chosen).S("why", Why).S("pros", Pros).S("cons", Cons).S("sources", Sources).S("gaps", Gaps).End();
        if (d.Raw is { Length: > 0 } raw && d.Report is null) j.S("raw", raw).S("rawBadge", ReportMarkdown.Badge(SourceCheck.Unreachable));
        if (ToolTemplates.ResearchQuotaAsk(d.Ask) is { } question)
        {
            j.O("ask").S("text", question).S("yes", ToolTemplates.ResearchTomorrow).S("no", ToolTemplates.ResearchNotTomorrow);
            if (d.Answer is "tomorrow" or "no")
                j.S("answer", d.Answer).S("answerText", d.Answer == "tomorrow" ? ToolTemplates.ResearchTomorrowOk : ToolTemplates.ResearchNotTomorrow);   // «لأ»: «وقّفت البحث.» follows
            j.End();
        }
        j.A("options");
        var r = d.Report;
        for (var i = 0; r is not null && i < r.Options.Count; i++)
        {
            var o = r.Options[i];
            var opt = o.Option;
            j.Item().S("id", ReportMarkdown.Line(opt.Id)).S("n", i.ToString(System.Globalization.CultureInfo.InvariantCulture)).S("title", ReportMarkdown.Line(opt.Title)).S("summary", ReportMarkdown.Line(opt.Summary))
                .T("confirmed", o.Confirmed).T("recommended", r.RecommendOption == opt.Id).T("chosen", d.Choice == opt.Id);
            j.A("pros");
            foreach (var p in opt.Pros) j.V(ReportMarkdown.Line(p));
            j.End().A("cons");
            foreach (var c in opt.Cons) j.V(ReportMarkdown.Line(c));
            j.End().A("sources");
            for (var s = 0; s < opt.Sources.Count; s++)
            {
                var check = s < o.Checks.Count ? o.Checks[s] : SourceCheck.Unreachable;
                j.Item().S("ref", $"{i}:{s}").S("host", Host(opt.Sources[s].Url)).S("badge", BadgeKind(check)).S("badgeText", ReportMarkdown.Badge(check))
                    .S("quote", opt.Sources[s].Quote).End();
            }
            j.End().End();
        }
        j.End();
        if (r?.RecommendOption is { } rec) j.S("recommend", ReportMarkdown.Line(rec)).S("why", ReportMarkdown.Line(r.RecommendWhy));
        j.A("gaps");
        foreach (var g in r?.Gaps ?? []) j.V(ReportMarkdown.Line(g));
        j.End();
        return j.End();
    }

    /// <summary>ok | warn | bad (the page picks the badge's colour by it).</summary>
    public static string BadgeKind(SourceCheck c) => c switch { SourceCheck.Verified => "ok", SourceCheck.Unreachable => "warn", _ => "bad" };

    private static string Host(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.IdnHost : "";
}
