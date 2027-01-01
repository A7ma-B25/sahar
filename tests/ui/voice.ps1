# 0.23 stage 'voice' (Mark I-a; dot-sourced by run.ps1 after mind-tools.ps1 and look.ps1, uses their helpers). Her ear and
# her hands on a real Windows desktop, with no microphone and no real API: a WAV file through the test pipe stands in for
# the mic (tests/ui/fixtures, espeak-ng Arabic), tests/ui/fake_tools.py on 127.0.0.1 stands in for Groq's Whisper and
# Orpheus, the scripted fake brain decides, and test mode records every launch instead of doing it. Proves: the bundled
# whisper.cpp server runs the pinned model on this machine; nothing goes to Groq before «سحر»; the spec's scene («سحر …
# افتحي كروم وابحثي عن أسعار اللابتوبات» → her search opens → her reply spoken); the hotkey (a real key press) opens her ear
# with the «عم اسمع» face and ring, and a second press closes it; file.find → file.open of a found file, never an .exe;
# «صوتي وسمعي» in light and dark; logs without his words, file names or the key.

function Vo-Fake([string]$path, [string]$method = 'GET') {
    Invoke-RestMethod -Method $method -Uri "http://127.0.0.1:$($script:voPort)$path" -NoProxy -TimeoutSec 5
}
function Vo-Count([string]$route) { $c = (Vo-Fake '/_stats').counts; if ($c.PSObject.Properties[$route]) { [int]$c.$route } else { 0 } }
function Vo-Voice {
    $k = Kv 'debug-voice'
    $j = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($k.json64))
    @{ ear = $k.ear; speaking = $k.speaking; sentences = [int]$k.sentences; status = $(if ($j -and $j -ne 'null') { $j | ConvertFrom-Json } else { $null }) }
}
function Vo-Hands { [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String((Kv 'debug-hands').record64)) -split "`n" | Where-Object { $_ } }
function Vo-Feed([string]$file, [string]$kind) {
    $path = (Resolve-Path (Join-Path $PSScriptRoot "fixtures\$file")).Path
    Send ('{"type":"cmd","name":"voice-feed","args":{"path":' + ($path | ConvertTo-Json) + ',"kind":"' + $kind + '"}}') | Out-Null
}
# CI 46415201808: the next step starts only after the last file was fed and what it started ended.
function Vo-FeedDone([int]$ms = 120000) {
    Wait-Until { $s = (Vo-Voice).status; $s -and $s.test -and $s.test.feeding -eq $false } $ms 'the test file was not fed to the end'
}
function Vo-Key([byte[]]$keys = (0x11, 0x20)) {
    # A real key press (Ctrl+Space unless said) through Windows' input (RegisterHotKey sees it whatever window is in front).
    Add-Type -TypeDefinition 'public static class VoKeys { [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, System.UIntPtr extra); }' -ErrorAction SilentlyContinue
    foreach ($k in $keys) { [VoKeys]::keybd_event($k, 0, 0, [UIntPtr]::Zero) }
    Start-Sleep -Milliseconds 60
    [array]::Reverse($keys)
    foreach ($k in $keys) { [VoKeys]::keybd_event($k, 0, 2, [UIntPtr]::Zero) }
}
# What the text box of a test window holds (WM_GETTEXT crosses processes).
Add-Type -TypeDefinition @"
public static class VoBox {
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern System.IntPtr FindWindowEx(System.IntPtr parent, System.IntPtr after, string cls, string title);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern System.IntPtr SendMessage(System.IntPtr h, uint msg, System.IntPtr max, System.Text.StringBuilder s);
    public static string Text(System.IntPtr window) { var b = new System.Text.StringBuilder(4096); SendMessage(FindWindowEx(window, System.IntPtr.Zero, null, null), 0x000D, (System.IntPtr)4096, b); return b.ToString(); }
}
"@
function Vo-Her([string]$name) {
    $st = State
    $full = Screenshot "$name-screen.png"
    Crop $full ([int]($st.x + $st.width / 2)) ([int]($st.y + $st.height / 2)) ([int]([Math]::Max($st.width, $st.height) * 2.2)) (Join-Path $Out "$name.png")
    Remove-Item $full -ErrorAction SilentlyContinue
}

function Stage-Voice {
    Stop-Engine
    $kept = Settings-Json
    $script:voHome = Join-Path $env:TEMP ("sahar-voice-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path (Join-Path $voHome 'models'), (Join-Path $voHome 'ear') | Out-Null
    $ear = Join-Path $PSScriptRoot '..\..\artifacts\mind\ear'
    if (Test-Path $ear) { Copy-Item (Join-Path $ear '*') (Join-Path $voHome 'ear') }
    $script:voPort = Get-Random -Minimum 20000 -Maximum 40000
    $fake = Start-Process -FilePath python -ArgumentList '-I', "`"$PSScriptRoot\fake_tools.py`"", '--port', $voPort -PassThru -WindowStyle Hidden
    $act = { param($tool, $a, $next = 'done', $say = '') '{"actions":[{"tool":"' + $tool + '","args":' + $a + ',"why":"طلب"}],"next":"' + $next + '","say":"' + $say + '","mood":null,"remember":[]}' }
    $lines = @(
        (& $act 'web.search' '{"query":"أسعار اللابتوبات"}' 'done' 'فتحتلك البحث 🔎. شو كمان بدك؟'),
        (& $act 'file.find' '{"name":"sahar-ci-find"}' 'need-results'),
        (& $act 'file.open' '{"id":"f1"}'),
        (& $act 'file.find' '{"name":"sahar-ci-find"}' 'need-results'),
        (& $act 'file.open' '{"id":"f2"}')
    ) + (1..20 | ForEach-Object { '{"actions":[],"next":"done","say":"تمام","mood":null,"remember":[]}' })
    $lines += '#which ضل بالبطارية|{"k":"ask-computer","t":"system.battery"}'
    $script_ = Join-Path $voHome 'script.txt'
    $lines | Set-Content -Path $script_ -Encoding UTF8
    $docs = [Environment]::GetFolderPath('MyDocuments')
    # (never a local named like run.ps1's engine path: PowerShell names are case-insensitive and Start-Engine reads it)
    $findExe = Join-Path $docs 'sahar-ci-find.exe'
    $findTxt = Join-Path $docs 'sahar-ci-find.txt'
    Set-Content -Path $findExe -Value 'not a program' -Encoding UTF8
    Start-Sleep -Milliseconds 1100
    Set-Content -Path $findTxt -Value 'a found file' -Encoding UTF8   # the newer one: f1
    $env:SAHAR_MIND_HOME = $voHome
    $env:SAHAR_MIND_SCRIPT = $script_
    $env:SAHAR_MIND_ONLINE_BASE = "http://127.0.0.1:$voPort"
    try {
        Step 'voice: the fakes are up (127.0.0.1 only), her ear files are pinned and in place' {
            Wait-Until { try { Vo-Fake '/_stats' | Out-Null; $true } catch { $false } } 40000 'fake_tools.py did not start'
            if (-not (Test-Path (Join-Path (Split-Path $Exe) 'runtime\whisper\whisper-server.exe'))) { throw 'no runtime\whisper\whisper-server.exe beside the engine' }
            foreach ($f in 'ggml-small-q5_1.bin', 'ggml-silero-v6.2.0.bin') { if (-not (Test-Path (Join-Path $voHome "ear\$f"))) { throw "no ear\$f" } }
        }
        Step 'voice: the wake word on, her ear waits for «سحر»; the Groq key goes in her box' {
            Write-Settings '{ "helloDone": true, "mindEnabled": true, "mindOnlineConsent": true, "mindChatBrain": "local", "mindInitiative": "Off", "voiceWake": true, "voiceHotkey": "Ctrl+Space" }'
            Start-Engine
            Send '{"type":"cmd","name":"mind-test-fake","args":{"on":"false","askSeconds":"20"}}' | Out-Null
            Send ('{"type":"cmd","name":"mind-online","args":{"op":"key","provider":"groq","key64":"' + (T64 'good-groq') + '"}}') | Out-Null
            Wait-Until { (Vo-Voice).ear -eq 'waiting' } 30000 'her ear is not waiting for «سحر»'
        }
        Step 'voice: nothing leaves the PC before «سحر» (his words without her name stay here)' {
            $before = Vo-Count '/groq/audio/transcriptions'
            Vo-Feed 'voice-noname.wav' 'none'
            Wait-Until { $s = (Vo-Voice).status; $s -and $s.test.checks -ge 1 } 90000 'the local wake check did not run'
            Start-Sleep -Seconds 3
            if ((Vo-Count '/groq/audio/transcriptions') -ne $before) { throw 'his words went to Groq before «سحر»' }
            if ((Vo-Voice).ear -ne 'waiting') { throw "her ear woke without her name: $((Vo-Voice).ear)" }
            Vo-FeedDone
            if ((Vo-Count '/groq/audio/transcriptions') -ne $before) { throw 'his words went to Groq before «سحر»' }
        }
        Step 'voice: the bundled whisper.cpp runs the pinned model on this PC (local text came back)' {
            Vo-Feed 'voice-noname.wav' 'wake+local'
            Wait-Until { $s = (Vo-Voice).status; $s -and $s.test.local -ge 0 } 90000 'local whisper gave no text'
            Vo-FeedDone
            Wait-Until { (Vo-Voice).ear -eq 'waiting' } 60000 'her ear did not go back to waiting'
        }
        Step 'voice: the scene — «سحر» … «افتحي كروم وابحثي عن أسعار اللابتوبات» → her search opens, her reply is spoken' {
            $sttBefore = Vo-Count '/groq/audio/transcriptions'
            $speechBefore = Vo-Count '/groq/audio/speech'
            Vo-Feed 'voice-wake.wav' 'wake'
            Wait-Until { (Vo-Voice).ear -in 'listening', 'understanding' } 30000 'her ear did not open after «سحر»'
            Wait-Until { (Vo-Count '/groq/audio/transcriptions') -gt $sttBefore } 60000 'his words did not go to Groq after «سحر»'
            Wait-Until { @(Vo-Hands | Where-Object { $_ -like 'search:https://www.google.com/search?q=*' }).Count -ge 1 } 60000 'her search did not open'
            Wait-Until { (Vo-Count '/groq/audio/speech') -gt $speechBefore } 60000 'her reply was not spoken'
            $v = Vo-Voice
            if ($v.sentences -lt 1) { throw "no sentence went to her voice: $($v.sentences)" }
            if ((Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw) -notmatch 'mind: ran web\.search ok') { throw 'web.search did not run' }
            Vo-FeedDone
        }
        Step 'voice: the hotkey (a real Ctrl+Space) opens her ear — «عم اسمع» face and ring — and a second press closes it' {
            Wait-Until { (Vo-Voice).ear -eq 'waiting' } 60000 'her ear did not go back to waiting'
            Vo-Key
            Wait-Until { (Vo-Voice).ear -eq 'listening' } 10000 'the hotkey did not open her ear'
            Wait-Until { (State).expression -eq 'notification' } 5000 "no listening face: $((State).expression)"
            Start-Sleep -Milliseconds 900
            Vo-Her 'voice-listening'
            Vo-Key
            Wait-Until { (Vo-Voice).ear -eq 'waiting' } 10000 'the second press did not close her ear'
            Wait-Until { (State).expression -ne 'notification' } 5000 'the listening face stayed'
            Vo-Her 'voice-waiting'
        }
        Step 'voice: dictation (a real Ctrl+Alt+D): his words are understood here and written where he is; no Groq, no recording, no turn, the clipboard as it was' {
            Wait-Until { (Vo-Voice).ear -eq 'waiting' } 60000 'her ear is not waiting'
            $groq = Vo-Count '/groq/audio/transcriptions'
            $recs = @(Get-ChildItem (Join-Path $voHome 'voice') -Filter 'rec-*' -ErrorAction SilentlyContinue).Count
            $sentences = (Vo-Voice).sentences
            Set-Clipboard -Value 'his own clipboard'
            Vo-Key 0x11, 0x12, 0x44
            Wait-Until { (Vo-Voice).ear -eq 'listening' } 10000 'the dictation key did not open her ear'
            Vo-Feed 'voice-noname.wav' 'none'
            Start-Sleep -Seconds 1
            Vo-FeedDone
            if ((Vo-Voice).ear -ne 'listening') { throw "a pause ended his dictation: $((Vo-Voice).ear)" }
            Vo-Key 0x11, 0x12, 0x44
            Wait-Until { @(Vo-Hands | Where-Object { $_ -like 'dictate:*' }).Count -eq 1 } 90000 'his words were not written'
            Wait-Until { (Vo-Voice).ear -eq 'waiting' } 10000 'her ear did not go back to waiting'
            if ((Vo-Count '/groq/audio/transcriptions') -ne $groq) { throw 'his dictation went to Groq' }
            if (@(Get-ChildItem (Join-Path $voHome 'voice') -Filter 'rec-*' -ErrorAction SilentlyContinue).Count -ne $recs) { throw 'his dictation was kept' }
            if ((Vo-Voice).sentences -ne $sentences -or (Kv 'debug-autonomy').chatTurn -ne '-') { throw 'his dictation reached her as a request' }
            if ((Get-Clipboard -Raw).Trim() -ne 'his own clipboard') { throw 'his clipboard was touched' }
            # pressed and nothing said: she says so, and nothing is written
            Vo-Key 0x11, 0x12, 0x44
            Wait-Until { (Vo-Voice).ear -eq 'listening' } 10000 'the dictation key did not open her ear again'
            Vo-Key 0x11, 0x12, 0x44
            Wait-Until { (Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw) -match 'voice: dictation not written \(empty\)' } 20000 'an empty dictation was not told'
            if (@(Vo-Hands | Where-Object { $_ -like 'dictate:*' }).Count -ne 1) { throw 'something was written for nothing said' }
        }
        Step 'voice: a microphone muted in Windows — told once while she waits for «سحر», at once at both keys; open again, she listens' {
            $log = Join-Path $env:LOCALAPPDATA 'Sahar\engine.log'
            $told = { @(Select-String -Path $log -Pattern 'voice: told him the microphone is muted').Count }
            # 61 s of silence, as a muted microphone gives: 16 kHz mono PCM16
            $quiet = Join-Path $voHome 'quiet.wav'
            $n = 61 * 32000
            $head = [Text.Encoding]::ASCII.GetBytes('RIFF') + [BitConverter]::GetBytes([int](36 + $n)) + [Text.Encoding]::ASCII.GetBytes('WAVEfmt ') + [BitConverter]::GetBytes([int]16) +
                [BitConverter]::GetBytes([int16]1) + [BitConverter]::GetBytes([int16]1) + [BitConverter]::GetBytes([int]16000) + [BitConverter]::GetBytes([int]32000) + [BitConverter]::GetBytes([int16]2) + [BitConverter]::GetBytes([int16]16) +
                [Text.Encoding]::ASCII.GetBytes('data') + [BitConverter]::GetBytes([int]$n)
            [IO.File]::WriteAllBytes($quiet, [byte[]]($head + (New-Object byte[] $n)))
            $feed = { Send ('{"type":"cmd","name":"voice-feed","args":{"path":' + ($quiet | ConvertTo-Json) + ',"kind":"none"}}') | Out-Null; Start-Sleep -Seconds 1; Vo-FeedDone }
            Wait-Until { (Vo-Voice).ear -eq 'waiting' } 60000 'her ear is not waiting'
            & $feed
            if ((& $told) -ne 0) { throw 'an open microphone was called muted' }
            Send '{"type":"cmd","name":"voice-mute","args":{"state":"on"}}' | Out-Null
            & $feed
            Wait-Until { (& $told) -eq 1 } 10000 'she did not say that the microphone is muted'
            Wait-Until { (Vo-Voice).status.phase -eq 'muted' } 10000 'the settings page would not show it'
            & $feed
            if ((& $told) -ne 1) { throw 'she said it again' }
            Vo-Key 0x11, 0x12, 0x44
            Wait-Until { (Get-Content $log -Raw) -match 'voice: dictation not written \(muted\)' } 10000 'dictation: not told at once'
            Vo-Key
            Wait-Until { (Get-Content $log -Raw) -match 'voice: not understood \(muted\)' } 10000 'the listening key: not told at once'
            if ((Vo-Voice).ear -ne 'waiting') { throw "her ear opened on a muted microphone: $((Vo-Voice).ear)" }
            # 27/12 «افحصي حالك» from her tray menu: her chat opens with the fault and what he does about it
            Send '{"type":"cmd","name":"tray-pick","args":{"item":"check"}}' | Out-Null
            Wait-Until { (Get-Content $log -Raw) -match 'self: good=\d+ .* bad=(\S+,)?ear' } 15000 'her check did not find the muted microphone'
            Wait-Until { @(Chat-Her)[-1] -match 'المايك مكتوم من ويندوز\. ' } 10000 "her chat does not say it: $(@(Chat-Her)[-1])"
            Send '{"type":"cmd","name":"chat-close"}' | Out-Null
            Send '{"type":"cmd","name":"voice-mute","args":{"state":"off"}}' | Out-Null
            Vo-Key
            Wait-Until { (Vo-Voice).ear -eq 'listening' } 10000 'her ear did not open once the microphone was open again'
            Vo-Key
            Wait-Until { (Vo-Voice).ear -eq 'waiting' } 10000 'the second press did not close her ear'
            Send '{"type":"cmd","name":"tray-pick","args":{"item":"check"}}' | Out-Null
            Wait-Until { @(Select-String -Path $log -Pattern 'self: good=').Count -eq 2 } 15000 'no second check'
            if (@(Select-String -Path $log -Pattern 'self: good=')[-1].Line -match 'bad=(\S+,)?ear') { throw 'an open microphone was still called broken' }
            Send '{"type":"cmd","name":"chat-close"}' | Out-Null
        }
        Step 'voice: his dictation is really typed into another program, letter for letter; a password box and another window get nothing' {
            $type = { param([string]$text, [string]$more = '') (Send ('{"type":"cmd","name":"hands-type","args":{"text64":"' + (T64 $text) + '"' + $more + '}}')).error }
            $said = 'مرحبا، كيفك اليوم؟ بدي نتلاقى بكرا الساعة 5:30 بالضيعة، وجيب معك الأوراق كلها 😊 ok?'
            $w = Start-TestWindow 'typing'
            try {
                $r = & $type $said ',"elsewhere":"true"'
                if ($r -ne "why=moved left=$($said.Length)") { throw "typed though he had left: $r" }
                $r = & $type $said
                if ($r -ne 'why=written left=0') { throw "not written: $r" }
                # The keys are in Windows' queue: a slow program takes them one by one (seen once: 18 of 84 after 0.7 s). Wait for all, then compare.
                $until = (Get-Date).AddSeconds(15)
                do { Start-Sleep -Milliseconds 300; $box = "$([VoBox]::Text($w.MainWindowHandle))".Trim() } while ($box -cne $said -and (Get-Date) -lt $until)
                if ($box -cne $said) {   # the sentence is the test's own: which character went wrong may be said
                    $wrong = @(0..([Math]::Max($box.Length, $said.Length) - 1) | Where-Object { $box[$_] -cne $said[$_] } | Select-Object -First 6 | ForEach-Object { "$_`: {0:X4} for {1:X4}" -f [int][char]$box[$_], [int][char]$said[$_] })
                    throw "the box holds $($box.Length) characters, not the $($said.Length) he said; wrong at $($wrong -join ', ')"
                }
            } finally { Stop-Process -Id $w.Id -Force -ErrorAction SilentlyContinue }
            $w = Ey-Window 'Sahar CI sign in' 'password'
            try {
                $r = & $type $said
                if ($r -ne "why=password left=$($said.Length)") { throw "a password box was not refused: $r" }
            } finally { Stop-Process -Id $w.Id -Force -ErrorAction SilentlyContinue }
        }
        Step 'voice: file.find → file.open opens the found file; an .exe she found is never opened' {
            Send '{"type":"cmd","name":"menu-open"}' | Out-Null
            Send ('{"type":"cmd","name":"menu-chat","args":{"text64":"' + (T64 'دوّري على ملف sahar-ci-find وافتحيه') + '"}}') | Out-Null
            Wait-Until { @(Vo-Hands | Where-Object { $_ -like 'file:*sahar-ci-find.txt' }).Count -ge 1 } 60000 'the found file did not open'
            Wait-Until { (Kv 'debug-autonomy').chatTurn -eq '-' } 30000 'the turn did not end'
            Send '{"type":"cmd","name":"menu-open"}' | Out-Null
            Send ('{"type":"cmd","name":"menu-chat","args":{"text64":"' + (T64 'افتحيلي sahar-ci-find.exe') + '"}}') | Out-Null
            Wait-Until { (Kv 'debug-autonomy').chatTurn -eq '-' } 60000 'the turn did not end'
            if (@(Vo-Hands | Where-Object { $_ -like '*.exe*' }).Count) { throw 'an .exe was opened' }
            Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        }
        Step 'voice: what he says while «سحر» is being checked is not lost; every check logs its numbers' {
            Wait-Until { (Vo-Voice).ear -eq 'waiting' } 60000 'her ear is not waiting'
            $before = Vo-Count '/groq/audio/transcriptions'
            Vo-Feed 'voice-wake.wav' 'wake+slow'
            Wait-Until { (Vo-Count '/groq/audio/transcriptions') -gt $before } 60000 'his words during the check were lost'
            Vo-FeedDone
            if ((Get-Content (Join-Path $voHome 'mind.log') -Raw) -notmatch 'ear: checked \(level \d+, [\d.]+s, \d+ms, her name, \d waiting\)') { throw 'the check did not log its numbers' }
            Wait-Until { (Kv 'debug-autonomy').chatTurn -eq '-' } 60000 'the turn did not end'
        }
        Step 'voice: «صوتي وسمعي» on «الاستماع» (light, dark)' {
            Start-SettingsApp | Out-Null
            SNav 'listen'
            Wait-Until { (Js "!!document.getElementById('voice-wake')") -eq $true } 15000 'no «صوتي وسمعي» section'
            if ((Js "document.getElementById('voice-wake').getAttribute('aria-checked')") -ne 'true') { throw 'the wake switch is not on' }
            Wait-Until { (SText '#voice-kept-size') -match '[0-9٠-٩]' } 20000 'the recordings and their size are not shown'
            foreach ($theme in 'light', 'dark') {
                SOk 'emulate' ('{"theme":"' + $theme + '"}')
                Start-Sleep -Milliseconds 600
                Capture "app-listen-voice-$theme"
            }
            SOk 'emulate' '{"theme":""}'
            SClick '#voice-clear'
            Start-Sleep -Milliseconds 300
            SClick '#voice-clear-yes'
            Wait-Until { (SText '#voice-status') -ne '' } 10000 'no answer to «امسح التسجيلات»'
            Wait-Until { -not @(Get-ChildItem (Join-Path $voHome 'voice') -Filter 'rec-*' -ErrorAction SilentlyContinue).Count } 10000 'the recordings were not deleted'
            if (-not (Test-Path (Join-Path $voHome 'voice\voice-lexicon.enc'))) { throw 'the learning went with the recordings' }
        }
        Step 'voice: «كمّل الحكي معي بلا اسمي» — off, her ear waits for «سحر» after she answers; on, his next words reach her without it' {
            Wait-Until { (Vo-Voice).ear -eq 'waiting' } 60000 'her ear is not waiting'
            if ((Js "document.getElementById('voice-follow').getAttribute('aria-checked')") -ne 'false') { throw 'talking on is not off by default' }
            $spoken = (Vo-Voice).sentences
            Vo-Feed 'voice-wake.wav' 'wake'
            Wait-Until { (Vo-Voice).sentences -gt $spoken } 60000 'no reply was spoken'
            Vo-FeedDone
            Wait-Until { (Vo-Voice).speaking -eq 'false' } 60000 'she did not finish'
            Start-Sleep -Seconds 2
            if ((Vo-Voice).ear -ne 'waiting') { throw "her ear opened by itself with the switch off: $((Vo-Voice).ear)" }
            SClick '#voice-follow'
            Wait-Until { (SText '#voice-sub') -match '6' } 10000 'the page does not say what the switch changes'
            $spoken = (Vo-Voice).sentences
            Vo-Feed 'voice-wake.wav' 'wake'
            Wait-Until { (Vo-Voice).sentences -gt $spoken } 60000 'no reply was spoken'
            Vo-FeedDone
            Wait-Until { (Vo-Voice).speaking -eq 'false' } 60000 'she did not finish'
            Wait-Until { (Vo-Voice).ear -eq 'listening' } 2500 "her ear did not open at the end of her reply: $((Vo-Voice).ear)"
            # the switch off closes the open ear: what is said then stays here
            $before = Vo-Count '/groq/audio/transcriptions'
            SClick '#voice-follow'
            Wait-Until { (Vo-Voice).ear -eq 'waiting' } 10000 "the switch did not close her open ear: $((Vo-Voice).ear)"
            Vo-Feed 'voice-noname.wav' 'none'
            Vo-FeedDone
            if ((Vo-Count '/groq/audio/transcriptions') -ne $before) { throw 'his words went to Groq after he turned talking on off' }
            SClick '#voice-follow'
            $spoken = (Vo-Voice).sentences
            Vo-Feed 'voice-wake.wav' 'wake'
            Wait-Until { (Vo-Voice).sentences -gt $spoken } 60000 'no reply was spoken'
            Vo-FeedDone
            Wait-Until { (Vo-Voice).ear -eq 'listening' } 60000 "her ear did not open after her reply: $((Vo-Voice).ear)"
            $before = Vo-Count '/groq/audio/transcriptions'
            Vo-Feed 'voice-noname.wav' 'none'
            Wait-Until { (Vo-Count '/groq/audio/transcriptions') -gt $before } 60000 'his words without her name were not heard'
            Vo-FeedDone
            SClick '#voice-follow'
            Wait-Until { (Vo-Voice).ear -eq 'waiting' } 60000 'her ear did not go back to waiting'
            Wait-Until { (Kv 'debug-autonomy').chatTurn -eq '-' } 60000 'the turn did not end'
        }
        Step 'voice: an answer from her head to a question about his computer gets a second try (the short question runs in the built app)' {
            $tries = { @(Select-String -Path (Join-Path $voHome 'mind.log') -Pattern 'turn: dropped second-try' -ErrorAction SilentlyContinue).Count }
            Wait-Until { (Kv 'debug-autonomy').chatTurn -eq '-' } 60000 'the turn before did not end'
            $before = & $tries
            Send '{"type":"cmd","name":"menu-open"}' | Out-Null
            Send ('{"type":"cmd","name":"menu-chat","args":{"text64":"' + (T64 'كم ضل بالبطارية عندي؟') + '"}}') | Out-Null
            Wait-Until { (& $tries) -eq $before + 1 } 60000 'she was not asked again'
            Wait-Until { (Kv 'debug-autonomy').chatTurn -eq '-' } 60000 'the turn did not end'
            Send ('{"type":"cmd","name":"menu-chat","args":{"text64":"' + (T64 'مبسوط اليوم') + '"}}') | Out-Null
            Wait-Until { (Kv 'debug-autonomy').chatTurn -ne '-' } 20000 'no turn'
            Wait-Until { (Kv 'debug-autonomy').chatTurn -eq '-' } 60000 'the turn did not end'
            if ((& $tries) -ne $before + 1) { throw 'plain talk was tried twice' }
            Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        }
        Step 'voice: recordings are kept encrypted; no log holds his words, a file name, the key or audio' {
            foreach ($f in Get-ChildItem (Join-Path $voHome 'voice') -File -ErrorAction SilentlyContinue) {
                $bytes = [IO.File]::ReadAllBytes($f.FullName)
                if ([Text.Encoding]::ASCII.GetString($bytes) -match 'RIFF|WAVE') { throw "$($f.Name) is not encrypted" }
            }
            $files = (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log'), (Join-Path $env:LOCALAPPDATA 'Sahar\settings.log'), (Join-Path $voHome 'mind.log')
            foreach ($f in $files) {
                if (-not (Test-Path $f)) { continue }
                $bad = @(Get-Content $f -Encoding utf8 | Where-Object { $_ -notmatch ' test: Lina ' -and $_ -match 'كروم|اللابتوبات|أسعار|sahar-ci-find|good-groq|RIFF|google\.com|Documents' })   # « test: Lina …» is the diag stage's own planted line (one job runs every stage on test-build)
                if ($bad.Count) { throw "$(Split-Path $f -Leaf) holds what it must not:`n      $($bad -join "`n      ")" }
            }
            if ((Get-Content (Join-Path $voHome 'mind.log') -Raw) -notmatch 'ear: understood \(groq') { throw 'her ear did not log the kind of what it understood' }
        }
    }
    finally {
        Stop-SettingsApp
        Stop-Engine
        Get-Process -Name 'Sahar.Mind', 'whisper-server' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        if ($fake -and -not $fake.HasExited) { $fake.Kill() }
        Copy-Item (Join-Path $voHome 'mind.log') (Join-Path $Out 'mind-voice.log') -ErrorAction SilentlyContinue
        Remove-Item Env:SAHAR_MIND_HOME, Env:SAHAR_MIND_SCRIPT, Env:SAHAR_MIND_ONLINE_BASE -ErrorAction SilentlyContinue
        if ($kept) { Set-Content -Path $script:SettingsFile -Value $kept -Encoding UTF8 } else { Remove-Item $script:SettingsFile -ErrorAction SilentlyContinue }
        Remove-Item $findExe, $findTxt -ErrorAction SilentlyContinue
        Remove-Item -Recurse -Force $voHome -ErrorAction SilentlyContinue
    }
}
