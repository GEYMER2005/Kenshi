[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Baseline,
    [Parameter(Mandatory)][string]$Candidate
)

$ErrorActionPreference = 'Stop'
function Read-Result([string]$path) {
    $file = Get-Item -LiteralPath $path
    if ($file.PSIsContainer) { $path = Join-Path $file.FullName 'result.json' }
    Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
}
$before = Read-Result $Baseline
$after = Read-Result $Candidate
foreach ($key in 'schema', 'benchmarkVersion', 'fingerprint', 'scenario', 'tier', 'resolution', 'renderer') {
    if ($null -eq $before.$key -or $before.$key -ne $after.$key) {
        throw "Runs are not comparable: $key differs or is missing."
    }
}
if ($before.game.version -ne $after.game.version -or $before.game.commit -ne $after.game.commit) {
    throw 'Runs must use the same Meitou build.'
}
if (($before.hardware | ConvertTo-Json -Depth 10 -Compress) -ne
    ($after.hardware | ConvertTo-Json -Depth 10 -Compress)) {
    Write-Warning 'Hardware records differ. Check the GPU, driver and machine before interpreting deltas.'
}

$groups = @($before.groups.PSObject.Properties.Name)
if ($groups.Count -eq 0 -or (Compare-Object $groups @($after.groups.PSObject.Properties.Name))) {
    throw 'Runs must contain the same benchmark groups.'
}
foreach ($name in $groups) {
    $a = $before.groups.$name
    $b = $after.groups.$name
    if ($a.frames -le 0 -or $b.frames -le 0 -or $null -eq $a.p99Ms -or $null -eq $b.p99Ms) {
        Write-Warning "No comparable frame statistics for group $name."
        continue
    }
    [pscustomobject]@{
        Group = $name
        BaselineFrames = $a.frames
        CandidateFrames = $b.frames
        BaselineFps = $a.avgFps
        CandidateFps = $b.avgFps
        FpsDelta = [Math]::Round(($b.avgFps - $a.avgFps), 1)
        BaselineP99Ms = $a.p99Ms
        CandidateP99Ms = $b.p99Ms
        P99DeltaMs = [Math]::Round(($b.p99Ms - $a.p99Ms), 2)
        Over100Before = $a.over100
        Over100After = $b.over100
    }
}
