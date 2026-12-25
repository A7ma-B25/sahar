# 0.24 stage 'eyes' (Mark I-b; dot-sourced by run.ps1 after voice.ps1, uses run.ps1's and voice.ps1's helpers). Her eyes on a
# real Windows desktop with no real model and no real API: the scripted fake brain answers every picture (and counts them:
# how many, their size), tests/ui/fake_llm.py on 127.0.0.1 stands in for OpenRouter's vision model (a marker counts the
# bodies that carry a picture). Proves: a glance at a real window goes to her brain as a small picture of that window and
# its kind comes back (her heart hears «saw.new»); the schedule looks by itself; the same picture is never asked twice;
# a bank page, a private window, his blocked app and a focused password field are never captured; a stuck screen twice
# raises «saw.stuck»; «شو عالشاشة؟» looks deeper locally; online only with his yes («لا» sends nothing, «إي، اليوم كله»
# covers the day); 24/12: the program's name and the window's words go to her local brain with the picture and never online; the pause; «عيوني» on «عقلي» in light and dark; no log holds a title, a note or her words about it.

function Ey-Fake([string]$path, [string]$method = 'GET') {
    Invoke-RestMethod -Method $method -Uri "http://127.0.0.1:$($script:eyPort)$path" -NoProxy -TimeoutSec 5
}
function Ey-Pictures-Online { $h = (Ey-Fake '/_stats').hits; if ($h -and $h.PSObject.Properties['image_url']) { [int]$h.image_url } else { 0 } }
function Ey {
    $k = Kv 'debug-eyes'
    $j = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($k.json64))
    $k['mind'] = $(if ($j -and $j -ne 'null') { $j | ConvertFrom-Json } else { $null })
    $k
}
function Ey-Pictures { $m = (Ey).mind; if ($m -and $m.test) { [int]$m.test.pictures } else { 0 } }
Add-Type -TypeDefinition @"
public static class EyFront {
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern System.IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetWindowText(System.IntPtr h, System.Text.StringBuilder s, int n);
    public static string Title() { var b = new System.Text.StringBuilder(256); GetWindowText(GetForegroundWindow(), b, 256); return b.ToString(); }
}
"@
function Ey-Window([string]$title, [string]$kind = 'plain') {
    $script = @"
Add-Type -AssemblyName System.Windows.Forms
`$f = New-Object System.Windows.Forms.Form
`$f.Text = '$title'
`$f.StartPosition = 'Manual'; `$f.Location = New-Object System.Drawing.Point(160, 120); `$f.Size = New-Object System.Drawing.Size(640, 420)
`$f.BackColor = 'DarkSlateBlue'
`$l = New-Object System.Windows.Forms.Label; `$l.Text = 'Sahar CI window'; `$l.ForeColor = 'White'; `$l.AutoSize = `$true
`$l.Font = New-Object System.Drawing.Font('Segoe UI', 28); `$l.Location = New-Object System.Drawing.Point(30, 30)
`$f.Controls.Add(`$l)
if ('$kind' -eq 'password') {
    `$t = New-Object System.Windows.Forms.TextBox; `$t.UseSystemPasswordChar = `$true; `$t.Location = New-Object System.Drawing.Point(30, 200); `$t.Width = 400
    `$t.Font = New-Object System.Drawing.Font('Segoe UI', 14); `$f.Controls.Add(`$t)
    `$f.Add_Shown({ `$f.Activate(); `$t.Focus() })
} else { `$f.Add_Shown({ `$f.Activate() }) }
if ('$kind' -eq 'blink') {
    `$tm = New-Object System.Windows.Forms.Timer; `$tm.Interval = 500
    `$tm.Add_Tick({ if (`$f.BackColor.Name -eq 'DarkSlateBlue') { `$f.BackColor = 'DarkOrange' } else { `$f.BackColor = 'DarkSlateBlue' } })
    `$tm.Start()
}
[System.Windows.Forms.Application]::Run(`$f)
"@
    $p = Start-Process -FilePath 'pwsh' -ArgumentList '-NoProfile', '-Command', $script -PassThru
    $deadline = (Get-Date).AddSeconds(15)
    do { Start-Sleep -Milliseconds 200; $p.Refresh() } while ($p.MainWindowHandle -eq 0 -and (Get-Date) -lt $deadline)
    if ($p.MainWindowHandle -eq 0) { throw "test window '$title' did not appear within 15 s" }
    Start-Sleep -Milliseconds 300
    # A real click takes the foreground (Windows refuses a new process it otherwise); the password box gets the click.
    $click = if ($kind -eq 'password') { '400,366' } else { '480,420' }
    # a slow runner may take the click before the window is really there: it must be the one in front
    foreach ($i in 1..8) {
        & agent-desktop --headed mouse-click --xy $click 2>&1 | Out-Null
        Start-Sleep -Milliseconds 500
        if ([EyFront]::Title() -eq $title) { break }
    }
    $p
}
function Ey-Chat([string]$text) {
    Send '{"type":"cmd","name":"menu-open"}' | Out-Null
    Send ('{"type":"cmd","name":"menu-chat","args":{"text64":"' + (T64 $text) + '"}}') | Out-Null
}
function Ey-Log { Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw -Encoding utf8 }
function Ey-Her([string]$name) {
    $st = State
    $full = Screenshot "$name-screen.png"
    # She sits bottom-right: her bubble, her card and her ask open up and to the left of her (CI 46428549660 cut them).
    Crop $full ([int]($st.x + $st.width / 2 - 200)) ([int]($st.y + $st.height / 2 - 190)) 560 (Join-Path $Out "$name.png")
    Remove-Item $full -ErrorAction SilentlyContinue
}

function Stage-Eyes {
    Stop-Engine
    $kept = Settings-Json
    $script:eyHome = Join-Path $env:TEMP ("sahar-eyes-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path (Join-Path $eyHome 'models') | Out-Null
    $script:eyPort = Get-Random -Minimum 20000 -Maximum 40000
    $fake = Start-Process -FilePath python -ArgumentList '-I', "`"$PSScriptRoot\fake_llm.py`"", '--port', $eyPort -PassThru -WindowStyle Hidden
    $script_ = Join-Path $eyHome 'script.txt'
    (1..20 | ForEach-Object { '{"actions":[],"next":"done","say":"تمام","mood":null,"remember":[]}' }) | Set-Content -Path $script_ -Encoding UTF8
    $env:SAHAR_MIND_HOME = $eyHome
    $env:SAHAR_MIND_SCRIPT = $script_
    $env:SAHAR_MIND_ONLINE_BASE = "http://127.0.0.1:$eyPort"
    $script:eyWindows = @()
    # {0}: his blocklist for «عيوني»
    $eyBase = '{{ "helloDone": true, "mindEnabled": true, "mindChatBrain": "local", "mindInitiative": "Often", "mindOnlineConsent": true, "eyesOn": true, "eyesEveryMinutes": 1, "eyesOnlineModel": "fake/vision:free", "eyesBlockedApps": {0} }}'
    try {
        Step 'eyes: the fake is up (127.0.0.1 only); a window of his is in front' {
            Wait-Until { try { Ey-Fake '/_stats' | Out-Null; $true } catch { $false } } 10000 'fake_llm.py did not start'
            Ey-Fake '/_marker?w=image_url' 'POST' | Out-Null
            Ey-Fake '/_marker?w=tool_output' 'POST' | Out-Null   # the block that carries a program's name and words
            $script:eyPlain = Ey-Window 'Sahar CI plain'
            $script:eyWindows += $eyPlain
        }
        Step 'eyes: «عيوني» on — her brain says her eyes are on and ready; the schedule looks by itself' {
            Write-Settings ($eyBase -f '[]')
            Start-Engine
            Send '{"type":"cmd","name":"mind-test-fake","args":{"on":"false","askSeconds":"20"}}' | Out-Null
            & agent-desktop --headed mouse-click --xy '480,420' 2>&1 | Out-Null   # his window in front again (her start took it)
            Wait-Until { $e = Ey; $e.mind -and $e.mind.on -and $e.mind.ready } 30000 'her eyes are not on and ready'
            # Two of its minutes: Windows' first answer about the focused field may come too late in a cold process, and in doubt she does not look
            # until the next one (run 51813879495: refused:unsure, once).
            Wait-Until { [int](Ey).sent -ge 1 } 110000 "the schedule did not look by itself: $((Ey).step)"
            Wait-Until { [int](Ey).seen -ge 1 } 30000 'the glance did not come back'
            $e = Ey
            if ($e.kind -ne 'code') { throw "the kind did not come back: $($e.kind)" }
            if ($e.mind.test.pictures -lt 1) { throw 'no picture reached her brain' }
            if ($e.mind.test.width -gt 768 -or $e.mind.test.height -gt 768 -or $e.mind.test.bytes -le 0) { throw "the picture is not small: $($e.mind.test.width)x$($e.mind.test.height)" }
            if ((Ey-Log) -notmatch 'eyes: saw code → saw\.new') { throw 'her heart did not hear «saw.new»' }
            Ey-Her 'eyes-glance'
        }
        Step 'eyes: the same picture is never asked about twice' {
            $before = Ey-Pictures
            $r = (Send '{"type":"cmd","name":"eyes-look-now"}').error
            if ($r -ne 'result=look') { throw "eyes-look-now: $r" }
            Wait-Until { $m = (Ey).mind; $m -and $m.same -ge 1 } 30000 'the same picture went to her brain again'
            if ((Ey-Pictures) -ne $before) { throw 'the same picture went to her brain again' }
        }
        Step 'eyes: never a bank page, a private window, his blocked app or a focused password field (nothing captured)' {
            $before = Ey-Pictures
            foreach ($case in @(@('Online Banking - Sahar CI', 'plain', 'bank'), @('InPrivate notes - Sahar CI', 'plain', 'private'), @('Sahar CI password', 'password', 'password-field'))) {
                $w = Ey-Window $case[0] $case[1]
                $script:eyWindows += $w
                $r = (Send '{"type":"cmd","name":"eyes-verdict"}').error
                if ($r -ne "reason=$($case[2])") { throw "$($case[0]): $r (want $($case[2]))" }
                $r = (Send '{"type":"cmd","name":"eyes-look-now"}').error
                if ($r -ne "result=refused:$($case[2])") { throw "$($case[0]): $r" }
                $w.Kill(); $w.WaitForExit(5000) | Out-Null
            }
            & agent-desktop --headed mouse-click --xy '480,420' 2>&1 | Out-Null
            Write-Settings ($eyBase -f '["pwsh"]')
            Reload-Settings | Out-Null
            Wait-Until { (Send '{"type":"cmd","name":"eyes-verdict"}').error -eq 'reason=blocked' } 10000 'his blocked app was not refused'
            Write-Settings ($eyBase -f '[]')
            Reload-Settings | Out-Null
            Start-Sleep -Seconds 2
            if ((Ey-Pictures) -ne $before) { throw 'a refused window was captured' }
            $by = (Ey).refusedBy
            foreach ($r in 'bank', 'private', 'password-field') { if ($by -notmatch "${r}:") { throw "no refusal counted for $r ($by)" } }
        }
        Step 'eyes: a stuck screen on two glances in a row raises «saw.stuck»' {
            $w = Ey-Window 'Sahar CI blink' 'blink'
            $script:eyWindows += $w
            Send ('{"type":"cmd","name":"eyes-script","args":{"glance":' + ('{"kind":"code","stuck":true,"note":"ci stuck note"}' | ConvertTo-Json) + '}}') | Out-Null
            foreach ($i in 1..2) {
                $seen = [int](Ey).seen
                Start-Sleep -Milliseconds 700
                $r = (Send '{"type":"cmd","name":"eyes-look-now"}').error
                if ($r -ne 'result=look') { throw "glance $($i): $r" }
                Wait-Until { [int](Ey).seen -gt $seen } 30000 "glance $i did not come back"
            }
            Wait-Until { (Ey-Log) -match 'eyes: saw code stuck → [a-z.,]*saw\.stuck' } 10000 'no «saw.stuck»'
            if ((Ey-Log) -notmatch 'eyes: (said a line \(saw\.stuck\)|line held \()') { throw 'her line about it was neither said nor held by the gate' }
            Ey-Her 'eyes-stuck'
            Send ('{"type":"cmd","name":"eyes-script","args":{"glance":' + ('{"kind":"code","stuck":false,"note":"ci glance"}' | ConvertTo-Json) + '}}') | Out-Null
            $w.Kill(); $w.WaitForExit(5000) | Out-Null
            & agent-desktop --headed mouse-click --xy '480,420' 2>&1 | Out-Null
        }
        Step 'eyes: «شو عالشاشة؟» looks deeper, locally, at the window he is on' {
            $before = Ey-Pictures
            Ey-Chat 'شو عالشاشة؟'
            Wait-Until { (Ey-Log) -match 'eyes: deep look answered \(local\)' } 60000 'the deep look did not answer'
            $m = (Ey).mind
            if ($m.deep -lt 1 -or (Ey-Pictures) -le $before) { throw 'no deep picture reached her brain' }
            if ($m.test.width -gt 1280 -or $m.test.height -gt 1280) { throw "the deep picture is too big: $($m.test.width)x$($m.test.height)" }
            if ((Ey-Pictures-Online) -ne 0) { throw 'a local look went online' }
            # 24/12: the program's name and the words of the window ('Sahar CI window') went to her local brain with it (numbers only in the log)
            $line = @(Get-Content (Join-Path $eyHome 'mind.log') -Encoding utf8 | Where-Object { $_ -match 'eyes: deep local ok' })[-1]
            if ($line -notmatch 'named=1 read=[1-9]') { throw "her brain got no name or no words with the picture: $line" }
            Start-Sleep -Milliseconds 600
            Ey-Her 'eyes-deep-local'
            Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        }
        Step 'eyes: online only with his yes — «لا» sends nothing, «إي، اليوم كله» sends it and covers the day' {
            Send ('{"type":"cmd","name":"mind-online","args":{"op":"key","provider":"openrouter","key64":"' + (T64 'good-openrouter') + '"}}') | Out-Null
            Wait-Until { $m = (Ey).mind; $m -and $m.onlineReady } 20000 'the online vision model is not ready'
            Ey-Chat 'شو عالشاشة؟ أونلاين'
            Wait-Until { $p = Kv 'debug-panel'; $p.open -eq 'true' -and $p.kind -eq 'eyes-online' } 15000 'she did not ask before going online'
            Start-Sleep -Milliseconds 500
            Ey-Her 'eyes-online-ask'
            # CI 46430663143: a quiet ask ignores a click in its first 800 ms on screen (the panel's guard): wait it out.
            Start-Sleep -Milliseconds 1500
            Send '{"type":"cmd","name":"panel-click","args":{"id":"no"}}' | Out-Null
            Wait-Until { (Ey-Log) -match 'eyes: online no' } 10000 'her «لا» was not taken'
            Start-Sleep -Seconds 2
            if ((Ey-Pictures-Online) -ne 0) { throw 'a picture went online after «لا»' }
            Ey-Chat 'شو عالشاشة؟ أونلاين'
            Wait-Until { $p = Kv 'debug-panel'; $p.open -eq 'true' -and $p.kind -eq 'eyes-online' } 15000 'she did not ask again (no yes yet today)'
            Start-Sleep -Milliseconds 2000
            Send '{"type":"cmd","name":"panel-click","args":{"id":"yes"}}' | Out-Null
            Wait-Until { (Ey-Log) -match 'eyes: deep look answered \(online\)' } 60000 'the online look did not answer'
            if ((Ey-Pictures-Online) -ne 1) { throw "pictures online: $(Ey-Pictures-Online) (want 1)" }
            Ey-Chat 'شو عالشاشة؟ أونلاين'
            Wait-Until { (Ey-Pictures-Online) -eq 2 } 60000 'the second online look of the day did not go'
            if ((Kv 'debug-panel').kind -eq 'eyes-online') { throw 'she asked again the same day' }
            $h = (Ey-Fake '/_stats').hits
            if ($h.PSObject.Properties['tool_output'] -and [int]$h.tool_output -ne 0) { throw "a program's name or a window's words went online" }
            if (@(Get-Content (Join-Path $eyHome 'mind.log') -Encoding utf8 | Where-Object { $_ -match 'eyes: deep online ok' -and $_ -notmatch 'named=0 read=0' }).Count) { throw 'the online look carried a name or words' }
            Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        }
        Step 'eyes: «وقّف عيوني» — paused she does not look; back, she does' {
            $r = Send '{"type":"cmd","name":"eyes-pause","args":{"minutes":"60"}}'
            if (-not $r.ok) { throw "pause: $($r.error)" }
            Wait-Until { (Ey).paused -eq 'true' } 10000 'not paused'
            Start-Sleep -Seconds 12
            if ((Ey).step -ne 'paused') { throw "the schedule did not stop: $((Ey).step)" }
            Send '{"type":"cmd","name":"eyes-pause","args":{"minutes":"0"}}' | Out-Null
            Wait-Until { (Ey).paused -eq 'false' } 10000 'not back'
        }
        Step 'eyes: «عيوني» on «عقلي» (light, dark)' {
            Start-SettingsApp | Out-Null
            SNav 'brain'
            Wait-Until { (Js "!!document.getElementById('eyes-on')") -eq $true } 15000 'no «عيوني» section'
            if ((Js "document.getElementById('eyes-on').getAttribute('aria-checked')") -ne 'true') { throw 'the eyes switch is not on' }
            Wait-Until { (SText '#eyes-file-state') -ne '' } 10000 'the vision file state is not shown'
            if ((SText '#eyes-never') -notmatch 'ما بتنحفظ') { throw 'the never-leaves line is missing' }
            Js "document.getElementById('eyes-title').scrollIntoView({block:'start'}); window.scrollBy(0, -24); true" | Out-Null
            foreach ($theme in 'light', 'dark') {
                SOk 'emulate' ('{"theme":"' + $theme + '"}')
                Start-Sleep -Milliseconds 600
                Capture "app-brain-eyes-$theme"
            }
            SOk 'emulate' '{"theme":""}'
            SClick '#eyes-pause-hour'
            Wait-Until { (SText '#eyes-paused') -ne '' } 10000 'the page did not show the pause'
            SClick '#eyes-resume'
            Wait-Until { (Ey).paused -eq 'false' } 10000 'the page did not resume her eyes'
        }
        Step 'eyes: no log holds a title, a note, her words about the screen or a picture' {
            $files = (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log'), (Join-Path $env:LOCALAPPDATA 'Sahar\settings.log'), (Join-Path $eyHome 'mind.log')
            foreach ($f in $files) {
                if (-not (Test-Path $f)) { continue }
                $bad = @(Get-Content $f -Encoding utf8 | Where-Object { $_ -match 'Sahar CI|Banking|InPrivate|ci glance|ci stuck|جواب CI|شايفة شباك|eyes:.*(pwsh|PowerShell)|أهلين|good-openrouter|iVBORw0|data:image' })
                if ($bad.Count) { throw "$(Split-Path $f -Leaf) holds what it must not:`n      $($bad -join "`n      ")" }
            }
            if ((Get-Content (Join-Path $eyHome 'mind.log') -Raw) -notmatch 'eyes: glance ok kind=code') { throw 'her eyes did not log the kind of what they saw' }
            if (@(Get-ChildItem $eyHome -Recurse -File -Include '*.png', '*.bmp', '*.jpg' -ErrorAction SilentlyContinue).Count) { throw 'a picture was written to disk' }
        }
    }
    finally {
        Stop-SettingsApp
        Stop-Engine
        foreach ($w in $script:eyWindows) { if ($w -and -not $w.HasExited) { $w.Kill() } }
        Get-Process -Name 'Sahar.Mind' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        if ($fake -and -not $fake.HasExited) { $fake.Kill() }
        Copy-Item (Join-Path $eyHome 'mind.log') (Join-Path $Out 'mind-eyes.log') -ErrorAction SilentlyContinue
        Remove-Item Env:SAHAR_MIND_HOME, Env:SAHAR_MIND_SCRIPT, Env:SAHAR_MIND_ONLINE_BASE -ErrorAction SilentlyContinue
        if ($kept) { Set-Content -Path $script:SettingsFile -Value $kept -Encoding UTF8 } else { Remove-Item $script:SettingsFile -ErrorAction SilentlyContinue }
        Remove-Item -Recurse -Force $eyHome -ErrorAction SilentlyContinue
    }
}
