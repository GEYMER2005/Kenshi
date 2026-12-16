[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$GamePath,
    [Parameter(Mandatory)][string]$ClientPath,
    [string]$BridgeModList
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$game = (Resolve-Path -LiteralPath $GamePath).Path
$client = (Resolve-Path -LiteralPath $ClientPath).Path
if ((Split-Path -Leaf $game) -ne 'test-game' -or
    !(Test-Path -LiteralPath (Join-Path $game 'kenshi_x64.exe') -PathType Leaf)) {
    throw 'Select the separate test-game folder.'
}
if ((Split-Path -Leaf $client) -ne 'MeitouClient.exe') { throw 'Select MeitouClient.exe.' }
if (Get-Process MeitouClient, kenshi_x64 -ErrorAction SilentlyContinue) {
    throw 'Close MeitouClient and Kenshi before starting the benchmark.'
}

$version = $null
$mode = 'baseline'
if ($BridgeModList) {
    $entries = @(Get-Content -LiteralPath $BridgeModList | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    if ($entries.Count -ne 1 -or $entries[0] -ne 'LivingEconomyBridge.mod') {
        throw 'The benchmark load list must contain only LivingEconomyBridge.mod.'
    }

    $mod = Join-Path $game 'mods\LivingEconomyBridge'
    $manifest = Get-Content -LiteralPath (Join-Path $mod 'meitou.json') -Raw | ConvertFrom-Json
    if ($manifest.id -ne 'living-economy-bridge' -or !$manifest.version) {
        throw 'Installed Bridge manifest has an unexpected id or version.'
    }
    $version = $manifest.version
    $mode = 'bridge'
}

$runs = Join-Path $root 'local-backups\meitou-bridge-benchmarks'
$run = Join-Path $runs ([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff') + '-' + $mode)
$profile = Join-Path $runs 'profile'
New-Item -ItemType Directory -Path $run, $profile -Force | Out-Null
$list = Join-Path $run 'mods.cfg'
if ($version) {
    Set-Content -LiteralPath $list 'LivingEconomyBridge.mod' -Encoding ASCII
} else {
    [IO.File]::WriteAllBytes($list, [byte[]]@())
}

$out = Join-Path $run 'client.log'
$err = Join-Path $run 'client-errors.log'
$env:KENSHI_PATH = $game
$env:MEITOU_DATA_DIR = $profile
$start = @{
    FilePath = $client
    WorkingDirectory = Split-Path -Parent $client
    ArgumentList = '--low-end --ui meitou --windowed --size 1600x900 --no-audio --no-steam-online --action-log off --mods-cfg "{0}" --new-game Wanderer --play-bench "{1}"' -f $list, $run
    WindowStyle = 'Normal'
    RedirectStandardOutput = $out
    RedirectStandardError = $err
    PassThru = $true
}
[pscustomobject]@{
    mode = $mode
    bridgeVersion = $version
    bridgeDllHash = if ($version) { (Get-FileHash -LiteralPath (Join-Path $mod 'LivingEconomyBridge.Meitou.dll')).Hash }
    clientHash = (Get-FileHash -LiteralPath $client).Hash
    arguments = $start.ArgumentList
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'run.json') -Encoding UTF8

Write-Host "Benchmark results: $run"
$process = Start-Process @start
try {
    $process.WaitForExit()
    $process.Refresh()
    if ($process.ExitCode) { throw "Meitou benchmark exited with code $($process.ExitCode)." }
} finally {
    $process.Dispose()
}
$ready = @(Select-String -LiteralPath $out -Pattern 'living-economy-bridge: READY ' -SimpleMatch)
if ($version -and ($ready.Count -ne 1 -or $ready[0].Line -notlike "*READY $version;*")) {
    throw 'Bridge did not log READY for the expected version.'
}
if (!$version -and $ready.Count) { throw 'Bridge unexpectedly loaded during the clean run.' }
foreach ($name in 'frames.csv', 'summary.md') {
    if (!(Test-Path -LiteralPath (Join-Path $run $name) -PathType Leaf)) { throw "Benchmark output missing: $name" }
}
Get-Content -LiteralPath (Join-Path $run 'summary.md')
