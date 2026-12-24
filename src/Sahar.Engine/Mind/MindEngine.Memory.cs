using System.Runtime.InteropServices;
using System.Text;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Drafts;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Settings;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Protocol;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Mind;

// STREAM B owns this file (feat/0.14-memory): music titles/times (opt-in), forget and erase hooks, drafts in his voice.
internal sealed partial class MindEngine
{
    private MindStore? _memory;
    private MusicLearner? _music;
    private readonly object _musicGate = new();
    private bool _musicOn;

    partial void AttachMemory()
    {
        NewMemory();
        // His key cannot be opened (another Windows user, a copied disk): she says so once, calmly; nothing is erased.
        _ = Task.Run(() =>
        {
            if (_memory!.Status != StoreStatus.Locked) return;
            Log.Write("mind: store locked (nothing written)");
            Ui.TryEnqueue(() => Speech.Say(Address.ToYou("ما عم اقدر افتح ذاكرتي هلق… ما مسحت شي، شوف «عنك» بالإعدادات 🌿")));
        });
        _musicOn = Settings().MindLearnMusic;
        SettingsChanged += s =>
        {
            if (s.MindLearnMusic == _musicOn) return;
            _musicOn = s.MindLearnMusic;
            Log.Write($"mind: music learning {(_musicOn ? "on" : "off")}");
        };

        // What he listens to: only with «شو عم تسمع» on and music playing; the title is read and kept encrypted, never
        // logged. Checked every 30 s on the UI thread; the store's work runs off it.
        var timer = Ui.CreateHeldTimer();
        timer.Interval = TimeSpan.FromSeconds(30);
        timer.Tick += async (_, _) =>
        {
            try
            {
                if (!Settings().MindLearnMusic || !Media.MusicPlaying) return;
                if (await Media.NowPlayingAsync() is not { } now) return;
                _ = Task.Run(() => Hear(now.Title, now.Artist));
            }
            catch (Exception e) { Log.Write($"mind: music check failed ({e.GetType().Name})"); }
        };
        if (!TestMode) timer.Start();

        // «انسي كل شي» from the «عنك» page: the settings app shredded mind\ (key first); she says it, softly.
        // «انسي كل شي», first half: a running Mind quits (never started for this); the settings app waits for it, then shreds.
        Pipe.Register("mind-stop", r =>
        {
            FindForget();   // 0.32.1: a running search stops first, her window closes, the requests she kept are dropped
            _quitAsked = true;
            lock (_mindGate) _hold.Take(DateTimeOffset.Now, (int)r.ClientPid, TimeSpan.FromMinutes(5));
            bool sent = SendIfRunning(new MindMsg { T = "quit" });
            Chat?.Pause();   // no chat line is written while the folder is shredded
            DrawerPause?.Invoke();   // nor a «الدرج» line
            Log.Write($"mind: stop for forget ({(sent ? "was running" : "not running")})");
            return new PipeReply(true, "ok=true");
        });
        Pipe.Register("mind-forgot", _ =>
        {
            Log.Write("mind: forgot everything");
            _box = MindParts.SecretBox(MindPaths.Personal);   // 0.32: the old box works again once a new key exists; nothing of it is written any more
            _log = MindParts.ActionLog(_box, name => _tools.Get(name), () => DateTimeOffset.Now);
            NewApprovals();   // 2ب: the book went with the box
            (_doneDay, _doneToday) = (default, 0);   // review M12: the header's «اليوم» count went with the log
            _tools.ForgetReminders(_box);
            ForgetJobs();
            NewMemory();   // her own store saw the old key: a fresh one starts from nothing
            _watches = null;   // 0.30 review I5: the pages and what she said of his work went with the box
            _workMemo = null;
            LifeForgot();  // 0.26: the diary began a new first page today
            Chat?.Forget();   // the chat window empties at once (its find cards went with the box)
            // 0.32.1: her search window quit at mind-stop; its folder goes now (still in use: named, never its path)
            Log.Write($"mind: browser folder {(Sahar.Core.Settings.DataEraser.ForgetBrowser(Log.Folder).Left.Count > 0 ? "left" : "gone")}");
            DrawerForget?.Invoke();   // «الدرج» forgets what happened too
            if (Settings().MindOnlineKeys.Count > 0) Save(x => x with { MindOnlineKeys = [] });   // 0.17: the sealed keys went with the box
            HoldOver();
            if (Settings().VoiceWake) ApplyVoice(Settings());   // 1ج: «يا سحر» listens again
            Speech.Say(Address.ToYou("نسيت كل شي… مرحبا من جديد 🌙"));
            return new PipeReply(true, "ok=true");
        });

        // Ahmed's decision 2: a deleted conversation is struck; «رجّعيها» on «عنك» brings it back here, where the list lives.
        Pipe.Register("chat-restore", r =>
        {
            bool ok = r.Args?.GetValueOrDefault("item") is { Length: > 0 } id && Chat?.Restore(id) == true;
            return new PipeReply(true, ok ? "ok=true" : "ok=false");
        });

        // 0.41 «امسح نهائياً» / «فضّي الأرشيف»: for good, and only from her settings app with its window in front and no
        // Claude-door turn running (the pipe is open to every process of his: the approvals box's gate, without its token).
        Pipe.Register("chat-purge", r =>
        {
            string? why = Sahar.Core.Mind.Approvals.ApprovalGate.Why(r.ClientPath, Sahar.Engine.Host.SettingsLauncher.ExePath, r.ClientPid,
                Native.WindowProcessId(Native.GetForegroundWindow()), TestMode, _linkTurns.Count > 0, () => true);
            if (why is not null)
            {
                Log.Write($"privacy: purge refused {why}");
                return new PipeReply(true, "ok=false why=" + why);
            }
            if (r.Args?.GetValueOrDefault("all") == "true")
                return Chat?.PurgeArchive() is { } done ? new PipeReply(true, $"ok=true chats={done.Chats} messages={done.Messages}") : new PipeReply(true, "ok=false");
            bool ok = r.Args?.GetValueOrDefault("item") is { Length: > 0 } id && Chat?.Purge(id) == true;
            return new PipeReply(true, ok ? "ok=true chats=1 messages=0" : "ok=false");
        });
        // 0.41: after a purge the settings app tells her: one log line (kind and count only), and her Mind forgets its vectors.
        Pipe.Register("privacy-purged", r =>
        {
            // note 3: only her settings app writes this line (a Claude-door turn running does not hold it back: the purge itself is done)
            if (Sahar.Core.Mind.Approvals.ApprovalGate.Why(r.ClientPath, Sahar.Engine.Host.SettingsLauncher.ExePath, r.ClientPid,
                    Native.WindowProcessId(Native.GetForegroundWindow()), TestMode, false, () => true) is { } why)
                return new PipeReply(true, "ok=false why=" + why);
            var kind = r.Args?.GetValueOrDefault("kind");
            if (kind is not ("memory" or "chat" or "archive")
                || !int.TryParse(r.Args!.GetValueOrDefault("n"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n))
                return new PipeReply(false, "bad privacy-purged");
            Log.Write($"privacy: purge kind={kind} n={n}");
            SendIfRunning(new MindMsg { T = "store-changed" });
            return new PipeReply(true, "ok=true");
        });

        // A draft in his voice (Ruling 6): shown with «بصوتك» and one tap to copy. She never sends it anywhere.
        Received += msg =>
        {
            if (msg.T != "draft" || string.IsNullOrWhiteSpace(msg.Text)) return;
            ShowDraft(msg.Text, msg.Id);
        };

        if (TestMode)
        {
            Pipe.Register("debug-mind-draft", r =>
            {
                var text = Text(r.Args?.GetValueOrDefault("text64"));
                if (text is null) return new PipeReply(false, "no-text");
                ShowDraft(text);
                return new PipeReply(true, $"open={(Chat?.IsOpen == true ? "true" : "false")} drafts={Chat?.Drafts ?? 0}");
            });
            // The UI stage's way to put proposals in (the Mind would, from their chats): through the real store and key.
            Pipe.Register("debug-mind-propose", r =>
            {
                var text = Text(r.Args?.GetValueOrDefault("text64"));
                var cat = Enum.TryParse<ProfileCategory>(r.Args?.GetValueOrDefault("category"), true, out var c) ? c : ProfileCategory.Likes;
                int days = int.TryParse(r.Args?.GetValueOrDefault("daysAgo"), out var d) ? d : 0;
                if (text is null) return new PipeReply(false, "no-text");
                var item = _memory!.Propose(text, cat, new ItemSource(LearnSource.Chats, DateTimeOffset.Now.AddDays(-days)), Sensitivity.None);
                bool good = item is not null;
                if (item is not null && int.TryParse(r.Args?.GetValueOrDefault("confirmDaysAgo"), out var ago) && ago > 0)
                    // the full trial's «confirmed 200 days ago»: the same store and box with a clock set back, for this one confirm
                    good &= new MindStore(_memory!.Box, () => DateTimeOffset.Now.AddDays(-ago), () => LearnConsent.From(Settings()), () => Settings().MindEpisodeDays).Confirm(item.Id);
                else if (item is not null && r.Args?.GetValueOrDefault("confirm") == "true") good &= _memory!.Confirm(item.Id);
                // a duplicate cannot be proposed (the same words merge): its way in is his own edit, as the exam does
                if (item is not null && Text(r.Args?.GetValueOrDefault("editTo64")) is { } editTo) good &= _memory!.Edit(item.Id, editTo);
                return new PipeReply(true, $"ok={(good ? "true" : "false")} id={item?.Id ?? ""}");   // false also when a confirm or an edit did not take
            });
            // The full trial counts every row (struck ones too): after a strike and a restore the numbers must be the same.
            Pipe.Register("debug-mind-count", _ => new PipeReply(true, _memory!.RowCounts().Line()));
            Pipe.Register("debug-mind-memory", _ =>
                new PipeReply(true, $"listens={_memory!.Listens().Count} files={(Directory.Exists(MindPaths.Personal) ? Directory.EnumerateFileSystemEntries(MindPaths.Personal).Count() : 0)}"));
        }

        if (TestMode)
            Pipe.Register("debug-mind-music", r =>
            {
                var title = Text(r.Args?.GetValueOrDefault("title64"));
                var artist = Text(r.Args?.GetValueOrDefault("artist64"));
                bool kept = title is not null && Hear(title, artist);
                return new PipeReply(true, $"kept={(kept ? "true" : "false")} count={_memory!.Listens().Count}");
            });
    }

    /// <summary>0.32.1 «انسي كل شي»: lane E's <c>MindEngine.Find.cs</c> stops a running find (<c>FindStop</c>) and drops
    /// <c>_finds</c> and the last question. Empty until then.</summary>
    partial void FindForget();

    /// <summary>«بصوتك» (0.16): the draft goes into the chat window as her draft card with «انسخها»; she never sends it.</summary>
    private void ShowDraft(string text, string? turn = null)
    {
        Log.Write($"mind: draft shown ({text.Length} chars)");   // its length only, never its words
        if (Chat is not { } hub) return;
        void Draw() => hub.Draft(text, Draft.SelfLabel, copy: Copy);
        if (turn is not null && _turnConv.GetValueOrDefault(turn) is { } conv) hub.In(conv, Draw);   // 1ج: where he asked
        else Draw();
    }

    /// <summary>Her bubble's lines: words kept whole, about <paramref name="width"/> characters a line.</summary>
    internal static IReadOnlyList<string> Wrap(string text, int width)
    {
        var lines = new List<string>();
        foreach (var para in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = new StringBuilder();
            foreach (var word in para.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Length > 0 && line.Length + 1 + word.Length > width) { lines.Add(line.ToString()); line.Clear(); }
                if (line.Length > 0) line.Append(' ');
                line.Append(word);
            }
            if (line.Length > 0) lines.Add(line.ToString());
        }
        return lines.Count > 0 ? lines : [text];
    }

    /// <summary>The draft on the clipboard as Unicode text (one tap; he pastes it himself).</summary>
    private static bool Copy(string text)
    {
        const uint CF_UNICODETEXT = 13, GMEM_MOVEABLE = 2;
        var data = Encoding.Unicode.GetBytes(text + "\0");
        bool open = false;
        for (int i = 0; i < 5 && !open; i++)
        {
            open = Native.OpenClipboard(0) != 0;
            if (!open) Thread.Sleep(20);
        }
        if (!open) return false;
        try
        {
            Native.EmptyClipboard();
            nint mem = Native.GlobalAlloc(GMEM_MOVEABLE, (nuint)data.Length);
            if (mem == 0) return false;
            nint p = Native.GlobalLock(mem);
            Marshal.Copy(data, 0, p, data.Length);
            Native.GlobalUnlock(mem);
            if (Native.SetClipboardData(CF_UNICODETEXT, mem) == 0) { Native.GlobalFree(mem); return false; }
            return true;
        }
        finally { Native.CloseClipboard(); }
    }

    private void NewMemory()
    {
        LearnConsent Consent() => LearnConsent.From(Settings());
        lock (_musicGate)
        {
            _memory = new MindStore(new SecretBox(MindPaths.Personal, KeyWrap.Default), () => DateTimeOffset.Now, Consent, () => Settings().MindEpisodeDays);
            _music = new MusicLearner(_memory, Consent, () => DateTimeOffset.Now);
        }
    }

    private bool Hear(string title, string? artist)
    {
        try
        {
            lock (_musicGate) return _music!.Heard(title, artist);
        }
        catch (Exception e)
        {
            Log.Write($"mind: music not kept ({e.GetType().Name})");
            return false;
        }
    }

    private static string? Text(string? b64)
    {
        if (string.IsNullOrEmpty(b64)) return null;
        try { return Encoding.UTF8.GetString(Convert.FromBase64String(b64)); }
        catch (FormatException) { return null; }
    }
}
