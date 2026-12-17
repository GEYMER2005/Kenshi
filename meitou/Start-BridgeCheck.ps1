[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$GamePath,
    [Parameter(Mandatory)][string]$ClientPath,
    [Parameter(Mandatory)][string]$ModList
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$game = (Resolve-Path -LiteralPath $GamePath).Path
$client = (Resolve-Path -LiteralPath $ClientPath).Path
$list = (Resolve-Path -LiteralPath $ModList).Path
if ((Split-Path -Leaf $game) -ne 'test-game' -or
    !(Test-Path -LiteralPath (Join-Path $game 'kenshi_x64.exe') -PathType Leaf)) {
    throw 'Select the separate test-game folder.'
}
if ((Split-Path -Leaf $client) -ne 'MeitouClient.exe') { throw 'Select MeitouClient.exe.' }
$entries = @(Get-Content -LiteralPath $list | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($entries.Count -ne 1 -or $entries[0] -ne 'LivingEconomyBridge.mod') {
    throw 'The test load list must contain only LivingEconomyBridge.mod.'
}
$mod = Join-Path $game 'mods\LivingEconomyBridge'
foreach ($name in 'LivingEconomyBridge.mod', 'LivingEconomyBridge.Meitou.dll', 'meitou.json') {
    if (!(Test-Path -LiteralPath (Join-Path $mod $name) -PathType Leaf)) { throw "Installed Bridge file missing: $name" }
}
$manifest = Get-Content -LiteralPath (Join-Path $mod 'meitou.json') -Raw | ConvertFrom-Json
if ($manifest.id -ne 'living-economy-bridge' -or !$manifest.version) {
    throw 'Installed Bridge manifest has an unexpected id or version.'
}
$launchMutex = [Threading.Mutex]::new($false, 'Local\KenshiLivingEconomyBridgeCheck')
$ownsLaunch = $false
try {
    try {
        $ownsLaunch = $launchMutex.WaitOne(0)
    } catch [Threading.AbandonedMutexException] {
        $ownsLaunch = $true
    }
    if (!$ownsLaunch) {
        Write-Host 'A Bridge check is already starting or running.'
        return
    }

    if (Get-Process MeitouClient, kenshi_x64 -ErrorAction SilentlyContinue) {
        throw 'Close MeitouClient and Kenshi before starting this check.'
    }

    $runs = Join-Path $root 'local-backups\meitou-bridge-checks'
    $run = Join-Path $runs ([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff'))
    $profile = Join-Path $runs 'profile'
    New-Item -ItemType Directory -Path $run, $profile -Force | Out-Null
    $out = Join-Path $run 'client.log'
    $err = Join-Path $run 'client-errors.log'
    $env:KENSHI_PATH = $game
    $env:MEITOU_DATA_DIR = $profile
    $start = @{
        FilePath = $client
        WorkingDirectory = Split-Path -Parent $client
        ArgumentList = '--low-end --ui meitou --windowed --size 1600x900 --no-audio --no-steam-online --action-log off --mods-cfg "{0}"' -f $list
        WindowStyle = 'Normal'
        RedirectStandardOutput = $out
        RedirectStandardError = $err
        PassThru = $true
    }
    Write-Host "Bridge $($manifest.version). Current run log: $out"
    $process = Start-Process @start
    try {
        $process.WaitForExit()
        $process.Refresh()
        $exitCode = $process.ExitCode
    } finally {
        $process.Dispose()
    }
    $marker = "living-economy-bridge: READY $($manifest.version);"
    $ready = @(Select-String -LiteralPath $out -Pattern $marker -SimpleMatch)
    if ($ready.Count -ne 1 -or $exitCode -ne 0) {
        throw "Bridge verification incomplete: READY lines = $($ready.Count), client exit = $exitCode. Logs: $run"
    }
    Write-Host "Bridge logged READY exactly once. Logs: $run"
} finally {
    if ($ownsLaunch) {
        $launchMutex.ReleaseMutex()
    }
    $launchMutex.Dispose()
}
