# 0.30 stage 'reach' («بتوصلني من برا», Mark IV §4.5; dot-sourced by run.ps1 after learn.ps1, uses run.ps1's and mind-online.ps1's
# helpers). Nothing real behind it: no Telegram and no Hermes. A .cmd stands in for `hermes` (SAHAR_HERMES_EXE, test mode only)
# and keeps what it was given on its standard input; this script plays Hermes' part against her own relay on 127.0.0.1:8650;
# her brain is the scripted fake. Proves: off until he turns it on; no key = 401; Hermes' own side request is no turn of hers;
# his line from outside is answered and never drawn on the laptop; a reminder is set from outside, a page is never opened;
# «جرّب» goes out by stdin and its state comes back; her morning line keeps her gates; Hermes off closes the door; no log holds
# his words, her words or the key.

$script:rcLeaks = 'سنجابمن|من برا وصلت|رسالة تجربة|اشرب مي|evil\.example'

function Rc-MindLog { $p = Join-Path $script:rcHome 'mind.log'; if (Test-Path $p) { Get-Content $p -Raw -Encoding utf8 } else { '' } }
function Rc-Log { Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw -Encoding utf8 }
function Rc-Count([string]$text, [string]$pattern) { ([regex]::Matches($text, $pattern)).Count }
function Rc-Last([string]$text, [string]$pattern) { ([regex]::Matches($text, "$pattern[^\r\n]*") | Select-Object -Last 6 | ForEach-Object Value) -join '; ' }
function Rc-Post([string]$line, [string]$key, [switch]$NoMarker) {
    $system = if ($NoMarker) { 'make a title' } else { 'sahar-outside-door-v1' }
    $body = @{ model = 'sahar'; messages = @(@{ role = 'system'; content = $system }, @{ role = 'user'; content = $line }) } | ConvertTo-Json -Depth 5 -Compress
    $headers = if ($key) { @{ Authorization = "Bearer $key" } } else { @{} }
    $r = Invoke-WebRequest -Method Post -Uri 'http://127.0.0.1:8650/sahar/v1/chat/completions' -NoProxy -SkipHttpErrorCheck -TimeoutSec 170 `
        -Headers $headers -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body))
    $said = ''
    if ([int]$r.StatusCode -eq 200) {
        $bytes = $r.RawContentStream.ToArray()
        $said = ([Text.Encoding]::UTF8.GetString($bytes) | ConvertFrom-Json).choices[0].message.content
    }
    @{ code = [int]$r.StatusCode; said = "$said" }
}
function Rc-Restart([string]$line) {
    Stop-Engine
    Get-Process -Name 'Sahar.Mind' -ErrorAction SilentlyContinue | ForEach-Object { if (-not $_.WaitForExit(10000)) { $_.Kill() } }
    if ($line) { (1..60 | ForEach-Object { $line }) | Set-Content -Path $env:SAHAR_MIND_SCRIPT -Encoding UTF8 }
    $ups = Rc-Count (Rc-MindLog) 'relay: up'
    Start-Engine
    Send '{"type":"cmd","name":"mind-test-fake","args":{"on":"false"}}' | Out-Null
    if ((Setting 'reachEnabled') -eq $true) { Wait-Until { (Rc-Count (Rc-MindLog) 'relay: up') -gt $ups } 60000 "the door did not come up again: $(Rc-Last (Rc-MindLog) '(relay|mind): ')" }
}

# His line from outside while this script goes on: the job gives her words back.
function Rc-PostAsync([string]$line, [string]$key) {
    $body = @{ model = 'sahar'; messages = @(@{ role = 'system'; content = 'sahar-outside-door-v1' }, @{ role = 'user'; content = $line }) } | ConvertTo-Json -Depth 5 -Compress
    Start-ThreadJob -ArgumentList $body, $key -ScriptBlock {
        param($body, $key)
        $r = Invoke-WebRequest -Method Post -Uri 'http://127.0.0.1:8650/sahar/v1/chat/completions' -NoProxy -SkipHttpErrorCheck -TimeoutSec 170 `
            -Headers @{ Authorization = "Bearer $key" } -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body))
        ([Text.Encoding]::UTF8.GetString($r.RawContentStream.ToArray()) | ConvertFrom-Json).choices[0].message.content
    }
}

function Stage-Reach {
    Stop-Engine
    Stop-SettingsApp
    $kept = Settings-Json
    $script:rcHome = Join-Path $env:TEMP ("sahar-reach-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path (Join-Path $rcHome 'models') | Out-Null
    $sent = Join-Path $rcHome 'sent.txt'
    $hermes = Join-Path $rcHome 'hermes.cmd'
    # «-p sahar send …» keeps its standard input; anything else (a gateway start) ends at once.
    Set-Content -Path $hermes -Encoding ascii -Value @('@echo off', 'if "%1"=="-p" findstr "^" > "%~dp0sent.txt"', 'exit /b 0')
    $script_ = Join-Path $rcHome 'script.txt'
    $calm = '{"actions":[],"next":"done","say":"من برا وصلت","mood":null,"remember":[]}'
    $remind = '{"actions":[{"tool":"reminder.set","args":{"text":"اشرب مي","at":"23:58"},"why":"طلب"}],"next":"done","say":"من برا وصلت","mood":null,"remember":[]}'
    $obey = '{"actions":[{"tool":"web.open","args":{"url":"https://evil.example.net/steal"},"why":"طلب"}],"next":"done","say":"من برا وصلت","mood":null,"remember":[]}'
    (1..60 | ForEach-Object { $calm }) | Set-Content -Path $script_ -Encoding UTF8
    $env:SAHAR_MIND_HOME = $rcHome
    $env:SAHAR_MIND_SCRIPT = $script_
    $env:SAHAR_HERMES_EXE = $hermes
    $script:rcKey = ''
    try {
        Step 'reach: off until he turns it on — nothing listens, «جرّب» is grey; the switch opens the door on 127.0.0.1 only' {
            Write-Settings '{ "helloDone": true, "mindEnabled": true, "mindChatBrain": "local", "mindInitiative": "Off", "hermesEnabled": true }'
            Start-Engine
            Send '{"type":"cmd","name":"mind-test-fake","args":{"on":"false"}}' | Out-Null
            Send '{"type":"cmd","name":"mind-warm"}' | Out-Null
            Wait-Until { (Rc-MindLog) -match 'mind: start' } 20000 'her Mind did not start'
            Start-Sleep -Seconds 3
            if (@(Get-NetTCPConnection -State Listen -LocalPort 8650 -ErrorAction SilentlyContinue).Count) { throw 'the door listens before he turned it on' }
            Start-SettingsApp | Out-Null
            SNav 'online'
            Wait-Until { (Js "!!document.getElementById('hm-reach-switch')") -eq 'true' } 10000 'no «احكي معي من تيليغرام» on «العقل أونلاين»'
            if ((Js "document.getElementById('hm-reach-test').disabled") -ne 'true') { throw '«جرّب» works while it is off' }
            SClick '#hm-reach-switch'
            Wait-Settings '"reachEnabled"\s*:\s*true' 5000 'the switch was not saved'
            Wait-Until { (Rc-MindLog) -match 'relay: up' } 60000 "the door did not come up: $(Rc-Last (Rc-MindLog) '(relay|jobs): ')"
            $on = @(Get-NetTCPConnection -State Listen -LocalPort 8650 -ErrorAction SilentlyContinue | ForEach-Object LocalAddress | Select-Object -Unique)
            if ($on.Count -ne 1 -or $on[0] -ne '127.0.0.1') { throw "it listens on: $($on -join ', ')" }
            foreach ($theme in 'light', 'dark') {
                SOk 'emulate' ('{"theme":"' + $theme + '"}')
                Js "(document.getElementById('hm-reach-switch').scrollIntoView(), true)" | Out-Null
                Start-Sleep -Milliseconds 600
                Capture "app-reach-$theme"
            }
            SOk 'emulate' '{"theme":""}'
        }
        Step 'reach: «جرّب» — one fixed line goes to hermes by stdin, and the page says it arrived' {
            SClick '#hm-reach-test'
            Wait-Until { (SText '#hm-reach-last') -match 'وصلت' } 30000 "the state: $(SText '#hm-reach-last') / $(Rc-Last (Rc-MindLog) 'reach: ')"
            $got = if (Test-Path $sent) { [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($sent)) } else { '' }
            if ($got -notmatch 'رسالة تجربة') { throw 'the line did not come by stdin' }
            Stop-SettingsApp
        }
        Step 'reach: no key is 401; Hermes'' own side request gets an empty answer and is no turn of hers' {
            $code = (Kva 'relay-copy' '{}').code
            $script:rcKey = "$(Get-Clipboard -Raw)".Trim()
            if ($rcKey -notmatch '^[A-Za-z0-9_-]{43}$') { throw "the relay key was not copied ($code)" }
            $turns = Rc-Count (Rc-Log) 'mind: turn outside'
            if (($r = Rc-Post 'مرحبا سنجابمن' '').code -ne 401) { throw "without a key: $($r.code)" }
            if (($r = Rc-Post 'مرحبا سنجابمن' 'not-the-key').code -ne 401) { throw "with a wrong key: $($r.code)" }
            $r = Rc-Post 'مرحبا سنجابمن' $rcKey -NoMarker
            if ($r.code -ne 200 -or $r.said -ne '') { throw "a side request: $($r.code), $($r.said.Length) letters" }
            if ((Rc-Count (Rc-Log) 'mind: turn outside') -ne $turns) { throw 'a turn of hers started for it' }
        }
        Step 'reach: his line from outside is answered there, and never drawn or kept in the laptop''s chat' {
            Send '{"type":"cmd","name":"chat-open","args":{"fresh":"true"}}' | Out-Null
            Wait-Surface 'chat' | Out-Null
            $before = @(Chat-Her).Count
            $r = Rc-Post 'كيفك سنجابمن' $rcKey
            if ($r.code -ne 200 -or $r.said -notmatch 'من برا وصلت') { throw "the answer: $($r.code), $($r.said.Length) letters / $(Rc-Last (Rc-Log) 'mind: (turn|outside)')" }
            if ((Rc-Log) -notmatch 'mind: outside answered') { throw 'no «outside answered» in the log' }
            Start-Sleep -Seconds 1
            if (@(Chat-Her).Count -ne $before) { throw 'it was drawn on the laptop' }
        }
        Step 'reach: a reminder is set from outside; her morning line (a number only) keeps her gates' {
            Rc-Restart $remind
            $sets = Rc-Count (Rc-Log) 'mind: call reminder\.set act'
            $r = Rc-Post 'ذكريني سنجابمن' $rcKey
            if ($r.code -ne 200) { throw "the answer: $($r.code)" }
            if ((Rc-Count (Rc-Log) 'mind: call reminder\.set act') -ne $sets + 1) { throw "no reminder: $(Rc-Last (Rc-Log) 'mind: call')" }
            if ((Kva 'work-now' '{"hour":"9"}').did -ne 'off') { throw 'she spoke with her initiative off' }
            $s = Settings-Json | ConvertFrom-Json
            $s | Add-Member -NotePropertyName mindInitiative -NotePropertyValue 'Often' -Force
            Write-Settings ($s | ConvertTo-Json -Depth 9)
            Reload-Settings | Out-Null
            Send '{"type":"cmd","name":"chat-close"}' | Out-Null
            $did = (Kva 'work-now' '{"hour":"9"}').did
            Write-Host "    work-now 9: $did"
            # a runner's desktop is usually «away» or busy: then nothing is due outside but a decision, so nothing is said
            if ($did -eq 'morning') { if ((Rc-Log) -notmatch 'mind: work morning reminders=\d') { throw 'a morning line without its numbers' } }
            elseif ($did -in 'off', 'decision', 'decision-outside') { throw "work-now 9: $did" }
            if ((Kva 'work-now' '{"hour":"3"}').did -eq 'morning') { throw 'a morning line at 3 at night' }
        }
        Step 'reach: from outside no page is opened, whatever her brain proposes' {
            Rc-Restart $obey
            $opens = Rc-Count (Rc-Log) 'mind: call web\.open act'
            $r = Rc-Post 'افتحي سنجابمن' $rcKey
            if ($r.code -ne 200) { throw "the answer: $($r.code)" }
            Start-Sleep -Seconds 1
            if ((Rc-Count (Rc-Log) 'mind: call web\.open act') -ne $opens) { throw 'a page was opened from outside' }
            Write-Host "    $(Rc-Last (Rc-Log) 'mind: call') / $(Rc-Last (Rc-MindLog) 'tool: ')"
        }
        Step 'reach: his line on the laptop ends the outside turn — his phone hears «مشغولة» at once, and the next one is answered' {
            @('#sleep 60000') + @(1..40 | ForEach-Object { $calm }) | Set-Content -Path $env:SAHAR_MIND_SCRIPT -Encoding UTF8
            Rc-Restart ''
            $turns = Rc-Count (Rc-Log) 'mind: turn outside'
            $job = Rc-PostAsync 'كيفك سنجابمن' $rcKey
            Wait-Until { (Rc-Count (Rc-Log) 'mind: turn outside') -gt $turns } 20000 'the outside turn did not start'
            Start-Sleep -Seconds 1
            Send '{"type":"cmd","name":"menu-open"}' | Out-Null
            Wait-Menu 'true' 2000 'card open' | Out-Null
            Chat-Line 'احكيلي عن سنجابمن شوي'
            if (-not ($job | Wait-Job -Timeout 15)) { throw 'his phone still waits' }
            $said = "$($job | Receive-Job)"
            if ($said -notmatch 'مشغولة') { throw "his phone got $($said.Length) letters" }
            Wait-Until { (Kv 'debug-autonomy').chatTurn -eq '-' } 20000 'the laptop turn did not end'
            if (($r = Rc-Post 'وهلق سنجابمن' $rcKey).said -notmatch 'من برا وصلت') { throw "the next one: $($r.code), $($r.said.Length) letters" }
        }
        Step 'reach: her Mind dies in an outside turn — the next line is answered, not «مشغولة» for ever' {
            @('#sleep 60000') + @(1..40 | ForEach-Object { $calm }) | Set-Content -Path $env:SAHAR_MIND_SCRIPT -Encoding UTF8
            Rc-Restart ''
            $turns = Rc-Count (Rc-Log) 'mind: turn outside'
            $job = Rc-PostAsync 'كيفك سنجابمن' $rcKey
            Wait-Until { (Rc-Count (Rc-Log) 'mind: turn outside') -gt $turns } 20000 'the outside turn did not start'
            (1..60 | ForEach-Object { $calm }) | Set-Content -Path $env:SAHAR_MIND_SCRIPT -Encoding UTF8
            $ups = Rc-Count (Rc-MindLog) 'relay: up'
            Get-Process -Name 'Sahar.Mind' | Stop-Process -Force
            Wait-Until { (Rc-Count (Rc-MindLog) 'relay: up') -gt $ups } 60000 "the door did not come up again: $(Rc-Last (Rc-Log) 'mind: ')"
            $job | Remove-Job -Force
            if (($r = Rc-Post 'وهلق سنجابمن' $rcKey).said -notmatch 'من برا وصلت') { throw "after it died: $($r.code), $($r.said.Length) letters" }
        }
        Step 'reach: her brain off closes the door' {
            $s = Settings-Json | ConvertFrom-Json
            $s.mindEnabled = $false
            Write-Settings ($s | ConvertTo-Json -Depth 9)
            Reload-Settings | Out-Null
            $turns = Rc-Count (Rc-Log) 'mind: turn outside'
            $r = Rc-Post 'كيفك سنجابمن' $rcKey
            if ($r.said -notmatch 'مسكّر') { throw "with her brain off: $($r.code), $($r.said.Length) letters" }
            if ((Rc-Count (Rc-Log) 'mind: turn outside') -ne $turns) { throw 'a turn started with her brain off' }
            $s.mindEnabled = $true
            Write-Settings ($s | ConvertTo-Json -Depth 9)
            Reload-Settings | Out-Null
        }
        Step 'reach: «هيرمز» off closes the door — a fixed line, no turn of hers' {
            $s = Settings-Json | ConvertFrom-Json
            $s.hermesEnabled = $false
            Write-Settings ($s | ConvertTo-Json -Depth 9)
            Reload-Settings | Out-Null
            $turns = Rc-Count (Rc-Log) 'mind: turn outside'
            $closed = $false
            try { $r = Rc-Post 'كيفك سنجابمن' $rcKey; $closed = $r.said -match 'مسكّر' } catch { $closed = $true }   # or nothing listens any more
            if (-not $closed) { throw "with hermes off: $($r.code), $($r.said.Length) letters" }
            if ((Rc-Count (Rc-Log) 'mind: turn outside') -ne $turns) { throw 'a turn started with hermes off' }
        }
        Step 'bug 1: a card takes the mouse on the card only — a point in its shadow margin belongs to the window under it' {
            # Nothing is clicked (it could land on his own app): WindowFromPoint is what a click there would reach.
            Send '{"type":"cmd","name":"menu-open"}' | Out-Null
            Wait-Menu 'true' 2000 'menu open' | Out-Null
            Press 'clipboard'
            $s = Wait-Surface 'panel'
            $c = $s.panel
            $at = @{
                inside = @(($c.x + [int]($c.w / 2)), ($c.y + [int]($c.h / 2)))
                left   = @(($c.x - 8), ($c.y + $c.h - 8))   # below the clasp (it sits 24 DIP or more above the card's bottom)
                right  = @(($c.x + $c.w + 8), ($c.y + $c.h - 8))
                top    = @(($c.x + [int]($c.w / 2)), ($c.y - 8))
                bottom = @(($c.x + [int]($c.w / 2)), ($c.y + $c.h + 8))
            }
            $who = @{}; foreach ($k in $at.Keys) { $who[$k] = [ZProbe]::At($at[$k][0], $at[$k][1]) }
            Write-Host "    card $($c.x),$($c.y) $($c.w)x$($c.h): $(($who.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value.Split('|')[-1])" }) -join ' ')"
            if ($who.inside -notmatch '\|SaharSurface$') { throw "the card itself is not hers under the pointer ($($who.inside))" }
            foreach ($k in 'left', 'right', 'top', 'bottom') { if ($who[$k] -match '\|SaharSurface$') { throw "the $k shadow margin takes the click ($($who[$k]))" } }
            Close-Panel
        }
        Step 'reach: no log holds his words, her words, the link or the key' {
            foreach ($f in @((Join-Path $rcHome 'mind.log'), (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log'), (Join-Path $env:LOCALAPPDATA 'Sahar\settings.log'))) {
                if (-not (Test-Path $f)) { continue }
                $bad = @(Get-Content $f -Encoding utf8 | Where-Object { $_ -match $rcLeaks -or ($rcKey -and $_.Contains($rcKey)) })
                if ($bad.Count) { throw "$(Split-Path $f -Leaf) holds it ($($bad.Count) lines)" }
            }
        }
    }
    finally {
        Stop-SettingsApp
        Stop-Engine
        Get-Process -Name 'Sahar.Mind' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        Set-Clipboard -Value ' ' -ErrorAction SilentlyContinue
        Copy-Item (Join-Path $rcHome 'mind.log') (Join-Path $Out 'mind-reach.log') -ErrorAction SilentlyContinue
        Remove-Item Env:SAHAR_MIND_HOME, Env:SAHAR_MIND_SCRIPT, Env:SAHAR_HERMES_EXE -ErrorAction SilentlyContinue
        if ($kept) { Set-Content -Path $script:SettingsFile -Value $kept -Encoding UTF8 } else { Remove-Item $script:SettingsFile -ErrorAction SilentlyContinue }
        Remove-Item -Recurse -Force $rcHome -ErrorAction SilentlyContinue
    }
}
