using System.Text.Json;
using Sahar.Core.Expressions;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Log;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Protocol;
using Sahar.Core.Settings;
using Sahar.Engine.Diagnostics;
using Windows.System;

namespace Sahar.Engine.Mind;

/// <summary>
/// 0.27 Jarvis, her side of research (spec §1, §5.5, §7.1, §10–§12): what she does as the Mind reports a job (<c>job</c>,
/// <c>job-result</c>; the decisions are <see cref="JobWatch"/>'s). Her searching face while it runs (long after 3 minutes), her
/// fixed lines in his latest conversation (the local brain, Hermes down, «فشلت لأنو…»), the spec §7 «بكرا؟» card («إي بكرا» keeps
/// the job paused, «لأ» stops it), the result card under her one line (spec §11, written in the Mind), the heart's
/// job events, and «خلصت البحث» in her bubble and aloud when the initiative gate's moment allows — kept until it does (or he
/// opens the chat). The card's buttons: «اختار هاد» (the decide op, the action log with ids only, relief), «ابحثي أعمق بهاد»
/// (the deeper op), «احفظ التقرير» (<see cref="Surfaces.ResearchCard.Save"/>), «افتح المصدر» (the web.open rule: https only).
/// Logs: job ids, states, counts and codes — never his question, a title, a URL or a file name.
/// </summary>
internal sealed partial class MindEngine
{
    private JobWatch _jobWatch = new();
    private DispatcherQueueTimer? _jobTimer;
    private bool _researchFace;            // her face is the research face (not a chat turn's)
    private WorkState? _researchState;     // which one (a step of the same job does not show it again)
    private DateTimeOffset? _doneUnsaid;   // «خلصت البحث» waits for her moment
    private static readonly TimeSpan DoneKept = TimeSpan.FromHours(6);

    [System.Text.RegularExpressions.GeneratedRegex("^[0-9a-f]{12}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex JobIdShape();

    private readonly JobBoard _board = new();   // Task 19: the jobs as the Mind last said them, for the «شغلي» page
    private string? _hermes;                   // Task 19: the Mind's last hermes-status (a code, a number, yes/no)
    private readonly Sahar.Core.Hq.HqBoard _hq = new();   // «المقر»: the department as the Mind last said it, for the live island

    /// <summary>Task 19: the settings app's «شغلي» and «هيرمز» commands. Replies are key=value data; a job passes by its id only.</summary>
    private void RegisterJobPipes()
    {
        static string B64(string s) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(s));
        Pipe.Register("jobs-list", r =>
        {
            if (Arg(r, "refresh") == "true") AskList();   // opening the page never starts her brain
            return new PipeReply(true, $"json64={B64(_board.Json())} mind={MindUp.ToString().ToLowerInvariant()} listed={_board.Listed.ToString().ToLowerInvariant()}{(_secScore is { } sec ? $" sec={sec}" : "")}{(_memScore is { } mem ? $" mem={mem}" : "")}");
        });
        Pipe.Register("jobs-op", r =>
        {
            var op = Arg(r, "op");
            if (op is not ("stop" or "finish" or "open") || Arg(r, "job") is not { } id || !JobIdShape().IsMatch(id)) return new PipeReply(false, "bad jobs op");
            Log.Write($"mind: research {op} asked {id}");
            // «المقر»: the id of the department's request opens its report, by the same checks as its card's button
            if (op == "open") return new PipeReply(true, (_hq.FileOf(id) is { } file ? OpenReport(file) : Chat?.OpenResearch(id) == true) ? "ok=true" : "ok=false");
            return new PipeReply(true, Send(new MindMsg { T = "job-op", Op = op, Id = id }) ? "ok=true" : "ok=false");
        });
        // «المقر», asked every 1.5 s while it shows: from memory, off her UI thread (the box and the disk are looked at), and her Mind is
        // neither asked nor started. approvals: all that waits in «الصندوق», the number its page shows.
        Pipe.RegisterAsync("hq", _ =>
        {
            bool mind = MindUp;
            string[] cards = [.. _hq.Cards.Where(id => Chat?.HasResearch(id) == true)];   // his chat is read on this thread only
            return Task.Run(() => new PipeReply(true, "json64=" + B64(_hq.Json(mind, Sahar.Core.Mind.Approvals.ApprovalView.Box(ApprovalsPending()).Count,
                file => ReportOnDisk(file) is not null, DateTimeOffset.Now, cards))));
        });
        Pipe.Register("hermes-status", r =>
        {
            if (Arg(r, "refresh") == "true") SendIfRunning(new MindMsg { T = "job-op", Op = "status" });
            return new PipeReply(true, $"json64={B64(_hermes ?? "null")} mind={MindUp.ToString().ToLowerInvariant()}");
        });
        // the key goes once to her Mind, which seals it (never logged, never kept here); «افحص هلق» (final fix wave I2): her Mind runs
        // the fixed check for each profile with a key (he asked: it may start her Mind)
        Pipe.Register("hermes-op", r =>
        {
            if (Arg(r, "op") == "check")
            {
                bool asked = Send(new MindMsg { T = "job-op", Op = "check" });
                Log.Write($"mind: hermes check asked{(asked ? "" : ", no mind")}");
                return new PipeReply(asked, asked ? "ok=true" : "no mind");
            }
            var profile = Arg(r, "profile");
            if (Arg(r, "op") != "key" || profile is not ("online" or "local")) return new PipeReply(false, "bad hermes op");
            string key;
            try { key = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(Arg(r, "key64") ?? "")); }
            catch (FormatException) { return new PipeReply(false, "bad key"); }
            bool sent = Send(new MindMsg { T = "job-op", Op = "key", Id = profile, Text = key });
            Log.Write($"mind: hermes key sent {profile}");
            return new PipeReply(sent, sent ? "ok=true" : "no mind");
        });
    }

    /// <summary>Task 20, the door's <c>sahar_jobs</c>: the jobs as she holds them now (JobInfo only); then a running Mind is asked
    /// for its list again, as the «شغلي» page does on open (the next call reads the fresh answer). A sleeping one is never started.</summary>
    internal string LinkJobs()
    {
        var text = Sahar.Core.Link.LinkJobs.Text(_board.Infos(), MindUp, _board.Listed);
        AskList();
        return text;
    }

    /// <summary>Final fix wave M1: a running Mind is asked for its list. The board forgets «listed» BEFORE the ask goes out — her
    /// answer can come back before this line returns, and marking it after would wipe that answer's end marker (the page stuck on
    /// «عم جيب القائمة…»). Not sent (she went away meanwhile): still unlisted, the page asks again.</summary>
    private void AskList()
    {
        if (!MindUp) return;
        _board.ListRequested();
        SendIfRunning(new MindMsg { T = "job-op", Op = "list" });
    }

    /// <summary>Task 19: her Mind (re)started — what it said before is stale (the page asks again and shows «unknown» until it answers).</summary>
    internal void MindStarted() { _hermes = null; _board.ListRequested(); _hq.MindStarted(); }

    /// <summary>Task 19: the switch or the budget changed on the «هيرمز» page — her Mind announces her tools again and says the status.
    /// Final fix wave M3: her running Mind also kicks its pump on «refresh» (a job waiting since the switch was off goes on now); a
    /// sleeping one is woken with <c>job-op resume</c> under the boot rule (her mind on, «هيرمز» on, a job unfinished).</summary>
    internal void HermesChanged()
    {
        if (SendIfRunning(new MindMsg { T = "job-op", Op = "refresh" })) return;
        if (!JobsPending.WakeAtBoot(Settings(), Sahar.Core.Mind.MindPaths.Jobs)) return;
        bool sent = Send(new MindMsg { T = "job-op", Op = "resume" });
        Log.Write($"mind: research pending, «هيرمز» changed, {(sent ? "her mind woken" : "no mind")}");
    }

    /// <summary>0.32 «انسي كل شي»: the research went with its box — his questions and what she still had to say of it go too.</summary>
    private void ForgetJobs()
    {
        _board.Clear();
        _hq.Clear();
        _jobWatch = new JobWatch();
        _doneUnsaid = null;
        Chat?.Live(null, null);
    }

    private DispatcherQueueTimer? _bootResume;   // held: a timer nobody holds may be collected before it fires

    partial void AttachJobs()
    {
        RegisterJobPipes();
        // Task 20 ruling 1 (spec §1, §8 «لما تفتح سحر»): a research job left unfinished goes on when she opens — her Mind is woken
        // (job-op resume) only with her mind on, «هيرمز» on and the text-free jobs\pending marker there; it leaves by its idle rule.
        if (JobsPending.WakeAtBoot(Settings(), Sahar.Core.Mind.MindPaths.Jobs))
        {
            _bootResume = Ui.CreateTimer();
            _bootResume.Interval = TimeSpan.FromSeconds(3);
            _bootResume.IsRepeating = false;
            _bootResume.Tick += (_, _) => Safe(() =>
            {
                // review minor: checked again when it fires (he may have turned «هيرمز» or her mind off in those 3 s)
                if (!JobsPending.WakeAtBoot(Settings(), Sahar.Core.Mind.MindPaths.Jobs)) { Log.Write("mind: research pending at boot, not now"); return; }
                bool sent = Send(new MindMsg { T = "job-op", Op = "resume" });
                Log.Write($"mind: research pending at boot, {(sent ? "her mind woken" : "no mind")}");
            });
            _bootResume.Start();
        }
        _jobTimer = Ui.CreateTimer();
        _jobTimer.Interval = TimeSpan.FromSeconds(30);
        _jobTimer.Tick += (_, _) => Safe(JobTick);
        if (Chat is not { } hub) return;
        hub.ResearchAction = c => Safe(() => ResearchClicked(c));
        hub.TeamAction = c => Safe(() => TeamClicked(c));
        hub.LiveStop = run => Safe(() => Send(new MindMsg { T = "job-op", Op = "stop", Id = run }));
        var opened = hub.Opened;
        hub.Opened = () => { _doneUnsaid = null; opened?.Invoke(); };   // he opened the chat: the card is in front of him
    }

    partial void JobSeen(MindMsg m)
    {
        _board.Seen(m);
        if (m.JobInfo?.Team == 1) return;   // 2د: a team section feeds the board only — no line, no face (its run speaks for it)
        if (m.Op == "list") return;   // a reply to «list»: the page's board only (no face, no lines, no JobWatch, no kept question)
        if (m.Op == "deeper")
        {
            // fix round 1: the Mind's ack of «ابحثي أعمق بهاد» — the new job (start line, job-start) or «ما زبطت»
            Log.Write($"mind: research deeper {(m.Error is null ? "queued " + m.Id : "not queued")}");
            var ack = _jobWatch.DeeperAck(m.Error is null ? m.JobInfo : null, m.Error, m.Text);
            if (ack.Heart is { } h) Feel(h);
            if (ack.Line is { } said) JobSay(said);
            return;
        }
        if (m.JobInfo is not { } j) return;
        Log.Write($"mind: job {j.Id} {j.State}{(j.Brain is { } b ? " " + b : "")} steps {j.Steps} used {j.Used}{(j.Error is { } e ? $" ({e})" : "")}");
        var r = _jobWatch.Seen(j, DateTimeOffset.Now, m.Text);
        if (r.Line is { } line) JobSay(line);
        ResearchFace(r.Face);
        if (_jobWatch.Active) _jobTimer?.Start();
    }

    partial void JobEnded(MindMsg m)
    {
        _board.Seen(m);
        if (m.JobInfo is not { } j || j.Team == 1) return;   // 2د: a team section: the board only — no card, no line
        if (m.Op == "recheck")
        {
            // 0.28 Task 0b: the pages that did not answer were asked again — his card changes, one line in the chat, nothing aloud
            if (JobWire.ResultFrom(m.Data) is not { } again) return;
            var old = Chat?.UpdateResearch(j.Id, d => d with { Report = again });
            Log.Write($"mind: job {j.Id} pages asked again, confirmed {j.Confirmed}/{j.Options}{(old is null ? ", no card" : "")}");
            if (old?.Report is { } before) Chat?.JobLine(ToolTemplates.ResearchRechecked(ResearchCardView.NewlyConfirmed(before, again)));
            return;
        }
        bool resend = m.Op == "resend";   // fix round 2: a result never shown, sent again after a restart: quietly
        // ruling 3: the card he already has is not shown twice (and the Mind hears it is shown)
        if (j.State == "ready" && Chat?.HasResearch(j.Id) == true) { Log.Write($"mind: job {j.Id} result already shown"); ResultShown(j.Id); return; }
        var report = j.State == "ready" ? JobWire.ResultFrom(m.Data) : null;
        var goal = resend ? m.Text : _jobWatch.Question(j.Id);   // his question, read before Ended prunes it
        var raw = j.State == "failed" && m.Text is { Length: > 0 } t ? t : null;
        // spec §11: her one line above the card (her local brain's, or the fixed words — the Mind already chose)
        var herLine = j.State == "ready" && !resend && m.Text is { Length: > 0 } said ? Sahar.Core.Text.Digits.Shown(said) : null;
        Log.Write($"mind: job {j.Id} ended {j.State} confirmed {j.Confirmed}/{j.Options}{(j.Error is { } e ? $" ({e})" : "")}");
        var r = _jobWatch.Ended(j, report is not null, raw is not null, resend);
        if (r.Heart is { } heart) Feel(heart);
        if (r.Card)
        {
            var card = new ResearchCardData(j.Id, report, report is null ? raw : null, null, false, goal,
                Ask: r.Ask is null ? null : j.Error);
            var text = r.Ask ?? (report is null ? r.Line ?? ToolTemplates.ResearchFailed(j.Error) : herLine ?? ResearchCardView.Head(card));
            if (Chat is { } hub)
            {
                hub.ResearchCard(text, card);
                if (report is not null) ResultShown(j.Id);   // fix round 2: never re-sent after this
            }
        }
        if (r.Ask is { } question) JobSay(question, chat: false);   // spec §7: the question; its two buttons are on the card
        if (r.Line is { } line) JobSay(line, chat: !r.Card);   // a raw card already carries «فشلت لأنو…» as its head
        if (r.Face is { } face) ResearchFace(face, end: true);
        if (r.Speak) { _doneUnsaid = DateTimeOffset.Now; SayDone(); }
        if (r.Speak && j.State == "ready" && !resend) ReachHim("research", Sahar.Core.Mind.Reach.ReachOut.ResearchLine(j.Confirmed));   // 0.30: he is not here
        JobTimer();
    }

    private void ResultShown(string jobId) => SendIfRunning(new MindMsg { T = "job-op", Op = "shown", Id = jobId });

    /// <summary>Her fixed line about a job: always in the chat (never silently, spec §7.1), in her bubble when her moment allows.</summary>
    private void JobSay(string line, bool chat = true)
    {
        if (chat) Chat?.JobLine(line);
        var gate = _gate.Check(JobGate());
        if (!gate.Open) { Log.Write($"mind: job line in the chat only ({gate.ClosedBy ?? "closed"})"); return; }
        Speech.Say(Address.For(Address.You, line), comment: true);
    }

    /// <summary>Spec §12: «خلصت البحث» aloud with the initiative rules of the moment (not while hushed, in a video, fullscreen,
    /// a call…). It is a line he asked for, so the initiative's own spacing and daily cap do not hold it back.</summary>
    private void SayDone()
    {
        if (_doneUnsaid is not { } since) return;
        if (DateTimeOffset.Now - since > DoneKept) { _doneUnsaid = null; return; }
        var gate = _gate.Check(JobGate());
        if (!gate.Open) { Log.Write($"mind: research done, waits ({gate.ClosedBy ?? "closed"})"); return; }
        _doneUnsaid = null;
        var line = Address.For(Address.You, ToolTemplates.ResearchDone);
        Speech.Say(line, comment: true);
        SpeakOwn(line);
        Log.Write("mind: research done, said");
    }

    private Sahar.Core.Mind.Initiative.InitiativeInputs JobGate() => GateInputs() with { LastLine = null, LinesToday = 0, DismissedInARow = 0 };

    private void JobTick()
    {
        ResearchFace(_jobWatch.Face(DateTimeOffset.Now));
        SayDone();
        JobTimer();
    }

    private void JobTimer()
    {
        if (_jobWatch.Active || _doneUnsaid is not null) _jobTimer?.Start();
        else _jobTimer?.Stop();
    }

    /// <summary>Searching / long while a job runs, done or stopped for a moment at its end — never over a chat turn's own face.</summary>
    private void ResearchFace(WorkState? state, bool end = false)
    {
        if (_chatTurn is not null) return;
        if (state is not { } s)
        {
            if (!_researchFace) return;
            _researchFace = false;
            _researchState = null;
            WorkFace(null);
            return;
        }
        if (!end && _researchFace && _workShown && _researchState == s) return;
        _researchFace = !end;
        _researchState = end ? null : s;
        WorkFace(s, end);
    }

    private void ResearchClicked(Surfaces.ResearchClick c)
    {
        var card = c.Card;
        switch (c.Action)
        {
            // the page names an option by its index; the id comes from the stored card (fix round 1, minor 6)
            case "pick" when card.OptionAt(c.Arg) is { } picked && card.Choice is null:
                // spec §5.5: his decision is recorded (the runner's ledger and «شو عملت اليوم», ids only); relief — only once it went
                if (!Send(new MindMsg { T = "job-op", Op = "decide", Id = card.JobId, Data = picked })) { Chat?.JobLine(ToolTemplates.Failed); break; }
                _log.Append("research.decide", ToolTemplates.ResearchDecided(card.JobId, picked), ActSource.User, null, ActionOutcome.Done, null);
                Feel(JobWatch.Decided);
                c.Update(d => d with { Choice = picked });
                Log.Write($"mind: research decided {card.JobId}");
                break;
            case "deeper" when card.OptionAt(c.Arg) is { } deeper:
                // the Mind answers (JobSeen, Op «deeper»): the start line or «ما زبطت»
                void Dig(string? brain)
                {
                    if (!Send(new MindMsg { T = "job-op", Op = "deeper", Id = card.JobId, Data = deeper, Brain = brain })) Chat?.JobLine(ToolTemplates.ToolFailed);
                    Log.Write($"mind: research deeper asked {card.JobId}");
                }
                // 25/12 «إذن لكل بحث»: a new search, so its own yes
                if (_toolbox?.Announced.Any(t => t.Name == ResearchTool.Name && t.AsksOnline) != true) { Dig(null); break; }
                _ask.Ask(ToolTemplates.AskDeeper(card.Report!.Options.First(o => o.Option.Id == deeper).Option.Title), yes => Safe(() =>
                {
                    if (yes) Dig("online");
                    else Chat?.JobLine(ToolTemplates.AskedNo);
                }), whole: true);
                break;
            case "save" when card.Report is not null:
                if (Surfaces.ResearchCard.Save(card, card.Goal, DateTime.Now))
                {
                    c.Update(d => d with { Saved = true });
                    Chat?.JobLine(ToolTemplates.ResearchSaved);
                }
                else Chat?.JobLine(ToolTemplates.Failed);
                break;
            // spec §7: «إي بكرا» keeps the job paused (it starts again when the day turns); «لأ» stops it
            case "tomorrow" when card.Ask is not null && card.Answer is null:
                c.Update(d => d with { Answer = "tomorrow" });
                Log.Write($"mind: research tomorrow {card.JobId}");
                break;
            case "no" when card.Ask is not null && card.Answer is null && _jobWatch.AnswerApplies(card.JobId):   // a stale «لأ» never stops a live job
                Send(new MindMsg { T = "job-op", Op = "stop", Id = card.JobId });
                c.Update(d => d with { Answer = "no" });
                Log.Write($"mind: research not tomorrow {card.JobId}");
                break;
            case "open" when card.SourceUrl(c.Arg) is { } url:
                OpenSource(url);
                break;
        }
    }

    /// <summary>«افتح المصدر» (spec §5.5): the same rule as web.open — https only — and a public host (fix round 1); his own tap, so no question.</summary>
    private void OpenSource(string url)
    {
        if (Sahar.Core.Mind.Hands.HandsRules.HttpsUrl(url) is not { } safe || !UrlGuard.PublicHost(safe) || _tools.Get("web.open") is not { } open)
        {
            Log.Write("mind: research source not opened");
            return;
        }
        using var doc = JsonDocument.Parse("{\"url\":\"" + JsonEncodedText.Encode(safe) + "\"}");
        _tools.Source = ActSource.User;
        open.RunAsync(new ToolCall("web.open", doc.RootElement.Clone()))
            .ContinueWith(t => Log.Write($"mind: research source {(t.IsCompletedSuccessfully && t.Result.Ok ? "opened" : "not opened")}"), TaskScheduler.Default);
    }
}
