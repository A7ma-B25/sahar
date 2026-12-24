using System.Diagnostics;
using System.Globalization;
using System.Text;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Protocol;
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
            case "failed" when m.Error == "file" && m.Id is { } kept:
                // final fix wave F5: the research came back but its file could not be written — the summary stays, no «افتح التقرير»
                Chat?.TeamCard(ToolTemplates.TeamFileFailed, new TeamCardData(kept, (m.Text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries), ""));
                Log.Write("team: card shown nofile");
                JobSay(ToolTemplates.TeamFileFailed, chat: false);
                break;
            case "failed": JobSay(ToolTemplates.TeamFailedLine(m.Error)); break;
            case "stopped": JobSay(ToolTemplates.TeamStopped); break;
            case "exam":
                JobSay(m.Error switch
                {
                    "ok" => ToolTemplates.ExamStarted,
                    "running" => ToolTemplates.ExamBusy,
                    _ => ToolTemplates.DeptWhy(m.Error) ?? ToolTemplates.ToolFailed,
                });
                break;
            case "sec-exam":   // 2هـ-1 Task 6: the security department's exam — started, or why not (a code)
                JobSay(m.Error switch
                {
                    "started" => ToolTemplates.SecurityExamStarted,
                    "running" => ToolTemplates.SecurityExamBusy,
                    "no-brain" => ToolTemplates.SecurityExamNoBrain,
                    _ => ToolTemplates.ToolFailed,
                });
                break;
            case "sec-exam-done" or "sec-score" when int.TryParse(m.Data, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var mark) && mark <= 10:
                _secScore = mark;   // the last mark, for «شغلي»; «sec-score» is the Mind telling it again on a list (a restart forgets it here)
                if (m.Op == "sec-exam-done") JobSay(ToolTemplates.SecurityExamDone(mark));
                break;
            case "mem-exam":   // 2هـ-2 Task 7: the memory department's exam — started, or why not (a code); busy and no-brain are the shared lines
                JobSay(m.Error switch
                {
                    "started" => MemoryLines.ExamStarted,
                    "running" => ToolTemplates.SecurityExamBusy,
                    "no-brain" => ToolTemplates.SecurityExamNoBrain,
                    _ => ToolTemplates.ToolFailed,
                });
                break;
            case "mem-exam-done" or "mem-score" when int.TryParse(m.Data, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var memMark) && memMark <= 10:
                _memScore = memMark;   // the last mark, for «شغلي»; «mem-score» is the Mind telling it again on a list
                if (m.Op == "mem-exam-done") JobSay(MemoryLines.ExamDone(memMark));
                break;
            case "meet-done":
                MeetingDone(m);
                break;
            case "meet-failed":
                Log.Write("meet: failed " + Code(m.Error));   // her next try is the next hour's tick
                break;
            case "exam-done" when int.TryParse(m.Data, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var score):
                JobSay(ToolTemplates.ExamDone(score));
                break;
        }
    }

    // ---- 2د spec §4.6: the leaders' weekly meeting ----

    private int? _secScore;   // 2هـ-1 Task 6: the security exam's last mark (a number only)
    private int? _memScore;   // 2هـ-2 Task 7: the memory exam's last mark (a number only)

    private const string MeetingFile = "meeting-last";
    private static readonly TimeSpan MeetTick = TimeSpan.FromMinutes(5), MeetRetry = TimeSpan.FromHours(1);
    private Windows.System.DispatcherQueueTimer? _meetTimer;
    private DateTimeOffset _meetAsked = DateTimeOffset.MinValue;   // the engine never waits on a reply: it only remembers when it asked

    private void StartMeeting()
    {
        // «امتحني قسم البحث» (no dept), «امتحني قسم الأمن» (dept=security, 2هـ-1) or «امتحني قسم الذاكرة» (dept=memory, 2هـ-2): only his button on «شغلي» (jobs.exam) sends this.
        Pipe.Register("team-op", r =>
        {
            var dept = Arg(r, "dept");
            if (Arg(r, "op") != "exam" || dept is not (null or "security" or "memory")) return new PipeReply(false, "bad team op");
            return new PipeReply(true, MindReady() && Send(new MindMsg { T = "team-op", Op = "exam", Data = dept }) ? "ok=true" : "ok=false");
        });
        _meetTimer = Ui.CreateTimer();
        _meetTimer.Interval = MeetTick;
        _meetTimer.Tick += (_, _) => Safe(() => MeetingTick());
        _meetTimer.Start();
        // 2د Task 13, the UI stage only: the meeting at once (no day, no idle, no hour between asks); a normal run has no such command
        if (TestMode) Pipe.Register("team-meet-now", _ => new PipeReply(true, "ok=" + (MeetingTick(now: true) ? "true" : "false")));
    }

    /// <summary>Due, her brain ready (the security department's working condition; Hermes is not needed, 2هـ-1 Task 7) and nothing asked
    /// this hour: ask the Mind for the meeting, <c>Ok</c> = Hermes is set up (the report's research part) (<paramref name="now"/>: the test command, due regardless of the day). Never starts a
    /// job, a tool or a setting change. True when asked.</summary>
    private bool MeetingTick(bool now = false)
    {
        var at = DateTimeOffset.Now;
        if (!now && at - _meetAsked < MeetRetry || !MindReady()) return false;
        var s = Settings();
        var last = MeetingLast();
        if (!now && !MeetingClock.Due(at.LocalDateTime, s.MeetingOn, (DayOfWeek)s.MeetingDay, last is { } l ? DateOnly.FromDateTime(l.LocalDateTime) : null, Idle.Away, OnBattery())) return false;
        var data = MeetingInput.Answers(_approvals.Recent(), last ?? at.AddDays(-7));
        if (!Send(new MindMsg { T = "team-op", Op = "meet", Data = data, Ok = Sahar.Core.Jobs.Hermes.HermesProfiles.SetUpOnDisk(),
            MemoryOn = Sahar.Core.Mind.Memory.LearnConsent.From(s).Any })) return false;
        _meetAsked = at;
        Log.Write("meet: asked");
        return true;
    }

    /// <summary>The Mind's suggestions (a JSON array of strings) become «سؤال» items; only now the meeting counts as held.</summary>
    private void MeetingDone(MindMsg m)
    {
        var made = 0;
        var written = 0;
        var meetingId = "m" + DateTimeOffset.Now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);   // carries no text
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(m.Data ?? "[]");
            if (doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                foreach (var e in doc.RootElement.EnumerateArray())
                {
                    if (e.ValueKind != System.Text.Json.JsonValueKind.String || e.GetString() is not { Length: > 0 } text) continue;
                    made++;
                    if (_approvals.Suggest(text, meetingId) is not null) written++;
                }
            }
        }
        catch (System.Text.Json.JsonException) { }
        try { _box.Write(MeetingFile, Encoding.UTF8.GetBytes(DateTimeOffset.Now.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture))); }
        catch (Exception) { Log.Write("meet: not kept"); }
        // after the meeting is kept: whatever goes wrong here can never make the meeting run again and repeat its suggestions
        if (m.Tidy is not null)   // 2هـ-2: ids and kinds in, his own store read here; the box lines are built from it
        {
            var found = Sahar.Core.Teams.TidyWire.Parse(m.Tidy);
            var asked = 0;
            try
            {
                if (_memory is not null && Sahar.Core.Mind.Memory.LearnConsent.From(Settings()).Any)
                    asked = Sahar.Core.Mind.Memory.MemoryTidyBox.Ask(found, _memory, _approvals, meetingId);
            }
            catch (Exception) { Log.Write("meet: memory failed"); }
            // the report counted what the tidy found; what reached the box can be less (store shut, memory off, already answered or open)
            Log.Write("meet: memory asked=" + asked.ToString(CultureInfo.InvariantCulture) + " skipped=" + (found.Count - asked).ToString(CultureInfo.InvariantCulture));
        }
        Log.Write("meet: done suggestions=" + written.ToString(CultureInfo.InvariantCulture));
        JobSay(ToolTemplates.MeetingLine(written, made));
    }

    private DateTimeOffset? MeetingLast()
    {
        try
        {
            if (_box.Read(MeetingFile) is { Length: > 0 } b && long.TryParse(Encoding.UTF8.GetString(b), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms))
                return DateTimeOffset.FromUnixTimeMilliseconds(ms);
        }
        catch (Exception e) { Log.Write($"meet: last unreadable ({e.GetType().Name})"); }
        return null;
    }

    /// <summary>Failure codes only: the Mind's own short code, never anything else.</summary>
    private static string Code(string? s) => s is { Length: > 0 and <= 24 } && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') ? s.ToLowerInvariant() : "unknown";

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

    /// <summary>A report that is there: a name <see cref="TeamHtml.SafeName"/> accepts AND a path under Documents\Sahar\بحث\; else null.</summary>
    private static string? ReportOnDisk(string file) =>
        TeamHtml.ReportPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sahar"), file) is { } path && File.Exists(path) ? path : null;

    /// <summary>«افتح التقرير»: only a <see cref="ReportOnDisk"/> — nothing else is ever started. True when it was.</summary>
    private static bool OpenReport(string file)
    {
        try
        {
            if (ReportOnDisk(file) is not { } path) { Log.Write("team: report not opened"); return false; }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
            Log.Write("team: report opened");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { Log.Write("team: report not opened"); return false; }
    }
}
