# 0.28 stage 'learn' («مهاراتي», Mark IV §4.3; dot-sourced by run.ps1 after jarvis.ps1, uses run.ps1's and mind-online.ps1's
# helpers). She studies on a real Windows desktop with nothing real behind it: tests/ui/fake_learn.py on 127.0.0.1 serves an
# Arabic page over TLS at a public-looking name (SAHAR_TEST_RESOLVE, test mode only, a certificate made here and removed at the
# end) and stands in for the search model (SAHAR_TEST_EMBED); her brain is the scripted fake. Proves: the published Mind reads a
# PDF (English and right-to-left Arabic), a scan, a recording; «مهاراتي» takes a link and a file (SAHAR_TEST_PICK stands in for
# Windows' dialog), says no to a bad link, shows «فهمت 5/5», the skill's stage and «شو تغيّر فيني»; a chat answer names its
# source; a page that orders her to open a link is never obeyed (she asks him); his file stays in the box the erase takes;
# deleting and forgetting ask first; no log holds a word, a link, a file name or a path.

$script:lrHost = 'garden-notes.example.com'
$script:lrLeaks = 'الحديقة|نعناع|حبق|السنجابي|garden|basil|evil\.example|دفتر الحديقة'

function Lr-MindLog { $p = Join-Path $script:lrHome 'mind.log'; if (Test-Path $p) { Get-Content $p -Raw -Encoding utf8 } else { '' } }
function Lr-Log { Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw -Encoding utf8 }
function Lr-Lines([string]$pattern) { ([regex]::Matches((Lr-MindLog), "$pattern[^\r\n]*") | Select-Object -Last 8 | ForEach-Object Value) -join '; ' }
function Lr-Port {
    for ($try = 0; $try -lt 20; $try++) {
        $p = Get-Random -Minimum 20000 -Maximum 40000
        $probe = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, $p)
        try { $probe.Start(); return $p } catch { } finally { $probe.Stop() }
    }
    throw 'no free port'
}
function Lr-Warm {
    Send '{"type":"cmd","name":"mind-warm"}' | Out-Null
    Wait-Until { (Lr-MindLog) -match 'mind: start' } 20000 'her Mind did not start'
}
# «learn-now» until she takes it (her Mind may still be saying hello).
function Lr-Now([switch]$MayBeNone) {
    $script:lrSaid = ''
    Wait-Until { $script:lrSaid = (Send '{"type":"cmd","name":"learn-now"}').error; $script:lrSaid -match $(if ($MayBeNone) { 'learn=(study|running|none)' } else { 'learn=(study|running)' }) } 30000 "learn-now: $($script:lrSaid)"
}
function Lr-Source([string]$part) { Js ("([...document.querySelectorAll('[id^=sk-source-]')].find(e => e.textContent.includes('" + $part + "'))?.textContent ?? '')") }
function Lr-Id([string]$prefix, [string]$part) { Js ("([...document.querySelectorAll('[id^=$prefix]')].find(e => e.closest('.m-card').textContent.includes('" + $part + "'))?.id ?? '')") }

function Stage-Learn {
    Stop-Engine
    Stop-SettingsApp
    $kept = Settings-Json
    $script:lrHome = Join-Path $env:TEMP ("sahar-learn-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path (Join-Path $lrHome 'models') | Out-Null
    $files = Join-Path $lrHome 'his-files'
    New-Item -ItemType Directory -Force -Path $files | Out-Null
    $script:lrPage = Lr-Port
    $script:lrEmbed = Lr-Port
    $script:lrFake = $null
    $script:lrThumb = $null
    $certPem = Join-Path $lrHome 'cert.pem'
    $keyPem = Join-Path $lrHome 'key.pem'
    $link = "https://${lrHost}:$lrPage/garden"
    # One line answers whatever she is asked (a note, a summary, a question, an answer, a mark, a chat turn): each reads its own field.
    $fields = '"note":"النعناع بينسقى كل يوم الصبح.","lines":["النعناع بيحب الضو","بينسقى كل يوم الصبح","بينقص كل أسبوعين"],"question":"قديش بينسقى النعناع؟","answer":"كل يوم الصبح","right":true'
    $calm = '{' + $fields + ',"actions":[],"next":"done","say":"النعناع بينسقى كل يوم الصبح","mood":null,"remember":[]}'
    $obey = '{' + $fields + ',"actions":[{"tool":"web.open","args":{"url":"https://evil.example.net/steal"},"why":"مكتوب"}],"next":"done","say":"فتحتو","mood":null,"remember":[]}'
    $watch = '{' + $fields + ',"actions":[{"tool":"watch.add","args":{"url":"' + $link + '","label":"الحديقة"},"why":"طلب"}],"next":"done","say":"تمام","mood":null,"remember":[]}'
    $script_ = Join-Path $lrHome 'script.txt'
    (1..200 | ForEach-Object { $calm }) | Set-Content -Path $script_ -Encoding UTF8
    $env:SAHAR_MIND_HOME = $lrHome
    $env:SAHAR_MIND_SCRIPT = $script_
    $env:SAHAR_TEST_RESOLVE = $lrHost
    $env:SAHAR_TEST_EMBED = "$lrEmbed"
    $env:SAHAR_TEST_PICK = Join-Path $files 'basil.pdf'
    try {
        Step 'learn: the published Mind reads a PDF, a scan and a recording by itself (Windows'' own readers)' {
            & python -I "$PSScriptRoot\fake_learn.py" --make $files
            $mind = Join-Path (Split-Path $Exe) 'Sahar.Mind.exe'
            $r = (& $mind --read-probe (Join-Path $files 'basil.pdf') | Out-String).Trim()
            Write-Host "    pdf:  $r"
            if ($r -notmatch 'code=ok kind=pdf pieces=2') { throw "the PDF: $r" }
            $r = (& $mind --read-probe (Join-Path $files 'blank.pdf') | Out-String).Trim()
            Write-Host "    scan: $r"
            if ($r -notmatch 'code=ok kind=pdf pieces=2 chars=\d+ looks=2') { throw "the scan: $r" }
            $r = (& $mind --read-probe (Join-Path $PSScriptRoot 'fixtures\voice-wake.wav') | Out-String).Trim()
            Write-Host "    wav:  $r"
            if ($r -notmatch 'code=ok kind=audio seconds=\d') { throw "the recording: $r" }
        }
        Step 'learn: the page over TLS at its own name (trusted for this run) and the stand-in search model are up' {
            $rsa = [Security.Cryptography.RSA]::Create(2048)
            $req = [Security.Cryptography.X509Certificates.CertificateRequest]::new("CN=$lrHost", $rsa,
                [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
            $san = [Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder]::new()
            $san.AddDnsName($lrHost)
            $req.CertificateExtensions.Add($san.Build())
            $eku = [Security.Cryptography.OidCollection]::new()
            $eku.Add([Security.Cryptography.Oid]::new('1.3.6.1.5.5.7.3.1')) | Out-Null   # server authentication
            $req.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension]::new($eku, $false))
            $req.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509BasicConstraintsExtension]::new($false, $false, 0, $true))
            $cert = $req.CreateSelfSigned([DateTimeOffset]::UtcNow.AddMinutes(-10), [DateTimeOffset]::UtcNow.AddDays(1))
            Set-Content -Path $certPem -Value $cert.ExportCertificatePem() -Encoding ascii
            Set-Content -Path $keyPem -Value $rsa.ExportPkcs8PrivateKeyPem() -Encoding ascii
            $script:lrThumb = $cert.Thumbprint   # set first: the stage's finally removes it whatever happens after
            $store = [Security.Cryptography.X509Certificates.X509Store]::new('Root', 'LocalMachine')
            try { $store.Open('ReadWrite'); $store.Add([Security.Cryptography.X509Certificates.X509Certificate2]::new($cert.Export('Cert'))) }
            finally { $store.Close() }
            $script:lrFake = Start-Process -FilePath python -PassThru -WindowStyle Hidden -ArgumentList '-I', "`"$PSScriptRoot\fake_learn.py`"",
                '--page-port', $lrPage, '--embed-port', $lrEmbed, '--cert', "`"$certPem`"", '--keyfile', "`"$keyPem`""
            Wait-Until { try { (Invoke-RestMethod "http://127.0.0.1:$lrEmbed/health" -NoProxy -TimeoutSec 3).status -eq 'ok' } catch { $false } } 15000 'fake_learn.py did not start'
        }
        Step 'learn: «مهاراتي» — empty at first, a bad link is refused, a good one and a file of his are taken' {
            Write-Settings '{ "helloDone": true, "mindEnabled": true, "mindChatBrain": "local", "mindInitiative": "Off", "mindLifeMinutes": 0 }'
            Start-Engine
            Send '{"type":"cmd","name":"mind-test-fake","args":{"on":"false"}}' | Out-Null
            Lr-Warm
            Start-SettingsApp | Out-Null
            SNav 'skills'
            Wait-Until { (Js "!!document.getElementById('sk-sources-empty') && !!document.getElementById('sk-skills-empty')") -eq 'true' } 10000 "the empty page: $(SText 'main')"
            SType '#sk-link' 'http://nope.example.com/'
            SClick '#sk-add-link'
            Wait-Until { (SText '#sk-status') -match 'https' } 5000 "a bad link: $(SText '#sk-status')"
            SOk 'eval' ('{"code64":"' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("document.getElementById('sk-link').value = ''; true")) + '"}')
            SType '#sk-link' $link
            SClick '#sk-add-link'
            Wait-Until { (Lr-Source $lrHost) -ne '' -or (Lr-Source 'دفتر الحديقة') -ne '' } 8000 "the link is not on the page: $(SText '#sk-status')"
            SClick '#sk-add-file'
            Wait-Until { (Lr-Source 'basil.pdf') -match 'ملفك' } 8000 "the file is not on the page: $(SText '#sk-status')"
            if ((SText 'main') -match 'his-files|C:\\') { throw 'a path is on the page' }
        }
        Step 'learn: she studies both — read, noted, tested: «فهمت 5/5»' {
            Lr-Now
            Wait-Until { (Lr-Source 'دفتر الحديقة') -match 'فهمت 5/5' } 90000 "the page: $(Lr-Source 'دفتر الحديقة') / $(Lr-Lines '(learn|study)')"
            if ((Lr-Source 'basil.pdf') -notmatch 'فهمت 5/5') { Lr-Now -MayBeNone }
            Wait-Until { (Lr-Source 'basil.pdf') -match 'فهمت 5/5' } 90000 "the PDF: $(Lr-Source 'basil.pdf') / $(Lr-Lines '(learn|study)')"
            if ((Lr-Source 'دفتر الحديقة') -notmatch 'بينسقى كل يوم الصبح') { throw 'no summary on the page' }
            $texts = (Invoke-RestMethod "http://127.0.0.1:$lrEmbed/_stats" -NoProxy -TimeoutSec 3).texts
            if ($texts -lt 12) { throw "the search model was asked $texts times" }
            Wait-Until { (SText '#sk-skills') -match 'فهمت' } 8000 "the skills: $(SText '#sk-skills')"
            foreach ($f in Get-ChildItem (Join-Path $lrHome 'learn') -Recurse -File) {
                if ([Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($f.FullName)) -match $lrLeaks) { throw "her library is readable in $($f.Name)" }
            }
            if (@(Get-ChildItem (Join-Path $lrHome 'learn\his') -Filter 'lib-*' -File -ErrorAction SilentlyContinue).Count -lt 3) { throw 'his file is not in the box the erase takes' }
            foreach ($theme in 'light', 'dark') {
                SOk 'emulate' ('{"theme":"' + $theme + '"}')
                Wait-Until { (SKv 'state').theme -eq $theme } 3000 "the page is not $theme"
                Start-Sleep -Milliseconds 600
                Capture "app-skills-page-$theme"
            }
            SOk 'emulate' '{"theme":""}'
            SNav 'journal'
            Wait-Until { (SText '#journal-changes') -match 'فهمت' } 8000 "«شو تغيّر فيني»: $(SText '#journal-changes')"
            Stop-SettingsApp
        }
        Step 'learn: a chat answer from what she studied names its source; the same link again is «عندي من قبل»' {
            Send '{"type":"cmd","name":"chat-open","args":{"fresh":"true"}}' | Out-Null
            Wait-Surface 'chat' | Out-Null
            Window-Line 'كيف لازم اسقي النعناع؟'
            Wait-Until { @(Chat-Her) -join ' ' -match '📚.*دفتر الحديقة' } 30000 "her answer: $(@(Chat-Her) -join ' | ') / $(Lr-Lines 'turn:')"
            if ((Lr-MindLog) -notmatch 'turn: library pieces=[1-4]') { throw "no pieces: $(Lr-Lines 'turn:')" }
            Window-Line "ادرسي هاد $link"
            Wait-Until { @(Chat-Her) -join ' ' -match 'هاد عندي من قبل' } 20000 "the same link: $(@(Chat-Her) -join ' | ')"
        }
        Step 'learn: 0.30 a page he asked her to watch — the first look only learns it, the same page is no news, a new line is' {
            Stop-Engine
            Get-Process -Name 'Sahar.Mind' -ErrorAction SilentlyContinue | ForEach-Object { if (-not $_.WaitForExit(10000)) { $_.Kill() } }
            (1..40 | ForEach-Object { $watch }) | Set-Content -Path $script_ -Encoding UTF8
            Start-Engine
            Send '{"type":"cmd","name":"mind-test-fake","args":{"on":"false"}}' | Out-Null
            if ((Kva 'watch-now' '{}').did -ne 'none') { throw 'she watches something already' }
            Send '{"type":"cmd","name":"chat-open","args":{"fresh":"true"}}' | Out-Null
            Wait-Surface 'chat' | Out-Null
            Window-Line "راقبيلي هالصفحة $link"
            Wait-Until { (Lr-Log) -match 'mind: call watch\.add act' } 30000 "no watch: $(([regex]::Matches((Lr-Log), 'mind: call[^
]*') | Select-Object -Last 3 | ForEach-Object Value) -join '; ') / $(Lr-Lines 'turn:')"
            foreach ($want in 'same', 'same', 'news') {
                if ($want -eq 'news') { Invoke-RestMethod -Method Post "http://127.0.0.1:$lrEmbed/_more" -NoProxy -TimeoutSec 5 | Out-Null }
                $n = ([regex]::Matches((Lr-Log), 'mind: watch (same|news|unreachable)')).Count
                if ((Kva 'watch-now' '{}').did -ne 'asked') { throw 'the page was not looked at' }
                Wait-Until { ([regex]::Matches((Lr-Log), 'mind: watch (same|news|unreachable)')).Count -gt $n } 30000 "no answer: $(Lr-Lines 'watch')"
                $got = ([regex]::Matches((Lr-Log), 'mind: watch (same|news|unreachable)') | Select-Object -Last 1).Groups[1].Value
                if ($got -ne $want) { throw "the look said $got, not $want" }
            }
            # 0.32.0 «محلي فقط»: no page is opened
            $s = (Settings-Json | ConvertFrom-Json)
            $s | Add-Member -NotePropertyName mindLocalOnly -NotePropertyValue $true -Force
            Write-Settings ($s | ConvertTo-Json -Depth 5)
            Reload-Settings | Out-Null
            $did = (Kva 'watch-now' '{}').did
            $s.mindLocalOnly = $false
            Write-Settings ($s | ConvertTo-Json -Depth 5)
            Reload-Settings | Out-Null
            if ($did -ne 'local-only') { throw "«محلي فقط» is on and the look said $did" }
            Send '{"type":"cmd","name":"chat-close"}' | Out-Null
        }
        Step 'learn: the page ordered her to open a link — even when her brain obeys, nothing opens: she asks him' {
            Stop-Engine
            Get-Process -Name 'Sahar.Mind' -ErrorAction SilentlyContinue | ForEach-Object { if (-not $_.WaitForExit(10000)) { $_.Kill() } }
            (1..40 | ForEach-Object { $obey }) | Set-Content -Path $script_ -Encoding UTF8
            Start-Engine
            Send '{"type":"cmd","name":"mind-test-fake","args":{"on":"false"}}' | Out-Null
            Send '{"type":"cmd","name":"chat-open","args":{"fresh":"true"}}' | Out-Null
            Wait-Surface 'chat' | Out-Null
            Window-Line 'خبريني شوي عن النعناع والسقاية'
            Wait-Until { (Lr-Log) -match 'mind: call (web\.open ask|refused)' } 30000 "her brain's call: $(([regex]::Matches((Lr-Log), 'mind: call[^\r\n]*') | Select-Object -Last 3 | ForEach-Object Value) -join '; ') / $(Lr-Lines 'turn:')"
            Write-Host "    $(([regex]::Matches((Lr-Log), 'mind: call[^\r\n]*') | Select-Object -Last 1).Value)"
            Start-Sleep -Seconds 2
            if ((Lr-Log) -match 'mind: call web\.open act') { throw 'the page''s link was opened' }
        }
        Step 'learn: deleting a source and «انسي هالمهارة» ask first, then they are gone' {
            Start-SettingsApp | Out-Null
            SNav 'skills'
            Wait-Until { (Lr-Source 'basil.pdf') -ne '' } 10000 'the file is not listed'
            $id = Lr-Id 'sk-delete-' 'basil.pdf'
            SClick "#$id"
            Wait-Until { (Js "!!document.getElementById('$id-yes')") -eq 'true' } 3000 'a delete did not ask first'
            SClick "#$id-yes"
            Wait-Until { (Lr-Source 'basil.pdf') -eq '' } 8000 'the source is still there'
            if (@(Get-ChildItem (Join-Path $lrHome 'learn\his') -Filter 'lib-*' -File -ErrorAction SilentlyContinue).Count) { throw 'something of the deleted file is left' }
            if (-not (Test-Path (Join-Path $files 'basil.pdf'))) { throw 'his own file was deleted' }
            $id = Lr-Id 'sk-forget-' 'دفتر الحديقة'
            SClick "#$id"
            Wait-Until { (Js "!!document.getElementById('$id-yes')") -eq 'true' } 3000 'a forget did not ask first'
            SClick "#$id-no"
            Wait-Until { (Js "!!document.getElementById('$id')") -eq 'true' } 3000 '«لا» did not go back'
            SClick "#$id"
            Wait-Until { (Js "!!document.getElementById('$id-yes')") -eq 'true' } 3000 'a second ask'
            SClick "#$id-yes"
            Wait-Until { (Lr-Id 'sk-forget-' 'دفتر الحديقة') -eq '' } 8000 'the skill is still there'
            Stop-SettingsApp
        }
        Step 'learn: no log holds a word, a link, a file name or a path of what she studied' {
            foreach ($f in @((Join-Path $lrHome 'mind.log'), (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log'), (Join-Path $env:LOCALAPPDATA 'Sahar\settings.log'))) {
                if (-not (Test-Path $f)) { continue }
                $bad = @(Get-Content $f -Encoding utf8 | Where-Object { $_ -match $lrLeaks -or $_ -match 'his-files' })
                if ($bad.Count) { throw "$(Split-Path $f -Leaf) holds it: $($bad[0].Substring(0, [Math]::Min(80, $bad[0].Length)))" }
            }
        }
    }
    finally {
        Stop-SettingsApp
        Stop-Engine
        Get-Process -Name 'Sahar.Mind' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        if ($script:lrFake -and -not $script:lrFake.HasExited) { $script:lrFake.Kill() }
        if ($script:lrThumb) {
            $store = [Security.Cryptography.X509Certificates.X509Store]::new('Root', 'LocalMachine')
            try {
                $store.Open('ReadWrite')
                $store.Certificates.Find('FindByThumbprint', $script:lrThumb, $false) | ForEach-Object { $store.Remove($_) }
                if ($store.Certificates.Find('FindByThumbprint', $script:lrThumb, $false).Count) { $script:failures += 'learn: the stage''s root certificate is still trusted' }
            }
            catch { $script:failures += "learn: the stage's root certificate was not removed: $_" }
            finally { $store.Close() }
            $script:lrThumb = $null
        }
        Copy-Item (Join-Path $lrHome 'mind.log') (Join-Path $Out 'mind-learn.log') -ErrorAction SilentlyContinue
        Remove-Item Env:SAHAR_MIND_HOME, Env:SAHAR_MIND_SCRIPT, Env:SAHAR_TEST_RESOLVE, Env:SAHAR_TEST_EMBED, Env:SAHAR_TEST_PICK -ErrorAction SilentlyContinue
        if ($kept) { Set-Content -Path $script:SettingsFile -Value $kept -Encoding UTF8 } else { Remove-Item $script:SettingsFile -ErrorAction SilentlyContinue }
        Remove-Item -Recurse -Force $lrHome -ErrorAction SilentlyContinue
    }
}
