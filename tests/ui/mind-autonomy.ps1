# 0.14 stage 'mind', stream C (dot-sourced by run.ps1; uses its helpers: Step, Start-Engine, Send, Kv, …).
# Her brain is played by the stage (test mode: mind-test-fake, then each Mind line through mind-test-msg), so every
# step is about the engine's side: the fast path, the header's words, the calls mapped to her real abilities, the Ask
# drill (header and bubble), «لا» changing nothing, Claude Code never answered, the log page, 2ب «الصندوق» (a waiting question outlives its card
# and her restart, one yes runs once, one-time tokens, a dead turn's yes runs nothing, never under a Claude-door turn),
# and no typed text in logs.

function Auto { Kv 'debug-autonomy' }
function Mind-Line([string]$json) {
    $b = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($json))
    $r = Send ('{"type":"cmd","name":"mind-test-msg","args":{"line64":"' + $b + '"}}')
    if (-not $r.ok) { throw "mind-test-msg refused: $($r.error)" }
}
function Mind-Sent { "$((Kv 'mind-test-sent').sent)" }
function Notes-Text {
    # the engine may be writing it this very moment: read with sharing, try again shortly
    for ($k = 0; $k -lt 10; $k++) {
        try {
            $fs = [System.IO.FileStream]::new($notesFile, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite -bor [System.IO.FileShare]::Delete)   # never in the way of her save (File.Replace)
            try { return ([System.IO.StreamReader]::new($fs)).ReadToEnd() } finally { $fs.Dispose() }
        }
        catch [System.IO.IOException] { Start-Sleep -Milliseconds 100 }
    }
    ''
}
function Mind-Log([string]$day = 'today') {
    $r = Kva 'mind-log' ('{"day":"' + $day + '"}')
    (Text64 $r.json64) | ConvertFrom-Json
}
function Last-Turn([string]$kind = 'chat') {
    $m = [regex]::Matches((Mind-Sent), "turn:([ci]\d+):$kind") | Select-Object -Last 1
    if (-not $m) { throw "no $kind turn sent: $(Mind-Sent)" }
    $m.Groups[1].Value
}
function Chat-Line([string]$text) {
    $b = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($text))
    $r = Send ('{"type":"cmd","name":"menu-chat","args":{"text64":"' + $b + '"}}')
    if (-not $r.ok) { throw "menu-chat refused: $($r.error)" }
}
function Card-Shot([string]$name) {
    $m = Menu
    $c = $m.card -split ','
    $full = Screenshot "$name-screen.png"
    $src = [System.Drawing.Bitmap]::new($full)
    try {
        $x = [math]::Max(0, [int]$c[0] - 24); $y = [math]::Max(0, [int]$c[1] - 24)
        $w = [math]::Min([int]$c[2] + 48, $src.Width - $x); $h = [math]::Min([int]$c[3] + 48, $src.Height - $y)
        $dst = $src.Clone([System.Drawing.Rectangle]::new($x, $y, $w, $h), $src.PixelFormat)
        $dst.Save((Join-Path $Out "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        $dst.Dispose()
    }
    finally { $src.Dispose() }
    Remove-Item $full -ErrorAction SilentlyContinue
}

# 2ب «الصندوق»: the approval book over the pipe (test mode: the stage's own list gets tokens; caller and front are skipped).
function Box-List { (Text64 (Kva 'approvals-list' '{}').json64) | ConvertFrom-Json }
function Box-Ids { @((Box-List).pending | ForEach-Object id) }
function Box-New([string[]]$before) { @((Box-List).pending | Where-Object { $before -notcontains $_.id }) }
function Box-Done([string]$tool, [string]$state) { @((Box-List).recent | Where-Object { $_.tool -eq $tool -and $_.state -eq $state }).Count }
function Box-Answer([string]$id, [string]$yes, [string]$token) {
    Kva 'approvals-answer' ('{"id":"' + $id + '","yes":"' + $yes + '","token":"' + $token + '"}')
}
function Box-Token([string]$id) { "$(@((Box-List).pending | Where-Object id -eq $id)[0].token)" }
function Box-Count([string]$text, [string]$what) { [regex]::Matches($text, [regex]::Escape($what)).Count }
function Box-Notes([string]$sentinel) { [regex]::Matches((Notes-Text), [regex]::Escape($sentinel)).Count }
# His line asked; her clipboard.read made the turn tainted, so her note.save asks him: a waiting question (spec §8.2).
function Box-Ask([string]$turn, [string]$sentinel) {
    Mind-Line ('{"v":1,"t":"call","id":"' + $turn + '","call":1,"tool":"clipboard.read","data":"{}","why":"x"}')
    Wait-Until { (Mind-Sent) -match "tool-result:${turn}::1:ok" } 3000 "his clipboard was not read: $(Mind-Sent)"
    Mind-Line ('{"v":1,"t":"call","id":"' + $turn + '","call":2,"tool":"note.save","data":"{\"text\":\"' + $sentinel + '\"}","why":"x"}')
    Wait-Until { (Auto).ask -ne 'none' } 3000 'her note did not ask'
}
function Box-Type([string]$t) {
    $r = Send ('{"type":"cmd","name":"chat-type","args":{"text64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($t)) + '"}}')
    if (-not $r.ok) { throw "chat-type: $($r.error)" }
}
function Box-ChatText {
    $js = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("JSON.stringify(document.body.innerText)"))
    $r = Send ('{"type":"cmd","name":"surface-eval","args":{"surface":"chat","script64":"' + $js + '"}}')
    if (-not $r.ok) { throw "surface-eval: $($r.error)" }
    $h = @{}; foreach ($pair in ($r.error -split ' ')) { $k, $v = $pair -split '=', 2; $h[$k] = $v }
    ([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($h.result64)) | ConvertFrom-Json) | ConvertFrom-Json
}
function Box-EngineLog { Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw -Encoding UTF8 }

function Stage-MindAutonomy {
    Stop-Engine
    $kept = Settings-Json
    $script:notesFile = Join-Path $env:APPDATA 'Sahar\notes.json'
    $notesKept = if (Test-Path $notesFile) { Get-Content $notesFile -Raw } else { $null }
    Write-Settings '{ "helloDone": true }'
    Start-Engine
    Pose-Body ([int]($Work.Width * 0.3)) ([int]($Work.Height * 0.35)) | Out-Null

    Step 'mind (autonomy): her brain''s engine side stays light (turns, calls, the log, nothing drawn: < 3.5 MB over rest)' {
        Start-Sleep -Seconds 20
        $rest = (State).workingSetBytes
        Kva 'mind-test-fake' '{"on":"true"}' | Out-Null
        for ($k = 0; $k -lt 5; $k++) {
            Kva 'mind-test-initiative' '{"force":"true"}' | Out-Null
            $id = Last-Turn 'initiative'
            Mind-Line ('{"v":1,"t":"call","id":"' + $id + '","call":1,"tool":"prayer.next","data":"{}","why":"x"}')
            Mind-Line ('{"v":1,"t":"call","id":"' + $id + '","call":2,"tool":"timer.cancel","data":"{}","why":"x"}')
            Mind-Line ('{"v":1,"t":"say","id":"' + $id + '","text":"","final":true}')
            Mind-Log 'all' | Out-Null
            Write-Host ("    after turn {0}: {1:N1} MB" -f ($k + 1), ((State).workingSetBytes / 1MB))
        }
        Start-Sleep -Seconds 3
        $after = (State).workingSetBytes
        Write-Host ("    engine working set: {0:N1} MB at rest, {1:N1} MB after five turns (+{2:N1} MB)" -f ($rest / 1MB), ($after / 1MB), (($after - $rest) / 1MB))
        # 0.27 ruling (ledger): 3 MB → 3.5 MB. main 0.26.0 (run 46516343449) measured +2.9 MB with the same ~0.2 MB/turn shape
        # (a ~1.8 MB first-turn step, then ~0.2 MB a turn); 0.27 measured +3.0 MB — the check sat on its edge, not a 0.27 regression.
        if ($after - $rest -gt 3.5MB) { throw "the autonomy side costs the engine $((($after - $rest) / 1MB)) MB" }
        Kva 'mind-test-fake' '{"on":"false"}' | Out-Null
    }

    Step 'mind (autonomy): the tools are her real abilities, and no Claude-permission tool exists' {
        $a = Auto
        $tools = $a.tools -split ','
        foreach ($t in 'timer.start', 'timer.cancel', 'reminder.set', 'note.save', 'hush.on', 'sleep.hide', 'game.start', 'move.play', 'prayer.next', 'music.control', 'settings.set', 'memory.remember', 'goal.add') {
            if ($tools -notcontains $t) { throw "not announced: $t ($($a.tools))" }
        }
        # 0.23 Mark I-a: her hands are announced (file.find / file.open / note.file are approved); no delete tool ever.
        foreach ($t in 'app.open', 'web.search', 'file.find', 'file.open', 'system.volume', 'app.close', 'system.lock') {
            if ($tools -notcontains $t) { throw "hand not announced: $t ($($a.tools))" }
        }
        if ($a.tools -match 'allow|permission|approve|deny|send|install|delete|remove|erase|trash') { throw "a tool that must not exist: $($a.tools)" }
    }

    Step 'mind (autonomy): the fast path runs at once without her brain, logged with undo' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 2000 'card open' | Out-Null
        Chat-Line 'مؤقت ٥'
        if ((Kv 'debug-timer').running -ne 'true') { throw 'no timer' }
        Start-Sleep -Milliseconds 300
        $log = Mind-Log
        $e = @($log.entries | Where-Object tool -eq 'timer.start')[0]
        if (-not $e) { throw "no timer line in the log: $($log | ConvertTo-Json -Compress -Depth 4)" }
        if ($e.source -ne 'user' -or -not $e.undo) { throw "line: $($e | ConvertTo-Json -Compress)" }
        if ($e.summary -ne 'شغّلت مؤقت 5 دقيقة') { throw "summary: $($e.summary)" }
        $r = Kva 'mind-undo' ('{"id":"' + $e.id + '"}')
        if ($r.ok -ne 'true') { throw 'undo refused' }
        if ((Kv 'debug-timer').running -ne 'false') { throw 'undo left the timer running' }
        $again = Kva 'mind-undo' ('{"id":"' + $e.id + '"}')
        if ($again.ok -ne 'false') { throw 'a second undo ran' }
        if ((Kv 'debug-autonomy').chatTurn -ne '-') { throw 'the fast path started a turn' }
    }

    Step 'mind (autonomy): a free line goes to her brain; the header thinks, then streams' {
        $f = Kva 'mind-test-fake' '{"on":"true","askSeconds":"8"}'
        if ($f.fake -ne 'true') { throw 'no fake Mind' }
        Chat-Line 'ركّزني شي ربع ساعة SENTINEL-TYPED'
        $script:c1 = Last-Turn
        $m = Menu
        if ((Text64 $m.line64) -ne 'عم فكّر…') { throw "header: $(Text64 $m.line64)" }
        Start-Sleep -Milliseconds 400
        Card-Shot 'app-header-thinking'
        Mind-Line ('{"v":1,"t":"partial","id":"' + $script:c1 + '","text":"يلا نركّز!"}')
        if ((Text64 (Menu).line64) -ne 'يلا نركّز!') { throw "streamed: $(Text64 (Menu).line64)" }
    }

    Step 'mind (autonomy): calls run her real abilities (timer, hush, note, game) and are logged' {
        Mind-Line ('{"v":1,"t":"call","id":"' + $script:c1 + '","call":1,"tool":"timer.start","data":"{\"minutes\":15}","why":"x"}')
        Start-Sleep -Milliseconds 300
        $t = Kv 'debug-timer'
        if ($t.running -ne 'true' -or [int]$t.remaining -lt 880) { throw "timer: $($t.running) $($t.remaining)" }
        if ((Mind-Sent) -notmatch "tool-result:$($script:c1)::1:ok") { throw "sent: $(Mind-Sent)" }
        Mind-Line ('{"v":1,"t":"call","id":"' + $script:c1 + '","call":2,"tool":"hush.on","data":"{\"minutes\":30}","why":"x"}')
        Start-Sleep -Milliseconds 300
        if ((Auto).hush -ne 'true') { throw 'no hush' }
        Mind-Line ('{"v":1,"t":"call","id":"' + $script:c1 + '","call":3,"tool":"note.save","data":"{\"text\":\"SENTINEL-NOTE\"}","why":"x"}')
        Start-Sleep -Milliseconds 300
        if (-not ((Notes-Text) -match 'SENTINEL-NOTE')) { throw 'the note was not saved' }
        Mind-Line ('{"v":1,"t":"say","id":"' + $script:c1 + '","text":"شغّلت مؤقت ربع ساعة وسكتّ","final":true}')
        Start-Sleep -Milliseconds 300
        $log = Mind-Log
        foreach ($t in 'timer.start', 'hush.on', 'note.save') {
            if (-not ($log.entries | Where-Object { $_.tool -eq $t -and $_.outcome -eq 'done' })) { throw "no $t line" }
        }
        $q = @($log.entries | Where-Object tool -eq 'note.save')[0]
        if ($q.why -notmatch 'ركّزني') { throw "his words are not with his line: $($q.why)" }
        # a game: the card closes and the game runs
        Chat-Line 'بدي العب'
        $script:c2 = Last-Turn
        Mind-Line ('{"v":1,"t":"call","id":"' + $script:c2 + '","call":1,"tool":"game.start","data":"{\"game\":\"stars\"}","why":"x"}')
        Start-Sleep -Milliseconds 500
        if ((Auto).game -ne 'true') { throw 'no game' }
        Send '{"type":"cmd","name":"game-stop"}' | Out-Null
        Start-Sleep -Milliseconds 800
    }

    Step 'mind (autonomy): 0.15.0 — the game closed the card, yet her reply goes on in her bubble, short' {
        if ((Menu).open -ne 'false') { throw 'the game left the card open' }
        if ((Mind-Sent) -match "cancel:$($script:c2)") { throw "the closed card cancelled her reply: $(Mind-Sent)" }
        # review I2: a turn that acted never streams into the bubble (no long text swapped for the short line)
        Mind-Line ('{"v":1,"t":"partial","id":"' + $script:c2 + '","text":"يلا"}')
        Start-Sleep -Milliseconds 300
        $c = Kv 'debug-comment'
        if ($c.showing -eq 'true' -and (Text64 $c.text64) -eq 'يلا') { throw 'an acting turn streamed into her bubble' }
        Mind-Line ('{"v":1,"t":"say","id":"' + $script:c2 + '","text":"يلا! رح نلعب لقط النجوم هلق وما رح خليك تربح أبداً، جهّز حالك لأني سريعة كتير اليوم","final":true}')
        Start-Sleep -Milliseconds 300
        $c = Kv 'debug-comment'
        if ($c.showing -ne 'true' -or (Text64 $c.text64) -ne 'بلّشنا لقط النجوم') { throw "her bubble after the card closed: $($c.showing) $(Text64 $c.text64)" }
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw -Encoding UTF8
        if ($log -notmatch 'mind: said \(\d+ chars, bubble, card closed, confirmation\)') { throw 'the log does not say where her reply went' }
    }

    Step 'mind (autonomy): review I2 — words only, card closed: short words stream; once he clicks it away the turn stays away' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 2000 'card open' | Out-Null
        Chat-Line 'احكيلي شي'
        $c3 = Last-Turn
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Wait-Menu 'false' 2000 'card closed' | Out-Null
        Mind-Line ('{"v":1,"t":"partial","id":"' + $c3 + '","text":"مرة"}')
        Start-Sleep -Milliseconds 300
        $c = Kv 'debug-comment'
        if ($c.showing -ne 'true' -or (Text64 $c.text64) -ne 'مرة') { throw "streamed: $($c.showing) $(Text64 $c.text64)" }
        $b = Body-Centre
        [Mouse]::Click($b[0], $b[1], $false)   # a click on her: the bubble goes
        Start-Sleep -Milliseconds 400
        Mind-Line ('{"v":1,"t":"partial","id":"' + $c3 + '","text":"مرة كان"}')
        Mind-Line ('{"v":1,"t":"say","id":"' + $c3 + '","text":"مرة كان في قطة","final":true}')
        Start-Sleep -Milliseconds 300
        if ((Kv 'debug-comment').showing -eq 'true') { throw "the bubble came back after he clicked it away: $(Text64 (Kv 'debug-comment').text64)" }
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw -Encoding UTF8
        if ($log -notmatch 'he clicked it away') { throw 'the log does not say the bubble was dismissed' }
    }

    Step 'mind (autonomy): a B call asks in the header; «لا» changes nothing' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 2000 'card open' | Out-Null
        Chat-Line 'احكيلي شي تاني'   # 0.27: he did not ask for it, she guessed: she asks
        $id = ([regex]::Matches((Mind-Sent), 'turn:(c\d+):chat') | Select-Object -Last 1).Groups[1].Value
        Mind-Line ('{"v":1,"t":"call","id":"' + $id + '","call":1,"tool":"settings.set","data":"{\"key\":\"weatherEnabled\",\"value\":true}","why":"x"}')
        $a = Auto
        if ($a.ask -ne 'header' -or (Text64 $a.ask64) -ne 'شغّل الطقس؟') { throw "ask: $($a.ask) $(Text64 $a.ask64)" }
        $m = Menu
        if ((Text64 $m.line64) -ne 'شغّل الطقس؟') { throw "header: $(Text64 $m.line64)" }
        if (-not ($m.buttons | Where-Object id -eq 'ask-yes') -or -not ($m.buttons | Where-Object id -eq 'ask-no')) { throw "buttons: $(Ids $m)" }
        if ($m.focus -ne 'ask-no') { throw "focus: $($m.focus)" }
        Press 'ask-yes'   # at once (a typed "1" or a stray Enter): the guard keeps the question
        if ((Auto).ask -ne 'header') { throw 'an answer within the guard was taken' }
        Start-Sleep -Milliseconds 400
        Card-Shot 'app-header-ask'
        Start-Sleep -Milliseconds 500
        Press 'ask-no'
        Start-Sleep -Milliseconds 300
        if ((Auto).ask -ne 'none') { throw 'the question stayed' }
        if ((Mind-Sent) -notmatch "tool-result:${id}::1:no:asked-no") { throw "sent: $(Mind-Sent)" }
        if ((Setting 'weatherEnabled') -eq $true) { throw 'the weather was switched on' }
        $e = @((Mind-Log).entries | Where-Object outcome -eq 'asked-no')[0]
        if (-not $e -or $e.summary -ne 'سألتك: شغّل الطقس؟') { throw "log: $($e | ConvertTo-Json -Compress)" }
        # «إي» runs a B change that still asks (his window titles)
        Mind-Line ('{"v":1,"t":"call","id":"' + $id + '","call":5,"tool":"settings.set","data":"{\"key\":\"awarenessEnabled\",\"value\":true}","why":"x"}')
        if ((Auto).ask -ne 'header') { throw 'no second question' }
        Start-Sleep -Milliseconds 900
        Press 'ask-yes'
        Start-Sleep -Milliseconds 300
        if ((Mind-Sent) -notmatch "tool-result:${id}::5:ok") { throw "sent: $(Mind-Sent)" }
        # 0.27: the language he asked for is done at once, no question
        Mind-Line ('{"v":1,"t":"call","id":"' + $id + '","call":2,"tool":"settings.set","data":"{\"key\":\"language\",\"value\":\"arabic\"}","why":"x"}')
        if ((Auto).ask -ne 'none') { throw 'she asked about a setting he asked for' }
        Start-Sleep -Milliseconds 300
        if ((Mind-Sent) -notmatch "tool-result:${id}::2:ok") { throw "sent: $(Mind-Sent)" }
        Wait-Settings '"language"\s*:\s*"arabic"' 3000 'language arabic'
        # her timer and her hush end (his line asked): the next steps start calm
        Mind-Line ('{"v":1,"t":"call","id":"' + $id + '","call":3,"tool":"timer.cancel","data":"{}","why":"x"}')
        Mind-Line ('{"v":1,"t":"call","id":"' + $id + '","call":4,"tool":"hush.off","data":"{}","why":"x"}')
        Start-Sleep -Milliseconds 300
        if ((Auto).timer -ne 'false' -or (Auto).hush -ne 'false') { throw "timer/hush still on: $((Auto).timer) $((Auto).hush)" }
        Mind-Line ('{"v":1,"t":"say","id":"' + $id + '","text":"تمام","final":true}')
    }

    Step 'mind (autonomy): his own line replaces his timer at once; undo gives it back' {
        Chat-Line 'مؤقت ٥'
        # 2ج spec §5.3: with a brain there, «مؤقت ٥» is her brain's to run (the stage plays it): his line, her timer.start.
        $id0 = Last-Turn
        Mind-Line ('{"v":1,"t":"call","id":"' + $id0 + '","call":1,"tool":"timer.start","data":"{\"minutes\":5}","why":"x"}')
        Start-Sleep -Milliseconds 300
        if ((Kv 'debug-timer').running -ne 'true') { throw 'no timer of his' }
        Mind-Line ('{"v":1,"t":"say","id":"' + $id0 + '","text":"","final":true}')
        Chat-Line 'خلّيه ربع ساعة'
        $id = Last-Turn
        Mind-Line ('{"v":1,"t":"call","id":"' + $id + '","call":1,"tool":"timer.start","data":"{\"minutes\":15}","why":"x"}')
        Start-Sleep -Milliseconds 300
        if ((Auto).ask -ne 'none') { throw 'she asked about what he asked for' }
        if ([int](Kv 'debug-timer').remaining -lt 880) { throw 'her timer did not start on his line' }
        $e = @((Mind-Log).entries | Where-Object { $_.tool -eq 'timer.start' -and $_.outcome -eq 'done' })[0]
        if (-not $e.undo) { throw 'no undo for her timer' }
        if ((Kva 'mind-undo' ('{"id":"' + $e.id + '"}')).ok -ne 'true') { throw 'undo refused' }
        $left = [int](Kv 'debug-timer').remaining
        if ($left -gt 300 -or $left -lt 200) { throw "his timer was not given back: $left s" }
        Send '{"type":"cmd","name":"menu-press","args":{"id":"timer"}}' | Out-Null
        Send '{"type":"cmd","name":"menu-press","args":{"id":"timer-cancel"}}' | Out-Null
        Mind-Line ('{"v":1,"t":"say","id":"' + $id + '","text":"","final":true}')
        if ((Kv 'debug-timer').running -ne 'false') { throw 'his timer is still running' }
    }

    Step 'mind (autonomy): with the card closed the bubble asks; no answer is «لا»' {
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Wait-Menu 'false' 2000 'card closed' | Out-Null
        $g = Kva 'mind-test-initiative' '{"force":"true"}'
        $id = ([regex]::Matches((Mind-Sent), 'turn:(i\d+):initiative') | Select-Object -Last 1).Groups[1].Value
        if (-not $id) { throw "no initiative turn ($($g.gate)): $(Mind-Sent)" }
        Mind-Line ('{"v":1,"t":"call","id":"' + $id + '","call":1,"tool":"settings.set","data":"{\"key\":\"awarenessEnabled\",\"value\":false}","why":"x"}')
        if ((Auto).ask -ne 'bubble') { throw "ask: $((Auto).ask)" }
        $l = Kv 'debug-list'
        if ($l.open -ne 'true') { throw 'no bubble' }
        Start-Sleep -Milliseconds 9000   # the stage's 8 s instead of 2 min
        if ((Auto).ask -ne 'none') { throw 'still asking' }
        if ((Mind-Sent) -notmatch "tool-result:${id}::1:no:asked-no") { throw "sent: $(Mind-Sent)" }
        if ((Setting 'awarenessEnabled') -eq $false) { throw 'awareness was switched off' }
        Mind-Line ('{"v":1,"t":"say","id":"' + $id + '","text":"","final":true}')
    }

    Step '0.31 «استقلاليتي»: his level is hers at once (asks, refuses, alone); what she decided alone is there, not in «شو عملت اليوم»' {
        function Her-Note([string]$level, [int]$seg) {
            Start-SettingsApp | Out-Null
            SNav 'freedom'
            Wait-Until { (SText 'h1') -eq 'استقلاليتي' } 5000 'the page title'
            SClick "#trust-notes-$seg"
            Wait-Settings ('"mindTrustNotes"\s*:\s*"' + $level + '"') 3000 "notes: $level"
            Stop-SettingsApp
            Send '{"type":"cmd","name":"menu-close"}' | Out-Null
            Wait-Menu 'false' 2000 'card closed' | Out-Null
            $g = Kva 'mind-test-initiative' '{"force":"true"}'
            $id = Last-Turn 'initiative'
            Mind-Line ('{"v":1,"t":"call","id":"' + $id + '","call":1,"tool":"note.save","data":"{\"text\":\"SENTINEL-FREE-' + $level + '\"}","why":"x"}')
            Start-Sleep -Milliseconds 300
            Write-Host "    ${level}: gate=$($g.gate) ask=$((Auto).ask)"
            $id
        }
        $id = Her-Note 'ask' 1
        if ((Auto).ask -ne 'bubble') { throw "on «بسألك» she did not ask: $((Auto).ask) $((Auto).gate)" }
        Start-Sleep -Milliseconds 9000
        if ((Mind-Sent) -notmatch "tool-result:${id}::1:no:asked-no") { throw "sent: $(Mind-Sent)" }
        Mind-Line ('{"v":1,"t":"call","id":"' + $id + '","call":2,"tool":"note.save","data":"{\"text\":\"SENTINEL-FREE-again\"}","why":"x"}')   # after his «لا»: not asked again for an hour
        Wait-Until { (Mind-Sent) -match "tool-result:${id}::2:no:refused" } 3000 'no second question within the hour'
        Mind-Line ('{"v":1,"t":"say","id":"' + $id + '","text":"","final":true}')
        $id = Her-Note 'no' 2
        if ((Auto).ask -ne 'none' -or (Mind-Sent) -notmatch "tool-result:${id}::1:no:refused") { throw "on «لا»: $((Auto).ask) $(Mind-Sent)" }
        Mind-Line ('{"v":1,"t":"say","id":"' + $id + '","text":"","final":true}')
        if ((Notes-Text) -match 'SENTINEL-FREE') { throw 'a note was saved without his yes' }
        $id = Her-Note 'alone' 0
        if ((Mind-Sent) -notmatch "tool-result:${id}::1:ok") { throw "on «لحالي»: $((Auto).gate) $(Mind-Sent)" }
        Mind-Line ('{"v":1,"t":"say","id":"' + $id + '","text":"حفظتلك ملاحظة صغيرة","final":true}')
        Wait-Until { (Mind-Log 'own').entries | Where-Object { $_.tool -eq 'own.line' -and $_.summary -match 'حفظتلك ملاحظة' -and $_.why } } 3000 'her line in what she decided'
        if ((Mind-Log 'all').entries | Where-Object { $_.tool -like 'own.*' }) { throw 'her own words are in «شو عملت اليوم»' }
        Start-SettingsApp | Out-Null
        SNav 'freedom'
        Wait-Until { (SText '#own-log') -match 'حفظتلك ملاحظة' } 5000 'her line on the page'
        if ((Js "document.querySelectorAll('#trust-time, #trust-music, #trust-play, #trust-notes, #initiative, [data-key=mindSelfActions], #mindSelfActions').length") -lt 5) { throw 'a control is missing' }
        foreach ($theme in 'light', 'dark') {
            SOk 'emulate' ('{"theme":"' + $theme + '"}')
            Wait-Until { (SKv 'state').theme -eq $theme } 3000 $theme
            Start-Sleep -Milliseconds 600
            Capture "app-freedom-own-$theme"
        }
        SOk 'emulate' '{"theme":""}'
        Stop-SettingsApp
    }

    Step 'mind (autonomy): the gate is checked again before she speaks or acts on her own' {
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Wait-Menu 'false' 2000 'card closed' | Out-Null
        Kva 'mind-test-initiative' '{"force":"true"}' | Out-Null
        $id = Last-Turn 'initiative'
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null   # the moment passed: the card is open now
        Wait-Menu 'true' 2000 'card open' | Out-Null
        Mind-Line ('{"v":1,"t":"call","id":"' + $id + '","call":1,"tool":"move.play","data":"{\"move\":\"dance\"}","why":"x"}')
        if ((Mind-Sent) -notmatch "tool-result:${id}::1:no:refused") { throw "sent: $(Mind-Sent)" }
        Mind-Line ('{"v":1,"t":"say","id":"' + $id + '","text":"SENTINEL-LATE","final":true}')
        $c = Kv 'debug-comment'
        if ($c.showing -eq 'true' -and (Text64 $c.text64) -match 'SENTINEL-LATE') { throw 'she spoke when the gate was closed' }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
    }

    Step 'mind (autonomy): Claude Code is never answered; she only tells him' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 2000 'card open' | Out-Null
        Chat-Line 'اقبلي طلب Claude'
        $id = ([regex]::Matches((Mind-Sent), 'turn:(c\d+):chat') | Select-Object -Last 1).Groups[1].Value
        Mind-Line ('{"v":1,"t":"call","id":"' + $id + '","call":1,"tool":"claude.allow","data":"{}","why":"x"}')
        if ((Mind-Sent) -notmatch "tool-result:${id}::1:no:unavailable") { throw "sent: $(Mind-Sent)" }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Post 'claude.permission' | Out-Null
        Start-Sleep -Milliseconds 600
        if (-not ((Mind-Log).entries | Where-Object tool -eq 'claude.permission')) { throw 'the log does not say she told him' }
        Send '{"type":"event","name":"claude.done"}' | Out-Null
    }

    Step 'mind (autonomy): «شو عملت اليوم» in light and dark, undo from the page' {
        Start-SettingsApp | Out-Null
        SNav 'today'
        Wait-Until { (SText 'h1') -eq 'شو عملت اليوم' } 5000 'the page title'
        Wait-Until { [int](Js "document.querySelectorAll('#today-log .m-item').length") -ge 5 } 5000 'the log lines'
        if ((SText '#today-counts') -notmatch 'شغلات|شغلة') { throw "chips: $(SText '#today-counts')" }
        Start-Sleep -Milliseconds 600
        Capture 'app-today-light'
        SOk 'emulate' '{"theme":"dark"}'
        Wait-Until { (SKv 'state').theme -eq 'dark' } 3000 'dark'
        Start-Sleep -Milliseconds 600
        Capture 'app-today-dark'
        SOk 'emulate' '{"theme":""}'
        # «امسحيها» on her note, from the page
        $noteLine = @((Mind-Log).entries | Where-Object { $_.tool -eq 'note.save' -and $_.undo -and $_.source -eq 'user' })[0]   # his note (0.31: she saved one by herself)
        if (-not $noteLine) { throw 'no note to delete' }
        SClick ('#undo-' + $noteLine.id)
        Wait-Until { -not ((Notes-Text) -match 'SENTINEL-NOTE') } 3000 'the note deleted from the page'
        SClick ('#fb-up-' + $noteLine.id)
        Wait-Until { (@((Mind-Log).entries | Where-Object id -eq $noteLine.id)[0]).feedback -eq 1 } 3000 'the thumbs-up kept'
        SClick '#today-days-1'
        Wait-Until { (SText '#today-log') -match 'لسا ما عملت شي هون' } 5000 'yesterday is not empty'
        Stop-SettingsApp
    }

    Step 'mind (autonomy): a chat-window turn — the card never thinks for it; replaced or failed, «عم تكتب…» ends (review I3)' {
        function Chat-Type([string]$t) {
            $r = Send ('{"type":"cmd","name":"chat-type","args":{"text64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($t)) + '"}}')
            if (-not $r.ok) { throw "chat-type: $($r.error)" }
        }
        Kva 'mind-test-fake' '{"on":"true"}' | Out-Null
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Send '{"type":"cmd","name":"chat-open","args":{"fresh":"true"}}' | Out-Null
        Wait-Surface 'chat' | Out-Null
        Chat-Type 'احكيلي شي حلو'
        Wait-Until { (Auto).windowTurn -ne '-' } 3000 'no chat-window turn'
        if ((Auto).thinking -ne 'false') { throw 'the card shows «عم فكّر…» for a chat-window turn' }
        if ((Kv 'debug-chat').typing -ne 'true') { throw 'the chat does not show «عم تكتب…»' }
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 2000 'card open' | Out-Null
        Chat-Line 'شي تاني من الكرت'
        $a = Auto
        if ($a.windowTurn -ne '-') { throw "the window turn the card replaced stayed: $($a.windowTurn)" }
        if ((Kv 'debug-chat').typing -ne 'false') { throw '«عم تكتب…» stayed after the card replaced its turn' }
        Mind-Line ('{"v":1,"t":"say","id":"' + (Last-Turn) + '","text":"تمام","final":true}')
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Chat-Type 'سؤال تاني'
        Wait-Until { (Auto).windowTurn -ne '-' } 3000 'no second chat-window turn'
        $w = (Auto).windowTurn
        Mind-Line ('{"v":1,"t":"error","id":"' + $w + '","error":"busy"}')
        Start-Sleep -Milliseconds 300
        $a = Auto
        if ($a.chatTurn -ne '-' -or $a.windowTurn -ne '-') { throw "a failed window turn stayed: chat=$($a.chatTurn) window=$($a.windowTurn)" }
        if ((Kv 'debug-chat').typing -ne 'false') { throw '«عم تكتب…» stayed after the turn failed' }
        Send '{"type":"cmd","name":"chat-close"}' | Out-Null
        Kva 'mind-test-fake' '{"on":"false"}' | Out-Null
    }

    # ---- 2ب «الصندوق» (spec §9): a waiting question outlives its card and her restart; one yes runs it once ----
    # A request is told apart by its id; the box's question carries the note's words (clipped to 60 with «…»).
    Set-Clipboard -Value 'هاد نص منسوخ للتجربة'

    Step '2ب الصندوق: his waiting question goes to the box when the card''s time ends, and is still there after her restart' {
        Kva 'mind-test-fake' '{"on":"true","askSeconds":"5"}' | Out-Null
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 2000 'card open' | Out-Null
        $before = Box-Ids
        Chat-Line 'شو منسوخ عندي؟ احفظيلي ياه'
        $id = Last-Turn
        Box-Ask $id 'SENTINEL-BOX-ONE'
        if ((Auto).ask -ne 'header') { throw "ask: $((Auto).ask)" }
        if ((Box-EngineLog) -notmatch 'approval: ask kind=wait') { throw 'her question was not a waiting one' }
        if (@(Box-New $before).Count) { throw 'the box offered a question that is still on its card' }
        Wait-Until { (Auto).ask -eq 'none' } 10000 'the card did not time out'
        Wait-Until { (Mind-Sent) -match "tool-result:${id}::2:no:in-box" } 3000 "her brain was not told «بالصندوق»: $(Mind-Sent)"
        Mind-Line ('{"v":1,"t":"say","id":"' + $id + '","text":"حطّيتها بالصندوق","final":true}')
        $p = @(Box-New $before)
        if ($p.Count -ne 1 -or $p[0].tool -ne 'note.save' -or -not $p[0].token -or -not $p[0].expiresAt) { throw "the box: $($p | ConvertTo-Json -Compress)" }
        if ($p[0].question -notmatch 'SENTINEL-BOX-ONE') { throw "the box does not say which note: $($p[0].question)" }
        $hours = ([datetime]$p[0].expiresAt - [datetime]$p[0].askedAt).TotalHours   # pwsh may have read them as dates already
        if ([math]::Abs($hours - 24) -gt 0.1) { throw "it waits $hours h, not 24" }
        $script:boxA = $p[0].id
        if ((Box-Notes 'SENTINEL-BOX-ONE') -ne 0) { throw 'the note was saved without his yes' }
        Stop-Engine
        Start-Engine
        Pose-Body ([int]($Work.Width * 0.3)) ([int]($Work.Height * 0.35)) | Out-Null
        if ((Box-Ids) -notcontains $script:boxA) { throw "not waiting after her restart: $((Box-List) | ConvertTo-Json -Compress -Depth 4)" }
        if ((Box-Notes 'SENTINEL-BOX-ONE') -ne 0) { throw 'her restart saved the note' }
    }

    Step '2ب الصندوق: a waiting question whose turn ends goes to the box at once, and her short line says so (chat window)' {
        Kva 'mind-test-fake' '{"on":"true","askSeconds":"5"}' | Out-Null
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Send '{"type":"cmd","name":"chat-open","args":{"fresh":"true"}}' | Out-Null
        Wait-Surface 'chat' | Out-Null
        $before = Box-Ids
        Box-Type 'شو منسوخ عندي؟ احفظيلي ياه'
        Wait-Until { (Auto).windowTurn -ne '-' } 3000 'no chat-window turn'
        $w = (Auto).windowTurn
        Box-Ask $w 'SENTINEL-BOX-TWO'
        if ((Auto).ask -ne 'chat') { throw "ask: $((Auto).ask)" }
        Box-Type 'احكيلي عن القمر'   # his new line ends that turn before the question's time
        Wait-Until { @(Box-New $before).Count -eq 1 } 3000 'the question did not go to the box at once'
        $script:boxB = @(Box-New $before)[0].id
        # her short line says «بالصندوق», and the question's receipt says it waits there (never «ما سمحتلها»)
        Wait-Until { (Box-Count (Box-ChatText) 'بالصندوق') - (Box-Count (Box-ChatText) 'بالصندوق، ناطرة') -ge 1 } 5000 "her short line is not in the chat: $(Box-ChatText)"
        Wait-Until { (Box-Count (Box-ChatText) 'بالصندوق، ناطرة') -eq 1 } 5000 "the receipt of the question whose turn ended: $(Box-ChatText)"
        if ((Box-ChatText) -match 'ما سمحتلها') { throw "the chat marks the question that went to the box «ما سمحتلها»: $(Box-ChatText)" }
        Wait-Until { (Auto).windowTurn -notin '-', $w } 3000 'his new line started no turn'
        Mind-Line ('{"v":1,"t":"say","id":"' + (Auto).windowTurn + '","text":"تمام","final":true}')
        # a waiting question that times out in the chat window: its receipt says it waits in the box
        $before = Box-Ids
        Box-Type 'شو منسوخ عندي؟ احفظيلي ياه كمان'
        Wait-Until { (Auto).windowTurn -ne '-' } 3000 'no second chat-window turn'
        $w = (Auto).windowTurn
        Box-Ask $w 'SENTINEL-BOX-THREE'
        Wait-Until { (Auto).ask -eq 'none' } 10000 'the chat question did not time out'
        Wait-Until { (Mind-Sent) -match "tool-result:${w}::2:no:in-box" } 3000 "her brain was not told «بالصندوق»: $(Mind-Sent)"
        Mind-Line ('{"v":1,"t":"say","id":"' + $w + '","text":"حطّيتها بالصندوق","final":true}')
        Wait-Until { (Box-Count (Box-ChatText) 'بالصندوق، ناطرة') -eq 2 } 5000 "the receipt of the question that timed out: $(Box-ChatText)"
        if ((Box-ChatText) -match 'ما جاوبت، فما عملت شي') { throw "the chat marks the question in the box «ما جاوبت، فما عملت شي»: $(Box-ChatText)" }
        $p = @(Box-New $before)
        if ($p.Count -ne 1) { throw 'the timed-out chat question is not in the box' }
        $script:boxC = $p[0].id
        Send '{"type":"cmd","name":"chat-close"}' | Out-Null
    }

    Step '2ب الصندوق: one-time tokens — B with A''s token, a token from before the latest list, the same token twice: all refused' {
        $l = Box-List
        $tA = "$(@($l.pending | Where-Object id -eq $script:boxA)[0].token)"
        $tB = "$(@($l.pending | Where-Object id -eq $script:boxB)[0].token)"
        if (-not $tA -or -not $tB -or $tA -eq $tB) { throw "tokens: '$tA' '$tB'" }
        $r = Box-Answer $script:boxB 'true' $tA
        if ($r.ok -ne 'false' -or $r.why -ne 'token') { throw "B with A's token: ok=$($r.ok) why=$($r.why)" }
        $old = Box-Token $script:boxA
        Box-List | Out-Null   # a newer list: every earlier token is gone
        $r = Box-Answer $script:boxA 'true' $old
        if ($r.ok -ne 'false' -or $r.why -ne 'token') { throw "a token from before the latest list: ok=$($r.ok) why=$($r.why)" }
        if ((Box-Notes 'SENTINEL-BOX-ONE') -ne 0 -or (Box-Notes 'SENTINEL-BOX-TWO') -ne 0) { throw 'a refused answer saved a note' }
        $ids = Box-Ids
        if ($ids -notcontains $script:boxA -or $ids -notcontains $script:boxB) { throw 'a refused answer moved a request' }
    }

    Step '2ب الصندوق: his «إي» from the box runs it once; the same token again is refused; the record says done' {
        $done0 = Box-Done 'note.save' 'done'
        $tok = Box-Token $script:boxA
        $r = Box-Answer $script:boxA 'true' $tok
        $again = Box-Answer $script:boxA 'true' $tok   # back to back: a second click from the same list
        if ($r.ok -ne 'true') { throw "his yes: ok=$($r.ok) why=$($r.why)" }
        if ($again.ok -ne 'false' -or $again.why -ne 'token') { throw "the same token twice: ok=$($again.ok) why=$($again.why)" }
        Wait-Until { (Box-Notes 'SENTINEL-BOX-ONE') -ge 1 } 5000 'the note was not saved after his yes'   # it runs on her UI thread
        Start-Sleep -Milliseconds 800
        if ((Box-Notes 'SENTINEL-BOX-ONE') -ne 1) { throw "the note was saved $(Box-Notes 'SENTINEL-BOX-ONE') times" }
        if ((Box-Ids) -contains $script:boxA) { throw 'still waiting after his yes' }
        Wait-Until { (Box-Done 'note.save' 'done') -eq $done0 + 1 } 3000 'the record does not say done'
        if ((Box-EngineLog) -notmatch 'approval: yes late') { throw 'the late yes is not logged' }
    }

    Step '2ب الصندوق: a question on her card is the card''s — not offered to the box; his «إي» there runs it once' {
        Kva 'mind-test-fake' '{"on":"true","askSeconds":"30"}' | Out-Null
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 2000 'card open' | Out-Null
        $before = Box-Ids
        $done0 = Box-Done 'note.save' 'done'
        Chat-Line 'شو منسوخ عندي؟ احفظيلي ياه هلق'
        $id = Last-Turn
        Box-Ask $id 'SENTINEL-BOX-CARD'
        if (@(Box-New $before).Count) { throw 'the box offered (and tokened) a question still on her card' }
        Start-Sleep -Milliseconds 900   # past the card's guard against a stray key
        Press 'ask-yes'
        Wait-Until { (Mind-Sent) -match "tool-result:${id}::2:ok" } 5000 "his yes on the card did not run: $(Mind-Sent)"
        Start-Sleep -Milliseconds 800
        if ((Box-Notes 'SENTINEL-BOX-CARD') -ne 1) { throw "the card's yes saved $(Box-Notes 'SENTINEL-BOX-CARD') notes" }
        if ((Box-Done 'note.save' 'done') -ne $done0 + 1) { throw 'the record does not say done' }
        Mind-Line ('{"v":1,"t":"say","id":"' + $id + '","text":"حفظتها","final":true}')
    }

    Step '2ب الصندوق: a moment question, then his new line: the old card''s «إي» runs nothing; the request is dropped' {
        $dropped0 = Box-Done 'settings.set' 'dropped'
        if ((Setting 'weatherEnabled') -eq $true) {   # an earlier step may have left the weather on: off first (turning it on asks)
            $s = Settings-Json | ConvertFrom-Json
            $s | Add-Member -NotePropertyName weatherEnabled -NotePropertyValue $false -Force
            Write-Settings ($s | ConvertTo-Json -Depth 5)
            Reload-Settings | Out-Null
        }
        Chat-Line 'احكيلي شي عن النجوم'
        $id = Last-Turn
        Mind-Line ('{"v":1,"t":"call","id":"' + $id + '","call":1,"tool":"settings.set","data":"{\"key\":\"weatherEnabled\",\"value\":true}","why":"x"}')
        if ((Auto).ask -ne 'header') { throw "ask: $((Auto).ask)" }
        if ((Box-EngineLog) -notmatch 'approval: ask kind=moment') { throw 'not a moment question' }
        Chat-Line 'احكيلي عن القمر'
        Wait-Until { (Auto).ask -eq 'none' } 2000 'the dead turn''s question stayed on the card'
        Start-Sleep -Milliseconds 900
        try { Press 'ask-yes' } catch { Write-Host "    (no «إي» left on the card: $_)" }
        Start-Sleep -Milliseconds 600
        if ((Setting 'weatherEnabled') -eq $true) { throw 'a dead turn''s question ran' }
        if ((Mind-Sent) -match "tool-result:${id}::1:ok") { throw "the dead turn got a result: $(Mind-Sent)" }
        if ((Box-Done 'settings.set' 'dropped') -ne $dropped0 + 1) { throw "the record: $((Box-List).recent | ConvertTo-Json -Compress)" }
        Mind-Line ('{"v":1,"t":"say","id":"' + (Last-Turn) + '","text":"تمام","final":true}')
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
    }

    Step '2ب الصندوق: while a Claude-door turn runs the box answers nothing (why=link); after it, his «لأ» is taken' {
        $script:lkHome = Join-Path $env:TEMP ("sahar-box-" + [guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Force -Path $script:lkHome | Out-Null
        Lk-Level 'Try' ((Get-Date).ToUniversalTime().AddHours(2).ToString('o'))
        Wait-Until { Lk-PipeThere } 10000 'the door''s pipe'
        Kva 'mind-test-fake' '{"on":"true","askSeconds":"5"}' | Out-Null
        $p = $null
        try {
            # the door may hold a line a moment («عم ينحكى معي هلق», find stage): asked again, as there
            for ($k = 0; $k -lt 5 -and (Mind-Sent) -notmatch 'turn:c\d+:chat'; $k++) {
                $out = Join-Path $script:lkHome "door-$k.txt"
                $p = Lk-Calls @(@{ tool = 'sahar_chat'; args = @{ text = 'SENTINEL-BOX-LINK' } }) -Background -OutFile $out
                $until = (Get-Date).AddSeconds(8)
                while ((Get-Date) -lt $until -and (Mind-Sent) -notmatch 'turn:c\d+:chat') { Start-Sleep -Milliseconds 200 }
                if ((Mind-Sent) -notmatch 'turn:c\d+:chat') {
                    if (-not $p.HasExited) { $p.Kill() }
                    Write-Host "    the door: $((Lk-Lines $out | ForEach-Object text) -join ' / ')"
                }
            }
            if ((Mind-Sent) -notmatch 'turn:c\d+:chat') { throw "no Claude-door turn: $(Mind-Sent)" }
            $id = Last-Turn
            $refused0 = Box-Done 'note.save' 'refused'   # before the token: any later list drops it
            $r = Box-Answer $script:boxB 'false' (Box-Token $script:boxB)
            if ($r.ok -ne 'false' -or $r.why -ne 'link') { throw "under a door turn: ok=$($r.ok) why=$($r.why)" }
            Mind-Line ('{"v":1,"t":"say","id":"' + $id + '","text":"أهلين","final":true}')
            if (-not $p.WaitForExit(30000)) { throw 'the door call did not return after her line' }
            # the door turn's flag may clear a moment after the call returns: a fresh token each try
            $script:boxWhy = ''
            try { Wait-Until { $a = Box-Answer $script:boxB 'false' (Box-Token $script:boxB); $script:boxWhy = $a.why; $a.ok -eq 'true' } 5000 'his «لأ» after the door turn' }
            catch { throw "$_ (last why=$($script:boxWhy))" }
            Wait-Until { (Box-Done 'note.save' 'refused') -eq $refused0 + 1 } 3000 'his «لأ» is not in the record'
            if ((Box-Ids) -contains $script:boxB) { throw 'still waiting after his «لأ»' }
            if ((Box-Notes 'SENTINEL-BOX-TWO') -ne 0) { throw 'his «لأ» saved the note' }
        }
        finally {
            if ($p -and -not $p.HasExited) { $p.Kill() }
            Lk-Level 'Off'
        }
        # the box left empty for the stages after this one
        if ($script:boxC) { Box-Answer $script:boxC 'false' (Box-Token $script:boxC) | Out-Null }
        Kva 'mind-test-fake' '{"on":"false"}' | Out-Null
    }

    Step 'mind (autonomy): engine.log holds kinds only, never what he typed' {
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        foreach ($s in 'SENTINEL-TYPED', 'SENTINEL-NOTE', 'ركّزني', 'شغّل الطقس', 'SENTINEL-BOX', 'منسوخ عندي') { if ($log -match [regex]::Escape($s)) { throw "engine.log holds '$s'" } }
        if ($log -notmatch 'mind: call timer.start act') { throw 'the call kinds are not logged' }
    }

    Stop-Engine
    if ($kept) { Write-Settings $kept } else { Remove-Item $script:SettingsFile -ErrorAction SilentlyContinue }
    if ($null -ne $notesKept) { Set-Content -Path $notesFile -Value $notesKept -Encoding UTF8 -NoNewline } else { Remove-Item $notesFile -ErrorAction SilentlyContinue }
}
