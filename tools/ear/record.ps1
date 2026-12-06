# Records the 20 sentences of sentences-ar.txt, one WAV each (16 kHz mono 16-bit) from the default Windows microphone.
# The sentence is shown on this screen only; nothing about it, the audio or the device name is logged or printed.
param([int]$From = 1, [int]$Only = 0, [string]$Device = '', [string]$Dir = (Join-Path $env:LOCALAPPDATA 'Sahar\diag\ear'), [switch]$Help)
$ErrorActionPreference = 'Stop'
if ($Help) { 'record.ps1 [-From N] [-Only N] [-Device "<mic>"]: for each sentence press Enter, speak, press Enter; writes NN.wav to %LOCALAPPDATA%\Sahar\diag\ear\ (default mic unless -Device).'; return }
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$sentences = @(Get-Content (Join-Path $PSScriptRoot 'sentences-ar.txt') -Encoding UTF8 | Where-Object { $_.Trim() })
New-Item -ItemType Directory -Force -Path $Dir | Out-Null
if (-not $Device) {
    # first dshow audio device = the default one; only its index is ever mentioned
    $list = (& cmd /c 'ffmpeg -hide_banner -list_devices true -f dshow -i dummy 2>&1') -join "`n"
    $names = @([regex]::Matches($list, '"([^"]+)"\s+\(audio\)') | ForEach-Object { $_.Groups[1].Value })
    if (-not $names.Count) { throw 'no audio capture device found' }
    $Device = $names[0]; "microphone: 1 of $($names.Count)"
}
$range = if ($Only) { $Only..$Only } else { $From..$sentences.Count }
foreach ($n in $range) {
    $wav = Join-Path $Dir ('{0:00}.wav' -f $n)
    Write-Host ""; Write-Host ("[{0}/{1}]  {2}" -f $n, $sentences.Count, $sentences[$n - 1]) -ForegroundColor Cyan
    [void](Read-Host 'كبّس Enter لتبلّش')
    $psi = New-Object Diagnostics.ProcessStartInfo 'ffmpeg'
    $psi.Arguments = '-hide_banner -loglevel quiet -y -f dshow -i audio="' + $Device + '" -ar 16000 -ac 1 -c:a pcm_s16le "' + $wav + '"'
    $psi.UseShellExecute = $false; $psi.RedirectStandardInput = $true; $psi.CreateNoWindow = $true
    $p = [Diagnostics.Process]::Start($psi)
    Start-Sleep -Milliseconds 800   # pre-roll: the mic is already open before he is told to speak (clips began in the first 0.1 s)
    [void](Read-Host 'احكي، وبعدين Enter لتوقّف')
    $p.StandardInput.WriteLine('q'); $p.StandardInput.Flush()   # a clean stop finalises the WAV header
    if (-not $p.WaitForExit(5000)) { $p.Kill() }
}
"done: $Dir"
