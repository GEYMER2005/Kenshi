[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$GamePath,
    [Parameter(Mandatory)][string]$ClientPath,
    [Parameter(Mandatory)][string]$ModList,
    [Parameter(Mandatory)][string]$ProfileDirectory,
    [Parameter(Mandatory)][string]$RunDirectory
)

$ErrorActionPreference = 'Stop'
$save = 'Bridge-QA-Visible-Haul-Ready'
$source = '1-zone20.30-INGAME'
$farm = '2-zone20.30-INGAME'
$unfinished = '3-zone20.30-INGAME'
$snap = "leb-cargo $source $farm"
$requests = @(
    'farm-haul-pause speed 0'
    "farm-haul-before $snap"
    "farm-haul-reject leb-haul $unfinished"
    "farm-haul-order leb-haul $farm"
)
foreach ($tick in 1..90) {
    $requests += "farm-haul-step-$tick step 1", "farm-haul-sample-$tick $snap"
}
$requests += 'farm-haul-quit quit'

$commands = New-TemporaryFile
try {
    [IO.File]::WriteAllLines($commands.FullName, $requests)
    $responses = & (Join-Path $PSScriptRoot 'Invoke-BridgeSimulation.ps1') -GamePath $GamePath -ClientPath $ClientPath `
        -ModList $ModList -ProfileDirectory $ProfileDirectory -SaveName $save -Commands $commands.FullName -RunDirectory $RunDirectory
} finally {
    Remove-Item -LiteralPath $commands.FullName
}

$byId = @{}
foreach ($response in $responses) { $byId[$response.id] = $response.data.text }
if ($byId['farm-haul-reject'] -ne 'The target must be a loaded, completed machine.' -or
    !$byId['farm-haul-order'].StartsWith("Native operate order queued for $farm.")) {
    throw "Expected an accepted order for the completed farm and a rejection for the unfinished farm. Evidence: $RunDirectory"
}

$pattern = '^Tick (?<tick>\d+); 1914-gamedata.base; source ' + [regex]::Escape($source) +
    ': (?<source>\d+); carrier 0\.0 visible grid: (?<carrier>\d+); destination ' +
    [regex]::Escape($farm) + ': (?<destination>\d+)$'
$sampleIds = @('farm-haul-before') + @(1..90 | ForEach-Object { "farm-haul-sample-$_" })
$samples = foreach ($id in $sampleIds) {
    $match = [regex]::Match($byId[$id], $pattern)
    if (!$match.Success) { throw "Missing or unreadable cargo snapshot $id. Evidence: $RunDirectory" }
    [pscustomobject]@{
        Tick = [int]$match.Groups['tick'].Value
        Source = [int]$match.Groups['source'].Value
        Carrier = [int]$match.Groups['carrier'].Value
        Destination = [int]$match.Groups['destination'].Value
    }
}

$initial = $samples[0]
if ($initial.Source -ne 5 -or $initial.Carrier -ne 0 -or $initial.Destination -ne 0) {
    throw "The saved scenario should begin at source 5, carrier 0, farm 0. Evidence: $RunDirectory"
}
$pickup = $samples | Where-Object { $_.Source -eq 3 -and $_.Carrier -eq 2 -and $_.Destination -eq 0 } | Select-Object -First 1
$delivery = $samples | Where-Object { $_.Tick -gt $pickup.Tick -and $_.Source -eq 3 -and $_.Carrier -eq 0 -and $_.Destination -eq 2 } | Select-Object -First 1
$use = $samples | Where-Object { $_.Tick -gt $delivery.Tick -and $_.Source -eq 3 -and $_.Carrier -eq 0 -and $_.Destination -eq 1 } | Select-Object -First 1
if (!$pickup -or !$delivery -or !$use) {
    throw "The snapshots did not show pickup, delivery and use in order. Evidence: $RunDirectory"
}
[pscustomobject]@{ Before = $initial; Pickup = $pickup; Delivery = $delivery; FirstUse = $use }
