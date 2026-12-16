[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Baseline,
    [Parameter(Mandatory)][string]$Candidate
)

$ErrorActionPreference = 'Stop'
$culture = [Globalization.CultureInfo]::InvariantCulture

function Read-Frames([string]$folder) {
    $groups = [Collections.Generic.Dictionary[string, Collections.Generic.List[double]]]::new([StringComparer]::Ordinal)
    foreach ($row in Import-Csv -LiteralPath (Join-Path $folder 'frames.csv')) {
        $ms = 0.0
        if ([string]::IsNullOrWhiteSpace($row.segment) -or
            ![double]::TryParse($row.frame_ms, [Globalization.NumberStyles]::Float, $culture, [ref]$ms) -or
            [double]::IsNaN($ms) -or [double]::IsInfinity($ms) -or $ms -lt 0) {
            throw "Invalid segment or frame time in $folder."
        }
        if (!$groups.ContainsKey($row.segment)) {
            $groups.Add($row.segment, [Collections.Generic.List[double]]::new())
        }
        $groups[$row.segment].Add($ms)
    }
    if ($groups.Count -eq 0) { throw "No measured frames in $folder." }
    return ,$groups
}

function Measure-Frames([Collections.Generic.List[double]]$frames) {
    $frames.Sort()
    $sum = 0.0
    $over100 = 0
    $tailStart = $frames.Count - [int][Math]::Ceiling($frames.Count / 100.0)
    $tailMs = 0.0
    for ($i = 0; $i -lt $frames.Count; $i++) {
        $ms = $frames[$i]
        $sum += $ms
        if ($ms -gt 100) { $over100++ }
        if ($i -ge $tailStart) { $tailMs += $ms }
    }
    if ($sum -le 0 -or $tailMs -le 0) { throw 'No positive timing was recorded.' }

    [pscustomobject]@{
        Frames = $frames.Count
        Fps = 1000 * $frames.Count / $sum
        Low = 1000 * ($frames.Count - $tailStart) / $tailMs
        P99 = $frames[[int][Math]::Ceiling($frames.Count * 0.99) - 1]
        Over100 = $over100
    }
}

$a = Get-Content -LiteralPath (Join-Path $Baseline 'run.json') -Raw | ConvertFrom-Json
$b = Get-Content -LiteralPath (Join-Path $Candidate 'run.json') -Raw | ConvertFrom-Json
if ($a.mode -ne 'baseline' -or $b.mode -ne 'bridge' -or !$b.bridgeVersion -or !$b.bridgeDllHash) {
    throw 'Select a clean baseline and a Bridge run created by Measure-Bridge.ps1.'
}
if (!$a.clientHash -or $a.clientHash -ne $b.clientHash) { throw 'Use the same Meitou executable for both runs.' }

$before = Read-Frames $Baseline
$after = Read-Frames $Candidate
if ($before.Count -ne $after.Count) { throw 'The benchmark segments differ.' }
foreach ($segment in $before.Keys) {
    if (!$after.ContainsKey($segment)) { throw "Segment missing from the Bridge run: $segment" }
}
foreach ($segment in $before.Keys | Sort-Object) {
    $first = Measure-Frames $before[$segment]
    $second = Measure-Frames $after[$segment]
    [pscustomobject]@{
        Segment = $segment
        BaseFrames = $first.Frames
        BridgeFrames = $second.Frames
        BaseFps = [Math]::Round($first.Fps, 1)
        BridgeFps = [Math]::Round($second.Fps, 1)
        FpsDelta = [Math]::Round($second.Fps - $first.Fps, 1)
        BaseLow1PctFps = [Math]::Round($first.Low, 1)
        BridgeLow1PctFps = [Math]::Round($second.Low, 1)
        P99DeltaMs = [Math]::Round($second.P99 - $first.P99, 2)
        BaseOver100Ms = $first.Over100
        BridgeOver100Ms = $second.Over100
    }
}
