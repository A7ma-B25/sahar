# The 20-sentence hearing check (bug 5). Never prints or logs a sentence, a transcript or the Groq key.
param([string]$Dir = (Join-Path $env:LOCALAPPDATA 'Sahar\diag\ear'), [switch]$Help)
$ErrorActionPreference = 'Stop'
if ($Help) { 'ear-check.ps1 [-Dir <folder of 01.wav..20.wav, 16 kHz mono>]: prints level/cut/wake/wer_local/wer_groq per sentence + a total; with the test-mode engine up (pipe "sahar") cut and wake come from the app''s own voice-feed hook.'; return }
$here = $PSScriptRoot
$proj = Join-Path $here 'EarCheck\EarCheck.csproj'
$bin = Join-Path $here 'EarCheck\bin\Release\net10.0-windows10.0.22621.0'
dotnet build $proj -c Release -v q --nologo | Out-Null
if ($LASTEXITCODE) { throw 'EarCheck did not build' }
# WhisperHost looks for runtime\whisper\whisper-server.exe beside the program: borrow the app's copy.
if (-not (Test-Path (Join-Path $bin 'runtime\whisper\whisper-server.exe'))) {
    $src = @((Join-Path $here '..\..\artifacts\mind\runtime\whisper'), (Join-Path $env:LOCALAPPDATA 'Sahar\runtime\whisper'), (Join-Path $env:LOCALAPPDATA 'Programs\Sahar\runtime\whisper')) |
        Where-Object { Test-Path (Join-Path $_ 'whisper-server.exe') } | Select-Object -First 1
    if (-not $src) { throw 'no whisper-server.exe found (tools/mind/fetch.ps1 -Whisper puts it in artifacts\mind\runtime\whisper)' }
    New-Item -ItemType Directory -Force -Path (Join-Path $bin 'runtime\whisper') | Out-Null
    Copy-Item (Join-Path $src '*') (Join-Path $bin 'runtime\whisper') -Recurse
}
$rows = @(& (Join-Path $bin 'EarCheck.exe') $Dir (Join-Path $here 'sentences-ar.txt'))
if ($LASTEXITCODE) { throw "EarCheck failed ($LASTEXITCODE)" }

# The app's own ear (MindEngine.Voice.cs voice-feed, kind none → EarHost.Feed): only when its test-mode pipe is up.
$hook = Test-Path '\.\pipe\sahar'
$pipe = Join-Path $here '..\..\tests\ui\pipe.ps1'
function Ear-Test {
    $r = (& $pipe -Line '{"type":"cmd","name":"debug-voice"}') | ConvertFrom-Json
    $kv = @{}; foreach ($p in ($r.error -split ' ')) { $k, $v = $p -split '=', 2; $kv[$k] = $v }
    $j = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($kv.json64)) | ConvertFrom-Json
    $j.test
}
$out = foreach ($row in $rows) {
    $f = @{}; foreach ($p in ($row -split ' ')) { $k, $v = $p -split '=', 2; $f[$k] = $v }
    if ($hook -and -not $f.missing) {
        $before = Ear-Test
        $path = (Resolve-Path (Join-Path $Dir ('{0:00}.wav' -f [int]$f.n))).Path
        & $pipe -Line ('{"type":"cmd","name":"voice-feed","args":{"path":' + ($path | ConvertTo-Json) + ',"kind":"none"}}') | Out-Null
        Start-Sleep -Milliseconds 600
        $t = $null
        for ($i = 0; $i -lt 400; $i++) { $t = Ear-Test; if ($t -and -not $t.feeding) { break }; Start-Sleep -Milliseconds 300 }
        $f.cut = [int]($t.checks -gt $before.checks); $f.wake = [int]($t.wakes -gt $before.wakes)
    }
    $f
}
$lines = foreach ($f in $out) {
    if ($f.missing) { "n=$($f.n) missing=1" } else { "n=$($f.n) level=$($f.level) cut=$($f.cut) wake=$($f.wake) wer_local=$($f.wer_local) wer_groq=$($f.wer_groq) cer_local=$($f.cer_local) cer_groq=$($f.cer_groq)" }
}
$lines
$ok = @($out | Where-Object { -not $_.missing })
$inv = [Globalization.CultureInfo]::InvariantCulture
function Mean($name) { $v = @($ok | Where-Object { $_[$name] -ne 'na' } | ForEach-Object { [double]::Parse($_[$name], $inv) }); if ($v.Count) { ($v | Measure-Object -Average).Average.ToString('0.00', $inv) } else { 'na' } }
$lv = @($ok | ForEach-Object { [double]::Parse($_.level, $inv) } | Sort-Object)
$med = if ($lv.Count) { $lv[[int][Math]::Floor($lv.Count / 2)].ToString('0', $inv) } else { 'na' }
"total n=$($ok.Count) median_level=$med cut=$(@($ok | Where-Object { $_.cut -eq 1 }).Count) wake=$(@($ok | Where-Object { $_.wake -eq 1 }).Count) wer_local=$(Mean 'wer_local') wer_groq=$(Mean 'wer_groq') cer_local=$(Mean 'cer_local') cer_groq=$(Mean 'cer_groq') hook=$([int]$hook)"
