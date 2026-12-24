# Records the 20 sentences of sentences-ar.txt once, each kept twice from the same moment: NN.wav as every program gets the
# default microphone (the maker's noise suppression, echo cancelling and gain run first) and NN.raw.wav without them.
# The sentence is shown on this screen only; nothing about it, the audio or the device is logged. The files stay on this PC.
param([int]$From = 1, [string]$Dir = (Join-Path $env:LOCALAPPDATA 'Sahar\diag\ear2'), [switch]$Help)
$ErrorActionPreference = 'Stop'
if ($Help) { 'record-two.ps1 [-From N] [-Dir <folder>]: Enter, a breath, the sentence, Enter; writes NN.wav and NN.raw.wav to %LOCALAPPDATA%\Sahar\diag\ear2\.'; return }
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$exe = Join-Path $PSScriptRoot 'EarCheck\bin\Release\net10.0-windows10.0.22621.0\EarCheck.exe'
if (-not (Test-Path $exe)) {
    dotnet build (Join-Path $PSScriptRoot 'EarCheck\EarCheck.csproj') -c Release -v q --nologo | Out-Null
    if ($LASTEXITCODE) { throw 'EarCheck did not build' }
}
& $exe record $Dir (Join-Path $PSScriptRoot 'sentences-ar.txt') $From
