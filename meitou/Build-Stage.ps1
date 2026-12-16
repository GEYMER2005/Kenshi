[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateRange(1, 999)][int]$Stage,
    [Parameter(Mandatory)][string]$ClientDirectory,
    [string]$Dotnet = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$client = (Resolve-Path -LiteralPath $ClientDirectory).Path
$builder = (Get-Command $Dotnet -CommandType Application -ErrorAction Stop).Source
$catalog = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'build-stages.json') -Raw | ConvertFrom-Json
$entry = $catalog.PSObject.Properties[[string]$Stage]
if ($null -eq $entry -or $entry.Value -notmatch '^[0-9a-f]{40}$') {
    throw "No pinned commit for Bridge stage $Stage."
}

$commit = $entry.Value
git -C $root cat-file -e "$commit^{commit}"
if ($LASTEXITCODE) { throw 'Fetch the private repository before building this stage.' }

$buildRoot = Join-Path $root ('local-backups\meitou-stages\' + ('{0:D2}-{1}' -f $Stage, [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff')))
New-Item -ItemType Directory -Path $buildRoot | Out-Null
$archive = Join-Path $buildRoot 'source.zip'
git -C $root archive --format=zip "--output=$archive" $commit -- meitou/Build-Bridge.ps1 meitou/LivingEconomyBridge
if ($LASTEXITCODE) { throw "Cannot export $commit." }
$source = Join-Path $buildRoot 'source'
Expand-Archive -LiteralPath $archive -DestinationPath $source
$manifest = Get-Content -LiteralPath (Join-Path $source 'meitou\LivingEconomyBridge\meitou.json') -Raw | ConvertFrom-Json
if ($manifest.id -ne 'living-economy-bridge' -or $manifest.version -ne "0.1.0-alpha.$Stage") {
    throw "Pinned manifest does not describe stage $Stage."
}
$commit | Set-Content -LiteralPath (Join-Path $buildRoot 'source-commit.txt') -Encoding ASCII
& (Join-Path $source 'meitou\Build-Bridge.ps1') -ClientDirectory $client -Dotnet $builder
