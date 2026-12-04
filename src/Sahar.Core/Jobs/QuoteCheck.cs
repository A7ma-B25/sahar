using System.Globalization;
using System.Text;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Jobs;

/// <summary>Result of looking for one quote on its fetched page.</summary>
public enum SourceCheck { Verified, NotFound, Unreachable }

/// <summary>An option with the outcome of each of its sources. Confirmed = at least one source verified.</summary>
public sealed record VerifiedOption(ReportOption Option, IReadOnlyList<SourceCheck> Checks, bool Confirmed);

/// <summary>0.32 what a local research searched and read (<paramref name="Source"/>: "wikipedia").</summary>
public sealed record SearchTrail(IReadOnlyList<string> Queries, string Source, int Pages, int Quotes);

public sealed record VerifiedReport(IReadOnlyList<VerifiedOption> Options, string? RecommendOption, string? RecommendWhy, IReadOnlyList<string> Gaps, SearchTrail? Trail = null);

/// <summary>The deterministic gate: a quote counts only if it is really on the page, Arabic-aware, no model judge (spec §9, lesson 14-38).</summary>
public static class QuoteCheck
{
    /// <summary>NFKC, lower, no tashkeel/tatweel/dagger alef, no letters nobody can see (<see cref="ToolOutput.Invisible"/>) nor LRM/RLM, curly quotes straightened («» kept), alef and ya/ta-marbuta variants folded, whitespace collapsed.</summary>
    public static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        var space = false;
        foreach (var r in s.Normalize(NormalizationForm.FormKC).ToLowerInvariant().EnumerateRunes())
        {
            if (!r.IsBmp)
            {
                if (ToolOutput.Invisible(r)) continue;
                if (space) { sb.Append(' '); space = false; }
                sb.Append(r.ToString());
                continue;
            }
            var raw = (char)r.Value;
            if (raw is >= 'ً' and <= 'ٟ' or 'ٰ' or 'ـ') continue;
            if (raw is '\u200E' or '\u200F' || (ToolOutput.Invisible(r) && !char.IsWhiteSpace(raw))) continue;   // a line break is a space
            var c = raw switch
            {
                '\u2018' or '\u2019' => '\'',
                '\u201C' or '\u201D' => '"',
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ى' => 'ي',
                'ة' => 'ه',
                _ => raw,
            };
            if (char.IsWhiteSpace(c)) { space = sb.Length > 0; continue; }
            if (space) { sb.Append(' '); space = false; }
            sb.Append(c);
        }
        return sb.ToString();
    }

    public static SourceCheck Check(string quote, string? pageText)
    {
        if (string.IsNullOrWhiteSpace(pageText)) return SourceCheck.Unreachable;
        var q = Normalize(quote);
        if (q.Length == 0) return SourceCheck.NotFound;
        return Normalize(pageText).Contains(q, StringComparison.Ordinal) ? SourceCheck.Verified : SourceCheck.NotFound;
    }

    /// <summary>Pairs each option with its per-source checks (same order as <c>Options[i].Sources</c>).</summary>
    public static VerifiedReport Verify(ResearchReport r, IReadOnlyList<IReadOnlyList<SourceCheck>> checks)
    {
        var options = new List<VerifiedOption>(r.Options.Count);
        for (var i = 0; i < r.Options.Count; i++)
        {
            IReadOnlyList<SourceCheck> c = i < checks.Count ? checks[i] : [];
            options.Add(new VerifiedOption(r.Options[i], c, c.Contains(SourceCheck.Verified)));
        }
        return new VerifiedReport(options, r.RecommendOption, r.RecommendWhy, r.Gaps);
    }
}
