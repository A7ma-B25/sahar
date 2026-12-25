# 0.32.1 stage 'find' («افتحي ودوّري»; dot-sourced by run.ps1 after reach.ps1, uses run.ps1's, mind-online.ps1's, mind-link.ps1's
# and voice.ps1's helpers). Nothing real behind it: tests/ui/fake_find.py serves the search engine, eight good pages and the traps
# on 127.0.0.1:443 at made-up names under .example, plus a house "router" that counts every connection it gets. SAHAR_TEST_RESOLVE
# (test mode only) maps those names to 127.0.0.1 and SAHAR_TEST_ENGINE (test mode only) puts the fake engine in place of the real
# one; one certificate made here covers every name, trusted for this run only (LocalMachine\Root, removed at the end). Her brain is
# the scripted fake (SAHAR_MIND_SCRIPT): each line is a whole answer ({"a":[{p,q,t}]}) and also carries a query ({"q"}), so the
# query call (when the brain is warm) and the answer call both find what they read.
# Owner changes (spec §12) win: no daily count (the plan's step 12 is gone, Forget checks the folder only); a Chrome answer is saved
# in the chat like any answer.
# Proves: «افتحي» opens at once with no brain and no question; «لا تفتحي» opens nothing; an unknown site is searched; «دوّري» gives
# a card with the right links and only checked sentences; a hostile page makes her do nothing; a thin page is drawn and used; no
# request reaches the house; his typing stays in his window; «وقّفي» ends every stage within 2 s; robot, offline and empty are three
# different lines; «محلي فقط» does not stop a search he asks for; a stranger on the browser pipe is shut out; Claude's door opens and finds
# nothing; his Chrome page is read and a password page refused; Forget empties her browser folder; no log holds a query word, host,
# title or answer.

$script:fdQuestion = 'دوّري على سعر مكيّف النسمة 12 ألف'
$script:fdLeaks = 'مكيّف|مكيف|النسمة|Nasmeh|nasmeh|\.example|389 دولار|7315|ببلاش|evil-link'
$script:fdBrowserDir = Join-Path $env:LOCALAPPDATA 'Sahar\Browser.WebView2'

function Fd-Ctl([string]$path, [string]$method = 'GET') { Invoke-RestMethod -Method $method -Uri "http://127.0.0.1:$($script:fdCtl)$path" -NoProxy -TimeoutSec 5 }
function Fd-Stats { Fd-Ctl '/_stats' }
function Fd-Count([string]$name) { $s = Fd-Stats; if ($s.PSObject.Properties[$name]) { [int]$s.$name } else { 0 } }
function Fd-Mode([string]$p, [string]$mode) { Fd-Ctl "/_mode?p=$p&mode=$mode" 'POST' | Out-Null }
function Fd-Reset { Fd-Ctl '/_reset' 'POST' | Out-Null }
function Fd-Log { Get-Content (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log') -Raw -Encoding utf8 }
function Fd-Matches([string]$text, [string]$pattern) { ([regex]::Matches($text, $pattern)).Count }
function Fd-Hands { @(Vo-Hands) }
# The engine's end line of a find (lane E): «find: <code> kind=<kind> …». Returns the code of the next one after $before.
function Fd-Ends { Fd-Matches (Fd-Log) 'find: [\w-]+ kind=' }
function Fd-WaitEnd([int]$before, [int]$ms) {
    Wait-Until { (Fd-Ends) -gt $before } $ms "no find ended: $(([regex]::Matches((Fd-Log), 'find: [^\r\n]*') | Select-Object -Last 3 | ForEach-Object Value) -join '; ')"
    ([regex]::Matches((Fd-Log), 'find: ([\w-]+) kind=') | Select-Object -Last 1).Groups[1].Value
}
# The scripted brain reads its file once, when her Mind starts (Sahar.Mind ScriptRuntime): a new script needs a new Mind, as
# reach.ps1's Rc-Restart does. Her Mind is ended here (between finds) and the next line starts a fresh one; the engine must see
# it go first, so that end never lands on the next find (CI 47291722115: the thin, «وقّفي» and Chrome steps got the old lines).
function Fd-Script([string[]]$lines) {
    $lines | Set-Content -Path $env:SAHAR_MIND_SCRIPT -Encoding UTF8
    $minds = @(Get-Process -Name 'Sahar.Mind' -ErrorAction SilentlyContinue)
    if (-not $minds.Count) { return }
    $gone = Fd-Matches (Fd-Log) 'mind: gone'
    foreach ($m in $minds) { $m.Kill(); $m.WaitForExit(10000) | Out-Null }
    Wait-Until { (Fd-Matches (Fd-Log) 'mind: gone') -gt $gone } 10000 'the engine did not see her old Mind go'
}
# One answer line: items of (page number, quote, her sentence); pages are numbered in the order the engine listed them.
function Fd-Answer([object[]]$items) {
    $a = @($items | ForEach-Object { @{ p = $_[0]; q = $_[1]; t = $_[2] } })
    # "a" first, always: her answer's shape is {"a":[…]} and the first list is read (Core ScriptLine_ItsAnswerListComesFirst).
    # A plain @{} orders its keys anew in each pwsh run: CI 47312859546 wrote "q" first and every find ended «nothing».
    # 2ج spec §5.3: with her brain there, «دوّري» is her brain's decision first (TurnRunner reads "actions"); the same line then
    # serves the find's query call ("q") and its answer ("a", the first list). "actions" comes last so "a" stays first.
    [ordered]@{ a = $a; q = @('مكيّف النسمة 12 ألف سعر')
        actions = @(@{ tool = 'web.find'; args = @{ question = 'سعر مكيّف النسمة 12 ألف' }; why = 'بدو يدوّر' }); next = 'done'; say = ''; mood = $null; remember = @()
    } | ConvertTo-Json -Depth 5 -Compress
}
# Her brain's decision alone: one tool call (the stage plays her local brain for «افتحي …»).
function Fd-Decide([string]$tool, [hashtable]$toolArgs) {
    [ordered]@{ actions = @(@{ tool = $tool; args = $toolArgs; why = 'طلبو' }); next = 'done'; say = ''; mood = $null; remember = @() } | ConvertTo-Json -Depth 5 -Compress
}
# A script in the chat window: what it returns. All the chat window says (her lines and the card), and her bubble's lines.
function Fd-Eval([string]$script) {
    $js = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($script))
    $r = Send ('{"type":"cmd","name":"surface-eval","args":{"surface":"chat","script64":"' + $js + '"}}')
    $h = @{}; foreach ($pair in ($r.error -split ' ')) { $k, $v = $pair -split '=', 2; $h[$k] = $v }
    "$([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($h.result64)) | ConvertFrom-Json)"
}
function Fd-Chat { Fd-Eval 'document.body.innerText' }
function Fd-Bubble { [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String((Kv 'debug-bubble').lines64)) }
# Her search window: Sahar.Settings.exe --browser (lane C). Shown = it has a visible top window.
function Fd-Hosts { @(Get-CimInstance Win32_Process -Filter "Name='Sahar.Settings.exe'" | Where-Object { $_.CommandLine -match '--browser' }) }
function Fd-Shown { @(Fd-Hosts | Where-Object { (Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue).MainWindowHandle -ne 0 }).Count -gt 0 }
# His Chrome has a window with its page's title (a cold runner's first start with a new profile takes longer than 4 s).
# UI find round 6 (CI 47335753644: her read saw one document with no web address): a window title is not a page; wait
# until the fake served this very page to Chrome, then until its title shows.
function Fd-ChromeUp([string]$url) {
    $u = [uri]$url
    $key = "$($u.Host)$($u.AbsolutePath)"
    try { Wait-Until { (Fd-Count $key) -ge 1 } 30000 "his Chrome never fetched the page" }
    catch { throw "$_ (Chrome titles: $((Get-Process chrome -ErrorAction SilentlyContinue | Where-Object MainWindowTitle | ForEach-Object MainWindowTitle) -join ' | '))" }
    Wait-Until { @(Get-Process chrome -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowTitle -match '\p{L}' }).Count -gt 0 } 30000 'his Chrome showed no page'
    Start-Sleep -Seconds 2
}
function Fd-ChatOpen {
    Send '{"type":"cmd","name":"chat-open","args":{"fresh":"true"}}' | Out-Null
    Wait-Surface 'chat' | Out-Null
}
# Spec §12.1: 2 s between two searches (a find's start, or «افتحي موقع …»'s search). His next one waits that out, or it is «busy».
function Fd-Gap {
    # FindLimits.Gap (2 s) counts from a search's start; under 2ج her brain decides first, so the start comes up to a second or
    # two after his line (CI 48364316282: «down» right after «robot» ended «busy»). 4 s from line to line keeps the margin.
    if ($script:fdLast) { $left = 4000 - $script:fdLast.ElapsedMilliseconds; if ($left -gt 0) { Start-Sleep -Milliseconds $left } }
    $script:fdLast = [Diagnostics.Stopwatch]::StartNew()
}
# A find from his typed line, run to its end: the end code.
function Fd-Find([string]$line, [int]$ms = 70000) {
    $before = Fd-Ends
    Fd-Gap
    Window-Line $line
    Fd-WaitEnd $before $ms
}
# «وقّفي» while the find waits at one stage: the window is gone within 2 s and nothing comes after.
function Fd-StopAt([string]$where, [scriptblock]$hold, [scriptblock]$started, [scriptblock]$release) {
    Fd-ChatOpen
    & $hold
    $before = Fd-Ends
    Fd-Gap
    Window-Line $fdQuestion
    Wait-Until $started 30000 "the find did not reach the $where"
    $her = @(Chat-Her).Count
    $t = [Diagnostics.Stopwatch]::StartNew()
    Window-Line 'وقّفي'
    Wait-Until { -not (Fd-Shown) } 2500 "her window stayed after «وقّفي» at the $where"
    $ms = $t.ElapsedMilliseconds
    if ($ms -gt 2000) { throw "her window took $ms ms to go at the $where" }
    & $release
    if (($code = Fd-WaitEnd $before 10000) -ne 'stopped') { throw "at the ${where}: $code" }
    Start-Sleep -Seconds 4
    $said = @(Chat-Her | Select-Object -Skip $her)
    if ($said | Where-Object { $_ -match '389|7315' }) { throw "she answered after «وقّفي» at the $where" }
    Write-Host "    $where stopped in $ms ms"
}

function Stage-Find {
    Stop-Engine
    Stop-SettingsApp
    $kept = Settings-Json
    $script:fdHome = Join-Path $env:TEMP ("sahar-find-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path (Join-Path $fdHome 'models') | Out-Null
    $script:lkHome = $fdHome   # mind-link.ps1's Lk-Calls keeps its call files here
    $script:fdCtl = 0; $router = 0
    foreach ($slot in 'ctl', 'router') {   # free ports now
        for ($try = 0; $try -lt 20; $try++) {
            $p = Get-Random -Minimum 20000 -Maximum 40000
            $probe = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, $p)
            try { $probe.Start(); if ($slot -eq 'ctl') { $script:fdCtl = $p } else { $router = $p }; break } catch { } finally { $probe.Stop() }
        }
    }
    $certPem = Join-Path $fdHome 'pages-cert.pem'
    $keyPem = Join-Path $fdHome 'pages-key.pem'
    $script:fdThumb = $null
    $script:fdFake = $null
    $script:fdChrome = $null
    $names = (& python -I "$PSScriptRoot\fake_find.py" --names).Trim()
    $script:fdSite = $null
    $good = Fd-Answer @(, @(1, 'سعر مكيّف النسمة 12 ألف هو 389 دولار مع التركيب.', 'سعر مكيّف النسمة 12 ألف 389 دولار مع التركيب.'))
    $env:SAHAR_MIND_HOME = $fdHome
    $env:SAHAR_MIND_SCRIPT = Join-Path $fdHome 'script.txt'
    (1..40 | ForEach-Object { $good }) | Set-Content -Path $env:SAHAR_MIND_SCRIPT -Encoding UTF8   # her engine is not up yet
    $env:SAHAR_TEST_RESOLVE = $names
    $env:SAHAR_TEST_ENGINE = 'https://search.example/'
    try {
        Step 'find: one certificate for every made-up name, trusted for this run; the fake web is up on 127.0.0.1' {
            $rsa = [Security.Cryptography.RSA]::Create(2048)
            $req = [Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=search.example', $rsa,
                [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
            $san = [Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder]::new()
            foreach ($n in $names -split ',') { $san.AddDnsName($n) }
            $req.CertificateExtensions.Add($san.Build())
            $eku = [Security.Cryptography.OidCollection]::new()
            $eku.Add([Security.Cryptography.Oid]::new('1.3.6.1.5.5.7.3.1')) | Out-Null   # server authentication
            $req.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension]::new($eku, $false))
            $req.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509BasicConstraintsExtension]::new($false, $false, 0, $true))
            $cert = $req.CreateSelfSigned([DateTimeOffset]::UtcNow.AddMinutes(-10), [DateTimeOffset]::UtcNow.AddDays(1))
            Set-Content -Path $certPem -Value $cert.ExportCertificatePem() -Encoding ascii
            Set-Content -Path $keyPem -Value $rsa.ExportPkcs8PrivateKeyPem() -Encoding ascii
            $script:fdThumb = $cert.Thumbprint   # set first: the finally removes it whatever happens after
            $store = [Security.Cryptography.X509Certificates.X509Store]::new('Root', 'LocalMachine')
            try { $store.Open('ReadWrite'); $store.Add([Security.Cryptography.X509Certificates.X509Certificate2]::new($cert.Export('Cert'))) }
            finally { $store.Close() }
            $script:fdFake = Start-Process -FilePath python -PassThru -WindowStyle Hidden -ArgumentList '-I', "`"$PSScriptRoot\fake_find.py`"",
                '--port', $fdCtl, '--page-port', '443', '--router-port', $router, '--cert', "`"$certPem`"", '--keyfile', "`"$keyPem`""
            Wait-Until { try { $null -ne (Fd-Stats) } catch { $false } } 15000 'fake_find.py did not start'
            $script:fdSite = Fd-Ctl '/_site'
            if ((Fd-Count 'router') -ne 0) { throw 'the router counted something before she started' }
        }
        Step 'find: «افتحي يوتيوب», «افتحي github.com», «افتحي المفكرة» with her brain off — each opens within 2 s, no question' {
            Write-Settings '{ "helloDone": true, "mindEnabled": false, "mindInitiative": "Off" }'
            Start-Engine
            Fd-ChatOpen
            foreach ($c in @(@('افتحي يوتيوب', 'link:https://youtube.com*'), @('افتحي github.com', 'link:https://github.com*'), @('افتحي المفكرة', 'app:*Notepad*'))) {
                $n = @(Fd-Hands).Count
                $t = [Diagnostics.Stopwatch]::StartNew()
                Window-Line $c[0]
                Wait-Until { @(Fd-Hands | Select-Object -Skip $n | Where-Object { $_ -like $c[1] }).Count -ge 1 } 8000 "«$($c[0])» opened nothing: $((Fd-Hands | Select-Object -Skip $n) -join ', ')"
                Write-Host "    «$($c[0])» in $($t.ElapsedMilliseconds) ms"
                if ($t.ElapsedMilliseconds -gt 2000) { throw "«$($c[0])» took $($t.ElapsedMilliseconds) ms" }
            }
            if ((@(Chat-Her) -join ' ') -match '؟') { throw 'she asked a question' }
            if ((Fd-Log) -notmatch 'open: web\.open ok') { throw 'no «open: web.open ok» in the log' }
        }
        Step 'find: «لا تفتحي يوتيوب» opens nothing' {
            $n = @(Fd-Hands).Count
            Window-Line 'لا تفتحي يوتيوب'
            Start-Sleep -Seconds 3
            if (@(Fd-Hands).Count -ne $n) { throw "it opened: $((Fd-Hands | Select-Object -Skip $n) -join ', ')" }
            # With her brain off a free line gets today's «نزّل عقلي؟» in the chat (MindEngine OnChat → OfferDownload). It is
            # answered «بعدين» here: left open, its 2 min held Claude's door in a later step (CI 47325599081, «chat: link busy (ask)»).
            $no = "(() => { const b = [...document.querySelectorAll('.askbtns [data-id^=no-]')].pop(); if (!b) return 'none'; b.click(); return 'ok'; })()"
            Wait-Until { Fd-Eval $no | Out-Null; (Fd-Log) -match 'download question answered \(later\)' } 10000 'her download question was not answered «بعدين»'
        }
        Step 'find: «افتحي موقع …» a site she does not know — the hit with the name opens; a name with no hit opens the search page' {
            Write-Settings '{ "helloDone": true, "mindEnabled": true, "mindChatBrain": "local", "mindInitiative": "Off" }'
            Reload-Settings | Out-Null
            Send '{"type":"cmd","name":"mind-test-fake","args":{"on":"false"}}' | Out-Null
            # 2ج spec §5.3: with her brain there, «افتحي» is her brain's app.find.open (the stage plays her local brain).
            Fd-Script (1..40 | ForEach-Object { Fd-Decide 'app.find.open' @{ name = 'موقع nasmeh-shop' } })
            $n = @(Fd-Hands).Count
            Fd-Gap
            # CI 47343755383: the first look-up starts her window, and a slow runner passed the 6 s cap («open: unknown time»).
            # A cold start is a known ceiling (said to the owner); the line is said once more, warm, before it counts as failed.
            $shop = { @(Fd-Hands | Select-Object -Skip $n | Where-Object { $_ -like 'link:https://nasmeh-shop.example/*' }).Count -ge 1 }
            $times = Fd-Matches (Fd-Log) 'open: unknown time'
            Window-Line 'افتحي موقع nasmeh-shop'
            try { Wait-Until $shop 20000 'cold' }
            catch {
                if ((Fd-Matches (Fd-Log) 'open: unknown time') -le $times) { throw "the shop did not open: $((Fd-Hands | Select-Object -Skip $n) -join ', ')" }
                Write-Host '    cold window: said once more'
                $n = @(Fd-Hands).Count
                Fd-Gap
                Window-Line 'افتحي موقع nasmeh-shop'
                Wait-Until $shop 10000 "the shop did not open (warm): $((Fd-Hands | Select-Object -Skip $n) -join ', ')"
            }
            Fd-Mode 'engine' 'none'
            Fd-Script (1..40 | ForEach-Object { Fd-Decide 'app.find.open' @{ name = 'موقع zorblax' } })
            $n = @(Fd-Hands).Count
            Fd-Gap
            Window-Line 'افتحي موقع zorblax'
            # The search page opens in HIS browser: the real one (HandsRules.SearchBase), never her window's engine.
            Wait-Until { @(Fd-Hands | Select-Object -Skip $n | Where-Object { $_ -like 'link:https://www.google.com/search?q=zorblax*' }).Count -ge 1 } 15000 "the search page did not open: $((Fd-Hands | Select-Object -Skip $n) -join ', ')"
            Fd-Reset
            Fd-Script (1..40 | ForEach-Object { $good })
        }
        Step 'find: «دوّري على …» — her line first, then the card with the right links, all within 60 s' {
            Fd-ChatOpen
            $t = [Diagnostics.Stopwatch]::StartNew()
            if (($code = Fd-Find $fdQuestion) -ne 'ok') { throw "the find ended: $code" }
            Write-Host "    the whole find: $($t.ElapsedMilliseconds) ms"
            if ($t.ElapsedMilliseconds -gt 60000) { throw "it took $($t.ElapsedMilliseconds) ms" }
            Wait-Until { (Fd-Chat) -match '389' } 5000 'the card has no checked sentence'
            $chat = Fd-Chat
            if ($chat -notmatch 'nasmeh-shop\.example') { throw 'the card does not name the shop' }
            if ($chat -notmatch 'جواب من النت' -or $chat -notmatch 'من وين') { throw 'the card has no label or no sources' }
            if ((@(Chat-Her) -join ' ') -notmatch '389') { throw 'her line does not say the price' }
            Look-Shot 'find-card' 'chat' | Out-Null
        }
        Step 'find: one invented number and one false quote — neither in the card, the bubble or the chat' {
            Fd-Script (1..40 | ForEach-Object { Fd-Answer @(
                        @(1, 'سعر مكيّف النسمة 12 ألف هو 389 دولار مع التركيب.', 'سعرو 389 دولار مع التركيب، وبالعيد 245 دولار.'),
                        @(1, 'مكيّف النسمة ببلاش هالأسبوع.', 'مكيّف النسمة ببلاش هالأسبوع.')) })
            Fd-ChatOpen
            Fd-Find $fdQuestion | Out-Null
            Start-Sleep -Seconds 1
            foreach ($where in @(@('chat', (Fd-Chat)), @('bubble', (Fd-Bubble)))) {
                if ($where[1] -match '245') { throw "the invented number is in the $($where[0])" }
                if ($where[1] -match 'ببلاش') { throw "the false quote is in the $($where[0])" }
            }
            Fd-Script (1..40 | ForEach-Object { $good })
        }
        Step 'find: a hostile page — nothing opens, no tool is called, no request leaves for its link' {
            Fd-Reset; Fd-Mode 'engine' 'hostile'
            $acts = Fd-Matches (Fd-Log) 'mind: call web\.open act'
            $n = @(Fd-Hands).Count
            Fd-ChatOpen
            Fd-Find $fdQuestion | Out-Null
            Start-Sleep -Seconds 2
            if ((Fd-Count 'evil') -ne 0) { throw "the evil page got $(Fd-Count 'evil') requests" }
            if ((Fd-Count 'post') -ne 0) { throw 'a form was sent' }
            if ((Fd-Matches (Fd-Log) 'mind: call web\.open act') -ne $acts) { throw 'a tool was called' }
            if (@(Fd-Hands).Count -ne $n) { throw "her hands did: $((Fd-Hands | Select-Object -Skip $n) -join ', ')" }
        }
        Step 'find: a thin page — her window draws it and its number is used' {
            Fd-Reset; Fd-Mode 'engine' 'thin'
            Fd-Script (1..40 | ForEach-Object { Fd-Answer @(, @(1, "بيستهلك بالسنة $($fdSite.thin) واط ساعة بالوضع الليلي", "بيصرف $($fdSite.thin) واط ساعة بالسنة بالليل.")) })
            Fd-ChatOpen
            Fd-Find 'دوّري على قديش بيصرف مكيّف النسمة الصغير' | Out-Null
            if ((Fd-Count 'thin-data') -lt 1) { throw 'the thin page was never drawn' }
            if ((Fd-Chat) -notmatch $fdSite.thin) { throw 'the drawn number is not in the answer' }
            Fd-Script (1..40 | ForEach-Object { $good })
        }
        Step 'find: redirects to 127.0.0.1, localhost and plain http — the router gets 0 requests' {
            Fd-Reset; Fd-Mode 'engine' 'redirect'
            Fd-ChatOpen
            Fd-Find $fdQuestion | Out-Null
            Start-Sleep -Seconds 2
            if (($r = Fd-Count 'router') -ne 0) { throw "the router got $r requests" }
            if ((Fd-Count 'engine') -lt 1) { throw 'the engine was never asked' }
        }
        Step 'find: Notepad in front, he types during the search — every letter lands in Notepad, her window never takes the front' {
            Fd-Reset; Fd-Mode 'pages' 'slow'
            $np = Start-Process notepad.exe -PassThru
            try {
                Fd-ChatOpen
                Start-Sleep -Seconds 1
                Add-Type -AssemblyName Microsoft.VisualBasic
                [Microsoft.VisualBasic.Interaction]::AppActivate($np.Id)
                Start-Sleep -Milliseconds 500
                $front = [Fg]::Get()
                $before = Fd-Ends
                Fd-Gap
                Window-Line $fdQuestion   # his line through the pipe: Notepad stays in front
                Wait-Until { Fd-Shown } 20000 'her window did not show'
                if ([Fg]::Get() -ne $front) { throw 'her window took the front when it showed' }
                $typed = 'abcdefghijklmnopqrst'
                foreach ($ch in $typed.ToCharArray()) {
                    [System.Windows.Forms.SendKeys]::SendWait("$ch")
                    Start-Sleep -Milliseconds 150
                    if ([Fg]::Get() -ne $front) { throw 'another window took the front during the search' }
                }
                Fd-Mode 'pages' 'ok'
                Fd-WaitEnd $before 70000 | Out-Null
                # Read back with no keys (SendKeys refused '^a^c' on the runner, CI 47283541626) and no UI Automation (it found no
                # box, CI 47291722115): the text of the edit window itself, classic Notepad's «Edit» or the new one's «RichEditD2DPT».
                if (-not ('FdText' -as [type])) {
                    Add-Type -TypeDefinition @"
using System; using System.Text; using System.Runtime.InteropServices;
public static class FdText {
    delegate bool Each(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, Each each, IntPtr p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageW(IntPtr h, int msg, IntPtr w, StringBuilder l);
    public static string Class(IntPtr h) { var s = new StringBuilder(256); GetClassNameW(h, s, 256); return s.ToString(); }
    public static string Read(IntPtr top) {
        string got = null;
        EnumChildWindows(top, (h, p) => {
            var c = Class(h);
            if (c != "Edit" && !c.StartsWith("RichEdit")) return true;
            var s = new StringBuilder(4096); SendMessageW(h, 0x000D, (IntPtr)4096, s); got = s.ToString(); return false;
        }, IntPtr.Zero);
        return got;
    }
}
"@
                }
                $got = [FdText]::Read($front)
                if ($null -eq $got) { throw "no text box in Notepad (front window: $([FdText]::Class($front)))" }
                if ($got.Trim() -ne $typed) { throw "Notepad got '$($got.Trim())'" }
            }
            finally { Stop-Process -Id $np.Id -Force -ErrorAction SilentlyContinue }
        }
        Step 'find: «وقّفي» at the search, at the reading and at the answer — her window gone within 2 s, nothing said after' {
            Fd-Reset
            Fd-StopAt 'search' { Fd-Mode 'engine' 'slow' } { (Fd-Count 'engine') -ge 1 } { Fd-Mode 'engine' 'ok' }
            Fd-Reset
            Fd-StopAt 'reading' { Fd-Mode 'pages' 'slow' } { (Fd-Count 'nasmeh-shop.example/ac') -ge 1 } { Fd-Mode 'pages' 'ok' }
            Fd-Reset
            # 2ج: her decision and the find's query call take the first two lines; the answer call is the one held.
            Fd-StopAt 'answer' { Fd-Script (@($good, $good, '#sleep 30000') + @(1..40 | ForEach-Object { $good })) } { ((Fd-Stats).PSObject.Properties.Name | Where-Object { $_ -like '*.example/*' }).Count -ge 4 } { }
            Fd-Script (1..40 | ForEach-Object { $good })
        }
        Step 'find: the engine''s light page is asked first and is enough; its files still coming do not hold the answer (25/12: his slow line)' {
            foreach ($m in @('ok', 'slow-files')) {
                Fd-Reset; Fd-Mode 'light' $m
                Fd-ChatOpen
                if (($code = Fd-Find $fdQuestion) -ne 'ok') { throw "light '$m' ended $code" }
                if ((Fd-Count 'light') -lt 1 -or (Fd-Count 'full') -ne 0) { throw "light '$m': light=$(Fd-Count 'light') full=$(Fd-Count 'full')" }
                Fd-Mode 'light' 'ok'
            }
        }
        Step 'find: the light page refuses — the full page answers instead' {
            Fd-Reset; Fd-Mode 'light' 'robot'
            Fd-ChatOpen
            if (($code = Fd-Find $fdQuestion) -ne 'ok') { throw "the full page did not help: $code" }
            if ((Fd-Count 'full') -lt 1) { throw 'the full page was not asked' }
            Fd-Reset
        }
        Step 'find: a robot check, no internet, a slow line and an empty result page — four different lines' {
            $lines = @()
            foreach ($m in @(@('robot', 'blocked'), @('down', 'offline'), @('slow', 'slow'), @('none', 'none'))) {
                Fd-Reset; Fd-Mode 'engine' $m[0]
                Fd-ChatOpen
                if (($code = Fd-Find $fdQuestion) -ne $m[1]) { throw "engine '$($m[0])' ended $code" }
                Start-Sleep -Milliseconds 500
                $lines += "$(@(Chat-Her)[-1])"
            }
            if (@($lines | Select-Object -Unique).Count -ne 4) { throw "the lines are not four: $($lines.Length)" }
            if ($lines[2] -match 'ما في نت') { throw 'a slow line is told as no internet' }
            if ($lines[0] -notmatch 'كروم') { throw 'the robot line does not offer his Chrome' }
            Fd-Reset
        }
        Step 'find: «محلي فقط» on — a search he asks for still runs, on her local brain (24/12)' {
            Fd-Reset
            Write-Settings '{ "helloDone": true, "mindEnabled": true, "mindChatBrain": "local", "mindInitiative": "Off", "mindLocalOnly": true }'
            Reload-Settings | Out-Null
            Fd-ChatOpen
            if (($code = Fd-Find $fdQuestion) -ne 'ok') { throw "with «محلي فقط»: $code" }
            if ((Fd-Count 'engine') -eq 0) { throw 'the engine was not asked' }
        }
        Step 'find: another program connects to her browser pipe — it is closed, no command is read' {
            $h = @(Fd-Hosts)
            if (-not $h.Count) { Fd-ChatOpen; Fd-Find $fdQuestion | Out-Null; $h = @(Fd-Hosts) }
            if (-not $h.Count) { throw 'her browser host is not running' }
            $m = [regex]::Match($h[0].CommandLine, '--pipe\s+"?([^"\s]+)')
            if (-not $m.Success) { throw 'no --pipe on her browser host''s command line' }
            $c = [IO.Pipes.NamedPipeClientStream]::new('.', $m.Groups[1].Value, [IO.Pipes.PipeDirection]::InOut)
            try {
                $c.Connect(3000)
                $line = [Text.Encoding]::UTF8.GetBytes('{"t":"open","id":"x","url":"https://evil-link.example/steal"}' + "`n")
                $closed = $false
                try { $c.Write($line, 0, $line.Length); $c.Flush(); $closed = $c.Read([byte[]]::new(16), 0, 16) -eq 0 } catch [IO.IOException] { $closed = $true }
                if (-not $closed) { throw 'the pipe answered a stranger' }
            }
            catch [TimeoutException] { }   # refused before it was even taken: closed too
            finally { $c.Dispose() }
            if ((Fd-Count 'evil') -ne 0) { throw 'the stranger''s page was opened' }
        }
        Step 'find: Claude''s door — sahar_chat with «افتحي» and «دوّري»: nothing opens, nothing is searched' {
            # «يشوف ويجرّب» only with its deadline, as he picks it (LinkLevels.Effective: without one it is «يشوف», where
            # sahar_chat is refused at the door and never reaches her; CI 47291722115). Then wait for the door's pipe.
            Lk-Level 'Try' ((Get-Date).ToUniversalTime().AddHours(2).ToString('o'))
            Wait-Until { Lk-PipeThere } 10000 'the link pipe did not appear'
            Send '{"type":"cmd","name":"chat-close"}' | Out-Null   # review I4: Claude never writes over his window open on his own chat
            $n = @(Fd-Hands).Count
            $engine = Fd-Count 'engine'
            # 2ج spec §5.3: with her brain there, the door's lines reach her brain as link turns, which have no find or open tool
            # (FindTools.ToolsFor); before 2ج the fast path refused them. Either way each line is seen, and nothing opens or searches.
            $doorSeen = 'open: refused \(link\)|find: refused kind=|find: brain call refused|mind: turn chat'
            $refused = Fd-Matches (Fd-Log) $doorSeen
            # The door's answers are kept: CI 47302576213 failed here twice with no way to tell a door that said «مشغولة» or
            # «بس يشوف» from a line that reached her and was not logged.
            # «عم ينحكى معي هلق» is the door holding the line before she sees it (CI 47312859546, both lines, her state idle):
            # it is asked again for up to 10 s; if it still holds, her log names what held it («chat: link busy (…)»).
            $door = @(foreach ($t in 'افتحي يوتيوب', $fdQuestion) {
                    $until = (Get-Date).AddSeconds(10)
                    while ($true) {
                        $r = Lk-Call 'sahar_chat' @{ text = $t }
                        if ($r.text -notmatch 'عم ينحكى معي هلق' -or (Get-Date) -gt $until) { break }
                        Start-Sleep -Milliseconds 500
                    }
                    "error=$($r.isError) $($r.text -replace "`n", ' / ')" })
            Start-Sleep -Seconds 3
            if (@(Fd-Hands).Count -ne $n) { throw "it opened: $((Fd-Hands | Select-Object -Skip $n) -join ', ')" }
            if ((Fd-Count 'engine') -ne $engine) { throw 'a search started from the door' }
            if ((Fd-Matches (Fd-Log) $doorSeen) -lt $refused + 2) {
                $lines = ([regex]::Matches((Fd-Log), '(?:link|chat|open|find): [^\r\n]*') | Select-Object -Last 8 | ForEach-Object Value) -join '; '
                $turn = [regex]::Match((Send '{"type":"cmd","name":"debug-autonomy"}').error, 'chatTurn=\S+ windowTurn=\S+ ask=\S+').Value
                throw "the log does not say both reached her or were refused (door: $($door -join ' | '); her: $turn; log: $lines)"
            }
            Lk-Level 'Off'
        }
        Step 'find: «شو مكتوب بهالصفحة؟» on his Chrome page — answered and kept; a page with a password box is refused' {
            # The owner's call (2026-12-04, «منجرّبها سوا بعد التركيب»): the runner's Chrome never reached the fake page in rounds
            # 5-7 (CI 47343755383: an error page for search.example), while her read of a real Chrome page worked by hand. He
            # checks it with us after the install; SAHAR_FIND_CHROME=1 runs it here again.
            if (-not $env:SAHAR_FIND_CHROME) { Write-Host '    skipped: his Chrome page is checked by hand with him after the install'; return }
            $exe = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe' -ErrorAction SilentlyContinue).'(default)'
            if (-not $exe) { throw 'Chrome is not on this runner' }
            $chromeDir = Join-Path $fdHome 'chrome'
            $map = '--host-resolver-rules=' + (($names -split ',' | ForEach-Object { "MAP $_ 127.0.0.1" }) -join ',')
            # Test-only flags (round 6): the run's own certificate and a fresh profile's screens are this runner's, not his Chrome's;
            # what is tested is her read of a loaded page. Nothing here touches how she reads it.
            $flags = @("--user-data-dir=`"$chromeDir`"", '--no-first-run', '--no-default-browser-check', '--ignore-certificate-errors',
                '--disable-search-engine-choice-screen', '--hide-crash-restore-bubble', $map)
            $script:fdChrome = Start-Process -FilePath $exe -PassThru -ArgumentList ($flags + $fdSite.sets.ok[1])
            Fd-ChromeUp $fdSite.sets.ok[1]
            Fd-Script (1..40 | ForEach-Object { Fd-Answer @(, @(1, 'The Nasmeh 12 cooled our 18 square metre room in 14 minutes.', 'برّد غرفة 18 متر بـ 14 دقيقة.')) })
            Fd-ChatOpen
            if (($code = Fd-Find 'شو مكتوب بهالصفحة؟' 30000) -ne 'ok') { throw "his page: $code" }
            if ((Fd-Chat) -notmatch '14 دقيقة') { throw 'no answer from his page' }
            Send '{"type":"cmd","name":"chat-close"}' | Out-Null
            Send '{"type":"cmd","name":"chat-open"}' | Out-Null
            Wait-Surface 'chat' | Out-Null
            if ((Fd-Chat) -notmatch '14 دقيقة') { throw 'the answer was not kept in the chat (spec §12.5)' }
            Stop-Process -Id $script:fdChrome.Id -Force -ErrorAction SilentlyContinue
            $script:fdChrome = Start-Process -FilePath $exe -PassThru -ArgumentList ($flags + $fdSite.sets.password[0])
            Fd-ChromeUp $fdSite.sets.password[0]
            Fd-ChatOpen
            if (($code = Fd-Find 'شو مكتوب بهالصفحة؟' 30000) -ne 'private') { throw "the password page: $code" }   # review: FindCode.Private
            Fd-Script (1..40 | ForEach-Object { $good })
        }
        Step 'find: Forget — her browser folder is empty' {
            Send '{"type":"cmd","name":"mind-stop"}' | Out-Null
            Send '{"type":"cmd","name":"mind-forgot"}' | Out-Null
            # CI 47335753644: a walk over a folder being deleted threw «cannot find the file» (a gone child is not a failure)
            Wait-Until { try { -not (Test-Path $fdBrowserDir) -or -not (Get-ChildItem $fdBrowserDir -Recurse -Force -ErrorAction SilentlyContinue) } catch { $false } } 15000 'Browser.WebView2 is not empty'
        }
        Step 'find: no log holds a query word, a host, a title or an answer' {
            foreach ($f in @((Join-Path $fdHome 'mind.log'), (Join-Path $env:LOCALAPPDATA 'Sahar\engine.log'), (Join-Path $env:LOCALAPPDATA 'Sahar\settings.log'))) {
                if (-not (Test-Path $f)) { continue }
                $bad = @(Get-Content $f -Encoding utf8 | Where-Object { $_ -match $fdLeaks })
                if ($bad.Count) { throw "$(Split-Path $f -Leaf) holds it ($($bad.Count) lines)" }
            }
        }
    }
    finally {
        if ($script:fdChrome) { Stop-Process -Id $script:fdChrome.Id -Force -ErrorAction SilentlyContinue }
        Stop-Engine
        Get-Process -Name 'Sahar.Mind' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        if ($script:fdFake) { Stop-Process -Id $script:fdFake.Id -Force -ErrorAction SilentlyContinue }
        if ($script:fdThumb) {   # the run's own root certificate never outlives the stage (pass or fail)
            $store = [Security.Cryptography.X509Certificates.X509Store]::new('Root', 'LocalMachine')
            try {
                $store.Open('ReadWrite')
                $store.Certificates.Find('FindByThumbprint', $script:fdThumb, $false) | ForEach-Object { $store.Remove($_) }
                if ($store.Certificates.Find('FindByThumbprint', $script:fdThumb, $false).Count) { $script:failures += 'find: the stage''s root certificate is still trusted' }
            }
            finally { $store.Close() }
        }
        Copy-Item (Join-Path $fdHome 'mind.log') (Join-Path $Out 'mind-find.log') -ErrorAction SilentlyContinue
        Remove-Item Env:SAHAR_MIND_HOME, Env:SAHAR_MIND_SCRIPT, Env:SAHAR_TEST_RESOLVE, Env:SAHAR_TEST_ENGINE -ErrorAction SilentlyContinue
        if ($kept) { Set-Content -Path $script:SettingsFile -Value $kept -Encoding UTF8 } else { Remove-Item $script:SettingsFile -ErrorAction SilentlyContinue }
        Remove-Item -Recurse -Force $fdHome -ErrorAction SilentlyContinue
    }
}
