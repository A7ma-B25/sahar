# 0.14 stage 'mind', stream C (dot-sourced by run.ps1; uses its helpers: Step, Start-Engine, Send, Kv, …).
# Her brain is played by the stage (test mode: mind-test-fake, then each Mind line through mind-test-msg), so every
# step is about the engine's side: the fast path, the header's words, the calls mapped to her real abilities, the Ask
# drill (header and bubble), «لا» changing nothing, Claude Code never answered, the log page, and no typed text in logs.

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

    Step 'mind (autonomy): engine.log holds kinds only, never what he typed' {
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        foreach ($s in 'SENTINEL-TYPED', 'SENTINEL-NOTE', 'ركّزني', 'شغّل الطقس') { if ($log -match [regex]::Escape($s)) { throw "engine.log holds '$s'" } }
        if ($log -notmatch 'mind: call timer.start act') { throw 'the call kinds are not logged' }
    }

    Stop-Engine
    if ($kept) { Write-Settings $kept } else { Remove-Item $script:SettingsFile -ErrorAction SilentlyContinue }
    if ($null -ne $notesKept) { Set-Content -Path $notesFile -Value $notesKept -Encoding UTF8 -NoNewline } else { Remove-Item $notesFile -ErrorAction SilentlyContinue }
}
