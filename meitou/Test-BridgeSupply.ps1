[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ControlDirectory,
    [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9._:/-]+$')][string]$Source,
    [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9._:/-]+$')][string]$Destination,
    [Parameter(Mandatory)][ValidateRange(0, 100000)][int]$SourceStock,
    [Parameter(Mandatory)][ValidateRange(0, 100000)][int]$DestinationDemand
)

$ErrorActionPreference = 'Stop'
$directory = (Resolve-Path -LiteralPath $ControlDirectory).Path
$responseFile = Join-Path $directory 'out'
if (!(Test-Path -LiteralPath $responseFile -PathType Leaf)) {
    throw 'The test client has not created its control response file.'
}
$requestFile = Join-Path $directory 'cmd'
$prefix = 'supply-' + [Guid]::NewGuid().ToString('N')
$cases = [ordered]@{
    route = "leb-supply $Source $Destination"
    source = "leb-source $Destination"
}
$requests = foreach ($case in $cases.Keys) { "$prefix-$case $($cases[$case])" }
Add-Content -LiteralPath $requestFile -Value $requests -Encoding ASCII

$pending = @($cases.Keys | ForEach-Object { "$prefix-$_" })
$replies = @{}
$deadline = [Diagnostics.Stopwatch]::StartNew()
do {
    foreach ($line in Get-Content -LiteralPath $responseFile -Tail 128) {
        if (!$line.StartsWith('{"id":"' + $prefix)) { continue }
        try { $reply = ConvertFrom-Json -InputObject $line -ErrorAction Stop }
        catch { continue }
        if ($reply.id -in $pending) { $replies[$reply.id] = $reply }
    }
    if ($replies.Count -eq $pending.Count) { break }
    Start-Sleep -Milliseconds 250
} while ($deadline.Elapsed.TotalSeconds -lt 30)

foreach ($id in $pending) {
    if (!$replies.ContainsKey($id)) { throw "No client response for $id." }
    if ($replies[$id].ok -ne $true) { throw "Client rejected ${id}: $($replies[$id].error)" }
}
$quantity = [Math]::Max(0, [Math]::Min(4, [Math]::Min($SourceStock - 1, $DestinationDemand)))
$route = $replies["$prefix-route"].data.text
$sourceReply = $replies["$prefix-source"].data.text
$routeIds = [Regex]::Escape("$Source -> $Destination")
if ($route -notmatch "^Preview ${routeIds}:.*; source $SourceStock; destination demand $DestinationDemand; suggested units $quantity$") {
    throw "Unexpected route: $route"
}
if ($quantity -eq 0) {
    if ($sourceReply -ne 'No nearby same-owner source has surplus for an empty compatible input.') {
        throw "Unexpected source: $sourceReply"
    }
} elseif ($sourceReply -notmatch "^Suggested source ${routeIds}:.*; suggested units $quantity$") {
    throw "Unexpected source: $sourceReply"
}
[pscustomobject]@{ Source = $Source; Destination = $Destination; SuggestedUnits = $quantity; Route = $route; Selection = $sourceReply }
