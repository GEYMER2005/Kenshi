[CmdletBinding()]
param(
    [string]$GamePath,
    [string]$ClientPath,
    [ValidateSet('low', 'medium', 'high')][string]$Tier = 'low'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (!$GamePath) { $GamePath = Join-Path $root 'test-game' }
if (!$ClientPath) {
    $ClientPath = Join-Path (Split-Path -Parent $root) 'MeitouClient-lab\client\Meitou-0.33.0-win-x64\MeitouClient.exe'
}
$game = (Resolve-Path -LiteralPath $GamePath).Path
$client = (Resolve-Path -LiteralPath $ClientPath).Path
if (!(Test-Path -LiteralPath (Join-Path $game 'kenshi_x64.exe') -PathType Leaf)) {
    throw 'Select the separate Kenshi test copy.'
}
if (Get-Process MeitouClient -ErrorAction SilentlyContinue) {
    throw 'Close MeitouClient before starting the benchmark.'
}

$runs = Join-Path $root 'local-backups\meitou-benchmarks'
$run = Join-Path $runs ([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff') + '-' + $Tier)
$profile = Join-Path $runs 'clean-profile'
New-Item -ItemType Directory -Path $run, $profile -Force | Out-Null
$config = Join-Path $run 'mods.cfg'
[IO.File]::WriteAllBytes($config, [byte[]]@())

$start = New-Object System.Diagnostics.ProcessStartInfo
$start.FileName = $client
$start.WorkingDirectory = Split-Path -Parent $client
$start.UseShellExecute = $false
$start.EnvironmentVariables['KENSHI_PATH'] = $game
$start.EnvironmentVariables['MEITOU_DATA_DIR'] = $profile
$start.Arguments = "--benchmark $Tier --benchmark-scenario shark-flyby --benchmark-out `"$run`" --mods-cfg `"$config`" --no-steam-online"
Write-Host "Benchmark results: $run"
$process = [Diagnostics.Process]::Start($start)
try {
    $process.WaitForExit()
    if ($process.ExitCode) { throw "Meitou benchmark exited with code $($process.ExitCode)." }
} finally {
    $process.Dispose()
}
foreach ($name in 'frames.csv', 'summary.md', 'result.json') {
    if (!(Test-Path -LiteralPath (Join-Path $run $name) -PathType Leaf)) {
        throw "Benchmark output missing: $name"
    }
}
Get-Content -LiteralPath (Join-Path $run 'summary.md')
