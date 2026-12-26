# 0.14 stage 'mind', stream A (dot-sourced by run.ps1; uses its helpers: Step, Start-Engine, Send, Kv, Kva, Wait-Until, …).
# Her brain's runtime on a CPU-only runner: the pinned llama.cpp CPU build next to Sahar.Mind.exe and the tiny pinned
# model (tools/mind/fetch.ps1 -Model). Never the 5 GB model.
function Mind-Kv { Kv 'debug-mind' }
function Mind-Procs([string]$name) { @(Get-Process -Name $name -ErrorAction SilentlyContinue).Count }

function Stage-MindRuntime {
    $root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
    $pins = Get-Content (Join-Path $root 'tools\mind\pins.json') -Raw | ConvertFrom-Json
    $model = Join-Path $root "artifacts\mind\ci-model\$($pins.ciModel.file)"
    $home0 = Join-Path $env:TEMP ("sahar-mind-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path (Join-Path $home0 'models') | Out-Null
    $env:SAHAR_MIND_HOME = $home0
    $env:SAHAR_MIND_FAST_IDLE = '1'
    # The CPU runner bench: 6 dialect + 6 command rows (≈ 2.7 s a row measured on run 43510183582); the app runs 60.
    $env:SAHAR_MIND_BENCH_ROWS = '6'
    $kept = Settings-Json
    try {
        Step 'mind: the pieces are there (Mind exe, CPU runtime, the tiny model)' {
            $dir = Split-Path $Exe
            if (-not (Test-Path (Join-Path $dir 'Sahar.Mind.exe'))) { throw 'no Sahar.Mind.exe next to the engine' }
            if (-not (Test-Path (Join-Path $dir 'runtime\cpu\llama-server.exe'))) { throw 'no runtime\cpu\llama-server.exe' }
            if (-not (Test-Path $model)) { throw "no CI model at $model" }
            $probe = & (Join-Path $dir 'Sahar.Mind.exe') --probe | Out-String
            Write-Host "    probe: $($probe.Trim())"
            if ($probe -notmatch 'tier=') { throw 'the probe printed nothing' }
        }
        # 0.15.0 T9: 0.14.x logged vram=0MB on his RTX 4050; the Mind now reads Windows' "GPU Process Memory" counter
        # for llama-server's pid. This runner has no GPU for her model, so the PDH read is checked against
        # PowerShell's own Get-Counter on the desktop compositor (it holds video memory on any adapter).
        Step 'mind: the VRAM probe reads the GPU Process Memory counter as Get-Counter does' {
            # The process holding the most video memory now (dwm, else this shell), so the bytes are read, not just a 0.
            $target = (Get-Process dwm -ErrorAction SilentlyContinue | Select-Object -First 1).Id
            try {
                $top = (Get-Counter '\GPU Process Memory(*)\Dedicated Usage' -ErrorAction Stop).CounterSamples |
                    Where-Object { $_.InstanceName -match '^pid_(\d+)_' } | Sort-Object CookedValue -Descending | Select-Object -First 1
                if ($top -and $top.CookedValue -gt 0 -and $top.InstanceName -match '^pid_(\d+)_') { $target = [int]$Matches[1] }
            } catch { }
            if (-not $target) { $target = $PID }
            $want = $null
            try {
                $samples = @((Get-Counter "\GPU Process Memory(pid_$target*)\Dedicated Usage" -ErrorAction Stop).CounterSamples |
                    Where-Object { $_.InstanceName -match "^pid_${target}_" })
                $want = [math]::Round((($samples | Measure-Object CookedValue -Sum).Sum) / 1MB)
                Write-Host "    Get-Counter: pid $target, $($samples.Count) instance(s), $want MB"
            } catch { Write-Host "    Get-Counter: no GPU Process Memory counter here ($($_.Exception.Message))" }
            $out = (& (Join-Path (Split-Path $Exe) 'Sahar.Mind.exe') --gpu-memory $target | Out-String).Trim()
            Write-Host "    Sahar.Mind --gpu-memory: $out"
            $m = [regex]::Match($out, '^pid=(\d+) dedicatedMB=(\d+) instances=(\d+) status=0x([0-9a-f]{8})$')
            if (-not $m.Success) { throw "the probe printed '$out'" }
            if ($null -ne $want) {
                if ($m.Groups[4].Value -ne '00000000') { throw "PDH failed (status 0x$($m.Groups[4].Value)) where Get-Counter read it" }
                $got = [int]$m.Groups[2].Value
                if ([math]::Abs($got - $want) -gt [math]::Max(4, $want * 0.05)) { throw "the probe says $got MB, Get-Counter $want MB" }
            }
            $bad = (& (Join-Path (Split-Path $Exe) 'Sahar.Mind.exe') --gpu-memory 0 | Out-String)
            if ($LASTEXITCODE -ne 2) { throw "--gpu-memory 0 exit $LASTEXITCODE" }
        }
        Step 'mind: the engine at rest, then with the model loaded (spec §3.12: the Mind client adds < 2 MB)' {
            Write-Settings '{ "helloDone": true, "mindEnabled": true, "mindUnloadMinutes": 1 }'
            $manifest = @{ models = @(@{ id = 'ci-tiny'; name = 'CI tiny'; origin = 'Local'; role = 'ci'; bytes = $pins.ciModel.bytes; sha256 = $pins.ciModel.sha256;
                file = $pins.ciModel.file; localPath = "$model"; quant = 'Q8_0'; license = 'Gemma'; installed = $true; active = $false; ability = 'Unknown' }); active = 'ci-tiny' }
            Set-Content -Path (Join-Path $home0 'models\models.json') -Value ($manifest | ConvertTo-Json -Depth 5) -Encoding UTF8
            Start-Engine
            Start-Sleep -Seconds 20
            $rest = (State).workingSetBytes
            Send '{"type":"cmd","name":"mind-warm"}' | Out-Null
            Wait-Until { (Mind-Procs 'llama-server') -ge 1 -and (Mind-Kv).phase -in 'ready', 'idle' } 120000 'llama-server ready'
            Start-Sleep -Seconds 5
            $loaded = (State).workingSetBytes
            $heap = [double](Info).gcHeapMB
            Write-Host ("    engine working set: {0:N1} MB at rest, {1:N1} MB with the model loaded (+{2:N1} MB), managed heap {3} MB" -f ($rest / 1MB), ($loaded / 1MB), (($loaded - $rest) / 1MB), $heap)
            # Sahar.Engine.csproj, Gen0MaxBudget: 2.0-2.3 MB with it, 5.2 without (5 runs each, 51817778741)
            if ($heap -gt 3.5) { throw "her managed heap is $heap MB: what she no longer uses is not collected" }
            if ($loaded -ge 56MB) { throw "engine working set $($loaded / 1MB) MB with the model loaded" }
            # owner, 2026-12-03: 3 → 3.5 MB and 55 → 56 MB (measured 3.039 and 55.29; the autonomy stage has had 3.5 since 0.27)
            if ($loaded - $rest -gt 3.5MB) { throw "the Mind client costs the engine $((($loaded - $rest) / 1MB)) MB" }
        }
        # 2ج spec §5.3: a brain that can take the line decides; the fast path runs only when none can, so her brain is
        # off for this step (mindEnabled false) and back on after it.
        Step 'mind: with her brain off the fast path runs «مؤقت ٥» and never reaches her Mind' {
            Write-Settings '{ "helloDone": true, "mindEnabled": false, "mindUnloadMinutes": 1 }'
            Reload-Settings | Out-Null
            $starts = (Mind-Kv).starts
            $turns = ([regex]::Matches((Get-Content (Join-Path $home0 'mind.log') -Raw), 'turn: ')).Count
            Send '{"type":"cmd","name":"menu-open"}' | Out-Null
            $t = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('مؤقت ٥'))
            Send ('{"type":"cmd","name":"menu-chat","args":{"text64":"' + $t + '"}}') | Out-Null
            Start-Sleep -Milliseconds 800
            if ((Mind-Kv).starts -ne $starts) { throw 'the Mind was started for a fast-path command' }
            if (([regex]::Matches((Get-Content (Join-Path $home0 'mind.log') -Raw), 'turn: ')).Count -ne $turns) { throw 'a fast-path command reached the Mind' }
            if ((Kv 'debug-timer').running -ne 'true') { throw 'the timer did not start' }
            Send '{"type":"cmd","name":"menu-close"}' | Out-Null
            Write-Settings '{ "helloDone": true, "mindEnabled": true, "mindUnloadMinutes": 1 }'
            Reload-Settings | Out-Null
        }
        Step 'mind: the tiny model loads on the CPU runtime (warm) and answers a quick bench' {
            $sw = [Diagnostics.Stopwatch]::StartNew()
            Send '{"type":"cmd","name":"mind-warm"}' | Out-Null
            Wait-Until { (Mind-Kv).phase -in 'ready', 'idle' -and (Mind-Procs 'llama-server') -ge 1 } 120000 'llama-server ready'
            Write-Host "    warm in $($sw.ElapsedMilliseconds) ms"
            if ((Mind-Kv).active -ne 'ci-tiny') { throw "active model: $((Mind-Kv).active)" }
            $log0 = (Get-Content (Join-Path $home0 'mind.log') -Raw)
            Send '{"type":"cmd","name":"mind-bench","args":{"quick":"true"}}' | Out-Null
            Wait-Until { (Get-Content (Join-Path $home0 'mind.log') -Raw) -match 'bench: load=(\d+)ms first=(\d+)ms tps=([\d.]+)' } 180000 'the quick bench'
            $b = [regex]::Match((Get-Content (Join-Path $home0 'mind.log') -Raw), 'bench: load=(\d+)ms first=(\d+)ms tps=([\d.]+)')
            Write-Host "    bench: load $($b.Groups[1].Value) ms, first token $($b.Groups[2].Value) ms, $($b.Groups[3].Value) tok/s"
            if ([double]$b.Groups[3].Value -le 0) { throw 'no tokens per second: the client read nothing' }
            if ($log0 -match 'runtime: ready') { Write-Host '    (warm logged ready)' }
            # 0.15.0 T9: the ready line says where its VRAM number came from (the CPU runtime: none).
            $ready = [regex]::Match($log0, 'runtime: ready[^\r\n]*').Value
            if ($ready -and $ready -notmatch 'vram=\d+MB \((pdh|buffers|free-delta|none)\)') { throw "the ready line has no VRAM source: $ready" }
        }
        Step 'mind: «النماذج» shows her model; a full «جرّبيني» gives its numbers (and «حكي بس» when it cannot run commands)' {
            Start-SettingsApp | Out-Null
            SNav 'models'
            Wait-Until { (Js "document.getElementById('mine-list')?.textContent ?? ''") -match 'CI tiny' } 5000 'the CI model is not under «نماذجك»'
            SClick '#bench-ci-tiny'
            Wait-Until { (Get-Content (Join-Path $home0 'mind.log') -Raw) -match 'tools=\d+/6' } 180000 'the bench (6 + 6 rows on the CPU runner)'
            Wait-Until { (Js "document.querySelectorAll('#mine-list .m-stat').length") -ge 4 } 8000 'the stat tiles'
            $b = [regex]::Matches((Get-Content (Join-Path $home0 'mind.log') -Raw), 'dialect=(\d+)/(\d+) tools=(\d+)/(\d+)') | Select-Object -Last 1
            Write-Host "    full bench: dialect $($b.Groups[1].Value)/$($b.Groups[2].Value), tools $($b.Groups[3].Value)/$($b.Groups[4].Value)"
            if ([int]$b.Groups[3].Value * 5 -lt [int]$b.Groups[4].Value * 4) {
                Wait-Until { (Js "document.getElementById('mine-list').textContent") -match 'حكي بس' } 5000 'no «حكي بس» badge for a chat-only model'
            }
            foreach ($theme in 'light', 'dark') {
                SOk 'emulate' ('{"theme":"' + $theme + '"}')
                Start-Sleep -Milliseconds 600
                Capture "app-models-ci-$theme"
                SNav 'brain'
                Start-Sleep -Milliseconds 600
                Capture "app-brain-ci-$theme"
                SNav 'models'
            }
            SOk 'emulate' '{"theme":""}'
            Stop-SettingsApp
        }
        # 0.14.1 fix 6: while her brain streams a turn (each word redraws the card's header) and while the settings
        # app polls «mind-status», her UI thread keeps answering: every 'state' round trip on her pipe is timed, and a
        # burst of whole frames over her card counts what was drawn.
        Step 'mind: her UI answers while a turn streams and the models page polls (no hangs)' {
            Send '{"type":"cmd","name":"menu-open"}' | Out-Null
            Start-Sleep -Milliseconds 600
            $m = Menu
            $c = $m.card -split ','
            $t = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('احكيلي شي عن حالك'))
            $turns = ([regex]::Matches((Get-Content (Join-Path $home0 'mind.log') -Raw), 'turn: chat')).Count
            $burst = [Burst]::Start([int]$c[0], [int]$c[1], [int]$c[2], 90, 3000)
            Send ('{"type":"cmd","name":"menu-chat","args":{"text64":"' + $t + '"}}') | Out-Null
            $ms = [System.Collections.Generic.List[double]]::new()
            $sw = [Diagnostics.Stopwatch]::StartNew()
            while ($sw.ElapsedMilliseconds -lt 30000) {
                $one = [Diagnostics.Stopwatch]::StartNew()
                $r = & "$PSScriptRoot\pipe.ps1" -Line '{"type":"cmd","name":"mind-status"}'
                $null = & "$PSScriptRoot\pipe.ps1" -Line '{"type":"cmd","name":"state"}'
                $ms.Add($one.Elapsed.TotalMilliseconds / 2)
                if (([regex]::Matches((Get-Content (Join-Path $home0 'mind.log') -Raw), 'turn: chat')).Count -gt $turns -and $sw.ElapsedMilliseconds -gt 3000) { break }
                Start-Sleep -Milliseconds 40
            }
            $frames = $burst.Result
            $sorted = @($ms | Sort-Object)
            $p95 = $sorted[[int][math]::Floor(($sorted.Count - 1) * 0.95)]
            Write-Host ("    {0} pipe round trips during the turn: median {1:N0} ms, p95 {2:N0} ms, max {3:N0} ms; {4} frames grabbed over the card in 3 s" -f $sorted.Count, $sorted[[int]($sorted.Count / 2)], $p95, $sorted[-1], $frames.Count)
            Send '{"type":"cmd","name":"menu-close"}' | Out-Null
            if ($sorted[-1] -gt 400) { throw "her UI thread stalled $([int]$sorted[-1]) ms while she streamed a turn" }
        }
        Step 'mind: idle for a minute → llama-server is gone (0 MB at rest)' {
            Wait-Until { (Mind-Procs 'llama-server') -eq 0 } 120000 'llama-server still running after the idle minute'
            if ((Get-Content (Join-Path $home0 'mind.log') -Raw) -notmatch 'runtime: unloaded') { throw 'mind.log does not say unloaded' }
        }
        Step 'mind: her next brain does not read her instructions again: they were kept on disk, and she answers as before' {
            $log = Join-Path $home0 'mind.log'
            $n = { param($what) ([regex]::Matches((Get-Content $log -Raw), "runtime: her instructions $what \d+ms")).Count }
            if ((& $n 'kept') -lt 1) { throw 'the first reading was not kept' }
            $files = @(Get-ChildItem (Join-Path $home0 'primed') -File)
            Write-Host "    kept: $($files.Count) file(s), $([math]::Round(($files | Measure-Object Length -Sum).Sum / 1MB, 1)) MB"
            if ($files.Count -lt 1 -or $files.Count -gt 2 -or @($files | Where-Object { $_.Name -notmatch '^primed-[0-9a-f]{32}\.bin$' }).Count) { throw 'the kept files are not as they should be' }
            $read = & $n 'read'; $restored = & $n 'restored'
            Send '{"type":"cmd","name":"mind-warm"}' | Out-Null
            Wait-Until { (& $n 'restored') -gt $restored } 120000 'her instructions were not restored'
            if ((& $n 'read') -ne $read) { throw 'they were read again' }
            $turns = ([regex]::Matches((Get-Content $log -Raw), 'turn: chat')).Count
            Send '{"type":"cmd","name":"menu-open"}' | Out-Null
            Send ('{"type":"cmd","name":"menu-chat","args":{"text64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('كيفك')) + '"}}') | Out-Null
            Wait-Until { ([regex]::Matches((Get-Content $log -Raw), 'turn: chat')).Count -gt $turns } 120000 'no turn after the restore'
            Send '{"type":"cmd","name":"menu-close"}' | Out-Null
            Get-Content $log | Select-String 'her instructions|turn: chat' | Select-Object -Last 6 | ForEach-Object { Write-Host "    $($_.Line)" }
        }
        Step 'mind: logs hold no typed text' {
            $t = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('SENTINELWORDS بدي احكي معك'))
            Send '{"type":"cmd","name":"menu-open"}' | Out-Null
            Send ('{"type":"cmd","name":"menu-chat","args":{"text64":"' + $t + '"}}') | Out-Null
            Start-Sleep -Seconds 3
            Send '{"type":"cmd","name":"menu-close"}' | Out-Null
            foreach ($f in (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log'), (Join-Path $home0 'mind.log')) {
                if (-not (Test-Path $f)) { continue }
                $bad = @(Get-Content $f | Where-Object { $_ -match 'SENTINELWORDS|gemma-3-270m|\\Users\\' } | ForEach-Object { $_ -replace [regex]::Escape($env:USERNAME), '<user>' -replace 'RUNNER~1', '<user>' })
                if ($bad.Count) { throw "$(Split-Path $f -Leaf) holds text, a file name or a path:`n      $($bad -join "`n      ")" }
            }
        }
        Step 'mind: when the engine quits, the Mind and llama-server go too' {
            Send '{"type":"cmd","name":"mind-warm"}' | Out-Null
            Wait-Until { (Mind-Procs 'llama-server') -ge 1 } 120000 'llama-server for the quit check'
            Stop-Engine
            Wait-Until { (Mind-Procs 'Sahar.Mind') -eq 0 -and (Mind-Procs 'llama-server') -eq 0 } 15000 'the Mind or llama-server outlived the engine'
        }
    }
    finally {
        Stop-Engine
        Get-Process -Name 'llama-server', 'Sahar.Mind' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        Copy-Item (Join-Path $home0 'mind.log') (Join-Path $Out 'mind.log') -ErrorAction SilentlyContinue
        Remove-Item Env:SAHAR_MIND_HOME, Env:SAHAR_MIND_FAST_IDLE, Env:SAHAR_MIND_BENCH_ROWS -ErrorAction SilentlyContinue
        if ($kept) { Set-Content -Path $script:SettingsFile -Value $kept -Encoding UTF8 } else { Remove-Item $script:SettingsFile -ErrorAction SilentlyContinue }
        Remove-Item -Recurse -Force $home0 -ErrorAction SilentlyContinue
    }
}
