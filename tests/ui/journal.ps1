# 0.26 stage 'journal' («دفتري», Mark IV part 1; dot-sourced by run.ps1 after eyes.ps1, uses run.ps1's, mind-online.ps1's
# helpers). Her diary on a real Windows desktop with no real model and no real API: the scripted fake brain writes her page
# and her day review, tests/ui/fake_llm.py on 127.0.0.1 stands in for Groq. Proves: «life-now» makes her LOCAL brain write
# the page (and the review gives an idea); the diary is only in her locked box; «دفتري» shows it in light and dark with
# nothing to edit or delete; the net drops (the fake stops) — she says «النت مقطوع…» once and answers from her own brain —
# and a probe brings it back by itself when the fake answers again; no log holds her words, her idea or his line.

function Jr-Fake([string]$path, [string]$method = 'GET') {
    Invoke-RestMethod -Method $method -Uri "http://127.0.0.1:$($script:jrPort)$path" -NoProxy -TimeoutSec 5
}
# The fake counts a marker only when a request body held it; ask for the markers by name, as the other stages do
# (an empty JSON object's property collection is not a reliable count in PowerShell).
function Jr-Leaked {
    $h = (Jr-Fake '/_stats').hits
    if (-not $h) { return $null }
    $names = @('السنجابالدفتري', 'فكرةالسنجاب') | Where-Object { $h.PSObject.Properties[$_] }
    if ($names) { return ($names -join ',') } else { return $null }
}
function Jr-StartFake { Start-Process -FilePath python -ArgumentList '-I', "`"$PSScriptRoot\fake_llm.py`"", '--port', $script:jrPort -PassThru -WindowStyle Hidden }
function Jr-MindLog { $p = Join-Path $script:jrHome 'mind.log'; if (Test-Path $p) { Get-Content $p -Raw -Encoding utf8 } else { '' } }
function Jr-Log { Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw -Encoding utf8 }

function Stage-Journal {
    Stop-Engine
    $kept = Settings-Json
    $script:jrHome = Join-Path $env:TEMP ("sahar-journal-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path (Join-Path $jrHome 'models') | Out-Null
    $script:jrPort = Get-Random -Minimum 20000 -Maximum 40000
    $script:jrFake = Jr-StartFake
    # Her page (≈ 160 words, two paragraphs, a marker word no log may hold), her review (a marker idea), then chat decisions.
    $para = (1..8 | ForEach-Object { 'كان نهاري حلو وهادي، سمعنا موسيقا وحكينا شوي عن الشغل والسنجابالدفتري.' }) -join ' '
    $page = @{ entry = "$para`n`n$para" } | ConvertTo-Json -Compress
    $review = @{ summary = 'نهار هادي مع موسيقا وحكي حلو.'; ideas = @('فكرةالسنجاب عن فنجان قهوة الصبح') } | ConvertTo-Json -Compress
    $script_ = Join-Path $jrHome 'script.txt'
    # Tagged (ScriptLines): her page answers every part it asks for (after 23:00 she is sleepy, one more part) and the review
    # its own ask, so neither takes a chat line nor the other's line, whatever the hour.
    (@("#journal $page", "#review $review") + (1..30 | ForEach-Object { '{"actions":[],"next":"done","say":"محلي ✓","mood":null,"remember":[]}' })) | Set-Content -Path $script_ -Encoding UTF8
    $env:SAHAR_MIND_HOME = $jrHome
    $env:SAHAR_MIND_SCRIPT = $script_
    $env:SAHAR_MIND_ONLINE_BASE = "http://127.0.0.1:$jrPort"
    $today = Get-Date -Format 'yyyy-MM-dd'
    try {
        Step 'journal: the fake provider is up (127.0.0.1 only)' {
            Wait-Until { try { Jr-Fake '/_stats' | Out-Null; $true } catch { $false } } 10000 'fake_llm.py did not start'
            Jr-Fake '/_marker?w=السنجابالدفتري' 'POST' | Out-Null   # her page never goes online
            Jr-Fake '/_marker?w=فكرةالسنجاب' 'POST' | Out-Null
        }
        Step 'journal: «life-now» — her local brain writes her page, the review gives an idea, the budget counts it' {
            Write-Settings '{ "helloDone": true, "mindEnabled": true, "mindChatBrain": "online", "mindLifeMinutes": 20 }'
            Start-Engine
            Send '{"type":"cmd","name":"mind-test-fake","args":{"on":"false"}}' | Out-Null
            $r = (Send '{"type":"cmd","name":"life-now"}').error
            if ($r -ne 'life=journal') { throw "life-now: $r" }
            Wait-Until { (Kv 'debug-diary').last -eq $today } 60000 "the page was not kept: $((Kv 'debug-diary').GetEnumerator() -join ' ') / $(([regex]::Matches((Jr-MindLog), 'life: [^\r\n]*') | ForEach-Object Value) -join '; ')"
            if ((Kv 'debug-diary').ideas -ne 'true') { throw 'the review''s idea did not reach her queue' }
            if ((Jr-MindLog) -notmatch 'life: journal written words=\d+ parts=\d+ ideas=1 used=\d+s') { throw "mind.log: $(([regex]::Matches((Jr-MindLog), 'life: [^\r\n]*') | ForEach-Object Value) -join '; ')" }
            $files = @(Get-ChildItem (Join-Path $jrHome 'life\journal') -Filter 'day-*.enc' -ErrorAction SilentlyContinue)
            if ($files.Count -ne 1) { throw "diary files: $($files.Count)" }
            if (-not (Test-Path (Join-Path $jrHome 'life\journal\key.dpapi'))) { throw 'the diary has no key of its own' }
            foreach ($f in Get-ChildItem $jrHome -Recurse -File) {
                $text = [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($f.FullName))
                if ($f.Name -ne 'script.txt' -and $text -match 'السنجابالدفتري|فكرةالسنجاب') { throw "her words are readable in $($f.Name)" }
            }
            if (Jr-Leaked) { throw "her page or her idea went to the online provider: $(Jr-Leaked)" }
            $r = (Send '{"type":"cmd","name":"life-now"}').error   # the same day again: nothing new is written over it
            Wait-Until { (Kv 'debug-diary').running -eq 'false' } 30000 'the second job did not end'
            if ((Jr-MindLog) -notmatch 'life: journal already written') { throw "a written day was asked again: $r" }
        }
        Step 'journal: «العقل أونلاين» — consent and a key (for the offline step)' {
            Start-SettingsApp | Out-Null
            SNav 'online'
            Wait-Until { (Js "!!document.getElementById('on-consent')") -eq 'true' } 5000 'no consent card'
            SClick '#on-consent-ok'
            Wait-Settings '"mindOnlineConsent"\s*:\s*true' 3000 'consent not saved'
            Wait-Until { (Js "!!document.getElementById('on-key-groq')") -eq 'true' } 5000 'no key field after consent'
            SType '#on-key-groq' 'good-groq'
            SClick '#on-save-groq'
            Wait-Until { (SText '#on-result-groq') -eq 'يشتغل ✓' } 20000 "the groq key test: $(SText '#on-result-groq')"
        }
        Step 'journal: «دفتري» shows her page, light and dark — nothing to edit, nothing to delete' {
            SNav 'journal'
            Wait-Until { (SText '#journal-entry') -match 'السنجابالدفتري' } 10000 "no page on «دفتري»: $(SText 'main')"
            $paras = Js "document.querySelectorAll('#journal-entry p').length"
            # Two paragraphs from each part of her page; between 23:00 and 05:00 she is sleepy and writes one more part.
            $parts = if ((Jr-MindLog) -match 'life: journal written words=\d+ parts=(\d+)') { [int]$Matches[1] } else { 0 }
            if ($parts -lt 1 -or $paras -ne "$(2 * $parts)") { throw "paragraphs: $paras of $parts part(s)" }
            $edit = Js "document.querySelectorAll('.main [contenteditable], .main textarea, .jr-page button, .jr-page input').length"
            if ($edit -ne '0') { throw "something on her page can be edited or pressed: $edit" }
            $buttons = Js "[...document.querySelectorAll('.main button')].map(b => b.id).sort().join(',')"
            if ($buttons -ne 'journal-next,journal-prev') { throw "buttons on «دفتري»: $buttons" }
            if ((SText '#journal-used') -notmatch 'فكّرت اليوم|لسا ما فكّرت اليوم') { throw "the minutes line: $(SText '#journal-used')" }
            if ((SText '#journal-changes') -notmatch 'لسا ما تغيّر شي فيني') { throw "«شو تغيّر فيني»: $(SText '#journal-changes')" }
            foreach ($theme in 'light', 'dark') {
                SOk 'emulate' ('{"theme":"' + $theme + '"}')
                Wait-Until { (SKv 'state').theme -eq $theme } 3000 "the page is not $theme"
                Start-Sleep -Milliseconds 600
                Capture "app-journal-page-$theme"
            }
            SOk 'emulate' '{"theme":""}'
            Stop-SettingsApp
        }
        Step 'journal: the net drops — she says so plainly and answers from her own brain; a probe brings it back by itself' {
            if (Jr-Leaked) { throw "her page or her idea went online with his chat: $(Jr-Leaked)" }   # after the online chat, before this fake goes
            $script:jrFake.Kill(); $script:jrFake.WaitForExit(5000) | Out-Null
            Send '{"type":"cmd","name":"chat-open","args":{"fresh":"true"}}' | Out-Null
            Wait-Surface 'chat' | Out-Null
            Window-Line 'شو رأيك بالقهوة الصبح؟'
            Wait-Until { (Jr-MindLog) -match 'turn: online fell through \(offline\), offline told' } 60000 "not told that the net is down: $(([regex]::Matches((Jr-MindLog), 'turn: online[^\r\n]*') | Select-Object -Last 1).Value)"
            Wait-Until { $k = Kv 'debug-chat'; $k.lastBrain -eq 'local' -and $k.typing -eq 'false' } 20000 'no local answer while offline'
            $her = @(Chat-Her)
            if (-not ($her | Where-Object { $_ -match 'النت مقطوع، عم اشتغل من راسي، رح كون أبطأ شوي' })) { throw "her offline line is not in the chat: $($her -join ' | ')" }
            Window-Line 'وهلق؟'
            Wait-Until { @([regex]::Matches((Jr-MindLog), 'turn: (chat|voice) \d+ms')).Count -ge 2 } 20000 'the second line was not answered'
            if (([regex]::Matches((Jr-MindLog), 'offline told')).Count -ne 1) { throw 'told more than once in one outage' }
            $script:jrFake = Jr-StartFake
            Wait-Until { try { Jr-Fake '/_stats' | Out-Null; $true } catch { $false } } 10000 'fake_llm.py did not start again'
            Wait-Until { (Jr-MindLog) -match 'online: back online \(warm\)' } 100000 'the probe did not bring the net back'
            Wait-Until { (Jr-Log) -match 'mind: back online, (said|line dropped \([\w-]+\))' } 15000 'the engine did not hear «online-back»'
            Write-Host "    $(([regex]::Matches((Jr-Log), 'mind: back online[^\r\n]*') | Select-Object -Last 1).Value)"
        }
        Step 'journal: no log holds her page, her idea or his line' {
            foreach ($f in @((Join-Path $jrHome 'mind.log'), (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log'), (Join-Path $env:LOCALAPPDATA 'Sahar\settings.log'))) {
                if (-not (Test-Path $f)) { continue }
                $bad = @(Get-Content $f -Encoding utf8 | Where-Object { $_ -match 'السنجابالدفتري|فكرةالسنجاب|نهار هادي مع موسيقا|القهوة|good-groq' })
                if ($bad.Count) { throw "$(Split-Path $f -Leaf) holds her words: $($bad[0].Substring(0, [Math]::Min(80, $bad[0].Length)))" }
            }
        }
    }
    finally {
        Stop-SettingsApp
        Stop-Engine
        Get-Process -Name 'Sahar.Mind' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        if ($script:jrFake -and -not $script:jrFake.HasExited) { $script:jrFake.Kill() }
        Copy-Item (Join-Path $jrHome 'mind.log') (Join-Path $Out 'mind-journal.log') -ErrorAction SilentlyContinue
        Remove-Item Env:SAHAR_MIND_HOME, Env:SAHAR_MIND_SCRIPT, Env:SAHAR_MIND_ONLINE_BASE -ErrorAction SilentlyContinue
        if ($kept) { Set-Content -Path $script:SettingsFile -Value $kept -Encoding UTF8 } else { Remove-Item $script:SettingsFile -ErrorAction SilentlyContinue }
        Remove-Item -Recurse -Force $jrHome -ErrorAction SilentlyContinue
    }
}
