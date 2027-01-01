# UI tests for the engine on a real Windows desktop (GitHub windows-latest).
# Stages build on each other; later plans add stages after "smoke".
param(
    [ValidateSet('smoke', 'idle', 'gallery', 'motion', 'events', 'perf', 'life', 'menu', 'senses', 'prayer', 'games', 'shell', 'face', 'settings', 'activities', 'mind', 'install', 'look', 'diag', 'bubble', 'persona', 'quranbar', 'voice', 'eyes', 'journal', 'jarvis', 'learn', 'reach', 'find', 'door', 'mindeval')][string[]]$Stage = @('smoke'),
    [string]$Exe = "$PSScriptRoot\..\..\artifacts\engine\Sahar.Engine.exe",
    [string]$Out = "$PSScriptRoot\..\..\artifacts\ui",
    [string]$Setup = "$PSScriptRoot\..\..\artifacts\installer"
)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$Exe = (Resolve-Path $Exe).Path
$script:failures = @()

function Step([string]$name, [scriptblock]$body) {
    Write-Host "--- $name"
    try { & $body; Write-Host "    ok" }
    catch { Write-Host "    FAIL: $_"; $script:failures += "${name}: $_" }
}

function Send([string]$json) {
    $reply = & "$PSScriptRoot\pipe.ps1" -Line $json
    Write-Host "    -> $json`n    <- $reply"
    if (-not $reply) { throw "no reply to $json" }
    $reply | ConvertFrom-Json
}

function Wait-Pipe([int]$seconds) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path '\\.\pipe\sahar') { return }
        Start-Sleep -Milliseconds 100
    }
    throw "pipe 'sahar' did not appear within $seconds s"
}

function Start-Engine([string[]]$Extra = @(), [switch]$Now) {
    $script:engine = Start-Process -FilePath $Exe -ArgumentList (@('--test-mode', '--capturable') + $Extra) -PassThru
    Wait-Pipe 5
    if ($Now) { return }   # a step that watches her first seconds (the hello at boot)
    # 0.16: her surface host warms up a moment after she starts (WebView2 starting can move the keyboard focus on a
    # fresh runner): the stage goes on once it is ready, so no keystroke of a test lands in between.
    $deadline = (Get-Date).AddSeconds(90)
    do {
        $r = Send '{"type":"cmd","name":"surface-debug"}'
        if ($r.ok -and $r.error -match 'connected=true') { break }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    Start-Sleep -Milliseconds 300
}

function Stop-Engine {
    if ($script:engine -and -not $script:engine.HasExited) {
        try { Send '{"type":"cmd","name":"quit"}' | Out-Null } catch { }
        if (-not $script:engine.WaitForExit(3000)) { $script:engine.Kill() }
    }
}

function Screenshot([string]$name) {
    $path = Join-Path $Out $name
    & agent-desktop screenshot --screen 0 $path | Out-Null
    if (-not (Test-Path $path)) { throw "screenshot $name was not written" }
    $path
}

Add-Type -AssemblyName System.Drawing
function Pixel([string]$path, [int]$x, [int]$y) {
    $bmp = [System.Drawing.Bitmap]::new($path)
    try { $bmp.GetPixel($x, $y) } finally { $bmp.Dispose() }
}

# Calm body colour (palette.json "Calm".mid) and how far a sampled pixel may be from it.
$CalmMid = @{ R = 0xF1; G = 0xEC; B = 0xFF }
function Assert-Body([string]$shot, [string]$baseline, $state) {
    # Upper body, between the leaf and the eyes: only the body gradient is drawn there.
    $x = [int]($state.x + $state.width / 2)
    $y = [int]($state.y + $state.height * 0.25)
    $p = Pixel $shot $x $y
    $b = Pixel $baseline $x $y
    Write-Host "    pixel ($x,$y) = $($p.R),$($p.G),$($p.B); wallpaper = $($b.R),$($b.G),$($b.B)"
    foreach ($c in 'R', 'G', 'B') {
        if ([math]::Abs($p.$c - $CalmMid[$c]) -gt 40) { throw "body pixel $c=$($p.$c) is not near Calm mid $($CalmMid[$c])" }
    }
    $diff = [math]::Abs($p.R - $b.R) + [math]::Abs($p.G - $b.G) + [math]::Abs($p.B - $b.B)
    if ($diff -lt 30) { throw "body pixel equals the wallpaper (diff $diff): Sahar is not drawn" }
}

# Expression keys 1–29 in catalog order (src/Sahar.Core/assets/expressions.json).
$ExpressionKeys = @('music', 'claude-working', 'claude-permission', 'claude-done', 'timer-done', 'celebrate', 'rain',
    'battery-low', 'charging', 'download', 'sleep', 'back', 'notification', 'dnd', 'offline', 'online', 'screenshot',
    'copied', 'reminder', 'error', 'hot', 'poked', 'dragged', 'break', 'late-night', 'quran', 'dizzy', 'sick', 'angry')
# 0.22 H2: the heart's 13 faces (ids 30–42; the owner's sheets E4 #77–85, 89, 90, 100 and E3 #60), in catalog order.
# 0.22: her own work states (Core WorkState; sheet E2 #26–35), shown through the test pipe's work-state.
$WorkStates = @('thinking', 'wrote', 'reading', 'searching', 'running', 'long', 'asking', 'done', 'stopped', 'new')
$HeartFaceKeys = @('loves-you', 'sad', 'bored', 'surprised', 'scared', 'proud', 'shy', 'laughing', 'wink', 'thinking', 'singing',
    'missed-you', 'worried')
# 0.25 «حياتها»: the 33 life faces (ids 53–85; the owner's sheets E3 #51–59, 61–75 and E4 #91–99), in catalog order.
$LifeFaceKeys = @('morning', 'noon', 'asr', 'maghrib', 'midnight', 'week-start', 'friday', 'weekend', 'work-hour',
    'sunny', 'cloudy', 'snow', 'windy', 'storm', 'heat', 'freezing', 'rainbow',
    'watching', 'gaming', 'podcast', 'sad-song', 'upbeat-song', 'song-ended', 'reading',
    'birthday', 'ramadan', 'iftar', 'suhoor', 'eid', 'new-year', 'big-day', 'one-year', 'first-hello')

function Crop([string]$path, [int]$cx, [int]$cy, [int]$size, [string]$to) {
    $src = [System.Drawing.Bitmap]::new($path)
    try {
        $dst = [System.Drawing.Bitmap]::new($size, $size)
        $g = [System.Drawing.Graphics]::FromImage($dst)
        $g.DrawImage($src, [System.Drawing.Rectangle]::new(0, 0, $size, $size),
            [System.Drawing.Rectangle]::new($cx - $size / 2, $cy - $size / 2, $size, $size), [System.Drawing.GraphicsUnit]::Pixel)
        $g.Dispose()
        $dst.Save($to, [System.Drawing.Imaging.ImageFormat]::Png)
        $dst.Dispose()
    }
    finally { $src.Dispose() }
}

function Contact-Sheet([string[]]$tiles, [int]$columns, [int]$size, [string]$to) {
    $rows = [math]::Ceiling($tiles.Count / $columns)
    $sheet = [System.Drawing.Bitmap]::new($columns * $size, $rows * $size)
    $g = [System.Drawing.Graphics]::FromImage($sheet)
    $font = [System.Drawing.Font]::new('Segoe UI', 11)
    for ($i = 0; $i -lt $tiles.Count; $i++) {
        $img = [System.Drawing.Image]::FromFile($tiles[$i])
        $x = ($i % $columns) * $size; $y = [math]::Floor($i / $columns) * $size
        $g.DrawImage($img, $x, $y, $size, $size)
        $g.DrawString([System.IO.Path]::GetFileNameWithoutExtension($tiles[$i]), $font, [System.Drawing.Brushes]::White, $x + 6, $y + 4)
        $img.Dispose()
    }
    $g.Dispose()
    $sheet.Save($to, [System.Drawing.Imaging.ImageFormat]::Png)
    $sheet.Dispose()
}

Add-Type -AssemblyName System.Windows.Forms
$Work = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea

$MotionKinds = @('Wander', 'Hover', 'PeekTaskbar', 'EyesFollow', 'Drag', 'Throw', 'LandAndSit', 'SleepInCorner',
    'Wake', 'FullscreenHide', 'PerchWindow', 'CelebrateLoop')

function State { (Send '{"type":"cmd","name":"state"}').state }

# 0.16: her bubble stays 8 s plus 60 ms a character (at most 14 s); waits until it has gone.
function Wait-NoSpeech([int]$ms = 15000) {
    $deadline = (Get-Date).AddMilliseconds($ms)
    while ((Send '{"type":"cmd","name":"debug-speech"}').error -match 'showing=true' -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 200 }
    if ((Send '{"type":"cmd","name":"debug-speech"}').error -match 'showing=true') { throw "her bubble stayed past $ms ms" }
}

function Assert-TopLeftInWork($st, [string]$what) {
    if ($null -eq $st) { throw "$what`: the engine did not answer in time (its own thread was held)" }
    if ($st.x -lt $Work.Left -or $st.y -lt $Work.Top -or $st.x -gt $Work.Right -or $st.y -gt $Work.Bottom) {
        throw "$what at ($($st.x),$($st.y)) is outside the work area $Work"
    }
}

function Assert-BodyInWork($st, [string]$what) {
    $t = 2
    if ($st.x -lt $Work.Left - $t -or $st.y -lt $Work.Top - $t -or
        $st.x + $st.width -gt $Work.Right + $t -or $st.y + $st.height -gt $Work.Bottom + $t) {
        throw "$what body ($($st.x),$($st.y) $($st.width)x$($st.height)) is not inside the work area $Work"
    }
}

function Post([string]$name) {
    $r = Send ('{"type":"event","name":"' + $name + '"}')
    if (-not $r.ok) { throw "event $name not ok: $($r.error)" }
    $r
}

function Wait-State([scriptblock]$cond, [int]$ms, [string]$what) {
    $deadline = (Get-Date).AddMilliseconds($ms)
    do {
        $st = State
        if (& $cond $st) { return $st }
        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $deadline)
    throw "$what not seen within $ms ms (expression '$($st.expression)', hidden $($st.hidden))"
}

# A window in its own process: 'borderless' covers the whole monitor (like a game), 'maximized' has a caption.
function Start-TestWindow([string]$kind) {
    $script = @"
Add-Type -AssemblyName System.Windows.Forms
`$f = New-Object System.Windows.Forms.Form
`$f.Text = 'Sahar test $kind'
`$f.BackColor = 'DarkSlateBlue'
if ('$kind' -eq 'scene-light') { `$f.BackColor = [System.Drawing.ColorTranslator]::FromHtml('#DCD9E3') }   # the mockups' scenes (0.13)
if ('$kind' -eq 'scene-dark') { `$f.BackColor = [System.Drawing.ColorTranslator]::FromHtml('#0F0E12') }
if ('$kind' -eq 'borderless') { `$f.FormBorderStyle = 'None'; `$f.TopMost = `$true }
if ('$kind' -eq 'seek') {   # 0.16 hide-and-seek: a dark, captioned window she can hide behind
    `$f.StartPosition = 'Manual'; `$f.Location = New-Object System.Drawing.Point(160, 140); `$f.Size = New-Object System.Drawing.Size(620, 440)
    `$f.BackColor = [System.Drawing.ColorTranslator]::FromHtml('#0F0E12')
} elseif ('$kind' -eq 'typing') {
    `$f.StartPosition = 'Manual'; `$f.Location = New-Object System.Drawing.Point(150, 120); `$f.Size = New-Object System.Drawing.Size(560, 380)
    `$t = New-Object System.Windows.Forms.TextBox; `$t.Multiline = `$true; `$t.Dock = 'Fill'; `$t.Font = New-Object System.Drawing.Font('Segoe UI', 14)
    `$f.Controls.Add(`$t)
} else { `$f.WindowState = 'Maximized' }
`$f.Add_Shown({ `$f.Activate() })
[System.Windows.Forms.Application]::Run(`$f)
"@
    $p = Start-Process -FilePath 'pwsh' -ArgumentList '-NoProfile', '-Command', $script -PassThru
    # Wait until the window really exists (a cold pwsh + WinForms start can take several seconds).
    $deadline = (Get-Date).AddSeconds(15)
    do { Start-Sleep -Milliseconds 200; $p.Refresh() } while ($p.MainWindowHandle -eq 0 -and (Get-Date) -lt $deadline)
    if ($p.MainWindowHandle -eq 0) { throw "test window '$kind' did not appear within 15 s" }
    Start-Sleep -Milliseconds 300
    # Windows refuses a new process the foreground while the runner's terminal has it; a real click on the
    # window takes it (Sahar's overlay is click-through, and she sits bottom-right, away from this point).
    $click = if ($kind -eq 'typing') { '430,320' } elseif ($kind -eq 'seek') { '470,360' } else { '120,300' }   # inside the window
    & agent-desktop --headed mouse-click --xy $click 2>&1 | Out-Null
    Start-Sleep -Milliseconds 300
    $p
}

Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class Shell {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")] public static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    public static void TaskbarCreated() { PostMessage((IntPtr)0xFFFF, RegisterWindowMessage("TaskbarCreated"), IntPtr.Zero, IntPtr.Zero); }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int cmd);
    /// Tells Sahar's tray window that Windows is shutting down (WM_ENDSESSION, wParam TRUE).
    public static bool EndSession() { var h = FindWindow("Sahar.Engine", "Sahar tray"); return h != IntPtr.Zero && PostMessage(h, 0x16, (IntPtr)1, IntPtr.Zero); }
}
"@

# Test-mode diagnostics: "generation=N overlayVisible=true|false".
function Retry-Rename([string]$from, [string]$to) {
    for ($try = 1; ; $try++) {
        try { Rename-Item $from (Split-Path $to -Leaf) -ErrorAction Stop; return }
        catch { if ($try -ge 20) { throw }; Start-Sleep -Milliseconds 500 }
    }
}
function Info {
    $r = Send '{"type":"cmd","name":"debug-info"}'
    if (-not $r.ok) { throw "debug-info not ok: $($r.error)" }
    $h = @{}
    foreach ($pair in ($r.error -split ' ')) { $k, $v = $pair -split '=', 2; $h[$k] = $v }
    $h
}

function Wait-Overlay([string]$visible, [int]$ms, [string]$what) {
    $deadline = (Get-Date).AddMilliseconds($ms)
    do {
        if ((Info).overlayVisible -eq $visible) { return }
        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $deadline)
    throw $what
}

# Test-mode life diagnostics: "level=… next=… last=… typing=… video=… actions=N weights=Wander:1.00,…".
function Life {
    $r = Send '{"type":"cmd","name":"debug-life"}'
    if (-not $r.ok) { throw "debug-life not ok: $($r.error)" }
    $h = @{}
    foreach ($pair in ($r.error -split ' ')) { $k, $v = $pair -split '=', 2; $h[$k] = $v }
    $h
}

function Weight($life, [string]$action) {
    foreach ($w in ($life.weights -split ',')) { $n, $v = $w -split ':'; if ($n -eq $action) { return [double]$v } }
    1.0
}

function Save-Log {
    $log = Join-Path $env:LOCALAPPDATA 'Sahar\engine.log'
    if (Test-Path $log) { Copy-Item $log (Join-Path $Out 'engine.log') -Force }
}

function Stage-Smoke {
    Step 'start engine' { Start-Engine }

    Step 'state replies ok' {
        $r = Send '{"type":"cmd","name":"state"}'
        if (-not $r.ok) { throw "state not ok: $($r.error)" }
        if ($null -eq $r.state) { throw 'state missing' }
        if ($r.state.workingSetBytes -le 0) { throw 'workingSetBytes not reported' }
    }

    Step 'unknown command is rejected' {
        $r = Send '{"type":"cmd","name":"no-such-command"}'
        if ($r.ok) { throw 'unknown command answered ok' }
    }

    Step 'garbage line is rejected, pipe survives' {
        $r = Send 'not json'
        if ($r.ok) { throw 'garbage answered ok' }
        $r = Send '{"type":"cmd","name":"state"}'
        if (-not $r.ok) { throw 'state not ok after garbage' }
    }

    Step 'second instance exits with code 3' {
        $second = Start-Process -FilePath $Exe -ArgumentList '--test-mode' -PassThru
        if (-not $second.WaitForExit(5000)) { $second.Kill(); throw 'second instance kept running' }
        if ($second.ExitCode -ne 3) { throw "second instance exit code $($second.ExitCode)" }
    }

    Step 'screenshot' { Screenshot 'smoke.png' | Out-Null }

    Step 'an exception in a motion tick does not end the engine' {
        $r = Send '{"type":"cmd","name":"debug-throw-in-tick"}'
        if (-not $r.ok) { throw "debug-throw-in-tick not ok: $($r.error)" }
        Start-Sleep -Milliseconds 500
        if ($script:engine.HasExited) { throw "engine exited with $($script:engine.ExitCode)" }
        if (-not (Send '{"type":"cmd","name":"state"}').ok) { throw 'state not ok after the exception' }
    }

    Step 'quit exits with code 0 within 3 s' {
        $r = Send '{"type":"cmd","name":"quit"}'
        if (-not $r.ok) { throw 'quit not ok' }
        if (-not $script:engine.WaitForExit(3000)) { throw 'engine still running 3 s after quit' }
        if ($script:engine.ExitCode -ne 0) { throw "engine exit code $($script:engine.ExitCode)" }
    }

    Step 'a run that ends without exit is noticed at the next start' {
        $log = Join-Path $env:LOCALAPPDATA 'Sahar\engine.log'
        Start-Engine
        Start-Sleep -Milliseconds 300
        $lines = Get-Content $log; $i = ($lines | Select-String '^\S+ \S+ start ' | Select-Object -Last 1).LineNumber
        if (($lines[($i - 1)..($i + 2)] -join "`n") -match 'previous run ended without exit') { throw 'a clean quit was reported as a crash' }
        $script:engine.Kill(); $script:engine.WaitForExit(3000) | Out-Null
        Start-Engine
        Start-Sleep -Milliseconds 300
        $tail = (Get-Content $log)[-15..-1] -join "`n"
        if ($tail -notmatch 'previous run ended without exit \(last line \d{4}-\d{2}-\d{2} [0-9:.]+\)') { throw "no crash note after a kill:`n$tail" }
        Stop-Engine
    }
    Step 'Rubik is loaded' {
        Start-Engine
        $f = Kv 'debug-font'
        Stop-Engine
        if ($f.rubik -ne 'true' -or $f.families -ne '1' -or $f.gdi -ne 'true') { throw "fonts: rubik=$($f.rubik) families=$($f.families) gdi=$($f.gdi)" }
    }
}

function Stage-Idle {
    $script:baseline = $null
    $script:state = $null
    Step 'baseline screenshot (no engine)' { $script:baseline = Screenshot 'idle-baseline.png' }
    Step 'start engine' { Start-Engine }
    Step 'pose at (500,400)' {
        $r = Send '{"type":"cmd","name":"pose","args":{"x":"500","y":"400"}}'
        if (-not $r.ok) { throw "pose not ok: $($r.error)" }
        $script:state = (Send '{"type":"cmd","name":"state"}').state
        if ($script:state.width -le 0) { throw 'body has no size' }
    }
    Step 'Sahar is drawn' {
        Start-Sleep -Milliseconds 1500
        Assert-Body (Screenshot 'idle.png') $script:baseline $script:state
    }
    Step 'the night sky shows inside her (and goes when turned off)' {
        function Sum3([string]$shot, [int]$x, [int]$y) {
            $t = 0; $blue = 0; $red = 0
            foreach ($dx in -1..1) { foreach ($dy in -1..1) { $p = Pixel $shot ($x + $dx) ($y + $dy); $t += $p.R + $p.G + $p.B; $blue += $p.B; $red += $p.R } }
            @{ Sum = [int]($t / 9); Blue = $blue / 9; Red = $red / 9 }
        }
        $st = $script:state
        # Rig point (96,190): well inside the wash and her lower body, clear of the hem's dip at the centre and of the
        # inner stars, so a float or bob of a few pixels never moves the sample off her.
        $lx = [int]($st.x + $st.width * 0.35); $ly = [int]($st.y + $st.height * 0.857)
        $ux = [int]($st.x + $st.width / 2); $uy = [int]($st.y + $st.height * 0.25)
        $shot = Screenshot 'idle-night.png'
        $low = Sum3 $shot $lx $ly; $up = Sum3 $shot $ux $uy
        Write-Host "    lower body $($low.Sum) (R $([int]$low.Red) B $([int]$low.Blue)); upper body $($up.Sum)"
        if ($low.Sum -gt $up.Sum - 70) { throw "no night inside her: lower $($low.Sum) vs upper $($up.Sum)" }
        if ($low.Blue -lt $low.Red) { throw 'the night is not lavender (Calm)' }
        $settings = Join-Path $env:APPDATA 'Sahar\settings.json'
        $saved = if (Test-Path $settings) { Get-Content $settings -Raw } else { $null }
        try {
            Stop-Engine
            New-Item -ItemType Directory -Force -Path (Split-Path $settings) | Out-Null
            Set-Content $settings '{"innerStars": false}'
            Start-Engine
            Send '{"type":"cmd","name":"pose","args":{"x":"500","y":"400"}}' | Out-Null
            Start-Sleep -Milliseconds 1500
            $off = Sum3 (Screenshot 'idle-night-off.png') $lx $ly
            Write-Host "    lower body without the sky $($off.Sum)"
            if ($off.Sum -lt $low.Sum + 25) { throw "turning the stars off did not remove the night: $($off.Sum) vs $($low.Sum)" }
        }
        finally {
            Stop-Engine
            if ($null -ne $saved) { Set-Content $settings $saved -NoNewline } else { Remove-Item $settings -ErrorAction SilentlyContinue }
            Start-Engine
            Send '{"type":"cmd","name":"pose","args":{"x":"500","y":"400"}}' | Out-Null
            Start-Sleep -Milliseconds 800
        }
    }
    Step 'Sahar survives a lost graphics device' {
        $r = Send '{"type":"cmd","name":"debug-device-lost"}'
        if (-not $r.ok) { throw "debug-device-lost not ok: $($r.error)" }
        Start-Sleep -Milliseconds 1000
        Assert-Body (Screenshot 'idle-after-device-lost.png') $script:baseline $script:state
    }
    Step 'a GPU removed at rest is noticed and she is redrawn' {
        $before = [int](Info).generation
        $r = Send '{"type":"cmd","name":"debug-simulate-device-removed"}'
        if (-not $r.ok) { throw "debug-simulate-device-removed not ok: $($r.error)" }
        Start-Sleep -Milliseconds 2500
        $after = [int](Info).generation
        if ($after -le $before) { throw "device generation stayed ${before}: removal not detected without a draw" }
        Assert-Body (Screenshot 'idle-after-device-removed.png') $script:baseline $script:state
    }
    Step 'after a display change she is back inside the work area' {
        Send '{"type":"cmd","name":"pose","args":{"x":"5000","y":"3000"}}' | Out-Null
        $r = Send '{"type":"cmd","name":"debug-display-changed"}'
        if (-not $r.ok) { throw "debug-display-changed not ok: $($r.error)" }
        Start-Sleep -Milliseconds 300
        Assert-BodyInWork (State) 'after display change'
    }
    Step 'memory under 60 MB' {
        $ws = (Send '{"type":"cmd","name":"state"}').state.workingSetBytes
        Write-Host "    working set $([math]::Round($ws / 1MB, 1)) MB"
        if ($ws -gt 60MB) { throw "working set $ws bytes" }
    }
    Stop-Engine
}

function Stage-Gallery {
    $dir = Join-Path $Out 'gallery'
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $script:tiles = @()
    Step 'start engine' { Start-Engine }
    Step 'pose at (400,250)' {
        $r = Send '{"type":"cmd","name":"pose","args":{"x":"400","y":"250"}}'
        if (-not $r.ok) { throw "pose not ok: $($r.error)" }
    }
    for ($i = 0; $i -lt $ExpressionKeys.Count; $i++) {
        $key = $ExpressionKeys[$i]
        $n = '{0:D2}-{1}' -f ($i + 1), $key
        Step "expression $n" {
            $r = Send ('{"type":"cmd","name":"expression","args":{"key":"' + $key + '"}}')
            if (-not $r.ok) { throw "expression $key not ok: $($r.error)" }
            Start-Sleep -Milliseconds 700
            $st = (Send '{"type":"cmd","name":"state"}').state
            if ($st.expression -ne $key) { throw "state.expression is '$($st.expression)', expected '$key'" }
            $shot = Screenshot "gallery-full.png"
            $tile = Join-Path $dir "$n.png"
            Crop $shot ([int]($st.x + $st.width / 2)) ([int]($st.y + $st.height / 2 - 20)) 260 $tile
            $script:tiles += $tile
        }
    }
    Step 'unknown expression is rejected' {
        $r = Send '{"type":"cmd","name":"expression","args":{"key":"no-such-face"}}'
        if ($r.ok) { throw 'unknown expression answered ok' }
        if ($r.error -ne 'unknown expression') { throw "error was '$($r.error)'" }
    }
    Step 'contact sheet' { Contact-Sheet $script:tiles 5 260 (Join-Path $Out 'gallery.png') }
    # 0.22 H2: each of the 13 heart faces on her, cropped, then one contact sheet (gallery-heart.png) for the owner.
    $heartDir = Join-Path $Out 'gallery-heart'
    New-Item -ItemType Directory -Force -Path $heartDir | Out-Null
    $script:heartTiles = @()
    for ($i = 0; $i -lt $HeartFaceKeys.Count; $i++) {
        $key = $HeartFaceKeys[$i]
        $n = '{0:D2}-{1}' -f ($i + 30), $key
        Step "heart face $n" {
            $r = Send ('{"type":"cmd","name":"expression","args":{"key":"' + $key + '"}}')
            if (-not $r.ok) { throw "expression $key not ok: $($r.error)" }
            Start-Sleep -Milliseconds 900   # the face's blink swap and the moon's glyph
            $st = (Send '{"type":"cmd","name":"state"}').state
            if ($st.expression -ne $key) { throw "state.expression is '$($st.expression)', expected '$key'" }
            $shot = Screenshot "gallery-full.png"
            $tile = Join-Path $heartDir "$n.png"
            Crop $shot ([int]($st.x + $st.width / 2)) ([int]($st.y + $st.height / 2 - 20)) 260 $tile
            $script:heartTiles += $tile
        }
    }
    Step 'heart faces contact sheet' {
        if ($script:heartTiles.Count -ne 13) { throw "heart face tiles: $($script:heartTiles.Count)" }
        Contact-Sheet $script:heartTiles 5 260 (Join-Path $Out 'gallery-heart.png')
    }
    # 0.22: her 10 work states through the work-state door (each its sheet face, E2 #26–35), then one contact sheet.
    $workDir = Join-Path $Out 'gallery-work'
    New-Item -ItemType Directory -Force -Path $workDir | Out-Null
    $script:workTiles = @()
    for ($i = 0; $i -lt $WorkStates.Count; $i++) {
        $ws = $WorkStates[$i]
        $n = '{0:D2}-{1}' -f ($i + 26), $ws
        Step "work state $n" {
            $r = Send ('{"type":"cmd","name":"work-state","args":{"state":"' + $ws + '"}}')
            if (-not $r.ok) { throw "work-state $ws not ok: $($r.error)" }
            Start-Sleep -Milliseconds 900
            $st = (Send '{"type":"cmd","name":"state"}').state
            if ($st.expression -ne "work-$ws") { throw "state.expression is '$($st.expression)', expected 'work-$ws'" }
            $shot = Screenshot "gallery-full.png"
            $tile = Join-Path $workDir "$n.png"
            Crop $shot ([int]($st.x + $st.width / 2)) ([int]($st.y + $st.height / 2 - 20)) 260 $tile
            $script:workTiles += $tile
        }
    }
    Step 'work states: an unknown one is refused; none gives her face back; the contact sheet' {
        $r = Send '{"type":"cmd","name":"work-state","args":{"state":"sleeping"}}'
        if ($r.ok -or $r.error -ne 'unknown work state') { throw "unknown work state answered: ok=$($r.ok) $($r.error)" }
        $r = Send '{"type":"cmd","name":"work-state","args":{"state":"none"}}'
        if ($r.state.expression -like 'work-*') { throw "none kept $($r.state.expression)" }
        if ($script:workTiles.Count -ne 10) { throw "work tiles: $($script:workTiles.Count)" }
        Contact-Sheet $script:workTiles 5 260 (Join-Path $Out 'gallery-work.png')
    }
    # 0.25 «حياتها»: the 33 life faces on her (through life-face, the door her life uses), one contact sheet (gallery-life.png).
    $lifeDir = Join-Path $Out 'gallery-life'
    New-Item -ItemType Directory -Force -Path $lifeDir | Out-Null
    $script:lifeTiles = @()
    for ($i = 0; $i -lt $LifeFaceKeys.Count; $i++) {
        $key = $LifeFaceKeys[$i]
        $n = '{0:D2}-{1}' -f ($i + 53), $key
        Step "life face $n" {
            $r = Send ('{"type":"cmd","name":"life-face","args":{"key":"' + $key + '","seconds":"20"}}')
            if (-not $r.ok) { throw "life-face $key not ok: $($r.error)" }
            Start-Sleep -Milliseconds 1100   # the face's blink swap, the moon's glyph, the first particles
            $st = (Send '{"type":"cmd","name":"state"}').state
            if ($st.expression -ne $key) { throw "state.expression is '$($st.expression)', expected '$key'" }
            $shot = Screenshot "gallery-full.png"
            $tile = Join-Path $lifeDir "$n.png"
            Crop $shot ([int]($st.x + $st.width / 2)) ([int]($st.y + $st.height / 2 - 20)) 260 $tile
            $script:lifeTiles += $tile
        }
    }
    Step 'life faces: an unknown one is refused; the contact sheet' {
        $r = Send '{"type":"cmd","name":"life-face","args":{"key":"rain"}}'
        if ($r.ok -or $r.error -ne 'unknown life face') { throw "unknown life face answered: ok=$($r.ok) $($r.error)" }
        if ($script:lifeTiles.Count -ne 33) { throw "life tiles: $($script:lifeTiles.Count)" }
        Contact-Sheet $script:lifeTiles 6 260 (Join-Path $Out 'gallery-life.png')
    }
    Stop-Engine
}

# ---- 0.10a soul: motion seen in pixels (owner ruling 2026-11-10) ----
# Her body's bottom edge in a central column band: the lowest row (from just above her shadow upward) whose pixel is
# at least 250 away (R+G+B) from the same pixel with her moved away (her faint halo stays under 100; her body is ~600). The body bottom is her pivot, so it rises exactly
# as much as she does, whatever her stretch.
function Bottom-Edge([System.Drawing.Bitmap]$bmp, [System.Drawing.Bitmap]$base, $st, [int]$dx = 0, [int]$dy = 0) {
    $x0 = [int]($st.x + $st.width * 0.36) - $dx; $x1 = [int]($st.x + $st.width * 0.64) - $dx
    $yb = [int]($st.y + $st.height + 2) - $dy; $yt = [int]($st.y + $st.height * 0.4) - $dy
    for ($y = $yb; $y -ge $yt; $y--) {
        for ($x = $x0; $x -le $x1; $x += 2) {
            $p = $bmp.GetPixel($x, $y); $b = $base.GetPixel($x + $dx, $y + $dy)
            if ([math]::Abs($p.R - $b.R) + [math]::Abs($p.G - $b.G) + [math]::Abs($p.B - $b.B) -ge 250) { return $y + $dy }
        }
    }
    $null
}
# A capture of a screen rectangle (fast, for a live burst); its pixels are addressed like a full screenshot via $dx/$dy.
function Grab([int]$x, [int]$y, [int]$w, [int]$h) {
    $bmp = [System.Drawing.Bitmap]::new($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($x, $y, 0, 0, [System.Drawing.Size]::new($w, $h), [System.Drawing.CopyPixelOperation]::SourceCopy)
    $g.Dispose()
    $bmp
}
function Soul-Freeze([string]$kv) { Send ('{"type":"cmd","name":"debug-soul-freeze","args":{' + $kv + '}}') }
# A screenshot of her place with her moved away (the backdrop), then her back where she was.
function Backdrop([string]$name) {
    $i = Info
    Send '{"type":"cmd","name":"pose","args":{"x":"1200","y":"650"}}' | Out-Null
    Start-Sleep -Milliseconds 400
    $path = Screenshot $name
    Send ('{"type":"cmd","name":"pose","args":{"x":"' + [int]$i.canvasX + '","y":"' + [int]$i.canvasY + '"}}') | Out-Null
    Start-Sleep -Milliseconds 300
    $path
}

function Stage-Motion {
    $dir = Join-Path $Out 'motion'
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    Step 'start engine' { Start-Engine }
    Step 'pose at (400,250)' {
        $r = Send '{"type":"cmd","name":"pose","args":{"x":"400","y":"250"}}'
        if (-not $r.ok) { throw "pose not ok: $($r.error)" }
    }
    for ($i = 0; $i -lt $MotionKinds.Count; $i++) {
        $kind = $MotionKinds[$i]
        $n = '{0:D2}-{1}' -f ($i + 1), $kind
        Step "motion $n" {
            $r = Send ('{"type":"cmd","name":"motion","args":{"kind":"' + $kind + '"}}')
            if (-not $r.ok) { throw "motion $kind not ok: $($r.error)" }
            if ($r.state.motion -ne $kind) { throw "state.motion is '$($r.state.motion)', expected '$kind'" }
            $frames = Join-Path $dir $n
            New-Item -ItemType Directory -Force -Path $frames | Out-Null
            for ($f = 1; $f -le 6; $f++) {
                Start-Sleep -Milliseconds 250
                $st = State
                Assert-TopLeftInWork $st "$kind frame $f"
                $shot = Screenshot 'motion-full.png'
                Copy-Item $shot (Join-Path $frames "$f.png") -Force
            }
        }
    }
    foreach ($kind in 'PlayWithMoon', 'Curious', 'Dance', 'Breathe', 'OrbitCursor') {
        Step "motion $kind" {
            Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
            Send '{"type":"cmd","name":"pose","args":{"x":"400","y":"250"}}' | Out-Null
            $r = Send ('{"type":"cmd","name":"motion","args":{"kind":"' + $kind + '"}}')
            if (-not $r.ok) { throw "motion $kind not ok: $($r.error)" }
            if ($r.state.motion -ne $kind) { throw "state.motion is '$($r.state.motion)', expected '$kind'" }
            $frames = Join-Path $dir "new-$kind"
            New-Item -ItemType Directory -Force -Path $frames | Out-Null
            for ($f = 1; $f -le 4; $f++) {
                Start-Sleep -Milliseconds 400
                Assert-BodyInWork (State) "$kind frame $f"
                Copy-Item (Screenshot 'motion-full.png') (Join-Path $frames "$f.png") -Force
            }
        }
    }
    $script:moveTimes = @{ FollowCursor = 6; HideBehindWindow = 7.5; Shy = 2.5; StartupEntry = 3; Goodbye = 2; HopIcons = 3.5; Attention = 3.6; NapOnIcon = 3
        Dizzy = 3.6; Angry = 3.2; WalkTaskbar = 10; Stretch = 2.6; Yawn = 2.3; ScratchHead = 2.3; WatchYou = 7.5; HopWindows = 4.5; MoonToss = 2.6; ChaseButterfly = 6.5 }
    foreach ($kind in 'FollowCursor', 'HideBehindWindow', 'Shy', 'StartupEntry', 'Goodbye', 'HopIcons', 'Attention', 'NapOnIcon',
        'Dizzy', 'Angry', 'WalkTaskbar', 'Stretch', 'Yawn', 'ScratchHead', 'WatchYou', 'HopWindows', 'MoonToss', 'ChaseButterfly') {
        Step "motion $kind" {
            $w = $null
            if ($kind -in 'HideBehindWindow', 'WatchYou', 'HopWindows') { $w = Start-TestWindow 'typing' }
            try {
                Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
                Send '{"type":"cmd","name":"pose","args":{"x":"700","y":"250"}}' | Out-Null
                [Mouse]::Move(5, 5)   # pointer away from her
                if ($w) { & agent-desktop --headed mouse-click --xy '430,320' 2>&1 | Out-Null; Start-Sleep -Milliseconds 300 }
                $r = Send ('{"type":"cmd","name":"motion","args":{"kind":"' + $kind + '"}}')
                if (-not $r.ok) { throw "motion $kind not ok: $($r.error)" }
                if ($r.state.motion -ne $kind) { throw "state.motion is '$($r.state.motion)', expected '$kind'" }
                $frames = Join-Path $dir "move-$kind"
                New-Item -ItemType Directory -Force -Path $frames | Out-Null
                $t0 = Get-Date
                $f = 0
                $end = $t0.AddSeconds($script:moveTimes[$kind] + 2)
                $back = $false
                while ((Get-Date) -lt $end) {
                    Start-Sleep -Milliseconds 200
                    $st = State
                    if ($kind -ne 'StartupEntry' -or ((Get-Date) - $t0).TotalSeconds -gt 1.8) { Assert-BodyInWork $st "$kind" }
                    if ($f -lt 2 -and ((Get-Date) - $t0).TotalSeconds -gt (0.4 + $f * 1.2)) {
                        $f++
                        Copy-Item (Screenshot 'motion-full.png') (Join-Path $frames "$f.png") -Force
                    }
                    if ($kind -notin 'Goodbye', 'NapOnIcon' -and $st.motion -eq 'Hover') { $back = $true; break }
                }
                if ($kind -notin 'Goodbye', 'NapOnIcon' -and -not $back) { throw "$kind did not end in Hover (motion '$((State).motion)')" }
                if ($kind -in 'Goodbye', 'NapOnIcon') {
                    if ((State).motion -ne $kind) { throw "$kind ended early: '$((State).motion)'" }
                    Send '{"type":"cmd","name":"motion","args":{"kind":"Wake"}}' | Out-Null
                    Start-Sleep -Seconds 1
                }
            }
            finally { if ($w) { $w.Kill() } }
        }
    }
    # ---- 0.22 her heart's moves (38–47; the owner's sheets M3 #70–74, M4 #76–81): each played, a frame strip each, one sheet ----
    $heartMoves = [ordered]@{ Wiggle = 2.4; Sink = 5.0; Huff = 3.2; Twirl = 3.6; Shiver = 2.5; Hearts = 4.0; Laugh = 2.8; NodYes = 3.2; NodNo = 3.2; Sigh = 4.0 }
    $script:heartStrips = @()
    foreach ($kind in $heartMoves.Keys) {
        Step "heart move $kind (strip)" {
            Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
            Send '{"type":"cmd","name":"pose","args":{"x":"700","y":"300"}}' | Out-Null
            [Mouse]::Move(5, 5)
            Start-Sleep -Milliseconds 500
            $st0 = State
            $r = Send ('{"type":"cmd","name":"motion","args":{"kind":"' + $kind + '"}}')
            if (-not $r.ok) { throw "motion $kind not ok: $($r.error)" }
            if ($r.state.motion -ne $kind) { throw "state.motion is '$($r.state.motion)', expected '$kind'" }
            $secs = $heartMoves[$kind]
            $size = [int]($st0.width * 3.4)
            $dir = Join-Path $Out "heart-move-$kind"; New-Item -ItemType Directory -Force -Path $dir | Out-Null
            $t0 = Get-Date; $tiles = @(); $labels = @()
            for ($i = 0; $i -lt 8; $i++) {
                $at = $secs * $i / 7
                while (((Get-Date) - $t0).TotalSeconds -lt $at) { Start-Sleep -Milliseconds 20 }
                $st = State
                Assert-BodyInWork $st "$kind frame $i"
                $shot = Screenshot 'heart-move-full.png'
                $tile = Join-Path $dir ('{0}.png' -f $i)
                $cy = [int]($st.y + $st.height / 2 + $(if ($kind -eq 'Sink') { $st.height * 0.6 } else { 0 }))
                Crop $shot ([int]($st.x + $st.width / 2)) $cy $size $tile
                $tiles += $tile; $labels += ('+{0:0.0} s' -f ((Get-Date) - $t0).TotalSeconds)
            }
            $strip = [System.Drawing.Bitmap]::new($size * $tiles.Count, $size + 18)
            $g = [System.Drawing.Graphics]::FromImage($strip)
            $g.Clear([System.Drawing.Color]::White)
            $font = [System.Drawing.Font]::new('Segoe UI', 9)
            for ($i = 0; $i -lt $tiles.Count; $i++) {
                $img = [System.Drawing.Image]::FromFile($tiles[$i]); $g.DrawImage($img, $i * $size, 18, $size, $size); $img.Dispose()
                $g.DrawString("$kind $($labels[$i])", $font, [System.Drawing.Brushes]::Gray, $i * $size + 4, 2)
            }
            $g.Dispose()
            $path = Join-Path $Out "heart-move-$kind.png"
            $strip.Save($path, [System.Drawing.Imaging.ImageFormat]::Png); $strip.Dispose()
            $script:heartStrips += $path
            Wait-State { param($s) $s.motion -eq 'Hover' } 6000 "$kind back to hovering" | Out-Null
        }
    }
    Step 'heart moves: one sheet of every strip' {
        if ($script:heartStrips.Count -ne 10) { throw "strips: $($script:heartStrips.Count)" }
        $imgs = @($script:heartStrips | ForEach-Object { [System.Drawing.Image]::FromFile($_) })
        try {
            $w = ($imgs | Measure-Object -Property Width -Maximum).Maximum; $h = ($imgs | Measure-Object -Property Height -Sum).Sum
            $sheet = [System.Drawing.Bitmap]::new([int]$w, [int]$h)
            $g = [System.Drawing.Graphics]::FromImage($sheet); $g.Clear([System.Drawing.Color]::White)
            $y = 0
            foreach ($img in $imgs) { $g.DrawImage($img, 0, $y, $img.Width, $img.Height); $y += $img.Height }
            $g.Dispose(); $sheet.Save((Join-Path $Out 'heart-moves.png'), [System.Drawing.Imaging.ImageFormat]::Png); $sheet.Dispose()
        }
        finally { $imgs | ForEach-Object { $_.Dispose() } }
    }
    # ---- 0.25 «حياتها»: the sheet flights (M2) and the sheet moves (M2–M4), each a frame strip, then one sheet each ----
    function Move-Strip([string]$label, [double]$secs, [string]$cmd, [string]$prefix, [int]$x = 700, [int]$y = 330, [double]$zoom = 3.4, [bool]$inWork = $true) {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Send ('{"type":"cmd","name":"pose","args":{"x":"' + $x + '","y":"' + $y + '"}}') | Out-Null
        [Mouse]::Move(5, 5)
        Start-Sleep -Milliseconds 500
        $st0 = State
        $r = Send $cmd
        if (-not $r.ok) { throw "$label not ok: $($r.error)" }
        $size = [int]($st0.width * $zoom)
        $dir = Join-Path $Out "$prefix-$label"; New-Item -ItemType Directory -Force -Path $dir | Out-Null
        $t0 = Get-Date; $tiles = @(); $labels = @()
        for ($i = 0; $i -lt 8; $i++) {
            $at = $secs * $i / 7
            while (((Get-Date) - $t0).TotalSeconds -lt $at) { Start-Sleep -Milliseconds 20 }
            $st = State
            if ($inWork) { Assert-BodyInWork $st "$label frame $i" }   # #63 peeks from behind the bar: below the work area on purpose
            $shot = Screenshot "$prefix-full.png"
            $tile = Join-Path $dir ('{0}.png' -f $i)
            Crop $shot ([int]($st.x + $st.width / 2)) ([int]($st.y + $st.height / 2)) $size $tile | Out-Null
            $tiles += $tile; $labels += ('+{0:0.0} s' -f ((Get-Date) - $t0).TotalSeconds)
        }
        $strip = [System.Drawing.Bitmap]::new($size * $tiles.Count, $size + 18)
        $g = [System.Drawing.Graphics]::FromImage($strip)
        $g.Clear([System.Drawing.Color]::White)
        $font = [System.Drawing.Font]::new('Segoe UI', 9)
        for ($i = 0; $i -lt $tiles.Count; $i++) {
            $img = [System.Drawing.Image]::FromFile($tiles[$i]); $g.DrawImage($img, $i * $size, 18, $size, $size); $img.Dispose()
            $g.DrawString("$label $($labels[$i])", $font, [System.Drawing.Brushes]::Gray, $i * $size + 4, 2)
        }
        $g.Dispose()
        $path = Join-Path $Out "$prefix-$label.png"
        $strip.Save($path, [System.Drawing.Imaging.ImageFormat]::Png); $strip.Dispose()
        Wait-State { param($s) $s.motion -eq 'Hover' } 8000 "$label back to hovering" | Out-Null
        $path
    }
    function Strips-Sheet([string[]]$strips, [string]$name) {
        $imgs = @($strips | ForEach-Object { [System.Drawing.Image]::FromFile($_) })
        try {
            $w = ($imgs | Measure-Object -Property Width -Maximum).Maximum; $h = ($imgs | Measure-Object -Property Height -Sum).Sum
            $sheet = [System.Drawing.Bitmap]::new([int]$w, [int]$h)
            $g = [System.Drawing.Graphics]::FromImage($sheet); $g.Clear([System.Drawing.Color]::White)
            $y = 0
            foreach ($img in $imgs) { $g.DrawImage($img, 0, $y, $img.Width, $img.Height); $y += $img.Height }
            $g.Dispose(); $sheet.Save((Join-Path $Out $name), [System.Drawing.Imaging.ImageFormat]::Png); $sheet.Dispose()
        }
        finally { $imgs | ForEach-Object { $_.Dispose() } }
    }
    # The 9 re-pinned flights: wide frames (they travel), from the middle of the screen.
    $sheetFlights = [ordered]@{ Zigzag = 6; FigureEight = 6; SpiralUp = 4; Dive = 3.5; Wave = 6; GlideHigh = 9; BigCircle = 7; DashAndStop = 4; FallingLeaf = 5 }
    $script:flightStrips = @()
    foreach ($f in $sheetFlights.Keys) {
        Step "sheet flight $f (strip)" {
            $script:flightStrips += @(Move-Strip $f $sheetFlights[$f] ('{"type":"cmd","name":"motion","args":{"kind":"Wander","flight":"' + $f + '"}}') 'flight' 700 330 3.4)[-1]
        }
    }
    Step 'sheet flights: one sheet of every strip' {
        if ($script:flightStrips.Count -ne 9) { throw "flight strips: $($script:flightStrips.Count)" }
        Strips-Sheet $script:flightStrips 'sheet-flights.png'
    }
    # The 25 sheet moves (48–72) with their seconds (an anchored one adds its 0.8 s glide). Window moves get a target.
    $sheetMoves = [ordered]@{ HighFive = 2.4; Tickle = 2.4; LeanIn = 3; WindowPeek = 5; WindowTop = 4; WindowFollow = 4; TapWindow = 3.6;
        SweepTaskbar = 4.8; PeekStart = 5.7; ByClock = 9.8; Fetch = 3; Pose = 2.4; Letter = 3; RingBell = 3; Umbrella = 8; Charge = 3.6;
        BatteryOut = 6.2; Party = 4; Teleport = 4; Stardust = 4; Pulse = 4; MoonTrail = 5; Bow = 3; HeartStars = 5; Meditate = 12 }
    $script:moveStrips = @()
    foreach ($k in $sheetMoves.Keys) {
        Step "sheet move $k (strip)" {
            $margs = '{"kind":"' + $k + '"'
            if ($k -eq 'WindowPeek') { $margs += ',"tx":"1100","ty":"420"' }
            if ($k -in @('LeanIn', 'TapWindow', 'Tickle', 'HighFive')) { $margs += ',"side":"-1"' }
            $margs += '}'
            $script:moveStrips += @(Move-Strip $k $sheetMoves[$k] ('{"type":"cmd","name":"motion","args":' + $margs + '}') 'sheet-move' 700 330 3.4 ($k -ne 'PeekStart'))[-1]
        }
    }
    Step 'sheet moves: one sheet of every strip; she is back, upright and opaque' {
        if ($script:moveStrips.Count -ne 25) { throw "move strips: $($script:moveStrips.Count)" }
        Strips-Sheet $script:moveStrips[0..12] 'sheet-moves-1.png'
        Strips-Sheet $script:moveStrips[13..24] 'sheet-moves-2.png'
        $soul = Kv 'debug-soul'
        Write-Host "    soul after the moves: $($soul | ConvertTo-Json -Compress)"
    }
    Step 'no hello in test mode unless asked' {
        Stop-Engine
        Start-Engine
        Start-Sleep -Milliseconds 800
        if ((State).motion -eq 'StartupEntry') { throw 'she said hello without --simulate-boot' }
    }
    Step 'the PC just started: she flies in and says hello' {
        Stop-Engine
        Start-Engine @('--simulate-boot') -Now
        Wait-State { param($st) $st.motion -eq 'StartupEntry' } 3000 'hello at start' | Out-Null
        Wait-State { param($st) $st.motion -eq 'Hover' } 6000 'hovering after hello' | Out-Null
    }
    Step 'every flight stays on screen, from every corner' {
        $patterns = 'Zigzag', 'FigureEight', 'SpiralUp', 'Dive', 'Wave', 'GlideHigh', 'BigCircle', 'DashAndStop', 'FallingLeaf', 'TaskbarPatrol'
        $st = State
        $right = $Work.Right - $st.width; $bottom = $Work.Bottom - $st.height
        $corners = @(@($Work.Left, $Work.Top), @($right, $Work.Top), @($Work.Left, $bottom), @($right, $bottom))
        foreach ($p in $patterns) {
            $c = $corners[[array]::IndexOf($patterns, $p) % 4]
            Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
            # pose takes the canvas top-left: shift by the body's offset inside the canvas.
            $i = Info; $s0 = State
            $dx = $s0.x - [double]$i.canvasX; $dy = $s0.y - [double]$i.canvasY
            Send ('{"type":"cmd","name":"pose","args":{"x":"' + [int]($c[0] - $dx) + '","y":"' + [int]($c[1] - $dy) + '"}}') | Out-Null
            $r = Send ('{"type":"cmd","name":"motion","args":{"kind":"Wander","flight":"' + $p + '"}}')
            if (-not $r.ok) { throw "flight $p not ok: $($r.error)" }
            $end = (Get-Date).AddSeconds(11)   # 0.25: the sheet's glide (#30) takes 9 s
            do {
                Start-Sleep -Milliseconds 300
                $st = State
                Assert-BodyInWork $st "flight $p"
            } while ($st.motion -ne 'Hover' -and (Get-Date) -lt $end)
            if ($st.motion -ne 'Hover') { throw "flight $p did not end" }
        }
        Copy-Item (Screenshot 'motion-full.png') (Join-Path $dir 'flights-end.png') -Force
    }
    Step 'unknown motion is rejected' {
        $r = Send '{"type":"cmd","name":"motion","args":{"kind":"Moonwalk"}}'
        if ($r.ok) { throw 'unknown motion answered ok' }
    }
    Step 'throw comes to rest inside the work area' {
        Send '{"type":"cmd","name":"pose","args":{"x":"300","y":"200"}}' | Out-Null
        $r = Send '{"type":"cmd","name":"motion","args":{"kind":"Throw","vx":"1600","vy":"-600"}}'
        if (-not $r.ok) { throw "throw not ok: $($r.error)" }
        $deadline = (Get-Date).AddSeconds(8)
        do { Start-Sleep -Milliseconds 200; $st = State } while ($st.motion -eq 'Throw' -and (Get-Date) -lt $deadline)
        if ($st.motion -eq 'Throw') { throw 'still flying after 8 s' }
        Screenshot 'motion-throw-rest.png' | Out-Null
        Assert-BodyInWork $st 'after throw'
    }
    Step 'her eyes follow the mouse while she hovers' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Send '{"type":"cmd","name":"pose","args":{"x":"400","y":"250"}}' | Out-Null
        $st = State
        $cy = [int]($st.y + $st.height / 2)
        & agent-desktop --headed mouse-move --xy ('{0},{1}' -f [int]($st.x - 200), $cy) | Out-Null
        Start-Sleep -Milliseconds 700
        $left = (Info).faceOffsetX
        & agent-desktop --headed mouse-move --xy ('{0},{1}' -f [int]($st.x + $st.width + 200), $cy) | Out-Null
        Start-Sleep -Milliseconds 700
        $right = (Info).faceOffsetX
        Write-Host "    face offset: left $left, right $right"
        if ($null -eq $left -or [double]$left -ge 0) { throw "eyes did not look left ($left)" }
        if ($null -eq $right -or [double]$right -le 0) { throw "eyes did not look right ($right)" }
    }
    Step 'she floats on one clock (her body really moves)' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Send '{"type":"cmd","name":"pose","args":{"x":"400","y":"250"}}' | Out-Null
        [Mouse]::Move(5, 5)
        Start-Sleep -Milliseconds 600
        if ((Kv 'debug-soul').floating -ne 'true') { throw 'not floating' }
        $st = State
        $base = [System.Drawing.Bitmap]::new((Backdrop 'soul-backdrop.png'))
        Start-Sleep -Milliseconds 500
        $edges = @()
        try {
            foreach ($i in 0..2) {
                $shot = [System.Drawing.Bitmap]::new((Screenshot "soul-float-$i.png"))
                try { $edges += Bottom-Edge $shot $base $st } finally { $shot.Dispose() }
                Start-Sleep -Milliseconds 1050
            }
        }
        finally { $base.Dispose() }
        Write-Host "    body bottom edge over 2.1 s: $($edges -join ', ')"
        if ($edges.Count -lt 3 -or ($edges | Where-Object { $null -eq $_ })) { throw "her body was not found in every frame ($($edges -join ','))" }
        $range = ($edges | Measure-Object -Maximum -Minimum)
        if ($range.Maximum - $range.Minimum -lt 2) { throw "she did not float: bottom edge stayed at $($edges -join ',')" }
    }
    Step 'her leaf sways (two frozen float times, same height)' {
        $st = State
        Soul-Freeze '"floatT":"0"' | Out-Null; Start-Sleep -Milliseconds 300
        $a = [System.Drawing.Bitmap]::new((Screenshot 'soul-leaf-a.png'))
        Soul-Freeze '"floatT":"2.1"' | Out-Null; Start-Sleep -Milliseconds 300
        $b = [System.Drawing.Bitmap]::new((Screenshot 'soul-leaf-b.png'))
        Soul-Freeze '' | Out-Null
        try {
            # Leaf box: rig x 92–152, y 8–60 → canvas +30; the body rect starts at canvas (70,88), 160 units wide.
            $u = $st.width / 160
            $x0 = [int]($st.x + (122 - 70) * $u); $x1 = [int]($st.x + (182 - 70) * $u)
            $y0 = [int]($st.y + (38 - 88) * $u); $y1 = [int]($st.y + (90 - 88) * $u)
            $n = 0
            for ($y = $y0; $y -le $y1; $y++) { for ($x = $x0; $x -le $x1; $x++) {
                $p = $a.GetPixel($x, $y); $q = $b.GetPixel($x, $y)
                if ([math]::Abs($p.R - $q.R) + [math]::Abs($p.G - $q.G) + [math]::Abs($p.B - $q.B) -gt 60) { $n++ } } }
            Write-Host "    leaf pixels changed: $n"
            if ($n -lt 30) { throw "the leaf did not move ($n pixels)" }
        }
        finally { $a.Dispose(); $b.Dispose() }
    }
    Step 'a hop and back' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        $before = State
        $r = Send '{"type":"cmd","name":"soul-hop","args":{"power":"1"}}'
        if ($r.error -notmatch 'hopped=true') { throw "no hop: $($r.error)" }
        if ((Kv 'debug-soul').hopping -ne 'true') { throw 'not hopping right after the hop' }
        Start-Sleep -Milliseconds 1600
        if ((Kv 'debug-soul').hopping -ne 'false') { throw 'still hopping after 1.6 s' }
        if ((Info).bodyScale -ne 'free') { throw 'body scale still busy' }
        $after = State
        if ([math]::Abs($after.x - $before.x) -gt 2 -or [math]::Abs($after.y - $before.y) -gt 2) { throw "she moved: ($($before.x),$($before.y)) -> ($($after.x),$($after.y))" }
    }
    Step 'she really rises (frozen at +0.29 s, and live)' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Send '{"type":"cmd","name":"pose","args":{"x":"400","y":"250"}}' | Out-Null
        $st = State
        $dpi = [double](Info).dpi
        if (-not $dpi) { $dpi = 1 }
        $base = [System.Drawing.Bitmap]::new((Backdrop 'soul-hop-backdrop.png'))
        $dir = Join-Path $Out 'hop-strip'; New-Item -ItemType Directory -Force -Path $dir | Out-Null
        $times = @(0, 0.045, 0.15, 0.29, 0.45, 0.6, 0.8, 1.1)
        $rises = @(); $tiles = @()
        $size = [int]($st.width * 2.4)   # her whole hop fits: leaf at the peak to the shadow
        try {
            Soul-Freeze '"floatT":"0","hopT":"0"' | Out-Null; Start-Sleep -Milliseconds 300
            $rest = $null
            foreach ($t in $times) {
                Soul-Freeze ('"floatT":"0","hopT":"' + $t + '"') | Out-Null
                Start-Sleep -Milliseconds 250
                $path = Screenshot ('hop-{0:000}.png' -f [int]($t * 1000))
                $bmp = [System.Drawing.Bitmap]::new($path)
                try { $edge = Bottom-Edge $bmp $base $st } finally { $bmp.Dispose() }
                if ($null -eq $rest) { $rest = $edge }
                $rises += [math]::Round(($rest - $edge) / $dpi, 1)
                $tile = Join-Path $dir ('{0:000}.png' -f [int]($t * 1000))
                Crop $path ([int]($st.x + $st.width / 2)) ([int]($st.y + $st.height * 0.1)) $size $tile
                $tiles += $tile
            }
            # The strip for the owner: eight moments of one hop, left to right.
            $strip = [System.Drawing.Bitmap]::new($size * $tiles.Count, $size)
            $g = [System.Drawing.Graphics]::FromImage($strip)
            $font = [System.Drawing.Font]::new('Segoe UI', 10)
            for ($i = 0; $i -lt $tiles.Count; $i++) {
                $img = [System.Drawing.Image]::FromFile($tiles[$i]); $g.DrawImage($img, $i * $size, 0, $size, $size); $img.Dispose()
                $g.DrawString(('+{0:0.000} s' -f $times[$i]), $font, [System.Drawing.Brushes]::Gray, $i * $size + 4, 4)
            }
            $g.Dispose(); $strip.Save((Join-Path $Out 'hop-strip.png'), [System.Drawing.Imaging.ImageFormat]::Png); $strip.Dispose()
        }
        finally { Soul-Freeze '' | Out-Null }
        Write-Host "    rise (DIP) at $($times -join ', ') s: $($rises -join ', ')"
        if ([math]::Abs($rises[3] - 19) -gt 4) { throw "at +0.29 s she rose $($rises[3]) DIP, not about 19" }
        if ([math]::Abs($rises[0]) -gt 2 -or [math]::Abs($rises[1]) -gt 2 -or [math]::Abs($rises[7]) -gt 2) { throw "she was off the ground outside the air phase: $($rises -join ',')" }
        if ($rises[2] -le 2 -or $rises[4] -le 2) { throw "no rise and fall around the peak: $($rises -join ',')" }
        # Live: a burst of quick captures during a real hop finds her high.
        $gx = [int]($st.x - $st.width * 0.1); $gy = [int]($st.y - $st.height * 0.5); $gw = [int]($st.width * 1.2); $gh = [int]($st.height * 1.6)
        $restGrab = Grab $gx $gy $gw $gh
        $restEdge = Bottom-Edge $restGrab $base $st -dx $gx -dy $gy
        $restGrab.Dispose()
        if ($null -eq $restEdge) { $base.Dispose(); throw 'the quick capture does not see her (CopyFromScreen)' }
        Start-Sleep -Milliseconds 800
        Send '{"type":"cmd","name":"soul-hop","args":{"power":"1"}}' | Out-Null
        $best = 0; $sw = [Diagnostics.Stopwatch]::StartNew()
        while ($sw.ElapsedMilliseconds -lt 700) {
            $f = Grab $gx $gy $gw $gh
            try { $e = Bottom-Edge $f $base $st -dx $gx -dy $gy; if ($null -ne $e) { $best = [math]::Max($best, ($restEdge - $e) / $dpi) } } finally { $f.Dispose() }
        }
        $base.Dispose()
        Write-Host "    live hop: highest rise seen $([math]::Round($best, 1)) DIP"
        if ($best -lt 8) { throw "in a live hop she rose only $best DIP" }
    }
    Step 'no hop while dragged' {
        Start-Sleep -Milliseconds 1000
        $st = State
        $from = '{0},{1}' -f [int]($st.x + $st.width / 2), [int]($st.y + $st.height / 2)
        $to = '{0},{1}' -f [int]($st.x + $st.width / 2 + 150), [int]($st.y + $st.height / 2)
        $drag = Start-Job -ScriptBlock { param($from, $to) & agent-desktop --headed drag --from-xy $from --to-xy $to --duration 1600 --drop-delay 200 --timeout-ms 8000 } -ArgumentList $from, $to
        $tried = $false
        while ($drag.State -eq 'Running') {
            Start-Sleep -Milliseconds 120
            if ((State).motion -eq 'Drag' -and -not $tried) {
                $tried = $true
                $r = Send '{"type":"cmd","name":"soul-hop","args":{"power":"1"}}'
                if ($r.error -notmatch 'hopped=false') { Remove-Job $drag -Force; throw "she hopped while dragged: $($r.error)" }
            }
        }
        Remove-Job $drag -Force
        if (-not $tried) { throw 'never saw the drag' }
        Start-Sleep -Milliseconds 1500
    }
    Step 'the soul survives a rescale' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Send '{"type":"cmd","name":"soul-hop","args":{"power":"1"}}' | Out-Null
        Send '{"type":"cmd","name":"debug-display-changed"}' | Out-Null
        Start-Sleep -Milliseconds 1600
        if ((Kv 'debug-soul').hopping -ne 'false') { throw 'still hopping after a rescale' }
        Assert-BodyInWork (State) 'after a hop and a display change'
    }
    Step 'click pokes her' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Send '{"type":"cmd","name":"pose","args":{"x":"400","y":"250"}}' | Out-Null
        Start-Sleep -Milliseconds 300
        $st = State
        $xy = '{0},{1}' -f [int]($st.x + $st.width / 2), [int]($st.y + $st.height / 2)
        $before = (State).expression
        $hops = [int](Kv 'debug-soul').hops
        & agent-desktop --headed mouse-click --xy $xy | Out-Null
        Start-Sleep -Milliseconds 300
        $st = State
        # 0.11: a tap does one thing — the hop with her joy face; no "poked" expression on top.
        if ($st.expression -ne $before) { throw "expression after click is '$($st.expression)' (was '$before')" }
        if ([int](Kv 'debug-soul').hops -ne $hops + 1 -and (Info).face -ne 'Joy/Joy') { throw 'a click neither hopped nor showed her joy face' }
    }
    Step 'a tap hops with her joy face' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Start-Sleep -Milliseconds 900   # past the hop cooldown
        $st = State
        $xy = '{0},{1}' -f [int]($st.x + $st.width / 2), [int]($st.y + $st.height / 2)
        $hops = [int](Kv 'debug-soul').hops
        & agent-desktop --headed mouse-click --xy $xy | Out-Null
        $sw = [Diagnostics.Stopwatch]::StartNew()
        do { $face = (Info).face } while ($face -ne 'Joy/Joy' -and $sw.ElapsedMilliseconds -lt 800)
        if ((State).expression -eq 'poked') { throw 'a plain tap still plays the poked expression' }
        if ($face -ne 'Joy/Joy') { throw "face right after the tap: $face" }
        if ([int](Kv 'debug-soul').hops -ne $hops + 1) { throw 'the tap did not hop' }
        Start-Sleep -Milliseconds 1600
        $face = (Info).face
        if ($face -notin @('Happy/Grin', 'Open/Smile')) { throw "face after the joy: $face" }
        [Mouse]::Move(5, 5)
    }
    Step 'the joy face gives way to the newest expression' {
        Start-Sleep -Milliseconds 2000
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        $r = Send '{"type":"cmd","name":"soul-hop","args":{"power":"1"}}'
        if ($r.error -notmatch 'hopped=true') { throw "no hop: $($r.error)" }
        Start-Sleep -Milliseconds 300
        Post 'timer.done' | Out-Null
        Start-Sleep -Milliseconds 1500
        $face = (Info).face
        if ($face -ne 'Open/O') { throw "face after the joy and a timer: $face" }
        $st = State
        & agent-desktop --headed mouse-click --xy ('{0},{1}' -f [int]($st.x + $st.width / 2), [int]($st.y + $st.height / 2)) | Out-Null
        Start-Sleep -Milliseconds 600
        [Mouse]::Move(5, 5)
    }
    Step 'she acts by herself now and then' {
        Start-Sleep -Milliseconds 1800
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        $r = Kv 'soul-idle'
        $before = [int]$r.acts
        Send '{"type":"cmd","name":"soul-idle","args":{"on":"true","gap":"1"}}' | Out-Null
        $deadline = (Get-Date).AddSeconds(6)
        do { Start-Sleep -Milliseconds 500; $acts = [int](Kv 'soul-idle').acts } while ($acts -le $before -and (Get-Date) -lt $deadline)
        Send '{"type":"cmd","name":"soul-idle","args":{"on":"false"}}' | Out-Null
        if ($acts -le $before) { throw 'no own act in 6 s with a 1 s gap' }
    }
    Step 'reduced motion stops her idle motion' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        $r = Send '{"type":"cmd","name":"debug-reduced-motion","args":{"on":"true"}}'
        if ($r.error -notmatch 'reduced=true' -or $r.error -notmatch 'floating=false') { throw "not reduced: $($r.error)" }
        try {
            Start-Sleep -Milliseconds 600
            $st = State
            $a = [System.Drawing.Bitmap]::new((Screenshot 'reduced-a.png'))
            Start-Sleep -Milliseconds 1000
            $b = [System.Drawing.Bitmap]::new((Screenshot 'reduced-b.png'))
            try {
                $u = $st.width / 160
                $points = @(
                    @([int]($st.x + $st.width / 2), [int]($st.y + $st.height / 2)),                 # body centre
                    @([int]($st.x + (152 + 30 - 70) * $u), [int]($st.y + (8 + 30 - 88) * $u + 3)),  # leaf tip
                    @([int]($st.x + (262 - 70) * $u), [int]($st.y + (150 - 88) * $u)))              # where the moon rests
                foreach ($p in $points) {
                    $pa = $a.GetPixel($p[0], $p[1]); $pb = $b.GetPixel($p[0], $p[1])
                    if ([math]::Abs($pa.R - $pb.R) -gt 3 -or [math]::Abs($pa.G - $pb.G) -gt 3 -or [math]::Abs($pa.B - $pb.B) -gt 3) {
                        throw "pixel ($($p[0]),$($p[1])) moved under reduced motion: $($pa.R),$($pa.G),$($pa.B) -> $($pb.R),$($pb.G),$($pb.B)"
                    }
                }
            }
            finally { $a.Dispose(); $b.Dispose() }
            Start-Sleep -Milliseconds 900
            & agent-desktop --headed mouse-click --xy ('{0},{1}' -f [int]($st.x + $st.width / 2), [int]($st.y + $st.height / 2)) | Out-Null
            $sw = [Diagnostics.Stopwatch]::StartNew()
            do { $face = (Info).face } while ($face -ne 'Joy/Joy' -and $sw.ElapsedMilliseconds -lt 800)
            if ($face -ne 'Joy/Joy') { throw "no joy face on a tap under reduced motion: $face" }
            if ((Kv 'debug-soul').hopping -ne 'false') { throw 'she hopped under reduced motion' }
        }
        finally {
            $r = Send '{"type":"cmd","name":"debug-reduced-motion","args":{"on":"false"}}'
            [Mouse]::Move(5, 5)
        }
        if ($r.error -notmatch 'floating=true') { throw "not floating again: $($r.error)" }
    }
    Step 'dragging her' {
        Start-Sleep -Milliseconds 1800
        $st = State
        $from = '{0},{1}' -f [int]($st.x + $st.width / 2), [int]($st.y + $st.height / 2)
        $to = '{0},{1}' -f [int]($st.x + $st.width / 2 + 200), [int]($st.y + $st.height / 2 - 60)
        $script:dragExpr = $null
        $drag = Start-Job -ScriptBlock {
            param($from, $to)
            & agent-desktop --headed drag --from-xy $from --to-xy $to --duration 1600 --drop-delay 200 --timeout-ms 8000
        } -ArgumentList $from, $to
        $seen = @()
        $shot = $false
        while ($drag.State -eq 'Running') {
            Start-Sleep -Milliseconds 150
            $cur = State
            $m = $cur.motion
            if ($seen.Count -eq 0 -or $seen[-1] -ne $m) { $seen += $m }
            if ($m -eq 'Drag') { $script:dragExpr = $cur.expression }
            if ($m -eq 'Drag' -and -not $shot) { Screenshot 'motion-dragging.png' | Out-Null; $shot = $true }
        }
        Write-Host "    drag: $(Receive-Job $drag)"
        Remove-Job $drag -Force
        Start-Sleep -Milliseconds 1500
        $after = State
        Write-Host "    motions seen while dragging: $($seen -join ' > '); after: $($after.motion)"
        $during = [pscustomobject]@{ motion = $(if ($seen -contains 'Drag') { 'Drag' } else { $seen -join ',' }) }
        if ($during.motion -ne 'Drag') { throw "motion while dragging is '$($during.motion)'" }
        if ($after.motion -eq 'Drag') { throw 'still dragging after release' }
        if ($script:dragExpr -ne 'dragged') { throw "expression while dragging was '$($script:dragExpr)'" }
        if ($after.expression -eq 'dragged') { throw 'still showing dragged after release' }
        Assert-BodyInWork $after 'after drag'
    }
    Step 'a few slow swings are not a shake' {
        Send '{"type":"cmd","name":"pose","args":{"x":"700","y":"400"}}' | Out-Null
        Send '{"type":"cmd","name":"shake","args":{"swings":"3"}}' | Out-Null
        Start-Sleep -Milliseconds 400
        $k = Kv 'debug-shake'
        if ($k.last -ne 'None' -or (State).motion -in 'Dizzy', 'Angry') { throw "three swings made a reaction: $($k.last)" }
    }
    Step 'shaken: dizzy, then back to normal' {
        Send '{"type":"cmd","name":"pose","args":{"x":"700","y":"400"}}' | Out-Null
        Send '{"type":"cmd","name":"shake","args":{"swings":"6","force":"dizzy"}}' | Out-Null
        Wait-State { param($st) $st.expression -eq 'dizzy' -and $st.motion -eq 'Dizzy' } 1500 'the dizzy face' | Out-Null
        Screenshot 'shake-dizzy.png' | Out-Null
        Wait-State { param($st) $st.motion -eq 'Hover' -and $st.expression -ne 'dizzy' } 6000 'back to normal after dizzy' | Out-Null
        Assert-BodyInWork (State) 'after dizzy'
    }
    Step 'shaken hard: sick, a drop, then a little embarrassed' {
        Send '{"type":"cmd","name":"pose","args":{"x":"700","y":"400"}}' | Out-Null
        Send '{"type":"cmd","name":"shake","args":{"swings":"10","force":"sick"}}' | Out-Null
        Wait-State { param($st) $st.expression -eq 'sick' } 3000 'the sick face' | Out-Null
        Start-Sleep -Milliseconds 400
        Screenshot 'shake-sick.png' | Out-Null
        Wait-State { param($st) $st.motion -eq 'Hover' } 6000 'back to normal after sick' | Out-Null
    }
    Step 'shaken again: angry and sulking; "هِم!" then three pokes make up' {
        Send '{"type":"cmd","name":"pose","args":{"x":"700","y":"400"}}' | Out-Null
        Send '{"type":"cmd","name":"shake","args":{"swings":"6","force":"angry"}}' | Out-Null
        Wait-State { param($st) $st.expression -eq 'angry' } 1500 'the angry face' | Out-Null
        Screenshot 'shake-angry.png' | Out-Null
        if ((Kv 'debug-shake').sulking -ne 'true') { throw 'not sulking after an angry shake' }
        Wait-State { param($st) $st.motion -eq 'Hover' } 4000 'resting while sulking' | Out-Null
        if ((State).expression -ne 'angry') { throw 'the angry face did not stay while sulking' }
        for ($i = 1; $i -le 3; $i++) {
            $st = State
            $xy = '{0},{1}' -f [int]($st.x + $st.width / 2), [int]($st.y + $st.height / 2)
            & agent-desktop --headed mouse-click --xy $xy | Out-Null
            Start-Sleep -Milliseconds 300
            $said = Text64 (Kv 'debug-comment').text64
            Start-Sleep -Milliseconds 900   # she may drift away from the pointer while sulking
            if ($i -lt 3 -and $said -ne 'هِم! 😤') { throw "poke $i while sulking said '$said'" }
        }
        if ((Kv 'debug-shake').sulking -ne 'false') { throw 'three pokes did not end the sulk' }
        if ($said -ne 'خلص سامحتك 💜') { throw "making up said '$said'" }
    }
    Step 'a sulk left alone ends after 20 s and her angry face goes' {
        Send '{"type":"cmd","name":"pose","args":{"x":"700","y":"400"}}' | Out-Null
        Send '{"type":"cmd","name":"shake","args":{"swings":"6","force":"angry"}}' | Out-Null
        Wait-State { param($st) $st.expression -eq 'angry' } 1500 'the angry face' | Out-Null
        [Mouse]::Move(5, 5)
        Wait-State { param($st) $st.expression -ne 'angry' } 24000 'the angry face going after the sulk' | Out-Null
        if ((Kv 'debug-shake').sulking -ne 'false') { throw 'still sulking after 20 s' }
    }
    Stop-Engine
}

function Stage-Events {
    Step 'start engine' { Start-Engine }
    Step 'unknown event is rejected' {
        $r = Send '{"type":"event","name":"no.such.event"}'
        if ($r.ok) { throw 'unknown event answered ok' }
    }
    Step 'claude.permission shows at once' {
        $r = Post 'claude.permission'
        if ($r.state.expression -ne 'claude-permission') { throw "expression is '$($r.state.expression)'" }
    }
    Step 'permission interrupts music, then music comes back' {
        Start-Sleep -Milliseconds 8500
        Post 'music' | Out-Null
        $r = Post 'claude.permission'
        if ($r.state.expression -ne 'claude-permission') { throw "expression is '$($r.state.expression)'" }
        Start-Sleep -Milliseconds 8500
        Wait-State { param($st) $st.expression -eq 'music' } 1500 'music after the permission expired' | Out-Null
    }
    Step 'an equally important event waits' {
        Post 'screenshot' | Out-Null
        $r = Post 'clipboard.copied'
        if ($r.state.expression -ne 'screenshot') { throw "expression is '$($r.state.expression)'" }
        Post 'music.stop' | Out-Null
    }
    Step 'a borderless window covering the screen hides her completely' {
        $script:pre = State
        $script:win = Start-TestWindow 'borderless'
        try {
            try { Wait-State { param($st) $st.hidden } 2000 'hidden' | Out-Null }
            catch {
                Write-Host "    foreground: $((Send '{"type":"cmd","name":"debug-foreground"}').error)"
                throw
            }
            finally { Screenshot 'events-fullscreen.png' | Out-Null }
            Wait-Overlay 'false' 2000 'overlay still visible while hidden (a dot over the fullscreen app)'
        }
        finally { Stop-Process -Id $script:win.Id -Force -ErrorAction SilentlyContinue }
        $back = Wait-State { param($st) -not $st.hidden } 2000 'shown again'
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -notmatch "fullscreen: hide \(monitor 0, hers 0; class '") { throw 'the log does not say why she hid (monitor, hers, class)' }
        if ($log -notmatch 'fullscreen: show \(monitor none, hers 0; ') { throw 'the log does not say why she came back' }
        if ((Info).overlayVisible -ne 'true') { throw 'overlay not shown again' }
        Start-Sleep -Milliseconds 300
        $back = State
        if ([math]::Abs($back.x - $script:pre.x) -gt 2 -or [math]::Abs($back.y - $script:pre.y) -gt 2) {
            throw "came back at ($($back.x),$($back.y)), was at ($($script:pre.x),$($script:pre.y))"
        }
    }
    Step 'after coming back she returns to her own face and hovers' {
        Start-Sleep -Milliseconds 3000
        $st = State
        if ($st.expression -eq 'back') { throw "still showing 'back'" }
        if ($st.motion -ne 'Hover') { throw "motion is '$($st.motion)' after waking" }
    }
    Step 'hide for an hour, then show from the tray' {
        $r = Send '{"type":"cmd","name":"hide","args":{"minutes":"60"}}'
        if (-not $r.ok) { throw "hide not ok: $($r.error)" }
        Wait-State { param($st) $st.hidden } 1000 'hidden by hide' | Out-Null
        try {
            Wait-Overlay 'false' 2000 'overlay still visible after hide'
            # 0.17.2 (owner: other apps lagged while she was hidden): «خبّيني ساعة» rests her sensors.
            $s = Kv 'debug-sensors'
            if ($s.askedHidden -ne 'true' -or $s.copy -ne 'false' -or $s.system -ne 'false' -or $s.cammic -ne 'false') { throw "sensors while hidden: copy=$($s.copy) system=$($s.system) cammic=$($s.cammic) asked=$($s.askedHidden)" }
        }
        finally { $r = Send '{"type":"cmd","name":"show"}' }
        if (-not $r.ok) { throw "show not ok: $($r.error)" }
        Wait-State { param($st) -not $st.hidden } 1000 'shown by show' | Out-Null
        $s = Kv 'debug-sensors'
        if ($s.askedHidden -ne 'false' -or $s.copy -ne 'true' -or $s.system -ne 'true' -or $s.cammic -ne 'true') { throw "sensors after show: copy=$($s.copy) system=$($s.system) cammic=$($s.cammic) asked=$($s.askedHidden)" }
        $perf = Join-Path $env:LOCALAPPDATA 'Sahar\perf.txt'
        if (-not (Test-Path $perf)) { throw 'no perf.txt beside her logs' }
        $pt = Get-Content $perf -Raw -Encoding utf8
        Write-Host "    perf.txt:`n$pt"
        if ($pt -notmatch 'ui stalls: samples=\d+') { throw 'perf.txt has no UI-thread stall line' }
    }
    Step 'a maximized window does not hide her' {
        $script:win = Start-TestWindow 'maximized'
        try {
            Start-Sleep -Milliseconds 1000
            if ((State).hidden) { throw 'hidden behind a maximized window' }
            Screenshot 'events-maximized.png' | Out-Null
        }
        finally { Stop-Process -Id $script:win.Id -Force -ErrorAction SilentlyContinue }
    }
    Step 'tray icon comes back after TaskbarCreated' {
        [Shell]::TaskbarCreated()
        Start-Sleep -Milliseconds 1000
        $found = $false
        # Visible tray icons are named on the taskbar; agent-desktop 1.2.0 cannot open the Windows 11 overflow
        # on the runner, so Explorer itself is asked where the icon is (Shell_NotifyIconGetRect).
        $json = (& agent-desktop snapshot --surface taskbar -i --compact 2>&1) -join "`n"
        Set-Content -Path (Join-Path $Out 'tray-taskbar.json') -Value $json
        if ($json -match 'Sahar') { $found = $true; Write-Host '    named on the taskbar' }
        $r = Send '{"type":"cmd","name":"debug-tray"}'
        if ($r.ok) { $found = $true; Write-Host "    Explorer has the icon at ($($r.state.x),$($r.state.y) $($r.state.width)x$($r.state.height))" }
        if (-not $found) { throw "tray icon missing: $($r.error)" }
    }
    Stop-Engine
}

function Stage-Perf {
    Step 'start engine' { Start-Engine }
    Step 'memory at rest under 60 MB' {
        Start-Sleep -Seconds 30
        $ws = (State).workingSetBytes
        Write-Host ("    working set after 30 s at rest: {0:N1} MB" -f ($ws / 1MB))
        if ($ws -ge 60MB) { throw "working set $ws bytes is over 60 MB" }
    }
    Step 'cpu at rest (reported only)' {
        $p = Get-Process -Id $script:engine.Id
        $before = $p.TotalProcessorTime
        $clock = [System.Diagnostics.Stopwatch]::StartNew()
        Start-Sleep -Seconds 20
        $p.Refresh()
        $used = ($p.TotalProcessorTime - $before).TotalMilliseconds
        $pct = 100 * $used / $clock.Elapsed.TotalMilliseconds / [Environment]::ProcessorCount
        Write-Host ("    cpu over 20 s: {0:N2} % of the machine ({1:N0} ms on {2} cores)" -f $pct, $used, [Environment]::ProcessorCount)
        if ($pct -ge 0.5) { Write-Host '::warning::engine CPU at rest is over 0.5 % on the runner (software rendering)' }
    }
    Step 'her idle acts keep memory inside 60 MB and reuse their animations' {
        Send '{"type":"cmd","name":"pose","args":{"x":"400","y":"250"}}' | Out-Null
        [Mouse]::Move(5, 5)
        Send '{"type":"cmd","name":"soul-idle","args":{"on":"true","gap":"1"}}' | Out-Null
        Start-Sleep -Seconds 40
        $acts = [int](Kv 'soul-idle').acts
        Send '{"type":"cmd","name":"soul-idle","args":{"on":"false"}}' | Out-Null
        $s = Kv 'debug-soul'
        $ws = (State).workingSetBytes
        Write-Host "    idle acts $acts, hops $($s.hops), hop animation sets built $($s.hopSets), working set $([math]::Round($ws / 1MB, 1)) MB"
        if ($acts -lt 10) { throw "only $acts idle acts in 40 s" }
        if ([int]$s.hopSets -gt 2) { throw "hop animations rebuilt per hop: $($s.hopSets) sets for $($s.hops) hops" }
        if ($ws -gt 60MB) { throw "working set $ws bytes" }
    }
    Step 'the log never grows past 1 MB' {
        $r = Send '{"type":"cmd","name":"debug-log-fill","args":{"kb":"1200"}}'
        if (-not $r.ok) { throw "debug-log-fill not ok: $($r.error)" }
        $size = (Get-Item (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log')).Length
        Write-Host ("    engine.log after writing 1.2 MB: {0:N0} KB" -f ($size / 1KB))
        if ($size -gt 1MB) { throw "engine.log is $size bytes" }
        if (-not ((Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Tail 5) -match 'fill')) { throw 'the newest lines were not kept' }
    }
    Stop-Engine
}

Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class Mouse {
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    public static void Click(int x, int y, bool right) {
        SetCursorPos(x, y); System.Threading.Thread.Sleep(60);
        mouse_event(right ? 0x0008u : 0x0002u, 0, 0, 0, UIntPtr.Zero);
        System.Threading.Thread.Sleep(30);
        mouse_event(right ? 0x0010u : 0x0004u, 0, 0, 0, UIntPtr.Zero);
    }
    public static void DoubleClick(int x, int y) { Click(x, y, false); System.Threading.Thread.Sleep(120); Click(x, y, false); }
    public static void Move(int x, int y) { SetCursorPos(x, y); }
}
'@

# debug-menu: "open=true view=main focus=… card=x,y,w,h clasp=x,y line64=… buttons=id:cx,cy,w,h;…" (screen px)
function Menu {
    $r = Send '{"type":"cmd","name":"debug-menu"}'
    if (-not $r.ok) { throw "debug-menu not ok: $($r.error)" }
    $h = @{ buttons = @() }
    foreach ($pair in ($r.error -split ' ')) {
        $k, $v = $pair -split '=', 2
        if ($k -eq 'buttons') {
            if ($v) {
                $h.buttons = @($v -split ';' | ForEach-Object {
                    $id, $xy = $_ -split ':', 2; $p = $xy -split ','
                    [pscustomobject]@{ id = $id; x = [double]$p[0]; y = [double]$p[1]; w = [double]$p[2]; h = [double]$p[3]; r = [math]::Min([double]$p[2], [double]$p[3]) / 2 }
                })
            }
        }
        else { $h[$k] = $v }
    }
    $h
}
function Ids($m) { (@($m.buttons | Where-Object id -ne 'fact') | ForEach-Object id) -join ',' }
Add-Type -TypeDefinition @"
public static class Fg {
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern System.IntPtr GetForegroundWindow();
    public static System.IntPtr Get() { return GetForegroundWindow(); }
}
"@
function Body-Centre { $st = State; @([int]($st.x + $st.width / 2), [int]($st.y + $st.height / 2)) }
function Pose-Body([double]$bx, [double]$by) {
    # pose moves her canvas; shift it so her body's top-left lands on (bx, by)
    $st = State
    $p = Send '{"type":"cmd","name":"pose","args":{"x":"400","y":"300"}}'
    $st = $p.state
    $x = 400 + ($bx - $st.x); $y = 300 + ($by - $st.y)
    (Send ('{"type":"cmd","name":"pose","args":{"x":"' + [int]$x + '","y":"' + [int]$y + '"}}')).state
}
function Wait-Menu([string]$open, [int]$ms, [string]$what) {
    $deadline = (Get-Date).AddMilliseconds($ms)
    do { $m = Menu; if ($m.open -eq $open) { return $m }; Start-Sleep -Milliseconds 100 } while ((Get-Date) -lt $deadline)
    throw "$what not seen within $ms ms (open=$($m.open))"
}
function Press([string]$id) {
    $r = Send ('{"type":"cmd","name":"menu-press","args":{"id":"' + $id + '"}}')
    if (-not $r.ok) { throw "menu-press $id not ok: $($r.error)" }
}

function Kv([string]$cmd) {
    $r = Send ('{"type":"cmd","name":"' + $cmd + '"}')
    if (-not $r.ok) { throw "$cmd not ok: $($r.error)" }
    $h = @{}
    foreach ($pair in ($r.error -split ' ')) { $k, $v = $pair -split '=', 2; $h[$k] = $v }
    $h
}
function Surface {
    $r = Send '{"type":"cmd","name":"surface-debug"}'
    if (-not $r.ok) { return $null }
    $h = @{}; foreach ($pair in ($r.error -split ' ')) { $k, $v = $pair -split '=', 2; $h[$k] = $v }
    [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($h.json64)) | ConvertFrom-Json
}
function Wait-Surface([string]$name = 'panel', [int]$ms = 60000) {
    # The warm host may still be starting WebView2 on a fresh runner (cold): wait for the card to be really on screen.
    $deadline = (Get-Date).AddMilliseconds($ms)
    do { $s = Surface; if ($s -and $s.$name.open -and $s.$name.visible) { return $s }; Start-Sleep -Milliseconds 200 } while ((Get-Date) -lt $deadline)
    throw "the $name surface did not show"
}
function Type-InBubble([string]$text, [switch]$Enter) {
    # 0.16: the card is a WebView2 page now; the text goes into its field the way typing does (its input and key handlers).
    if ((Kv 'debug-panel').open -ne 'true') { throw 'no typing card' }
    Wait-Surface 'panel' | Out-Null
    $b64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($text))
    $r = Send ('{"type":"cmd","name":"bubble-type","args":{"text64":"' + $b64 + '","enter":"' + $(if ($Enter) { 'true' } else { 'false' }) + '"}}')
    if (-not $r.ok) { throw "bubble-type: $($r.error)" }
    Start-Sleep -Milliseconds 300
}
function Panel-State([string]$surface = 'panel') {
    Wait-Surface $surface | Out-Null
    $r = Send ('{"type":"cmd","name":"panel-state","args":{"surface":"' + $surface + '"}}')
    if (-not $r.ok) { throw "panel-state: $($r.error)" }
    $h = @{}; foreach ($pair in ($r.error -split ' ')) { $k, $v = $pair -split '=', 2; $h[$k] = $v }
    $json = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($h.result64))   # a JSON string holding JSON
    ($json | ConvertFrom-Json) | ConvertFrom-Json
}
function Close-Panel {
    if ((Kv 'debug-panel').open -ne 'true') { return }
    Send '{"type":"cmd","name":"panel-key","args":{"key":"Escape"}}' | Out-Null
    $deadline = (Get-Date).AddSeconds(5)
    while ((Kv 'debug-panel').open -eq 'true' -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 150 }
}

# Two copies of her at once (a "ghost"). A cross-fade mixes the old picture and the new one, so no pixel of a frame
# during it is brighter (or darker) than both — unless a third picture is drawn, e.g. a second outline of her at
# another pose. Ghost.Extra counts such pixels (luminance beyond both by more than a margin).
Add-Type -TypeDefinition @"
public static class Ghost {
    static double L(byte[] p, int i) { return 0.114 * p[i] + 0.587 * p[i + 1] + 0.299 * p[i + 2]; }
    public static int Extra(byte[] frame, byte[] before, byte[] after, double margin) {
        int n = 0;
        for (int i = 0; i + 3 < frame.Length; i += 4) {
            double f = L(frame, i), b = L(before, i), a = L(after, i);
            if (f > System.Math.Max(b, a) + margin || f < System.Math.Min(b, a) - margin) n++;
        }
        return n;
    }
}
"@
function Bytes([System.Drawing.Bitmap]$bmp) {
    $d = $bmp.LockBits([System.Drawing.Rectangle]::new(0, 0, $bmp.Width, $bmp.Height), [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try { $buf = [byte[]]::new($d.Stride * $bmp.Height); [System.Runtime.InteropServices.Marshal]::Copy($d.Scan0, $buf, 0, $buf.Length); , $buf }
    finally { $bmp.UnlockBits($d) }
}

function Stage-Menu {
    Step 'start engine' { Start-Engine }
    Step 'right-click opens the card' {
        Pose-Body 900 450 | Out-Null
        Start-Sleep -Milliseconds 300
        $c = Body-Centre
        [Mouse]::Click($c[0], $c[1], $true)
        $m = Wait-Menu 'true' 2000 'card open after a right-click'
        if ($m.view -ne 'main') { throw "view $($m.view)" }
        $ids = Ids $m
        if ($ids -ne 'chat,send,play,dnd,hide,timer,note,listen,clipboard,settings') { throw "buttons: $ids (no mic; the settings app is next to her)" }
        if (-not (State).menuOpen) { throw 'state.menuOpen is false' }
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -notmatch 'menu: open \(right\)') { throw 'the log does not say how the card opened' }
        [Mouse]::Move(5, 5)
        Start-Sleep -Milliseconds 600
        Screenshot 'menu-card.png' | Out-Null
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Wait-Menu 'false' 1000 'card closed' | Out-Null
    }
    Step 'a double-click pokes twice and does not open the card' {
        Start-Sleep -Milliseconds 1500
        $c = Body-Centre
        $hops = [int](Kv 'debug-soul').hops
        [Mouse]::DoubleClick($c[0], $c[1])
        Start-Sleep -Milliseconds 600
        if ((Menu).open -ne 'false') { throw 'a double-click opened the card (default: right-click and the shortcut only)' }
        if ([int](Kv 'debug-soul').hops -lt $hops + 1) { throw 'no poke hop' }
        [Mouse]::Move(5, 5)
        Start-Sleep -Seconds 2
    }
    Step 'the card opens fast' {
        $c = Body-Centre
        [Mouse]::Click($c[0], $c[1], $true)
        $m = Wait-Menu 'true' 2000 'card open'
        Write-Host "    openMs=$($m.openMs)"
        if ([int]$m.openMs -ge 100) { throw "the card took $($m.openMs) ms to set up" }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Wait-Menu 'false' 1000 'card closed' | Out-Null
    }
    Step 'her moon clasps the card' {
        $c = Body-Centre
        [Mouse]::Click($c[0], $c[1], $true)
        $m = Wait-Menu 'true' 2000 'card open'
        Start-Sleep -Milliseconds 500
        $cx, $cy, $cw, $ch = $m.card -split ',' | ForEach-Object { [double]$_ }
        $mx, $my = $m.clasp -split ',' | ForEach-Object { [double]$_ }
        $near = [math]::Min([math]::Sqrt([math]::Pow($mx - $cx, 2) + [math]::Pow($my - $cy, 2)), [math]::Sqrt([math]::Pow($mx - $cx - $cw, 2) + [math]::Pow($my - $cy, 2)))
        if ($near -gt 30) { throw "the clasp at $($m.clasp) is $([int]$near) px from the card's top corners ($($m.card))" }
        if ((Info).moon -ne '0') { throw "her own moon is $((Info).moon) with the card open" }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Wait-Menu 'false' 1000 'card closed' | Out-Null
        Start-Sleep -Milliseconds 300
        if ((Info).moon -ne '1') { throw "her own moon is $((Info).moon) after the card closed" }
    }
    Step 'keys move and act' {
        $c = Body-Centre
        [Mouse]::Click($c[0], $c[1], $true)
        Wait-Menu 'true' 2000 'card open' | Out-Null
        Start-Sleep -Milliseconds 300
        [System.Windows.Forms.SendKeys]::SendWait('{TAB}{TAB}{TAB}')
        Start-Sleep -Milliseconds 200
        $m = Menu
        if ($m.focus -ne 'play') { throw "focus after Tab x3: $($m.focus)" }
        [System.Windows.Forms.SendKeys]::SendWait('1')
        Start-Sleep -Milliseconds 300
        if ((Menu).view -ne 'play') { throw "view after 1: $((Menu).view)" }
        [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
        Start-Sleep -Milliseconds 300
        if ((Menu).view -ne 'main') { throw "view after Esc in a drill: $((Menu).view)" }
        [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
        Wait-Menu 'false' 1000 'card closed by the second Esc' | Out-Null
    }
    Step 'a click on another app closes the card and leaves that app in front' {
        $w = Start-TestWindow 'typing'
        try {
            $c = Body-Centre
            [Mouse]::Click($c[0], $c[1], $true)
            Wait-Menu 'true' 2000 'card open' | Out-Null
            Start-Sleep -Milliseconds 300
            & agent-desktop --headed mouse-click --xy '430,320' 2>&1 | Out-Null   # inside the test window (other monitor parts are the catcher's)
            Wait-Menu 'false' 2000 'card closed by the click on another app' | Out-Null
            Start-Sleep -Milliseconds 400
            $fg = [Fg]::Get()
            if ($fg -ne $w.MainWindowHandle) { throw "foreground is $fg, the test window is $($w.MainWindowHandle)" }
        }
        finally { $w.Kill() }
    }
    Step 'focus goes back to the window that had it' {
        $w = Start-TestWindow 'typing'
        try {
            $c = Body-Centre
            [Mouse]::Click($c[0], $c[1], $true)
            Wait-Menu 'true' 2000 'card open' | Out-Null
            Start-Sleep -Milliseconds 300
            [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
            Wait-Menu 'false' 1000 'card closed by Esc' | Out-Null
            Start-Sleep -Milliseconds 300
            $fg = [Fg]::Get()
            if ($fg -ne $w.MainWindowHandle) { throw "foreground is $fg, the test window is $($w.MainWindowHandle)" }
        }
        finally { $w.Kill() }
    }
    Step 'a poke, then a right-click mid-hop: the card opens where a lone right-click puts it, with her settled and one face (strip)' {
        # The owner (0.10.0): "when I double-click her she laughs, but the look glitches" — the menu opened mid-hop. A
        # double-click is two pokes now (spec §0.6); the menu opening mid-hop is a poke and then a right-click.
        Pose-Body 500 330 | Out-Null
        [Mouse]::Move(5, 5)
        Start-Sleep -Seconds 2
        $c = Body-Centre
        [Mouse]::Click($c[0], $c[1], $true)
        $ref = Wait-Menu 'true' 2000 'menu open after a right-click'
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Wait-Menu 'false' 1000 'menu closed' | Out-Null
        [Mouse]::Move(5, 5)
        Start-Sleep -Seconds 3
        $rest = Info
        $size = 360; $gx = $c[0] - $size / 2; $gy = $c[1] - $size / 2

        $dir = Join-Path $Out 'dblclick'; New-Item -ItemType Directory -Force -Path $dir | Out-Null
        $tiles = @(); $soul = $null; $second = $null
        $clock = [System.Diagnostics.Stopwatch]::StartNew()
        [Mouse]::Click($c[0], $c[1], $false)
        $first = $clock.ElapsedMilliseconds
        for ($i = 0; $i -lt 12; $i++) {
            $due = $first + 125 * $i
            while ($clock.ElapsedMilliseconds -lt $due) { Start-Sleep -Milliseconds 5 }
            if ($i -eq 2 -and -not $second) {
                [Mouse]::Click($c[0], $c[1], $true)   # the right-click, mid-hop
                $second = $clock.ElapsedMilliseconds
                $soul = Kv 'debug-soul'
                $soulAt = $clock.ElapsedMilliseconds
            }
            $bmp = Grab $gx $gy $size $size
            $t = $clock.ElapsedMilliseconds - $first
            $path = Join-Path $dir ('t{0:D4}ms.png' -f $t)
            $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
            $tiles += $path
        }
        Contact-Sheet $tiles 6 240 (Join-Path $Out 'poke-then-menu-strip.png')
        $m = Wait-Menu 'true' 1500 'card open after the right-click'
        Screenshot 'poke-then-menu.png' | Out-Null
        $after = Info
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Write-Host "    clicks at $first and $second ms; soul $($soul.hopping)/happy $($soul.happy) at $soulAt ms; face at rest $($rest.face) ($($rest.faceSwaps) swaps), after $($after.face) ($($after.faceSwaps) swaps)"
        $errors = @()
        foreach ($b in $ref.buttons) {
            $d = $m.buttons | Where-Object id -eq $b.id
            if (-not $d -or [math]::Abs($d.x - $b.x) -gt 3 -or [math]::Abs($d.y - $b.y) -gt 3) { $errors += "button $($b.id) at ($($d.x),$($d.y)), at rest ($($b.x),$($b.y))" }
        }
        if ($soul.hopping -ne 'false') { $errors += 'still hopping once the menu opened' }
        if ($soul.happy -ne 'false') { $errors += 'the joy face stayed once the menu opened' }
        if ($after.face -ne $rest.face) { $errors += "her face is $($after.face) with the menu open, $($rest.face) at rest" }
        # A poke face, then the joy face, then (menu) her own face: three swaps at most; more is a face flickering.
        if ([int]$after.faceSwaps - [int]$rest.faceSwaps -gt 3) { $errors += "$([int]$after.faceSwaps - [int]$rest.faceSwaps) face swaps in 1.5 s" }
        if ($errors.Count) { throw ($errors -join '; ') }
    }
    Step 'no ghost: a mood cross-fade at the hop''s squash shows one outline of her' {
        # The owner's phone video showed a squashed body over a taller, translucent one. Frozen at the anticipation
        # (+0.045 s) and landing (+0.56 s) squash, her mood cross-fades (idle Calm <-> back Happy, neither squishes)
        # while frames are grabbed; every frame must be a mix of the settled pictures before and after (a blink or a
        # twinkle may add a few dozen pixels; a second outline of her body adds about a thousand).
        # Since 0.11 a face change is a blink: both eyes shut a moment (~300 px lighter than both pictures, by design): limit 600.
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Pose-Body 500 330 | Out-Null
        [Mouse]::Move(5, 5)
        Start-Sleep -Milliseconds 800
        $st = State
        $size = 240; $gx = [int]($st.x + $st.width / 2 - $size / 2); $gy = [int]($st.y + $st.height / 2 - $size / 2)
        $dir = Join-Path $Out 'ghost'; New-Item -ItemType Directory -Force -Path $dir | Out-Null
        $found = @(); $tiles = @(); $report = @()
        try {
            foreach ($t in @('0.045', '0.56')) {
                Soul-Freeze ('"floatT":"0","hopT":"' + $t + '"') | Out-Null
                Send '{"type":"cmd","name":"expression","args":{"key":"idle"}}' | Out-Null
                Start-Sleep -Milliseconds 600
                foreach ($key in @('back', 'idle')) {
                    $g = Grab $gx $gy $size $size; $before = Bytes $g; $g.Dispose()
                    Send ('{"type":"cmd","name":"expression","args":{"key":"' + $key + '"}}') | Out-Null
                    $frames = @(); $clock = [System.Diagnostics.Stopwatch]::StartNew()
                    while ($clock.ElapsedMilliseconds -lt 320) { $frames += , @($clock.ElapsedMilliseconds, (Grab $gx $gy $size $size)) }
                    Start-Sleep -Milliseconds 500
                    $g = Grab $gx $gy $size $size; $after = Bytes $g; $g.Dispose()
                    $k = 0
                    foreach ($f in $frames) {
                        $extra = [Ghost]::Extra((Bytes $f[1]), $before, $after, 60)
                        $report += "$t>$key@$($f[0]):$extra"
                        if ($extra -gt 600) { $found += "hop $t to $key at $($f[0]) ms: $extra px beyond both pictures" }
                        if ($k++ % 3 -eq 0) { $path = Join-Path $dir ("{0}-{1}-{2:D3}ms.png" -f $t, $key, $f[0]); $f[1].Save($path); $tiles += $path }
                        $f[1].Dispose()
                    }
                }
            }
        }
        finally { Soul-Freeze '' | Out-Null }
        Write-Host "    pixels beyond both pictures (pose>mood@ms:px): $($report -join ' ')"
        Contact-Sheet $tiles 6 200 (Join-Path $Out 'ghost-strip.png')
        if ($found.Count) { throw "a ghost: $($found -join '; ')" }
    }
    Step 'Esc closes it' {
        $c = Body-Centre
        [Mouse]::Click($c[0], $c[1], $true)
        Wait-Menu 'true' 2000 'menu open after a right-click' | Out-Null
        Start-Sleep -Milliseconds 300
        if ((Menu).open -ne 'true') { throw 'the menu closed by itself' }
        [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
        Wait-Menu 'false' 1000 'menu closed by Esc' | Out-Null
    }
    Step 'a click outside closes it and nothing else happens' {
        $c = Body-Centre
        [Mouse]::Click($c[0], $c[1], $true)
        Wait-Menu 'true' 2000 'card open' | Out-Null
        Start-Sleep -Milliseconds 300
        $before = (State).expression
        [Mouse]::Click($c[0] - 400, $c[1] + 250, $false)
        Wait-Menu 'false' 1000 'menu closed by a click outside' | Out-Null
        if ((State).expression -ne $before) { throw "expression changed to $((State).expression)" }
    }
    Step 'items work by real clicks' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        $m = Wait-Menu 'true' 1000 'card open'
        Start-Sleep -Milliseconds 600
        $b = $m.buttons | Where-Object id -eq 'play'
        [Mouse]::Click([int]$b.x, [int]$b.y, $false)
        Start-Sleep -Milliseconds 600
        $m = Menu
        if ($m.view -ne 'play') { throw "view is '$($m.view)' after clicking play" }
        if ((Ids $m) -ne 'game-chase,game-hide,game-ball,game-stars,play-random,back') { throw "play drill: $(Ids $m)" }
        [Mouse]::Move(5, 5)
        Start-Sleep -Milliseconds 300
        Screenshot 'menu-play.png' | Out-Null
        $b = $m.buttons | Where-Object id -eq 'back'
        [Mouse]::Click([int]$b.x, [int]$b.y, $false)
        Start-Sleep -Milliseconds 500
        if ((Menu).view -ne 'main') { throw "view is '$((Menu).view)' after back" }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Wait-Menu 'false' 1000 'card closed' | Out-Null
    }
    Step 'from every corner the card is on screen and never over her' {
        $n = 0
        foreach ($corner in @(@($Work.Left, $Work.Top), @(($Work.Right - 80), $Work.Top), @($Work.Left, ($Work.Bottom - 80)), @(($Work.Right - 80), ($Work.Bottom - 80)))) {
            $n++
            Pose-Body $corner[0] $corner[1] | Out-Null
            Send '{"type":"cmd","name":"menu-open"}' | Out-Null
            $m = Wait-Menu 'true' 1000 "card open in corner $n"
            $st = State
            $cx, $cy, $cw, $ch = $m.card -split ',' | ForEach-Object { [double]$_ }
            if ($cx -lt $Work.Left -or $cy -lt $Work.Top -or $cx + $cw -gt $Work.Right + 1 -or $cy + $ch -gt $Work.Bottom + 1) { throw "corner ${n}: card $($m.card) is off the work area $Work" }
            if ($cx -lt $st.x + $st.width -and $cx + $cw -gt $st.x -and $cy -lt $st.y + $st.height -and $cy + $ch -gt $st.y) { throw "corner ${n}: card $($m.card) is over her body ($($st.x),$($st.y))" }
            foreach ($b in $m.buttons) {
                if ($b.x -lt $Work.Left -or $b.y -lt $Work.Top -or $b.x -gt $Work.Right -or $b.y -gt $Work.Bottom) { throw "corner ${n}: $($b.id) at ($($b.x),$($b.y)) is off the work area" }
            }
            Start-Sleep -Milliseconds 600
            Screenshot "menu-corner-$n.png" | Out-Null
            Send '{"type":"cmd","name":"menu-close"}' | Out-Null
            Wait-Menu 'false' 1000 'card closed' | Out-Null
        }
        Pose-Body 900 450 | Out-Null
    }
    Step 'hide closes the menu and hides her' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'menu open' | Out-Null
        Press 'hide'
        Wait-Menu 'false' 1000 'menu closed after hide' | Out-Null
        Wait-State { param($st) $st.hidden } 2000 'hidden' | Out-Null
        Send '{"type":"cmd","name":"show"}' | Out-Null
        Wait-State { param($st) -not $st.hidden } 3000 'shown again' | Out-Null
        Start-Sleep -Seconds 2
    }
    Step 'play makes her move' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'menu open' | Out-Null
        Press 'play'
        $ids = Ids (Menu)
        if ($ids -ne 'game-chase,game-hide,game-ball,game-stars,play-random,back') { throw "play drill: $ids" }
        Press 'play-random'
        Wait-Menu 'false' 1000 'menu closed after play' | Out-Null
        Wait-State { param($st) $st.motion -notin 'Hover', 'EyesFollow' } 1500 'a move' | Out-Null
        Start-Sleep -Seconds 9
    }
    Step 'the menu closes when she hides' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'menu open' | Out-Null
        Send '{"type":"cmd","name":"hide","args":{"minutes":"1"}}' | Out-Null
        Wait-Menu 'false' 1000 'menu closed by hiding' | Out-Null
        Send '{"type":"cmd","name":"show"}' | Out-Null
        Start-Sleep -Seconds 2
    }
    Step 'no drag while the menu is open' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'menu open' | Out-Null
        $before = State
        $c = Body-Centre
        & agent-desktop --headed drag --from-xy ('{0},{1}' -f $c[0], $c[1]) --to-xy ('{0},{1}' -f ($c[0] + 200), ($c[1] + 60)) --duration 600 --drop-delay 200 --timeout-ms 8000 | Out-Null
        $after = State
        if ([math]::Abs($after.x - $before.x) -gt 4 -or [math]::Abs($after.y - $before.y) -gt 4) { throw "she moved from ($($before.x),$($before.y)) to ($($after.x),$($after.y))" }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
    }
    Step 'a 25-minute timer runs with its ring' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'menu open' | Out-Null
        Press 'timer'
        $ids = Ids (Menu)
        if ($ids -ne 'timer-5,timer-15,timer-25,timer-45,timer-custom,back') { throw "timer options: $ids" }
        Start-Sleep -Milliseconds 400
        Screenshot 'menu-timer.png' | Out-Null
        Press 'timer-25'
        $t = Kv 'debug-timer'
        if ($t.running -ne 'true' -or [int]$t.remaining -lt 1490 -or [int]$t.remaining -gt 1500) { throw "timer: running=$($t.running) remaining=$($t.remaining)" }
        Start-Sleep -Milliseconds 800
        Screenshot 'timer-ring.png' | Out-Null
    }
    Step 'the timer menu offers to stop it' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'menu open' | Out-Null
        Press 'timer'
        $ids = Ids (Menu)
        if ($ids -ne 'timer-cancel,back') { throw "running timer options: $ids" }
        Press 'timer-cancel'
        if ((Kv 'debug-timer').running -ne 'false') { throw 'timer still running' }
    }
    Step 'a typed time in Arabic digits' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'menu open' | Out-Null
        Press 'timer'
        Press 'timer-custom'
        Start-Sleep -Milliseconds 400
        Type-InBubble ([string][char]0x0662) -Enter
        Start-Sleep -Milliseconds 300
        $t = Kv 'debug-timer'
        if ($t.running -ne 'true' -or [int]$t.remaining -lt 110 -or [int]$t.remaining -gt 120) { throw "typed timer: running=$($t.running) remaining=$($t.remaining)" }
        if ((Kv 'debug-bubble').open -ne 'false') { throw 'the bubble is still open' }
    }
    Step 'when it ends she shows it and a poke dismisses it' {
        Send '{"type":"cmd","name":"timer","args":{"seconds":"3"}}' | Out-Null
        Wait-State { param($st) $st.expression -eq 'timer-done' } 6000 'timer-done face' | Out-Null
        # 0.25: the end of a timer may ring her bell (#86), and beside a window she knocks (#57) half the time instead of Attention.
        Wait-State { param($st) $st.motion -in 'Attention', 'TapWindow', 'RingBell' } 2500 'her attention move (or her bell, or a knock)' | Out-Null
        Start-Sleep -Seconds 4
        if ((Kv 'debug-timer').running -ne 'false') { throw 'timer still running after it ended' }
        $c = Body-Centre
        [Mouse]::Click($c[0], $c[1], $false)
        Wait-State { param($st) $st.expression -notin 'timer-done' } 2500 'timer face dismissed by a poke' | Out-Null
        Start-Sleep -Seconds 2
    }
    Step 'do not disturb for 30 minutes, and the tile turns it off' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'card open' | Out-Null
        Press 'dnd'
        $ids = Ids (Menu)
        if ($ids -ne 'dnd-30,dnd-60,dnd-120,dnd-on,back') { throw "dnd options: $ids" }
        Start-Sleep -Milliseconds 400
        Screenshot 'menu-hush.png' | Out-Null
        Press 'dnd-30'
        Wait-State { param($st) $st.expression -eq 'dnd' } 2000 'dnd face' | Out-Null
        if ((Kv 'debug-dnd').on -ne 'true') { throw 'dnd is off' }
        Send '{"type":"cmd","name":"life","args":{"gap":"2"}}' | Out-Null
        $end = (Get-Date).AddSeconds(10)
        while ((Get-Date) -lt $end) {
            Start-Sleep -Milliseconds 400
            $m = (State).motion
            if ($m -notin 'Hover', 'Breathe') { throw "big move '$m' during do-not-disturb" }
        }
        Send '{"type":"cmd","name":"life","args":{"gap":"600"}}' | Out-Null
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        $m = Wait-Menu 'true' 1000 'card open'
        if ($m.hush -ne 'true') { throw "hush=$($m.hush) with do-not-disturb on" }
        if ((Text64 $m.line64) -ne 'عم اسكت هلق') { throw "header line: $(Text64 $m.line64)" }
        if ($m.fact -ne 'hush') { throw "fact: $($m.fact)" }
        Start-Sleep -Milliseconds 400
        Screenshot 'menu-hushed.png' | Out-Null
        Press 'dnd'
        Wait-Menu 'false' 1000 'card closed after the hush tile' | Out-Null
        if ((Kv 'debug-dnd').on -ne 'false') { throw 'the hush tile did not turn do-not-disturb off' }
        Wait-State { param($st) $st.expression -eq 'idle' } 2000 'dnd face gone' | Out-Null
    }
    Step 'fullscreen while DND is on keeps both' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'menu open' | Out-Null
        Press 'dnd'
        Press 'dnd-on'
        Wait-State { param($st) $st.expression -eq 'dnd' } 2000 'dnd face' | Out-Null
        $w = Start-TestWindow 'borderless'
        try { Wait-State { param($st) $st.hidden } 4000 'hidden over fullscreen' | Out-Null }
        finally { $w.Kill() }
        Wait-State { param($st) -not $st.hidden } 5000 'back after fullscreen' | Out-Null
        Wait-State { param($st) $st.expression -eq 'dnd' } 4000 'dnd face after fullscreen (after her hello-back face)' | Out-Null
        if ((Kv 'debug-dnd').on -ne 'true') { throw 'dnd turned off by fullscreen' }
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Press 'dnd'
    }
    Step 'a quick note is saved and shown next time' {
        $notes = Join-Path $env:APPDATA 'Sahar\notes.json'
        Remove-Item $notes -ErrorAction SilentlyContinue
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'menu open' | Out-Null
        Press 'note'
        Start-Sleep -Milliseconds 400
        $text = -join ([char[]](0x0627, 0x0634, 0x062A, 0x0631, 0x064A, 0x0020, 0x062E, 0x0628, 0x0632))   # اشتري خبز
        Type-InBubble $text -Enter
        Wait-State { param($st) $st.expression -eq 'notification' } 2000 'the note face' | Out-Null
        if (-not (Test-Path $notes)) { throw 'notes.json not written' }
        $saved = @((Get-Content $notes -Raw -Encoding UTF8) | ConvertFrom-Json)
        if ($saved.Count -ne 1 -or $saved[0].text -ne $text) { throw "notes.json: $(Get-Content $notes -Raw)" }
        Start-Sleep -Seconds 2
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'menu open' | Out-Null
        Press 'note'
        Start-Sleep -Milliseconds 400
        $lines = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String((Kv 'debug-bubble').lines64)) -split "`n"
        if ($lines[0] -ne $text) { throw "bubble lines: $($lines -join ' | ')" }
        Wait-Surface 'panel' | Out-Null
        Close-Panel
        if ((Kv 'debug-bubble').open -ne 'false') { throw 'Esc did not close the card' }
        $count = ((Get-Content $notes -Raw -Encoding UTF8) | ConvertFrom-Json).Count
        if ($count -ne 1) { throw "$count notes after Esc" }
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Press 'note'
        Start-Sleep -Milliseconds 400
        Wait-Surface 'panel' | Out-Null
        Screenshot 'note-bubble.png' | Out-Null
        Close-Panel
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Press 'timer'
        Press 'timer-custom'
        Start-Sleep -Milliseconds 400
        Wait-Surface 'panel' | Out-Null
        Screenshot 'timer-bubble.png' | Out-Null
        Close-Panel
    }
    Step 'four notes: the bubble shows the last three, newest first' {
        foreach ($n in 2, 3, 4) {
            Send '{"type":"cmd","name":"menu-open"}' | Out-Null
            Wait-Menu 'true' 1000 'menu open' | Out-Null
            Press 'note'
            Start-Sleep -Milliseconds 300
            Type-InBubble "note $n" -Enter
            Start-Sleep -Milliseconds 300
        }
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'menu open' | Out-Null
        Press 'note'
        Start-Sleep -Milliseconds 300
        $lines = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String((Kv 'debug-bubble').lines64)) -split "`n"
        if (($lines -join ',') -ne 'note 4,note 3,note 2') { throw "bubble lines: $($lines -join ',')" }
        Close-Panel
    }
    Step 'the show plays every step with a caption' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Send '{"type":"cmd","name":"life","args":{"gap":"2"}}' | Out-Null
        $actions = [int](Life).actions
        $r = Send '{"type":"cmd","name":"showcase","args":{"from":"46"}}'   # the expressions (motions 26–36 made 30+ slow)
        if (-not $r.ok) { throw "showcase not ok: $($r.error)" }
        $seen = @{}
        $deadline = (Get-Date).AddSeconds(35)
        $shot = $false
        do {
            Start-Sleep -Milliseconds 500
            $s = Kv 'debug-showcase'
            if ($s.running -ne 'true') { throw "the show stopped early at $($s.step)" }
            $seen[$s.step] = $s.id
            if (-not $shot -and $seen.Count -ge 2) { Start-Sleep -Milliseconds 400; Screenshot 'showcase.png' | Out-Null; $shot = $true }
        } while ($seen.Count -lt 8 -and (Get-Date) -lt $deadline)
        Write-Host "    steps seen: $(($seen.Values) -join ', ')"
        if ($seen.Count -lt 8) { throw "only $($seen.Count) steps in 35 s" }
        if ([int](Life).actions -ne $actions) { throw 'she did her own things during the show' }
        $c = Body-Centre
        [Mouse]::Click($c[0], $c[1], $false)
        Start-Sleep -Milliseconds 600
        if ((Kv 'debug-showcase').running -ne 'false') { throw 'a click did not stop the show' }
        Send '{"type":"cmd","name":"life","args":{"gap":"600"}}' | Out-Null
        Start-Sleep -Seconds 2
    }
    Step 'a click on a segment starts the timer' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'card open' | Out-Null
        Press 'timer'
        Start-Sleep -Milliseconds 500
        $b = (Menu).buttons | Where-Object id -eq 'timer-15'
        [Mouse]::Click([int]$b.x, [int]$b.y, $false)
        Start-Sleep -Milliseconds 500
        $t = Kv 'debug-timer'
        if ($t.running -ne 'true' -or [int]$t.remaining -lt 890) { throw "a click on «١٥ د» did not start the timer (running=$($t.running))" }
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Press 'timer'
        Press 'timer-cancel'
    }
    Step 'a typed time she does not understand is not written to the log' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Press 'timer'
        Press 'timer-custom'
        Start-Sleep -Milliseconds 400
        Type-InBubble 'abc' -Enter
        Start-Sleep -Milliseconds 400
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -match 'not understood[^\r\n]*0061') { throw 'the log holds what was typed' }
        if ($log -notmatch 'typed time not understood \(3 characters\)') { throw 'the log does not say a typed time was not understood' }
        Start-Sleep -Seconds 2
    }
    Step 'a right-click during the show keeps the menu around her' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Send '{"type":"cmd","name":"showcase","args":{"from":"1"}}' | Out-Null
        Start-Sleep -Seconds 2
        # She flies ~320 px a second here and the click lands ~120 ms after her place is read, almost half her body
        # away (CI 51575866447): a click that missed her, so the show goes on, is made again, as he would.
        foreach ($try in 1..3) {
            $c = Body-Centre
            [Mouse]::Click($c[0], $c[1], $true)
            Start-Sleep -Milliseconds 150
            if ((Kv 'debug-showcase').running -eq 'false') { break }
            [System.Windows.Forms.SendKeys]::SendWait('{ESC}')   # whatever it opened under her
        }
        $m = Wait-Menu 'true' 2000 'menu open during the show'
        if ((Kv 'debug-showcase').running -ne 'false') { throw 'the show is still running with the menu open' }
        $c = Body-Centre
        foreach ($b in $m.buttons) {
            $d = [math]::Sqrt([math]::Pow($b.x - $c[0], 2) + [math]::Pow($b.y - $c[1], 2))
            if ($d -gt 520) { throw "button $($b.id) is $([int]$d) px from her" }   # the card beside her: ~450 px at most
        }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Start-Sleep -Seconds 2
    }
    Step 'stopping the show does not make her jump' {
        Send '{"type":"cmd","name":"showcase","args":{"from":"1"}}' | Out-Null
        Start-Sleep -Seconds 2
        $s0 = Kv 'debug-showcase'
        if ([double]$s0.captionMinX -lt $Work.Left -or [double]$s0.captionMaxX -gt $Work.Right) { throw "caption spans $($s0.captionMinX)..$($s0.captionMaxX), outside $Work" }
        $c = Body-Centre
        $p0 = State
        [Mouse]::Click($c[0], $c[1], $false)
        Start-Sleep -Milliseconds 80
        $p1 = State
        $jump = [math]::Sqrt([math]::Pow($p1.x - $p0.x, 2) + [math]::Pow($p1.y - $p0.y, 2))
        if ($jump -gt 60) { throw "she jumped $([int]$jump) px when the show stopped" }
        Start-Sleep -Seconds 2
    }
    Step 'an interrupted breath does not keep pulsing' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Breathe"}}' | Out-Null
        Start-Sleep -Milliseconds 700
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Start-Sleep -Milliseconds 300
        if ((Info).bodyScale -ne 'free') { throw "body scale after an interrupted breath: '$((Info).bodyScale)'" }
    }
    Step 'the menu and the bubble cost nothing, again and again' {
        # Absolute RAM at rest is checked by the perf stage; on the runner's software renderer, memory after this
        # busy stage is not "at rest", so here the check is what the menu adds and that repeating it does not grow.
        $before = (State).workingSetBytes
        Write-Host ("    working set before: {0:N1} MB (managed heap {1} MB)" -f ($before / 1MB), (Info).gcHeapMB)
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'menu open' | Out-Null
        Start-Sleep -Seconds 3
        $open = (State).workingSetBytes
        Write-Host ("    with the menu open: {0:N1} MB" -f ($open / 1MB))
        if ($open - $before -gt 5MB) { throw ("the open menu adds {0:N1} MB" -f (($open - $before) / 1MB)) }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        # Measured after a full collection at both ends: unsettled, the number swung with where a collection landed —
        # run 43609662178: +0.15 MB a round of garbage, then a gen-2 collection at round 13 took the managed heap from
        # 16.2 to 3.2 MB while the working set rose 5.1 MB (its new regions). What is kept is what counts.
        Start-Sleep -Seconds 1
        Write-Host "    settled before: $((Kv 'debug-gc').GetEnumerator() | Sort-Object Key | ForEach-Object { "$($_.Key)=$($_.Value)" })"
        $first = (State).workingSetBytes
        $heapFirst = [double](Kv 'debug-gc').gcHeapMB
        $rounds = [System.Collections.Generic.List[string]]::new()
        foreach ($i in 1..15) {
            Send '{"type":"cmd","name":"menu-open"}' | Out-Null
            Press 'play'
            Press 'back'
            Press 'note'
            Start-Sleep -Milliseconds 150
            Send '{"type":"cmd","name":"list-close"}' | Out-Null
            Start-Sleep -Milliseconds 150
            $ri = Info
            $rounds.Add(("{0}:{1:N1}/{2}/{3}" -f $i, ((State).workingSetBytes / 1MB), $ri.workingSetMB, $ri.gcHeapMB))
        }
        Start-Sleep -Seconds 3
        $gc = Kv 'debug-gc'
        $after = (State).workingSetBytes
        Write-Host ("    settled after: gcHeapMB={0} workingSetMB={1}" -f $gc.gcHeapMB, $gc.workingSetMB)
        if ([double]$gc.gcHeapMB - $heapFirst -gt 1) { throw ("15 rounds of menu and bubble kept {0:N1} MB more managed memory" -f ([double]$gc.gcHeapMB - $heapFirst)) }
        $ri = Info
        Write-Host "    per round (working set MB / private MB / managed heap MB): $($rounds -join ' ')"
        Write-Host ("    first {0:N1} MB; settled: working set {1} MB, managed heap {2} MB" -f ($first / 1MB), $ri.workingSetMB, $ri.gcHeapMB)
        Write-Host ("    after 15 more rounds: {0:N1} MB" -f ($after / 1MB))
        if ($after - $first -gt 5MB) { throw ("15 rounds of menu and bubble grew memory by {0:N1} MB" -f (($after - $first) / 1MB)) }
    }
    # ---- Her chat row (Task 6; the mic is deferred to the voice phase) ----
    function Chat-Type([string]$text) {
        $m = Menu
        $b = $m.buttons | Where-Object id -eq 'chat'
        [Mouse]::Click([int]$b.x, [int]$b.y, $false)
        Start-Sleep -Milliseconds 300
        $edit = [IntPtr][long](Menu).chat
        if ($edit -eq [IntPtr]::Zero) { throw 'no chat field' }
        foreach ($ch in $text.ToCharArray()) { [Shell]::PostMessage($edit, 0x0102, [IntPtr][int]$ch, [IntPtr]1) | Out-Null }
        Start-Sleep -Milliseconds 200
        [Shell]::PostMessage($edit, 0x0100, [IntPtr]0x0D, [IntPtr]1) | Out-Null
        Start-Sleep -Milliseconds 500
    }
    Step 'typing «مؤقت ٥» starts a timer, she answers and hops' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Pose-Body 900 450 | Out-Null
        Start-Sleep -Milliseconds 1200
        $c = Body-Centre
        [Mouse]::Click($c[0], $c[1], $true)
        Wait-Menu 'true' 2000 'card open' | Out-Null
        Start-Sleep -Milliseconds 400
        $hops = [int](Kv 'debug-soul').hops
        Chat-Type (-join ([char[]](0x0645, 0x0624, 0x0642, 0x062A, 0x0020, 0x0665)))   # مؤقت ٥
        $t = Kv 'debug-timer'
        if ($t.running -ne 'true' -or [int]$t.remaining -lt 290 -or [int]$t.remaining -gt 300) { throw "timer: running=$($t.running) remaining=$($t.remaining)" }
        $m = Menu
        if ((Text64 $m.line64) -ne 'تمام! شغّلت مؤقت 5 دقيقة.') { throw "reply: $(Text64 $m.line64)" }
        if ($m.draft -ne '0') { throw "the field still holds $($m.draft) characters" }
        if ([int](Kv 'debug-soul').hops -ne $hops + 1) { throw 'she did not hop' }
        Start-Sleep -Milliseconds 300
        Screenshot 'menu-chat-reply.png' | Out-Null
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw -Encoding UTF8
        if ($log -notmatch 'chat: Timer') { throw 'the log does not say a timer command came' }
        if ($log -match [string][char]0x0645 + [char]0x0624 + [char]0x0642 + [char]0x062A) { throw 'the log holds what was typed' }
        Press 'timer'
        Press 'timer-cancel'
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'card open again' | Out-Null
    }
    Step '0.15.0: «مؤقت ٥ ثواني» is five SECONDS on the fast path, and it ends' {
        Chat-Type (-join ([char[]](0x0645, 0x0624, 0x0642, 0x062A, 0x0020, 0x0665, 0x0020, 0x062B, 0x0648, 0x0627, 0x0646, 0x064A)))   # مؤقت ٥ ثواني
        $t = Kv 'debug-timer'
        if ($t.running -ne 'true' -or [int]$t.remaining -gt 5) { throw "5 s timer: running=$($t.running) remaining=$($t.remaining)" }
        if ((Text64 (Menu).line64) -ne 'تمام! شغّلت مؤقت 5 ثواني.') { throw "reply: $(Text64 (Menu).line64)" }
        Start-Sleep -Milliseconds 6500
        if ((Kv 'debug-timer').running -ne 'false') { throw 'the 5 s timer did not end' }
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw -Encoding UTF8
        if ($log -notmatch 'timer: 5 s') { throw 'the log does not say a 5 s timer' }
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'card open again' | Out-Null
    }
    Step 'an unknown line gets her learning reply, then her question again' {
        Chat-Type (-join ([char[]](0x0634, 0x0648, 0x0020, 0x0627, 0x0633, 0x0645, 0x0643)))   # شو اسمك
        $m = Menu
        if ((Text64 $m.line64) -ne 'سمعتك! لسا عم اتعلّم الحكي، وقريباً بجاوبك على كل شي.') { throw "reply: $(Text64 $m.line64)" }
        Start-Sleep -Milliseconds 6500
        if ((Text64 (Menu).line64) -ne 'شو بدك نعمل؟') { throw "after 6.5 s: $(Text64 (Menu).line64)" }
    }
    Step '«نلعب» opens the games' {
        Chat-Type (-join ([char[]](0x0646, 0x0644, 0x0639, 0x0628)))   # نلعب
        if ((Menu).view -ne 'play') { throw "view: $((Menu).view)" }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Wait-Menu 'false' 1000 'card closed' | Out-Null
    }
    Step 'no mic on this machine (deferred to the voice phase)' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        $m = Wait-Menu 'true' 1000 'card open'
        if ($m.mic -ne 'false' -or (Ids $m) -match 'mic') { throw "mic=$($m.mic) ids=$(Ids $m)" }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
    }
    Step 'Esc in the chat field closes the card' {
        $c = Body-Centre
        [Mouse]::Click($c[0], $c[1], $true)
        Wait-Menu 'true' 2000 'card open' | Out-Null
        Start-Sleep -Milliseconds 300
        $b = (Menu).buttons | Where-Object id -eq 'chat'
        [Mouse]::Click([int]$b.x, [int]$b.y, $false)
        Start-Sleep -Milliseconds 300
        if ((Menu).caret -ne 'true') { throw 'no caret in the chat field after a click on it' }
        [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
        Wait-Menu 'false' 1000 'card closed by Esc from the chat field' | Out-Null
    }
    # ---- Review fixes (0.11 fix pass): what the owner would see ----
    Step 'closing keeps the overlay until the card has faded' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'card open' | Out-Null
        Start-Sleep -Milliseconds 700
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        $o = Overlay
        if ($o.needs -notmatch 'menu') { throw "the overlay let go of the card at once (needs=$($o.needs)): the closing card is torn" }
        Start-Sleep -Milliseconds 700
        if ((Overlay).needs -ne 'none') { throw "needs left after the close: $((Overlay).needs)" }
    }
    Step 'the chat field appears with the card, exactly over its field' {
        $c = Body-Centre
        [Mouse]::Click($c[0], $c[1], $true)
        $deadline = (Get-Date).AddSeconds(3)
        do { $m = Menu; Start-Sleep -Milliseconds 50 } while ($m.chatShown -ne 'true' -and (Get-Date) -lt $deadline)
        Write-Host "    chatAt=$($m.chatAt) openEnd=$($m.openEnd) chatRect=$($m.chatRect)"
        if ([int]$m.openEnd -lt 0 -or [int]$m.chatAt -lt [int]$m.openEnd) { throw "the chat field showed at $($m.chatAt) ms, the card finished opening at $($m.openEnd) ms" }
        $b = $m.buttons | Where-Object id -eq 'chat'
        $l, $t, $r, $bt = $m.chatRect -split ',' | ForEach-Object { [double]$_ }
        if ([math]::Abs(($l + $r) / 2 - $b.x) -gt 1 -or [math]::Abs(($t + $bt) / 2 - $b.y) -gt 1 -or [math]::Abs(($r - $l) - $b.w) -gt 2 -or [math]::Abs(($bt - $t) - $b.h) -gt 2) {
            throw "the chat popup $($m.chatRect) is not over the drawn field ($($b.x),$($b.y) $($b.w)x$($b.h))"
        }
    }
    Step 'a click on the field''s padding still gives the caret' {
        $l, $t, $r, $bt = (Menu).chatRect -split ',' | ForEach-Object { [int]$_ }
        [Mouse]::Click($l + 3, [int](($t + $bt) / 2), $false)
        Start-Sleep -Milliseconds 300
        if ((Menu).caret -ne 'true') { throw 'no caret after a click on the field''s padding' }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Wait-Menu 'false' 1000 'card closed' | Out-Null
    }
    Step 'a countdown in the header does not redraw the chat field' {
        Send '{"type":"cmd","name":"timer","args":{"seconds":"300"}}' | Out-Null
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'card open' | Out-Null
        Start-Sleep -Milliseconds 800
        $first = [int](Menu).chatShows
        Start-Sleep -Milliseconds 3200
        $m = Menu
        if ($m.fact -ne 'timer') { throw "fact: $($m.fact)" }
        if ([int]$m.chatShows -ne $first) { throw "the chat field was placed again $([int]$m.chatShows - $first) times in 3 s (flicker)" }
        Press 'timer'
        Press 'timer-cancel'
    }
    Step 'a Windows setting change keeps the card and the draft' {
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Start-Sleep -Milliseconds 500
        $c = Body-Centre
        [Mouse]::Click($c[0], $c[1], $true)
        Wait-Menu 'true' 2000 'card open' | Out-Null
        Start-Sleep -Milliseconds 500
        $edit = [IntPtr][long](Menu).chat
        foreach ($ch in 'abc'.ToCharArray()) { [Shell]::PostMessage($edit, 0x0102, [IntPtr][int]$ch, [IntPtr]1) | Out-Null }
        Start-Sleep -Milliseconds 200
        $h = [Shell]::FindWindow('Sahar.Engine', 'Sahar')
        [Shell]::PostMessage($h, 0x001A, [IntPtr]0, [IntPtr]0) | Out-Null   # WM_SETTINGCHANGE
        Start-Sleep -Milliseconds 600
        $m = Menu
        if ($m.open -ne 'true') { throw 'a setting change closed the card' }
        if ($m.draft -ne '3') { throw "the draft holds $($m.draft) characters" }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Wait-Menu 'false' 1000 'card closed' | Out-Null
    }
    Step 'the shortcut does nothing during a game' {
        Send '{"type":"cmd","name":"game-start","args":{"kind":"Chase","seconds":"30"}}' | Out-Null
        Start-Sleep -Milliseconds 800
        [System.Windows.Forms.SendKeys]::SendWait('^%s')
        Start-Sleep -Milliseconds 700
        $open = (Menu).open; $running = (Game).running
        Send '{"type":"cmd","name":"game-stop"}' | Out-Null
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        if ($open -ne 'false') { throw 'the shortcut opened the card over a game' }
        if ($running -ne 'true') { throw 'the shortcut ended the game' }
        Start-Sleep -Seconds 3
    }
    Step 'a failing swap never freezes the overlay' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Pose-Body 900 450 | Out-Null
        Start-Sleep -Milliseconds 500
        Send '{"type":"cmd","name":"debug-swap-throw"}' | Out-Null
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Start-Sleep -Milliseconds 1500
        $m = Menu; $o = Overlay
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        if ($o.swapping -ne 'false') { throw 'the overlay is stuck mid-swap' }
        if ($m.shown -ne 'true') { throw 'the card never appeared after a failing swap' }
        Start-Sleep -Milliseconds 600
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Start-Sleep -Milliseconds 1000
        if ((Menu).shown -ne 'true') { throw 'the card did not appear the next time' }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
    }
    Step 'face changes reuse their animations' {
        $before = [int](Info).faceAnims
        foreach ($i in 1..10) {
            Send '{"type":"cmd","name":"expression","args":{"key":"back"}}' | Out-Null; Start-Sleep -Milliseconds 300
            Send '{"type":"cmd","name":"expression","args":{"key":"idle"}}' | Out-Null; Start-Sleep -Milliseconds 300
        }
        $made = [int](Info).faceAnims - $before
        if ($made -gt 12) { throw "20 face changes made $made new animations" }
    }
    # ---- The card follows its settings (Task 7): each step writes settings.json and restarts her. ----
    $script:settingsPath = Join-Path $env:APPDATA 'Sahar\settings.json'
    $script:settingsKept = if (Test-Path $script:settingsPath) { Get-Content $script:settingsPath -Raw } else { $null }
    function Restart-With([string]$json) {
        Stop-Engine
        New-Item -ItemType Directory -Force -Path (Split-Path $script:settingsPath) | Out-Null
        Set-Content -Path $script:settingsPath -Value $json -Encoding UTF8
        Start-Engine
        Pose-Body 900 450 | Out-Null
        [Mouse]::Move(5, 5)
        Start-Sleep -Milliseconds 500
    }
    Step 'the settings door opens the app' {
        Restart-With '{ "helloDone": true }'
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 1000 'card open' | Out-Null
        Press 'settings'
        $deadline = (Get-Date).AddSeconds(10)
        while (-not (Get-Process -Name 'Sahar.Settings' -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 200 }
        $apps = @(Get-Process -Name 'Sahar.Settings' -ErrorAction SilentlyContinue)
        if (-not $apps.Count) { throw 'no Sahar.Settings process' }
        Start-Sleep -Seconds 2
        $apps | ForEach-Object { try { $_.CloseMainWindow() | Out-Null; if (-not $_.WaitForExit(5000)) { $_.Kill() } } catch { } }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
    }
    Step 'the shortcut opens the card with the focus in the chat row' {
        # No settings app for this one engine start: then the card has no settings button (hidden, not greyed out).
        $app = Join-Path (Split-Path $Exe) 'Sahar.Settings'
        $aside = "$app.aside"
        # 0.16: her surface host runs from that folder (and is started again once if it dies): she quits first, and
        # the host with her, before the folder moves.
        Stop-Engine
        $deadline = (Get-Date).AddSeconds(20)
        while ((Get-Process Sahar.Settings -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$app\*" }) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 250 }
        # Retried: a scanner can hold the freshly downloaded folder for a moment (run 43609662178: access denied).
        if (Test-Path $app) { Retry-Rename $app $aside }
        try {
            Restart-With '{ "helloDone": true }'
            [System.Windows.Forms.SendKeys]::SendWait('^%s')
            $m = Wait-Menu 'true' 2000 'card open by Ctrl+Alt+S'
            Start-Sleep -Milliseconds 400
            $m = Menu
            if ($m.focus -ne 'chat' -or $m.caret -ne 'true') { throw "focus: $($m.focus) caret: $($m.caret)" }
            $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
            if ($log -notmatch 'menu: open \(shortcut\)') { throw 'the log does not say the shortcut opened it' }
            if ((Ids $m) -match 'settings') { throw 'a settings button without the settings app' }
            [System.Windows.Forms.SendKeys]::SendWait('^%s')
            Wait-Menu 'false' 1000 'card closed by the shortcut again' | Out-Null
        }
        finally { if (Test-Path $aside) { Retry-Rename $aside $app } }
    }
    Step 'only the chosen items show' {
        Restart-With '{ "helloDone": true, "menuItems": ["play", "timer"] }'
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        $m = Wait-Menu 'true' 1000 'card open'
        if ((Ids $m) -ne 'play,timer,settings') { throw "buttons: $(Ids $m)" }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
    }
    Step 'right-click only' {
        Restart-With '{ "helloDone": true, "menuOpen": "right" }'
        $c = Body-Centre
        [Mouse]::DoubleClick($c[0], $c[1])
        Start-Sleep -Milliseconds 700
        if ((Menu).open -ne 'false') { throw 'a double-click opened it' }
        Start-Sleep -Milliseconds 1200
        [Mouse]::Click($c[0], $c[1], $true)
        Wait-Menu 'true' 2000 'card open by a right-click' | Out-Null
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
    }
    Step 'double-click only' {
        Restart-With '{ "helloDone": true, "menuOpen": "double" }'
        $c = Body-Centre
        [Mouse]::Click($c[0], $c[1], $true)
        Start-Sleep -Milliseconds 700
        if ((Menu).open -ne 'false') { throw 'a right-click opened it' }
        [Mouse]::DoubleClick($c[0], $c[1])
        Wait-Menu 'true' 2000 'card open by a double-click' | Out-Null
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -notmatch 'menu: open \(double\)') { throw 'the log does not say a double-click opened it' }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
    }
    Step 'in the middle of the screen' {
        Restart-With '{ "helloDone": true, "menuPlace": "center" }'
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        $m = Wait-Menu 'true' 1000 'card open'
        $cx, $cy, $cw, $ch = $m.card -split ',' | ForEach-Object { [double]$_ }
        $dx = $cx + $cw / 2 - ($Work.Left + $Work.Width / 2); $dy = $cy + $ch / 2 - ($Work.Top + $Work.Height / 2)
        if ([math]::Abs($dx) -gt 2 -or [math]::Abs($dy) -gt 2) { throw "card centre is ($dx,$dy) from the work area's" }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
    }
    Step 'the header shows nothing when asked' {
        Restart-With '{ "helloDone": true, "menuHeader": "none" }'
        Send '{"type":"cmd","name":"timer","args":{"seconds":"300"}}' | Out-Null
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        $m = Wait-Menu 'true' 1000 'card open'
        if ($m.fact -ne 'none') { throw "fact: $($m.fact)" }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
    }
    Step 'a dark card' {
        Restart-With '{ "helloDone": true, "appearance": "dark" }'
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        $m = Wait-Menu 'true' 1000 'card open'
        if ($m.dark -ne 'true') { throw "dark=$($m.dark)" }
        Start-Sleep -Milliseconds 600
        $shot = Screenshot 'menu-card-dark.png'
        $cx, $cy, $cw, $ch = $m.card -split ',' | ForEach-Object { [double]$_ }
        $px = Pixel $shot ([int]($cx + 70)) ([int]($cy + 84))
        $want = [System.Drawing.ColorTranslator]::FromHtml('#3A3450')
        if ([math]::Abs($px.R - $want.R) -gt 6 -or [math]::Abs($px.G - $want.G) -gt 6 -or [math]::Abs($px.B - $want.B) -gt 6) { throw "header pixel $($px.R),$($px.G),$($px.B), want 58,52,80" }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
    }
    Step 'a taken shortcut is refused, and she carries on' {
        $marker = Join-Path $env:TEMP 'sahar-hotkey-holder.txt'
        Remove-Item $marker -ErrorAction SilentlyContinue
        # A script file: a -Command line with quotes in it is mangled on its way through Start-Process.
        $script = Join-Path $env:TEMP 'sahar-hotkey-holder.ps1'
        Set-Content -Path $script -Encoding UTF8 -Value @"
Add-Type -TypeDefinition 'public static class HK { [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool RegisterHotKey(System.IntPtr h, int id, uint m, uint vk); }'
`$ok = [HK]::RegisterHotKey([System.IntPtr]::Zero, 7, 3, 0x4B)
Set-Content -Path '$marker' -Value `$ok
Start-Sleep -Seconds 60
"@
        $holder = Start-Process -FilePath 'pwsh' -PassThru -ArgumentList '-NoProfile', '-File', $script
        try {
            $deadline = (Get-Date).AddSeconds(20)
            $held = ''
            while (-not $held -and (Get-Date) -lt $deadline) {
                Start-Sleep -Milliseconds 200
                if (Test-Path $marker) { $held = "$(Get-Content $marker -Raw -ErrorAction SilentlyContinue)".Trim() }
            }
            Write-Host "    the helper holds Ctrl+Alt+K: $held"
            if ($held -ne 'True') { throw "the helper could not take Ctrl+Alt+K ($held)" }
            Restart-With '{ "helloDone": true, "menuShortcut": "Ctrl+Alt+K" }'
            Start-Sleep -Milliseconds 500
            $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
            if ($log -notmatch 'hotkey: taken') { throw 'the log does not say the shortcut was taken' }
            if ((Menu).open -ne 'false') { throw 'debug-menu: unexpected state' }
        }
        finally { if ($holder -and -not $holder.HasExited) { $holder.Kill() } }
    }
    Step 'nothing visible: the header and the Esc hint, and Esc still closes' {
        Restart-With '{ "helloDone": true, "menuItems": [], "menuHeader": "none" }'
        $c = Body-Centre
        [Mouse]::Click($c[0], $c[1], $true)
        $m = Wait-Menu 'true' 2000 'card open'
        if ((Ids $m) -ne 'settings') { throw "buttons: $(Ids $m) (only the settings door, which is not an item)" }
        Start-Sleep -Milliseconds 400
        Screenshot 'menu-empty.png' | Out-Null
        [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
        Wait-Menu 'false' 1000 'card closed by Esc' | Out-Null
    }
    Stop-Engine
    if ($null -ne $script:settingsKept) { Set-Content -Path $script:settingsPath -Value $script:settingsKept -Encoding UTF8 -NoNewline }
    else { Remove-Item $script:settingsPath -ErrorAction SilentlyContinue }
}

Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class Clip {
    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr h);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern bool EmptyClipboard();
    [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint f, IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormat(string n);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint f, UIntPtr n);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
    static IntPtr Text(string t) {
        var h = GlobalAlloc(2, (UIntPtr)((t.Length + 1) * 2));
        var p = GlobalLock(h); var b = System.Text.Encoding.Unicode.GetBytes(t + "\0"); Marshal.Copy(b, 0, p, b.Length); GlobalUnlock(h); return h;
    }
    /// Copies text the way a password manager does: marked "don't monitor".
    public static bool CopyPrivate(string t) {
        for (int i = 0; i < 10 && !OpenClipboard(IntPtr.Zero); i++) System.Threading.Thread.Sleep(50);
        EmptyClipboard();
        SetClipboardData(13, Text(t));
        SetClipboardData(RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing"), GlobalAlloc(2, (UIntPtr)4));
        return CloseClipboard();
    }
}
'@

function Clip-Count { [int](Kv 'debug-clipboard').count }

function Stage-Senses {
    $clipJson = Join-Path $env:APPDATA 'Sahar\clipboard.json'
    Remove-Item $clipJson -ErrorAction SilentlyContinue
    Step 'start engine' { Start-Engine }
    Step 'copying text shows the copied face and lands in the history' {
        Set-Clipboard -Value 'salam sahar'
        Wait-State { param($st) $st.expression -eq 'copied' } 2500 'copied face' | Out-Null
        $c = Kv 'debug-clipboard'
        if ([int]$c.count -ne 1) { throw "history count $($c.count)" }
        if ([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($c.first)) -ne 'salam sahar') { throw 'first item is wrong' }
    }
    Step 'a password-manager style copy is never kept' {
        Start-Sleep -Seconds 1
        [Clip]::CopyPrivate('secret-123') | Out-Null
        Start-Sleep -Milliseconds 800
        if ((Clip-Count) -ne 1) { throw 'a private copy was kept' }
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -match 'secret-123') { throw 'the private text reached the log' }
    }
    Step 'thirty quick copies keep twenty and one face' {
        # Each copy is in her history before the next: still far quicker than a person copies. (Copies made faster than
        # a busy runner's clipboard chain delivers them reach her as one — run 45887095062 kept 15 of 30 at 150 ms
        # apart — and a history still filling moved the item the next step picks: run 45879305217.)
        foreach ($i in 1..30) {
            Set-Clipboard -Value "item $i"
            $deadline = (Get-Date).AddSeconds(3)
            while ((Text64 (Kv 'debug-clipboard').first) -ne "item $i") {
                if ((Get-Date) -gt $deadline) { throw "'item $i' never reached her history (count $(Clip-Count))" }
                Start-Sleep -Milliseconds 50
            }
        }
        if ((Clip-Count) -ne 20) { throw "history count $(Clip-Count)" }
        $faces = @(Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') | Where-Object { $_ -match 'clipboard: copied face' }).Count
        if ($faces -gt 2) { throw "$faces copied faces" }
    }
    Step 'picking an item puts it back on the clipboard' {
        # The fourth item as she kept it (read from her, never a fixed name), and the clipboard waited for, not slept on.
        $want = ((Text64 (Kv 'debug-clipboard').items64) -split "`n")[3]
        Send '{"type":"cmd","name":"clipboard-pick","args":{"index":"3"}}' | Out-Null
        $deadline = (Get-Date).AddSeconds(3)
        while ((Get-Clipboard) -ne $want -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 100 }
        if ((Get-Clipboard) -ne $want) { throw "clipboard holds '$(Get-Clipboard)', not '$want'" }
        Start-Sleep -Milliseconds 300   # her own put-back must not come back as a new copy
        if ((Clip-Count) -ne 20) { throw 'picking added a new item' }
    }
    Step 'the menu has the clipboard button and its list' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        $ids = Ids (Menu)
        if (($ids -split ',') -notcontains 'clipboard') { throw "no clipboard on the card: $ids" }
        Press 'clipboard'
        Start-Sleep -Milliseconds 500
        $l = Kv 'debug-list'
        if ($l.open -ne 'true' -or [int]$l.lines -ne 20) { throw "list open=$($l.open) lines=$($l.lines)" }
        Screenshot 'clipboard-list.png' | Out-Null
        Send '{"type":"cmd","name":"list-close"}' | Out-Null
    }
    Step 'downloads: a finished browser download shows its face' {
        Stop-Engine
        $script:dl = Join-Path $env:TEMP 'sahar-downloads'
        Remove-Item $script:dl -Recurse -Force -ErrorAction SilentlyContinue
        New-Item -ItemType Directory -Force -Path $script:dl | Out-Null
        Start-Engine @('--downloads', $script:dl)
        Start-Sleep -Seconds 1
        $tmp = Join-Path $script:dl 'a.zip.crdownload'
        [IO.File]::WriteAllBytes($tmp, (New-Object byte[] 4096))
        Rename-Item $tmp 'a.zip'
        Wait-State { param($st) $st.expression -eq 'download' } 3000 'download face' | Out-Null
        Wait-State { param($st) $st.expression -eq 'idle' } 12000 'back to idle' | Out-Null
        Start-Sleep -Seconds 3
    }
    Step 'downloads: a cancelled one shows nothing' {
        $tmp = Join-Path $script:dl 'b.zip.part'
        [IO.File]::WriteAllBytes($tmp, (New-Object byte[] 4096))
        Start-Sleep -Milliseconds 500
        Remove-Item $tmp
        $end = (Get-Date).AddSeconds(4)
        while ((Get-Date) -lt $end) { if ((State).expression -eq 'download') { throw 'a cancelled download showed the face' }; Start-Sleep -Milliseconds 300 }
    }
    Step 'downloads: a file written straight to its name counts once it stops growing' {
        $f = Join-Path $script:dl 'c.pdf'
        $s = [IO.File]::OpenWrite($f)
        foreach ($i in 1..3) { $s.Write((New-Object byte[] 1024), 0, 1024); $s.Flush(); Start-Sleep -Milliseconds 500 }
        $s.Close()
        Wait-State { param($st) $st.expression -eq 'download' } 6000 'download face for a direct write' | Out-Null
        Wait-State { param($st) $st.expression -eq 'idle' } 12000 'back to idle' | Out-Null
    }
    Step 'downloads: a Firefox placeholder beside its .part shows nothing' {
        New-Item -ItemType File -Path (Join-Path $script:dl 'd.mp4') | Out-Null
        [IO.File]::WriteAllBytes((Join-Path $script:dl 'd.mp4.part'), (New-Object byte[] 2048))
        $end = (Get-Date).AddSeconds(5)
        while ((Get-Date) -lt $end) { if ((State).expression -eq 'download') { throw 'the face showed when the download only started' }; Start-Sleep -Milliseconds 300 }
    }
    Step 'a comment that names an app reads right to left' {
        $text = 'صار لك ساعتين على VS Code، كيف ماشي؟'
        $b64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($text))
        Send ('{"type":"cmd","name":"say","args":{"text64":"' + $b64 + '"}}') | Out-Null
        Start-Sleep -Milliseconds 600
        Screenshot 'comment-latin.png' | Out-Null
    }
    Step 'a screenshot key shows her screenshot face' {
        [System.Windows.Forms.SendKeys]::SendWait('{PRTSC}')
        Start-Sleep -Milliseconds 300
        Write-Host "    Print Screen key events seen: $((Kv 'debug-keys').printScreen)"
        Wait-State { param($st) $st.expression -eq 'screenshot' } 3000 'screenshot face' | Out-Null
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -match 'vk=|key ') { throw 'keys reached the log' }
        Wait-State { param($st) $st.expression -eq 'idle' } 12000 'back to idle' | Out-Null
    }
    Step 'a busy CPU for two minutes makes her hot' {
        $r = Send '{"type":"cmd","name":"debug-cpu","args":{"percent":"92","count":"13"}}'
        if (-not $r.ok) { throw "debug-cpu not ok: $($r.error)" }
        Wait-State { param($st) $st.expression -eq 'hot' } 3000 'hot face' | Out-Null
    }
    Step 'camera or microphone on: quiet, only small things' {
        $r = Send '{"type":"cmd","name":"debug-cameramic","args":{"on":"true"}}'
        if (-not $r.ok) { throw "debug-cameramic not ok: $($r.error)" }
        if ((Life).quiet -ne 'true') { throw 'not quiet with the camera on' }
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Send '{"type":"cmd","name":"life","args":{"gap":"2"}}' | Out-Null
        $end = (Get-Date).AddSeconds(10)
        while ((Get-Date) -lt $end) {
            Start-Sleep -Milliseconds 400
            $m = (State).motion
            if ($m -notin 'Hover', 'Breathe') { throw "big move '$m' while the camera is on" }
        }
        Send '{"type":"cmd","name":"life","args":{"gap":"600"}}' | Out-Null
        Send '{"type":"cmd","name":"debug-cameramic","args":{"on":"false"}}' | Out-Null
        if ((Life).quiet -ne 'false') { throw 'still quiet after the camera went off' }
    }
    Step 'no comment while you type' {
        $w = Start-TestWindow 'typing'
        try {
            $end = (Get-Date).AddSeconds(2)
            while ((Get-Date) -lt $end) { [System.Windows.Forms.SendKeys]::SendWait('abc '); Start-Sleep -Milliseconds 150 }
            $r = Send '{"type":"cmd","name":"comment-now"}'
            if ($r.ok) { throw 'she commented while you typed' }
            Start-Sleep -Seconds 4   # typing ends
            & agent-desktop --headed mouse-click --xy '430,320' 2>&1 | Out-Null   # the test window in front again
            Start-Sleep -Milliseconds 500
            Write-Host "    app in front: $((Kv 'debug-apptime').app)"
            # A session counts from midnight at the latest: near midnight (CI runs at any hour), step past it first.
            $toMidnight = ((Get-Date).Date.AddDays(1) - (Get-Date)).TotalMinutes
            if ($toMidnight -lt 130) { Send ('{"type":"cmd","name":"apptime-skip","args":{"minutes":"' + [int]($toMidnight + 1) + '"}}') | Out-Null }
            Send '{"type":"cmd","name":"apptime-skip","args":{"minutes":"125"}}' | Out-Null
            $r = Send '{"type":"cmd","name":"comment-now"}'
            if (-not $r.ok) { throw "no comment after a long session: $($r.error)" }
            $c = Kv 'debug-comment'
            $text = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($c.text64))
            Write-Host "    comment: $text"
            if ($c.showing -ne 'true' -or $text -notmatch 'ساعتين|ساعة كاملة|صباح') { throw "comment: showing=$($c.showing) '$text'" }
            Start-Sleep -Milliseconds 500
            Screenshot 'comment.png' | Out-Null
            $b = Body-Centre
            [Mouse]::Click($b[0], $b[1], $false)
            Start-Sleep -Milliseconds 400
            $c = Kv 'debug-comment'
            if ($c.showing -ne 'false') { throw 'a click did not close her comment' }
            if ([int]$c.gapMinutes -le 45) { throw "the next comment waits only $($c.gapMinutes) min after being clicked away" }
            $r = Send '{"type":"cmd","name":"comment-now"}'
            if ($r.ok) { throw 'a second comment came right away' }
        }
        finally { $w.Kill() }
    }
    Step 'weather: a city with rain coming shows the rain face' {
        Stop-Engine
        $script:wx = Join-Path $env:TEMP 'sahar-weather'
        Remove-Item $script:wx -Recurse -Force -ErrorAction SilentlyContinue
        New-Item -ItemType Directory -Force -Path $script:wx | Out-Null
        '{"results":[{"name":"Damascus","latitude":33.51,"longitude":36.29}]}' | Set-Content (Join-Path $script:wx 'geocode.json')
        '{"hourly":{"time":["2026-11-06T20:00","2026-11-06T21:00"],"weather_code":[61,63],"precipitation_probability":[80,90]}}' | Set-Content (Join-Path $script:wx 'forecast.json')
        Start-Engine @('--weather-stub', $script:wx)
        Send '{"type":"cmd","name":"weather-open"}' | Out-Null
        Start-Sleep -Milliseconds 400
        Type-InBubble 'Damascus' -Enter
        Wait-State { param($st) $st.expression -eq 'rain' } 5000 'rain face' | Out-Null
        if ((Kv 'debug-weather').on -ne 'true') { throw 'weather is not on' }
        $json = Get-Content (Join-Path $env:APPDATA 'Sahar\settings.json') -Raw
        if ($json -notmatch '"weatherEnabled"\s*:\s*true') { throw "settings.json: $json" }
    }
    Step 'weather: no network keeps it off and says so' {
        Stop-Engine
        $settings = Join-Path $env:APPDATA 'Sahar\settings.json'
        Remove-Item $settings -ErrorAction SilentlyContinue
        $empty = Join-Path $env:TEMP 'sahar-weather-empty'
        New-Item -ItemType Directory -Force -Path $empty | Out-Null
        Start-Engine @('--weather-stub', $empty)
        Send '{"type":"cmd","name":"weather-open"}' | Out-Null
        Start-Sleep -Milliseconds 400
        Type-InBubble 'Damascus' -Enter
        Start-Sleep -Seconds 2
        $b = Kv 'debug-bubble'
        $err = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($b.error64))
        if ($b.open -ne 'true' -or $err -notmatch 'نت') { throw "card: open=$($b.open) '$err'" }
        if ((Kv 'debug-weather').on -ne 'false') { throw 'weather turned on without a city' }
        Close-Panel
    }
    Step 'clear all empties it' {
        Send '{"type":"cmd","name":"clipboard-clear"}' | Out-Null
        if ((Clip-Count) -ne 0) { throw 'not cleared' }
        # 1a: the files themselves go (the list, its side copies, every picture), not only their content
        $kept = @(Get-ChildItem (Split-Path $clipJson) -File | Where-Object { $_.Name -like 'clipboard.*' -or $_.Name -like 'clip-*.bmp' })
        if ($kept.Count) { throw "still there after clearing: $($kept.Name -join ', ')" }
    }
    Stop-Engine
}

function Stage-Life {
    $settingsPath = Join-Path $env:APPDATA 'Sahar\settings.json'
    $lifePath = Join-Path $env:APPDATA 'Sahar\life.json'
    Remove-Item $settingsPath, $lifePath -ErrorAction SilentlyContinue
    Step 'start engine' { Start-Engine }
    Step 'she acts on her own (10 actions in 90 s, gap 2 s)' {
        Send '{"type":"cmd","name":"pose","args":{"x":"400","y":"250"}}' | Out-Null
        $r = Send '{"type":"cmd","name":"life","args":{"gap":"2"}}'
        if (-not $r.ok) { throw "life not ok: $($r.error)" }
        $start = [int](Life).actions
        $seen = @{}
        $deadline = (Get-Date).AddSeconds(90)
        do {
            Start-Sleep -Milliseconds 500
            $m = (State).motion
            $seen[$m] = 1 + [int]$seen[$m]
            $done = [int](Life).actions - $start
        } while ($done -lt 10 -and (Get-Date) -lt $deadline)
        Write-Host "    own actions: $done; motions seen: $(($seen.Keys | Sort-Object) -join ', ')"
        Screenshot 'life-acting.png' | Out-Null
        if ($done -lt 10) { throw "only $done own actions in 90 s" }
        Assert-TopLeftInWork (State) 'after her own actions'
    }
    Step 'she does many different things (≥ 6 kinds in 120 s)' {
        Send '{"type":"cmd","name":"life","args":{"gap":"2"}}' | Out-Null
        $kinds = @{}
        $deadline = (Get-Date).AddSeconds(120)
        do {
            Start-Sleep -Milliseconds 500
            $kinds[(Life).last] = 1
        } while ($kinds.Count -lt 7 -and (Get-Date) -lt $deadline)
        $kinds.Remove('None')
        Write-Host "    kinds: $(($kinds.Keys | Sort-Object) -join ', ')"
        if ($kinds.Count -lt 6) { throw "only $($kinds.Count) kinds" }
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        $named = @($kinds.Keys | Where-Object { $log -match "life: $_" })
        if ($named.Count -lt $kinds.Count) { throw "the log names only $($named -join ', ') of her actions" }
    }
    Step 'music from a browser in front: headphones, no big moves' {
        $r = Send '{"type":"cmd","name":"debug-media","args":{"playing":"true","video":"false","browser":"true","front":"true"}}'
        if (-not $r.ok) { throw "debug-media not ok: $($r.error)" }
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Wait-State { param($st) $st.expression -eq 'music' } 4000 'music face' | Out-Null
        $small = @{}
        # 25 s with no big move, and up to 70 s for the face moment: a Breathe (one turn in five) keeps her busy 8 s,
        # and three in a row filled the old 25 s (2026-12-23)
        $end = (Get-Date).AddSeconds(25); $last = (Get-Date).AddSeconds(70)
        while ((Get-Date) -lt $end -or (-not $small.ContainsKey('Moment') -and (Get-Date) -lt $last)) {
            Start-Sleep -Milliseconds 400
            $m = (State).motion
            if ($m -notin 'Hover', 'Breathe') { throw "big move '$m' while a browser plays in front" }
            $small[(Life).last] = 1
        }
        Write-Host "    small things seen: $(($small.Keys | Sort-Object) -join ', ')"
        if (-not $small.ContainsKey('Moment')) { throw 'no face moment while the browser plays in front: she just sits there' }
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -notmatch 'media: .*browser') { throw 'the log does not say what is playing' }
    }
    Step 'she stops dancing when the music stops' {
        Send '{"type":"cmd","name":"debug-media","args":{"playing":"true","video":"false","browser":"false","front":"false"}}' | Out-Null
        Send '{"type":"cmd","name":"life","args":{"gap":"600","now":"Dance"}}' | Out-Null
        Wait-State { param($st) $st.motion -eq 'Dance' } 3000 'dancing' | Out-Null
        Send '{"type":"cmd","name":"debug-media","args":{"playing":"false","video":"false","browser":"false","front":"false"}}' | Out-Null
        Wait-State { param($st) $st.motion -ne 'Dance' } 4000 'dance ending with the music' | Out-Null
    }
    Step 'a face moment never covers an event face' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Post 'claude.permission' | Out-Null
        Start-Sleep -Milliseconds 500
        $face = (Info).face
        if (-not $face) { throw 'debug-info does not report her face' }
        Send '{"type":"cmd","name":"life","args":{"gap":"600","now":"Moment"}}' | Out-Null
        Start-Sleep -Milliseconds 2500
        if ((State).expression -ne 'claude-permission') { throw "expression is '$((State).expression)'" }
        if ((Life).last -eq 'Moment') { throw 'a moment played over the permission face' }
        if ((Info).face -ne $face) { throw "her face changed from $face to $((Info).face) over the permission face" }
    }
    Step 'her own moves never change an event face' {
        $face = (Info).face
        if (-not $face) { throw 'debug-info does not report her face' }
        foreach ($kind in 'Breathe', 'Curious', 'PlayWithMoon') {
            Send ('{"type":"cmd","name":"motion","args":{"kind":"' + $kind + '"}}') | Out-Null
            Start-Sleep -Milliseconds 1500
            if ((Info).face -ne $face) { throw "$kind changed her face from $face to $((Info).face) over the permission face" }
        }
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
    }
    Step 'grabbing her mid-action teaches her and pauses her' {
        Send '{"type":"cmd","name":"life","args":{"gap":"30"}}' | Out-Null
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Send '{"type":"cmd","name":"pose","args":{"x":"300","y":"250"}}' | Out-Null
        $r = Send '{"type":"cmd","name":"life","args":{"now":"Wander"}}'
        if (-not $r.ok) { throw "life now not ok: $($r.error)" }
        Wait-State { param($st) $st.motion -eq 'Wander' } 3000 'her own Wander' | Out-Null
        $before = (Life)
        $st = State
        $from = '{0},{1}' -f [int]($st.x + $st.width / 2), [int]($st.y + $st.height / 2)
        $to = '{0},{1}' -f [int]($st.x + $st.width / 2 + 120), [int]($st.y + $st.height / 2 + 60)
        & agent-desktop --headed drag --from-xy $from --to-xy $to --duration 600 --drop-delay 200 --timeout-ms 8000 | Out-Null
        Start-Sleep -Milliseconds 2000
        $after = (Life)
        $w = Weight $after 'Wander'
        Write-Host "    Wander weight $(Weight $before 'Wander') -> $w; actions $($before.actions) -> $($after.actions)"
        if ($w -ge 1.0) { throw "Wander weight did not drop ($w)" }
        if ([int]$after.actions -ne [int]$before.actions) { throw 'she started another own action right after being grabbed' }
    }
    Step 'she steps away from where you type' {
        Send '{"type":"cmd","name":"life","args":{"gap":"600"}}' | Out-Null
        $script:win = Start-TestWindow 'typing'
        try {
            [System.Windows.Forms.SendKeys]::SendWait('a')
            Start-Sleep -Milliseconds 400
            $spot = (Life).spot
            if (-not $spot -or $spot -eq 'none') { throw "no typing spot ($spot)" }
            $sx, $sy = ($spot -split ',') | ForEach-Object { [double]$_ }
            # The typing window is at (150,120) 560×380: a spot inside it is the text box's real caret.
            if ($sx -lt 150 -or $sx -gt 710 -or $sy -lt 120 -or $sy -gt 500) { throw "typing spot $spot is not the text box caret" }
            $st = State
            # Put her body centre 40 px right of the typing spot (canvas top-left = body centre - offset).
            $bodyCx = $st.x + $st.width / 2; $bodyCy = $st.y + $st.height / 2
            $canvasDx = $bodyCx - [double](Info).canvasX; $canvasDy = $bodyCy - [double](Info).canvasY
            $px = [int]($sx + 40 - $canvasDx); $py = [int]($sy - $canvasDy)
            Send ('{"type":"cmd","name":"pose","args":{"x":"' + $px + '","y":"' + $py + '"}}') | Out-Null
            Send '{"type":"cmd","name":"life","args":{"gap":"600"}}' | Out-Null
            $st = State
            $d0 = [math]::Sqrt([math]::Pow($st.x + $st.width / 2 - $sx, 2) + [math]::Pow($st.y + $st.height / 2 - $sy, 2))
            Write-Host "    typing spot $spot, her distance before typing $([int]$d0) px"
            # Type for 3 s.
            $end = (Get-Date).AddSeconds(3)
            while ((Get-Date) -lt $end) { [System.Windows.Forms.SendKeys]::SendWait('salam '); Start-Sleep -Milliseconds 150 }
            if ((Life).typing -ne 'true') { throw 'typing not detected' }
            $far = $false
            $deadline = (Get-Date).AddSeconds(12)   # a long wander away takes up to 8 s after the first tick
            do {
                [System.Windows.Forms.SendKeys]::SendWait('x'); Start-Sleep -Milliseconds 300
                $st = State
                $d = [math]::Sqrt([math]::Pow($st.x + $st.width / 2 - $sx, 2) + [math]::Pow($st.y + $st.height / 2 - $sy, 2))
                if ($st.motion -notin 'Wander', 'Hover') { throw "motion '$($st.motion)' while typing" }
                if ($d -gt 120 -and $st.motion -eq 'Hover') { $far = $true }
            } while (-not $far -and (Get-Date) -lt $deadline)
            Screenshot 'life-typing.png' | Out-Null
            Write-Host "    her distance after typing $([int]$d) px"
            if (-not $far) { throw "still $([int]$d) px from the typing spot" }
        }
        finally { Stop-Process -Id $script:win.Id -Force -ErrorAction SilentlyContinue }
    }
    Step 'she stays put when you poke, hover over or drop her (no-caret app in front)' {
        Send '{"type":"cmd","name":"life","args":{"gap":"600"}}' | Out-Null
        $script:win = Start-TestWindow 'maximized'
        try {
            Send '{"type":"cmd","name":"pose","args":{"x":"300","y":"250"}}' | Out-Null
            function Centre { $st = State; [pscustomobject]@{ x = $st.x + $st.width / 2; y = $st.y + $st.height / 2; motion = $st.motion } }
            function Assert-Still($before, [string]$what) {
                for ($i = 0; $i -lt 10; $i++) {
                    Start-Sleep -Milliseconds 500
                    $c = Centre
                    if ([math]::Abs($c.x - $before.x) -gt 4 -or [math]::Abs($c.y - $before.y) -gt 4 -or $c.motion -eq 'Wander') {
                        throw "${what}: she moved from ($([int]$before.x),$([int]$before.y)) to ($([int]$c.x),$([int]$c.y)), motion $($c.motion)"
                    }
                }
            }
            $c = Centre
            & agent-desktop --headed mouse-click --xy ('{0},{1}' -f [int]$c.x, [int]$c.y) | Out-Null
            Assert-Still $c 'after a poke'
            & agent-desktop --headed mouse-move --xy ('{0},{1}' -f [int]$c.x, [int]($c.y - 10)) | Out-Null
            Assert-Still $c 'with the cursor resting on her'
            & agent-desktop --headed drag --from-xy ('{0},{1}' -f [int]$c.x, [int]$c.y) --to-xy ('{0},{1}' -f [int]($c.x + 150), [int]($c.y + 40)) --duration 600 --drop-delay 300 --timeout-ms 8000 | Out-Null
            Start-Sleep -Milliseconds 800
            Assert-Still (Centre) 'after being dropped'
        }
        finally { Stop-Process -Id $script:win.Id -Force -ErrorAction SilentlyContinue }
    }
    Step 'she leaves a window edge when that window is maximized' {
        Send '{"type":"cmd","name":"life","args":{"gap":"600"}}' | Out-Null
        $script:win = Start-TestWindow 'typing'
        try {
            $r = Send '{"type":"cmd","name":"motion","args":{"kind":"PerchWindow"}}'
            Start-Sleep -Milliseconds 2000
            if ((State).motion -ne 'PerchWindow') { throw "she did not perch ($((State).motion))" }
            $script:win.Refresh()
            [Shell]::ShowWindow($script:win.MainWindowHandle, 3) | Out-Null   # SW_MAXIMIZE
            Wait-State { param($st) $st.motion -ne 'PerchWindow' } 2500 'leaving the maximized window' | Out-Null
        }
        finally { Stop-Process -Id $script:win.Id -Force -ErrorAction SilentlyContinue }
    }
    Step 'her own moves now include living ones (life picks them)' {
        foreach ($act in 'WalkTaskbar', 'Stretch', 'MoonToss', 'ChaseButterfly') {
            Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
            Send '{"type":"cmd","name":"pose","args":{"x":"700","y":"400"}}' | Out-Null
            Send ('{"type":"cmd","name":"life","args":{"gap":"600","now":"' + $act + '"}}') | Out-Null
            Wait-State { param($st) $st.motion -eq $act } 4000 "life playing $act" | Out-Null
            Wait-State { param($st) $st.motion -eq 'Hover' } 15000 "$act ending" | Out-Null
        }
    }
    Step 'when you start typing she sometimes types along beside your window' {
        $w = Start-TestWindow 'typing'
        try {
            Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
            Send '{"type":"cmd","name":"pose","args":{"x":"1100","y":"300"}}' | Out-Null
            Send '{"type":"cmd","name":"typealong-next"}' | Out-Null
            & agent-desktop --headed mouse-click --xy '430,320' 2>&1 | Out-Null
            Start-Sleep -Milliseconds 300
            $seen = $false
            $end = (Get-Date).AddSeconds(4)
            while ((Get-Date) -lt $end) {
                [System.Windows.Forms.SendKeys]::SendWait('abc ')
                Start-Sleep -Milliseconds 150
                if ((State).motion -eq 'TypeAlong') { $seen = $true }
            }
            if (-not $seen) { throw 'she did not type along' }
            Screenshot 'type-along.png' | Out-Null
            Wait-State { param($st) $st.motion -eq 'Hover' } 5000 'typing along ends when you stop' | Out-Null
        }
        finally { Stop-Process -Id $w.Id -Force -ErrorAction SilentlyContinue }
    }
    Step 'away stops her own actions, whatever face shows (owner log: ~60 actions overnight)' {
        $r = Send '{"type":"cmd","name":"life","args":{"gap":"1"}}'
        if (-not $r.ok) { throw "life not ok: $($r.error)" }
        Post 'music' | Out-Null   # a song outranks her sleepy face: away must still be away
        Post 'user.away' | Out-Null
        $p = Kv 'debug-presence'
        if ($p.away -ne 'true') { throw "presence: $($p.away)" }
        Start-Sleep -Milliseconds 1500
        $before = [int](Life).actions
        Start-Sleep -Seconds 6
        $after = [int](Life).actions
        Post 'user.back' | Out-Null
        Post 'music.stop' | Out-Null
        if ($after -ne $before) { throw "she acted $($after - $before) times while you were away" }
        if ((Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw) -notmatch 'presence: away') { throw 'the log does not say you went away' }
    }
    Step 'what she learned is saved when Windows shuts down' {
        Remove-Item $lifePath -ErrorAction SilentlyContinue
        if (-not [Shell]::EndSession()) { throw 'tray window not found' }
        $deadline = (Get-Date).AddSeconds(3)
        while (-not (Test-Path $lifePath) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 100 }
        if (-not (Test-Path $lifePath)) { throw 'life.json not written on WM_ENDSESSION' }
    }
    Step 'activity level is saved and survives a restart' {
        $r = Send '{"type":"cmd","name":"set-activity","args":{"level":"Lively"}}'
        if (-not $r.ok) { throw "set-activity not ok: $($r.error)" }
        if (-not (Test-Path $settingsPath)) { throw 'settings.json not written' }
        $json = Get-Content $settingsPath -Raw
        if ($json -notmatch '"activity"\s*:\s*"lively"') { throw "settings.json: $json" }
        if ((Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw) -notmatch 'activity: Lively') { throw 'the log does not say the activity level changed' }
        Stop-Engine
        if (-not (Test-Path $lifePath)) { throw 'life.json not written on quit' }
        Start-Engine
        $level = (Life).level
        if ($level -ne 'Lively') { throw "level after restart is '$level'" }
    }
    Stop-Engine
}

function Text64([string]$b64) { [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($b64)) }

function Stage-Prayer {
    $settings = Join-Path $env:APPDATA 'Sahar\settings.json'
    Step 'the clean version removes old data once' {
        Stop-Engine
        $roaming = Join-Path $env:APPDATA 'Sahar'
        New-Item -ItemType Directory -Force -Path $roaming | Out-Null
        Remove-Item (Join-Path $roaming 'data-version') -ErrorAction SilentlyContinue
        # Old test builds' data: no settings saved by this version (an earlier stage in the same job may have saved some).
        Remove-Item (Join-Path $roaming 'settings.json') -ErrorAction SilentlyContinue
        # Nor a sealed box (key.dpapi): the old test builds never made one, and it marks the data as this version's.
        Get-ChildItem $roaming -Recurse -Filter 'key.dpapi' -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
        '["old note"]' | Set-Content (Join-Path $roaming 'notes.json')
        'x' | Set-Content (Join-Path $roaming 'clip-old.bmp')
        Start-Engine
        if (Test-Path (Join-Path $roaming 'notes.json')) { throw 'old notes survived the clean start' }
        if (Test-Path (Join-Path $roaming 'clip-old.bmp')) { throw 'an old clipboard image survived' }
        if ((Get-Content (Join-Path $roaming 'data-version') -Raw).Trim() -ne '2') { throw 'no data-version marker' }
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -notmatch 'clean start: old data removed') { throw 'the clean start is not in the log' }
        Stop-Engine
        '["kept"]' | Set-Content (Join-Path $roaming 'notes.json')
        Start-Engine
        if (-not (Test-Path (Join-Path $roaming 'notes.json'))) { throw 'the second start wiped again' }
    }
    Step 'start engine with a stubbed city search' {
        Stop-Engine
        Remove-Item $settings -ErrorAction SilentlyContinue
        $script:px = Join-Path $env:TEMP 'sahar-prayer'
        Remove-Item $script:px -Recurse -Force -ErrorAction SilentlyContinue
        New-Item -ItemType Directory -Force -Path $script:px | Out-Null
        '{"results":[{"name":"Damascus","latitude":33.51,"longitude":36.29}]}' | Set-Content (Join-Path $script:px 'geocode.json')
        Start-Engine @('--weather-stub', $script:px)
        Pose-Body 900 450 | Out-Null
    }
    Step 'a test machine never gets her own comments (her morning hello hid a click in the motion stage)' {
        # Her clock moved to 06:30, when she says good morning; on a test machine only comment-now may make her talk.
        $now = Get-Date
        $m = [int]((([TimeSpan]'06:30') - $now.TimeOfDay).TotalMinutes)
        if ($m -lt 0) { $m += 1440 }
        Send "{`"type`":`"cmd`",`"name`":`"apptime-skip`",`"args`":{`"minutes`":`"$m`"}}" | Out-Null
        Start-Sleep -Seconds 65   # her own check runs every minute
        $c = Kv 'debug-comment'
        if ($c.showing -ne 'false') { throw "she commented by herself: '$(Text64 $c.text64)'" }
    }
    Step 'the first press asks the city, then shows the next prayer and six times' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Send '{"type":"cmd","name":"menu-press","args":{"id":"prayer"}}' | Out-Null
        Start-Sleep -Milliseconds 500
        $b = Kv 'debug-bubble'
        if ($b.open -ne 'true' -or (Text64 $b.title64) -notmatch 'مدينت') { throw "no city question (open=$($b.open))" }
        Type-InBubble 'Damascus' -Enter
        $deadline = (Get-Date).AddSeconds(5)
        do { Start-Sleep -Milliseconds 200; $l = Kv 'debug-list' } while ($l.open -ne 'true' -and (Get-Date) -lt $deadline)
        if ($l.open -ne 'true') { throw 'the prayer list did not open' }
        $lines = (Text64 $l.lines64) -split "`n"
        if ($lines.Count -ne 6) { throw "list lines: $($lines.Count)" }
        foreach ($name in 'الفجر', 'الشروق', 'الضهر', 'العصر', 'المغرب', 'العشا') { if ($lines -notcontains $name) { throw "no row for $name" } }
        $st = Panel-State
        if ($st.text -notmatch 'طريقة الحساب: أم القرى') { throw "method link: $($st.text)" }
        if ($st.text -notmatch 'بعد') { throw 'the next prayer has no «بعد …»' }
        if ((Text64 $l.button64) -notmatch 'Damascus') { throw "city button: $(Text64 $l.button64)" }
        if ((Get-Content $settings -Raw) -notmatch '"prayerCity"\s*:\s*"Damascus"') { throw 'city not saved' }
    }
    Step 'the method line opens the methods and a pick is saved' {
        Send '{"type":"cmd","name":"panel-click","args":{"id":"method"}}' | Out-Null
        Start-Sleep -Milliseconds 500
        $l = Kv 'debug-list'
        if ($l.open -ne 'true' -or $l.kind -ne 'method' -or [int]$l.lines -ne 5) { throw "methods list: open=$($l.open) kind=$($l.kind) lines=$($l.lines)" }
        Send '{"type":"cmd","name":"list-pick","args":{"index":"1"}}' | Out-Null
        Start-Sleep -Milliseconds 300
        if ((Get-Content $settings -Raw) -notmatch '"prayerMethod"\s*:\s*"muslimWorldLeague"') { throw "method not saved: $(Get-Content $settings -Raw)" }
        $l = Kv 'debug-list'
        if ($l.open -ne 'true' -or $l.kind -ne 'prayer' -or (Panel-State).text -notmatch 'رابطة العالم الإسلامي') { throw 'the prayer list did not come back with the new method' }
        Send '{"type":"cmd","name":"list-close"}' | Out-Null
    }
    Step 'ten minutes before Asr: the reminder face and words' {
        $p = Kv 'debug-prayer'
        $script:asr = [DateTimeOffset]::Parse($p.asr, [Globalization.CultureInfo]::InvariantCulture)
        $at = $script:asr.AddMinutes(-9.5).ToString('o')
        Send "{`"type`":`"cmd`",`"name`":`"prayer-at`",`"args`":{`"at`":`"$at`"}}" | Out-Null
        Wait-State { param($st) $st.expression -eq 'reminder' } 5000 'reminder face' | Out-Null
        $c = Kv 'debug-comment'
        if ($c.showing -ne 'true' -or (Text64 $c.text64) -ne 'بعد 10 دقايق العصر') { throw "reminder words: '$(Text64 $c.text64)'" }
        if ((Kv 'debug-prayer').next -ne 'Asr') { throw 'next prayer is not Asr' }
    }
    Step 'at Asr: quiet for the adhan, small things only' {
        $at = $script:asr.AddSeconds(5).ToString('o')
        Send "{`"type`":`"cmd`",`"name`":`"prayer-at`",`"args`":{`"at`":`"$at`"}}" | Out-Null
        Start-Sleep -Milliseconds 500
        if ((Kv 'debug-prayer').quiet -ne 'true') { throw 'no adhan quiet' }
        if ((Kv 'debug-life').quiet -ne 'true') { throw 'life is not quiet' }
        if ((State).expression -eq 'reminder') { throw 'the reminder face stayed into the adhan' }
        $r = Send '{"type":"cmd","name":"comment-now"}'
        if ($r.ok) { throw 'a comment during the adhan' }
    }
    Step 'six minutes later the quiet ends' {
        $at = $script:asr.AddMinutes(6).ToString('o')
        Send "{`"type`":`"cmd`",`"name`":`"prayer-at`",`"args`":{`"at`":`"$at`"}}" | Out-Null
        Start-Sleep -Milliseconds 500
        if ((Kv 'debug-prayer').quiet -ne 'false') { throw 'still quiet' }
        if ((Kv 'debug-life').quiet -ne 'false') { throw 'life still quiet' }
    }
    Step 'listening: music and Quran, then the music controls and what is playing' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Send '{"type":"cmd","name":"menu-press","args":{"id":"listen"}}' | Out-Null
        $ids = ((Menu).buttons | ForEach-Object id) -join ','
        if ($ids -ne 'music,quran,back') { throw "listen ring: $ids" }
        Send '{"type":"cmd","name":"menu-press","args":{"id":"music"}}' | Out-Null
        $ids = ((Menu).buttons | ForEach-Object id) -join ','
        if ($ids -ne 'music-prev,music-toggle,music-next,back') { throw "music ring: $ids" }
        if ((Kv 'debug-music').session -ne 'false') { throw 'a media session on the test machine' }
        $deadline = (Get-Date).AddSeconds(3)
        do { Start-Sleep -Milliseconds 200; $c = Kv 'debug-comment' } while ($c.showing -ne 'true' -and (Get-Date) -lt $deadline)
        if ((Text64 $c.text64) -ne 'ما في شي عم يشتغل') { throw "music bubble: '$(Text64 $c.text64)'" }
        $gap = (Kv 'debug-apptime').gapMinutes
        Send '{"type":"cmd","name":"menu-press","args":{"id":"music-toggle"}}' | Out-Null
        Start-Sleep -Milliseconds 300
        if ((Menu).open -ne 'false') { throw 'the menu stayed open after a control' }
        if (-not (State)) { throw 'no state after a control with nothing playing' }
        # Her tool lines are not comments: letting them time out never makes her comment less.
        Wait-NoSpeech
        if ((Kv 'debug-comment').showing -ne 'false') { throw 'the music bubble did not go away' }
        if ((Kv 'debug-apptime').gapMinutes -ne $gap) { throw "the comment gap grew from $gap to $((Kv 'debug-apptime').gapMinutes) minutes" }
    }
    Step 'Quran: no network gives a gentle message and no stuck playing' {
        Stop-Engine
        Start-Engine @('--weather-stub', $script:px, '--quran-base', 'http://127.0.0.1:9/')
        Send '{"type":"cmd","name":"quran-play","args":{"surah":"1","reciter":"ar.alafasy"}}' | Out-Null
        # A refused connection or a hang: either way she gives up within 15 s, once.
        $deadline = (Get-Date).AddSeconds(25)
        do { Start-Sleep -Milliseconds 300; $q = Kv 'debug-quran' } while ($q.state -ne 'failed' -and (Get-Date) -lt $deadline)
        if ($q.playing -ne 'false' -or $q.state -ne 'failed') { throw "quran: playing=$($q.playing) state=$($q.state)" }
        $c = Kv 'debug-comment'
        if ((Text64 $c.text64) -ne 'ما قدرت شغّل التلاوة هلق') { throw "message: '$(Text64 $c.text64)'" }
        if ((Kv 'debug-life').quiet -ne 'false') { throw 'still quiet after the failure' }
        if ((State).expression -eq 'quran') { throw 'the quran face stayed after the failure' }
    }
    Step 'Quran: her UI thread answers within 1 s right after play (the real player, no network; 0.17.2)' {
        # Run 46045090894: «quran: play surah 1», then her UI thread blocked ~5 s (debug-quran timed out). The player now
        # lives on its own worker; she only posts to it. Each play (a new player, the old one closed) is checked at once.
        foreach ($surah in 1, 2, 3, 1) {
            $sw = [Diagnostics.Stopwatch]::StartNew()
            Send ('{"type":"cmd","name":"quran-play","args":{"surah":"' + $surah + '","reciter":"ar.alafasy"}}') | Out-Null
            $playMs = $sw.ElapsedMilliseconds
            if ($playMs -gt 1000) { throw "quran-play $surah took $playMs ms" }
            $worst = 0
            for ($i = 0; $i -lt 8; $i++) {
                $sw.Restart()
                $q = Kv 'debug-quran'
                $ms = $sw.ElapsedMilliseconds
                if ($ms -gt $worst) { $worst = $ms }
                if ($ms -gt 1000) { throw "debug-quran took $ms ms after play $surah (check $i, state=$($q.state))" }
                Start-Sleep -Milliseconds 250
            }
            Write-Host "    surah $surah`: play $playMs ms, debug-quran worst $worst ms, state=$($q.state)"
        }
        # The last one still gives up by itself (refused or hung), once.
        $deadline = (Get-Date).AddSeconds(25)
        do { Start-Sleep -Milliseconds 300; $q = Kv 'debug-quran' } while ($q.state -ne 'failed' -and (Get-Date) -lt $deadline)
        if ($q.playing -ne 'false' -or $q.state -ne 'failed') { throw "after the checks: playing=$($q.playing) state=$($q.state)" }
    }
    # CI's Windows Server has no MP3 decoder (SourceNotSupported), so these steps use a stand-in player ("fake" seconds);
    # real playback is a manual check (README-test-build.txt).
    Step 'Quran: playing pauses the dance, is quiet and wears its face' {
        Stop-Engine
        Start-Engine @('--weather-stub', $script:px)
        Pose-Body 900 450 | Out-Null
        Send '{"type":"cmd","name":"debug-media","args":{"playing":"true","video":"false","browser":"false","front":"false"}}' | Out-Null
        Send '{"type":"cmd","name":"life","args":{"gap":"600","now":"Dance"}}' | Out-Null
        Wait-State { param($st) $st.motion -eq 'Dance' } 3000 'dancing to the music' | Out-Null
        Send '{"type":"cmd","name":"quran-play","args":{"surah":"112","reciter":"ar.alafasy","fake":"30"}}' | Out-Null
        $deadline = (Get-Date).AddSeconds(8)
        do { Start-Sleep -Milliseconds 300; $q = Kv 'debug-quran' } while ($q.state -ne 'playing' -and (Get-Date) -lt $deadline)
        if ($q.playing -ne 'true' -or $q.state -ne 'playing' -or $q.surah -ne '112') { throw "quran: playing=$($q.playing) state=$($q.state) surah=$($q.surah)" }
        Wait-State { param($st) $st.motion -ne 'Dance' } 4000 'the dance ending for the Quran' | Out-Null
        Wait-State { param($st) $st.expression -eq 'quran' } 2000 'the quran face' | Out-Null
        if ((Kv 'debug-life').quiet -ne 'true') { throw 'life is not quiet during the Quran' }
        Start-Sleep -Seconds 3
        if ((State).motion -eq 'Dance') { throw 'she danced during the Quran' }
        # Listening without touching the PC is not being away: no sleepy face, no nap in the corner.
        # (The music stops first: a playing song outranks "away" in her brain and would hide the case.)
        Send '{"type":"cmd","name":"debug-media","args":{"playing":"false","video":"false","browser":"false","front":"false"}}' | Out-Null
        Start-Sleep -Milliseconds 500
        Post 'user.away' | Out-Null
        Start-Sleep -Seconds 3
        $st = State
        # Between 00:00 and 04:59 (CI runs at any hour) her once-a-night "late-night" moment may show first; it passes.
        if ($st.expression -eq 'late-night') { $st = Wait-State { param($s) $s.expression -ne 'late-night' } 12000 'the late-night moment passing' }
        if ($st.expression -ne 'quran') { throw "face during the Quran while 'away': $($st.expression)" }
        if ($st.motion -in 'SleepInCorner', 'NapOnIcon') { throw "she went to nap during the Quran ($($st.motion))" }
        Post 'user.back' | Out-Null
    }
    Step 'Quran: the listen ring offers stop, and stop restores her' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Send '{"type":"cmd","name":"menu-press","args":{"id":"listen"}}' | Out-Null
        $ids = ((Menu).buttons | ForEach-Object id) -join ','
        if ($ids -ne 'quran-stop,music,back') { throw "listen ring while playing: $ids" }
        Send '{"type":"cmd","name":"menu-press","args":{"id":"quran-stop"}}' | Out-Null
        Start-Sleep -Milliseconds 500
        if ((Kv 'debug-quran').playing -ne 'false') { throw 'still playing after stop' }
        if ((Kv 'debug-life').quiet -ne 'false') { throw 'still quiet after stop' }
        if ((State).expression -eq 'quran') { throw 'the quran face stayed after stop' }
        Send '{"type":"cmd","name":"debug-media","args":{"playing":"false","video":"false","browser":"false","front":"false"}}' | Out-Null
    }
    Step 'Quran: the surah list puts the last one first, and the reciter can change' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Send '{"type":"cmd","name":"menu-press","args":{"id":"listen"}}' | Out-Null
        Send '{"type":"cmd","name":"menu-press","args":{"id":"quran"}}' | Out-Null
        Start-Sleep -Milliseconds 400
        $l = Kv 'debug-list'
        $lines = (Text64 $l.lines64) -split "`n"
        if ($l.open -ne 'true' -or $lines.Count -ne 115) { throw "surah list: open=$($l.open) lines=$($lines.Count)" }
        if ($lines[0] -notmatch 'الإخلاص' -or $lines[1] -notmatch 'الفاتحة' -or $lines[114] -notmatch 'الناس') { throw "list order: $($lines[0]) / $($lines[1]) / $($lines[114])" }
        if ((Text64 $l.button64) -notmatch 'مشاري العفاسي') { throw "reciter chip: $(Text64 $l.button64)" }
        Send '{"type":"cmd","name":"list-button"}' | Out-Null
        Start-Sleep -Milliseconds 400
        $l = Kv 'debug-list'
        if ([int]$l.lines -ne 6) { throw "reciter list lines: $($l.lines)" }
        Send '{"type":"cmd","name":"list-pick","args":{"index":"2"}}' | Out-Null
        Start-Sleep -Milliseconds 400
        if ((Get-Content $settings -Raw) -notmatch '"quranReciter"\s*:\s*"ar.husary"') { throw 'reciter not saved' }
        $l = Kv 'debug-list'
        if ((Text64 $l.button64) -notmatch 'الحصري') { throw "reciter button after the pick: $(Text64 $l.button64)" }
        Send '{"type":"cmd","name":"list-close"}' | Out-Null
    }
    Step 'Quran: the end of the surah brings her back' {
        Send '{"type":"cmd","name":"quran-play","args":{"surah":"113","reciter":"ar.husary","fake":"2"}}' | Out-Null
        $deadline = (Get-Date).AddSeconds(12)
        do { Start-Sleep -Milliseconds 300; $q = Kv 'debug-quran' } while ($q.state -ne 'ended' -and (Get-Date) -lt $deadline)
        if ($q.playing -ne 'false' -or $q.state -ne 'ended') { throw "quran: playing=$($q.playing) state=$($q.state)" }
        if ((Kv 'debug-life').quiet -ne 'false') { throw 'still quiet after the surah ended' }
    }
    Step 'the first hello asks your name and whether you are a man or a woman; her words follow' {
        Send '{"type":"cmd","name":"hello-new"}' | Out-Null
        Start-Sleep -Milliseconds 500
        $b = Kv 'debug-bubble'
        if ($b.open -ne 'true' -or (Text64 $b.title64) -notmatch 'شو بدك ناديك') { throw "no name question: '$(Text64 $b.title64)'" }
        Type-InBubble 'Sami' -Enter
        $deadline = (Get-Date).AddSeconds(4)
        do { Start-Sleep -Milliseconds 200; $l = Kv 'debug-list' } while ($l.open -ne 'true' -and (Get-Date) -lt $deadline)
        if ($l.open -ne 'true' -or [int]$l.lines -ne 3 -or (Text64 $l.lines64) -notmatch 'بنت') { throw "no man/woman question (open=$($l.open))" }
        Send '{"type":"cmd","name":"list-pick","args":{"index":"1"}}' | Out-Null
        Start-Sleep -Milliseconds 500
        $raw = Get-Content $settings -Raw
        if ($raw -notmatch '"userGender"\s*:\s*"female"' -or $raw -notmatch '"userName"\s*:\s*"Sami"' -or $raw -notmatch '"helloDone"\s*:\s*true') { throw "not saved: $raw" }
        if ((Text64 (Kv 'debug-comment').text64) -ne 'تشرفنا يا Sami 💜') { throw "greeting: '$(Text64 (Kv 'debug-comment').text64)'" }
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Press 'note'
        Start-Sleep -Milliseconds 400
        $hint = Text64 (Kv 'debug-bubble').placeholder64
        Close-Panel
        if ($hint -ne 'اكتبي ملاحظة…') { throw "the note card to a woman: '$hint'" }
        # Only her own words change: what you copied stays exactly as you copied it.
        $copied = -join ([char[]](0x0631, 0x062C, 0x0639, 0x062A, 0x0020, 0x0645, 0x0646, 0x0020, 0x0627, 0x0644, 0x0634, 0x063A, 0x0644))   # رجعت من الشغل
        Set-Clipboard -Value $copied
        Start-Sleep -Milliseconds 800
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Press 'clipboard'
        Start-Sleep -Milliseconds 400
        $l = Kv 'debug-list'
        $first = ((Text64 $l.lines64) -split "`n")[0]
        $button = Text64 $l.button64
        Send '{"type":"cmd","name":"list-close"}' | Out-Null
        if ($first -ne $copied) { throw "the copied text changed in the list: '$first'" }
        if ($button -ne 'امسحي الكل') { throw "her button to a woman: '$button'" }
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -match 'Sami') { throw 'the name is in engine.log' }
    }
    Step 'the tray can ask who you are again' {
        Send '{"type":"cmd","name":"tray-pick","args":{"item":"who"}}' | Out-Null
        Start-Sleep -Milliseconds 500
        $b = Kv 'debug-bubble'
        Close-Panel
        if ($b.open -ne 'true' -or (Text64 $b.title64) -notmatch 'شو بدك ناديك') { throw 'the tray did not ask again' }
    }
    Step 'the city never reaches the log' {
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -match 'Damascus') { throw 'the city name is in engine.log' }
    }
    Stop-Engine
}

function Game { Kv 'debug-game' }

function Wait-Game([scriptblock]$cond, [int]$ms, [string]$what) {
    $deadline = (Get-Date).AddMilliseconds($ms)
    do {
        $g = Game
        if (& $cond $g) { return $g }
        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $deadline)
    throw "$what not seen within $ms ms (state $($g.state), spot $($g.spot), whisper $($g.whisper))"
}

if (-not ('SeekWin2' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class SeekWin2 {
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    /// Moves the window with this title by dx,dy without activating it or changing its z-order; its new left, or -99999.
    public static int Nudge(string title, int dx, int dy) {
        var h = FindWindow(null, title); RECT r;
        if (h == IntPtr.Zero || !GetWindowRect(h, out r)) return -99999;
        SetWindowPos(h, IntPtr.Zero, r.L + dx, r.T + dy, 0, 0, 0x0001 | 0x0004 | 0x0010);
        GetWindowRect(h, out r); return r.L;
    }
    /// The window's handle (0 when there is none): game-start's "window" arg asks her to hide behind it.
    public static long Handle(string title) { return (long)FindWindow(null, title); }
    /// The window's left and right (GetWindowRect: a few px of invisible border on each side), or null.
    public static int[] Span(string title) {
        var h = FindWindow(null, title); RECT r;
        return h != IntPtr.Zero && GetWindowRect(h, out r) ? new[] { r.L, r.R } : null;
    }
}
"@
}

function Stage-Games {
    Step 'start engine' {
        Stop-Engine
        Remove-Item (Join-Path $env:APPDATA 'Sahar\settings.json') -ErrorAction SilentlyContinue
        Start-Engine
        Pose-Body 600 350 | Out-Null
    }
    Step 'play opens the games; a game takes the mouse and Esc or stop ends it with the score' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Press 'play'
        Press 'game-chase'
        $g = Game
        if ($g.running -ne 'true' -or $g.kind -ne 'Chase') { throw "no chase game: $($g.running) $($g.kind)" }
        if ((State).motion -ne 'Game') { throw "motion during the game: $((State).motion)" }
        Send '{"type":"cmd","name":"game-stop"}' | Out-Null
        if ((Game).running -ne 'false') { throw 'still running after stop' }
        if ((Text64 (Kv 'debug-comment').text64) -ne 'ولا مرة مسكتني 😜') { throw "result: '$(Text64 (Kv 'debug-comment').text64)'" }
        Wait-State { param($st) $st.motion -eq 'Hover' } 2000 'back to hovering' | Out-Null
    }
    Step 'chase: she runs from the pointer and a click on her counts' {
        Send '{"type":"cmd","name":"game-start","args":{"kind":"Chase","seconds":"30"}}' | Out-Null
        Start-Sleep -Milliseconds 400
        $g = Game
        $cx = [int]$g.x + [int]$g.w / 2; $cy = [int]$g.y + [int]$g.h / 2
        [Mouse]::Move($cx - 50, $cy)
        Start-Sleep -Milliseconds 700
        $g2 = Game
        if ([Math]::Abs([int]$g2.x - [int]$g.x) + [Math]::Abs([int]$g2.y - [int]$g.y) -lt 60) { throw "she did not run away ($($g.x),$($g.y) -> $($g2.x),$($g2.y))" }
        Screenshot 'game-chase.png' | Out-Null
        $hx = [int]$g2.x + [int]$g2.w / 2; $hy = [int]$g2.y + [int]$g2.h / 2
        Send "{`"type`":`"cmd`",`"name`":`"game-click`",`"args`":{`"x`":`"$hx`",`"y`":`"$hy`"}}" | Out-Null
        if ((Game).score -ne '1') { throw "score after a catch: $((Game).score)" }
        Send '{"type":"cmd","name":"game-stop"}' | Out-Null
        if ((Text64 (Kv 'debug-comment').text64) -ne 'مسكتني مرة وحدة! 🏆') { throw "result: '$(Text64 (Kv 'debug-comment').text64)'" }
    }
    Step 'the chase is catchable: she rests after each dart (owner log: 0 catches in 5 of 6 games)' {
        Send '{"type":"cmd","name":"game-start","args":{"kind":"Chase","seconds":"25"}}' | Out-Null
        $deadline = (Get-Date).AddSeconds(22); $tries = 0
        try {
            do {
                $g = Game
                $cx = [int]$g.x + [int]$g.w / 2; $cy = [int]$g.y + [int]$g.h / 2
                [Mouse]::Move($cx, $cy)   # a player who goes straight for her
                Start-Sleep -Milliseconds 150
                $g2 = Game
                if ([Math]::Abs([int]$g2.x - [int]$g.x) + [Math]::Abs([int]$g2.y - [int]$g.y) -le 4) {
                    $tries++
                    Send "{`"type`":`"cmd`",`"name`":`"game-click`",`"args`":{`"x`":`"$cx`",`"y`":`"$cy`"}}" | Out-Null
                }
            } while ([int](Game).score -lt 1 -and (Get-Date) -lt $deadline)
            $score = [int](Game).score
            Write-Host "    clicks on a still Sahar: $tries; score $score"
            if ($score -lt 1) { throw 'never caught her in 22 s' }
        }
        finally { Send '{"type":"cmd","name":"game-stop"}' | Out-Null; [Mouse]::Move(5, 5) }
    }
    Step 'hide and seek: no words while she counts; she hides at an edge; a click on what shows finds her' {
        [Mouse]::Move(5, 5)
        Send '{"type":"cmd","name":"game-start","args":{"kind":"HideSeek","spot":"Edge"}}' | Out-Null
        Start-Sleep -Milliseconds 900
        $g = Game
        if ($g.state -ne 'counting-1') { throw "not counting: $($g.state)" }
        if ($g.said64) { throw "she spoke while counting: '$(Text64 $g.said64)'" }
        Screenshot 'game-hide-count.png' | Out-Null
        $g = Wait-Game { param($g) $g.state -eq 'hidden-1' } 6000 'hidden in round 1'
        if ($g.spot -ne 'Edge' -or $g.clip -ne 'off') { throw "round 1: spot $($g.spot) clip $($g.clip)" }
        $shown = [int]$g.vw * [int]$g.vh / ([int]$g.w * [int]$g.h)
        if ($shown -gt 0.4 -or $shown -lt 0.15) { throw "she shows $([int]($shown * 100))% of herself" }
        Screenshot 'game-hide-edge.png' | Out-Null
        $px = [int]$g.vx + [int]$g.vw / 2; $py = [int]$g.vy + [int]$g.vh / 2
        Send "{`"type`":`"cmd`",`"name`":`"game-click`",`"args`":{`"x`":`"$px`",`"y`":`"$py`"}}" | Out-Null
        $g = Game
        if ($g.state -ne 'found-1' -or $g.score -ne '1') { throw "not found: $($g.state) score $($g.score)" }
        $said = Text64 $g.said64
        if ($said -notmatch '^لقيتني! بـ [1-9][0-9]* ثانية$') { throw "found line: '$said'" }
        if ((Text64 (Kv 'debug-comment').text64) -ne $said) { throw "the bubble says '$(Text64 (Kv 'debug-comment').text64)'" }
        Start-Sleep -Milliseconds 250
        Screenshot 'game-hide-found.png' | Out-Null
        # Round 2 with the real mouse: her own input window must not take the click from the game.
        $g = Wait-Game { param($g) $g.state -eq 'hidden-2' } 8000 'hidden in round 2'
        $xy = '{0},{1}' -f ([int]$g.vx + [int]$g.vw / 2), ([int]$g.vy + [int]$g.vh / 2)
        & agent-desktop --headed mouse-click --xy $xy | Out-Null
        Start-Sleep -Milliseconds 300
        if ((Game).state -ne 'found-2') { throw "a real click on her did not find her: $((Game).state) (clicked $xy)" }
        # Round 3: Esc gives the round up — she sticks her tongue out, «هون كنت!», a dashed outline where she was.
        $g = Wait-Game { param($g) $g.state -eq 'hidden-3' } 8000 'hidden in round 3'
        $work = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
        [Mouse]::Click([int]($work.Left + $work.Width / 2), [int]($work.Top + 40), $false)   # the game's catcher takes the keyboard
        Start-Sleep -Milliseconds 150
        [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
        $g = Wait-Game { param($g) $g.state -eq 'gaveup-3' } 2000 'Esc gives the round up'
        if ((Text64 $g.said64) -ne 'هون كنت!') { throw "give-up line: '$(Text64 $g.said64)'" }
        if ($g.running -ne 'true') { throw 'one Esc ended the game' }
        Start-Sleep -Milliseconds 300
        Screenshot 'game-hide-gaveup.png' | Out-Null
        # After three rounds: one line and «يلا» / «خلص».
        $g = Wait-Game { param($g) $g.state -eq 'again' } 4000 'the result card'
        if ((Text64 $g.said64) -ne 'لقيتني مرتين من تلاتة. منعيدها؟') { throw "result: '$(Text64 $g.said64)'" }
        Start-Sleep -Milliseconds 300
        Screenshot 'game-hide-again.png' | Out-Null
        Send "{`"type`":`"cmd`",`"name`":`"game-click`",`"args`":{`"x`":`"$($g.againX)`",`"y`":`"$($g.againY)`"}}" | Out-Null
        $g = Game
        if ($g.state -ne 'counting-1' -or $g.found -ne '0') { throw "«يلا» did not start again: $($g.state) found $($g.found)" }
        $g = Wait-Game { param($g) $g.state -eq 'hidden-1' } 6000 'hidden again'
        [Mouse]::Click([int]($work.Left + $work.Width / 2), [int]($work.Top + 40), $false)
        Start-Sleep -Milliseconds 150
        [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
        Start-Sleep -Milliseconds 200
        [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
        Wait-Game { param($g) $g.running -eq 'false' } 2000 'Esc twice quits' | Out-Null
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -notmatch 'game: hide spot Edge') { throw 'no hide spot in the log' }
    }
    Step 'hide and seek: behind a real window she is clipped at its edge; warmer/colder; the window moves and she slides to an edge' {
        $win = Start-TestWindow 'seek'
        try {
            $work = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
            [Mouse]::Move($work.Right - 20, $work.Top + 20)
            # Window spots are picked at random among every window (the runner's terminals too): the test window, the one
            # this step moves, is asked for by its handle (a random pick played up to eight games and once never found
            # it: run 45958700392). A try again stays for a spot too near the pointer.
            $span = [SeekWin2]::Span('Sahar test seek')
            $hwnd = [SeekWin2]::Handle('Sahar test seek')
            for ($try = 1; ; $try++) {
                Send "{`"type`":`"cmd`",`"name`":`"game-start`",`"args`":{`"kind`":`"HideSeek`",`"spot`":`"Window`",`"window`":`"$hwnd`"}}" | Out-Null
                $g = Wait-Game { param($g) $g.state -eq 'hidden-1' } 6000 'hidden behind the window'
                if ($g.spot -ne 'Window' -or $g.clip -ne 'on') { throw "spot $($g.spot) clip $($g.clip)" }
                if ([Math]::Abs([int]$g.bx - $span[0]) -le 12 -and [Math]::Abs([int]$g.bx + [int]$g.bw - $span[1]) -le 12) { break }
                Write-Host "    try ${try}: behind another window ($($g.bx)+$($g.bw), the test window is $($span -join '..'))"
                if ($try -ge 8) { throw 'she never hid behind the test window in 8 games' }
                Send '{"type":"cmd","name":"game-stop"}' | Out-Null
            }
            # The pointer goes to rest in the screen corner farthest from where she peeks at once: the first whisper
            # (5 s after she hid, for a pointer at rest) is then about that place, whatever the checks below take
            # (a whisper for the start corner came first, and the next only 3 s later: run 45876790889).
            $vx = [int]$g.vx; $vy = [int]$g.vy; $vw = [int]$g.vw; $vh = [int]$g.vh
            $fx = if ($vx + $vw / 2 -lt $work.Left + $work.Width / 2) { $work.Left + $work.Width - 8 } else { $work.Left + 8 }
            $fy = if ($vy + $vh / 2 -lt $work.Top + $work.Height / 2) { $work.Top + $work.Height - 8 } else { $work.Top + 8 }
            [Mouse]::Move([int]$fx, [int]$fy)
            Start-Sleep -Milliseconds 300
            $shot = Screenshot 'game-hide-window.png'
            # Clipped: just inside the window's edge, where her hidden half is, the window still shows (#0F0E12);
            # just outside it, what shows of her is drawn.
            $edge = if ($g.side -eq '2') { $vx } else { $vx + $vw }
            $in = if ($g.side -eq '2') { $edge - 14 } else { $edge + 14 }
            $behind = Pixel $shot $in ($vy + [int]($vh / 2))
            if ($behind.R + $behind.G + $behind.B -gt 150) { throw "she is drawn over the window at $in,$($vy + [int]($vh / 2)): $behind" }
            # (not $out: PowerShell names are case-blind, and $Out is where screenshots go)
            $past = if ($g.side -eq '2') { $edge + [int]($vw / 2) } else { $edge - [int]($vw / 2) }
            $her = Pixel $shot $past ($vy + [int]($vh / 2))
            if ($her.R + $her.G + $her.B -lt 360) { throw "nothing of her shows past the edge at ${past}: $her" }
            Assert-NoCover 'hide-and-seek'
            # Warmer or colder: nothing in the first 5 s; then the resting pointer, far away, gets «برد…» beside it.
            $g1 = Game
            if ($g1.whisper -ne 'none' -and [double]$g1.hidden -lt 5) { throw "a whisper after only $($g1.hidden) s" }
            $g2 = Wait-Game { param($g) $g.whisper -in 'Cold', 'Far' } 7000 'a cold whisper'
            if ([double]$g2.hidden -lt 5) { throw "a whisper after only $($g2.hidden) s" }
            Start-Sleep -Milliseconds 200
            Screenshot 'game-hide-cold.png' | Out-Null
            # Close by and resting: «دافي… دافي كتير!» (at most one chip every 3 s).
            # 150 px from what shows, toward the middle of the screen (never clamped at its edge).
            $hx = if ($vx + $vw / 2 -lt $work.Left + $work.Width / 2) { $vx + $vw + 150 } else { $vx - 150 }
            [Mouse]::Move($hx, $vy + [int]($vh / 2))
            Wait-Game { param($g) $g.whisper -eq 'Hot' } 4500 'a hot whisper' | Out-Null
            Start-Sleep -Milliseconds 200
            Screenshot 'game-hide-warm.png' | Out-Null
            # The window moves (without taking the focus): she slides to the nearest edge.
            # By its title (the process's main window may be its console), and checked: it really moved.
            $left = [SeekWin2]::Nudge('Sahar test seek', 300, 0)
            if ($left -lt 300) { throw "the test window did not move (left $left)" }
            $g = Wait-Game { param($g) $g.spot -eq 'Edge' -and $g.state -eq 'hidden-1' } 3000 'a slide to an edge'
            if ($g.clip -ne 'off') { throw "still clipped at an edge" }
            $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
            if ($log -notmatch 'game: spot gone \(Window\), sliding to an edge') { throw 'no slide in the log' }
            if ($log -match 'Sahar test seek') { throw 'a window title is in engine.log' }
        }
        finally {
            Send '{"type":"cmd","name":"game-stop"}' | Out-Null
            if ($win -and -not $win.HasExited) { $win.Kill() }
            [Mouse]::Move(5, 5)
        }
    }
    Step 'hide and seek: behind the taskbar only her leaf and crown show' {
        Send '{"type":"cmd","name":"game-start","args":{"kind":"HideSeek","spot":"Taskbar"}}' | Out-Null
        try {
            $g = Wait-Game { param($g) $g.state -eq 'hidden-1' } 6000 'hidden behind the taskbar'
            if ($g.spot -ne 'Taskbar' -or $g.clip -ne 'on') { throw "spot $($g.spot) clip $($g.clip)" }
            $work = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
            if ([Math]::Abs([int]$g.vy + [int]$g.vh - $work.Bottom) -gt 2) { throw "what shows ends at $([int]$g.vy + [int]$g.vh), the bar's top is $($work.Bottom)" }
            if ([int]$g.vh -gt [int]$g.h) { throw "too much of her shows: $($g.vh) of $($g.h)" }
            Start-Sleep -Milliseconds 300
            Screenshot 'game-hide-taskbar.png' | Out-Null
            Assert-NoCover 'hide-and-seek behind the taskbar'
        }
        finally { Send '{"type":"cmd","name":"game-stop"}' | Out-Null }
    }
    Step 'hide and seek in dark: the chip, the give-up and the result card' {
        Stop-Engine
        Set-Content -Path (Join-Path $env:APPDATA 'Sahar\settings.json') -Value '{ "helloDone": true, "appearance": "dark" }' -Encoding UTF8
        Start-Engine
        Pose-Body 600 350 | Out-Null
        $win = Start-TestWindow 'seek'
        try {
            $work = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
            [Mouse]::Move($work.Right - 20, $work.Top + 20)
            Send '{"type":"cmd","name":"game-start","args":{"kind":"HideSeek","spot":"Window"}}' | Out-Null
            $g = Wait-Game { param($g) $g.state -eq 'hidden-1' } 6000 'hidden (dark)'
            # As above: the pointer rests far from her at once (a spot is only 300 DIP from where it started; «برد…» is 450+).
            $fx = if ([int]$g.vx + [int]$g.vw / 2 -lt $work.Left + $work.Width / 2) { $work.Left + $work.Width - 8 } else { $work.Left + 8 }
            $fy = if ([int]$g.vy + [int]$g.vh / 2 -lt $work.Top + $work.Height / 2) { $work.Top + $work.Height - 8 } else { $work.Top + 8 }
            [Mouse]::Move([int]$fx, [int]$fy)
            Screenshot 'game-hide-window-dark.png' | Out-Null
            Wait-Game { param($g) $g.whisper -in 'Cold', 'Far' } 7000 'a cold whisper (dark)' | Out-Null
            Start-Sleep -Milliseconds 200
            Screenshot 'game-hide-cold-dark.png' | Out-Null
            $hx = if ([int]$g.vx + [int]$g.vw / 2 -lt $work.Left + $work.Width / 2) { [int]$g.vx + [int]$g.vw + 300 } else { [int]$g.vx - 300 }
            [Mouse]::Move($hx, [int]$g.vy + [int]$g.vh / 2)
            Wait-Game { param($g) $g.whisper -eq 'Warm' } 4500 'a warm whisper' | Out-Null
            Start-Sleep -Milliseconds 200
            Screenshot 'game-hide-warm-dark.png' | Out-Null
            foreach ($round in 1..3) {
                $g = Wait-Game { param($g) $g.state -eq "hidden-$round" } 8000 "hidden in round $round (dark)"
                [Mouse]::Click([int]($work.Left + $work.Width / 2), [int]($work.Bottom - 30), $true)   # a right-click gives the round up
                Wait-Game { param($g) $g.state -eq "gaveup-$round" } 2000 "right-click gives round $round up" | Out-Null
                if ($round -eq 1) { Start-Sleep -Milliseconds 250; Screenshot 'game-hide-gaveup-dark.png' | Out-Null }
            }
            $g = Wait-Game { param($g) $g.state -eq 'again' } 4000 'the result card (dark)'
            if ((Text64 $g.said64) -ne 'ما لقيتني ولا مرة. منعيدها؟') { throw "result: '$(Text64 $g.said64)'" }
            Start-Sleep -Milliseconds 300
            Screenshot 'game-hide-again-dark.png' | Out-Null
            Send "{`"type`":`"cmd`",`"name`":`"game-click`",`"args`":{`"x`":`"$($g.doneX)`",`"y`":`"$($g.doneY)`"}}" | Out-Null
            if ((Game).running -ne 'false') { throw '«خلص» did not end the game' }
        }
        finally {
            Send '{"type":"cmd","name":"game-stop"}' | Out-Null
            if ($win -and -not $win.HasExited) { $win.Kill() }
            [Mouse]::Move(5, 5)
            Stop-Engine
            Remove-Item (Join-Path $env:APPDATA 'Sahar\settings.json') -ErrorAction SilentlyContinue
            Start-Engine
            Pose-Body 600 350 | Out-Null
        }
    }
    Step 'ball: a flick throws it, she fetches it and brings it back' {
        Send '{"type":"cmd","name":"game-start","args":{"kind":"Ball"}}' | Out-Null
        Start-Sleep -Milliseconds 1500
        $g = Game
        if ($g.ball -ne 'Ready') { throw "ball: $($g.ball)" }
        $bx = [int]$g.ballX; $by = [int]$g.ballY
        Send "{`"type`":`"cmd`",`"name`":`"game-flick`",`"args`":{`"x1`":`"$bx`",`"y1`":`"$by`",`"x2`":`"$($bx + 150)`",`"y2`":`"$($by - 60)`"}}" | Out-Null
        if ((Game).ball -ne 'Flying') { throw "after the flick: $((Game).ball)" }
        Start-Sleep -Milliseconds 600
        Screenshot 'game-ball.png' | Out-Null
        $deadline = (Get-Date).AddSeconds(15)
        do { Start-Sleep -Milliseconds 300; $g = Game } while ($g.score -ne '1' -and (Get-Date) -lt $deadline)
        if ($g.score -ne '1') { throw "no fetch: ball=$($g.ball) state=$($g.state)" }
        Send '{"type":"cmd","name":"game-stop"}' | Out-Null
        if ((Text64 (Kv 'debug-comment').text64) -ne 'جبتلك الطابة مرة وحدة ⚽') { throw "result: '$(Text64 (Kv 'debug-comment').text64)'" }
    }
    Step 'stars: they fall, she follows the pointer along the bottom, the game ends by itself' {
        Send '{"type":"cmd","name":"game-start","args":{"kind":"Stars","seconds":"10"}}' | Out-Null
        $work = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
        $end = (Get-Date).AddSeconds(9)
        $shot = $false
        while ((Get-Date) -lt $end) {
            [Mouse]::Move([int]($work.Left + ($work.Width * (0.5 + 0.4 * [Math]::Sin(((Get-Date) - $end).TotalSeconds)))), $work.Bottom - 40)
            Start-Sleep -Milliseconds 150
            if (-not $shot -and [int](Game).stars -ge 3) { Screenshot 'game-stars.png' | Out-Null; $shot = $true }
        }
        $g = Game
        if ([int]$g.y -lt $work.Bottom - 200) { throw "she is not along the bottom (y $($g.y))" }
        $deadline = (Get-Date).AddSeconds(4)
        do { Start-Sleep -Milliseconds 200 } while ((Game).running -eq 'true' -and (Get-Date) -lt $deadline)
        if ((Game).running -ne 'false') { throw 'the stars game did not end by itself' }
        $said = Text64 (Kv 'debug-comment').text64
        if ($said -notmatch 'نجمة') { throw "result: '$said'" }
        Write-Host "    stars result: $said"
    }
    Step 'a game is interrupted cleanly when she has to hide' {
        Send '{"type":"cmd","name":"game-start","args":{"kind":"Chase"}}' | Out-Null
        Send '{"type":"cmd","name":"hide","args":{"minutes":"1"}}' | Out-Null
        Start-Sleep -Milliseconds 1200
        if ((Game).running -ne 'false') { throw 'the game kept running while she hid' }
        Send '{"type":"cmd","name":"show"}' | Out-Null
        Start-Sleep -Seconds 2
        if (-not (State)) { throw 'no state after an interrupted game' }
    }
    Stop-Engine
}

# The shell (Explorer, taskbar tools such as Now Bar, notifications) must never take her for a fullscreen app:
# no Sahar window may contain a whole monitor, and Explorer keeps its taskbar topmost.
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class ShellProbe {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int index);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder text, int max);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    /// Explorer drops WS_EX_TOPMOST from its taskbar while it sees a fullscreen ("rude") window on that monitor.
    public static bool TrayTopmost() { var h = FindWindow("Shell_TrayWnd", null); return h != IntPtr.Zero && ((long)GetWindowLongPtr(h, -20) & 8) != 0; }
    public static int Quns() { int s; return SHQueryUserNotificationState(out s) == 0 ? s : -1; }
    /// "name=l,t,r,b;…" for the visible top-level windows of a process (our own engine: its titles are ours).
    public static string Rects(int pid) {
        var list = new List<string>();
        EnumWindows((h, l) => {
            uint p; GetWindowThreadProcessId(h, out p);
            if (p == pid && IsWindowVisible(h)) {
                RECT r; GetWindowRect(h, out r);
                var t = new StringBuilder(64); GetWindowText(h, t, 64);
                list.Add(t.ToString().Replace(" ", "_") + "=" + r.L + "," + r.T + "," + r.R + "," + r.B);
            }
            return true;
        }, IntPtr.Zero);
        return string.Join(";", list);
    }
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    static IntPtr Find(int pid, string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => {
            uint p; GetWindowThreadProcessId(h, out p);
            var t = new StringBuilder(64); GetWindowText(h, t, 64);
            if (p == pid && t.ToString() == title) { found = h; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }
    /// Moves one of our windows by (dx,dy) from outside, as Windows does after a display change.
    public static bool Nudge(int pid, string title, int dx, int dy) {
        var h = Find(pid, title); RECT r;
        if (h == IntPtr.Zero || !GetWindowRect(h, out r)) return false;
        return SetWindowPos(h, IntPtr.Zero, r.L + dx, r.T + dy, 0, 0, 0x0001 | 0x0004 | 0x0010);   // NOSIZE NOZORDER NOACTIVATE
    }
    public static string RectOf(int pid, string title) {
        var h = Find(pid, title); RECT r;
        return h != IntPtr.Zero && GetWindowRect(h, out r) ? r.L + "," + r.T + "," + r.R + "," + r.B : "";
    }
}
"@

function Assert-NoCover([string]$when) {
    $rects = [ShellProbe]::Rects($script:engine.Id)
    Write-Host "    ${when}: windows $rects"
    foreach ($w in ($rects -split ';' | Where-Object { $_ })) {
        $name, $xy = $w -split '=', 2
        $l, $t, $r, $b = $xy -split ',' | ForEach-Object { [int]$_ }
        foreach ($s in [System.Windows.Forms.Screen]::AllScreens) {
            $m = $s.Bounds
            if ($l -le $m.Left -and $t -le $m.Top -and $r -ge $m.Right -and $b -ge $m.Bottom) {
                throw "${when}: window '$name' $l,$t,$r,$b covers monitor $($m.Left),$($m.Top),$($m.Right),$($m.Bottom)"
            }
        }
    }
}

function Tray([string]$when) {
    $t = [ShellProbe]::TrayTopmost()
    Write-Host "    taskbar topmost $t, notification state $([ShellProbe]::Quns()) ($when)"
    $t
}

# Both checks, both printed: the taskbar's topmost (when asked) and no window over a whole monitor.
function Assert-Shell([string]$when, [switch]$Tray) {
    $errors = @()
    if ($Tray) {
        $t = Tray $when
        if ($t -ne $script:trayBefore) { $errors += "the taskbar's topmost changed ($($script:trayBefore) -> $t): the shell took her for a fullscreen app" }
    }
    try { Assert-NoCover $when } catch { $errors += "$_" }
    if ($errors.Count) { throw "${when}: $($errors -join '; ')" }
}

function Overlay { Kv 'debug-overlay' }

# The overlay holds her body (screen pixels), e.g. after she hid and came back.
function Assert-OverlayHolds([string]$when) {
    $o = Overlay; $st = State
    Write-Host "    ${when}: overlay $($o.x),$($o.y) $($o.w)x$($o.h) (needs $($o.needs)); body $($st.x),$($st.y) $($st.width)x$($st.height)"
    if ($st.x -lt [int]$o.x -or $st.y -lt [int]$o.y -or $st.x + $st.width -gt [int]$o.x + [int]$o.w -or $st.y + $st.height -gt [int]$o.y + [int]$o.h) {
        throw "${when}: her body is outside the overlay"
    }
}

# Something of hers is drawn around (x,y) (not clipped away): of five points (the centre and +-d), at least one changed
# between two screenshots. Five, because a white button over a white window, or the ball's black middle on a dark
# desktop, can match what was there before at a single point.
function Assert-Drawn([string]$before, [string]$after, [int]$x, [int]$y, [string]$what, [int]$d = 8) {
    $a = [System.Drawing.Bitmap]::new($before); $b = [System.Drawing.Bitmap]::new($after)
    try {
        $seen = @()
        foreach ($p in @(@(0, 0), @(-$d, 0), @($d, 0), @(0, -$d), @(0, $d))) {
            $pa = $a.GetPixel($x + $p[0], $y + $p[1]); $pb = $b.GetPixel($x + $p[0], $y + $p[1])
            $diff = [math]::Abs($pa.R - $pb.R) + [math]::Abs($pa.G - $pb.G) + [math]::Abs($pa.B - $pb.B)
            $seen += "$($pa.R),$($pa.G),$($pa.B)->$($pb.R),$($pb.G),$($pb.B)"
            if ($diff -ge 60) { Write-Host "    $what drawn near ($x,$y)"; return }
        }
        throw "$what is not drawn near ($x,$y) ($($seen -join ' ')): clipped by the overlay?"
    }
    finally { $a.Dispose(); $b.Dispose() }
}

function Stage-Shell {
    $script:trayBefore = $null
    Step 'a normal window in front; the taskbar before Sahar' {
        $script:win = Start-TestWindow 'typing'
        Start-Sleep -Seconds 1
        $script:trayBefore = Tray 'before Sahar'
    }
    Step 'at rest no Sahar window covers a monitor and the taskbar stays topmost' {
        Start-Engine
        Start-Sleep -Milliseconds 800
        & agent-desktop --headed mouse-click --xy '430,320' 2>&1 | Out-Null   # the test window in front again
        Start-Sleep -Milliseconds 1500
        Assert-Shell 'at rest' -Tray
    }
    Step 'at rest the overlay is her size and never moves' {
        $o = Overlay
        $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
        if ([int]$o.w * [int]$o.h -ge $screen.Width * $screen.Height / 2) { throw "overlay $($o.w)x$($o.h) is not her size" }
        Start-Sleep -Seconds 3
        $o2 = Overlay
        Write-Host "    moves $($o.moves) -> $($o2.moves), resizes $($o.resizes) -> $($o2.resizes)"
        if ($o2.moves -ne $o.moves -or $o2.resizes -ne $o.resizes) { throw 'the overlay moved while she rested' }
        Assert-OverlayHolds 'at rest'
    }
    Step 'talking: no window covers a monitor' {
        $t64 = [Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes('مرحبا 🌙'))
        $before = Screenshot 'shell-before-talk.png'
        Send ('{"type":"cmd","name":"say","args":{"text64":"' + $t64 + '"}}') | Out-Null
        Start-Sleep -Milliseconds 600
        $after = Screenshot 'shell-talk.png'
        Assert-NoCover 'talking'
        # Her bubble (0.16): above her, the menu colour; its left part has no text (right-to-left).
        $sp = Kv 'debug-speech'
        $r = Rect4 $sp.rect
        Assert-Drawn $before $after ($r.x + 14) ($r.y + [int]($r.h / 2)) 'her speech bubble'
    }
    Step 'menu open: no window covers a monitor and the taskbar stays topmost' {
        Wait-NoSpeech   # her bubble has gone
        $before = Screenshot 'shell-before-menu.png'
        $c = Body-Centre
        [Mouse]::Click($c[0], $c[1], $true)
        $m = Wait-Menu 'true' 2000 'menu open after a right-click'
        [Mouse]::Move(5, 5)
        Start-Sleep -Milliseconds 1200
        $after = Screenshot 'shell-menu.png'
        try {
            Assert-Shell 'menu open' -Tray
            foreach ($b in $m.buttons) { Assert-Drawn $before $after ([int]$b.x) ([int]$b.y) "menu button $($b.id)" ([int]($b.r / 2)) }
        }
        finally { Send '{"type":"cmd","name":"menu-close"}' | Out-Null }
    }
    Step 'a game: no window covers a monitor and the taskbar stays topmost' {
        & agent-desktop --headed mouse-click --xy '430,320' 2>&1 | Out-Null
        Start-Sleep -Milliseconds 500
        $before = Screenshot 'shell-before-game.png'
        Send '{"type":"cmd","name":"game-start","args":{"kind":"Ball","seconds":"20"}}' | Out-Null
        Start-Sleep -Milliseconds 800
        try {
            # The ball falls to the bottom of the screen first: wait until it rests, then look.
            $g = Game; $deadline = (Get-Date).AddSeconds(4)
            do { Start-Sleep -Milliseconds 300; $p = $g; $g = Game } while (($g.ballY -ne $p.ballY -or $g.ballX -ne $p.ballX) -and (Get-Date) -lt $deadline)
            $after = Screenshot 'shell-game.png'
            Assert-Shell 'game' -Tray
            # The ball rests near the pointer, far from her: drawn only if the overlay grew to the game's screen.
            # The glyph sits low in its sprite (text box), so look up to 30 px around its logical centre.
            Assert-Drawn $before $after ([int]$g.ballX + 15) ([int]$g.ballY + 15) "the ball ($($g.ball))" 30
        }
        finally { Send '{"type":"cmd","name":"game-stop"}' | Out-Null }
    }
    Step 'a game click on the outermost pixels (left, top, right) is still the game''s' {
        # The catcher stops short only on the taskbar's side: a click on any other screen edge must not reach the app
        # or desktop underneath (that would activate it and end the game) — e.g. hide-and-seek spots at the edges.
        Send '{"type":"cmd","name":"game-start","args":{"kind":"Chase","seconds":"30"}}' | Out-Null
        Start-Sleep -Milliseconds 800
        $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
        $lost = @()
        try {
            foreach ($p in @(@(($screen.Right - 1), 300, 'right'), @($screen.Left, 300, 'left'), @(500, $screen.Top, 'top'))) {
                [Mouse]::Click($p[0], $p[1], $false)
                Start-Sleep -Milliseconds 700
                $g = Game
                Write-Host "    click at the $($p[2]) edge ($($p[0]),$($p[1])): game running $($g.running)"
                if ($g.running -ne 'true') {
                    $lost += "$($p[2]) edge ($($p[0]),$($p[1]))"
                    Send '{"type":"cmd","name":"game-start","args":{"kind":"Chase","seconds":"30"}}' | Out-Null
                    Start-Sleep -Milliseconds 800
                }
            }
        }
        finally { Send '{"type":"cmd","name":"game-stop"}' | Out-Null }
        if ($lost.Count) { throw "a click went past the game at the $($lost -join ', ')" }
    }
    Step 'her showcase and the butterfly: no window covers a monitor' {
        Start-Sleep -Milliseconds 800
        Send '{"type":"cmd","name":"showcase"}' | Out-Null
        Start-Sleep -Milliseconds 1500
        try { Assert-NoCover 'showcase' } finally { Send '{"type":"cmd","name":"showcase-stop"}' | Out-Null }
        Start-Sleep -Milliseconds 1500
        Send '{"type":"cmd","name":"motion","args":{"kind":"ChaseButterfly"}}' | Out-Null
        Start-Sleep -Milliseconds 1500
        Assert-NoCover 'butterfly'
    }
    Step 'after she hid and came back, and after a display change, the overlay holds her' {
        Start-Sleep -Seconds 6   # the butterfly has flown off
        Send '{"type":"cmd","name":"hide","args":{"minutes":"1"}}' | Out-Null
        Wait-State { param($st) $st.hidden } 2000 'hidden' | Out-Null
        Start-Sleep -Seconds 2
        Send '{"type":"cmd","name":"show"}' | Out-Null
        Wait-State { param($st) -not $st.hidden } 3000 'shown again' | Out-Null
        Start-Sleep -Seconds 2
        Assert-OverlayHolds 'after hide/show'
        Assert-NoCover 'after hide/show'
        # Windows may move the overlay itself around a display change: the stage must plan from where it really is.
        if (-not [ShellProbe]::Nudge($script:engine.Id, 'Sahar', 37, 23)) { throw 'could not move the overlay' }
        Send '{"type":"cmd","name":"debug-display-changed"}' | Out-Null
        Start-Sleep -Seconds 1
        Assert-OverlayHolds 'after a display change'
        $o = Overlay; $real = [ShellProbe]::RectOf($script:engine.Id, 'Sahar')
        $said = "$($o.x),$($o.y),$([int]$o.x + [int]$o.w),$([int]$o.y + [int]$o.h)"
        Write-Host "    overlay after an outside move and a display change: real $real, planned $said"
        if ($real -ne $said) { throw "the overlay is at $real but the stage thinks $said (she would be drawn offset)" }
        if ((Overlay).needs -ne 'none') { throw "needs left behind: $((Overlay).needs)" }
    }
    # 0.14.1 fix 2 (owner: "she stays BELOW the taskbar and NEVER appears above apps"): another topmost window coming on
    # top (the taskbar after a click, an always-on-top app) must not keep her under it; outside real fullscreen she is
    # always above apps and the taskbar, and still click-through outside her body.
    Step 'always on top: over a maximised window, and over the taskbar after it came on top' {
        if ($script:win -and -not $script:win.HasExited) { $script:win.Kill() }
        $script:win = Start-TestWindow 'maximised'
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Pose-Body ([int]($Work.Width * 0.45)) ([int]($Work.Height * 0.4)) | Out-Null
        [Mouse]::Move(5, 5)
        Start-Sleep -Milliseconds 800
        [ZProbe]::RaiseTaskbar() | Out-Null   # as when he clicks the taskbar: it comes on top of the topmost band
        Start-Sleep -Milliseconds 2500
        $c = Body-Centre
        $hit = [ZProbe]::At($c[0], $c[1])
        $z = [ZProbe]::Order($script:engine.Id, 'Sahar', $script:win.MainWindowHandle)
        Write-Host "    over the maximised window: WindowFromPoint($($c[0]),$($c[1])) = $hit; z-order $z"
        if ($hit -notmatch '^Sahar') { throw "her body centre belongs to '$hit', not her" }
        $o = $z -split ','
        if ([int]$o[0] -lt 0 -or [int]$o[0] -gt [int]$o[2]) { throw "she is under the maximised window (z $z)" }
        # Perched on the taskbar: half her body over it, the taskbar raised again.
        $st = State
        $bar = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Bottom - $Work.Bottom
        if ($bar -gt 0) {
            Pose-Body ([int]($Work.Width * 0.45)) ([int]($Work.Bottom - $st.height / 2)) | Out-Null
            Start-Sleep -Milliseconds 600
            [ZProbe]::RaiseTaskbar() | Out-Null
            Start-Sleep -Milliseconds 2500
            $st = State
            $px = [int]($st.x + $st.width / 2); $py = [int]([math]::Min($st.y + $st.height * 0.7, $Work.Bottom + $bar / 2))
            $hit = [ZProbe]::At($px, $py)
            $z = [ZProbe]::Order($script:engine.Id, 'Sahar', $script:win.MainWindowHandle)
            Write-Host "    perched on the taskbar: WindowFromPoint($px,$py) = $hit; z-order $z"
            if ($py -gt $Work.Bottom -and $hit -notmatch '^Sahar') { throw "on the taskbar her body belongs to '$hit' (she is under the taskbar)" }
            $o = $z -split ','
            if ([int]$o[1] -ge 0 -and [int]$o[0] -gt [int]$o[1]) { throw "she is under the taskbar (z $z)" }
        }
        # Click-through outside her body: a point well beside her is the window's.
        $st = State
        $far = [ZProbe]::At([int]($st.x - 120), [int]($st.y + $st.height / 2))
        if ($far -match '^Sahar') { throw "beside her body the click goes to '$far'" }
        Assert-Shell 'always on top' -Tray
    }
    Stop-Engine
    if ($script:win -and -not $script:win.HasExited) { $script:win.Kill() }
}

Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class ZProbe {
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder t, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder t, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    static string Title(IntPtr h) { var t = new StringBuilder(128); GetWindowText(h, t, 128); return t.ToString(); }
    /// "title|class" of the top-level window under a screen point (what a click there would reach).
    public static string At(int x, int y) {
        var h = GetAncestor(WindowFromPoint(new POINT { X = x, Y = y }), 2);
        var c = new StringBuilder(128); GetClassName(h, c, 128);
        return Title(h) + "|" + c;
    }
    /// The taskbar on top of the topmost band, without activating it (what Explorer does when he clicks it).
    public static bool RaiseTaskbar() {
        var h = FindWindow("Shell_TrayWnd", null);
        return h != IntPtr.Zero && SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
    }
    /// "her,taskbar,window": z-order positions from the top (-1 = not found) of her overlay (by title, her process),
    /// the taskbar, and the given window.
    public static string Order(int pid, string title, IntPtr window) {
        int i = 0, her = -1, bar = -1, win = -1;
        var tray = FindWindow("Shell_TrayWnd", null);
        for (var h = GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = GetWindow(h, 2), i++) {
            uint p; GetWindowThreadProcessId(h, out p);
            if (her < 0 && p == pid && IsWindowVisible(h) && Title(h) == title) her = i;
            if (h == tray) bar = i;
            if (h == window) win = i;
        }
        return her + "," + bar + "," + win;
    }
}
"@

# The owner's glitch reports on 0.10.1 (0.11): two faces at once, things in the menu flashing in the wrong place, her
# drawing jumping while she moves. Burst grabs whole frames at screen rate in C# (PowerShell loops reach ~17 fps) and can
# act at a moment: a left or right click, or a drag that moves the cursor a fixed step per frame.
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public sealed class Frame { public long Ms; public int CursorX; public byte[] Px; public int W, H; }
public static class Burst {
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, byte[] bmi, uint usage, out IntPtr bits, IntPtr sec, uint off);
    /// act: 0 none, 1 left click, 2 right click, 3 drag (press at ax,ay at actMs, then stepPx right per frame, release at the end).
    /// Frames are 32-bit BGRX, top-down (GDI BitBlt of the screen: what DWM composed).
    public static List<Frame> Run(int x, int y, int w, int h, int totalMs, int actMs, int ax, int ay, int act, int stepPx) {
        var bmi = new byte[40];
        BitConverter.GetBytes(40).CopyTo(bmi, 0); BitConverter.GetBytes(w).CopyTo(bmi, 4); BitConverter.GetBytes(-h).CopyTo(bmi, 8);
        BitConverter.GetBytes((short)1).CopyTo(bmi, 12); BitConverter.GetBytes((short)32).CopyTo(bmi, 14);
        IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), bits;
        IntPtr dib = CreateDIBSection(screen, bmi, 0, out bits, IntPtr.Zero, 0), old = SelectObject(mem, dib);
        var list = new List<Frame>(); var clock = System.Diagnostics.Stopwatch.StartNew(); bool acted = false; int cx = ax;
        try {
            while (clock.ElapsedMilliseconds < totalMs) {
                if (!acted && clock.ElapsedMilliseconds >= actMs) {
                    acted = true;
                    if (act != 0) { SetCursorPos(ax, ay); System.Threading.Thread.Sleep(30); }
                    if (act == 1 || act == 3) mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
                    if (act == 2) mouse_event(0x0008, 0, 0, 0, UIntPtr.Zero);
                    if (act != 0) System.Threading.Thread.Sleep(20);
                    if (act == 1) mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
                    if (act == 2) mouse_event(0x0010, 0, 0, 0, UIntPtr.Zero);
                }
                if (acted && act == 3) { cx += stepPx; SetCursorPos(cx, ay); }
                BitBlt(mem, 0, 0, w, h, screen, x, y, 0x00CC0020 | 0x40000000);
                var px = new byte[w * h * 4]; Marshal.Copy(bits, px, 0, px.Length);
                list.Add(new Frame { Ms = clock.ElapsedMilliseconds - actMs, CursorX = cx, Px = px, W = w, H = h });
            }
        } finally {
            if (act == 3) mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
            SelectObject(mem, old); DeleteObject(dib); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
        }
        return list;
    }
    /// The same on a worker thread, so the script can send a pipe command while frames are grabbed.
    public static System.Threading.Tasks.Task<List<Frame>> Start(int x, int y, int w, int h, int totalMs) {
        return System.Threading.Tasks.Task.Run(() => Run(x, y, w, h, totalMs, 0, 0, 0, 0, 0));
    }
}
public static class FaceProbe {
    static int L(byte[] p, int i) { return (int)(0.114 * p[i] + 0.587 * p[i + 1] + 0.299 * p[i + 2]); }
    /// Faint eye ink (navy mixed with her white body) with no solid ink within r px — a face fading in or out over the
    /// other — on rows where her white body is on both sides of the eye columns (the halo, leaf and backdrop never count).
    public static int Faint(byte[] p, int w, int h, int x0, int x1, int bodyL, int bodyR, int solid, int faintHi, int r) {
        int n = 0;
        for (int y = r; y < h - r; y++) {
            bool left = false, right = false;
            for (int x = bodyL; x < x0 && !left; x++) if (L(p, (y * w + x) * 4) >= 215) left = true;
            for (int x = x1; x < bodyR && !right; x++) if (L(p, (y * w + x) * 4) >= 215) right = true;
            if (!left || !right) continue;
            for (int x = x0; x < x1; x++) {
                int i = (y * w + x) * 4, l = L(p, i);
                if (l < solid || l >= faintHi) continue;
                int b = p[i], g = p[i + 1], rr = p[i + 2];
                if (g > rr + 25 && g > b + 10) continue;   // the leaf
                if (rr > b + 25) continue;                 // blush, warm washes
                bool near = false;
                for (int dy = -r; dy <= r && !near; dy++)
                    for (int dx = -r; dx <= r && !near; dx++) {
                        int xx = x + dx; if (xx < 0 || xx >= w) continue;
                        if (L(p, ((y + dy) * w + xx) * 4) < solid) near = true;
                    }
                if (!near) n++;
            }
        }
        return n;
    }
    /// Sharp rises into her white body down one column: one outline gives 1, a second (translucent) body 2.
    public static int Edges(byte[] p, int w, int h, int x, int yMax, int jump) {
        int n = 0;
        for (int y = 0; y + 3 < yMax && y + 15 < h; y++) {
            if (L(p, ((y + 3) * w + x) * 4) - L(p, (y * w + x) * 4) < jump) continue;
            bool run = true;
            for (int k = 3; k < 15 && run; k++) if (L(p, ((y + k) * w + x) * 4) < 215) run = false;
            if (run) { n++; y += 15; }
        }
        return n;
    }
    /// Pixels of a frame darker or lighter (by margin) than both the settled picture before and the one after, each
    /// taken over a (2 tol + 1)^2 neighbourhood: something drawn where neither picture has it (a button or label at a
    /// stale place, a second copy, her body displaced), while scales and fades between the two never count.
    public static int[][] Range(byte[] before, byte[] after, int w, int h, int tol) {
        var lo = new int[w * h]; var hi = new int[w * h];
        for (int i = 0; i < w * h; i++) { int a = L(before, i * 4), b = L(after, i * 4); lo[i] = Math.Min(a, b); hi[i] = Math.Max(a, b); }
        return new[] { Min(lo, w, h, tol), Max(hi, w, h, tol) };
    }
    public static int Beyond(byte[] f, int[][] range, int w, int h, int margin) {
        int[] lo = range[0], hi = range[1];
        int n = 0;
        for (int i = 0; i < w * h; i++) { int l = L(f, i * 4); if (l > hi[i] + margin || l < lo[i] - margin) n++; }
        return n;
    }
    static int[] Min(int[] v, int w, int h, int r) { return Pass(Pass(v, w, h, r, true, true), w, h, r, false, true); }
    static int[] Max(int[] v, int w, int h, int r) { return Pass(Pass(v, w, h, r, true, false), w, h, r, false, false); }
    static int[] Pass(int[] v, int w, int h, int r, bool horiz, bool min) {
        var o = new int[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) {
            int best = min ? 999 : -1;
            for (int k = -r; k <= r; k++) {
                int xx = horiz ? x + k : x, yy = horiz ? y : y + k;
                if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                int q = v[yy * w + xx]; best = min ? Math.Min(best, q) : Math.Max(best, q);
            }
            o[y * w + x] = best;
        }
        return o;
    }
    /// Her body's place: the centre of her white body pixels (over the slate-blue test window), "x,y,count".
    public static string Centroid(byte[] p, int w, int h) {
        long sx = 0, sy = 0, n = 0;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (L(p, (y * w + x) * 4) >= 225) { sx += x; sy += y; n++; }
        return n == 0 ? "0,0,0" : string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0},{1:0.0},{2}", sx / (double)n, sy / (double)n, n);
    }
}
"@

function Save-Frames($frames, [string]$dir, [int]$every, [int]$max) {
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $tiles = @(); $k = 0
    foreach ($f in $frames) {
        if ($k % $every -eq 0 -and $tiles.Count -lt $max) {
            $path = Join-Path $dir ('{0:D3}-t{1}ms.png' -f $k, $f.Ms)
            $bmp = [System.Drawing.Bitmap]::new($f.W, $f.H, [System.Drawing.Imaging.PixelFormat]::Format32bppRgb)
            $d = $bmp.LockBits([System.Drawing.Rectangle]::new(0, 0, $f.W, $f.H), [System.Drawing.Imaging.ImageLockMode]::WriteOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppRgb)
            [System.Runtime.InteropServices.Marshal]::Copy($f.Px, 0, $d.Scan0, $f.Px.Length); $bmp.UnlockBits($d)
            $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); $tiles += $path
        }
        $k++
    }
    $tiles
}
function Dispose-Frames($frames) { }

# Smooth motion: each body position must lie where its neighbours put it, within 3 px plus a quarter of the move across
# the three frames: a frame drawn at a stale window/content place is off by a whole step and back.
# "Where its neighbours put it" is read two ways, and a frame that fits either is smooth: by time (her motion runs on
# a clock), or halfway (the grab's own timestamp is when BitBlt returned, not when DWM composed that picture: after a
# stalled grab on a slow runner the next picture is one composition later than its time says — and a drag moves the
# pointer one step per grab, not per ms). A stale frame (a step off and back) misses both by the same whole step.
# Seen on CI: a drag frame 6.8 px off by time with a 10 px move (run 45969673666), 4 px off halfway (limit 5.5).
function Assert-Smooth($frames, [string]$what) {
    $pts = @(foreach ($f in $frames) { $c = ([FaceProbe]::Centroid($f.Px, $f.W, $f.H)) -split ','; [pscustomobject]@{ t = $f.Ms; x = [double]$c[0]; y = [double]$c[1]; n = [int]$c[2] } })
    $bad = @(); $path = @()
    for ($i = 1; $i -lt $pts.Count - 1; $i++) {
        $a = $pts[$i - 1]; $b = $pts[$i]; $c = $pts[$i + 1]
        if ($a.n -lt 200 -or $b.n -lt 200 -or $c.n -lt 200 -or $c.t -eq $a.t) { continue }
        $k = ($b.t - $a.t) / ($c.t - $a.t)
        $px = $a.x + ($c.x - $a.x) * $k; $py = $a.y + ($c.y - $a.y) * $k
        $byTime = [math]::Sqrt([math]::Pow($b.x - $px, 2) + [math]::Pow($b.y - $py, 2))
        $halfway = [math]::Sqrt([math]::Pow($b.x - ($a.x + $c.x) / 2, 2) + [math]::Pow($b.y - ($a.y + $c.y) / 2, 2))
        $dev = [math]::Min($byTime, $halfway)
        $span = [math]::Sqrt([math]::Pow($c.x - $a.x, 2) + [math]::Pow($c.y - $a.y, 2))
        $path += ('{0}:{1:0},{2:0}' -f $b.t, $b.x, $b.y)
        if ($dev -gt 3 + 0.25 * $span) { $bad += ('{0}: frame at +{1} ms is {2:0.0} px off its path (move {3:0.0} px)' -f $what, $b.t, $dev, $span) }
    }
    Write-Host "    ${what}: $($pts.Count) frames; t:x,y = $($path -join ' ')"
    $bad
}

function Stage-Face {
    Step 'start engine on a plain window' {
        Start-Engine
        $script:faceWin = Start-TestWindow 'maximized'
    }
    Step 'a tap: one face at a time, one outline (60 fps burst)' {
        # 240 DIP: 1.5 px per rig unit, so an eye is ~27 x 33 px. Canvas = body rect grown by the rig's 70/88 units.
        $r = Send '{"type":"cmd","name":"debug-size","args":{"dip":"240"}}'
        if (-not $r.ok) { throw "debug-size not ok: $($r.error)" }
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Pose-Body 392 262 | Out-Null
        [Mouse]::Move(5, 5)
        Start-Sleep -Seconds 2
        $st = State
        $s = $st.width / 160.0
        $cl = [int]($st.x - 70 * $s); $ct = [int]($st.y - 88 * $s)
        $gx = $cl; $gy = [math]::Max(0, $ct - 130); $gw = [int](300 * $s); $gh = [int](300 * $s) + ($ct - $gy)
        $u = { param($units) [int]($units * $s) }
        $x0 = & $u 116; $x1 = & $u 184; $bl = & $u 74; $br = & $u 226
        $colA = & $u 95; $colB = & $u 205; $yMax = ($ct - $gy) + (& $u 170)
        $frames = [Burst]::Run($gx, $gy, $gw, $gh, 2000, 300, [int]($st.x + $st.width / 2), [int]($st.y + $st.height * 0.62), 1, 0)
        [Mouse]::Move(5, 5)
        $n = $frames.Count; $fps = [int]($n / 2.0)
        $report = @(); $bad = @(); $base = 0
        foreach ($f in $frames) {
            $faint = [FaceProbe]::Faint($f.Px, $gw, $gh, $x0, $x1, $bl, $br, 110, 195, 2)
            $ea = [FaceProbe]::Edges($f.Px, $gw, $gh, $colA, $yMax, 60); $eb = [FaceProbe]::Edges($f.Px, $gw, $gh, $colB, $yMax, 60)
            $report += "$($f.Ms):$faint/$ea$eb"
            if ($f.Ms -lt 0) { $base = [math]::Max($base, $faint); continue }
            if ($faint -gt $base + 150) { $bad += "two faces at +$($f.Ms) ms (faint eye ink $faint px, at rest $base)" }
            if ($ea -ge 2 -and $eb -ge 2) { $bad += "two outlines at +$($f.Ms) ms" }
        }
        $tiles = Save-Frames ($frames | Where-Object { $_.Ms -ge -40 }) (Join-Path $Out 'face-tap') ([math]::Max(1, [int]($n / 36))) 36
        Contact-Sheet $tiles 6 240 (Join-Path $Out 'tap-strip.png')
        Dispose-Frames $frames
        Write-Host "    $n frames ($fps fps); baseline faint $base; t:faint/edgesAB = $($report -join ' ')"
        # The grab rate is the runner's (BitBlt: 16–24 fps on CI), not hers: what this step needs is the ~1 s cross-fade
        # seen closely — 15+ frames in the 1.5 s after the tap, none more than 200 ms apart (CI: 23–36 frames, gaps
        # ≤ 156 ms; the old "18 fps" average failed 5 of 40 runs at 16–17 fps with 23–25 frames in the fade).
        $seen = @($frames | Where-Object { $_.Ms -ge 0 -and $_.Ms -le 1500 })
        $gap = 0
        for ($i = 1; $i -lt $seen.Count; $i++) { $gap = [math]::Max($gap, $seen[$i].Ms - $seen[$i - 1].Ms) }
        Write-Host "    the fade: $($seen.Count) frames in 1.5 s, largest gap $gap ms"
        if ($seen.Count -lt 15 -or $gap -gt 200) { $bad += "too few frames to see the fade: $($seen.Count) in 1.5 s, largest gap $gap ms" }
        Send '{"type":"cmd","name":"debug-size","args":{"dip":"80"}}' | Out-Null
        if ($bad.Count) { throw ($bad -join '; ') }
    }
    Step 'the menu opens with everything in its place (60 fps burst)' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Pose-Body 470 330 | Out-Null
        [Mouse]::Move(5, 5)
        Start-Sleep -Seconds 2
        $st = State
        $cx = [int]($st.x + $st.width / 2); $cy = [int]($st.y + $st.height / 2)
        $gx = [math]::Max(0, $cx - 330); $gy = [math]::Max(0, $cy - 300); $gw = [math]::Min(660, $Work.Right - $gx); $gh = [math]::Min(600, $Work.Bottom - $gy)
        $frames = [Burst]::Run($gx, $gy, $gw, $gh, 1500, 250, $cx, $cy, 2, 0)
        $m = Wait-Menu 'true' 1000 'menu open after the right-click'
        $before = ($frames | Where-Object { $_.Ms -lt 0 } | Select-Object -Last 1).Px
        $after = $frames[-1].Px
        $range = [FaceProbe]::Range($before, $after, $gw, $gh, 10)
        $report = @(); $bad = @()
        foreach ($f in $frames) {
            if ($f.Ms -lt 0) { continue }
            $x = [FaceProbe]::Beyond($f.Px, $range, $gw, $gh, 60)
            $report += "$($f.Ms):$x"
            if ($x -gt 40) { $bad += "+$($f.Ms) ms: $x px drawn where neither the closed nor the open menu has them" }
        }
        $tiles = Save-Frames ($frames | Where-Object { $_.Ms -ge -20 }) (Join-Path $Out 'menu-open') 1 36
        Contact-Sheet $tiles 6 240 (Join-Path $Out 'menu-open-strip.png')
        Write-Host "    $($frames.Count) frames; t:beyond = $($report -join ' ')"
        Dispose-Frames $frames
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Start-Sleep -Milliseconds 600
        if ($bad.Count) { throw ($bad -join '; ') }
    }
    Step 'a game starts with her in her place (60 fps burst)' {
        # Her body only (below her leaf, where the game's speech bubble never is): every frame is her before or after.
        Pose-Body 470 330 | Out-Null
        [Mouse]::Move(5, 5)
        Start-Sleep -Seconds 1
        $st = State
        $gx = [int]$st.x - 40; $gy = [int]$st.y + 10; $gw = [int]$st.width + 80; $gh = [int]$st.height + 40
        $burst = [Burst]::Start($gx, $gy, $gw, $gh, 1200)
        Start-Sleep -Milliseconds 250
        Send '{"type":"cmd","name":"game-start","args":{"kind":"Chase","seconds":"30"}}' | Out-Null
        $frames = $burst.Result
        # 12 px of tolerance: the game's squish and her new face stay inside it; a stale window offset (hundreds of px) does not.
        $range = [FaceProbe]::Range($frames[0].Px, $frames[-1].Px, $gw, $gh, 12)
        $report = @(); $bad = @()
        foreach ($f in $frames) {
            $x = [FaceProbe]::Beyond($f.Px, $range, $gw, $gh, 60)
            $report += "$($f.Ms):$x"
            if ($x -gt 150) { $bad += "+$($f.Ms) ms: her body drawn off its place ($x px)" }   # her squish and new face: < 100
        }
        Write-Host "    $($frames.Count) frames; t:beyond = $($report -join ' ')"
        $tiles = Save-Frames $frames (Join-Path $Out 'game-start') 2 36
        Contact-Sheet $tiles 6 200 (Join-Path $Out 'game-start-strip.png')
        Send '{"type":"cmd","name":"game-stop"}' | Out-Null
        Start-Sleep -Seconds 2
        if ($bad.Count) { throw ($bad -join '; ') }
    }
    Step 'a drag moves her smoothly (60 fps burst)' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Pose-Body 200 330 | Out-Null
        [Mouse]::Move(5, 5)
        Start-Sleep -Seconds 1
        $st = State
        $gx = [int]$st.x - 120; $gy = [int]$st.y - 160; $gw = 760; $gh = [int]$st.height + 320
        $frames = [Burst]::Run($gx, $gy, $gw, $gh, 1600, 200, [int]($st.x + $st.width / 2), [int]($st.y + $st.height / 2), 3, 5)
        $bad = Assert-Smooth ($frames | Where-Object { $_.Ms -ge 300 }) 'drag'
        $tiles = Save-Frames $frames (Join-Path $Out 'drag') 3 36
        Contact-Sheet $tiles 6 200 (Join-Path $Out 'drag-strip.png')
        Dispose-Frames $frames
        Start-Sleep -Seconds 2
        if ($bad.Count) { throw ($bad -join '; ') }
    }
    Step 'a flight moves her smoothly (60 fps burst)' {
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Pose-Body 470 330 | Out-Null
        [Mouse]::Move(5, 5)
        Start-Sleep -Seconds 1
        $deadline = (Get-Date).AddSeconds(15)   # the game's last line goes first (a white bubble moves the centroid)
        while ((Kv 'debug-comment').showing -eq 'true' -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 200 }
        # "showing=false" comes as the bubble starts its 150 ms fade: the first grab still had it (run 45963289158,
        # frame +27 ms: «ولا مرة مسكتني» over her, the centroid 63 px off). Its fade and the compositor's next frames go first.
        Start-Sleep -Milliseconds 500
        # Below the test window's white title bar (the centroid counts white pixels).
        $gx = [math]::Max(0, $Work.Left); $gy = $Work.Top + 40; $gw = $Work.Width; $gh = $Work.Height - 40
        $burst = [Burst]::Start($gx, $gy, $gw, $gh, 2500)
        Start-Sleep -Milliseconds 200
        # 0.25 (CI 46451730794): the sheet's zigzag (#26) is a polyline — its corners are its design, and a corner frame is
        # off the chord of its neighbours by design. Frame pacing is the same code for every flight: the figure eight
        # (#27, a smooth curve) shows it. Its start from rest is FlightPath.Ease.
        Send '{"type":"cmd","name":"motion","args":{"kind":"Wander","flight":"FigureEight"}}' | Out-Null
        $frames = $burst.Result
        $bad = Assert-Smooth $frames 'flight'
        $tiles = Save-Frames $frames (Join-Path $Out 'flight') 4 36
        Contact-Sheet $tiles 6 200 (Join-Path $Out 'flight-strip.png')
        Dispose-Frames $frames
        if ($bad.Count) { throw ($bad -join '; ') }
    }
    Stop-Engine
    if ($script:faceWin -and -not $script:faceWin.HasExited) { $script:faceWin.Kill() }
    [Mouse]::Move([int]($Work.Width / 2), [int]($Work.Height / 2))   # the next stage starts with the pointer where a fresh runner has it
}

# ---- 0.12: the settings app, and the engine applying settings live (plan 0.10c) ----
$script:SettingsFile = Join-Path $env:APPDATA 'Sahar\settings.json'
function Write-Settings([string]$json) {
    New-Item -ItemType Directory -Force -Path (Split-Path $script:SettingsFile) | Out-Null
    # Her processes read it at any moment (a reload makes the Mind read it, CI run 48643294696): a sharing violation is "not yet".
    for ($i = 1; ; $i++) {
        try { Set-Content -Path $script:SettingsFile -Value $json -Encoding UTF8 -ErrorAction Stop; return }
        catch [System.IO.IOException] { if ($i -ge 30) { throw }; Start-Sleep -Milliseconds 100 }
    }
}
function Settings-Json {
    # Read while the page may be writing it (two quick saves): a sharing violation is "not yet", and the wait goes on.
    if (-not (Test-Path $script:SettingsFile)) { return '' }
    try { Get-Content $script:SettingsFile -Raw -ErrorAction Stop } catch [System.IO.IOException] { '' } catch [System.Management.Automation.ItemNotFoundException] { '' }   # replaced under us (File.Replace)
}
function Reload-Settings([string]$extra = '') {
    $r = Send ('{"type":"cmd","name":"settings-reload"' + $extra + '}')
    if (-not $r.ok) { throw "settings-reload not ok: $($r.error)" }
    $h = @{}
    foreach ($pair in ($r.error -split ' ')) { $k, $v = $pair -split '=', 2; $h[$k] = $v }
    $h
}
function Kva([string]$cmd, [string]$argsJson) {
    $r = Send ('{"type":"cmd","name":"' + $cmd + '","args":' + $argsJson + '}')
    if (-not $r.ok) { throw "$cmd not ok: $($r.error)" }
    $h = @{}
    foreach ($pair in ($r.error -split ' ')) { $k, $v = $pair -split '=', 2; $h[$k] = $v }
    $h
}
function Hold-Hotkey([int]$vk) {
    # A helper process that registers Ctrl+Alt+<vk> for a minute (as the menu stage's step).
    $marker = Join-Path $env:TEMP "sahar-hotkey-holder-$vk.txt"
    Remove-Item $marker -ErrorAction SilentlyContinue
    $script = Join-Path $env:TEMP "sahar-hotkey-holder-$vk.ps1"
    Set-Content -Path $script -Encoding UTF8 -Value @"
Add-Type -TypeDefinition 'public static class HK { [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool RegisterHotKey(System.IntPtr h, int id, uint m, uint vk); }'
`$ok = [HK]::RegisterHotKey([System.IntPtr]::Zero, 7, 3, $vk)
Set-Content -Path '$marker' -Value `$ok
Start-Sleep -Seconds 60
"@
    $holder = Start-Process -FilePath 'pwsh' -PassThru -ArgumentList '-NoProfile', '-File', $script
    $deadline = (Get-Date).AddSeconds(20)
    $held = ''
    while (-not $held -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 200
        if (Test-Path $marker) { $held = "$(Get-Content $marker -Raw -ErrorAction SilentlyContinue)".Trim() }
    }
    if ($held -ne 'True') { $holder.Kill(); throw "the helper could not take the hotkey ($held)" }
    $holder
}

$script:SettingsExe = Join-Path (Split-Path $Exe) 'Sahar.Settings\Sahar.Settings.exe'
function SSend([string]$json) {
    $reply = & "$PSScriptRoot\pipe.ps1" -Line $json -Pipe 'sahar-settings' -TimeoutMs 20000
    Write-Host "    s-> $json`n    s<- $reply"
    if (-not $reply) { throw "no reply from the settings app to $json" }
    $reply | ConvertFrom-Json
}
function SKv([string]$cmd, [string]$argsJson = '{}') {
    $r = SSend ('{"type":"cmd","name":"' + $cmd + '","args":' + $argsJson + '}')
    if (-not $r.ok) { throw "settings $cmd not ok: $($r.error)" }
    $h = @{}
    foreach ($pair in ("$($r.error)" -split ' ')) { $k, $v = $pair -split '=', 2; if ($k) { $h[$k] = $v } }
    $h
}
function SOk([string]$cmd, [string]$argsJson = '{}') {
    $r = SSend ('{"type":"cmd","name":"' + $cmd + '","args":' + $argsJson + '}')
    if (-not $r.ok) { throw "settings $cmd not ok: $($r.error)" }
}
function Js([string]$code) {
    $b = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($code))
    $r = SKv 'eval' ('{"code64":"' + $b + '"}')
    $json = Text64 $r.result64
    if ($json -eq 'null' -or -not $json) { return $null }
    $json | ConvertFrom-Json
}
# 0.16: her surface host is Sahar.Settings.exe --surfaces too; only the settings app's own process counts here.
function Settings-Procs {
    $surfaceHost = @(Get-CimInstance Win32_Process -Filter "Name = 'Sahar.Settings.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.CommandLine -match '--surfaces' } | ForEach-Object { [int]$_.ProcessId })
    @(Get-Process -Name 'Sahar.Settings' -ErrorAction SilentlyContinue | Where-Object { $surfaceHost -notcontains $_.Id })
}
function Our-WebViews {
    @(Get-CimInstance Win32_Process -Filter "Name = 'msedgewebview2.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -match 'Sahar\\Settings\.WebView2' })
}
function Start-SettingsApp([string[]]$Extra = @()) {
    $script:settingsApp = Start-Process -FilePath $script:SettingsExe -ArgumentList (@('--test-mode', '--snapshot-dir', $Out) + $Extra) -PassThru
    $deadline = (Get-Date).AddSeconds(30)
    while (-not (Test-Path '\\.\pipe\sahar-settings') -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 100 }
    if (-not (Test-Path '\\.\pipe\sahar-settings')) { throw 'the settings pipe did not appear within 30 s' }
    $deadline = (Get-Date).AddSeconds(75)   # 0.14.1: a cold WebView2 start may take up to the app's own 60 s
    do { try { $st = SKv 'state'; if ($st.ready -eq 'true') { return $st } } catch { }; Start-Sleep -Milliseconds 250 } while ((Get-Date) -lt $deadline)
    throw 'the settings page was not ready within 75 s'
}
function SClick([string]$sel) {
    $r = SSend ('{"type":"cmd","name":"click","args":{"sel":' + ($sel | ConvertTo-Json) + '}}')
    if (-not $r.ok) { throw "no element $sel to click" }
}
function SNav([string]$page) {
    $r = SSend ('{"type":"cmd","name":"nav","args":{"page":"' + $page + '"}}')
    if (-not $r.ok) { throw "nav $page refused" }
    Start-Sleep -Milliseconds 400
}
function SKey([string]$key, [string]$mods = '') { SOk 'key' ('{"key":"' + $key + '","mods":"' + $mods + '"}') }
function SType([string]$sel, [string]$text) {
    $b = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($text))
    SOk 'type' ('{"sel":' + ($sel | ConvertTo-Json) + ',"text64":"' + $b + '"}')
}
function SText([string]$sel) { Js ("(document.querySelector(" + ($sel | ConvertTo-Json) + ")?.textContent ?? '')") }
function Wait-Until([scriptblock]$cond, [int]$ms, [string]$what) {
    $deadline = (Get-Date).AddMilliseconds($ms)
    do { if (& $cond) { return }; Start-Sleep -Milliseconds 150 } while ((Get-Date) -lt $deadline)
    throw "$what (not within $ms ms)"
}
function Wait-Settings([string]$pattern, [int]$ms, [string]$what) {
    Wait-Until { (Settings-Json) -match $pattern } $ms "settings.json: $what"
}
# A field of settings.json, parsed (the file escapes '+' and Arabic as \uXXXX).
function Setting([string]$name) { try { (Settings-Json | ConvertFrom-Json).$name } catch { $null } }
# The page as the owner sees it (app-*.png): WebView2's own picture; if it does not come, the window cut from the screen.
function SClear([string]$sel) {
    SOk 'eval' ('{"code64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("(() => { const e = document.querySelector(" + ($sel | ConvertTo-Json) + "); e.focus(); e.value = ''; e.dispatchEvent(new Event('input')); e.blur(); return true; })()")) + '"}')
}
function Capture([string]$name) {
    try { SOk 'capture' ('{"name":"' + $name + '"}'); return }
    catch { Write-Host "    capture through WebView2 failed ($_); cutting the window from the screen" }
    SOk 'front'
    Start-Sleep -Milliseconds 400
    $st = SKv 'state'
    $full = Screenshot "$name-screen.png"
    $src = [System.Drawing.Bitmap]::new($full)
    try {
        $x = [math]::Max(0, [int]$st.winX + 8); $y = [math]::Max(0, [int]$st.winY); $w = [math]::Min([int]$st.winW - 16, $src.Width - $x); $h = [math]::Min([int]$st.winH - 8, $src.Height - $y)
        $dst = $src.Clone([System.Drawing.Rectangle]::new($x, $y, $w, $h), $src.PixelFormat)
        $dst.Save((Join-Path $Out "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        $dst.Dispose()
    }
    finally { $src.Dispose() }
    Remove-Item $full -ErrorAction SilentlyContinue
}

function Stop-SettingsApp {
    if ($script:settingsApp -and -not $script:settingsApp.HasExited) {
        try { SOk 'close' } catch { }
        if (-not $script:settingsApp.WaitForExit(5000)) { $script:settingsApp.Kill() }
    }
    Settings-Procs | ForEach-Object { try { $_.Kill() } catch { } }
}

# 0.17.1: resizes a window (the settings app's smallest size: its own minimum wins).
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class Win017 {
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    public static bool Size(IntPtr h, int w, int hh) { return SetWindowPos(h, IntPtr.Zero, 0, 0, w, hh, 0x0002 | 0x0004 | 0x0010); }   // NOMOVE NOZORDER NOACTIVATE
}
"@

function Stage-Settings {
    $kept = Settings-Json
    Step 'she starts at her saved size' {
        Write-Settings '{ "helloDone": true, "size": "large" }'
        Start-Engine
        $dpi = [double](Info).dpi
        $w = (State).width
        Write-Host "    width $w at dpi $dpi"
        if ([math]::Abs($w - 120 * $dpi) -gt 2) { throw "width $w, want $(120 * $dpi)" }
    }
    Step 'a reload resizes her and she hops' {
        Pose-Body 700 400 | Out-Null
        Start-Sleep -Milliseconds 300
        $before = Body-Centre
        $hops = [int](Kv 'debug-soul').hops
        Write-Settings '{ "helloDone": true, "size": "small" }'
        $r = Reload-Settings
        if ($r.applied -notmatch 'size') { throw "applied: $($r.applied)" }
        $dpi = [double](Info).dpi
        $w = (State).width
        if ([math]::Abs($w - 48 * $dpi) -gt 2) { throw "width $w, want $(48 * $dpi)" }
        if ([int](Kv 'debug-soul').hops -le $hops) { throw 'she did not hop' }
        Start-Sleep -Milliseconds 1500
        $after = Body-Centre
        $moved = [math]::Sqrt([math]::Pow($after[0] - $before[0], 2) + [math]::Pow($after[1] - $before[1], 2))
        Write-Host "    body centre moved $moved px"
        if ($moved -ge 3) { throw "her body centre moved $moved px" }
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -notmatch 'settings: reloaded \(size\)') { throw 'the log does not name the group' }
    }
    Step 'a reload changes the menu' {
        Write-Settings '{ "helloDone": true, "size": "small", "menuItems": ["play"] }'
        $r = Reload-Settings
        if ($r.applied -ne 'menu') { throw "applied: $($r.applied)" }
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        $m = Wait-Menu 'true' 1000 'card open'
        if ((Ids $m) -ne 'play,settings') { throw "buttons: $(Ids $m)" }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Wait-Menu 'false' 1000 'card closed' | Out-Null
    }
    Step 'a taken shortcut keeps the old one' {
        $holder = Hold-Hotkey 0x4B
        try {
            $r = Kva 'shortcut-try' '{"value":"Ctrl+Alt+K"}'
            if ($r.ok -ne 'false') { throw "shortcut-try: ok=$($r.ok)" }
            if ((Text64 $r.reason64) -notmatch 'برنامج تاني') { throw "reason: $(Text64 $r.reason64)" }
            Start-Sleep -Milliseconds 400
            [System.Windows.Forms.SendKeys]::SendWait('^%s')
            Wait-Menu 'true' 2000 'card open by the old Ctrl+Alt+S' | Out-Null
            [System.Windows.Forms.SendKeys]::SendWait('^%s')
            Wait-Menu 'false' 1000 'card closed by the shortcut' | Out-Null
        }
        finally { if (-not $holder.HasExited) { $holder.Kill() } }
        $ok = Kva 'shortcut-try' '{"value":"Ctrl+Alt+K"}'
        if ($ok.ok -ne 'true') { throw 'a free Ctrl+Alt+K was refused' }
        $back = Kva 'shortcut-try' '{"value":"Ctrl+Alt+S"}'
        if ($back.ok -ne 'true') { throw 'Ctrl+Alt+S could not come back' }
    }
    Step 'clipboard-clear empties her history' {
        Set-Clipboard -Value 'salam sahar'
        $deadline = (Get-Date).AddSeconds(5)
        while ((Clip-Count) -lt 1 -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 200 }
        if ((Clip-Count) -lt 1) { throw 'nothing copied to clear' }
        $r = Kv 'clipboard-clear'
        if ($r.ok -ne 'true') { throw 'clipboard-clear' }
        if ((Clip-Count) -ne 0) { throw "count $(Clip-Count) after clearing" }
    }
    # ---- The app (Task 3): it opens, one window only, it closes completely, a broken WebView2 folder fails cleanly ----
    Step 'it opens' {
        if (-not (Test-Path $script:SettingsExe)) { throw "no settings app at $script:SettingsExe" }
        $st = Start-SettingsApp
        $dpi = [double]$st.dpi
        Write-Host "    client $($st.clientW)x$($st.clientH) at dpi $dpi, window $($st.winW)x$($st.winH)"
        if ([int]$st.clientW -lt 720 * $dpi -or [int]$st.clientH -lt 520 * $dpi) { throw "client $($st.clientW)x$($st.clientH) is under 720x520 DIP" }
        if ($st.blocked -ne '0') { throw "blocked=$($st.blocked)" }
        Start-Sleep -Milliseconds 800
        Screenshot 'settings-open.png' | Out-Null
    }
    Step 'one window only' {
        $second = Start-Process -FilePath $script:SettingsExe -ArgumentList '--test-mode' -PassThru
        if (-not $second.WaitForExit(3000)) { $second.Kill(); throw 'the second start did not exit within 3 s' }
        if ($second.ExitCode -ne 0) { throw "the second start exited with $($second.ExitCode)" }
        $n = (Settings-Procs).Count
        if ($n -ne 1) { throw "$n settings processes" }
    }
    # ---- سحورة and القائمة (Task 6): every control changes her ----
    Step 'every control on سحورة changes her' {
        SNav 'sahar'
        $dpi = [double](Info).dpi
        $hops = [int](Kv 'debug-soul').hops
        $before = SText '#preview-caption'
        SClick '#size-2'
        Wait-Settings '"size"\s*:\s*"large"' 3000 'size large'
        Wait-Until { [math]::Abs((State).width - 120 * $dpi) -le 2 } 1500 'her width is not 120 DIP'
        if ([int](Kv 'debug-soul').hops -le $hops) { throw 'she did not hop' }
        $after = SText '#preview-caption'
        if ($after -eq $before -or $after -ne 'هيك بتشوفني أحسن!') { throw "the preview caption is '$after'" }
        if ([int](Js "+(document.querySelector('#preview-stage svg')?.dataset.hops ?? 0)") -lt 1) { throw 'the preview did not hop' }
        SClick '#gender-1'
        Wait-Settings '"userGender"\s*:\s*"female"' 3000 'gender female'
        Wait-Until { (Js "document.getElementById('name')?.placeholder") -eq 'اكتبي اسمك' } 2000 'the name placeholder does not read «اكتبي اسمك»'
        SClick '#activity-0'
        Wait-Settings '"activity"\s*:\s*"calm"' 3000 'activity calm'
        if ((SText '#activity-line') -ne 'بضل جنبك هادية، وبتحرك قليل.') { throw "activity line: $(SText '#activity-line')" }
        foreach ($sw in @(@('#sw-comments', 'awarenessEnabled'), @('#sw-mood', 'autoMood'), @('#sw-play', 'playsAlone'), @('#sw-stars', 'innerStars'))) {
            SClick $sw[0]
            Wait-Settings ('"' + $sw[1] + '"\s*:\s*false') 3000 "$($sw[1]) off"
        }
        if ((Js "document.getElementById('weather-city-row').hidden") -ne $true) { throw 'the city row shows before the weather is on' }
        SClick '#sw-weather'
        Wait-Until { (Js "document.getElementById('weather-city-row').hidden") -eq $false } 2000 'weather on without a city did not reveal the city field'
        if ((Settings-Json) -match '"weatherEnabled"\s*:\s*true') { throw 'weather turned on without a city' }
        Start-Sleep -Milliseconds 600
        Capture 'app-sahar-light'
        Screenshot 'settings-sahar-light.png' | Out-Null
    }
    Step 'the menu page changes the card' {
        SNav 'menu'
        SClick '#item-play'
        Wait-Until { (Settings-Json) -match '"menuItems"' -and (Settings-Json) -notmatch '"play"' } 3000 'play is still in menuItems'
        Start-Sleep -Milliseconds 500
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        $m = Wait-Menu 'true' 1000 'card open'
        if ((Ids $m) -match '\bplay\b') { throw "the card still has play: $(Ids $m)" }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Wait-Menu 'false' 1000 'card closed' | Out-Null
        SClick '#menu-header-2'
        Wait-Settings '"menuHeader"\s*:\s*"none"' 3000 'header none'
        Send '{"type":"cmd","name":"timer","args":{"seconds":"300"}}' | Out-Null
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        $m = Wait-Menu 'true' 1000 'card open'
        if ($m.fact -ne 'none') { throw "fact: $($m.fact)" }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Wait-Menu 'false' 1000 'card closed' | Out-Null
        SClick '#menu-open-2'
        Wait-Settings '"menuOpen"\s*:\s*"both"' 3000 'opens with both'
        SClick '#menu-open-1'
        Wait-Settings '"menuOpen"\s*:\s*"right"' 3000 'opens with a right-click'
        SClick '#shortcut-change'
        SKey 'K' 'ctrl,alt'
        Wait-Until { (Setting 'menuShortcut') -eq 'Ctrl+Alt+K' } 3000 'settings.json: shortcut Ctrl+Alt+K'
        Wait-Until { (SText '#shortcut-value') -eq 'Ctrl+Alt+K' } 2000 'the kbd does not show Ctrl+Alt+K'
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -notmatch 'hotkey: Ctrl\+Alt\+K') { throw 'the engine did not take Ctrl+Alt+K' }
        SClick '#shortcut-change'
        SKey 'C' 'ctrl'
        Wait-Until { (SText '#shortcut-message') -eq 'هالاختصار بتستعمله البرامج كتير، اختار غيره.' } 2000 "the refusal is not shown ($(SText '#shortcut-message'))"
        if ((Setting 'menuShortcut') -ne 'Ctrl+Alt+K') { throw 'a refused shortcut changed the file' }
        Capture 'app-menu-light'
        Screenshot 'settings-menu-light.png' | Out-Null
        SClick '#shortcut-change'
        SKey 'S' 'ctrl,alt'
        Wait-Until { (Setting 'menuShortcut') -eq 'Ctrl+Alt+S' } 3000 'settings.json: shortcut back to Ctrl+Alt+S'
    }
    # ---- الصلاة، الاستماع، عام، الخصوصية (Task 7) ----
    # ---- Review fix pass (2026-11-13): the page reads her settings as they are now, not as they were drawn ----
    Step 'سحورة: the name can go back to how it was' {
        SNav 'sahar'
        SType '#name' 'Sami'
        SKey 'Tab'
        Wait-Until { (Setting 'userName') -eq 'Sami' } 3000 'the name was not saved'
        SClear '#name'
        Wait-Until { $null -eq (Setting 'userName') } 3000 'clearing the name back to how it was drawn was not saved'
    }
    Step 'prayer: city, method, Asr and reminder' {
        # She searches cities through the engine's geocoder: a stub that knows Aleppo.
        $script:sx = Join-Path $env:TEMP 'sahar-settings-stub'
        New-Item -ItemType Directory -Force -Path $script:sx | Out-Null
        '{"results":[{"name":"حلب","latitude":36.2,"longitude":37.16}]}' | Set-Content (Join-Path $script:sx 'geocode.json') -Encoding UTF8
        Stop-Engine
        Start-Engine @('--weather-stub', $script:sx)
        SNav 'prayer'
        SType '#prayer-city' 'حلب'
        SKey 'Enter'
        Wait-Settings '"prayerLatitude"\s*:\s*36\.2' 5000 'Aleppo saved'
        Wait-Until { [int](Js "document.querySelectorAll('#prayer-today .time-cell').length") -eq 5 } 3000 'the today card has no five cells'
        $cells = Js "[...document.querySelectorAll('#prayer-today .time-at')].map(e => e.textContent).join(' ')"
        Write-Host "    times: $cells"
        if ($cells -notmatch '^[0-9:\s]+$') { throw "times are not Western digits: $cells" }
        $next = SText '#prayer-next'
        if ($next -notmatch 'بعد\s*[0-9]+:[0-9]+') { throw "next: $next" }
        if ((SText '#prayer-today .row .label') -ne 'الصلاة الجاية') { throw 'no «الصلاة الجاية» row' }
        SOk 'eval' ('{"code64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("(() => { const s = document.getElementById('prayer-method'); s.value = 'muslimWorldLeague'; s.dispatchEvent(new Event('change')); return true; })()")) + '"}')
        Wait-Settings '"prayerMethod"\s*:\s*"muslimWorldLeague"' 3000 'method muslimWorldLeague'
        SClick '#prayer-asr-1'
        Wait-Settings '"prayerHanafiAsr"\s*:\s*true' 3000 'Hanafi Asr'
        SClick '#prayer-minutes-2'
        Wait-Settings '"prayerReminderMinutes"\s*:\s*15' 3000 'reminder 15 minutes'
        Capture 'app-prayer-light'
        SClick '#sw-remind'
        Wait-Settings '"prayerReminderOn"\s*:\s*false' 3000 'reminder off'
        if ((Js "document.getElementById('prayer-minutes-row').hidden") -ne $true) { throw 'the minutes row still shows' }
        SClick '#sw-remind'
        Wait-Settings '"prayerReminderOn"\s*:\s*true' 3000 'reminder back on'
        $p = Kv 'debug-prayer'
        if ($p.on -ne 'true') { throw 'the engine has no prayer times after the reload' }
    }
    Step 'سحورة: the weather goes off and on again once her city is known' {
        SNav 'sahar'
        if ((Js "document.getElementById('sw-weather').getAttribute('aria-checked')") -ne 'true') {
            SClick '#sw-weather'
            Wait-Until { (Js "document.getElementById('weather-city-row').hidden") -eq $false } 2000 'no city field'
            SType '#weather-city' 'حلب'
            SKey 'Enter'
            Wait-Until { (Setting 'weatherEnabled') -eq $true } 5000 'the found city did not turn the weather on'
        }
        SClick '#sw-weather'
        Wait-Until { (Setting 'weatherEnabled') -eq $false } 3000 'weather off'
        SClick '#sw-weather'
        Wait-Until { (Setting 'weatherEnabled') -eq $true } 3000 'weather on again (she knows the city now) was not saved'
        if ((Js "document.getElementById('weather-city-row').hidden") -ne $true) { throw 'the city field opened although she knows the city' }
    }
    Step 'listening: the reciter' {
        SNav 'listen'
        SClick '#reciter-ar-husary'
        Wait-Settings '"quranReciter"\s*:\s*"ar.husary"' 3000 'reciter ar.husary'
        if ((Js "document.getElementById('reciter-ar-husary').getAttribute('aria-checked')") -ne 'true') { throw 'the row is not checked' }
        Capture 'app-listen-light'
    }
    Step 'activities (0.13): her switches, lyrics, paused music, the weather city, Claude Code' {
        SNav 'activities'
        if ((Text64 (SKv 'state').h1_64) -ne 'النشاطات') { throw 'the page is not «النشاطات»' }
        SClick '#sw-actCopy'
        Wait-Settings '"actCopy"\s*:\s*false' 3000 'copy off'
        SClick '#sw-actCopy'
        Wait-Settings '"actCopy"\s*:\s*true' 3000 'copy back on'
        SClick '#sw-actScreenTime'
        Wait-Settings '"actScreenTime"\s*:\s*true' 3000 'screen time on'
        SClick '#sw-lyricsEnabled'
        Wait-Settings '"lyricsConsented"\s*:\s*true' 3000 'lyrics on (and consented)'
        SClick '#music-keep-1'
        Wait-Settings '"musicPausedKeep"\s*:\s*"hour"' 3000 'paused music kept an hour'
        $line = SText '#weather-city-line'
        Write-Host "    weather city line: $line"
        Wait-Until { (SText '#claude-link') -ne '' } 3000 'the Claude Code row'
        Write-Host "    claude: $(SText '#claude-link-label') / $(SText '#claude-link')"
        SClick '#sw-lyricsEnabled'
        Wait-Settings '"lyricsEnabled"\s*:\s*false' 3000 'lyrics off'
        SClick '#sw-actScreenTime'
        Wait-Settings '"actScreenTime"\s*:\s*false' 3000 'screen time off'
    }
    Step 'general: light, dark and English' {
        SNav 'general'
        Capture 'app-general-light'
        SClick '#appearance-2'
        Wait-Settings '"appearance"\s*:\s*"dark"' 3000 'appearance dark'
        Wait-Until { (SKv 'state').theme -eq 'dark' } 2000 'the page is not dark'
        Start-Sleep -Milliseconds 800
        $st = SKv 'state'
        $shot = Screenshot 'settings-general-dark.png'
        $px = Pixel $shot ([int]$st.winX + [int]([int]$st.winW * 0.6)) ([int]$st.winY + 12)
        $want = [System.Drawing.ColorTranslator]::FromHtml('#18161C')
        Write-Host "    caption pixel $($px.R),$($px.G),$($px.B)"
        if ([math]::Abs($px.R - $want.R) -gt 6 -or [math]::Abs($px.G - $want.G) -gt 6 -or [math]::Abs($px.B - $want.B) -gt 6) { throw "the caption is not #18161C" }
        Capture 'app-general-dark'
        SClick '#appearance-0'
        Wait-Settings '"appearance"\s*:\s*"system"' 3000 'appearance back to Windows'
        SClick '#language-2'
        Wait-Settings '"language"\s*:\s*"english"' 3000 'English'
        Wait-Until { (SKv 'state').dir -eq 'ltr' } 2000 'the page is not left-to-right'
        if ([double](Js "document.querySelector('.nav').getBoundingClientRect().left") -gt 5) { throw 'the sidebar is not on the left' }
        if ((Text64 (SKv 'state').h1_64) -ne 'General') { throw 'the title is not English' }
        Start-Sleep -Milliseconds 500
        Screenshot 'settings-en.png' | Out-Null
        Capture 'app-general-en'
        SClick '#language-0'
        Wait-Settings '"language"\s*:\s*"auto"' 3000 'language back to Auto'
        Wait-Until { (SKv 'state').dir -eq 'rtl' } 2000 'the page is not right-to-left again'
    }
    # ---- 0.25: «عنك» his birthday; bug 23 one card width; bug 21 truthful lines ----
    Step '0.25: «عنك» birthday (day and month), saved as MM-DD; cleared with —' {
        SNav 'you'
        Wait-Until { (SText '#birthday-label') -ne '' } 3000 'the birthday row'
        SOk 'eval' ('{"code64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("(() => { const d = document.querySelector('#birthday-day'); d.value = '7'; d.dispatchEvent(new Event('change')); const m = document.querySelector('#birthday-month'); m.value = '4'; m.dispatchEvent(new Event('change')); document.querySelector('#birthday').scrollIntoView({ block: 'center' }); return true; })()")) + '"}')
        Wait-Settings '"userBirthday"\s*:\s*"04-07"' 3000 'birthday 04-07'
        Start-Sleep -Milliseconds 400
        Capture 'app-you-birthday'
        SOk 'eval' ('{"code64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("(() => { const d = document.querySelector('#birthday-day'); d.value = ''; d.dispatchEvent(new Event('change')); const m = document.querySelector('#birthday-month'); m.value = ''; m.dispatchEvent(new Event('change')); return true; })()")) + '"}')
        Wait-Settings '"userBirthday"\s*:\s*null' 3000 'birthday cleared'
    }
    Step '0.25 bug 23: «عام»''s card is as wide as a scrolling page''s' {
        SNav 'general'
        Start-Sleep -Milliseconds 300
        $w1 = [double](Js "document.querySelector('#page .group').getBoundingClientRect().width")
        SNav 'privacy'
        Start-Sleep -Milliseconds 300
        $w2 = [double](Js "document.querySelector('#page .group').getBoundingClientRect().width")
        $scrolls = Js "(() => { const m = document.querySelector('.main'); return m.scrollHeight > m.clientHeight; })()"
        Write-Host "    general card $w1 px, privacy card $w2 px (privacy scrolls: $scrolls)"
        if ([math]::Abs($w1 - $w2) -gt 1) { throw "card widths differ: $w1 vs $w2" }
        Capture 'app-general-width'
    }
    Step '0.25 bug 21: «الخصوصية» says what goes online, only when it does' {
        SNav 'privacy'
        $local = SText '#page .sub'
        Write-Host "    privacy line (nothing online): $local"
        if ($local -ne 'كل شي بيضل على جهازك.') { throw "privacy line: $local" }
        Stop-SettingsApp
        $before = Settings-Json
        Write-Settings '{ "helloDone": true, "mindOnlineKeys": ["groq", "openrouter"], "mindOnlineConsent": true, "eyesOnlineModel": "google/gemini-2.5-flash" }'
        Start-SettingsApp | Out-Null
        SNav 'privacy'
        $net = SText '#page .sub'
        Write-Host "    privacy line (online parts): $net"
        foreach ($w in @('العقل أونلاين', 'الصوت والسمع من Groq', 'الرؤية أونلاين')) { if (-not $net.Contains($w)) { throw "privacy line lacks $w" } }
        Capture 'app-privacy-online'
        SNav 'brain'
        Capture 'app-brain-online'
        Stop-SettingsApp
        if ($before) { Write-Settings $before } else { Write-Settings '{ "helloDone": true }' }
        Start-SettingsApp | Out-Null
    }
    # ---- The full settings stage (Task 8; spec §8): the tour, keyboard, two writers, without her, the unreadable file ----
    Step 'the tour: every page, light and dark' {
        Stop-SettingsApp
        Write-Settings '{ "helloDone": true, "prayerCity": "حلب", "prayerLatitude": 36.2, "prayerLongitude": 37.16 }'
        Reload-Settings | Out-Null
        Start-SettingsApp | Out-Null
        [Mouse]::Move([int]$Work.Right - 2, [int]$Work.Bottom - 2)   # no hover in the owner's pictures
        $titles = [ordered]@{ sahar = 'سحورة'; menu = 'القائمة'; brain = 'عقلي'; persona = 'شخصية سحر'; heart = 'قلبها'; journal = 'دفتري'; skills = 'مهاراتي'; online = 'العقل أونلاين'; tools = 'الأدوات'; jobs = 'شغلي'; hq = 'المقر'; models = 'النماذج'; you = 'شو فهمت عنك'; freedom = 'استقلاليتي'; today = 'شو عملت اليوم'; approvals = 'الصندوق'; prayer = 'الصلاة'; listen = 'الاستماع'; activities = 'النشاطات'; general = 'عام'; privacy = 'الخصوصية'; claude = 'باب Claude'; about = 'عن سحر' }
        $order = @(Js "[...document.querySelectorAll('.nav-item, .nav-about')].map(e => e.dataset.page).join(',')") -split ','
        if (($order -join ',') -ne ($titles.Keys -join ',')) { throw "sidebar order: $($order -join ',')" }
        foreach ($theme in 'light', 'dark') {
            SOk 'emulate' ('{"theme":"' + $theme + '"}')
            Wait-Until { (SKv 'state').theme -eq $theme } 3000 "the page is not $theme"
            foreach ($page in $titles.Keys) {
                SNav $page
                Start-Sleep -Milliseconds 700
                $st = SKv 'state'
                if ((Text64 $st.h1_64) -ne $titles[$page]) { throw "$page h1: $(Text64 $st.h1_64)" }
                if ($st.blocked -ne '0') { throw "blocked=$($st.blocked) on $page" }
                Capture "app-$page-$theme"
                SOk 'snapshot' ('{"name":"' + $page + '-' + $theme + '"}')
                Screenshot "settings-$page-$theme.png" | Out-Null
            }
        }
        SOk 'emulate' '{"theme":""}'
        SOk 'emulate' '{"reducedMotion":"true"}'
        SNav 'sahar'
        Start-Sleep -Milliseconds 300
        $a = Js "document.getElementById('float').getAttribute('transform') + '|' + document.getElementById('squash').getAttribute('transform')"
        Start-Sleep -Seconds 1
        $b = Js "document.getElementById('float').getAttribute('transform') + '|' + document.getElementById('squash').getAttribute('transform')"
        if ($a -ne $b) { throw "the preview moves under reduced motion: $a / $b" }
        SOk 'emulate' '{"reducedMotion":"false"}'
        Write-Host "    page visibility: $((SKv 'state').visible); reduced: $(Js "matchMedia('(prefers-reduced-motion: reduce)').matches")"
        Start-Sleep -Milliseconds 300
        $a = Js "document.getElementById('float').getAttribute('transform')"
        Start-Sleep -Milliseconds 700
        if ($a -eq (Js "document.getElementById('float').getAttribute('transform')")) { throw 'the preview does not float' }
    }
    # 0.17.1 (owner: «التصميم كتير متداخل»): «العقل أونلاين» set up, light and dark, then at the smallest window — the
    # blocks apart, one header per provider, ids left-to-right, «مخصّص» folded, nothing wider than the page, and the
    # sidebar fitting the window's own height (one scroll area: the page's).
    Step '«العقل أونلاين» set up: spaced, one header per provider, nothing overflows' {
        $kept017 = Settings-Json
        Write-Settings '{ "helloDone": true, "mindOnlineConsent": true, "mindOnlineKeys": ["groq"], "mindOpenRouterModel": "google/gemma-4-31b-it:free" }'
        SOk 'eval' ('{"code64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('window.sahar.reload(); true')) + '"}')
        Start-Sleep -Milliseconds 500
        SNav 'online'
        Wait-Until { (Js "document.querySelectorAll('.on-row').length") -eq 3 } 5000 'the three providers are not on the page'
        $layout = "(() => { const m = document.querySelector('.main'), n = document.querySelector('.nav'), p = document.getElementById('page').getBoundingClientRect();" +
            " const wide = [...document.querySelectorAll('#page *')].filter((e) => { const r = e.getBoundingClientRect(); return r.width && (r.left < p.left - 1 || r.right > p.right + 1); }).map((e) => e.id || e.className).slice(0, 5);" +
            " const heads = [...document.querySelectorAll('.on-row')].map((r) => { const h = r.querySelector('.on-head').getBoundingClientRect(); const b = r.querySelector('.on-move').getBoundingClientRect(); return Math.abs((h.top + h.bottom) / 2 - (b.top + b.bottom) / 2) < 2; });" +
            " return JSON.stringify({ mainX: m.scrollWidth - m.clientWidth, docX: document.documentElement.scrollWidth - document.documentElement.clientWidth, navX: n.scrollHeight - n.clientHeight, wide, heads," +
            " dirs: ['on-model-groq', 'on-model-openrouter', 'on-url-custom'].map((id) => getComputedStyle(document.getElementById(id)).direction).join(',') + ',' + document.getElementById('on-key-groq').dir," +   # the empty key field reads its Arabic placeholder right-to-left
            " folded: document.getElementById('on-custom-body').hidden," +
            " gap: Math.round(document.getElementById('on-localonly').getBoundingClientRect().top - document.querySelector('.on-status').getBoundingClientRect().bottom) }); })()"
        foreach ($theme in 'light', 'dark') {
            SOk 'emulate' ('{"theme":"' + $theme + '"}')
            Wait-Until { (SKv 'state').theme -eq $theme } 3000 "the page is not $theme"
            Wait-Until { (Js "document.querySelectorAll('.on-row').length") -eq 3 } 5000 'the providers are not on the page after a re-render'
            Start-Sleep -Milliseconds 400
            $l = (Js $layout) | ConvertFrom-Json
            Write-Host "    $theme`: mainX=$($l.mainX) docX=$($l.docX) navX=$($l.navX) dirs=$($l.dirs) folded=$($l.folded) gap=$($l.gap) heads=$($l.heads -join ',') wide=$($l.wide -join ',')"
            if ($l.mainX -gt 0 -or $l.docX -gt 0 -or @($l.wide).Count) { throw "something is wider than the page: $($l.wide -join ', ')" }
            if ($l.navX -gt 0) { throw "the sidebar scrolls at the window's own size ($($l.navX) px too tall)" }
            if ($l.dirs -ne 'ltr,ltr,ltr,ltr') { throw "model ids / keys are not left-to-right: $($l.dirs)" }
            if (-not $l.folded) { throw '«مزوّد مخصّص (متقدّم)» is not folded' }
            if ($l.gap -lt 8) { throw "the status card and «محلي فقط» touch (gap $($l.gap) px)" }
            if (@($l.heads) -contains $false) { throw 'up/down are not on their provider''s header line' }
            Capture "app-online-providers-$theme"
        }
        SOk 'emulate' '{"theme":"light"}'
        SClick '#on-custom-toggle'
        Wait-Until { (Js "document.getElementById('on-custom-body').hidden") -eq $false } 2000 'the custom provider did not unfold'
        SOk 'eval' ('{"code64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("document.getElementById('on-row-custom').scrollIntoView({ block: 'center' }); true")) + '"}')
        Start-Sleep -Milliseconds 300
        Capture 'app-online-custom-light'
        # The smallest window (720×520 DIP): the page still fits its width.
        $hwnd = $script:settingsApp.MainWindowHandle
        [Win017]::Size($hwnd, 200, 200) | Out-Null   # the window's own minimum wins
        Start-Sleep -Milliseconds 700
        $st = SKv 'state'
        Write-Host "    smallest: client $($st.clientW)x$($st.clientH) at dpi $($st.dpi)"
        $l = (Js $layout) | ConvertFrom-Json
        Write-Host "    smallest: mainX=$($l.mainX) docX=$($l.docX) navX=$($l.navX) wide=$($l.wide -join ',')"
        if ($l.mainX -gt 0 -or $l.docX -gt 0 -or @($l.wide).Count) { throw "at the smallest window something is wider than the page: $($l.wide -join ', ')" }
        Capture 'app-online-min-light'
        $dpi = [double]$st.dpi
        [Win017]::Size($hwnd, [int](960 * $dpi), [int](680 * $dpi)) | Out-Null
        Start-Sleep -Milliseconds 500
        SOk 'emulate' '{"theme":""}'
        if ($kept017) { Write-Settings $kept017 }
        SOk 'eval' ('{"code64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('window.sahar.reload(); true')) + '"}')
        Start-Sleep -Milliseconds 500
    }
    # 2أ «المقر»: the living island. This machine has no graphics chip, so test mode lets the browser draw by software: slowly, and the
    # island may give up on its own after ten bad seconds (its rule: the still picture). What it drew is read where it tells it, in settings.log.
    Step '«المقر»: the island draws, not one picture while the window is hidden, and the still picture has the same buttons' {
        function Hq-Mode { Js "document.getElementById('hq')?.dataset.mode ?? ''" }
        function Hq-Pictures {   # the pictures of this visit so far: the page is asked for its numbers, as when the window closes
            SOk 'eval' ('{"code64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('window.sahar.flush().then(() => true)')) + '"}')
            Start-Sleep -Milliseconds 300
            $told = @(Select-String -Path (Join-Path $env:LOCALAPPDATA 'Sahar\settings.log') -Pattern 'hq: pictures=(\d+) p95=\d+ ms pieces=\d+ triangles=\d+ end=(left|slow|lost)$')
            if (-not $told) { return 0 }
            Write-Host "    $($told[-1].Matches[0].Value)"
            [int]$told[-1].Matches[0].Groups[1].Value
        }
        SOk 'emulate' '{"reducedMotion":"false"}'
        SNav 'hq'
        Wait-Until { (Hq-Mode) -eq 'live' } 90000 'the island never drew'
        if ((Hq-Pictures) -lt 1) { throw 'the island says it lives but told no pictures' }
        $hwnd = $script:settingsApp.MainWindowHandle
        [Shell]::ShowWindow($hwnd, 6) | Out-Null   # SW_MINIMIZE
        try {
            Wait-Until { (SKv 'state').visible -eq 'hidden' } 5000 'a minimised window still says it is visible'
            $before = Hq-Pictures
            Start-Sleep -Seconds 4
            $after = Hq-Pictures
            if ($after -ne $before) { throw "it drew $($after - $before) pictures while the window was hidden" }
        }
        finally { [Shell]::ShowWindow($hwnd, 9) | Out-Null }   # SW_RESTORE
        Wait-Until { (SKv 'state').visible -eq 'visible' } 5000 'the window did not come back'
        Wait-Until { (Hq-Mode) -eq 'still' -or (Hq-Pictures) -gt $after } 30000 'it did not go on when the window came back'
        Write-Host "    after it came back: $(Hq-Mode)"
        Capture 'app-hq-live'
        SOk 'emulate' '{"reducedMotion":"true"}'
        Wait-Until { (Hq-Mode) -eq 'still' } 5000 '«حركة أقل» did not bring the still picture'
        Wait-Until { (Js "document.querySelector('.hq-still')?.naturalWidth ?? 0") -gt 0 } 5000 'there is no still picture'
        Wait-Until { [int](Js "document.querySelectorAll('#hq-list [id^=hq-who-]').length") -eq 7 } 10000 'the still picture is without its seven buttons'
        SClick '#hq-who-2'
        if ((Js "document.getElementById('hq-who-2').getAttribute('aria-expanded')") -ne 'true') { throw 'a press on a name opens nothing' }
        if ((SKv 'state').blocked -ne '0') { throw "blocked=$((SKv 'state').blocked): the island asked for something outside" }
        Capture 'app-hq-still'
        SNav 'sahar'
        SOk 'emulate' '{"reducedMotion":"false"}'
    }
    Step 'keyboard reach' {
        SNav 'sahar'
        SOk 'eval' ('{"code64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("document.activeElement?.blur(); true")) + '"}')
        $seen = @()
        $navCount = [int](Js "document.querySelectorAll('.nav-item, .nav-about').length")   # 2هـ-1: follows the sidebar (23 now); +3 as it was (20 entries, 23 Tabs)
        foreach ($i in 1..($navCount + 3)) {   # 0.14: four more sidebar entries (her brain's pages) before the page's controls; 0.17: «العقل أونلاين»; 0.22: «قلبي»; 0.26: «دفتري»; 0.28: «مهاراتي»; 0.31: «استقلاليتي»
            SKey 'Tab'
            $f = Text64 (SKv 'state').focus64
            if ($f -eq 'body' -or -not $f) { throw "Tab $i reached the body" }
            if ($seen -contains $f) { throw "Tab $i came back to $f" }
            $seen += $f
        }
        Write-Host "    tab order: $($seen -join ' → ')"
        if ($seen[0] -ne 'nav-sahar') { throw "the first stop is $($seen[0])" }
        if (-not ($seen -contains 'name') -or -not ($seen -contains 'size-1')) { throw 'Tab does not reach the page controls' }
        Screenshot 'settings-focus-ring.png' | Out-Null
        SOk 'focus' '{"sel":"#size-1"}'
        SKey 'ArrowLeft'
        Wait-Settings '"size"\s*:\s*"large"' 3000 'the arrow did not move the size (RTL: left is the next one)'
        if ((Text64 (SKv 'state').focus64) -ne 'size-2') { throw 'the focus did not follow the choice' }
        SKey 'ArrowRight'
        Wait-Settings '"size"\s*:\s*"medium"' 3000 'the arrow back'
        SOk 'focus' '{"sel":"#sw-stars"}'
        SKey 'Space'
        Wait-Settings '"innerStars"\s*:\s*false' 3000 'Space did not flip the switch'
        SKey 'Space'
        Wait-Settings '"innerStars"\s*:\s*true' 3000 'Space did not flip it back'
    }
    Step 'two writers' {
        $r = Kva 'set-activity' '{"level":"Lively"}'
        SClick '#size-0'
        Wait-Settings '"size"\s*:\s*"small"' 3000 'the page saved the size'
        $j = Settings-Json
        if ($j -notmatch '"activity"\s*:\s*"lively"') { throw "the engine's activity was lost: $j" }
        # The page asks again when the window comes to the front (WM_ACTIVATE → {"type":"focus"}): the same reload here.
        SOk 'eval' ('{"code64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("window.sahar.reload().then(() => true)")) + '"}')
        Wait-Until { (Js "String(window.sahar.settings().activity)") -match '^lively$' } 3000 'the page does not show the engine''s newer activity'
        SClick '#size-1'
        Wait-Settings '"size"\s*:\s*"medium"' 3000 'size back to medium'
        if ((Settings-Json) -notmatch '"activity"\s*:\s*"lively"') { throw 'the engine''s activity was lost on the second save' }
    }
    Step 'her own save applies what the other program saved' {
        $dpi = [double](Info).dpi
        $j = Settings-Json | ConvertFrom-Json
        $j.size = 'Large'
        Set-Content -Path $script:SettingsFile -Value ($j | ConvertTo-Json -Depth 5) -Encoding UTF8   # no reload: as if the app's reload never came
        Kva 'set-activity' '{"level":"Calm"}' | Out-Null
        Wait-Until { [math]::Abs((State).width - 120 * $dpi) -le 2 } 2000 "her save took the file's size without applying it (width $((State).width))"
        Kva 'set-activity' '{"level":"Medium"}' | Out-Null
        $j = Settings-Json | ConvertFrom-Json
        $j.size = 'Medium'
        Set-Content -Path $script:SettingsFile -Value ($j | ConvertTo-Json -Depth 5) -Encoding UTF8
        Reload-Settings | Out-Null
    }
    Step 'settings without her' {
        Stop-Engine
        Wait-Until { -not (Test-Path '\\.\pipe\sahar') } 5000 'the engine pipe is still there'
        SClick '#sw-mood'
        Wait-Settings '"autoMood"\s*:\s*false' 3000 'a switch saved without her'
        SNav 'prayer'
        SType '#prayer-city' 'دمشق'
        SKey 'Enter'
        Wait-Until { (SText '#prayer-city-line') -eq 'شغّلني أول لدوّر عالمدينة.' } 3000 "the city search does not say she is off ($(SText '#prayer-city-line'))"
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\settings.log') -Raw
        if ($log -match 'دمشق') { throw 'settings.log has the typed city' }
        Start-Engine
        SNav 'sahar'
        SClick '#sw-mood'
        Wait-Settings '"autoMood"\s*:\s*true' 3000 'the switch back'
    }
    Step 'change size → the engine size changes over the pipe' {
        SNav 'sahar'
        $dpi = [double](Info).dpi
        SClick '#size-2'
        Wait-Until { [math]::Abs((State).width - 120 * $dpi) -le 2 } 1500 'her width is not 120 DIP'
        SClick '#size-1'
        Wait-Until { [math]::Abs((State).width - 80 * $dpi) -le 2 } 1500 'her width is not 80 DIP'
    }
    Step 'an unreadable settings file: نبلّش من جديد' {
        Stop-SettingsApp
        Set-Content -Path $script:SettingsFile -Value '{ not json' -NoNewline
        $notes = Join-Path $env:APPDATA 'Sahar\notes.json'
        $keptNotes = if (Test-Path $notes) { Get-Content $notes -Raw } else { $null }
        Set-Content -Path $notes -Value '["keep me"]' -Encoding UTF8
        $st = Start-SettingsApp
        Wait-Until { (SKv 'state').broken -eq 'true' } 3000 'the page does not know the file is unreadable'
        if ((SText '#reset-note .label') -ne 'ما عم اقدر اقرا ملف إعداداتي.') { throw "note: $(SText '#reset-note .label')" }
        if ((SText '#reset-start') -ne 'نبلّش من جديد') { throw "button: $(SText '#reset-start')" }
        SNav 'general'
        if (-not (Js "!!document.getElementById('reset-note')")) { throw 'the note is not above every page' }
        SClick '#appearance-2'
        Start-Sleep -Milliseconds 500
        if ((Get-Content $script:SettingsFile -Raw) -ne '{ not json') { throw 'a change was written over the unreadable file' }
        Capture 'app-reset-light'
        SClick '#reset-start'
        Wait-Until { (SText '#reset-note .label') -eq 'أكيد؟' } 2000 'no «أكيد؟»'
        if ((SText '#reset-yes') -ne 'نبلّش من جديد' -or (SText '#reset-no') -ne 'لا') { throw 'the buttons are not [نبلّش من جديد] [لا]' }
        Capture 'app-reset-confirm-light'
        SClick '#reset-no'
        Wait-Until { (SText '#reset-note .label') -eq 'ما عم اقدر اقرا ملف إعداداتي.' } 2000 '«لا» did not go back'
        # Held by another program at that moment: the reset fails calmly, and nothing is lost.
        $hold = [System.IO.File]::Open($script:SettingsFile, 'Open', 'Read', 'None')
        try {
            SClick '#reset-start'
            SOk 'eval' ('{"code64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("window.sahar.reload().then(() => true)")) + '"}')
            Wait-Until { [bool](Js "!!document.getElementById('reset-yes')") } 3000 'the window coming back closed the open «أكيد؟»'
            SClick '#reset-yes'
            Wait-Until { (SText '#reset-note .label') -eq 'ما قدرت ابلّش من جديد هلق.' } 12000 "a failed reset says nothing ($(SText '#reset-note .label'))"
        }
        finally { $hold.Dispose() }
        if ((Get-Content $script:SettingsFile -Raw) -ne '{ not json') { throw 'a failed reset changed the file' }
        SClick '#reset-start'
        SClick '#reset-yes'
        Wait-Until { (SText '#reset-note .label') -eq 'رجعت متل أول.' } 5000 'no «رجعت متل أول.»'
        if ((Get-Content ($script:SettingsFile + '.bad') -Raw) -ne '{ not json') { throw 'the unreadable file was not kept aside as .bad' }
        if ($null -eq (Settings-Json | ConvertFrom-Json)) { throw 'settings.json is not readable after the reset' }
        if ((Setting 'helloDone') -ne $false) { throw 'HelloDone did not reset' }
        if ((Get-Content $notes -Raw) -notmatch 'keep me') { throw 'the notes went' }
        Wait-Until { (Kv 'debug-bubble').open -eq 'true' } 5000 'she did not ask your name again'
        $title = Text64 (Kv 'debug-bubble').title64
        if ($title -notmatch 'شو بدك ناديك') { throw "her bubble: $title" }
        if ($null -ne $keptNotes) { Set-Content -Path $notes -Value $keptNotes -NoNewline } else { Remove-Item $notes -ErrorAction SilentlyContinue }
        Stop-SettingsApp
        Start-SettingsApp | Out-Null
    }
    Step 'privacy: clear and erase' {
        SNav 'privacy'
        Capture 'app-privacy-light'
        Set-Clipboard -Value 'sahar settings test'
        Wait-Until { (Clip-Count) -ge 1 } 5000 'nothing copied'
        SClick '#clip-ask'
        if ((SText '#clip .label') -ne 'أكيد؟') { throw 'no «أكيد؟»' }
        SClick '#clip-yes'
        Wait-Until { (Clip-Count) -eq 0 } 3000 'the clipboard history is not empty'
        Wait-Until { (SText '#clip-status') -eq 'مسحته. الحافظة فاضية هلق.' } 2000 'no «مسحته»'
        SNav 'sahar'
        SClick '#gender-1'
        Wait-Until { (Setting 'userGender') -match '^female$' } 3000 'gender female before the erase'
        SNav 'privacy'
        $old = (Get-Process -Name 'Sahar.Engine').Id
        SClick '#erase-ask'
        if ((SText '#erase .desc') -notmatch 'رح انسى كل شي') { throw 'the erase question is missing' }
        SOk 'eval' ('{"code64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("window.sahar.reload().then(() => true)")) + '"}')
        Wait-Until { [bool](Js "!!document.getElementById('erase-yes')") } 3000 'the window coming back closed the open «أكيد؟»'
        # A file in use stays: the page says so, and her next start finishes it.
        $lockedPath = Join-Path $env:APPDATA 'Sahar\in-use.txt'
        Set-Content -Path $lockedPath -Value 'x'
        $hold = [System.IO.File]::Open($lockedPath, 'Open', 'Read', 'None')
        try {
            SClick '#erase-yes'
            Wait-Until { -not (Get-Process -Id $old -ErrorAction SilentlyContinue) } 15000 'the engine did not quit'
            Wait-Until { $p = @(Get-Process -Name 'Sahar.Engine' -ErrorAction SilentlyContinue); $p.Count -eq 1 -and $p[0].Id -ne $old -and (Test-Path '\\.\pipe\sahar') } 15000 'the engine was not started again'
            $json = Settings-Json
            if ($json -match '"userGender"\s*:\s*"female"' -or $json -match '"prayerLatitude"') { throw "settings survived the erase: $json" }
            Wait-Until { (SText '#erase-status') -match 'in-use\.txt' } 15000 "the page does not say what is left ($(SText '#erase-status'))"
            if (-not (Test-Path (Join-Path $env:APPDATA 'Sahar\erase-pending'))) { throw 'no pending marker for what is left' }
        }
        finally { $hold.Dispose() }
        if (-not (Test-Path (Join-Path $env:APPDATA 'Sahar\data-version'))) { throw 'the clean-start marker went too' }
        $script:engine = Get-Process -Name 'Sahar.Engine' | Select-Object -First 1
        Stop-Engine
        Start-Engine
        Wait-Until { -not (Test-Path $lockedPath) -and -not (Test-Path (Join-Path $env:APPDATA 'Sahar\erase-pending')) } 5000 'her next start did not finish the erase'
        # The page shows her as she is now: nothing about you.
        SNav 'sahar'
        if ((Js "document.getElementById('gender-1').getAttribute('aria-checked')") -ne 'false' -or (Js "document.getElementById('gender-2').getAttribute('aria-checked')") -ne 'true') { throw 'the page still shows the erased settings' }
    }
    Step 'hidden pages stay hidden' {
        foreach ($page in @('sounds')) {   # 0.21: «باب Claude» is shown
            $r = SSend ('{"type":"cmd","name":"nav","args":{"page":"' + $page + '"}}')
            if ($r.ok) { throw "the hidden page '$page' opened" }
        }
        # 2هـ-1: «شغلي» is always in the sidebar and opens (the security department needs no Hermes; its research parts follow caps.hermes, the jarvis stage proves both)
        if ((Js "!!document.getElementById('nav-jobs')") -ne 'true') { throw '«شغلي» is not in the sidebar' }
        $r = SSend '{"type":"cmd","name":"nav","args":{"page":"jobs"}}'
        if (-not $r.ok) { throw '«شغلي» did not open' }
        $n = [int](Js "document.querySelectorAll('.nav-item, .nav-about').length")
        if ($n -ne 23) { throw "the sidebar has $n entries" }   # 0.13: «النشاطات»; 0.14: her brain's four; 0.16: «شخصية سحر»; 0.17: «العقل أونلاين»; 0.19: «الأدوات»; 0.21: «باب Claude»; 0.22: «قلبي»; 0.26: «دفتري»; 0.31: «استقلاليتي»; 2ب: «الصندوق»; 2هـ-1: «شغلي» always; 2أ: «المقر» (23 = SettingsBridge.Pages)
        if ((Text64 (SKv 'state').title64) -ne 'إعدادات سَحَر') { throw 'window title' }
        SNav 'about'
        if ((Text64 (SKv 'state').h1_64) -ne 'عن سحر') { throw 'the last page is not «عن سحر»' }
        Capture 'app-about-light'
    }
    Step 'zoom works (Ctrl + wheel, Ctrl ±)' {
        if ((SKv 'state').zoomControl -ne 'true') { throw 'zoom is switched off' }
    }
    Step 'it closes completely' {
        SNav 'sahar'
        $app = Get-Process -Id $script:settingsApp.Id
        $views = Our-WebViews
        $mb = ($app.WorkingSet64 + (($views | ForEach-Object { (Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue).WorkingSet64 }) | Measure-Object -Sum).Sum) / 1MB
        Write-Host ("    settings RAM while open: {0:0} MB ({1} WebView2 processes)" -f $mb, $views.Count)
        if ($views.Count -lt 1) { throw 'no WebView2 process of ours found while open' }
        SType '#name' 'Lina'   # and close at once: the name typed a moment ago is still saved
        SOk 'close'
        if (-not $script:settingsApp.WaitForExit(5000)) { throw 'the app did not exit within 5 s' }
        if ($script:settingsApp.ExitCode -ne 0) { throw "exit code $($script:settingsApp.ExitCode)" }
        if ((Setting 'userName') -ne 'Lina') { throw 'the name typed just before closing was lost' }
        $deadline = (Get-Date).AddSeconds(10)
        while ((Our-WebViews).Count -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 250 }
        if ((Our-WebViews).Count) { throw "$((Our-WebViews).Count) WebView2 processes of ours left" }
        Write-Host '    settings RAM after close: 0 MB'
    }
    Step 'a broken WebView2 folder fails cleanly' {
        $file = Join-Path $env:TEMP 'sahar-not-a-folder.txt'
        Set-Content -Path $file -Value 'x'
        $p = Start-Process -FilePath $script:SettingsExe -ArgumentList '--test-mode', '--webview-data', $file -PassThru
        if (-not $p.WaitForExit(10000)) { $p.Kill(); throw 'it did not exit within 10 s' }
        if ($p.ExitCode -ne 2) { throw "exit code $($p.ExitCode), want 2" }
        if (Get-Process -Name 'WerFault' -ErrorAction SilentlyContinue) { throw 'a crash dialog appeared' }
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\settings.log') -Raw
        if ($log -notmatch 'webview2: failed \(runtime present') { throw 'settings.log does not say WebView2 failed with the runtime present' }
    }
    Stop-SettingsApp
    Stop-Engine
    Get-Process -Name 'Sahar.Engine' -ErrorAction SilentlyContinue | ForEach-Object { try { $_.Kill() } catch { } }
    $slog = Join-Path $env:LOCALAPPDATA 'Sahar\settings.log'
    if (Test-Path $slog) { Copy-Item $slog (Join-Path $Out 'settings.log') -Force }
    if ($kept) { Set-Content -Path $script:SettingsFile -Value $kept -Encoding UTF8 -NoNewline } else { Remove-Item $script:SettingsFile -ErrorAction SilentlyContinue }
}

# ---- 0.15 T7 «ابعت سجلّي» and T8 «اسمح بتصويرها» ----

$script:Desktop = [Environment]::GetFolderPath('DesktopDirectory')
function Diag-Zips { @(Get-ChildItem -Path $script:Desktop -Filter 'sahar-log-*.zip' -ErrorAction SilentlyContinue) }
function Zip-Texts([string]$path) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($path)
    try {
        $h = [ordered]@{}
        foreach ($e in $zip.Entries) { $r = [IO.StreamReader]::new($e.Open(), [Text.Encoding]::UTF8); try { $h[$e.FullName] = $r.ReadToEnd() } finally { $r.Dispose() } }
        $h
    }
    finally { $zip.Dispose() }
}
function Capture-State { Kv 'debug-capture' }
# How much of her body's square differs between two screenshots (0..1): she is drawn in one and not the other.
function Body-Diff([string]$a, [string]$b, $st) {
    $x0 = [int]$st.x; $y0 = [int]$st.y; $w = [int]$st.width; $h = [int]$st.height
    $ba = [System.Drawing.Bitmap]::new($a); $bb = [System.Drawing.Bitmap]::new($b)
    try {
        $n = 0; $d = 0
        for ($y = $y0; $y -lt $y0 + $h; $y += 3) {
            for ($x = $x0; $x -lt $x0 + $w; $x += 3) {
                $p = $ba.GetPixel($x, $y); $q = $bb.GetPixel($x, $y); $n++
                if ([math]::Abs($p.R - $q.R) + [math]::Abs($p.G - $q.G) + [math]::Abs($p.B - $q.B) -gt 60) { $d++ }
            }
        }
        $d / [math]::Max(1, $n)
    }
    finally { $ba.Dispose(); $bb.Dispose() }
}

function Stage-Diag {
    $kept = Settings-Json
    Diag-Zips | Remove-Item -ErrorAction SilentlyContinue
    Write-Settings '{ "helloDone": true, "userName": "Lina", "weatherCity": "Aleppo", "prayerCity": "Aleppo", "prayerLatitude": 36.2, "prayerLongitude": 37.16 }'
    Step 'her windows are left out of screen capture by default' {
        # Without --capturable: as on his PC.
        $script:engine = Start-Process -FilePath $Exe -ArgumentList '--test-mode' -PassThru
        Wait-Pipe 5
        $st = Pose-Body 700 400
        Start-Sleep -Milliseconds 800
        $c = Capture-State
        Write-Host "    capture: $($c.allowed) windows=$($c.windows) hidden=$($c.hidden) wanting=$($c.wanting) registered=$($c.registered)"
        if ($c.allowed -ne 'false') { throw 'capture allowed by default' }
        if ([int]$c.hidden -lt 3) { throw "only $($c.hidden) of her windows are hidden from capture (overlay, spare, input at least)" }
        if ($c.hidden -ne $c.wanting) { throw "$($c.hidden) of $($c.wanting) windows hidden" }
        # 0.34.1 bug 1: a catcher (menu, game) asking at all froze every WinUI 3 popup on the PC (File Explorer's menus).
        if ($c.catchers -ne '0') { throw "$($c.catchers) catcher windows asked to be left out of capture" }
        $script:hiddenShot = Screenshot 'capture-hidden.png'
        $script:bodyAt = $st
    }
    Step '«اسمح بتصويرها» on the privacy page: every window shows, live' {
        Start-SettingsApp | Out-Null
        SNav 'privacy'
        if ((Js "document.getElementById('sw-capture')?.getAttribute('aria-checked')") -ne 'false') { throw 'the switch is not there, or not off' }
        SClick '#sw-capture'
        Wait-Settings '"allowCapture"\s*:\s*true' 5000 'allowCapture saved'
        Wait-Until { $c = Capture-State; $c.allowed -eq 'true' -and $c.hidden -eq '0' } 5000 'her windows did not all come back to capture'
        Start-Sleep -Milliseconds 500
        $shot = Screenshot 'capture-allowed.png'
        $d = Body-Diff $script:hiddenShot $shot $script:bodyAt
        Write-Host ("    her body's square differs in {0:P0} of its pixels" -f $d)
        if ($d -lt 0.15) { throw ("allowed: she is not in the screenshot (only {0:P0} of her square changed)" -f $d) }
        Capture 'app-privacy-capture'
    }
    Step 'a window opened while allowed shows too' {
        # 0.16: the note card lives in the surface host (its own process): it follows his choice too.
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 3000 'the menu card' | Out-Null
        Press 'note'
        Wait-Until { (Kv 'debug-bubble').open -eq 'true' } 3000 'the note card did not open'
        $s = Wait-Surface 'panel'
        $c = Capture-State
        Write-Host "    with the note card open: hidden=$($c.hidden) wanting=$($c.wanting) card excluded=$($s.panel.excluded)"
        if ($s.panel.excluded) { throw 'the note card opened while allowed is hidden from capture' }
        if ($c.hidden -ne '0') { throw "windows opened while allowed are hidden ($($c.hidden))" }
    }
    Step 'the tray item hides her again, and says so' {
        Send '{"type":"cmd","name":"tray-pick","args":{"item":"capture"}}' | Out-Null
        $c = Capture-State
        Write-Host "    capture: $($c.allowed) hidden=$($c.hidden) wanting=$($c.wanting)"
        # Every window, the ones opened while he allowed it too (the card's chat field).
        if ($c.allowed -ne 'false' -or [int]$c.hidden -lt 3 -or $c.hidden -ne $c.wanting) { throw "the tray did not hide her (allowed=$($c.allowed) hidden=$($c.hidden) of $($c.wanting))" }
        if ((Text64 $c.said64) -ne 'تمام، ما عاد بطلع بالتصوير.') { throw "her line: $(Text64 $c.said64)" }
        Wait-Until { (Surface).panel.excluded } 3000 'the open note card did not follow the tray (still capturable)'
        Close-Panel
        Wait-Settings '"allowCapture"\s*:\s*false' 3000 'allowCapture off saved'
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -notmatch 'capture: hidden from the tray') { throw 'engine.log does not say the tray hid her' }
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Wait-Menu 'true' 3000 'the menu card' | Out-Null
        $c = Capture-State
        if ($c.hidden -ne $c.wanting) { throw "with the card open: $($c.hidden) of $($c.wanting) hidden" }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        # The window coming back asks the host again: the page shows what the tray did.
        SOk 'eval' ('{"code64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("window.sahar.reload().then(() => true)")) + '"}')
        SNav 'privacy'
        if ((Js "document.getElementById('sw-capture').getAttribute('aria-checked')") -ne 'false') { throw 'the page still shows capture allowed' }
    }
    Step '«ابعت سجلّي» from the tray: a zip on the Desktop, nothing about him in it' {
        # Lines that must never leave: his name, the Windows account, a path, a quoted title.
        $user = $env:USERNAME
        Add-Content -Path (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Encoding utf8 -Value "2026-11-20 10:00:00.000 test: Lina $user at C:\Users\$user\Documents\secret.txt title ""Inbox - Lina"""
        Send '{"type":"cmd","name":"tray-pick","args":{"item":"send-log"}}' | Out-Null
        $zips = Diag-Zips
        if ($zips.Count -ne 1) { throw "$($zips.Count) zips on the Desktop" }
        $said = Text64 (Capture-State).said64
        if ($said -ne "حطّيتلك سجلّي عالديسكتوب: $($zips[0].Name)") { throw "her line: $said" }
        $t = Zip-Texts $zips[0].FullName
        Write-Host "    entries: $($t.Keys -join ', ')"
        foreach ($n in 'about.txt', 'engine.log', 'settings.json', 'perf.txt') { if (-not $t.Contains($n)) { throw "no $n in the zip" } }
        if ($t['perf.txt'] -notmatch 'ui stalls: samples=\d+' -or $t['perf.txt'] -notmatch 'engine threads: \d+') { throw "perf.txt: $($t['perf.txt'])" }   # 0.17.2
        $all = ($t.Values -join "`n")
        foreach ($bad in 'Lina', 'Aleppo', 'secret.txt', 'Inbox', 'C:\Users') { if ($all.Contains($bad)) { throw "the zip holds '$bad'" } }
        if ($t['settings.json'] -match '36\.2|37\.16') { throw 'settings.json holds his place' }
        if ($user.Length -ge 2 -and $all -match [regex]::Escape($user)) { throw 'the zip holds the Windows account name' }
        if ($t['settings.json'] -notmatch '"userName": "<set>"') { throw "settings.json: $($t['settings.json'])" }
        if ($t['about.txt'] -notmatch 'sahar: \d+\.\d+' -or $t['about.txt'] -notmatch 'made by: engine' -or $t['about.txt'] -notmatch 'her brain') { throw "about.txt: $($t['about.txt'])" }
        if ($t['engine.log'] -notmatch 'test: <name> <name> at <path> title "…"') { throw 'the planted line was not scrubbed as expected' }
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -notmatch 'diag: bundle on the desktop' -or $log -notmatch 'diag: explorer not opened \(test mode\)') { throw 'engine.log does not say what it did' }
        Copy-Item $zips[0].FullName (Join-Path $Out 'diag-sample.zip')
    }
    Step '«ابعت سجلّي» on «عن سحر»: she makes it, and without her the app does' {
        SNav 'about'
        if (-not (Js "!!document.getElementById('send-log')")) { throw 'no «ابعت سجلّي» button' }
        SClick '#send-log'
        Wait-Until { (SText '#send-log-status') -match 'حطّيتلك سجلّي عالديسكتوب: sahar-log-[\d-]+\.zip' } 8000 "the page does not say where ($(SText '#send-log-status'))"
        if ((Diag-Zips).Count -ne 2) { throw "$((Diag-Zips).Count) zips after the page's" }
        Capture 'app-about-sendlog'
        Stop-Engine
        Wait-Until { -not (Test-Path '\\.\pipe\sahar') } 5000 'she did not quit'
        SClick '#send-log'
        Wait-Until { (Diag-Zips).Count -eq 3 } 8000 'the app did not make the zip without her'
        $newest = Diag-Zips | Sort-Object LastWriteTime | Select-Object -Last 1
        $t = Zip-Texts $newest.FullName
        if ($t['about.txt'] -notmatch 'made by: settings') { throw "about.txt: $($t['about.txt'])" }
        if (($t.Values -join "`n").Contains('Lina')) { throw 'the app''s zip holds his name' }
        $slog = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\settings.log') -Raw
        if ($slog -notmatch 'diag: making the bundle \(she is not running\)') { throw 'settings.log does not say the app made it' }
        if ($slog -match [regex]::Escape($script:Desktop)) { throw 'settings.log holds the Desktop path' }
    }
    Stop-SettingsApp
    Stop-Engine
    Get-Process -Name 'Sahar.Engine' -ErrorAction SilentlyContinue | ForEach-Object { try { $_.Kill() } catch { } }
    Diag-Zips | Remove-Item -ErrorAction SilentlyContinue
    $slog = Join-Path $env:LOCALAPPDATA 'Sahar\settings.log'
    if (Test-Path $slog) { Copy-Item $slog (Join-Path $Out 'settings-diag.log') -Force }
    if ($kept) { Set-Content -Path $script:SettingsFile -Value $kept -Encoding UTF8 -NoNewline } else { Remove-Item $script:SettingsFile -ErrorAction SilentlyContinue }
}

# ---- 0.13 live activities: her tag, its cards, the knock, Claude Code's hooks (spec 2026-11-13) ----

function Acts { Kv 'debug-activities' }
function Act([string]$cmd, [string]$argsJson = '{}') { Kva $cmd $argsJson }
function Rect4([string]$v) { $a = $v -split ',' | ForEach-Object { [int]$_ }; @{ x = $a[0]; y = $a[1]; w = $a[2]; h = $a[3] } }
function Crop-Rect([string]$path, [int]$x, [int]$y, [int]$w, [int]$h, [string]$to) {
    $src = [System.Drawing.Bitmap]::new($path)
    try {
        $x = [math]::Max(0, $x); $y = [math]::Max(0, $y)
        $w = [math]::Min($w, $src.Width - $x); $h = [math]::Min($h, $src.Height - $y)
        $dst = $src.Clone([System.Drawing.Rectangle]::new($x, $y, $w, $h), $src.PixelFormat)
        $dst.Save($to, [System.Drawing.Imaging.ImageFormat]::Png)
        $dst.Dispose()
    }
    finally { $src.Dispose() }
}
function Run-Hook([string]$json) {
    # Claude Code runs "Sahar.Engine.exe hook" (exec form) with the hook's JSON on stdin.
    $psi = [System.Diagnostics.ProcessStartInfo]::new($Exe, 'hook')
    $psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.UseShellExecute = $false
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $p = [System.Diagnostics.Process]::Start($psi)
    $p.StandardInput.Write($json); $p.StandardInput.Close()
    $out = $p.StandardOutput.ReadToEnd()
    if (-not $p.WaitForExit(5000)) { $p.Kill(); throw 'the hook did not exit within 5 s' }
    @{ code = $p.ExitCode; out = $out; ms = $sw.ElapsedMilliseconds }
}
function Hook-Json([string]$ev, [string]$extra = '') {
    '{"session_id":"s1","cwd":"C:\\Users\\runner\\code\\SENTINELPROJECT","hook_event_name":"' + $ev + '"' + $extra + '}'
}

function Stage-Activities {
    $kinds = @('music', 'musicPaused', 'weather', 'weatherAlert', 'claude', 'claudeAsk', 'claudeDone', 'shelf', 'shot', 'copy', 'volume',
        'battery', 'charging', 'camera', 'away', 'time')
    foreach ($theme in @('light', 'dark')) {
        Step "every tag and card ($theme)" {
            Stop-Engine
            Write-Settings ('{ "helloDone": true, "actScreenTime": true, "appearance": "' + $theme + '" }')   # screen time is off by default
            $script:actWin = Start-TestWindow "scene-$theme"
            Start-Engine
            Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
            Pose-Body ([int]($Work.Width * 0.62)) ([int]($Work.Height * 0.22)) | Out-Null
            [Mouse]::Move(5, 5)
            Start-Sleep -Milliseconds 400
            # 0.14.1 (owner): resting things never hang a tag — their cards still open (by id, as the menu and her tools do).
            $resting = @{ weather = 'weather'; time = 'screentime'; shelf = 'shelf'; musicPaused = 'music' }
            foreach ($k in $kinds) {
                Act 'activity-clear' | Out-Null
                $a = Act 'activity-sim' ('{"kind":"' + $k + '"}')
                Start-Sleep -Milliseconds 500
                $a = Acts
                if ($resting.ContainsKey($k)) {
                    if ($a.tagShown -ne 'false' -or $a.front -ne 'none') { throw "${k}: a resting thing hangs a tag ($($a.front))" }
                    Act 'activity-card' ('{"id":"' + $resting[$k] + '"}') | Out-Null
                    Start-Sleep -Milliseconds 600
                    $a = Acts
                    if ($a.cardOpen -ne 'true') { throw "${k}: its card did not open by id" }
                    $c = Rect4 $a.card
                    $shot = Screenshot "act-$k-card-$theme.png"
                    Crop-Rect $shot ($c.x - 24) ($c.y - 24) ($c.w + 48) ($c.h + 56) (Join-Path $Out "app-$k-card-$theme.png")
                    Act 'activity-card-close' | Out-Null
                    continue
                }
                if ($a.tagShown -ne 'true') { throw "${k}: no tag ($($a.front))" }
                $st = State
                $t = Rect4 $a.tag
                if ($t.y -lt $st.y) { throw "${k}: the tag is above her ($($t.y) < $($st.y))" }
                if ($t.x -lt $Work.Left -or $t.x + $t.w -gt $Work.Right -or $t.y + $t.h -gt $Work.Bottom) { throw "${k}: the tag $($a.tag) leaves the work area" }
                $shot = Screenshot "act-$k-$theme.png"
                $bx = [int]$st.x - 40; $by = [int]$st.y - 30
                Crop-Rect $shot ([math]::Min($bx, $t.x - 30)) $by ([math]::Max($st.x + $st.width + 40, $t.x + $t.w + 30) - [math]::Min($bx, $t.x - 30)) ($t.y + $t.h + 34 - $by) (Join-Path $Out "app-$k-tag-$theme.png")
                $a = Act 'activity-card'
                Start-Sleep -Milliseconds 600
                $a = Acts
                if ($a.cardOpen -ne 'true' -or $a.cardShown -ne 'true') { throw "${k}: the card did not open ($($a.cardOpen)/$($a.cardShown))" }
                if ($a.tagShown -ne 'false') { throw "${k}: the tag stays while its card is open" }
                $c = Rect4 $a.card
                $shot = Screenshot "act-$k-card-$theme.png"
                Crop-Rect $shot ($c.x - 24) ($c.y - 24) ($c.w + 48) ($c.h + 56) (Join-Path $Out "app-$k-card-$theme.png")
                Assert-NoCover "$k card ($theme)"
                Act 'activity-card-close' | Out-Null
            }
            Act 'activity-clear' | Out-Null
            Stop-Process -Id $script:actWin.Id -ErrorAction SilentlyContinue
        }
    }
    Step 'the knock: a small tag from the top edge for 4 s, never the whole monitor' {
        Act 'activity-knock' '{"kind":"claudeAsk"}' | Out-Null
        Start-Sleep -Milliseconds 600
        $a = Acts
        if ($a.knock -ne 'true') { throw 'no knock' }
        $r = Rect4 $a.knockRect
        $m = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
        if ($r.y -ne $m.Top -or $r.h -ge $m.Height / 4 -or $r.w -ge $m.Width / 2) { throw "knock rect $($a.knockRect)" }
        $shot = Screenshot 'act-knock.png'
        Crop-Rect $shot ($r.x - 20) 0 ($r.w + 40) ($r.h + 20) (Join-Path $Out 'app-knock-dark.png')
        Assert-NoCover 'knock'
        Start-Sleep -Milliseconds 4300
        if ((Acts).knock -ne 'false') { throw 'the knock stayed past 4 s' }
    }
    Step 'one at a time: rank, beads (three, then a knot), the wheel' {
        Stop-Engine
        Write-Settings '{ "helloDone": true }'
        Start-Engine
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Pose-Body ([int]($Work.Width * 0.5)) ([int]($Work.Height * 0.3)) | Out-Null
        foreach ($k in @('music', 'claude', 'shelf', 'camera', 'weather')) { Act 'activity-sim' ('{"kind":"' + $k + '"}') | Out-Null }
        $a = Acts
        if ($a.front -ne 'ClaudeWorking') { throw "front $($a.front) (Claude working outranks music)" }
        if ($a.beads -ne 'Music,CameraMic' -or $a.knot -ne 'false') { throw "beads $($a.beads) knot $($a.knot) (0.14.1: the shelf and the weather never hang)" }
        Act 'activity-sim' '{"kind":"copy"}' | Out-Null
        Act 'activity-sim' '{"kind":"battery"}' | Out-Null
        $a = Acts
        if ($a.front -ne 'BatteryLow' -or $a.knot -ne 'true') { throw "with five: front $($a.front) knot $($a.knot)" }
        Act 'activity-wheel' '{"steps":"1"}' | Out-Null
        if ((Acts).front -ne 'Copy') { throw "the wheel did not move to the next one ($((Acts).front))" }
        Act 'activity-bead' '{"index":"1"}' | Out-Null
        $a = Acts
        Write-Host "    after a bead click: front $($a.front)"
        Act 'activity-sim' '{"kind":"shot","moment":"true"}' | Out-Null
        if ((Acts).front -ne 'Screenshot') { throw 'a moment did not take the front' }
        Start-Sleep -Milliseconds 6600
        if ((Acts).front -ne $a.front) { throw "after the moment the pick did not come back ($((Acts).front) vs $($a.front))" }
        $shot = Screenshot 'act-beads.png'
        $t = Rect4 (Acts).tag; $st = State
        Crop-Rect $shot ($t.x - 60) ($st.y - 30) ($t.w + 120) ($t.y + $t.h + 40 - $st.y) (Join-Path $Out 'app-beads-tag-light.png')
    }
    Step 'the tag hides while the menu is open and comes back' {
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Start-Sleep -Milliseconds 400
        if ((Acts).tagShown -ne 'false') { throw 'the tag shows over the menu' }
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        Start-Sleep -Milliseconds 400
        if ((Acts).tagShown -ne 'true') { throw 'the tag did not come back' }
    }
    Step 'she flies with her tag: it follows, inside the overlay, and the overlay never covers a monitor' {
        $before = (Acts).tag
        Pose-Body ([int]($Work.Width * 0.25)) ([int]($Work.Height * 0.4)) | Out-Null
        Start-Sleep -Milliseconds 300
        $a = Acts; $o = Overlay; $t = Rect4 $a.tag
        if ($a.tag -eq $before) { throw 'the tag did not move with her' }
        if ($t.x -lt [int]$o.x -or $t.y -lt [int]$o.y -or $t.x + $t.w -gt [int]$o.x + [int]$o.w -or $t.y + $t.h -gt [int]$o.y + [int]$o.h) { throw "the tag $($a.tag) is outside the overlay $($o.x),$($o.y) $($o.w)x$($o.h)" }
        Pose-Body ([int]($Work.Width * 0.5)) ([int]($Work.Bottom - 90)) | Out-Null
        Start-Sleep -Milliseconds 300
        $a = Acts
        if ($a.side -eq 'Below') { throw 'near the taskbar the tag still hangs below her' }
        Assert-NoCover 'tag at her side'
        Act 'activity-clear' | Out-Null
    }
    Step 'Claude Code: the hook runs silently, the tag follows the session, the ask comes first' {
        $r = Run-Hook (Hook-Json 'PreToolUse' ',"tool_name":"Edit","tool_input":{"file_path":"C:\\x\\SENTINELFILE.cs"}')
        if ($r.code -ne 0 -or $r.out -ne '') { throw "hook exit $($r.code), stdout '$($r.out)'" }
        Write-Host "    hook took $($r.ms) ms"
        Start-Sleep -Milliseconds 300
        $a = Acts
        if ($a.front -ne 'ClaudeWorking' -or $a.claudeSessions -ne '1') { throw "after PreToolUse: front $($a.front), sessions $($a.claudeSessions)" }
        $r = Run-Hook (Hook-Json 'PermissionRequest' ',"tool_name":"Bash","tool_input":{"command":"echo SENTINELCMD"}')
        if ($r.code -ne 0 -or $r.out -ne '') { throw "the permission hook printed '$($r.out)' (notify only: it must never answer)" }
        Start-Sleep -Milliseconds 300
        if ((Acts).front -ne 'ClaudeAsk') { throw "asking is not first ($((Acts).front))" }
        Start-Sleep -Milliseconds 2200   # a tool hook within 2 s of the ask is that same tool, landing late (review #3)
        Run-Hook (Hook-Json 'PostToolUse' ',"tool_name":"Bash","tool_input":{"command":"x"},"tool_response":{"stdout":"' + ('y' * 200000) + '"}') | Out-Null
        Start-Sleep -Milliseconds 300
        if ((Acts).front -ne 'ClaudeWorking') { throw "the ask did not end when Claude went on ($((Acts).front))" }
        Run-Hook (Hook-Json 'Stop') | Out-Null
        Start-Sleep -Milliseconds 300
        if ((Acts).front -ne 'ClaudeDone') { throw "no done moment ($((Acts).front))" }
        $g = Run-Hook 'this is not json'
        if ($g.code -ne 0 -or $g.out -ne '') { throw 'garbage made the hook speak' }
    }
    Step 'the shelf: shrink a big picture and zip it, next to the original (review #7, #8)' {
        $dir = Join-Path $env:TEMP 'sahar-shelf'
        Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        $png = Join-Path $dir 'big.png'
        $bmp = [System.Drawing.Bitmap]::new(3000, 2000); $g = [System.Drawing.Graphics]::FromImage($bmp); $g.Clear([System.Drawing.Color]::SteelBlue); $g.Dispose()
        $bmp.Save($png, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
        Act 'activity-clear' | Out-Null
        Act 'shelf-add' ('{"path64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($png)) + '"}') | Out-Null
        Act 'activity-card' '{"id":"shelf"}' | Out-Null
        Start-Sleep -Milliseconds 500
        Act 'activity-card-press' '{"id":"act-shrink"}' | Out-Null
        Wait-Until { [int](Kv 'debug-shelf').shrunk -ge 1 } 8000 'the shrunk copy' | Out-Null
        $small = Get-ChildItem $dir -Filter '*.jpg' | Select-Object -First 1
        if (-not $small) { throw 'no jpg next to the original' }
        $img = [System.Drawing.Image]::FromFile($small.FullName); $w = $img.Width; $h = $img.Height; $img.Dispose()
        if ($w -ne 1920 -or $h -ne 1280) { throw "shrunk to ${w}x$h" }
        Act 'activity-card' '{"id":"shelf"}' | Out-Null
        Start-Sleep -Milliseconds 500
        Act 'activity-card-press' '{"id":"act-zip"}' | Out-Null
        Wait-Until { [int](Kv 'debug-shelf').zipped -ge 1 } 8000 'the zip' | Out-Null
        if (-not (Test-Path (Join-Path $dir 'big.zip')) -or (Get-ChildItem $dir -Filter '*.part')) { throw "zip: $((Get-ChildItem $dir).Name -join ',')" }
        Act 'activity-card' '{"id":"shelf"}' | Out-Null
        Start-Sleep -Milliseconds 400
        Act 'activity-card-press' '{"id":"shelf-clear"}' | Out-Null   # the shelf is kept on disk: empty it for the next steps
        Act 'activity-clear' | Out-Null
    }
    Step 'privacy: no title, path, command or project name in engine.log' {
        Act 'activity-sim' '{"kind":"music"}' | Out-Null
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        foreach ($s in @('SENTINELFILE', 'SENTINELCMD', 'SENTINELPROJECT', 'نسّم')) { if ($log -match $s) { throw "engine.log holds '$s'" } }
    }
    Step 'her expressions: the music sway, the halo from the cover, the leaf like an umbrella' {
        $scene = Start-TestWindow 'scene-light'
        Wait-NoSpeech   # her bubble from the hooks above goes first
        $e = Kva 'activity-expr' '{"music":"true","cover":"#E07A3A","rain":"true"}'
        if ($e.sway -ne 'music' -or $e.droop -ne '14' -or $e.halo -eq 'mood') { throw "sway $($e.sway) droop $($e.droop) halo $($e.halo)" }
        Start-Sleep -Milliseconds 900
        $st = State
        $shot = Screenshot 'act-expressions.png'
        Crop-Rect $shot ([int]$st.x - 60) ([int]$st.y - 70) ([int]$st.width + 120) ([int]$st.height + 110) (Join-Path $Out 'app-expressions-light.png')
        Stop-Process -Id $scene.Id -ErrorAction SilentlyContinue
        $e = Kva 'activity-expr' '{}'
        if ($e.sway -ne 'soft' -or $e.droop -ne '0' -or $e.halo -ne 'mood') { throw 'the expressions did not end' }
    }
    Step 'weather falls back to the prayer place (owner ruling 4): its alerts and the day on her tag' {
        Stop-Engine
        $wx = Join-Path $env:TEMP 'sahar-act-weather'
        Remove-Item $wx -Recurse -Force -ErrorAction SilentlyContinue
        New-Item -ItemType Directory -Force -Path $wx | Out-Null
        '{"current":{"temperature_2m":24,"weather_code":0},"hourly":{"temperature_2m":[24,25,26],"weather_code":[0,0,1],"precipitation_probability":[0,0,10],"wind_gusts_10m":[20,65,70]},"daily":{"temperature_2m_max":[26],"temperature_2m_min":[12]}}' | Set-Content (Join-Path $wx 'forecast.json')
        '{"hourly":{"european_aqi":[30]}}' | Set-Content (Join-Path $wx 'air.json')
        Write-Settings '{ "helloDone": true, "weatherEnabled": true, "prayerCity": "SENTINELCITY", "prayerLatitude": 33.51, "prayerLongitude": 36.29 }'
        Start-Engine @('--weather-stub', $wx)
        Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
        Pose-Body ([int]($Work.Width * 0.5)) ([int]($Work.Height * 0.3)) | Out-Null
        Wait-Until { (Acts).front -eq 'WeatherAlert' } 5000 'the wind alert' | Out-Null
        $c = Send '{"type":"cmd","name":"debug-comment"}'
        Write-Host "    bubble: $([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String(((($c.error -split ' ') | Where-Object { $_ -like 'text64=*' }) -replace 'text64=',''))))"
        Start-Sleep -Milliseconds 6500
        if ((Acts).front -ne 'none') { throw "after the alert she still carries $((Acts).front) (0.14.1: the weather of the day never hangs)" }
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -match 'SENTINELCITY') { throw 'engine.log holds the city' }
    }
    Stop-Engine
    Step 'the hook with no engine: exit 0, nothing printed, quickly' {
        $r = Run-Hook (Hook-Json 'Stop')
        if ($r.code -ne 0 -or $r.out -ne '' -or $r.ms -gt 3000) { throw "exit $($r.code) out '$($r.out)' in $($r.ms) ms" }
    }
    Step 'the timer tag keeps counting after a full collection (audit 2026-12-12: it froze at 4:55)' {
        Stop-Engine
        Write-Settings '{ "helloDone": true }'
        Start-Engine
        Act 'activity-clear' | Out-Null
        Send '{"type":"cmd","name":"timer","args":{"seconds":"600"}}' | Out-Null
        Wait-Until { (Acts).frontId -eq 'timer' } 3000 'no timer tag'
        Kv 'debug-gc' | Out-Null; Kv 'debug-gc' | Out-Null
        $before = [int](Acts).drawn
        Start-Sleep -Milliseconds 3500
        $after = [int](Acts).drawn
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Press 'timer'; Press 'timer-cancel'
        if ($after -lt $before + 2) { throw "the tag stopped after a collection: drawn $before -> $after in 3.5 s" }
    }
    # The next stages start from no settings (a weather city or a prayer place here would change their menus).
    Remove-Item $script:SettingsFile -ErrorAction SilentlyContinue
    $sheet = @(Get-ChildItem $Out -Filter 'app-*-tag-light.png' | Select-Object -First 16 | ForEach-Object FullName)
    if ($sheet.Count) { Contact-Sheet $sheet 4 240 (Join-Path $Out 'activities-tags.png') }
}

# 0.14 her brain: one stage, three streams, each in its own file (SEAM): mind-runtime.ps1 (A: the runtime with a tiny
# pinned model, unload, models, download, bench), mind-memory.ps1 (B), mind-autonomy.ps1 (C).
. (Join-Path $PSScriptRoot 'mind-runtime.ps1')
. (Join-Path $PSScriptRoot 'mind-memory.ps1')
. (Join-Path $PSScriptRoot 'mind-autonomy.ps1')
. (Join-Path $PSScriptRoot 'mind-online.ps1')   # 0.17: the online brain against a fake provider on 127.0.0.1
. (Join-Path $PSScriptRoot 'mind-tools.ps1')   # 0.19: her tools against a fake MCP program and fake services on 127.0.0.1
. (Join-Path $PSScriptRoot 'mind-link.ps1')   # 0.21: «باب Claude» — Sahar.Link.exe started by an MCP client, as Claude would
. (Join-Path $PSScriptRoot 'mind-eval.ps1')   # 0.14.1: opt-in, mind-eval.yml only
. (Join-Path $PSScriptRoot 'door.ps1')   # the first scene: a visit inside her, and the way back
. (Join-Path $PSScriptRoot 'look.ps1')   # 0.16: the new surfaces, light and dark
. (Join-Path $PSScriptRoot 'voice.ps1')   # 0.23 Mark I-a: her ear, her voice, her hands (a WAV in place of the mic, fake Groq)
. (Join-Path $PSScriptRoot 'eyes.ps1')    # 0.24 Mark I-b: her eyes (the fake brain answers pictures, fake OpenRouter vision)
. (Join-Path $PSScriptRoot 'journal.ps1')   # 0.26 «دفتري»: her diary by her local brain, the page, offline said plainly
. (Join-Path $PSScriptRoot 'jarvis.ps1')    # 0.27 «جارفيس»: research handed to a fake Hermes on 127.0.0.1, end to end
. (Join-Path $PSScriptRoot 'learn.ps1')   # 0.28 «مهاراتي»: she studies a page and a PDF end to end
. (Join-Path $PSScriptRoot 'reach.ps1')   # 0.30 «بتوصلني من برا»: his line from outside, her line out, and the walls
. (Join-Path $PSScriptRoot 'find.ps1')    # 0.32.1 «افتحي ودوّري»: open by name, her search window and its gate, his Chrome read
function Stage-Mind {
    Stage-MindRuntime
    Stage-MindMemory
    Stage-MindAutonomy
    Stage-MindOnline
    Stage-MindTools
    Stage-MindLink
}

# ---- installer + update (owner roadmap: installer + auto-update; review fixes 2026-11-13) ----
# The real Sahar-Setup-<version>.exe on this runner: install, upgrade over a running Sahar, start-with-Windows on/off,
# a setup that cannot finish (she comes back), an older setup over a newer one (asks; silent stops), the in-app update
# against a local fake of GitHub's release downloads (tests/ui/fake_github.py on 127.0.0.1; never GitHub) signed with a
# throwaway key, a portable Sahar (the wizard, then "where I live now"), the icon, and uninstall. The runner's profile
# is throwaway, so it installs where a user's would: %LocalAppData%\Programs\Sahar.
$AppId = '{B24750DD-9A27-4894-8A97-D099CBA9B19C}'
$InstallDir = Join-Path $env:LOCALAPPDATA 'Programs\Sahar'
$InstalledExe = Join-Path $InstallDir 'Sahar.Engine.exe'
$UninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\${AppId}_is1"
$RunKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$StartMenuLink = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\سحر.lnk'
$Roaming = Join-Path $env:APPDATA 'Sahar'
$LocalData = Join-Path $env:LOCALAPPDATA 'Sahar'
$EngineLog = Join-Path $LocalData 'engine.log'
$MoveMarker = Join-Path $LocalData 'moved-to-installer.txt'
$UpdateTemp = Join-Path ([System.IO.Path]::GetTempPath()) 'Sahar-update'
$SettingsLog = Join-Path $LocalData 'settings.log'
$InstalledSettings = Join-Path $InstallDir 'Sahar.Settings\Sahar.Settings.exe'
$ClaudeSettings = Join-Path $env:USERPROFILE '.claude\settings.json'

# 0.14.0: the installed settings app, open the way a person leaves it open (its test pipe, so the stage knows it is ready).
function Open-InstalledSettings {
    $keep = $script:SettingsExe
    $script:SettingsExe = $InstalledSettings
    try { Start-SettingsApp | Out-Null } finally { $script:SettingsExe = $keep }
    $script:settingsApp
}
function SettingsLog-Lines { if (Test-Path $SettingsLog) { @(Get-Content $SettingsLog -Encoding utf8).Count } else { 0 } }
function Assert-SettingsClosed($app, [int]$before, [string]$when) {
    if (-not $app.WaitForExit(15000)) { throw "${when}: the settings app is still open" }
    $since = (Get-Content $SettingsLog -Encoding utf8 | Select-Object -Skip $before) -join "`n"
    if ($since -notmatch '(?m) close\s*$' -or $since -notmatch '(?m) exit 0\s*$') { throw "${when}: the settings app did not close itself:`n$since" }
}

Add-Type -Namespace SaharIcons -Name Shell -MemberDefinition @'
[DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, uint n);
'@

function Sahars { @(Get-Process Sahar.Engine -ErrorAction SilentlyContinue) }

# 0.21 review I7: Sahar.Link.exe as Claude's app holds it — started and waiting on its stdin for MCP lines.
function Start-HeldLink {
    $psi = [Diagnostics.ProcessStartInfo]::new((Join-Path $InstallDir 'Sahar.Link.exe'))
    $psi.UseShellExecute = $false; $psi.RedirectStandardInput = $true; $psi.RedirectStandardOutput = $true; $psi.CreateNoWindow = $true
    $p = [Diagnostics.Process]::Start($psi)
    Start-Sleep -Milliseconds 800
    if ($p.HasExited) { throw "Sahar.Link.exe exited at once ($($p.ExitCode))" }
    $p
}
function Stop-HeldLink($p) {
    if (-not $p -or $p.HasExited) { return }
    try { $p.StandardInput.Close() } catch { }
    if (-not $p.WaitForExit(5000)) { $p.Kill() }
}

function Run-Setup([string[]]$Extra = @(), [string]$Exe = $script:setupExe, [string]$Name = 'setup', [switch]$Fail) {
    $log = Join-Path $Out "$Name.log"
    $p = Start-Process -FilePath $Exe -ArgumentList (@('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', "/LOG=`"$log`"") + $Extra) -PassThru
    # The process only (Start-Process -Wait could wait for the Sahar it starts).
    if (-not $p.WaitForExit(180000)) { throw "$Name did not finish in 3 minutes" }
    Write-Host "    $Name exit code $($p.ExitCode)"
    if ($Fail) { if ($p.ExitCode -eq 0) { throw "$Name succeeded, expected it to stop" } }
    elseif ($p.ExitCode -ne 0) { throw "$Name exit code $($p.ExitCode) (see $Name.log)" }
    $p.ExitCode
}

function Wait-Sahar([string]$what, [int]$notPid = 0, [int]$seconds = 30, [string]$From = $InstalledExe) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $p = Sahars | Where-Object { $_.Id -ne $notPid -and $_.Path -eq $From } | Select-Object -First 1
        if ($p -and (Test-Path '\\.\pipe\sahar')) {
            try { if ((Send '{"type":"cmd","name":"state"}').ok) { return $p } } catch { }
        }
        Start-Sleep -Milliseconds 300
    }
    throw "${what}: no Sahar running from $From within $seconds s"
}

function Wait-Gone([int]$id, [int]$seconds, [string]$what) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        if (-not (Get-Process -Id $id -ErrorAction SilentlyContinue)) { return }
        Start-Sleep -Milliseconds 200
    }
    throw "${what}: process $id still running after $seconds s"
}

function Quit-Installed {
    if (-not (Sahars)) { return }
    $q = Start-Process -FilePath $InstalledExe -ArgumentList '--quit' -PassThru
    if (-not $q.WaitForExit(30000) -or $q.ExitCode -ne 0) { throw "--quit failed ($($q.ExitCode))" }
}

function Log-Since([int]$lines) { (Get-Content $EngineLog -Encoding utf8 | Select-Object -Skip $lines) -join "`n" }
function Log-Lines { if (Test-Path $EngineLog) { @(Get-Content $EngineLog -Encoding utf8).Count } else { 0 } }

function Assert-DataKept([string]$when) {
    foreach ($m in (Join-Path $Roaming 'install-marker.txt'), (Join-Path $LocalData 'install-marker.txt')) {
        if (-not (Test-Path $m)) { throw "${when}: $m is gone" }
    }
    $s = Get-Content (Join-Path $Roaming 'settings.json') -Raw -Encoding utf8 | ConvertFrom-Json
    if (-not $s.helloDone -or $s.updateCheckEnabled -ne $false -or $s.activity -ne 'Calm') { throw "${when}: settings changed: $($s | ConvertTo-Json -Compress)" }
    if (-not (Test-Path $EngineLog)) { throw "${when}: engine.log is gone" }
}

function Update-State { Kv 'debug-update' }

function Wait-Update([scriptblock]$cond, [int]$seconds, [string]$what) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $u = Update-State
        if (& $cond $u) { return $u }
        Start-Sleep -Milliseconds 300
    }
    throw "$what (last: $(($u.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join ' '))"
}

function Wizard-Title {
    (Get-Process | Where-Object { $_.ProcessName -like 'Sahar-Setup*' -and $_.MainWindowTitle } | Select-Object -First 1).MainWindowTitle
}
function Close-Wizards { Get-Process | Where-Object { $_.ProcessName -like 'Sahar-Setup*' } | ForEach-Object { $_.Kill() } }

function Stage-Install {
    $version = (Select-Xml -Path "$PSScriptRoot\..\..\Directory.Build.props" -XPath '//Version').Node.InnerText
    $script:setupExe = Join-Path (Resolve-Path $Setup).Path "Sahar-Setup-$version.exe"
    Stop-Engine
    $backup = Join-Path $Out 'settings-before-install.json'
    $settingsPath = Join-Path $Roaming 'settings.json'

    Step 'the setup and its checksum were built' {
        if (-not (Test-Path $script:setupExe)) { throw "no $script:setupExe" }
        $line = Get-Content "$script:setupExe.sha256" -Raw
        $hash = (Get-FileHash $script:setupExe -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($line -ne "$hash  Sahar-Setup-$version.exe`n") { throw "checksum file says '$line', the setup is $hash" }
        if (Sahars) { throw "a Sahar is already running before the install" }
    }

    Step 'seed settings (no automatic update check: CI never reaches GitHub) and markers' {
        New-Item -ItemType Directory -Force -Path $Roaming, $LocalData | Out-Null
        if (Test-Path $settingsPath) { Copy-Item $settingsPath $backup -Force }
        Set-Content $settingsPath '{"version":1,"helloDone":true,"updateCheckEnabled":false,"activity":"Calm"}' -Encoding utf8NoBOM
        Set-Content (Join-Path $Roaming 'data-version') '2' -NoNewline
        Set-Content (Join-Path $Roaming 'install-marker.txt') 'roaming'
        Set-Content (Join-Path $LocalData 'install-marker.txt') 'local'
    }

    Step 'silent install: files, Start-menu shortcut, uninstall entry, start with Windows, and she starts' {
        Run-Setup -Name 'setup-install' | Out-Null
        $script:installed = Wait-Sahar 'after the install'
        foreach ($f in 'Sahar.Engine.exe', 'README-test-build.txt', 'unins000.exe', 'THIRD-PARTY.txt', 'Sahar.Mind.exe', 'Sahar.Link.exe', 'Sahar.mcpb',
                'Sahar.Settings\Sahar.Settings.exe', 'Sahar.Settings\web\index.html', 'runtime\vulkan\llama-server.exe', 'runtime\cpu\llama-server.exe') {
            if (-not (Test-Path (Join-Path $InstallDir $f))) { throw "$f not in $InstallDir" }
        }
        $models = @(Get-ChildItem $InstallDir -Recurse -Filter *.gguf)
        if ($models.Count) { throw "a model was installed: $($models.Name -join ', ')" }
        $mb = (Get-ChildItem $InstallDir -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
        Write-Host ("    installed: {0:0.0} MB; setup {1:0.0} MB" -f $mb, ((Get-Item $script:setupExe).Length / 1MB))
        if (-not (Test-Path -LiteralPath $StartMenuLink)) { throw "no Start-menu shortcut $StartMenuLink" }
        # Shell.Application reads the link as Unicode (WScript.Shell's CreateShortcut gives '' for an Arabic name).
        $folder = (New-Object -ComObject Shell.Application).NameSpace((Split-Path $StartMenuLink))
        $target = $folder.ParseName((Split-Path $StartMenuLink -Leaf)).GetLink.Path
        if ($target -ne $InstalledExe) { throw "the shortcut points at '$target'" }
        $u = Get-ItemProperty $UninstallKey
        Write-Host "    uninstall entry: $($u.DisplayName) $($u.DisplayVersion) at $($u.InstallLocation), icon $($u.DisplayIcon)"
        if ($u.DisplayVersion -ne $version -or $u.DisplayName -notmatch 'Sahar' -or $u.InstallLocation.TrimEnd('\') -ne $InstallDir) { throw 'uninstall entry is wrong' }
        if (-not $u.UninstallString) { throw 'no UninstallString' }
        $run = (Get-ItemProperty $RunKey -ErrorAction SilentlyContinue).Sahar
        if ($run -ne "`"$InstalledExe`"") { throw "Run value is '$run'" }
        Assert-DataKept 'after the install'
    }

    Step 'the app icon is in the exe (shortcut, Settings → Apps) and in the setup' {
        foreach ($f in $InstalledExe, $script:setupExe) {
            $n = [SaharIcons.Shell]::ExtractIconEx($f, -1, $null, $null, 0)
            Write-Host "    $(Split-Path $f -Leaf): $n icon(s)"
            if ($n -lt 1) { throw "$f has no icon" }
        }
    }

    Step 'upgrade over a running Sahar and an open settings window: both asked to close (no kill), she comes back, settings and log kept' {
        $old = (Wait-Sahar 'before the upgrade').Id
        $app = Open-InstalledSettings
        $sBefore = SettingsLog-Lines
        $before = Log-Lines
        Run-Setup -Name 'setup-upgrade' | Out-Null
        Wait-Gone $old 5 'the old Sahar'
        Assert-SettingsClosed $app $sBefore 'the upgrade'
        $script:installed = Wait-Sahar 'after the upgrade' -notPid $old
        $since = Log-Since $before
        if ($since -notmatch '(?m) exit 0\s*$') { throw "the old run did not end with exit 0:`n$since" }
        if ($since -match 'previous run ended without exit') { throw "the old run was cut short:`n$since" }
        Assert-DataKept 'after the upgrade'
    }

    Step 'an upgrade while Claude runs Sahar.Link.exe: it goes aside, the setup finishes, her next start sweeps it (0.21 review I7)' {
        $old = (Wait-Sahar 'before the link upgrade').Id
        $link = Start-HeldLink
        try {
            Run-Setup -Name 'setup-link-running' | Out-Null
            Wait-Gone $old 5 'the old Sahar'
            $script:installed = Wait-Sahar 'after the link upgrade' -notPid $old
            if (-not (Test-Path (Join-Path $InstallDir 'Sahar.Link.exe'))) { throw 'no new Sahar.Link.exe after the upgrade' }
            $aside = @(Get-ChildItem $InstallDir -Filter 'Sahar.Link.exe.old-*')
            Write-Host "    moved aside: $($aside.Name -join ', ')"
            if ($aside.Count -lt 1) { throw 'the running Sahar.Link.exe was not moved aside' }
            if ((Get-Content (Join-Path $Out 'setup-link-running.log') -Raw) -notmatch 'Sahar\.Link\.exe is running: moved aside') { throw 'the setup log does not say it moved Sahar.Link.exe aside' }
            if ($link.HasExited) { throw 'the setup stopped Claude''s Sahar.Link.exe' }
        }
        finally { Stop-HeldLink $link }
        $id = $script:installed.Id
        $before = Log-Lines
        $q = Start-Process -FilePath $InstalledExe -ArgumentList '--quit' -PassThru
        if (-not $q.WaitForExit(30000)) { throw '--quit did not return' }
        Wait-Gone $id 5 'Sahar before her next start'
        Start-Process -FilePath $InstalledExe | Out-Null
        $script:installed = Wait-Sahar 'her next start' -notPid $id
        $left = @(Get-ChildItem $InstallDir -Filter 'Sahar.Link.exe.old-*')
        if ($left.Count) { throw "her start did not sweep $($left.Name -join ', ')" }
        if ((Log-Since $before) -notmatch 'link: \d+ old link file\(s\) removed') { throw 'her log does not say she swept the old link file' }
    }

    Step 'start with Windows off removes the Run value; on brings it back' {
        Run-Setup @('/MERGETASKS="!startup"') -Name 'setup-startup-off' | Out-Null
        if ($null -ne (Get-ItemProperty $RunKey -ErrorAction SilentlyContinue).Sahar) { throw 'Run value still there with the task off' }
        Run-Setup @('/MERGETASKS="startup"') -Name 'setup-startup-on' | Out-Null
        if ((Get-ItemProperty $RunKey -ErrorAction SilentlyContinue).Sahar -ne "`"$InstalledExe`"") { throw 'Run value not back with the task on' }
        $script:installed = Wait-Sahar 'after the task changes'
    }

    Step 'a silent setup that cannot finish (a file in use) starts her again' {
        $old = (Wait-Sahar 'before the stuck setup').Id
        $held = [System.IO.File]::Open((Join-Path $InstallDir 'README-test-build.txt'), 'Open', 'Read', 'Read')
        try { Run-Setup -Name 'setup-stuck' -Fail | Out-Null }
        finally { $held.Dispose() }
        Wait-Gone $old 5 'the Sahar the setup closed'
        $script:installed = Wait-Sahar 'after the stuck setup' -notPid $old
        if ((Get-Content (Join-Path $Out 'setup-stuck.log') -Raw) -notmatch 'starting Sahar again') { throw 'the setup log does not say it started her again' }
    }

    Step 'an older setup over a newer install asks first; silent, it stops and leaves her alone' {
        $id = (Wait-Sahar 'before the downgrade').Id
        Set-ItemProperty $UninstallKey -Name DisplayVersion -Value '99.0.0'
        try { Run-Setup -Name 'setup-downgrade' -Fail | Out-Null }
        finally { Set-ItemProperty $UninstallKey -Name DisplayVersion -Value $version }
        if (-not (Get-Process -Id $id -ErrorAction SilentlyContinue)) { throw 'the downgrade closed her' }
        if ((Get-Content (Join-Path $Out 'setup-downgrade.log') -Raw) -notmatch 'is newer than') { throw 'the setup log does not name the newer install' }
    }

    Step '--quit ends a running Sahar gracefully (exit 0)' {
        $id = (Wait-Sahar 'before --quit').Id
        $before = Log-Lines
        $q = Start-Process -FilePath $InstalledExe -ArgumentList '--quit' -PassThru
        if (-not $q.WaitForExit(30000)) { throw '--quit did not return' }
        if ($q.ExitCode -ne 0) { throw "--quit exit code $($q.ExitCode)" }
        Wait-Gone $id 3 'after --quit'
        if ((Log-Since $before) -notmatch '(?m) exit 0\s*$') { throw 'no exit 0 in the log after --quit' }
        $q2 = Start-Process -FilePath $InstalledExe -ArgumentList '--quit' -PassThru
        if (-not $q2.WaitForExit(10000) -or $q2.ExitCode -ne 0) { throw '--quit with no Sahar running is not exit 0' }
    }

    # The fake GitHub: a "newer" setup (this one renamed) and its manifest, signed with a throwaway key whose public
    # half the test-mode engine is given (--update-key); the real key never signs anything here.
    $port = Get-Random -Minimum 41000 -Maximum 49000
    $api = "http://127.0.0.1:$port"
    $fake = Join-Path $Out 'fake-github'
    $fakeLog = Join-Path $Out 'fake-github.log'
    $newName = 'Sahar-Setup-99.0.0.exe'
    $keyFile = Join-Path $Out 'update-test-key.txt'
    $testKey = [System.Security.Cryptography.ECDsa]::Create([System.Security.Cryptography.ECCurve+NamedCurves]::nistP256)
    $otherKey = [System.Security.Cryptography.ECDsa]::Create([System.Security.Cryptography.ECCurve+NamedCurves]::nistP256)
    function Serve-Setup([string]$from, [switch]$Tamper, [System.Security.Cryptography.ECDsa]$Key = $testKey) {
        Copy-Item $from (Join-Path $fake $newName) -Force
        $env:SAHAR_UPDATE_KEY = $Key.ExportPkcs8PrivateKeyPem()
        try { & "$PSScriptRoot\..\..\packaging\installer\manifest.ps1" -Version 99.0.0 -Setup (Join-Path $fake $newName) -Out $fake | Out-Null }
        finally { Remove-Item Env:SAHAR_UPDATE_KEY }
        if ($Tamper) { Add-Content (Join-Path $fake $newName) 'x' }   # served bytes no longer match the signed hash
    }
    function Engine-Test([string]$from = $InstalledExe) {
        $script:engine = Start-Process -FilePath $from -ArgumentList '--test-mode', '--capturable', '--update-host', $api, '--update-key', $keyFile -PassThru
        Wait-Pipe 10
    }
    function Ask-Again {
        Send '{"type":"cmd","name":"tray-pick","args":{"item":"update"}}' | Out-Null
        Wait-Update { param($u) $u.status -eq 'asked' -and $u.step -eq 'Ask' } 25 'the tray item did not ask' | Out-Null
        Start-Sleep -Milliseconds 300   # 26/12: a question still open is closed by the new one; its «later» must not answer the new one
        Wait-Update { param($u) $u.status -eq 'asked' } 2 'the question before it answered the new one' | Out-Null
    }

    Step 'fake GitHub up (tests/ui/fake_github.py on 127.0.0.1), signed with a throwaway key' {
        # The setup that could not finish (a file in use) had already cleared Sahar.Settings\ (InstallDelete): put it
        # back, so her surfaces (the update question) can show in these steps, as in a whole install.
        if (-not (Test-Path $InstalledSettings)) {
            Copy-Item -Recurse -Force (Join-Path (Split-Path $Exe) 'Sahar.Settings') $InstallDir
            Write-Host '    Sahar.Settings\ put back after the unfinished setup'
        }
        New-Item -ItemType Directory -Force -Path $fake | Out-Null
        Set-Content $keyFile ([Convert]::ToBase64String($testKey.ExportSubjectPublicKeyInfo())) -NoNewline -Encoding ascii
        Serve-Setup $script:setupExe
        $script:server = Start-Process -FilePath python -ArgumentList '-I', "`"$PSScriptRoot\fake_github.py`"", '--port', $port, '--root', "`"$fake`"", '--log', "`"$fakeLog`"" -PassThru
        $deadline = (Get-Date).AddSeconds(15)
        while ($true) {
            try { Invoke-WebRequest "$api/A7ma-B25/sahar/releases/download/test-build/Sahar-update.json" -UseBasicParsing -TimeoutSec 2 | Out-Null; break }
            catch { if ((Get-Date) -gt $deadline) { throw "fake GitHub not up: $_" }; Start-Sleep -Milliseconds 300 }
        }
    }

    Step 'test mode without --update-host never checks' {
        $script:engine = Start-Process -FilePath $InstalledExe -ArgumentList '--test-mode', '--capturable' -PassThru
        Wait-Pipe 10
        $r = Send '{"type":"cmd","name":"update-check","args":{"manual":"true"}}'
        if ($r.ok) { throw 'update-check answered ok without a fake GitHub' }
        if ((Update-State).reachable -ne 'false') { throw 'reachable without a fake GitHub' }
        Stop-Engine
    }

    # 0.15.0 T6: his log said "update: check failed (timeout)" and «تحديث» showed nothing.
    Step 'no network: the tray item answers at once, a second click says she is still on it, two retries, then why (the VPN hint)' {
        try {
            $l = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, 0)
            $l.Start(); $closed = $l.LocalEndpoint.Port; $l.Stop()   # nothing listens there: every request is refused
            $before = Log-Lines
            $script:engine = Start-Process -FilePath $InstalledExe -ArgumentList '--test-mode', '--capturable', '--update-host', "http://127.0.0.1:$closed", '--update-key', $keyFile -PassThru
            Wait-Pipe 10
            Send '{"type":"cmd","name":"tray-pick","args":{"item":"update"}}' | Out-Null
            $said = Text64 (Kv 'debug-comment').text64
            Write-Host "    she said: $said"
            # At once: "checking" (or already "trying again", if the refusal was quicker than this read).
            if ($said -notmatch 'عم دوّر|عم حاول') { throw "the tray item showed nothing at once: '$said'" }
            $tip = Text64 (Kv 'debug-tray-icon').tip64
            if ($tip -notmatch 'عم دوّر|عم حاول') { throw "the tray tooltip did not change: '$tip'" }
            Wait-Update { param($u) $u.status -eq 'checking' -and [int]$u.tries -ge 1 } 30 'no retry after the first failure' | Out-Null
            Send '{"type":"cmd","name":"tray-pick","args":{"item":"update"}}' | Out-Null
            Write-Host "    a second click: $(Text64 (Kv 'debug-comment').text64)"
            $u = Wait-Update { param($u) $u.status -eq 'failed' } 90 'the failed check was never reported'
            if ($u.failure -notin 'Network', 'Timeout' -or $u.tries -ne '3') { throw "failure $($u.failure) after $($u.tries) tries" }
            $since = Log-Since $before
            foreach ($want in 'update: checking \(you asked\)', 'update: check retry 1 in 3 s', 'update: check retry 2 in 10 s', 'update: asked while checking', 'update: check gave up \((Network|Timeout), 3 tries\)') {
                if ($since -notmatch $want) { throw "no '$want' in the log:`n$since" }
            }
            $updateLines = ($since -split "`n" | Where-Object { $_ -match 'update: ' }) -join "`n"
            if ($updateLines -cmatch 'https?://|127\.0\.0\.1|[A-Za-z]:\\') { throw "an address or a path reached the update lines:`n$updateLines" }
            $said = Text64 (Kv 'debug-comment').text64
            $tip = Text64 (Kv 'debug-tray-icon').tip64
            Write-Host "    she said: $said | tooltip: $($tip -replace "`n", ' / ')"
            if ($said -notmatch 'جرّب تطفي الـVPN أو تشغّله') { throw "her bubble gives no reason: '$said'" }
            if ($tip -notmatch 'VPN') { throw "the tray tooltip gives no reason: '$tip'" }
        }
        finally { Stop-Engine }
    }

    Step 'a newer signed version: she asks in her bubble, later snoozes a day (no request), the tray asks anyway' {
        Engine-Test
        if ((Kv 'debug-tray-icon').resource -ne 'true') { throw 'the tray shows the drawn fallback, not the app icon' }
        if ((Update-State).installed -ne 'true') { throw 'the installed Sahar thinks she is portable' }
        Send '{"type":"cmd","name":"update-check","args":{"manual":"false"}}' | Out-Null
        $u = Wait-Update { param($u) $u.status -eq 'asked' } 25 'no question asked'
        if ($u.offer -ne '99.0.0' -or $u.step -ne 'Ask') { throw "offer $($u.offer) step $($u.step)" }
        $after = [DateTimeOffset]::Parse($u.askAfter, [Globalization.CultureInfo]::InvariantCulture)
        $hours = ($after - [DateTimeOffset]::Now).TotalHours
        if ($hours -lt 23.9 -or $hours -gt 24.1) { throw "askAfter is $hours h away, not a day" }
        $said = Text64 (Kv 'debug-list').title64   # 0.16: the question is her ask bubble (V15Lists «في نسخة جديدة»)
        Write-Host "    she asks: $said"
        if ($said -notmatch '99\.0\.0' -or $said -notmatch 'نسخة جديدة') { throw "her bubble says '$said'" }
        if ((Kv 'debug-list').open -ne 'true') { throw 'no yes / later choice shown' }
        if ((Text64 (Kv 'debug-tray-icon').tip64) -notmatch '99\.0\.0') { throw 'the tray tooltip does not name the new version' }
        if ((Get-Content $settingsPath -Raw) -notmatch '"updateAskAfter"') { throw 'askAfter not saved' }
        Send '{"type":"cmd","name":"update-answer","args":{"answer":"later"}}' | Out-Null
        if ((Kv 'debug-list').open -ne 'false') { throw 'the choice stayed open after later' }
        $requests = @(Get-Content $fakeLog).Count
        Send '{"type":"cmd","name":"update-check","args":{"manual":"false"}}' | Out-Null
        Wait-Update { param($u) $u.status -eq 'idle' -and $u.step -eq 'Snoozed' } 10 'a background check within the day was not snoozed' | Out-Null
        if (@(Get-Content $fakeLog).Count -ne $requests) { throw 'a snoozed check still made a request' }
        if ((Kv 'debug-list').open -ne 'false') { throw 'asked again within the day' }
        Ask-Again
    }

    Step 'a manifest signed by another key: refused, nothing offered' {
        Serve-Setup $script:setupExe -Key $otherKey
        $before = Log-Lines
        Send '{"type":"cmd","name":"update-check","args":{"manual":"true"}}' | Out-Null
        Wait-Update { param($u) $u.status -eq 'failed' } 25 'a wrongly signed manifest was not refused' | Out-Null
        if ((Log-Since $before) -notmatch 'manifest refused') { throw 'no "manifest refused" in the log' }
        Serve-Setup $script:setupExe
    }

    Step 'yes with a setup that is not the signed one: nothing runs, nothing kept, she stays' {
        Serve-Setup $script:setupExe -Tamper
        Ask-Again
        $before = Log-Lines
        Send '{"type":"cmd","name":"update-answer","args":{"answer":"yes"}}' | Out-Null
        $u = Wait-Update { param($u) $u.status -eq 'failed' } 60 'the bad download did not fail'
        if ((Log-Since $before) -notmatch 'update: download failed \(checksum mismatch') { throw 'no checksum mismatch in the log' }
        if ($u.failure -ne 'Checksum' -or $u.tries -ne '1') { throw "a bad checksum: failure $($u.failure) after $($u.tries) tries (never retried)" }
        $said = Text64 (Kv 'debug-comment').text64
        Write-Host "    she said: $said"
        if ($said -notmatch 'خربان') { throw "her bubble gives no reason: '$said'" }
        if ($script:engine.HasExited) { throw 'she quit on a bad checksum' }
        if (@(Get-ChildItem $UpdateTemp -Recurse -File -ErrorAction SilentlyContinue).Count) { throw "the unverified download was kept: $((Get-ChildItem $UpdateTemp -Recurse -File).FullName -join ', ')" }
    }

    Step 'a setup that fails while she is here: she says so and stays' {
        Serve-Setup "$env:SystemRoot\System32\where.exe"   # signed, verified, and exits 2 on the setup's flags
        # 0.19.1: the connection drops half way once; she continues with a Range instead of starting over.
        New-Item (Join-Path $fake "$newName.cut-once") -ItemType File -Force | Out-Null
        $fakeBefore = @(Get-Content $fakeLog -ErrorAction SilentlyContinue).Count
        Ask-Again
        $before = Log-Lines
        Send '{"type":"cmd","name":"update-answer","args":{"answer":"yes"}}' | Out-Null
        $u = Wait-Update { param($u) $u.status -eq 'failed' -and $u.setupExit -ne 'none' } 60 'the failed setup was not noticed'
        if ($u.setupExit -eq '0') { throw 'setup exit 0' }
        if ($u.percent -ne '100') { throw "the download said $($u.percent)%, not 100" }
        if ((Log-Since $before) -notmatch 'update: download 100%') { throw 'no "update: download 100%" in the log' }
        $ranged = @(Get-Content $fakeLog | Select-Object -Skip $fakeBefore | Where-Object { $_ -match '-> 206 range=[1-9]' })
        if (-not $ranged.Count) { throw "after the drop she did not continue with a Range: $((Get-Content $fakeLog | Select-Object -Skip $fakeBefore) -join ' | ')" }
        Write-Host "    continued after the drop: $($ranged[0])"
        if ($script:engine.HasExited) { throw 'she vanished with a failed setup' }
        $said = Text64 (Kv 'debug-comment').text64
        Write-Host "    she said: $said"
        if ($said -notmatch 'ما زبط التحديث') { throw "her bubble says '$said'" }
    }

    Step 'yes with the signed setup: it closes her (she does not quit by herself), installs, and she comes back' {
        Serve-Setup $script:setupExe
        Ask-Again
        $old = $script:engine.Id
        $before = Log-Lines
        Send '{"type":"cmd","name":"update-answer","args":{"answer":"yes"}}' | Out-Null
        Wait-Gone $old 60 'the updating Sahar'
        $script:installed = Wait-Sahar 'after the update' -notPid $old -seconds 120
        $since = Log-Since $before
        foreach ($want in 'update: downloading 99.0.0', 'update: download 25%', 'update: download 50%', 'update: download 75%', 'update: download 100%',
                'update: 99.0.0 downloaded and verified', 'update: installing 99.0.0 (silent)') {
            if ($since -notmatch [regex]::Escape($want)) { throw "no '$want' in the log:`n$since" }
        }
        if ($since -notmatch '(?m) exit 0\s*$') { throw "the updating run did not end with exit 0:`n$since" }
        $setupLog = Get-ChildItem $UpdateTemp -Recurse -Filter setup.log | Select-Object -First 1
        if ($setupLog) { Copy-Item $setupLog.FullName (Join-Path $Out 'setup-update.log') -Force } else { throw 'the update ran no setup (no setup.log)' }
        if ((Get-Content $setupLog.FullName -Raw) -notmatch '--quit exit code 0') { throw 'the setup did not close her with --quit' }
        $log = Get-Content $fakeLog
        if (-not ($log -match "^/assets/$newName -> 200")) { throw 'the setup was not fetched through the redirect' }
        $agents = $log | ForEach-Object { ($_ -split ' UA=')[1] } | Sort-Object -Unique
        Write-Host "    User-Agents seen: $($agents -join ', ')"
        if (@($agents | Where-Object { $_ -notmatch '^(Sahar/' + [regex]::Escape($version) + '|Mozilla/.*PowerShell.*)$' }).Count) { throw "she sent another User-Agent: $agents" }
        Assert-DataKept 'after the update'
    }

    Step 'portable (a zip folder): the update opens the wizard, she stays until it installs' {
        Quit-Installed
        Engine-Test -from $Exe
        if ((Update-State).installed -ne 'false') { throw 'the zip Sahar thinks she is installed' }
        Ask-Again
        Send '{"type":"cmd","name":"update-answer","args":{"answer":"yes"}}' | Out-Null
        try {
            Wait-Update { param($u) $u.status -eq 'installing' } 60 'no setup started' | Out-Null
            $deadline = (Get-Date).AddSeconds(30)
            while ((Get-Date) -lt $deadline -and (Wizard-Title) -notmatch 'تثبيت') { Start-Sleep -Milliseconds 500 }
            Write-Host "    wizard: $(Wizard-Title)"
            Screenshot 'update-wizard-portable.png' | Out-Null
            if ((Wizard-Title) -notmatch 'تثبيت') { throw 'no visible wizard for a portable Sahar' }
            if ($script:engine.HasExited) { throw 'she quit before the wizard installed anything' }
            if (-not (Test-Path $MoveMarker)) { throw 'no note for the installed her' }
            $said = Text64 (Kv 'debug-comment').text64
            if ($said -notmatch 'قائمة ابدأ') { throw "her bubble says '$said'" }
        }
        finally { Close-Wizards }
        Wait-Update { param($u) $u.status -eq 'failed' } 20 'the closed wizard was not noticed' | Out-Null
        if (Test-Path $MoveMarker) { throw 'the note stayed after the wizard was closed' }
        Stop-Engine
    }

    Step 'the installed her says where she lives now (once), after a portable her left for the wizard' {
        Set-Content $MoveMarker ("portable " + [DateTimeOffset]::Now.ToUnixTimeSeconds()) -NoNewline
        Engine-Test
        $deadline = (Get-Date).AddSeconds(10)
        while ((Get-Date) -lt $deadline -and (Test-Path $MoveMarker)) { Start-Sleep -Milliseconds 300 }
        $said = Text64 (Kv 'debug-comment').text64
        Write-Host "    she said: $said"
        if ($said -notmatch 'ساكنة' -or $said -notmatch 'Programs\\Sahar') { throw "her bubble says '$said'" }
        if (Test-Path $MoveMarker) { throw 'the note was not removed' }
        Stop-Engine
    }
    if ($script:server -and -not $script:server.HasExited) { $script:server.Kill() }

    Step 'silent uninstall: Sahar and her settings asked to close; files, shortcut, entry, Run value, downloads, Claude hooks gone; settings and log kept' {
        $p = Start-Process -FilePath $InstalledExe -PassThru
        $id = (Wait-Sahar 'before the uninstall').Id
        $app = Open-InstalledSettings
        $sBefore = SettingsLog-Lines
        # Claude Code linked to the installed Sahar (as «اربطها» leaves it), beside a setting of his own that must stay.
        $claudeBackup = Join-Path $Out 'claude-settings-before-install.json'
        if (Test-Path $ClaudeSettings) { Copy-Item $ClaudeSettings $claudeBackup -Force }
        New-Item -ItemType Directory -Force -Path (Split-Path $ClaudeSettings) | Out-Null
        $hook = @{ type = 'command'; command = $InstalledExe; args = @('hook'); async = $true; timeout = 10 }
        $linked = @{ theme = 'dark'; hooks = @{ PreToolUse = @(@{ hooks = @($hook) }); Stop = @(@{ hooks = @($hook) }) } }
        Set-Content $ClaudeSettings ($linked | ConvertTo-Json -Depth 8) -Encoding utf8NoBOM
        $link = Start-HeldLink   # 0.21 review I7: Claude's app still holds Sahar.Link.exe; the folder must go anyway
        $p = Start-Process -FilePath (Join-Path $InstallDir 'unins000.exe') -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -PassThru
        if (-not $p.WaitForExit(120000)) { Stop-HeldLink $link; throw 'uninstall did not finish' }
        if ($p.ExitCode -ne 0) { Stop-HeldLink $link; throw "uninstall exit code $($p.ExitCode) with Sahar.Link.exe running" }
        if ($link.HasExited) { throw 'the uninstall stopped Claude''s Sahar.Link.exe' }
        Stop-HeldLink $link
        Get-ChildItem $env:TEMP -Filter 'Sahar.Link.exe.old-*' -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
        Wait-Gone $id 30 'Sahar during the uninstall'
        $deadline = (Get-Date).AddSeconds(30)
        while ((Test-Path $InstallDir) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 300 }   # the uninstaller removes itself last
        if (Test-Path $InstallDir) { throw "$InstallDir still there: $((Get-ChildItem $InstallDir).Name -join ', ')" }
        if (Test-Path -LiteralPath $StartMenuLink) { throw 'the Start-menu shortcut is still there' }
        if (Test-Path $UninstallKey) { throw 'the uninstall entry is still there' }
        if ($null -ne (Get-ItemProperty $RunKey -ErrorAction SilentlyContinue).Sahar) { throw 'the Run value is still there' }
        if (Test-Path $UpdateTemp) { throw "$UpdateTemp is still there" }
        if (Sahars) { throw 'a Sahar is still running' }
        Assert-SettingsClosed $app $sBefore 'the uninstall'
        $claude = Get-Content $ClaudeSettings -Raw -Encoding utf8
        Write-Host "    ~/.claude/settings.json after: $($claude -replace '\s+', ' ')"
        $c = $claude | ConvertFrom-Json
        if ($c.theme -ne 'dark') { throw "his own Claude setting is gone: $claude" }
        if ($c.PSObject.Properties.Name -contains 'hooks' -or $claude -match 'Sahar\.Engine') { throw "Sahar's hooks are still in Claude Code: $claude" }
        if (Test-Path $claudeBackup) { Copy-Item $claudeBackup $ClaudeSettings -Force } else { Remove-Item $ClaudeSettings }
        Assert-DataKept 'after the uninstall'
        if (@(Get-Content $EngineLog -Encoding utf8)[-1] -notmatch ' exit 0$') { throw 'her last run did not end with exit 0' }
    }

    Step 'the wizard speaks Arabic (installer-ar.png for the owner)' {
        $p = Start-Process -FilePath $script:setupExe -PassThru
        try {
            $deadline = (Get-Date).AddSeconds(30)
            $title = ''
            while ((Get-Date) -lt $deadline -and $title -notmatch 'تثبيت') {
                Start-Sleep -Milliseconds 500
                $title = Wizard-Title
            }
            Write-Host "    wizard title: $title"
            Start-Sleep -Seconds 1
            Screenshot 'installer-ar.png' | Out-Null
            if ($title -notmatch 'تثبيت - سَحَر · Sahar') { throw "the wizard's title is '$title', not Arabic" }
        }
        finally { Close-Wizards }   # nothing is installed on its first page: the harness closes it
        if (Test-Path $InstallDir) { throw 'the wizard installed something before Next' }
    }

    # Leave the runner as the stage found it.
    if ($script:server -and -not $script:server.HasExited) { $script:server.Kill() }
    Close-Wizards
    Sahars | ForEach-Object { $_.Kill() }
    Remove-Item (Join-Path $Roaming 'install-marker.txt'), (Join-Path $LocalData 'install-marker.txt'), $MoveMarker -ErrorAction SilentlyContinue
    if (Test-Path $backup) { Copy-Item $backup $settingsPath -Force } else { Remove-Item $settingsPath -ErrorAction SilentlyContinue }
}

# ---------- 0.16 her speech bubble (spec 0.15 §4.1, boards V15Talk / V15TalkDark) ----------
function Speech { Kv 'debug-speech' }
function Say-Line([string]$text) {
    $b64 = [Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes($text))
    Send ('{"type":"cmd","name":"say","args":{"text64":"' + $b64 + '"}}') | Out-Null
    Start-Sleep -Milliseconds 500   # the 220 ms entrance has settled
    Speech
}
# The most colourful pixel in a rect (max − min channel): Arabic ink is grey; a colour emoji is not.
function Max-Chroma([string]$path, [int]$x, [int]$y, [int]$w, [int]$h) {
    $bmp = [System.Drawing.Bitmap]::new($path)
    try {
        $best = 0
        for ($j = $y; $j -lt $y + $h; $j += 2) {
            for ($i = $x; $i -lt $x + $w; $i += 2) {
                $c = $bmp.GetPixel($i, $j)
                $chroma = [math]::Max($c.R, [math]::Max($c.G, $c.B)) - [math]::Min($c.R, [math]::Min($c.G, $c.B))
                if ($chroma -gt $best) { $best = $chroma }
            }
        }
        $best
    }
    finally { $bmp.Dispose() }
}
function Near-Colour($p, [string]$hex, [int]$tol) {
    $c = [System.Drawing.ColorTranslator]::FromHtml($hex)
    ([math]::Abs($p.R - $c.R) -le $tol) -and ([math]::Abs($p.G - $c.G) -le $tol) -and ([math]::Abs($p.B - $c.B) -le $tol)
}

function Stage-Bubble {
    $surfaces = @{ light = '#FFFFFF'; dark = '#2A2630' }
    $lines = @(
        @{ name = 'say'; kind = 'say'; text = 'صباح الخير! جاهز نبلّش؟' },
        @{ name = 'say2'; kind = 'say'; text = 'خلص المؤقت. ساعة شغل كاملة، برافو عليك!' },
        @{ name = 'emoji'; kind = 'say'; text = 'صباح الخير ☀️ جاهز نبلّش؟ 💜' },
        @{ name = 'long'; kind = 'long'; text = 'العصر بعد ٤٢ دقيقة، والمغرب الساعة ٥:٢٠. إذا بدك بذكّرك قبل كل صلاة بخمس دقايق، وبسكت إذا كنت باجتماع. وإذا بدك كمان بحكيلك شو الطقس بكرا 🌧️' }
    )
    foreach ($theme in @('light', 'dark')) {
        Step "every kind of bubble, Arabic with emoji in colour ($theme)" {
            Stop-Engine
            Write-Settings ('{ "helloDone": true, "appearance": "' + $theme + '" }')
            $win = Start-TestWindow "scene-$theme"
            try {
                Start-Engine
                Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
                Pose-Body ([int]($Work.Width * 0.55)) ([int]($Work.Height * 0.45)) | Out-Null
                [Mouse]::Move(5, 5)
                Start-Sleep -Milliseconds 400
                foreach ($l in $lines) {
                    $sp = Say-Line $l.text
                    $st = State
                    if ($sp.showing -ne 'true' -or $sp.kind -ne $l.kind) { throw "$($l.name): showing=$($sp.showing) kind=$($sp.kind)" }
                    if ($sp.theme -ne $theme -or $sp.surface -ne $surfaces[$theme]) { throw "$($l.name): theme $($sp.theme) surface $($sp.surface)" }
                    if ($l.kind -eq 'long' -and ($sp.lines -ne '3' -or $sp.clipped -ne 'true' -or $sp.link -eq 'none')) { throw "long: lines $($sp.lines) clipped $($sp.clipped) link $($sp.link)" }
                    $r = Rect4 $sp.rect
                    if ($r.x -lt $Work.Left -or $r.y -lt $Work.Top -or $r.x + $r.w -gt $Work.Right) { throw "$($l.name): $($sp.rect) leaves the work area" }
                    if ($r.y + $r.h -gt $st.y) { throw "$($l.name): the bubble ($($sp.rect)) is not above her (body top $($st.y))" }
                    $tip = $st.x + $st.width / 2 + 4 * $st.width / 160
                    if ([math]::Abs([int]$sp.tailX - $tip) -gt 3) { throw "$($l.name): the tail at $($sp.tailX), her leaf at $tip" }
                    $shot = Screenshot "bubble-$($l.name)-$theme.png"
                    $p = Pixel $shot ($r.x + 6) ($r.y + [int]($r.h / 2))
                    if (-not (Near-Colour $p $surfaces[$theme] 6)) { throw "$($l.name): the bubble is $($p.R),$($p.G),$($p.B), not $($surfaces[$theme])" }
                    if ($theme -eq 'dark' -and $p.R -gt 200 -and $p.G -gt 200 -and $p.B -gt 200) { throw "$($l.name): white in dark" }
                    $chroma = Max-Chroma $shot ($r.x + 8) ($r.y + 8) ($r.w - 16) ($r.h - 16)
                    Write-Host "    $($l.name): $($sp.rect) lines $($sp.lines), most colourful pixel $chroma"
                    if ($l.name -eq 'emoji' -and $chroma -lt 90) { throw "emoji: no colour in the bubble (max chroma $chroma): tofu or monochrome?" }
                    if ($l.name -eq 'say' -and $chroma -gt 60) { throw "say: colour in a plain line (chroma $chroma)" }
                    $left = [math]::Min($r.x, $st.x) - 24; $top = $r.y - 24
                    $right = [math]::Max($r.x + $r.w, $st.x + $st.width) + 24; $bottom = $st.y + $st.height + 24
                    Crop-Rect $shot $left $top ($right - $left) ($bottom - $top) (Join-Path $Out "app-bubble-$($l.name)-$theme.png")
                    Assert-NoCover "bubble $($l.name) ($theme)"
                    if ($l.kind -eq 'long') {
                        # «كمّل بالمحادثة»: a real click on it; the bubble goes and the chat is asked for (Task 5 opens it).
                        $k = Rect4 $sp.link
                        [Mouse]::Click($k.x + $k.w - 20, $k.y + [int]($k.h / 2), $false)
                        Start-Sleep -Milliseconds 400
                        if ((Speech).showing -ne 'false') { throw 'the link did not take the bubble away' }
                        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
                        if ($log -notmatch 'bubble: continue in the chat') { throw 'the link click did not ask for the chat' }
                    }
                    else {
                        # A click on the bubble sends it away (its window never takes the focus).
                        $fg = [Fg]::Get()
                        [Mouse]::Click($r.x + 12, $r.y + [int]($r.h / 2), $false)
                        Start-Sleep -Milliseconds 400
                        if ((Speech).showing -ne 'false') { throw "$($l.name): a click did not take the bubble away" }
                        if ([Fg]::Get() -ne $fg) { throw "$($l.name): the click took the focus" }
                    }
                    Start-Sleep -Milliseconds 300
                }
            }
            finally { Stop-Process -Id $win.Id -ErrorAction SilentlyContinue }
        }
    }
    Step 'at the right edge: inside the work area, the tail still points at her' {
        $st = State
        Pose-Body ($Work.Right - $st.width - 2) ([int]($Work.Height * 0.5)) | Out-Null
        Start-Sleep -Milliseconds 300
        $sp = Say-Line 'هون عالطرف، وبعدني شايفتك!'
        $st = State
        $r = Rect4 $sp.rect
        if ($r.x + $r.w -gt $Work.Right) { throw "the bubble $($sp.rect) leaves the work area" }
        $tail = [int]$sp.tailX
        if ($tail -lt $r.x + 18 -or $tail -gt $r.x + $r.w - 18) { throw "the tail at $tail is off the bubble $($sp.rect)" }
        Screenshot 'bubble-edge.png' | Out-Null
    }
    Step 'at the top of the screen: it hangs under her, tail up' {
        Pose-Body ([int]($Work.Width * 0.5)) ($Work.Top + 4) | Out-Null
        Start-Sleep -Milliseconds 300
        $sp = Say-Line 'ما في محل فوق، فحطيتها تحت'
        $st = State
        $r = Rect4 $sp.rect
        if ($sp.below -ne 'true') { throw "below=$($sp.below) at the top ($($sp.rect))" }
        if ($r.y -lt $st.y + $st.height) { throw "the bubble $($sp.rect) covers her (body bottom $($st.y + $st.height))" }
        $shot = Screenshot 'bubble-below.png'
        Crop-Rect $shot ($r.x - 24) ($st.y - 24) ($r.w + 48) ($r.y + $r.h - $st.y + 48) (Join-Path $Out 'app-bubble-below.png')
    }
    Step 'say stays 8 s plus 60 ms a character, then goes by itself' {
        Pose-Body ([int]($Work.Width * 0.55)) ([int]($Work.Height * 0.45)) | Out-Null
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        Say-Line 'هلا' | Out-Null   # 3 characters: 8.18 s
        Start-Sleep -Milliseconds (7600 - $sw.ElapsedMilliseconds)
        if ((Speech).showing -ne 'true') { throw "gone before 8 s ($($sw.ElapsedMilliseconds) ms)" }
        Wait-NoSpeech 2500
        Write-Host "    gone after $($sw.ElapsedMilliseconds) ms"
        if ($sw.ElapsedMilliseconds -gt 9500) { throw "stayed $($sw.ElapsedMilliseconds) ms" }
    }
    Step 'a new line replaces the old one; her words never reach the log' {
        Say-Line 'SENTINELBUBBLE أول' | Out-Null
        $sp = Say-Line 'SENTINELBUBBLE تاني 💜'
        if ($sp.showing -ne 'true') { throw 'the second line is not shown' }
        $c = Kv 'debug-comment'
        if ((Text64 $c.text64) -ne 'SENTINELBUBBLE تاني 💜') { throw "showing '$(Text64 $c.text64)'" }
        Wait-NoSpeech
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        if ($log -match 'SENTINELBUBBLE') { throw 'engine.log holds her words' }
        if ($log -notmatch 'bubble: say \(1 lines') { throw 'the log has no bubble line' }
    }
    Step 'hidden (a fullscreen app): a line said then gets no click window over it (review I4)' {
        Send '{"type":"cmd","name":"hide","args":{"minutes":"1"}}' | Out-Null
        Wait-Until { (State).hidden -eq $true -or (State).hidden -eq 'true' } 5000 'she did not hide'
        Send ('{"type":"cmd","name":"say","args":{"text64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('سطر وهي مخبّاية')) + '"}}') | Out-Null
        Start-Sleep -Milliseconds 500
        if ((Speech).input -eq 'true') { throw 'her bubble put a click window over the fullscreen app' }
        Send '{"type":"cmd","name":"show"}' | Out-Null
        Wait-Until { -not ((State).hidden -eq $true -or (State).hidden -eq 'true') } 5000 'she did not come back'
    }
    Stop-Engine   # the next stage starts its own
}

# ---- 0.16 «شخصية سحر» (owner ruling 8): her persona file, edited from the settings app, and restored ----
function Stage-Persona {
    $kept = Settings-Json
    $personaFile = Join-Path (Split-Path $script:SettingsFile) 'persona.md'
    Remove-Item $personaFile -ErrorAction SilentlyContinue
    try {
        Step 'persona: the page shows her default persona, original, restore off' {
            Write-Settings '{ "helloDone": true }'
            Start-SettingsApp | Out-Null
            [Mouse]::Move([int]$Work.Right - 2, [int]$Work.Bottom - 2)
            SNav 'persona'
            Start-Sleep -Milliseconds 600
            $st = SKv 'state'
            if ((Text64 $st.h1_64) -ne 'شخصية سحر') { throw "h1: $(Text64 $st.h1_64)" }
            $text = Js "document.getElementById('persona-text').value"
            if ($text -notmatch 'سَحَر' -or $text -notmatch '\{بدو\|بدها\}') { throw "the default persona is not shown: $($text.Substring(0, [math]::Min(60, $text.Length)))" }
            if ((SText '#persona-state') -ne 'الأصلية') { throw "state chip: $(SText '#persona-state')" }
            if (-not (Js "document.getElementById('persona-restore').disabled")) { throw 'restore is on with nothing to restore' }
            if ((SText '#persona-restore') -ne 'رجّعها متل ما كانت') { throw "restore label: $(SText '#persona-restore')" }
            $rules = [int](Js "document.querySelectorAll('.m-item').length")
            if ($rules -ne 4) { throw "fixed rules shown: $rules" }
            if (Test-Path $personaFile) { throw 'a persona file exists before any edit' }
            foreach ($theme in 'light', 'dark') {
                SOk 'emulate' ('{"theme":"' + $theme + '"}')
                Wait-Until { (SKv 'state').theme -eq $theme } 3000 "the page is not $theme"
                Start-Sleep -Milliseconds 500
                Capture "app-persona-$theme"
            }
            SOk 'emulate' '{"theme":""}'
        }
        Step 'persona: his text is saved beside settings.json, and the page says so' {
            SClear '#persona-text'
            SType '#persona-text' "إنتِ سَحَر، بتحبي النكت والقهوة 😄`nبتحكي شامي، وبتضحّكي {ياه|ياها}."
            SClick '#persona-save'
            Wait-Until { Test-Path $personaFile } 3000 'persona.md written'
            $saved = Get-Content $personaFile -Raw -Encoding UTF8
            if ($saved -notmatch 'النكت والقهوة' -or $saved -notmatch '\{ياه\|ياها\}') { throw "file: $saved" }
            Wait-Until { (SText '#persona-status') -match 'انحفظت' } 2000 'the saved line'
            if ((SText '#persona-state') -ne 'معدّلة') { throw "state chip: $(SText '#persona-state')" }
            # A fresh page reads the file back (no cached copy).
            Stop-SettingsApp
            Start-SettingsApp | Out-Null
            SNav 'persona'
            Start-Sleep -Milliseconds 500
            if ((Js "document.getElementById('persona-text').value") -notmatch 'النكت والقهوة') { throw 'the page did not read his file back' }
            foreach ($theme in 'light', 'dark') {
                SOk 'emulate' ('{"theme":"' + $theme + '"}')
                Wait-Until { (SKv 'state').theme -eq $theme } 3000 "the page is not $theme"
                Start-Sleep -Milliseconds 500
                Capture "app-persona-edited-$theme"
            }
            SOk 'emulate' '{"theme":""}'
        }
        Step 'persona: an empty persona is refused, his file stays' {
            SClear '#persona-text'
            SType '#persona-text' '   '
            SClick '#persona-save'
            Wait-Until { (SText '#persona-status') -match 'فاضية' } 2000 'the empty line'
            if ((Get-Content $personaFile -Raw -Encoding UTF8) -notmatch 'النكت والقهوة') { throw 'his file changed on an empty save' }
        }
        Step 'persona: «رجّعها متل ما كانت» asks first, then his file goes and the default is back' {
            SNav 'general'
            SNav 'persona'
            Start-Sleep -Milliseconds 400
            SClick '#persona-restore'
            Wait-Until { Js "!!document.getElementById('persona-ask')" } 2000 'the «أكيد؟» question'
            $focus = Text64 (SKv 'state').focus64
            if ($focus -ne 'persona-restore-no') { throw "focus on the question: $focus" }
            SOk 'emulate' '{"theme":"light"}'
            Start-Sleep -Milliseconds 400
            Capture 'app-persona-restore-ask-light'
            SOk 'emulate' '{"theme":""}'
            SClick '#persona-restore-no'
            Start-Sleep -Milliseconds 300
            if (-not (Test-Path $personaFile)) { throw '«لا» removed his file' }
            SClick '#persona-restore'
            Wait-Until { Js "!!document.getElementById('persona-restore-yes')" } 2000 'the yes button'
            SClick '#persona-restore-yes'
            Wait-Until { -not (Test-Path $personaFile) } 3000 'persona.md removed'
            Wait-Until { (SText '#persona-status') -match 'رجعت' } 2000 'the restored line'
            if ((SText '#persona-state') -ne 'الأصلية') { throw "state chip: $(SText '#persona-state')" }
            if ((Js "document.getElementById('persona-text').value") -notmatch '\{بدو\|بدها\}') { throw 'the default is not back in the editor' }
        }
        Step 'persona: English is a mirror' {
            Stop-SettingsApp
            Write-Settings '{ "helloDone": true, "language": "english" }'
            Start-SettingsApp | Out-Null
            SNav 'persona'
            Start-Sleep -Milliseconds 500
            if ((Text64 (SKv 'state').h1_64) -ne "Sahar's personality") { throw "h1: $(Text64 (SKv 'state').h1_64)" }
            if ((SText '#persona-restore') -ne 'Bring back the original') { throw "restore: $(SText '#persona-restore')" }
            Capture 'app-persona-en'
        }
        # ---- 0.22 «قلبها» (heart H1, spec 2026-11-30 heart §8) ----
        $heartFile = Join-Path (Split-Path $script:SettingsFile) 'heart.json'
        Step 'heart: «قلبها» shows her feelings, mood, needs and «ليش؟» (event names only), light and dark' {
            Stop-SettingsApp
            Stop-Engine
            Remove-Item $heartFile -ErrorAction SilentlyContinue
            Write-Settings '{ "helloDone": true }'
            Start-Engine
            Kva 'heart-test' '{"on":"true","hold_ms":"300"}' | Out-Null
            Post 'celebrate' | Out-Null
            foreach ($n in 'talked', 'played', 'task.done', 'poked') { Kva 'heart-post' ('{"name":"' + $n + '"}') | Out-Null }
            $k = Kv 'heart'
            if ($k.dominant -ne 'joy') { throw "dominant: $($k.dominant)" }
            if ($k.reasons -notmatch '(^|,)celebrate,talked,played,task\.done,poked$') { throw "reasons: $($k.reasons)" }
            Start-SettingsApp | Out-Null
            [Mouse]::Move([int]$Work.Right - 2, [int]$Work.Bottom - 2)
            SNav 'heart'
            Start-Sleep -Milliseconds 700
            if ((Text64 (SKv 'state').h1_64) -ne 'قلبها') { throw "h1: $(Text64 (SKv 'state').h1_64)" }
            if (Js "!!document.getElementById('heart-off')") { throw 'the page says she is off while she runs' }
            if (-not (Js "!!document.getElementById('heart-f-joy')")) { throw 'no joy bar' }
            if ([int](Js "document.querySelectorAll('[id^=heart-why-]').length") -lt 5) { throw "«ليش؟» rows: $(Js "document.querySelectorAll('[id^=heart-why-]').length")" }
            if ((SText '#heart-why-0 .label') -ne 'نكشتني') { throw "newest reason: $(SText '#heart-why-0 .label')" }
            if ([int](Js "document.querySelectorAll('[id^=heart-sens-][role=radiogroup]').length") -ne 6) { throw 'six sensitivity rows' }
            if ((Js "document.querySelector('#heart-sens-warm [aria-checked=true]').dataset.index") -ne '1') { throw 'sensitivity is not 1 by default' }
            foreach ($theme in 'light', 'dark') {
                SOk 'emulate' ('{"theme":"' + $theme + '"}')
                Wait-Until { (SKv 'state').theme -eq $theme } 3000 "the page is not $theme"
                Start-Sleep -Milliseconds 500
                Capture "app-heart-$theme"
                # Below the fold: the mood, the needs, «ليش؟» and the sensitivities.
                SOk 'eval' ('{"code64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("document.getElementById('heart-why').scrollIntoView({ block: 'start' }); true")) + '"}')
                Start-Sleep -Milliseconds 300
                Capture "app-heart-why-$theme"
                SOk 'eval' ('{"code64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("document.querySelector('.main').scrollTop = 0; true")) + '"}')
            }
            if ((Js "document.querySelector('#page').textContent.includes('null')")) { throw 'the page shows «null»' }
            SOk 'emulate' '{"theme":""}'
            # Her face while the page shows her joy: the heart's face rests on her once the event's face is gone.
            Wait-Until { (Kv 'heart').expression -in @('laughing','singing') } 12000 'the joy face did not rest on her'
            $st = State
            $full = Screenshot 'heart-face-screen.png'
            Crop-Rect $full ([int]$st.x - 70) ([int]$st.y - 70) ([int]$st.width + 140) ([int]$st.height + 140) (Join-Path $Out 'app-heart-face-joy.png')
        }
        Step 'heart: a sensitivity reaches her heart (and heart.json); «روقي» calms her' {
            SClick '#heart-sens-heat-0'
            Wait-Until { (Test-Path $heartFile) -and ((Get-Content $heartFile -Raw -Encoding UTF8) | ConvertFrom-Json).sensitivity.heat -eq 0 } 4000 'heat=0 not saved'
            SClick '#heart-calm'
            Wait-Until { (SText '#heart-status') -match 'روّقت' } 3000 'the calm line'
            $k = Kv 'heart'
            if ($k.heartFace -ne '-' -or $k.reasons -notmatch 'calm$') { throw "after «روقي»: face=$($k.heartFace) reasons=$($k.reasons)" }
            Wait-Until { (Kv 'heart').expression -eq 'idle' } 3000 'her idle face did not come back'
            SOk 'emulate' '{"theme":"light"}'
            Start-Sleep -Milliseconds 500
            Capture 'app-heart-calm-light'
            SOk 'emulate' '{"theme":""}'
            $text = Js "document.querySelector('main').textContent"
            if ($text -match '\\|\.json|\.exe|SENTINEL') { throw 'the page shows a path, a file or a text' }
        }
        Step 'heart: she is off — the page reads heart.json and says so' {
            Stop-SettingsApp
            Stop-Engine
            Start-SettingsApp | Out-Null
            SNav 'heart'
            Start-Sleep -Milliseconds 600
            if (-not (Js "!!document.getElementById('heart-off')")) { throw 'no «she is off» note' }
            if ((Js "document.querySelector('#heart-sens-heat [aria-checked=true]').dataset.index") -ne '0') { throw 'the saved sensitivity is not read back' }
            Capture 'app-heart-off-light'
        }
    }
    finally {
        Stop-SettingsApp
        Stop-Engine
        Remove-Item (Join-Path (Split-Path $script:SettingsFile) 'heart.json') -ErrorAction SilentlyContinue
        Remove-Item $personaFile -ErrorAction SilentlyContinue
        if ($kept) { Set-Content -Path $script:SettingsFile -Value $kept -Encoding UTF8 } else { Remove-Item $script:SettingsFile -ErrorAction SilentlyContinue }
    }
}

# ---- 0.16 the Quran bar (spec §10; owner rulings 5 and 7): the tag, the bar in light and dark, every control, resume ----
function QBar([string]$argsJson = '{}') { Kva 'quran-bar' $argsJson }
function QWait([string]$state, [int]$ms) {
    $deadline = (Get-Date).AddMilliseconds($ms)
    do { $q = Kv 'debug-quran'; if ($q.state -eq $state) { return $q }; Start-Sleep -Milliseconds 150 } while ((Get-Date) -lt $deadline)
    throw "quran: state $($q.state), want $state"
}
function QButton($b, [string]$id) { ($b.buttons -split ';' | Where-Object { $_ -like "${id}:*" }) -replace '^[^:]+:', '' }
function Near-ColourBar($p, [string]$hex, [int]$tol, [string]$what) {
    $want = [System.Drawing.ColorTranslator]::FromHtml($hex)
    $d = [math]::Abs($p.R - $want.R) + [math]::Abs($p.G - $want.G) + [math]::Abs($p.B - $want.B)
    Write-Host "    $what pixel $($p.R),$($p.G),$($p.B) vs $hex (diff $d)"
    if ($d -gt $tol) { throw "${what}: $($p.R),$($p.G),$($p.B) is not $hex" }
}
function Shot-Bar([string]$name) {
    $b = QBar
    $r = Rect4 $b.bar
    $st = State
    $shot = Screenshot "$name-screen.png"
    $top = [math]::Min([int]$st.y - 10, $r.y - 30)
    Crop-Rect $shot ($r.x - 40) $top ($r.w + 80) ($r.y + $r.h + 56 - $top) (Join-Path $Out "$name.png")
    $shot
}

function Stage-QuranBar {
    $accent = @{ light = '#5B47C4'; dark = '#B6A9FF' }
    $sunken = @{ light = '#ECEAF2'; dark = '#1C1A20' }
    foreach ($theme in @('light', 'dark')) {
        Step "the Quran tag and the bar: playing, paused, opening, failed ($theme)" {
            Stop-Engine
            Write-Settings ('{ "helloDone": true, "appearance": "' + $theme + '" }')
            $script:qWin = Start-TestWindow "scene-$theme"
            Start-Engine @('--quran-base', 'http://127.0.0.1:9/')
            Send '{"type":"cmd","name":"motion","args":{"kind":"Hover"}}' | Out-Null
            Pose-Body ([int]($Work.Width * 0.5)) ([int]($Work.Height * 0.2)) | Out-Null
            [Mouse]::Move(5, 5)
            $dpi = [double](Info).dpi
            # Al-Kahf by the stand-in player, 43:10 long (as the board).
            Send '{"type":"cmd","name":"quran-play","args":{"surah":"18","reciter":"ar.alafasy","fake":"2590"}}' | Out-Null
            QWait 'playing' 4000 | Out-Null
            Start-Sleep -Milliseconds 1200
            $a = Acts
            if ($a.front -ne 'Quran' -or $a.tagShown -ne 'true') { throw "the Quran tag: front=$($a.front) shown=$($a.tagShown)" }
            $t = Rect4 $a.tag
            $st = State
            $shot = Screenshot "quran-tag-$theme-screen.png"
            Crop-Rect $shot ($t.x - 40) ([int]$st.y - 10) ($t.w + 80) ($t.y + $t.h + 34 - ([int]$st.y - 10)) (Join-Path $Out "app-quran-tag-$theme.png")
            # Open it, as a click on the tag does; the tag hides while the bar shows.
            $b = QBar '{"op":"open"}'
            Start-Sleep -Milliseconds 500
            $b = QBar '{"op":"press","id":"Track","fill":"0.2795"}'   # 12:04 of 43:10
            Start-Sleep -Milliseconds 300
            $b = QBar
            if ($b.open -ne 'true' -or $b.shown -ne 'true' -or $b.state -ne 'Playing') { throw "bar: open=$($b.open) shown=$($b.shown) state=$($b.state)" }
            if ((Acts).tagShown -ne 'false') { throw 'the tag stayed under the open bar' }
            $q = Kv 'debug-quran'
            if ([math]::Abs([double]$q.position - 724) -gt 3) { throw "seek on the track: $($q.position) s, want 724" }
            $r = Rect4 $b.bar
            if ([math]::Abs($r.w - 340 * $dpi) -gt 2 -or [math]::Abs($r.h - 154 * $dpi) -gt 2) { throw "bar size $($b.bar) at dpi $dpi" }
            if ($r.y -lt [int]$st.y) { throw "the bar is above her ($($b.bar))" }
            if ($r.x -lt $Work.Left -or $r.x + $r.w -gt $Work.Right -or $r.y + $r.h -gt $Work.Bottom) { throw "the bar $($b.bar) leaves the work area" }
            QBar '{"op":"hover","id":"none"}' | Out-Null
            Start-Sleep -Milliseconds 300
            $shot = Shot-Bar "app-quran-bar-playing-$theme"
            # RTL: the fill grows from the right edge of the track (x 60..280 DIP, y 72).
            $y = [int]($r.y + 72 * $dpi)
            Near-ColourBar (Pixel $shot ([int]($r.x + 255 * $dpi)) $y) $accent[$theme] 60 'filled (right) track'
            Near-ColourBar (Pixel $shot ([int]($r.x + 100 * $dpi)) $y) $sunken[$theme] 60 'empty (left) track'
            Assert-NoCover "quran bar ($theme)"
            # Paused: «كمّل», «· واقفة», and where he is is kept (ruling 5).
            QBar '{"op":"press","id":"Toggle"}' | Out-Null
            $q = QWait 'paused' 2000
            Start-Sleep -Milliseconds 300
            Shot-Bar "app-quran-bar-paused-$theme" | Out-Null
            if ($q.resume -notmatch '^18:72\d$') { throw "resume kept on pause: $($q.resume)" }
            $s = Setting 'quranResume'
            if ($s.surah -ne 18 -or $s.reciter -ne 'ar.alafasy' -or [math]::Abs($s.seconds - 724) -gt 3) { throw "settings.json quranResume: $($s | ConvertTo-Json -Compress)" }
            # Opening: the controls are faint and the times dashes.
            Send '{"type":"cmd","name":"quran-play","args":{"surah":"18","reciter":"ar.alafasy","fake":"2590","openms":"8000"}}' | Out-Null
            QWait 'opening' 2000 | Out-Null
            $b = QBar '{"op":"open"}'
            Start-Sleep -Milliseconds 500
            $b = QBar
            if ($b.state -ne 'Opening' -or (QButton $b 'Toggle') -notlike '*:off') { throw "opening: state=$($b.state) toggle=$(QButton $b 'Toggle')" }
            Shot-Bar "app-quran-bar-opening-$theme" | Out-Null
            # Failed (no network): her line, «جرّب كمان مرة» and «سكّر»; the bar stays open for them.
            Send '{"type":"cmd","name":"quran-play","args":{"surah":"18","reciter":"ar.alafasy"}}' | Out-Null
            QWait 'failed' 25000 | Out-Null
            Start-Sleep -Milliseconds 500
            $b = QBar
            if ($b.open -ne 'true' -or $b.state -ne 'Failed') { throw "failed: open=$($b.open) state=$($b.state)" }
            if ((QButton $b 'Retry') -notlike '*:on' -or (QButton $b 'Dismiss') -notlike '*:on') { throw "failed buttons: $($b.buttons)" }
            if ([math]::Abs((Rect4 $b.bar).h - 142 * $dpi) -gt 2) { throw "failed bar height $($b.bar)" }
            Shot-Bar "app-quran-bar-failed-$theme" | Out-Null
            QBar '{"op":"press","id":"Dismiss"}' | Out-Null
            Start-Sleep -Milliseconds 400
            if ((QBar).open -ne 'false') { throw '«سكّر» did not close the bar' }
            Stop-Process -Id $script:qWin.Id -ErrorAction SilentlyContinue
        }
    }
    Step 'the controls: ±10 s clamps, the keys follow the screen, surahs step and stop at the ends' {
        Send '{"type":"cmd","name":"quran-play","args":{"surah":"112","reciter":"ar.alafasy","fake":"120"}}' | Out-Null
        QWait 'playing' 4000 | Out-Null
        QBar '{"op":"open"}' | Out-Null
        QBar '{"op":"press","id":"Back10"}' | Out-Null
        if ([double](Kv 'debug-quran').position -gt 1.5) { throw "back 10 s from the start did not clamp at 0: $((Kv 'debug-quran').position)" }
        QBar '{"op":"press","id":"Forward10"}' | Out-Null
        $p = [double](Kv 'debug-quran').position
        if ($p -lt 9.5 -or $p -gt 12) { throw "forward 10 s: $p" }
        QBar '{"op":"key","vk":"37"}' | Out-Null   # ← is forward in RTL
        $p2 = [double](Kv 'debug-quran').position
        if ($p2 - $p -lt 9.5 -or $p2 - $p -gt 11.5) { throw "← moved $($p2 - $p) s, want +10" }
        QBar '{"op":"key","vk":"39"}' | Out-Null   # → is back
        $p3 = [double](Kv 'debug-quran').position
        if ($p2 - $p3 -lt 8.5 -or $p2 - $p3 -gt 10.5) { throw "→ moved $($p3 - $p2) s, want -10" }
        QBar '{"op":"press","id":"Track","fill":"0.995"}' | Out-Null
        QBar '{"op":"press","id":"Forward10"}' | Out-Null   # past the end: clamped, then it ends by itself
        QWait 'ended' 3000 | Out-Null
        Start-Sleep -Milliseconds 400
        if ((QBar).open -ne 'false') { throw 'the bar stayed after the surah ended' }
        Send '{"type":"cmd","name":"quran-play","args":{"surah":"113","reciter":"ar.alafasy","fake":"120"}}' | Out-Null
        QWait 'playing' 4000 | Out-Null
        QBar '{"op":"open"}' | Out-Null
        QBar '{"op":"key","vk":"37","ctrl":"true"}' | Out-Null   # Ctrl+← the next surah
        $q = QWait 'playing' 4000
        if ($q.surah -ne '114') { throw "Ctrl+← went to $($q.surah), want 114" }
        $b = QBar
        if ((QButton $b 'NextSurah') -notlike '*:off' -or (QButton $b 'PrevSurah') -notlike '*:on') { throw "at 114: $($b.buttons)" }
        QBar '{"op":"press","id":"NextSurah"}' | Out-Null
        if ((Kv 'debug-quran').surah -ne '114') { throw 'next surah went past 114' }
        QBar '{"op":"key","vk":"39","ctrl":"true"}' | Out-Null   # Ctrl+→ the surah before
        $q = QWait 'playing' 4000
        if ($q.surah -ne '113') { throw "Ctrl+→ went to $($q.surah), want 113" }
        QBar '{"op":"key","vk":"32"}' | Out-Null   # Space
        QWait 'paused' 1000 | Out-Null
        QBar '{"op":"key","vk":"32"}' | Out-Null
        QWait 'playing' 1000 | Out-Null
        QBar '{"op":"key","vk":"27"}' | Out-Null   # Esc folds it back into the tag
        Start-Sleep -Milliseconds 400
        if ((QBar).open -ne 'false') { throw 'Esc did not fold the bar' }
        if ((Kv 'debug-quran').state -ne 'playing') { throw 'Esc stopped the recitation' }
        Wait-Until { (Acts).tagShown -eq 'true' } 2000 'the tag back after the bar folded'
    }
    Step 'a stream that cannot seek: ±10 s and the track are off; the bar folds after 6 s idle; × stops' {
        Send '{"type":"cmd","name":"quran-play","args":{"surah":"1","reciter":"ar.alafasy","fake":"60","noseek":"true"}}' | Out-Null
        QWait 'playing' 4000 | Out-Null
        $b = QBar '{"op":"open"}'
        foreach ($id in 'Back10', 'Forward10', 'Track', 'PrevSurah') { if ((QButton $b $id) -notlike '*:off') { throw "$id is on: $($b.buttons)" } }
        if ((QButton $b 'Toggle') -notlike '*:on') { throw 'play/pause is off without seeking' }
        QBar '{"op":"idle"}' | Out-Null
        Start-Sleep -Milliseconds 700
        if ((QBar).open -ne 'false') { throw 'the bar did not fold after 6 s idle' }
        QBar '{"op":"open"}' | Out-Null
        QBar '{"op":"press","id":"Close"}' | Out-Null
        Start-Sleep -Milliseconds 400
        $q = Kv 'debug-quran'
        if ($q.playing -ne 'false' -or $q.state -ne 'stopped') { throw "× did not stop: $($q.state)" }
        if ((QBar).open -ne 'false') { throw '× did not close the bar' }
        Wait-Until { (Acts).front -ne 'Quran' } 2000 'the Quran tag gone after stop'
    }
    Step 'resume (ruling 5): stop keeps the place, «كمّل» starts there, the end forgets it' {
        Send '{"type":"cmd","name":"quran-play","args":{"surah":"36","reciter":"ar.husary","fake":"1000"}}' | Out-Null
        QWait 'playing' 4000 | Out-Null
        QBar '{"op":"open"}' | Out-Null
        QBar '{"op":"press","id":"Track","fill":"0.5"}' | Out-Null
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Send '{"type":"cmd","name":"menu-press","args":{"id":"listen"}}' | Out-Null
        Send '{"type":"cmd","name":"menu-press","args":{"id":"quran-stop"}}' | Out-Null
        $q = QWait 'stopped' 2000
        $s = Setting 'quranResume'
        if ($s.surah -ne 36 -or $s.reciter -ne 'ar.husary' -or [math]::Abs($s.seconds - 500) -gt 3) { throw "kept on stop: $($s | ConvertTo-Json -Compress)" }
        Send '{"type":"cmd","name":"quran-play","args":{"surah":"36","reciter":"ar.husary","fake":"1000","resume":"true"}}' | Out-Null
        QWait 'playing' 4000 | Out-Null
        Start-Sleep -Milliseconds 300
        $p = [double](Kv 'debug-quran').position
        if ([math]::Abs($p - 500) -gt 4) { throw "«كمّل» started at $p s, want 500" }
        # Review I6: a stream that opens unable to seek cannot go on from 500 s — and its early place never erases it.
        Send '{"type":"cmd","name":"quran-play","args":{"surah":"36","reciter":"ar.husary","fake":"1000","resume":"true","noseek":"true"}}' | Out-Null
        QWait 'playing' 4000 | Out-Null
        Start-Sleep -Seconds 7   # past the first seconds, where a place is worth keeping
        Send '{"type":"cmd","name":"menu-open"}' | Out-Null
        Send '{"type":"cmd","name":"menu-press","args":{"id":"listen"}}' | Out-Null
        Send '{"type":"cmd","name":"menu-press","args":{"id":"quran-stop"}}' | Out-Null
        QWait 'stopped' 2000 | Out-Null
        if ([math]::Abs((Setting 'quranResume').seconds - 500) -gt 3) { throw "an unseekable start wrote over his place: $((Setting 'quranResume') | ConvertTo-Json -Compress)" }
        # From the start when asked (resume false), and the place is still there for the next pick.
        Send '{"type":"cmd","name":"quran-play","args":{"surah":"36","reciter":"ar.husary","fake":"1000","resume":"false"}}' | Out-Null
        QWait 'playing' 4000 | Out-Null
        if ([double](Kv 'debug-quran').position -gt 3) { throw 'resume false did not start from the beginning' }
        if ((Setting 'quranResume').seconds -lt 495) { throw "the kept place moved: $((Setting 'quranResume') | ConvertTo-Json -Compress)" }
        # A plain pick of the surah (the picker's rows, resume not given) goes on from his place too.
        Send '{"type":"cmd","name":"quran-play","args":{"surah":"36","reciter":"ar.husary","fake":"1000"}}' | Out-Null
        QWait 'playing' 4000 | Out-Null
        Start-Sleep -Milliseconds 300
        if ([math]::Abs([double](Kv 'debug-quran').position - 500) -gt 4) { throw "a plain pick did not go on from 500 s: $((Kv 'debug-quran').position)" }
        # Another reciter does not take his place.
        Send '{"type":"cmd","name":"quran-play","args":{"surah":"36","reciter":"ar.alafasy","fake":"1000","resume":"true"}}' | Out-Null
        QWait 'playing' 4000 | Out-Null
        if ([double](Kv 'debug-quran').position -gt 3) { throw 'another reciter resumed his place' }
        Send '{"type":"cmd","name":"quran-play","args":{"surah":"36","reciter":"ar.husary","fake":"20","resume":"true"}}' | Out-Null
        QWait 'ended' 30000 | Out-Null
        Start-Sleep -Milliseconds 500
        if ((Setting 'quranResume') -and (Setting 'quranResume').surah -eq 36) { throw 'the place stayed after the surah ended' }
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw
        foreach ($word in 'الكهف', 'يس', 'الحصري', 'العفاسي') { if ($log -match [regex]::Escape($word)) { throw "the log names '$word'" } }
    }
    Stop-Engine
}

try {
    foreach ($s in $Stage) {
        Write-Host "=== stage $s"
        switch ($s) {
            'smoke' { Stage-Smoke }
            'idle' { Stage-Idle }
            'gallery' { Stage-Gallery }
            'motion' { Stage-Motion }
            'events' { Stage-Events }
            'perf' { Stage-Perf }
            'life' { Stage-Life }
            'menu' { Stage-Menu }
            'senses' { Stage-Senses }
            'prayer' { Stage-Prayer }
            'games' { Stage-Games }
            'shell' { Stage-Shell }
            'face' { Stage-Face }
            'settings' { Stage-Settings }
            'activities' { Stage-Activities }
            'mind' { Stage-Mind }
            'install' { Stage-Install }
            'look' { Stage-Look }
            'door' { Stage-Door }
            'diag' { Stage-Diag }
            'mindeval' { Stage-MindEval }
            'bubble' { Stage-Bubble }
            'persona' { Stage-Persona }
            'quranbar' { Stage-QuranBar }
            'voice' { Stage-Voice }
            'eyes' { Stage-Eyes }
            'journal' { Stage-Journal }
            'jarvis' { Stage-Jarvis }
            'learn' { Stage-Learn }
            'reach' { Stage-Reach }
            'find' { Stage-Find }
        }
    }
}
finally {
    if ($script:engine -and -not $script:engine.HasExited) { $script:engine.Kill() }
    Save-Log
}

if ($script:failures.Count) {
    Write-Host "`n$($script:failures.Count) failure(s):"
    $script:failures | ForEach-Object { Write-Host "  $_" }
    exit 1
}
Write-Host "`nstages '$($Stage -join ',')' passed"
