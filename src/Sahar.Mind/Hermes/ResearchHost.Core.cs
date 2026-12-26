using Sahar.Core.Jobs;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Nucleus;
using Sahar.Core.Teams;

namespace Sahar.Mind.Hermes;

// 26/12 «القلب» (spec 2026-12-26-sahar-core-design): the seven's work on her brain's side. The questions are hidden team jobs, the thinking is her own
// local brain between his turns, the file goes beside the department's reports. Logs: codes and numbers only.
internal sealed partial class ResearchHost
{
    private CoreRunner _core = null!;
    private string? _coreNow;

    /// <summary>A turn of his is running or waiting, her instructions are being read, or he put her away: the seven wait.</summary>
    public Func<bool> HeTalks { get; init; } = () => false;
    /// <summary>Her server read something of theirs: her own instructions are made ready again before his next line.</summary>
    public Action ReadOther { get; init; } = () => { };

    private void MakeCore(ISecretBox box) => _core = new CoreRunner(new CoreBook(box),
        // ponytail: every question goes to the department's leader; give each to the member it suits when the world shows them
        (ask, online) => Queue(() => _runner.Start(ask, JobRunner.DefaultMinutes, type: JobRunner.TeamType, staff: StaffRegistry.Leader(StaffRegistry.Research).Id, onlineOk: online), team: true),
        id => _runner.Stop(id), Get, CoreBrainAsync, WriteCore, CoreTold, () => DateTimeOffset.Now)
    {
        Recall = (job, _) => Task.FromResult(Known(job)),
        Log = MindLog.Write,
        Moved = CoreMoved,
        Pending = (run, open) => _pending.Seen(run, open),
    };

    /// <summary>«team.take»: the request is taken and planned in the background, or why not (<c>busy</c>, <c>book</c>, or the department's reasons).</summary>
    public string Core(string job)
    {
        if (NotWorking(true) is { } why) return why;
        if (QuotaShort(true) is { } quota) return quota;
        var t = _core.Take(job);
        if (t.RunId is { } id)
        {
            _send(TeamRow.Msg(id, false, open: true, TeamRow.Core));   // one «شغلي» row, so his «وقّف» reaches it
            _ = TeamAsync(ct => _core.PlanAsync(id, ct));
        }
        return t.Code;
    }

    /// <summary><c>core-op</c>: his answer on the card.</summary>
    public void HandleCore(MindMsg m)
    {
        if (m.Id is not { } id) return;
        if (m.Op == "go" && m.Data is { } print) _ = TeamAsync(ct => _core.GoAsync(id, print, ct));
        else if (m.Op == "no")
        {
            _core.Refuse(id);
            _send(TeamRow.Msg(id, false, open: false));
        }
    }

    /// <summary>What he confirmed about himself that the request needs: never what is sensitive, as a question may carry it online (he reads each on the card).</summary>
    private IReadOnlyList<string> Known(string job) => Store is not { } store ? [] :
        [.. store().ForPrompt(job, 200).Where(i => i.Sensitive == Sensitivity.None).Take(5).Select(i => i.Text)];

    private Task<ILlm?> CoreBrainAsync(CancellationToken _) => Task.FromResult<ILlm?>(new PoliteLlm(
        async ct => await LeaderAsync(ct) is { } llm ? new UsedLlm(llm, _used) : null, HeTalks, ReadOther, TimeSpan.FromMilliseconds(100), TimeSpan.FromMinutes(5)));

    private static string? WriteCore(CoreRun run, TeamReport r)
    {
        var at = DateTime.Now;
        return ReportFiles.Write(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sahar"), TeamHtml.Folder, at,
            TeamHtml.Core(r, run.Plan!.Title, run.Job, at), "core", "core", MindLog.Write);
    }

    private void CoreTold(CoreEvent e)
    {
        _send(CoreWire.Msg(e));
        _send(TeamRow.Msg(e.RunId, false, open: e.Op == "ask", TeamRow.Core));
    }

    /// <summary>Who works now, once for each change: the live line, and later the world.</summary>
    private void CoreMoved()
    {
        lock (_named)   // read and sent in one hand: two moves together never leave the older line
        {
            var open = _core.Now();
            if (open.Doing == _coreNow) return;
            _coreNow = open.Doing;
            _send(new MindMsg { T = "core", Op = "now", Id = open.RunId, Phase = open.Doing });
        }
    }
}
