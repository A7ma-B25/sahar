using System.Diagnostics;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Teams;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Mind;

/// <summary>
/// 2د Task 9: the research department in his chat — what the Mind's <c>team</c> messages become (the summary card, her fixed
/// lines) and the card's buttons: «افتح التقرير» (only a safe name under Documents\Sahar\بحث\), «في غلط», «شو الغلط؟» (his words
/// go to the Mind once, ≤300 chars, never logged). Logs: codes only.
/// </summary>
internal sealed partial class MindEngine
{
    partial void TeamSeen(MindMsg m)
    {
        switch (m.Op)
        {
            case "ready" when m.Id is { } run:
                var card = new TeamCardData(run, (m.Text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries), m.Data ?? "");
                Chat?.TeamCard(ToolTemplates.TeamReady, card);
                Log.Write("team: card shown");
                JobSay(ToolTemplates.TeamReady, chat: false);   // the card's head is already in the chat
                break;
            case "failed": JobSay(ToolTemplates.TeamFailed); break;
            case "stopped": JobSay(ToolTemplates.TeamStopped); break;
            case "exam":
                JobSay(m.Error switch
                {
                    "ok" => ToolTemplates.ExamStarted,
                    "running" => ToolTemplates.ExamBusy,
                    JobRunner.LocalOnlyCode => ToolTemplates.DeptLocalOnly,
                    "hermes-off" or "not-set-up" => ToolTemplates.DeptHermesOff,
                    _ => ToolTemplates.ToolFailed,
                });
                break;
            case "exam-done" when int.TryParse(m.Data, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var score):
                JobSay(ToolTemplates.ExamDone(score));
                break;
        }
    }

    private void TeamClicked(Surfaces.TeamClick c)
    {
        var card = c.Card;
        switch (c.Action)
        {
            case "open": OpenReport(card.File); break;
            case "wrong" when !card.Wrong:
                if (!Send(new MindMsg { T = "team-op", Op = "wrong", Id = card.RunId })) { Chat?.JobLine(ToolTemplates.Failed); break; }
                c.Update(d => d with { Wrong = true });
                Chat?.JobLine(ToolTemplates.WrongNoted);
                Log.Write("team: wrong");
                break;
            case "why" when !card.WhySent && c.Arg.Trim() is { Length: > 0 } why:
                if (why.Length > Sahar.Core.Teams.TeamCardView.WhyMax) why = why[..Sahar.Core.Teams.TeamCardView.WhyMax];
                if (!Send(new MindMsg { T = "team-op", Op = "wrong", Id = card.RunId, Text = why })) { Chat?.JobLine(ToolTemplates.Failed); break; }
                c.Update(d => d with { Wrong = true, WhySent = true });
                if (!card.Wrong) Log.Write("team: wrong");
                break;   // his words are never logged
        }
    }

    /// <summary>«افتح التقرير»: a name <see cref="TeamHtml.SafeName"/> accepts AND a path under Documents\Sahar\بحث\ — nothing else is ever started.</summary>
    private static void OpenReport(string file)
    {
        var path = TeamHtml.ReportPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sahar"), file);
        try
        {
            if (path is null || !File.Exists(path)) { Log.Write("team: report not opened"); return; }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
            Log.Write("team: report opened");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { Log.Write("team: report not opened"); }
    }
}
