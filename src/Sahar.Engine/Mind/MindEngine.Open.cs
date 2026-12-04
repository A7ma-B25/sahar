using System.Diagnostics;
using System.Text.Json;
using Sahar.Core.Find;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Hands;
using Sahar.Core.Mind.Log;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Open;
using Sahar.Core.Settings;
using Sahar.Engine.Diagnostics;
using Windows.System;
using StartApp = Sahar.Engine.Hands.StartApp;
using HandsOf = Sahar.Engine.Hands.Hands;

namespace Sahar.Engine.Mind;

// 0.32.1 Lane A «افتحي»: his own «افتحي X» opens X at once, no question and no brain. The app list, the site table or his
// link (Core decides: OpenAsk, OpenPick); her hands open it (test mode records it). Never from Claude's door. Logs: the
// tool, a code and a time only — never the name or the link.
internal sealed partial class MindEngine
{
    private DispatcherQueueTimer? _prewarm;

    /// <summary>Lists the Start menu 30 s after she starts, when the chat window opens, and when he starts typing on her
    /// card. Call after AttachChat (it keeps the chat's own Opened hook).</summary>
    internal void AttachOpen()
    {
        if (Hands is null) return;
        _prewarm = Ui.CreateTimer();
        _prewarm.IsRepeating = false;
        _prewarm.Interval = TimeSpan.FromSeconds(30);
        _prewarm.Tick += (_, _) => Safe(HandsOf.Prewarm);
        _prewarm.Start();
        Menu.ChatTyped += () => Safe(HandsOf.Prewarm);
        if (Chat is { } hub)
        {
            var opened = hub.Opened;
            hub.Opened = () => { opened?.Invoke(); Safe(HandsOf.Prewarm); };
        }
    }

    /// <summary>«افتحي X» from his line. <paramref name="link"/>: the line came through Claude's door or «تجربة Claude»
    /// (nothing opens). <paramref name="say"/> gets her one line (on the UI thread).</summary>
    internal void OpenNow(OpenTarget t, bool link, Action<string> say)
    {
        if (!OpenRules.Allowed(link, outside: false)) { Log.Write("open: refused (link)"); say(Address.ToYou(OpenWords.FromLink)); return; }
        if (Hands is null) { say(Address.ToYou(OpenWords.Failed)); return; }
        var clock = Stopwatch.StartNew();
        if (t.What != OpenWhat.AppOrSite) { Open(t, OpenPick.Choose(t, null), null, say, clock); return; }
        void Pick(TimeSpan wait, bool last) => HandsOf.AppsAsync(wait).ContinueWith(a => Ui.TryEnqueue(() => Safe(() =>
        {
            var apps = a.IsCompletedSuccessfully ? a.Result : null;
            var pick = OpenPick.Choose(t, apps?.Select(x => x.Name).ToList());
            if (pick is OpenPick.Unknown && apps is null && !last) { Pick(TimeSpan.FromSeconds(6), true); return; }   // not a site: wait for his apps
            Open(t, pick, apps, say, clock);
        })), TaskScheduler.Default);
        Pick(TimeSpan.FromMilliseconds(800), false);
    }

    private void Open(OpenTarget t, OpenPick pick, IReadOnlyList<StartApp>? apps, Action<string> say, Stopwatch clock, string? done = null)
    {
        void Done(string tool, string args, string code, string name)
        {
            bool ok = code == "ok";
            var call = Call(tool, args);
            Log.Write($"open: {tool} {code} ({clock.ElapsedMilliseconds}ms)");
            Append(tool, call, ActSource.User, Clip(t.Text, 60), ok ? ActionOutcome.Done : ActionOutcome.Failed, null,
                ok ? null : "ما زبطت: " + ToolTemplates.Done(call));
            Feel(ok ? "task.done" : "task.failed");
            say(ok ? done ?? OpenWords.Opened(ToolTemplates.Iso(name)) : Address.ToYou(code == "no-browser" ? OpenWords.NoBrowser : OpenWords.Failed));
        }
        switch (pick)
        {
            case OpenPick.Url u:
                Hands!.OpenUrlAsync(u.Address).ContinueWith(r => Ui.TryEnqueue(() => Safe(() =>
                    Done("web.open", "{\"url\":\"" + JsonEncodedText.Encode(u.Address) + "\"}", r.IsCompletedSuccessfully ? r.Result : "failed", u.Said))),
                    TaskScheduler.Default);
                break;
            case OpenPick.App a when apps?.FirstOrDefault(x => x.Name == a.Name) is { } app:
                Hands!.OpenAppAsync(app).ContinueWith(r => Ui.TryEnqueue(() => Safe(() =>
                    Done("app.open", "{\"name\":\"" + JsonEncodedText.Encode(a.Name) + "\"}", r.IsCompletedSuccessfully && r.Result ? "ok" : "failed", a.Name))),
                    TaskScheduler.Default);
                break;
            case OpenPick.Unknown when t.What != OpenWhat.Link:
                FindSite(t, say, clock);
                break;
            default:
                Log.Write($"open: unknown ({clock.ElapsedMilliseconds}ms)");
                say(Address.ToYou(OpenWords.Failed));
                break;
        }
    }

    /// <summary>0.32.1 A5 (spec §12.4): a name not in her hidden list. One search in her window, 6 s in all; a sure hit opens
    /// at its front page. Not sure, no web, no window, blocked, offline or late: the search page opens in his browser.</summary>
    private void FindSite(OpenTarget t, Action<string> say, Stopwatch clock)
    {
        void Search(string code)
        {
            Log.Write($"open: unknown {code} ({clock.ElapsedMilliseconds}ms)");
            Open(t, new OpenPick.Url(HandsRules.SearchUrl(t.Text), t.Text), null, say, clock, Address.ToYou(OpenWords.OpenedSearch));
        }
        if (FindWindow is not { } w || !Sahar.Core.Jobs.WebRule.Ok(Settings())) { Search(FindWindow is null ? "no-window" : "local-only"); return; }
        if (_searches.Take() != FindCode.Ok) { Search(FindCode.Busy); return; }
        say(Address.ToYou(OpenWords.Looking));
        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        w.SearchAsync(t.Text, cts.Token).ContinueWith(r => Ui.TryEnqueue(() => Safe(() =>
        {
            cts.Dispose();
            var reply = r.IsCompletedSuccessfully ? r.Result : new SearchReply(FindCode.Time, []);
            if (reply.Code != FindCode.Ok || UnknownSite.Best(t.Text, reply.Hits) is not { } best) { Search(reply.Code == FindCode.Ok ? "unsure" : reply.Code); return; }
            var host = new Uri(best).Host;
            Log.Write($"open: unknown found ({clock.ElapsedMilliseconds}ms)");
            Open(t, new OpenPick.Url(best, host), null, say, clock, Address.ToYou(OpenWords.OpenedFound(ToolTemplates.Iso(host))));
        })), TaskScheduler.Default);
    }
}
