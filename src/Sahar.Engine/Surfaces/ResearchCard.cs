using Sahar.Core.Jobs;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Surfaces;

/// <summary>A tap on a research card: <see cref="Action"/> pick | deeper | save | open, <see cref="Arg"/> the option id (pick,
/// deeper) or the source's <c>option:source</c> ref (open); <see cref="Card"/> as the chat keeps it; <see cref="Update"/> changes
/// the stored card (his choice, saved) and redraws it.</summary>
internal sealed record ResearchClick(string Action, string Arg, ResearchCardData Card, Action<Func<ResearchCardData, ResearchCardData>> Update);

/// <summary>2د: a tap on the department's card: <see cref="Action"/> open | wrong | why, <see cref="Arg"/> his words (why); <see cref="Update"/> changes the stored card.</summary>
internal sealed record TeamClick(string Action, string Arg, Sahar.Core.Teams.TeamCardData Card, Action<Func<Sahar.Core.Teams.TeamCardData, Sahar.Core.Teams.TeamCardData>> Update);

/// <summary>
/// 0.27 the research result card in the chat window (spec §1.4, §5.5, §11). The card itself is drawn by the chat page from
/// <see cref="ResearchCardView"/> (the same card style as her tool and draft cards); this side keeps what touches his PC:
/// «احفظ التقرير» writes <c>Documents\Sahar\بحث\yyyy-MM-dd HHmm.md</c> (the date and time only, never a title; a second save in
/// the same minute gets « (2)»; nothing is ever overwritten or deleted). Logs say saved / not saved only — never the name or the path.
/// </summary>
internal static class ResearchCard
{
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sahar", ReportMarkdown.Folder);

    /// <summary>Writes the report; false when there is none or the folder cannot be written.</summary>
    public static bool Save(ResearchCardData card, string? goal, DateTime local)
    {
        if (card.Report is not { } report) return false;
        try
        {
            Directory.CreateDirectory(Folder);
            var name = ReportMarkdown.FileName(local);
            var path = Path.Combine(Folder, name);
            for (int n = 2; File.Exists(path) && n < 100; n++)
                path = Path.Combine(Folder, Path.GetFileNameWithoutExtension(name) + $" ({n.ToString(System.Globalization.CultureInfo.InvariantCulture)}).md");
            using (var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            using (var w = new StreamWriter(f, new System.Text.UTF8Encoding(true)))
                w.Write(ReportMarkdown.From(report, goal ?? card.Goal ?? "—"));
            Log.Write("research: report saved");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"research: report not saved ({e.GetType().Name})");
            return false;
        }
    }
}
