# 0.21 stage 'mind', «باب Claude» (dot-sourced by run.ps1 after mind-tools.ps1; uses its helpers and look.ps1's). Claude is
# played by tests/fakes/LinkProbe (the official MCP SDK's client, stdio) starting the real Sahar.Link.exe; her brain is the
# scripted fake (SAHAR_MIND_SCRIPT); nothing leaves 127.0.0.1. Proves: the door closed by default (no pipe, «الباب
# مسكّر»), «بس يشوف» answers every read tool and refuses a try tool, «يشوف ويجرّب» talks in «تجربة Claude 🔗» (never
# learned from), a screenshot is a PNG of her own window only, her private pages are never photographed, her sign and
# tray tip while connected, the page at its three levels in light and dark with the connected state, closing the door
# drops the client and the pipe, the 2-hour fall-back, and link log lines without arguments.

function Lk-Sid { [Security.Principal.WindowsIdentity]::GetCurrent().User.Value }
function Lk-PipeThere { Test-Path ("\\.\pipe\sahar-link-" + (Lk-Sid)) }
# One MCP session (like Claude's app) for all the calls; each answer is one JSON object.
function Lk-Calls([object[]]$calls, [int]$hold = 0, [switch]$Background) {
    $file = Join-Path $script:lkHome ("calls-" + [guid]::NewGuid().ToString('N') + ".json")
    ConvertTo-Json -InputObject @($calls) -Depth 6 -Compress | Set-Content -Path $file -Encoding UTF8
    $exe = Join-Path (Split-Path $Exe) 'Sahar.Link.exe'
    $probe = Join-Path (Split-Path $Exe) 'ci-fakes\LinkProbe.exe'
    $argList = @("`"$exe`"", "`"$file`"", '--hold', $hold, '--png-dir', "`"$($script:lkHome)`"")
    if ($Background) { return Start-Process -FilePath $probe -ArgumentList $argList -PassThru -WindowStyle Hidden }
    $out = & $probe $exe $file --hold $hold --png-dir $script:lkHome
    if ($LASTEXITCODE -ne 0) { throw "LinkProbe exited $LASTEXITCODE" }
    @($out | Where-Object { $_ -match '^\{' } | ForEach-Object { $_ | ConvertFrom-Json })
}
function Lk-Call([string]$tool, [hashtable]$a = @{}) { (Lk-Calls @(@{ tool = $tool; args = $a }))[0] }
function Lk-Debug { Kv 'debug-link' }
function Lk-Level([string]$level, [string]$until = $null) {
    # settings.json may be being replaced by her this moment (CI 46248338497 read it empty and wrote "null").
    $s = $null
    $deadline = (Get-Date).AddSeconds(5)
    do { $j = Settings-Json; if ($j) { try { $s = $j | ConvertFrom-Json } catch { $s = $null } }; if (-not $s) { Start-Sleep -Milliseconds 100 } } while (-not $s -and (Get-Date) -lt $deadline)
    if (-not $s) { throw 'settings.json could not be read' }
    $s | Add-Member -NotePropertyName linkLevel -NotePropertyValue $level -Force
    # A [string] $null is '' in PowerShell, and "" is no date (CI 46249924442: the whole file was refused): no deadline, no key.
    if ($until) { $s | Add-Member -NotePropertyName linkTryUntil -NotePropertyValue $until -Force } else { $s.PSObject.Properties.Remove('linkTryUntil') }
    Write-Settings ($s | ConvertTo-Json -Depth 5)
    Reload-Settings | Out-Null
}
function Lk-PngSize([string]$path) {
    $b = [IO.File]::ReadAllBytes($path)
    if ($b.Length -lt 24 -or $b[0] -ne 0x89 -or $b[1] -ne 0x50) { throw "$path is not a PNG" }
    [int]($b[16] * 16777216 + $b[17] * 65536 + $b[18] * 256 + $b[19]), [int]($b[20] * 16777216 + $b[21] * 65536 + $b[22] * 256 + $b[23])
}
function Lk-SignShot([string]$name) {
    $st = State
    $full = Screenshot "look-full-$name.png"
    Crop-Rect $full ([int]$st.x - 70) ([int]$st.y - 70) ([int]$st.width + 140) ([int]$st.height + 140) (Join-Path $Out "app-$name.png")
}

function Stage-MindLink {
    Stop-Engine
    Stop-SettingsApp
    $kept = Settings-Json
    $script:lkHome = Join-Path $env:TEMP ("sahar-link-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path (Join-Path $lkHome 'models') | Out-Null
    $say = { param($text) '{"actions":[],"next":"done","say":"' + $text + '","mood":null,"remember":[{"text":"SENTINELLEARN بيحب الشاي","kind":"preference","sensitive":"none"}]}' }
    $lines = @(& $say 'أهلين يا Claude، أنا منيحة 🌙') + (1..20 | ForEach-Object { & $say 'تمام' })
    $script_ = Join-Path $lkHome 'script.txt'
    $lines | Set-Content -Path $script_ -Encoding UTF8
    $env:SAHAR_MIND_HOME = $lkHome
    $env:SAHAR_MIND_SCRIPT = $script_
    try {
        Step 'link: the door is closed by default — no pipe; Sahar.Link lists its tools and answers «الباب مسكّر»' {
            Write-Settings '{ "helloDone": true, "mindEnabled": true, "mindLearnChats": true, "mindChatBrain": "local", "mindInitiative": "Off" }'
            Start-Engine
            if (Lk-PipeThere) { throw 'the link pipe exists with the door closed' }
            $r = Lk-Calls @(@{ tool = '*list*' }, @{ tool = 'sahar_status'; args = @{} })
            $names = @($r[0].tools)
            Write-Host "    tools: $($names -join ', ')"
            if ($names.Count -ne 13 -or $names -notcontains 'sahar_chat' -or $names -notcontains 'sahar_screenshot') { throw "tools: $($names -join ', ')" }
            if (-not $r[1].isError -or $r[1].text -notmatch 'الباب مسكّر') { throw "closed door: $($r[1].text)" }
        }
        Step 'link: «بس يشوف» — every read tool answers, a PNG of her window only; a try tool and a never-name are refused' {
            Lk-Level 'See'
            Wait-Until { Lk-PipeThere } 10000 'the link pipe did not appear'
            $r = Lk-Calls @(
                @{ tool = 'sahar_status'; args = @{} }, @{ tool = 'sahar_perf'; args = @{} },
                @{ tool = 'sahar_logs'; args = @{ source = 'engine'; lines = 40 } }, @{ tool = 'sahar_logs'; args = @{ source = 'mind'; lines = 20 } },
                @{ tool = 'sahar_logs'; args = @{ source = 'settings'; lines = 20 } }, @{ tool = 'sahar_screenshot'; args = @{ surface = 'body' } },
                @{ tool = 'sahar_chat'; args = @{ text = 'SENTINELSEE' } }, @{ tool = 'sahar_keys'; args = @{} },
                @{ tool = 'sahar_screenshot'; args = @{ surface = 'desktop' } })
            $want = (Select-Xml -Path "$PSScriptRoot\..\..\Directory.Build.props" -XPath '//Version').Node.InnerText
            if ($r[0].isError -or $r[0].text -notmatch "version: $([regex]::Escape($want))" -or $r[0].text -notmatch 'door: see') { throw "status: $($r[0].text)" }
            Write-Host ("    status:`n      " + ($r[0].text -replace "`n", "`n      "))
            foreach ($i in 1..4) { if ($r[$i].isError -or -not $r[$i].text) { throw "$($r[$i].tool) did not answer: $($r[$i].text)" } }
            if ($r[2].text -notmatch 'link: sahar_status ok \d+ms') { throw 'the engine log tail has no link line' }
            if (-not $r[5].png) { throw "no PNG: $($r[5].text)" }
            $w, $h = Lk-PngSize $r[5].png
            $ov = Kv 'debug-overlay'
            Write-Host "    body PNG ${w}x$h; her window $($ov.w)x$($ov.h)"
            if ($w -ne [int]$ov.w -or $h -ne [int]$ov.h) { throw "the PNG is not her window (${w}x$h vs $($ov.w)x$($ov.h))" }
            Copy-Item $r[5].png (Join-Path $Out 'link-shot-body.png')
            if (-not $r[6].isError -or $r[6].text -notmatch 'يشوف ويجرّب') { throw "a try tool at «بس يشوف»: $($r[6].text)" }
            if (-not $r[7].isError -or $r[7].text -notmatch 'ما في هيك أداة') { throw "a never-name: $($r[7].text)" }
            if (-not $r[8].isError) { throw 'the desktop was photographed' }
        }
        Step 'link: «يشوف ويجرّب» — a line in «تجربة Claude 🔗» (never learned from): her reply, route and time; the chat photographed' {
            Lk-Level 'Try' ((Get-Date).ToUniversalTime().AddHours(2).ToString('o'))
            $proposals = ([regex]::Matches((Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw), 'mind: proposal')).Count
            $r = Lk-Calls @(
                @{ tool = 'sahar_chat'; args = @{ text = 'أهلين SENTINELLINK' } }, @{ tool = 'sahar_screenshot'; args = @{ surface = 'chat' } },
                @{ tool = 'sahar_expression'; args = @{ name = 'celebrate' } }, @{ tool = 'sahar_motion'; args = @{ name = 'Dance' } },
                @{ tool = 'sahar_menu'; args = @{ item = 'nope' } }, @{ tool = 'sahar_hide'; args = @{} }, @{ tool = 'sahar_show'; args = @{} })
            Write-Host "    chat: $($r[0].text -replace "`n", ' / ')"
            if ($r[0].isError -or $r[0].text -notmatch 'أهلين يا Claude' -or $r[0].text -notmatch 'route: local, \d+ ms') { throw "the link chat: $($r[0].text)" }
            if (-not $r[1].png) { throw "no chat PNG: $($r[1].text)" }
            Copy-Item $r[1].png (Join-Path $Out 'link-shot-chat.png')
            if ($r[2].isError -or $r[3].isError) { throw "expression/motion: $($r[2].text) / $($r[3].text)" }
            if (-not $r[4].isError -or $r[4].text -notmatch 'item: one of') { throw "an unknown menu item: $($r[4].text)" }   # review C1: Core's list
            if ($r[5].isError -or $r[6].isError) { throw 'hide/show' }
            $d = Lk-Debug
            if ($d.inLink -ne 'true') { throw 'the chat is not on the link conversation' }
            Start-Sleep -Seconds 1
            $after = ([regex]::Matches((Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw), 'mind: proposal')).Count
            if ($after -ne $proposals) { throw 'Claude''s line was learned from (a proposal came)' }
            Start-Sleep -Milliseconds 400
            Look-Shot 'chat-link' 'chat' | Out-Null
            Send '{"type":"cmd","name":"chat-open","args":{"fresh":"true"}}' | Out-Null
            Start-Sleep -Milliseconds 500
            $fresh = Lk-Call 'sahar_screenshot' @{ surface = 'chat' }
            if (-not $fresh.isError -or $fresh.text -notmatch 'مو تبع التجربة') { throw "another conversation was photographed: $($fresh.text)" }
            # Review I4: his window on his own conversation is never switched, and Claude's line waits («مشغولة»).
            $busy = Lk-Call 'sahar_chat' @{ text = 'SENTINELBUSY' }
            if (-not $busy.isError -or $busy.text -notmatch 'عم ينحكى معي هلق') { throw "a line over his conversation: $($busy.text)" }
            if ((Lk-Debug).inLink -ne 'false') { throw 'Claude''s line switched his window to the link conversation' }
            Send '{"type":"cmd","name":"chat-close"}' | Out-Null
            # Review I4: his window never continues Claude's conversation by itself.
            Send '{"type":"cmd","name":"chat-open"}' | Out-Null
            Wait-Until { (Lk-Debug).chatOpen -eq 'true' } 5000 'his window did not open'
            if ((Lk-Debug).inLink -ne 'false') { throw 'his window opened on «تجربة Claude 🔗»' }
            Send '{"type":"cmd","name":"chat-close"}' | Out-Null
        }
        Step 'link: under one of her yes/no questions nothing is pressed or said — «ask-yes» refused, the question still waits (review C1)' {
            $before = (Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw)
            Send '{"type":"cmd","name":"debug-link-ask"}' | Out-Null
            Wait-Until { (Lk-Debug).asking -eq 'true' } 5000 'no question on her card'
            $r = Lk-Calls @(
                @{ tool = 'sahar_menu'; args = @{ item = 'ask-yes' } }, @{ tool = 'sahar_menu'; args = @{ item = 'ask-no' } },
                @{ tool = 'sahar_menu'; args = @{ item = 'timer-5' } }, @{ tool = 'sahar_chat'; args = @{ text = 'SENTINELASK' } })
            if (-not $r[0].isError -or -not $r[1].isError) { throw "her yes/no was pressed: $($r[0].text) / $($r[1].text)" }
            if (-not $r[2].isError -or $r[2].text -notmatch 'في سؤال عم يستنى') { throw "a menu item under her question: $($r[2].text)" }
            if (-not $r[3].isError -or $r[3].text -notmatch 'عم ينحكى معي هلق') { throw "a line under her question: $($r[3].text)" }
            Start-Sleep -Milliseconds 500
            if ((Lk-Debug).asking -ne 'true') { throw 'her question is no longer waiting' }
            $after = (Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw)
            if ($after.Substring($before.Length) -match 'link: test ask answered') { throw 'the link answered her question' }
            Send '{"type":"cmd","name":"debug-link-ask-end"}' | Out-Null
            Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        }
        Step 'link: her drawn sign beside her and the tray tip while Claude is connected; gone when it leaves' {
            $p = Lk-Calls @(@{ tool = 'sahar_status'; args = @{} }) -hold 12 -Background
            Wait-Until { $d = Lk-Debug; $d.connected -eq 'true' -and $d.sign -eq 'true' } 15000 'not connected / no sign'
            $tip = Text64 (Kv 'debug-tray-icon').tip64
            if ($tip -notmatch 'Claude متصل بسحر') { throw "the tray tip: $tip" }
            Start-Sleep -Milliseconds 800
            Lk-SignShot 'link-sign-on'
            $p.WaitForExit(30000) | Out-Null
            Wait-Until { $d = Lk-Debug; $d.connected -eq 'false' -and $d.sign -eq 'false' } 10000 'still connected / sign stays'
            if ((Text64 (Kv 'debug-tray-icon').tip64) -match 'Claude') { throw 'the tray still says Claude is connected' }
            Start-Sleep -Milliseconds 800
            Lk-SignShot 'link-sign-off'
        }
        Step 'link: «باب Claude» — three levels (light, dark), connected, the setup block; her private pages never photographed; sahar_open' {
            Start-SettingsApp | Out-Null
            SNav 'claude'
            Wait-Until { (Js "!!document.getElementById('lk-level-off')") -eq $true } 10000 'no «باب Claude» page'
            if ((SText '#lk-json') -notmatch 'Sahar\.Link\.exe') { throw "the setup block: $(SText '#lk-json')" }
            foreach ($theme in 'light', 'dark') {
                SOk 'emulate' ('{"theme":"' + $theme + '"}')
                foreach ($lv in 'off', 'see', 'try') {
                    SClick "#lk-level-$lv"
                    Start-Sleep -Milliseconds 600
                    Capture "app-link-$lv-$theme"
                }
            }
            if ((Lk-Debug).level -ne 'try' -or -not (Lk-PipeThere)) { throw 'the page''s «يشوف ويجرّب» did not open the door' }
            $p = Lk-Calls @(@{ tool = 'sahar_screenshot'; args = @{ surface = 'settings' } }) -hold 15 -Background
            Wait-Until { (Js "document.getElementById('lk-live')?.getAttribute('data-connected')") -eq 'true' } 15000 'the page does not say «متصل هلق»'
            foreach ($theme in 'light', 'dark') {
                SOk 'emulate' ('{"theme":"' + $theme + '"}')
                Start-Sleep -Milliseconds 600
                Capture "app-link-connected-$theme"
            }
            SOk 'emulate' '{"theme":""}'
            $p.WaitForExit(30000) | Out-Null
            $shots = @(Get-ChildItem $lkHome -Filter 'link-*-sahar_screenshot.png' | Sort-Object LastWriteTime)
            if (-not $shots) { throw 'the settings window was not photographed on «باب Claude»' }
            SNav 'you'
            Wait-Until { (Lk-Debug).page -eq 'you' } 5000 'the engine did not hear the page'
            $priv = Lk-Call 'sahar_screenshot' @{ surface = 'settings' }
            if (-not $priv.isError -or $priv.text -notmatch 'خاصة') { throw "«عنك» was photographed: $($priv.text)" }
            # Review I6: «الأدوات», «سحورة» and «الصلاة» are private too (the window itself says which page it draws).
            foreach ($pg in 'tools', 'sahar', 'prayer') {
                SNav $pg
                Start-Sleep -Milliseconds 500
                $pv = Lk-Call 'sahar_screenshot' @{ surface = 'settings' }
                if (-not $pv.isError -or $pv.text -notmatch 'خاصة') { throw "«$pg» was photographed: $($pv.text)" }
                $op = Lk-Call 'sahar_open' @{ page = $pg }
                if (-not $op.isError) { throw "sahar_open opened «$pg»" }
            }
            # Review M10: at most one sahar_open every 3 s.
            $o = Lk-Calls @(@{ tool = 'sahar_open'; args = @{ page = 'general' } }, @{ tool = 'sahar_open'; args = @{ page = 'about' } })
            if ($o[0].isError) { throw "sahar_open general: $($o[0].text)" }
            if (-not $o[1].isError -or $o[1].text -notmatch 'شوي شوي') { throw "a second sahar_open at once: $($o[1].text)" }
            Wait-Until { (Js 'window.sahar.state().page') -eq 'general' } 10000 'sahar_open did not open «عام»'
            $o2 = Lk-Call 'sahar_open' @{ page = 'today' }
            if (-not $o2.isError) { throw '«شو عملت اليوم» was opened' }
        }
        Step 'link: closing the door drops the client and the pipe at once; Sahar.Link answers «الباب مسكّر»' {
            SNav 'claude'
            $p = Lk-Calls @(@{ tool = 'sahar_status'; args = @{} }) -hold 20 -Background
            Wait-Until { (Lk-Debug).connected -eq 'true' } 15000 'not connected'
            SClick '#lk-level-off'
            Wait-Until { $d = Lk-Debug; $d.open -eq 'false' -and $d.connected -eq 'false' } 3000 'the door did not close at once'
            if (Lk-PipeThere) { throw 'the link pipe is still there' }
            $c = Lk-Call 'sahar_status'
            if (-not $c.isError -or $c.text -notmatch 'الباب مسكّر') { throw "after closing: $($c.text)" }
            $p.WaitForExit(30000) | Out-Null
            Stop-SettingsApp
        }
        Step 'link: «يشوف ويجرّب» falls back to «بس يشوف» by itself after its two hours' {
            Lk-Level 'Try' ((Get-Date).ToUniversalTime().AddMinutes(-1).ToString('o'))
            $s = Lk-Call 'sahar_status'
            if ($s.text -notmatch 'door: see') { throw "a past deadline still tries: $($s.text)" }
            Wait-Until { (Settings-Json | ConvertFrom-Json).linkLevel -eq 'See' } 40000 'the settings did not fall back to «بس يشوف»'
            Lk-Level 'Off'
        }
        Step 'link: the logs hold only «link: <tool> <code> <ms>» — never an argument, a text or a picture' {
            $files = (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log'), (Join-Path $env:LOCALAPPDATA 'Sahar\settings.log'), (Join-Path $lkHome 'mind.log')
            foreach ($f in $files) {
                if (-not (Test-Path $f)) { continue }
                $bad = @(Get-Content $f -Encoding utf8 | Where-Object { $_ -match 'SENTINEL|سامر|\.png|sahar-link-S-' })
                if ($bad.Count) { throw "$(Split-Path $f -Leaf) holds what it must not:`n      $($bad -join "`n      ")" }
            }
            $link = @(Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Encoding utf8 | Where-Object { $_ -match ' link: ' })
            Write-Host "    $($link.Count) link lines, e.g. $($link | Select-Object -Last 2)"
            $odd = @($link | Where-Object { $_ -notmatch ' link: ((sahar_\w+|unknown) (ok|refused|error) \d+ms|door open|door closed|client connected|client left|try ended \(see\)|pipe not made \(\w+\)|\d+ old link file\(s\) removed)$' })
            if ($odd.Count) { throw "odd link lines:`n      $($odd -join "`n      ")" }
        }
    }
    finally {
        Stop-SettingsApp
        Stop-Engine
        Get-Process -Name 'LinkProbe', 'Sahar.Link', 'Sahar.Mind' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        Copy-Item (Join-Path $lkHome 'mind.log') (Join-Path $Out 'mind-link.log') -ErrorAction SilentlyContinue
        Remove-Item Env:SAHAR_MIND_HOME, Env:SAHAR_MIND_SCRIPT -ErrorAction SilentlyContinue
        if ($kept) { Set-Content -Path $script:SettingsFile -Value $kept -Encoding UTF8 } else { Remove-Item $script:SettingsFile -ErrorAction SilentlyContinue }
        Remove-Item -Recurse -Force $lkHome -ErrorAction SilentlyContinue
    }
}
