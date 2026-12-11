# 0.14 stage 'mind', stream B (dot-sourced by run.ps1; uses its helpers: Step, Start-Engine, Send, Kv, …).
# Personality and memory: music learning off keeps nothing, on keeps it encrypted (DPAPI in the AOT engine); «شو فهمت
# عنك» in light and dark (app-you-*.png); confirm / reject round trip; a WhatsApp import previewed, consent asked,
# only his lines kept; a draft bubble with «بصوتك»; «انسي كل شي» leaves nothing in mind\; logs hold no text.
function Mind-Dir { if ($env:SAHAR_MIND_HOME) { Join-Path $env:SAHAR_MIND_HOME 'mind' } else { Join-Path $env:APPDATA 'Sahar\mind' } }
function Mind-Files { $d = Mind-Dir; if (Test-Path $d) { @(Get-ChildItem -Path $d -Force -Recurse -File) } else { @() } }
function B64([string]$s) { [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($s)) }
function Exists([string]$sel) { (Js ("document.querySelector(" + ($sel | ConvertTo-Json) + ") !== null")) -eq $true }

# A reminder of his in one minute, set as her brain would (the fake Mind, as in mind-autonomy.ps1).
function Mem-Remind([string]$text) {
    Kva 'mind-test-fake' '{"on":"true"}' | Out-Null
    Send '{"type":"cmd","name":"menu-open"}' | Out-Null
    Wait-Menu 'true' 2000 'card open' | Out-Null
    Chat-Line 'ركّزني شي ربع ساعة SENTINEL-REMIND'
    $id = Last-Turn
    Mind-Line ('{"v":1,"t":"call","id":"' + $id + '","call":1,"tool":"reminder.set","data":"{\"inMinutes\":1,\"text\":\"' + $text + '\"}","why":"x"}')
    Wait-Until { (Mind-Sent) -match "tool-result:${id}::1:ok" } 3000 "the reminder was not set: $(Mind-Sent)"
    Mind-Line ('{"v":1,"t":"say","id":"' + $id + '","text":"تمام","final":true}')
    Send '{"type":"cmd","name":"menu-close"}' | Out-Null
    Kva 'mind-test-fake' '{"on":"false"}' | Out-Null
}
# How many times her reminder came into the bubble in these seconds (a bubble that stays counts once).
function Mem-Bubbles([string]$text, [int]$seconds) {
    $times = 0; $was = $false
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until) {
        $c = Kv 'debug-comment'
        $is = $c.showing -eq 'true' -and (Text64 $c.text64).Contains($text)
        if ($is -and -not $was) { $times++ }
        $was = $is
        Start-Sleep -Milliseconds 300
    }
    $times
}

function Stage-MindMemory {
    $song = 'Shams Al-Sahar Test Song'
    $secret = 'هلق جاي بس خلّص الشغل'
    Step 'mind (memory): a fresh start' {
        Stop-SettingsApp
        Stop-Engine
        $d = Mind-Dir
        if (Test-Path $d) { Remove-Item -Recurse -Force $d }
        Write-Settings '{ "helloDone": true, "userName": "أحمد", "userGender": "male", "mindLearnMusic": false, "mindLearnChats": true }'
        Start-Engine
    }
    Step 'mind (memory): music learning off keeps nothing' {
        $r = Kva 'debug-mind-music' ('{"title64":"' + (B64 $song) + '","artist64":"' + (B64 'Fairuz') + '"}')
        if ($r.kept -ne 'false') { throw "kept=$($r.kept) with music learning off" }
        $files = Mind-Files
        if ($files.Count -ne 0) { throw "mind\ has $($files.Count) file(s) with music learning off" }
    }
    Step 'mind (memory): music learning on keeps it, encrypted with a DPAPI key' {
        Write-Settings '{ "helloDone": true, "userName": "أحمد", "userGender": "male", "mindLearnMusic": true, "mindLearnChats": true }'
        Reload-Settings | Out-Null
        $r = Kva 'debug-mind-music' ('{"title64":"' + (B64 $song) + '","artist64":"' + (B64 'Fairuz') + '"}')
        if ($r.kept -ne 'true' -or $r.count -ne '1') { throw "kept=$($r.kept) count=$($r.count)" }
        $d = Mind-Dir
        if (-not (Test-Path (Join-Path $d 'key.dpapi'))) { throw 'no key.dpapi' }
        if (-not (Test-Path (Join-Path $d 'music.enc'))) { throw 'no music.enc' }
        foreach ($f in Mind-Files) {
            $bytes = [IO.File]::ReadAllBytes($f.FullName)
            foreach ($enc in [Text.Encoding]::UTF8, [Text.Encoding]::Unicode) {
                if ($enc.GetString($bytes).Contains('Shams')) { throw "$($f.Name) holds the title in plain text" }
            }
        }
        # The key is DPAPI's, not a plain test key (the AOT engine took the Windows path).
        $key = [IO.File]::ReadAllBytes((Join-Path $d 'key.dpapi'))
        if ([Text.Encoding]::ASCII.GetString($key).StartsWith('SAHAR-TEST-WRAP')) { throw 'the key is wrapped by the test wrap, not DPAPI' }
        if ($key.Length -lt 100) { throw "key.dpapi is $($key.Length) bytes: not a DPAPI blob" }
    }
    Step 'mind (memory): 0.32 a reminder that comes due while he is away waits for him, and is said once' {
        Mem-Remind 'سنجاب التذكير'
        Post 'user.away' | Out-Null
        if ((Kv 'debug-presence').away -ne 'true') { throw 'not away' }
        if ((Mem-Bubbles 'سنجاب التذكير' 80) -ne 0) { throw 'she said it while he was away' }
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw -Encoding UTF8
        if ($log -notmatch 'mind: reminder waits for him') { throw 'it did not come due' }
        Post 'user.back' | Out-Null
        $said = Mem-Bubbles 'سنجاب التذكير' 45
        if ($said -ne 1) { throw "said $said times after he came back" }
    }
    Step 'mind (memory): her proposals go in through the real store' {
        foreach ($p in @(
            @('الصبح بتحب الجواب قصير.', 'style', '0', 'false'), @('الصبح بتحب الجواب قصير.', 'style', '1', 'false'),
            @('الصبح بتحب الجواب قصير.', 'style', '2', 'false'), @('بعد جلسة شغل طويلة بتحب نكتة صغيرة.', 'whatHelps', '0', 'false'),
            @('بعد جلسة شغل طويلة بتحب نكتة صغيرة.', 'whatHelps', '3', 'false'),
            @('لما تكون مضغوط: خطوات صغيرة وعملية، مش حكي كتير.', 'whatHelps', '11', 'true'),
            @('بتشتغل أحسن بالليل.', 'routines', '4', 'true'), @('بدك تخلّص المشروع يوم الجمعة.', 'goals', '2', 'true'))) {
            $r = Kva 'debug-mind-propose' ('{"text64":"' + (B64 $p[0]) + '","category":"' + $p[1] + '","daysAgo":"' + $p[2] + '","confirm":"' + $p[3] + '"}')
            if ($r.ok -ne 'true') { throw "propose refused: $($p[0])" }
        }
    }
    Step 'mind (memory): a WhatsApp chat — preview, consent asked, only his lines kept' {
        Start-SettingsApp | Out-Null
        [Mouse]::Move([int]$Work.Right - 2, [int]$Work.Bottom - 2)
        SNav 'you'
        Wait-Until { (Text64 (SKv 'state').h1_64) -eq 'شو فهمت عنك' } 3000 'the page title'
        $chat = (@(
            '13/11/2026, 21:41 - أحمد: يلا تمام',
            '13/11/2026, 21:42 - سامر: وينك يا رجل',
            "13/11/2026, 21:43 - أحمد: $secret",
            'وبعتلك الرقم 0944123456',
            '13/11/2026, 21:44 - أحمد: تمام منيح 😄',
            '13/11/2026, 21:45 - أحمد: يلا بشوفك',
            '13/11/2026, 21:46 - أحمد: كتير حلو تمام',
            '13/11/2026, 21:47 - أحمد: شو عم تعمل هلق؟ يلا') -join "`n")
        Js ("window.sahar.importText(" + ($chat | ConvertTo-Json) + ", 'WhatsApp Chat.txt'); true") | Out-Null
        Wait-Until { Exists '#import-preview' } 5000 'no import preview'
        Wait-Until { (Js "document.getElementById('import-me')?.value") -eq 'أحمد' } 3000 'his name is not picked from settings'
        $sample = Js "[...document.querySelectorAll('#import-sample li')].map(l => l.textContent).join('|')"
        if ($sample -match 'وينك') { throw "the other person's line is in the preview: $sample" }
        if ($sample -notmatch '\[رقم\]') { throw "the phone number was not scrubbed: $sample" }
        if ((Mind-Files | Where-Object Name -eq 'style.enc')) { throw 'the preview kept something' }
        SClick '#import-save'
        Wait-Until { Exists '#import-consent-yes' } 3000 'no consent question (imports are opt-in)'
        SClick '#import-consent-yes'
        Wait-Settings '"mindLearnImports"\s*:\s*true' 3000 'imports consent saved'
        Wait-Until { (SText '#import-status') -match 'حفظت' } 5000 'no «حفظت»'
        Wait-Until { (SText '#style-summary') -match 'شامي' } 3000 "style card: $(SText '#style-summary')"
    }
    Step 'mind (memory): «شو فهمت عنك» light and dark' {
        foreach ($theme in 'light', 'dark') {
            SOk 'emulate' ('{"theme":"' + $theme + '"}')
            Wait-Until { (SKv 'state').theme -eq $theme } 3000 "the page is not $theme"
            SNav 'today'
            SNav 'you'
            Start-Sleep -Milliseconds 700
            $st = SKv 'state'
            if ($st.blocked -ne '0') { throw "blocked=$($st.blocked)" }
            if (-not (Exists '#prop-0') -or -not (Exists '#prop-1')) { throw 'two proposals are not shown' }
            if (-not (Exists '#conf-2')) { throw 'three confirmed items are not shown' }
            if ((SText '#prop-0') -notmatch 'نص نص') { throw "confidence chip: $(SText '#prop-0')" }
            Capture "mind-you-$theme"   # the settings stage tour writes app-you-* (empty store) later
        }
        SOk 'emulate' '{"theme":""}'
    }
    Step 'mind (memory): confirm and reject round trip' {
        $first = Js "document.querySelector('#prop-0 .mm-soft-text').textContent"
        SClick '#prop-0-yes'
        Wait-Until { (Js "[...document.querySelectorAll('#you-confirmed .label')].map(l => l.textContent).join('|')") -match [regex]::Escape($first) } 3000 'the confirmed item did not move'
        SClick '#prop-0-no'
        Wait-Until { Exists '#you-proposed-none' } 3000 'the rejected item stayed'
        # «لا» is kept as a hash only: the same words are not proposed again.
        $r = Kva 'debug-mind-propose' ('{"text64":"' + (B64 'بعد جلسة شغل طويلة بتحب نكتة صغيرة.') + '","category":"whatHelps"}')
        if ($r.ok -ne 'false') { throw 'a rejected item was proposed again' }
        SNav 'today'; SNav 'you'
        if (-not (Exists '#you-proposed-none')) { throw 'it came back after a reload' }
    }
    Step 'mind (memory): a draft in his voice goes into the chat — «بصوتك», copy, never sent; kept encrypted' {
        $text = 'يلا خلص، منحكي بكرا 👍'
        $r = Kva 'debug-mind-draft' ('{"text64":"' + (B64 $text) + '"}')
        if ([int]$r.drafts -lt 1) { throw 'no draft in the chat' }
        Wait-Surface 'chat' | Out-Null
        $st = Panel-State 'chat'
        if ($st.text -notmatch 'انسخها' -or $st.text -notmatch 'بصوتك' -or $st.text -notmatch 'منحكي بكرا') { throw "the chat shows: $($st.text)" }
        $c = Kv 'debug-chat'
        $id = 'copy-m' + ([int]$c.count - 1)
        Send ('{"type":"cmd","name":"panel-click","args":{"surface":"chat","id":"' + $id + '"}}') | Out-Null
        Wait-Until { ((Get-Clipboard -Raw) -replace '\s+$', '') -eq $text } 3000 'the draft is not on the clipboard (exact, Unicode)'
        $shot = Screenshot 'mind-draft.png'
        foreach ($f in Mind-Files) {
            if ([Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($f.FullName)) -match 'منحكي بكرا') { throw "plain text in $($f.Name)" }
        }
        $log = Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw -Encoding UTF8
        if ($log -match 'منحكي') { throw 'the draft is in engine.log' }
        Send '{"type":"cmd","name":"chat-close"}' | Out-Null
        Send '{"type":"cmd","name":"menu-close"}' | Out-Null
        SOk 'front'   # the chat window took the foreground: the settings page comes back in front for the next step
    }
    Step 'mind (memory): 0.41 «امسح نهائياً» and «فضّي الأرشيف» really delete, from the settings page' {
        SNav 'today'; SNav 'you'
        Wait-Until { Exists '#you-archive-row-0' } 5000 "the archive has no row: $(SText '#you-archive')"
        $before = Kva 'debug-mind-count' '{}'
        $id = "$(Js 'document.querySelector(''#you-archive button[id^="you-purge-"]:not([id^="you-purge-chat"])'').id')"
        if (-not $id) { throw 'an archive row has no «امسح نهائياً»' }
        SClick "#$id"
        Wait-Until { Exists '#you-purge-yes' } 3000 'no «أكيد؟» before the purge'
        SClick '#you-purge-yes'
        Wait-Until { (Js "!document.getElementById('$id')") -eq $true } 5000 'the row is still in the archive after «امسح نهائياً»'
        $after = Kva 'debug-mind-count' '{}'
        if ([int]$after.profile + [int]$after.memories -ne [int]$before.profile + [int]$before.memories - 1) { throw "the row is still on disk: $($before.profile)+$($before.memories) -> $($after.profile)+$($after.memories)" }
        $log = Join-Path $env:LOCALAPPDATA 'Sahar\engine.log'
        Wait-Until { (Get-Content $log -Raw) -match 'privacy: purge kind=memory n=1' } 5000 'no purge line in the log'
        # one more struck item, then «فضّي الأرشيف» on «الخصوصية»: the counts first, then it goes
        $r = Kva 'debug-mind-propose' ('{"text64":"' + (B64 'بتحب تمشي بالليل.') + '","category":"routines"}')
        if ($r.ok -ne 'true') { throw 'propose refused' }
        SNav 'today'; SNav 'you'
        Wait-Until { Exists '#prop-0-no' } 3000 'the new proposal is not on the page'
        SClick '#prop-0-no'
        Wait-Until { Exists '#you-archive-row-0' } 3000 'the rejected item is not in the archive'
        $before = Kva 'debug-mind-count' '{}'
        SNav 'privacy'
        SClick '#purge-all-ask'
        Wait-Until { Exists '#purge-all-yes' } 3000 'no «أكيد؟» before emptying the archive'
        if ((SText '#purge-all-counts') -notmatch 'ذكر|معلوم') { throw "the confirmation does not name what goes: $(SText '#purge-all-counts')" }
        SClick '#purge-all-yes'
        Wait-Until { (SText '#purge-all-status') -match 'مسحت' } 5000 "purge-all status: $(SText '#purge-all-status')"
        Wait-Until { (Get-Content $log -Raw) -match 'privacy: purge kind=archive n=' } 5000 'no archive purge line in the log'
        $after = Kva 'debug-mind-count' '{}'
        if ([int]$after.profile -ge [int]$before.profile) { throw "nothing left the disk: profile $($before.profile) -> $($after.profile)" }
        SNav 'today'; SNav 'you'
        if (-not (Exists '#you-archive-none')) { throw "the archive is not empty: $(SText '#you-archive')" }
    }
    Step 'mind (memory): «انسي كل شي» leaves nothing in mind\' {
        if ((Mind-Files).Count -lt 3) { throw "mind\ has $((Mind-Files).Count) file(s) before forgetting" }
        # 0.32: a reminder still to come, and a job she heard of with its folder: all of it goes
        Mem-Remind 'سنجاب المنسي'
        Mind-Line '{"v":1,"t":"job","op":"list","id":"aaaaaaaaaaaa","jobInfo":{"id":"aaaaaaaaaaaa","state":"ready","brain":"online","steps":1,"used":1,"reserved":1,"minutes":5,"confirmed":0,"options":0},"text":"سؤال المنسي"}'
        if ((Text64 (Kva 'jobs-list' '{"refresh":"false"}').json64) -notmatch 'aaaaaaaaaaaa') { throw 'the job is not on her board' }
        $jobs = Join-Path (Split-Path (Mind-Dir)) 'jobs'
        New-Item -ItemType Directory -Force $jobs | Out-Null
        Set-Content -Path (Join-Path $jobs 'job-aaaaaaaaaaaa.enc') -Value 'x'
        SNav 'privacy'   # 0.41: «انسي كل شي» lives in «المسح النهائي» now
        SOk 'front'
        SClick '#forget-ask'
        if (-not (Exists '#forget-work')) { throw 'the confirm does not say the reminders and the research go too' }
        SClick '#forget-yes'
        Wait-Until { (SText '#forget-status') -match 'نسيت كل شي' } 5000 "forget status: $(SText '#forget-status')"
        $left = Mind-Files
        if ($left.Count -ne 0) { throw "mind\ still has: $(($left | ForEach-Object Name) -join ', ')" }
        if (Test-Path $jobs) { throw 'the research folder is still there' }
        if ((Text64 (Kva 'jobs-list' '{"refresh":"false"}').json64) -ne '[]') { throw '«شغلي» still has a job' }
        if (-not (Test-Path $script:SettingsFile)) { throw 'settings went with it' }
        SNav 'you'
        if (-not (Exists '#you-proposed-none') -or (Exists '#conf-0')) { throw 'the page still shows items' }
        Wait-Until { (Text64 (Kv 'debug-comment').text64) -match 'نسيت كل شي' } 3000 'she did not say «نسيت كل شي»'
        Wait-Until { (Kv 'debug-chat').chats -eq '0' } 3000 'the chat kept its history after «انسي كل شي»'
    }
    Step 'mind (memory): 0.32 a forgotten reminder never speaks' {
        if ((Mem-Bubbles 'سنجاب المنسي' 90) -ne 0) { throw 'she said a reminder he made her forget' }
    }
    Step 'mind (memory): logs hold kinds and counts, never his words or titles' {
        $logs = @((Join-Path $env:LOCALAPPDATA 'Sahar\engine.log'), (Join-Path $env:LOCALAPPDATA 'Sahar\settings.log')) | Where-Object { Test-Path $_ }
        foreach ($l in $logs) {
            $text = Get-Content $l -Raw -Encoding UTF8
            foreach ($word in @('Shams', 'Fairuz', 'خلّص الشغل', 'يلا تمام', 'وينك', 'منحكي بكرا', 'نكتة صغيرة', 'سنجاب', 'أحمد', 'سامر')) {
                if ($text.Contains($word)) { throw "$(Split-Path $l -Leaf) holds '$word'" }
            }
        }
        if (-not ((Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw) -match 'mind: forgot everything')) { throw 'no forget line in the log' }
    }
    Step 'mind (memory): leave nothing running for the next stage' {
        Stop-SettingsApp
        Stop-Engine
        Wait-Until { -not (Test-Path '\\.\pipe\sahar') } 5000 'the engine pipe is still there'
    }
}
