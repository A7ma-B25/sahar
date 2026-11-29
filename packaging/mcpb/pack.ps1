# 0.21.1 «باب Claude»: Sahar.mcpb, the official MCP Bundle Claude Desktop installs with one click (a zip of manifest.json,
# icon.png and server\Sahar.Link.exe). Validated and packed by the official CLI, @anthropic-ai/mcpb 2.1.2, pinned with
# its lockfile (npm ci, no install scripts). The manifest's version must be Sahar's.
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Link,
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$manifest = Get-Content (Join-Path $here 'manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ($manifest.version -ne $Version) { throw "packaging/mcpb/manifest.json has version $($manifest.version), Sahar is $Version" }
if (-not (Test-Path $Link)) { throw "no Sahar.Link.exe at $Link" }

$stage = Join-Path ([System.IO.Path]::GetTempPath()) ("sahar-mcpb-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path (Join-Path $stage 'server') | Out-Null
Copy-Item (Join-Path $here 'manifest.json') $stage
Copy-Item (Join-Path $here 'icon.png') $stage
Copy-Item $Link (Join-Path $stage 'server\Sahar.Link.exe')

$cli = Join-Path $here 'cli'
Push-Location $cli
try {
    npm ci --ignore-scripts --no-audit --no-fund
    if ($LASTEXITCODE -ne 0) { throw "npm ci (the pinned mcpb CLI) failed ($LASTEXITCODE)" }
} finally { Pop-Location }
$mcpb = Join-Path $cli 'node_modules\@anthropic-ai\mcpb\dist\cli\cli.js'
$got = (Get-Content (Join-Path $cli 'node_modules\@anthropic-ai\mcpb\package.json') -Raw | ConvertFrom-Json).version
if ($got -ne '2.1.2') { throw "the mcpb CLI is $got, pinned 2.1.2" }

node $mcpb validate (Join-Path $stage 'manifest.json')
if ($LASTEXITCODE -ne 0) { throw "mcpb validate failed ($LASTEXITCODE)" }
New-Item -ItemType Directory -Force -Path (Split-Path $Out) | Out-Null
node $mcpb pack $stage $Out
if ($LASTEXITCODE -ne 0) { throw "mcpb pack failed ($LASTEXITCODE)" }
Remove-Item -Recurse -Force $stage

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::OpenRead((Resolve-Path $Out).Path)
try { $names = @($zip.Entries | ForEach-Object { $_.FullName.Replace('\', '/') } | Sort-Object) } finally { $zip.Dispose() }
if (($names -join ',') -ne 'icon.png,manifest.json,server/Sahar.Link.exe') { throw "unexpected Sahar.mcpb contents: $($names -join ', ')" }
Write-Host ("Sahar.mcpb {0} ({1:0.0} MB): {2}" -f $Version, ((Get-Item $Out).Length / 1MB), ($names -join ', '))
