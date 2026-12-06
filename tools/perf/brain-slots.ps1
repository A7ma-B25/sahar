# 1-vs-3 slot throughput of the local brain. Prints numbers only (never paths or names).
param([string]$Server, [string]$Model, [int]$Port = 8655, [int]$Tokens = 128, [switch]$SelfTest)

# Pure: slot count + parsed /completion replies + peak RAM (MB) -> output lines.
function Format-Result([int]$Slots, [object[]]$Replies, [double]$RamMb) {
    $c = [Globalization.CultureInfo]::InvariantCulture
    $v = @($Replies | ForEach-Object { [double]$_.timings.predicted_per_second } | Sort-Object)
    $n = $v.Count
    $med = if ($n % 2) { $v[($n - 1) / 2] } else { ($v[$n / 2 - 1] + $v[$n / 2]) / 2 }
    $sum = ($v | Measure-Object -Sum).Sum
    'slots={0} requests={1} tok_s_each={2} tok_s_total={3} ram_mb={4}' -f $Slots, $n,
        ([math]::Round($med, 1).ToString($c)), ([math]::Round($sum, 1).ToString($c)), ([math]::Round($RamMb).ToString($c))
}

if ($SelfTest) {
    $r = '{"timings":{"predicted_per_second":21.5,"predicted_n":128}}' | ConvertFrom-Json
    $got = @(Format-Result 1 @($r) 100) + @(Format-Result 3 @($r, $r, $r) 200)
    $want = @('slots=1 requests=1 tok_s_each=21.5 tok_s_total=21.5 ram_mb=100',
              'slots=3 requests=3 tok_s_each=21.5 tok_s_total=64.5 ram_mb=200')
    if (($got -join "`n") -ne ($want -join "`n")) { throw 'unexpected output' }
    foreach ($l in $got) { if ($l -match '[\/]|\.gguf') { throw 'path-like text in output' } }
    'self-test ok'
    exit 0
}

if (Get-Process llama-server -ErrorAction SilentlyContinue) { 'another llama-server is running'; exit 2 }
if (-not $Server -or -not $Model -or -not (Test-Path -LiteralPath $Server) -or -not (Test-Path -LiteralPath $Model)) {
    'missing or invalid -Server / -Model'; exit 1
}

# One fixed Arabic prompt, built from code points so the file encoding cannot garble it.
$prompt = [regex]::Unescape('\u0627\u0643\u062A\u0628 \u0641\u0642\u0631\u0629 \u0642\u0635\u064A\u0631\u0629 \u0639\u0646 \u0645\u062F\u064A\u0646\u0629 \u062F\u0645\u0634\u0642')
$body = [Text.Encoding]::UTF8.GetBytes((@{ prompt = $prompt; n_predict = $Tokens } | ConvertTo-Json -Compress))
$base = "http://127.0.0.1:$Port"

foreach ($slots in 1, 3) {
    $p = $null
    try {
        $p = Start-Process -FilePath $Server -PassThru -WindowStyle Hidden -ArgumentList @(
            '--parallel', $slots, '-c', (4096 * $slots), '--port', $Port, '-m', $Model)
        $ok = $false
        for ($i = 0; $i -lt 120 -and -not $ok -and -not $p.HasExited; $i++) {
            try { $ok = (Invoke-RestMethod "$base/health" -TimeoutSec 2).status -eq 'ok' } catch { Start-Sleep 1 }
        }
        if (-not $ok) { 'server did not become healthy'; exit 3 }

        $jobs = 1..$slots | ForEach-Object {
            Start-Job { param($u, $b) Invoke-RestMethod $u -Method Post -Body $b -ContentType 'application/json; charset=utf-8' -TimeoutSec 600 } -ArgumentList "$base/completion", $body
        }
        $peak = 0
        while ($jobs | Where-Object { $_.State -eq 'Running' }) {
            $p.Refresh(); $peak = [math]::Max($peak, $p.WorkingSet64 / 1MB); Start-Sleep -Milliseconds 500
        }
        $p.Refresh(); $peak = [math]::Max($peak, $p.WorkingSet64 / 1MB)
        $replies = @($jobs | Receive-Job -ErrorAction SilentlyContinue | Where-Object { $_.timings })
        $jobs | Remove-Job -Force
        if ($replies.Count -ne $slots) { 'a request failed'; exit 3 }
        Format-Result $slots $replies $peak
    } finally {
        if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force; $p.WaitForExit() }
    }
}
