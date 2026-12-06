# 1-vs-3 slot throughput of the local brain. Prints numbers only (never paths or names).
param([string]$Server, [string]$Model, [int]$Port = 8655, [int]$Tokens = 128, [switch]$SelfTest)

# Never let PowerShell print its default error block (it carries the script path).
trap { if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force }; 'unexpected error'; exit 4 }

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
    $pathLike = '[\\/]|\.gguf'
    foreach ($s in 'C:\m.gguf', 'C:\dir\m', 'a/b') { if ($s -notmatch $pathLike) { throw 'path guard misses a path' } }
    if ('slots=1 requests=1 tok_s_each=46 tok_s_total=46 ram_mb=3246' -match $pathLike) { throw 'path guard false positive' }
    foreach ($l in $got) { if ($l -match $pathLike) { throw 'path-like text in output' } }
    $u = @(10, 20, 30, 40 | ForEach-Object { ('{{"timings":{{"predicted_per_second":{0}}}}}' -f $_) | ConvertFrom-Json })
    if ((Format-Result 4 $u 1) -ne 'slots=4 requests=4 tok_s_each=25 tok_s_total=100 ram_mb=1') { throw 'unequal rates' }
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

Add-Type -AssemblyName System.Net.Http
$http = New-Object System.Net.Http.HttpClient
$http.Timeout = [TimeSpan]::FromSeconds(600)

foreach ($slots in 1, 3) {
    $p = $null
    try {
        # Start-Process does not quote array elements in 5.1: quote the path ourselves.
        $p = Start-Process -FilePath $Server -PassThru -WindowStyle Hidden -ArgumentList @(
            '--parallel', $slots, '-c', (4096 * $slots), '--port', $Port, '-m', ('"{0}"' -f $Model))
        $ok = $false
        for ($i = 0; $i -lt 120 -and -not $ok -and -not $p.HasExited; $i++) {
            try { $ok = (Invoke-RestMethod "$base/health" -TimeoutSec 2).status -eq 'ok' } catch { $ok = $false }
            if (-not $ok) { Start-Sleep 1 }
        }
        if (-not $ok) { 'server did not become healthy'; exit 3 }

        # All requests leave one process, so they overlap fully; RAM sampling starts with them.
        $tasks = @(1..$slots | ForEach-Object {
            $c = New-Object System.Net.Http.ByteArrayContent (, $body)
            $c.Headers.ContentType = 'application/json; charset=utf-8'
            $http.PostAsync("$base/completion", $c)
        })
        $peak = 0
        do {
            $p.Refresh(); $peak = [math]::Max($peak, $p.WorkingSet64 / 1MB)
            try { $done = [Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]$tasks, 500) } catch { $done = $true }
        } until ($done)
        $p.Refresh(); $peak = [math]::Max($peak, $p.WorkingSet64 / 1MB)
        $replies = @()
        foreach ($t in $tasks) {
            try { $replies += ($t.Result.Content.ReadAsStringAsync().Result | ConvertFrom-Json) } catch { }
        }
        $good = @($replies | Where-Object { $null -ne $_.timings -and $null -ne $_.timings.predicted_per_second })
        if ($good.Count -ne $slots) { 'a request failed'; exit 3 }
        Format-Result $slots $good $peak
    } finally {
        if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force; $p.WaitForExit() }
    }
}
